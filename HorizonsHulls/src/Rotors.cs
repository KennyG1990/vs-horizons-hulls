using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    // Hubs with blades of any shape on a ship: what they push, what they take from the engine, how they shake, and how much steam the ones that lift get.
    public sealed partial class Ship
    {
        /// <summary>A hub, looked up once in a while: which blades it has, how much room they have to turn, and how far the ground is.</summary>
        sealed class Mounted { public HubEntity Hub; public BlockPos Pos; public double Room = 99, Own = 99, Below = 99, Next; public (Shafts, int) For; }
        readonly Dictionary<(int, int, int), Mounted> mounted = new(); double rotorClock, mostRaised, askedMost = -9;

        /// <summary>The steam valve of the engines that only turn lifting rotors, from 0 to 1.</summary>
        public double Raise { get; private set; }
        /// <summary>What the rotors carry right now, in kilograms.</summary>
        public double Raised { get; private set; }
        /// <summary>The strongest pull to one side of any hub at this moment, in newtons.</summary>
        public double Shakes { get; private set; }
        /// <summary>Blades that came off or broke. The yard makes something of them.</summary>
        public readonly List<(HubEntity Hub, List<HubEntity.Piece> Blade, Vec3d At, Vec3d Speed)> Lost = new();

        Mounted Hub(BlockPos at)
        {
            var key = (at.X, at.Y, at.Z);
            if (!mounted.TryGetValue(key, out var m))
            {
                // Stagger initial 0.5 s scan cadence across hubs/ships so large fleets never synchronize Near()/Below() spikes on one tick.
                double phase = (Math.Abs(Body.Id.GetHashCode() ^ (at.X * 73856093 ^ at.Y * 19349663 ^ at.Z * 83492791)) % 20) * 0.025;
                mounted[key] = m = new Mounted { Next = -1 };
                m.Pos = atlas.LivePos(Body.Id, at.X, at.Y, at.Z);
                m.Hub = m.Pos == null ? null : api?.World.BlockAccessor.GetBlockEntity(m.Pos) as HubEntity;
                if (m.Hub?.Shape is { Radius: > 0 })
                {
                    var n0 = m.Hub.Side.Normali; double r0 = m.Hub.Reach; var hub0 = Body.LocalToWorld(Middle(at));
                    m.Room = m.Own = atlas.RoomToTurn(m.Pos, new Vec3d(.5, .5, .5), new Vec3d(n0.X, n0.Y, n0.Z), r0);
                    m.For = (Drive, m.Hub.Version);
                    m.Below = Below(api.World.BlockAccessor, hub0);
                }
                m.Next = rotorClock + 0.025 + phase;
                return m;
            }
            if (rotorClock < m.Next) return m; m.Next = rotorClock + .5;
            m.Pos = atlas.LivePos(Body.Id, at.X, at.Y, at.Z); m.Hub = m.Pos == null ? null : api?.World.BlockAccessor.GetBlockEntity(m.Pos) as HubEntity; if (m.Hub?.Shape is not { Radius: > 0 } s) return m;
            var n = m.Hub.Side.Normali; double reach = m.Hub.Reach; var hub = Body.LocalToWorld(Middle(at));
            // What the ship itself leaves free only changes when she or the blades do. Land and other ships are only looked for when there are any about: that is the dear part.
            var now = (Drive, m.Hub.Version); if (m.For != now || Near(hub, reach)) { m.Room = atlas.RoomToTurn(m.Pos, new Vec3d(.5, .5, .5), new Vec3d(n.X, n.Y, n.Z), reach); m.For = now; m.Own = m.Room; } else m.Room = m.Own;
            // Two rotors in one plane may not reach into each other.
            foreach (var shaft in Drive.All) foreach (var (other, face, _) in shaft.Rotors) if (!other.Equals(at) && face.Axis == m.Hub.Side.Axis && mounted.TryGetValue((other.X, other.Y, other.Z), out var o) && o.Hub?.Shape is { Radius: > 0 })
            { double dx = other.X - at.X, dy = other.Y - at.Y, dz = other.Z - at.Z, off = Math.Abs(dx * n.X + dy * n.Y + dz * n.Z); if (off < .9) m.Room = Math.Min(m.Room, Math.Max(1, Math.Sqrt(Math.Max(0, dx * dx + dy * dy + dz * dz - off * off)) - o.Hub.Reach)); }
            m.Below = Below(api.World.BlockAccessor, hub); return m;
        }

        /// <summary>Whether land, a tree, a roof or another ship reaches up to a rotor there.</summary>
        bool Near(Vec3d hub, double reach)
        {
            var ba = api.World.BlockAccessor; int n = (int)Math.Ceiling(reach), x = (int)Math.Floor(hub.X), z = (int)Math.Floor(hub.Z); double low = hub.Y - reach * .5 - 2;          // every column: a single post is enough
            for (int i = -n; i <= n; i++) for (int k = -n; k <= n; k++) if (ba.GetRainMapHeightAt(x + i, z + k) > low) return true;
            foreach (var b in atlas.GetAllBodies()) if (b.Id != Body.Id && !balloons.Contains(b) && b.Position.DistanceTo(hub) < reach + 2 + b.BoundingRadius) return true; return false;
        }

        public bool HasRotors => Drive.All.Any(s => s.Lifts && s.Engines.Count > 0);

        /// <summary>What the lifting rotors can carry with the valve wide open, standing still in this air, in kilograms.</summary>
        public double MostRaised
        {
            get
            {
                if (api == null) return 0;
                if (rotorClock - askedMost < 1) return mostRaised;
                askedMost = rotorClock;
                return mostRaised = Carriers(Drive, at => Hub(at).Hub, Body.AirDensity).Sum(c => c.Kg);
            }
        }

        /// <summary>Every rotor that lifts, and what it carries at most with all the steam its engines have, standing still, in kilograms. The overview asks this too, about a ship that is still blocks.</summary>
        public static IEnumerable<(BlockPos At, double Kg)> Carriers(Shafts drive, System.Func<BlockPos, HubEntity> hub, double density)
        {
            foreach (var shaft in drive.All)
            {
                if (!shaft.Lifts || shaft.Engines.Count == 0) continue;
                if (shaft.HasSwash)
                {
                    foreach (var c in HeliCarriers(shaft, hub, density)) yield return c;
                    continue;
                }
                var set = shaft.Rotors.Select(r => (r.At, hub(r.At)?.Shape, r.Hand, Up: r.Side == BlockFacing.UP ? 1 : -1)).Where(r => r.Shape is { Radius: > 0 }).ToList(); if (set.Count == 0) continue;
                double lo = 0, hi = Fastest; for (int i = 0; i < 24; i++) { double w = (lo + hi) / 2, takes = set.Sum(r => r.Shape.At(w * r.Hand, 0, 0, density).Torque * r.Hand), gives = shaft.Paces.Sum(p => p * Math.Min(EngineTorque, EnginePower / Math.Max(1, w * p))) - 12 - 6 * shaft.Gears; if (takes < gives) lo = w; else hi = w; }
                foreach (var r in set) yield return (r.At, r.Up * r.Shape.At(lo * r.Hand, 0, 0, density).Thrust / G);
            }
        }
        /// <summary>The same for this ship as it is.</summary>
        public IReadOnlyList<(BlockPos At, double Kg)> Carrying => Carriers(Drive, at => Hub(at).Hub, Body.AirDensity).ToList();

        readonly Dictionary<(int, int, int), (double Kept, double Share)> lays = new();
        /// <summary>
        /// Every hub that lifts sets its own blades. The low side gets the full push, the high side less, as in every craft on several rotors. That keeps her level with a load on one side, or with one rotor that lifts less than the others.
        /// </summary>
        void Level(double dt)
        {
            if (IsHelicopter) { if (lays.Count > 0) lays.Clear(); return; }
            var all = Drive.All.Where(s => s.Lifts && s.Engines.Count > 0).SelectMany(s => s.Rotors).ToList(); if (!Flying || all.Count < 2) { lays.Clear(); return; }
            var c = Body.LocalCenterOfMass; var up = Body.DirectionToWorld(new Vec3d(0, 1, 0)); var w = Body.AngularVelocity; double most = -9; var asks = new double[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                var at = all[i].At; var key = (at.X, at.Y, at.Z); lays.TryGetValue(key, out var had); var arm = Body.DirectionToWorld(new Vec3d(at.X + .5 - c.X, 0, at.Z + .5 - c.Z)); double far = Math.Sqrt(arm.X * arm.X + arm.Z * arm.Z), low = 0, rises = 0; if (far > 1) { low = (arm.X * up.X + arm.Z * up.Z) / far; rises = (w.Z * arm.X - w.X * arm.Z) / far; }
                double kept = GameMath.Clamp(had.Kept + low * dt * .15, -.4, .4); lays[key] = (kept, had.Share); most = Math.Max(most, asks[i] = .8 * low - 1.2 * rises + kept);
            }
            for (int i = 0; i < all.Count; i++) { var at = all[i].At; var key = (at.X, at.Y, at.Z); lays[key] = (lays[key].Kept, GameMath.Clamp(1 + asks[i] - most, .3, 1)); }
        }

        /// <summary>One hub for one moment.</summary>
        void Turn(BlockPos at, BlockFacing side, double hand, double w, double angle, double dt, IBlockAccessor ba, List<(Vec3d At, Vec3d Aft, double Speed)> wash, ref double load, ref double swung)
        {
            var m = Hub(at); if (m.Hub?.Shape is not { Radius: > 0 } s) return; double wr = w * hand; swung += s.Inertia * hand * hand;
            var hub = Body.LocalToWorld(Middle(at)); var ahead = Body.DirectionToWorld(new Vec3d(side.Normali.X, side.Normali.Y, side.Normali.Z)); bool wet = UnderWater(hub, ba); double rho = wet ? 1000 : Body.AirDensity;
            // A pendulum in the hub keeps the disc of a lifting rotor level while the hull sways, as far as the blades can tilt, and the disc follows a sudden sway late, which calms it. So the hull hangs from it.
            var push = ahead;
            if (side.IsVertical)
            {
                double up = Math.Sign(ahead.Y); var r = Body.AngularVelocity; const double late = .4; var to = new Vec3d(-late * (r.Y * ahead.Z - r.Z * ahead.Y), up - late * (r.Z * ahead.X - r.X * ahead.Z), -late * (r.X * ahead.Y - r.Y * ahead.X)); double level = to.X * ahead.X + to.Y * ahead.Y + to.Z * ahead.Z;
                var aside = new Vec3d(to.X - ahead.X * level, to.Y - ahead.Y * level, to.Z - ahead.Z * level); double wide = aside.Length(), lean = Math.Atan2(wide, level); if (wide > 1e-6) { double can = Math.Min(lean, 12 * GameMath.DEG2RAD), c = Math.Cos(can), n = Math.Sin(can) / wide; push = new Vec3d(ahead.X * c + aside.X * n, ahead.Y * c + aside.Y * n, ahead.Z * c + aside.Z * n); }
            }
            var u = Body.VelocityAt(hub) - (wet ? new Vec3d() : Body.Wind); double through = u.X * push.X + u.Y * push.Y + u.Z * push.Z, across = Math.Sqrt(Math.Max(0, u.LengthSq() - through * through)); var (thrust, torque) = s.At(wr, through, across, rho);
            if (side.IsVertical)
            {
                // Moving along, the side of the disc that meets the air lifts first and the disc leans back: that brakes the drift.
                double tip = Math.Max(5, Math.Abs(wr) * s.Radius); push = new Vec3d(push.X - .4 * (u.X - through * push.X) / tip, push.Y - .4 * (u.Y - through * push.Y) / tip, push.Z - .4 * (u.Z - through * push.Z) / tip); push.Normalize();
                // Down on the ground the hub lays the blades flat, or they would go on pulling for as long as they turn, and tip her over.
                double bite = grip * (lays.TryGetValue((at.X, at.Y, at.Z), out var own) ? own.Share : 1); thrust *= bite; torque *= .15 + .85 * bite;
            }
            // Close above the ground the stream cannot get away, and the same turns carry more (Cheeseman and Bennett).
            if (push.Y > .8 && thrust > 0 && m.Below < 2 * s.Radius) { double near = s.Radius / (4 * Math.Max(s.Radius / 2, m.Below)); thrust /= 1 - near * near; }
            load += torque * hand; if (Math.Abs(thrust) > 2 || Math.Abs(torque) > 2)
            {
                Body.AddForce(push * thrust, hub); Body.AddTorque(ahead * -torque); if (side.IsVertical) Raised += thrust * push.Y / G; else { PushedUp += thrust * push.Y; Thrust += thrust * (ahead.X * Forward.X + ahead.Y * Forward.Y + ahead.Z * Forward.Z); }
                double stream = through * Math.Abs(through) + 2 * thrust / (rho * s.Area); wash.Add((hub, push * -1, Math.Sign(stream) * Math.Sqrt(Math.Abs(stream)) - through));
            }
            // A ring stands across the wind like a short wall.
            if (m.Hub.Ring > 0 && across > .5) { var over = u - push * through; Body.AddForce(over * (-.5 * rho * across * 1.8 * m.Hub.Ring), hub); }
            // One side heavier than the other: it pulls the hub round with it.
            double pulls = s.Off * wr * wr; Shakes = Math.Max(Shakes, pulls); var arms = HubEntity.Arms(side);
            if (pulls > 20) { double a = angle * hand, c = Math.Cos(a), n = Math.Sin(a), x = (s.OffX * c - s.OffY * n) * wr * wr, y = (s.OffX * n + s.OffY * c) * wr * wr; Body.AddForce(Body.DirectionToWorld(new Vec3d(arms[0].X * x + arms[1].X * y, arms[0].Y * x + arms[1].Y * y, arms[0].Z * x + arms[1].Z * y)), hub); }
            if (Math.Abs(wr) < 1) return;
            // Whatever reaches further than there is room strikes something, and splinters.
            if (m.Hub.Ring > 0 && m.Room < m.Hub.Reach - .3) { Lost.Add((m.Hub, m.Hub.Splinter(), hub, null)); m.Room = 99; m.Next = rotorClock + .5; return; }          // the ring takes the first blow
            if (m.Room < s.Radius - .3) { foreach (int arm in m.Hub.Pieces.Select(p => p.Arm).Distinct().ToList()) { var gone = m.Hub.Cut(arm, m.Room); if (gone.Count > 0) Lost.Add((m.Hub, gone, hub, null)); } m.Next = 0; return; }
            if (m.Hub.Strain(wr, thrust, dt) is not { } off) return;
            var out0 = arms[off]; double turned = angle * hand, co = Math.Cos(turned), si = Math.Sin(turned); var next = arms[(off + 1) % 4]; var way = Body.DirectionToWorld(new Vec3d(out0.X * co + next.X * si, out0.Y * co + next.Y * si, out0.Z * co + next.Z * si)); var blade = s.Blades.First(b => b.Arm == off); double mid = blade.Moment / Math.Max(.1, blade.Kg);
            var along = new Vec3d(ahead.Y * way.Z - ahead.Z * way.Y, ahead.Z * way.X - ahead.X * way.Z, ahead.X * way.Y - ahead.Y * way.X) * (wr * mid); Lost.Add((m.Hub, m.Hub.Lose(off), hub + way * mid, Body.VelocityAt(hub) + along)); m.Next = 0;
        }

        // ------------------------------------------------------------ steam for the lifting rotors

        double eased, grip;
        /// <summary>With a balloon the rotors carry what they can, up to four fifths of the ship, and the burner does the rest. It feels what they carry.</summary>
        void Carry(double dt)
        {
            grip = GameMath.Clamp(grip + (Flying ? dt / 2 : -dt / .7), 0, 1);
            if (!Balloon) return; double want = !Flying || !HasRotors ? 0 : Math.Pow(GameMath.Clamp(.8 * Mass / Math.Max(1, MostRaised), 0, 1), 1.5) * .95; Raise += GameMath.Clamp(want - Raise, -dt / 3, dt / 6);
        }

        /// <summary>Without a balloon the valve is all there is: it gives as much steam as it takes to climb, sink or stay.</summary>
        void Hover(double dt, IBlockAccessor ba)
        {
            if (IsHelicopter) { TooHeavy = (Climb > 0 || Trim > 0) && MostRaised < Mass * 1.02; return; }
            double rise = Climb != 0 ? 0 : Trim, most = MostRaised; TooHeavy = (Climb > 0 || rise > 0) && most < Mass * 1.03; if (!Flying && (Climb > 0 || rise > 0) && !TooHeavy) { SetFlying(true); eased = 0; } if (!Flying) { Raise = Math.Max(0, Raise - dt / 2); return; }
            if (Trip.ActiveBerth)
            {
                hold = Body.Position.Y - Keel; eased = landing = 0;
                double needB = Mass - Winged;
                double valveB = Math.Pow(GameMath.Clamp(needB / Math.Max(1, most), 0, 1.3), 1.5) + 1.5 * (needB - Raised) / Math.Max(1, most);
                Raise += GameMath.Clamp(GameMath.Clamp(valveB, 0, 1) - Raise, -dt / .6, dt / .6);
                return;
            }
            Body.Wake(); double y = Body.Position.Y - Keel, vy = Body.LinearVelocity.Y, want; if (Climb != 0) { hold = double.NaN; asked = Climb; want = Climb > 0 ? 2 : -1.2; }
            else { if (rise != 0) hold = double.NaN; else if (double.IsNaN(hold)) { hold = y + vy * 1.5; double air = Height(ba); if (air < 1.5 && asked > 0) hold = y + 3 - air; else if (air < .5 && asked < 0) { SetFlying(false); return; } } want = rise != 0 ? rise : GameMath.Clamp((hold - y) * .4, -1.2, 1.2); }
            // Down through its own stream a rotor loses its grip, so near the ground it comes down slowly.
            if (want < -.6 && Height(ba) < 6) want = -.6; double lacks = GameMath.Clamp((want - vy) * .9, -1.5, 1.5); eased = GameMath.Clamp(eased + (want - vy) * dt * .15, -1.5, 1.5); double need = Mass * (1 + (lacks + eased) / G) - Winged;
            double valve = Math.Pow(GameMath.Clamp(need / Math.Max(1, most), 0, 1.3), 1.5) + 1.5 * (need - Raised) / Math.Max(1, most); Raise += GameMath.Clamp(GameMath.Clamp(valve, 0, 1) - Raise, -dt / .6, dt / .6);
            bool ground = Body.OnGround || Body.SubmergedBlocks > 2; landing = (Climb < 0 || rise < 0) && ground ? landing + dt : 0; if (landing > .6) { SetFlying(false); Trim = 0; }
        }
    }
}
