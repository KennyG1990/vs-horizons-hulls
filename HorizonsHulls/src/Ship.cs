using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>
    /// The machinery of a ship. It never sets a speed or a height: engines turn shafts, propellers push air, burners heat the air in the bag, sails and rudders
    /// deflect the wind, an anchor pulls on its rope. Weight, lift, buoyancy and drag are Atlas Core's. What the ship then does follows from all of them together.
    /// </summary>
    public sealed class Ship
    {
        public const string BowTag = "horizonshulls.bow", FlyingTag = "horizonshulls.flying", AnchorTag = "horizonshulls.anchor";
        const double G = 9.81;
        const double EnginePower = 800e3, EngineTorque = 30e3, Flywheel = 2000;      // a small steam launch has 3 kW; here the air is 250 times thicker, and so is the engine's work
        const double BurnerPower = 3e6;                                              // like a real balloon burner with both valves open
        const double PropellerSize = 3, PropellerInertia = 300;
        const double RudderArea = 3.6, RudderMost = 0.6, SailArea = 18;

        public readonly ISubGridBody Body;
        public readonly BlockFacing Bow;
        public string Helmsman;
        public BlockPos Helm;

        // What the helmsman asks for.
        public int Steer;                       // 1 port, -1 starboard
        public int Climb;                       // 1 up, -1 down
        public bool Back;                       // the crew pushes the ship backwards with long oars
        public double Throttle;                 // -0.5 to 1

        // What it is doing.
        public bool Flying { get; private set; }
        public bool TooHeavy { get; private set; }
        public double Speed, Thrust, Flame, Vent, Rudder, WindAlong, WindSpeed;
        double steam, hold = double.NaN, bias, landing, brace, capstan;
        readonly Dictionary<string, (double Speed, double Angle)> shafts = new();
        (Vec3d At, double Rope)? anchor;

        // What it is made of.
        long version = -1;
        public Shafts Drive { get; private set; } = new();
        List<BlockPos> burners = new(), rudders = new();
        List<(BlockPos At, double Share)> sails = new();
        BlockPos capstanAt;
        double length = 10;

        public Ship(ISubGridBody body, BlockFacing bow)
        {
            (Body, Bow) = (body, bow);
            Flying = body.Tags.ContainsKey(FlyingTag);
            if (body.Tags.TryGetValue(AnchorTag, out var a) && a.Split(';') is { Length: 4 } n)
            {
                double N(int i) => double.Parse(n[i], CultureInfo.InvariantCulture);
                anchor = (new Vec3d(N(0), N(1), N(2)), N(3));
            }
            Look();
        }

        public static Ship From(ISubGridBody body) =>
            body.Tags.TryGetValue(BowTag, out var code) && BlockFacing.FromCode(code) is { } bow ? new Ship(body, bow) : null;

        public bool HasEngine => Drive.All.Any(s => s.Propellers.Count > 0);
        public bool HasRudder => rudders.Count > 0;
        public bool HasSails => sails.Count > 0;
        public double Canvas => sails.Count == 0 ? 0 : sails.Average(s => s.Share);
        public bool CanFly => burners.Count > 0 && Body.Bags.Count > 0;
        public bool Anchored => anchor != null;
        /// <summary>Length of the anchor rope that is out, in blocks.</summary>
        public double AnchorRope => anchor?.Rope ?? 0;
        public double Lift => Body.Bags.Sum(b => b.LiftKg);
        public double MostLift => Body.Bags.Sum(b => b.MostLiftKg);
        public double Celsius => Body.Bags.Count == 0 ? Body.OutsideCelsius : Body.Bags.Max(b => double.IsNaN(b.Celsius) ? 0 : b.Celsius);
        public double Drag { get { var f = Forward; return -(Body.Drag.X * f.X + Body.Drag.Y * f.Y + Body.Drag.Z * f.Z); } }
        public double ShaftSpeed => shafts.Count == 0 ? 0 : shafts.Values.Max(s => Math.Abs(s.Speed));
        public Vec3d Forward => Body.DirectionToWorld(new Vec3d(Bow.Normali.X, 0, Bow.Normali.Z));

        void Look()
        {
            if (version == Body.BlocksVersion) return;
            version = Body.BlocksVersion;
            var cells = Body.GetBlockPositions();
            Drive = Shafts.Find(cells, Body.GetBlockCode);
            burners = new(); rudders = new(); sails = new(); capstanAt = null;
            int lo = int.MaxValue, hi = int.MinValue;
            foreach (var p in cells)
            {
                int along = Bow.Axis == EnumAxis.X ? p.X : p.Z;
                lo = Math.Min(lo, along); hi = Math.Max(hi, along);
                string c = Body.GetBlockCode(p.X, p.Y, p.Z);
                if (c == null || !c.StartsWith("horizonshulls:")) continue;
                if (c.StartsWith("horizonshulls:burner")) burners.Add(p);
                else if (c.StartsWith("horizonshulls:rudder")) rudders.Add(p);
                else if (c.StartsWith("horizonshulls:sail-")) sails.Add((p, c.Contains("-full-") ? 1 : c.Contains("-half-") ? .5 : 0));
                else if (c.StartsWith("horizonshulls:capstan")) capstanAt = p;
            }
            length = Math.Max(1, hi - lo + 1);
        }

        public IEnumerable<BlockPos> Sails => sails.Select(s => s.At).ToList();
        public void SetSail(BlockPos p, string state)
        {
            string side = Body.GetBlockCode(p.X, p.Y, p.Z).Split('-')[2];
            Body.SetBlock(p.X, p.Y, p.Z, $"horizonshulls:sail-{state}-{side}");
        }

        static Vec3d Middle(BlockPos p) => new(p.X + .5, p.Y + .5, p.Z + .5);

        // ------------------------------------------------------------ one step of 25 milliseconds

        public void Work(double dt, ICoreServerAPI api)
        {
            Look();
            var fwd = Forward;
            var v = Body.LinearVelocity;
            Speed = v.X * fwd.X + v.Y * fwd.Y + v.Z * fwd.Z;
            WindSpeed = Body.Wind.Length();
            WindAlong = WindSpeed < .01 ? 0 : (Body.Wind.X * fwd.X + Body.Wind.Z * fwd.Z) / WindSpeed;

            Rudder += GameMath.Clamp(Steer * RudderMost - Rudder, -1.1 * dt, 1.1 * dt);
            Heat(dt);
            var wash = Engines(dt, api.World.BlockAccessor);
            bool resting = Body.IsSleeping && Steer == 0 && !Back && Throttle == 0;
            if (!resting)
            {
                Rudders(wash, api.World.BlockAccessor);
                Oars();
            }
            Wind(dt, fwd);
            Anchor(dt);

            Body.SetSignal("rudder", Rudder);
            Body.SetSignal("flame", Flame);
            Body.SetSignal("vent", Vent);
            Body.SetSignal("steam", Drive.All.Count == 0 ? 0 : .15 + .85 * Math.Abs(steam));
            Body.SetSignal("brace", brace);
            Body.SetSignal("capstan", capstan);
            Body.SetSignal("fill", Body.Bags.Count == 0 ? 0 : GameMath.Clamp((Celsius - Body.OutsideCelsius) / 60, 0, 1));
        }

        bool UnderWater(Vec3d p, IBlockAccessor ba) => Body.SubmergedBlocks > 0 && ba.GetBlock(new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z), 0), BlockLayersAccess.Fluid).IsLiquid();

        // ------------------------------------------------------------ hot air

        /// <summary>
        /// The burner's governor. All it can do is open the gas valve or the vent at the top of the bag. It works out how warm the air would have to be
        /// for the ship to climb, sink or stay level, and gets there as fast as the flame and the vent allow. Too much weight or thin air, and it can't.
        /// </summary>
        void Heat(double dt)
        {
            Flame = Vent = 0;
            if (!CanFly) { if (Flying) SetFlying(false); return; }
            TooHeavy = Climb > 0 && MostLift < Body.Mass * 1.01;
            if (!Flying && Climb > 0 && !TooHeavy) SetFlying(true);

            double degrees;
            if (Flying)
            {
                Body.Wake();
                double y = Body.Position.Y, vy = Body.LinearVelocity.Y;
                if (Climb != 0) hold = double.NaN; else if (double.IsNaN(hold)) hold = y + vy * 1.8;      // level off softly
                double want = Climb > 0 ? 3 : Climb < 0 ? -2 : GameMath.Clamp((hold - y) * .4, -.8, .8);
                double eager = Climb > 0 ? 4 : Climb < 0 ? 2.5 : 1.2, most = Climb == 0 ? .3 : .8;         // a held key opens the valves wide
                if (Climb == 0) bias = GameMath.Clamp(bias + (want - vy) * dt * .05, -.2, .2);            // people, crates and wind the governor cannot weigh
                double lift = Body.Mass * (1 + bias + GameMath.Clamp(eager * (want - vy) / G, -most, most));
                degrees = (lift - Lift) / Math.Max(1, Body.Bags.Sum(b => b.LiftPerDegreeKg));
                bool down = Body.OnGround || Body.SubmergedBlocks > 2;
                landing = Climb < 0 && down ? landing + dt : 0;
                if (landing > .6) SetFlying(false);
            }
            else degrees = Body.Bags.Max(b => b.Celsius) > Body.OutsideCelsius + 3 ? -100 : 0;            // landed: let the hot air out and sit firmly

            double needs = Body.Bags.Sum(b => b.JoulesPerDegree), watts = needs * degrees / .5 + (Flying ? Body.Bags.Sum(b => b.LossWatts) : 0);
            Flame = GameMath.Clamp(watts / (BurnerPower * burners.Count), 0, 1);
            if (degrees < -.4) Vent = GameMath.Clamp(-degrees / 8, 0, 1);
            foreach (var bag in Body.Bags)
            {
                double share = bag.JoulesPerDegree / needs;
                if (Flame > 0) bag.AddHeat(BurnerPower * burners.Count * Flame * share * dt);
                if (Vent > 0) bag.Vent(.18 * Vent * dt);
            }
        }

        void SetFlying(bool on)
        {
            Flying = on;
            landing = bias = 0;
            hold = double.NaN;
            Body.SetTag(FlyingTag, on ? "1" : null);
            Body.Wake();
        }

        // ------------------------------------------------------------ steam engine, shafts and propellers

        /// <summary>Returns the stream of air behind every propeller: a rudder in it works even when the ship stands still.</summary>
        List<(Vec3d At, Vec3d Aft, double Speed)> Engines(double dt, IBlockAccessor ba)
        {
            var wash = new List<(Vec3d, Vec3d, double)>();
            steam += GameMath.Clamp(Throttle - steam, -.6 * dt, .6 * dt);
            Thrust = 0;
            const double D = PropellerSize;
            foreach (var shaft in Drive.All)
            {
                shafts.TryGetValue(shaft.Key, out var s);
                double w = s.Speed, load = 0, turns = w / GameMath.TWOPI * D;          // tip travel per turn times turns, blocks per second
                foreach (var (at, side, hand) in shaft.Propellers)
                {
                    var hub = Body.LocalToWorld(Middle(at)); var ahead = Body.DirectionToWorld(new Vec3d(side.Normali.X, side.Normali.Y, side.Normali.Z));
                    bool wet = UnderWater(hub, ba); double rho = wet ? 1000 : Body.AirDensity;
                    var u = Body.VelocityAt(hub) - (wet ? new Vec3d() : Body.Wind);
                    double inflow = u.X * ahead.X + u.Y * ahead.Y + u.Z * ahead.Z;
                    // Thrust and torque of a real two- to three-bladed propeller: less thrust the faster it already moves through the air.
                    double thrust = .13 * rho * D * D * Math.Abs(turns) * (turns - inflow / 1.25);
                    double torque = .085 * rho * D * D * D / GameMath.TWOPI * (turns * Math.Abs(turns) - inflow * Math.Abs(inflow) / (1.35 * 1.35) * (turns >= 0 ? 1 : -1));
                    load += torque;
                    if (Math.Abs(thrust) > 5)
                    {
                        Body.AddForce(ahead * thrust, hub);
                        Body.AddTorque(ahead * (-hand * torque));                     // whatever turns the air one way is itself pushed the other way
                        Thrust += thrust * (ahead.X * Forward.X + ahead.Y * Forward.Y + ahead.Z * Forward.Z);
                        double push = inflow * Math.Abs(inflow) + 2 * thrust / (rho * Math.PI * D * D / 4), stream = Math.Sign(push) * Math.Sqrt(Math.Abs(push)) - inflow;
                        wash.Add((hub, ahead * -1, stream));
                    }
                }
                double engines = 0;
                foreach (var _ in shaft.Engines) engines += steam * Math.Min(EngineTorque, EnginePower / Math.Max(1, Math.Abs(w)));
                double rub = (steam == 0 ? 3000 : 250) + 150 * shaft.Gears, inertia = Flywheel * shaft.Engines.Count + PropellerInertia * shaft.Propellers.Count;
                w += (engines - load) / inertia * dt;
                double slow = rub / inertia * dt;
                w = Math.Abs(w) <= slow ? 0 : w - Math.Sign(w) * slow;
                w = GameMath.Clamp(w, -38, 38);                                        // the governor shuts the valve before a shaft without a load flies apart
                double angle = s.Angle + w * dt;
                if (w == 0 && Math.Abs(angle) > 6000) angle %= GameMath.TWOPI;
                shafts[shaft.Key] = (w, angle);
                Body.SetSignal(shaft.Key, angle);
            }
            return wash;
        }

        // ------------------------------------------------------------ rudders, oars, sails, anchor

        /// <summary>How hard a flat board is pushed square to itself, for the angle it makes with the flow: rises steeply, then stalls.</summary>
        static double Board(double sin) => Math.Min(1.2, 3.0 * Math.Abs(sin)) * Math.Sign(sin);

        void Rudders(List<(Vec3d At, Vec3d Aft, double Speed)> wash, IBlockAccessor ba)
        {
            foreach (var p in rudders)
            {
                string code = Body.GetBlockCode(p.X, p.Y, p.Z);
                var side = BlockFacing.FromCode(code.Substring(code.LastIndexOf('-') + 1)).Normali;
                Vec3d aftL = new(-side.X, 0, -side.Z), portL = new(side.Z, 0, -side.X);
                var at = Body.LocalToWorld(new Vec3d(p.X + .5 + aftL.X * .5, p.Y + .5, p.Z + .5 + aftL.Z * .5));
                bool wet = UnderWater(at, ba);
                var flow = (wet ? new Vec3d() : Body.Wind) - Body.VelocityAt(at);
                foreach (var (hub, aft, stream) in wash)
                {
                    var d = at - hub; double behind = d.X * aft.X + d.Y * aft.Y + d.Z * aft.Z;
                    if (behind > 0 && behind < 5 && d.LengthSq() - behind * behind < 2.2 * 2.2) flow = flow + aft * (stream * .85);
                }
                double sin = Math.Sin(Rudder), cos = Math.Cos(Rudder);
                var n = Body.DirectionToWorld(new Vec3d(portL.X * cos - aftL.X * sin, 0, portL.Z * cos - aftL.Z * sin));
                double speed = flow.Length(); if (speed < .02) continue;
                double push = .5 * (wet ? 1000 : Body.AirDensity) * RudderArea * speed * speed * Board((flow.X * n.X + flow.Y * n.Y + flow.Z * n.Z) / speed);
                Body.AddForce(n * push, at);
            }
        }

        /// <summary>Two people with long oars: enough to creep away from a quay or to turn a boat that lies still.</summary>
        void Oars()
        {
            if (Body.SubmergedBlocks < 2) return;
            var f = Forward;
            if (Back) Body.AddForce(new Vec3d(f.X, 0, f.Z) * -2500);
            if (Steer != 0 && Math.Abs(Speed) < 2 && Math.Abs(Body.AngularVelocity.Y) < .25) Body.AddTorque(new Vec3d(0, Steer * 1200 * length / 2, 0));
            else if (Steer == 0 && Throttle == 0) Body.AddTorque(new Vec3d(0, -GameMath.Clamp(Body.AngularVelocity.Y * 20, -1, 1) * 1200 * length / 2, 0));     // held still in the water they stop a turn
        }

        void Wind(double dt, Vec3d fwd)
        {
            if (sails.Count == 0 || Canvas == 0) return;
            var port = Body.DirectionToWorld(new Vec3d(Bow.Normali.Z, 0, -Bow.Normali.X));
            double best = double.MinValue, turnTo = 0;
            Vec3d Push(Vec3d wind, double b, double area)
            {
                var n = fwd * Math.Cos(b) + port * Math.Sin(b);
                double w = wind.Length();
                return w < .02 ? new Vec3d() : n * (.5 * Body.AirDensity * area * w * w * Board((wind.X * n.X + wind.Y * n.Y + wind.Z * n.Z) / w));
            }
            var over = Body.Wind - Body.LinearVelocity;
            for (int a = -60; a <= 60; a += 10)                                        // the crew turns the yards to whatever pulls best
            {
                var f = Push(over, a * GameMath.DEG2RAD, 1);
                double ahead = f.X * fwd.X + f.Y * fwd.Y + f.Z * fwd.Z;
                if (ahead > best + 1e-6) (best, turnTo) = (ahead, a * GameMath.DEG2RAD);
            }
            brace += GameMath.Clamp(turnTo - brace, -.5 * dt, .5 * dt);
            if (Body.OnGround && Speed < .05) return;                                  // on dry land they let the sails flap
            foreach (var (p, share) in sails)
            {
                if (share == 0) continue;
                var at = Body.LocalToWorld(new Vec3d(p.X + .5, p.Y - 1.2 * share, p.Z + .5));
                var f = Push(Body.Wind - Body.VelocityAt(at), brace, SailArea * share);
                if (f.LengthSq() > 25) Body.AddForce(f, at);
            }
        }

        public Vec3d Hawse => Body.LocalToWorld(capstanAt == null ? Body.LocalCenterOfMass : new Vec3d(capstanAt.X + .5, capstanAt.Y, capstanAt.Z + .5));

        /// <summary>Lets the anchor fall straight down to the ground, or to the bottom of the water.</summary>
        public bool DropAnchor(IBlockAccessor ba, double longest)
        {
            var from = Hawse;
            var set = new BlockPos((int)Math.Floor(from.X), 0, (int)Math.Floor(from.Z), 0);
            for (int y = (int)Math.Floor(from.Y); y > from.Y - longest && y > 0; y--)
            {
                set.Y = y;
                var b = ba.GetBlock(set, BlockLayersAccess.Solid);
                if (b.CollisionBoxes is not { Length: > 0 }) continue;
                double rope = from.Y - (y + 1) + 1.5;
                anchor = (new Vec3d(from.X, y + 1, from.Z), rope);
                Body.SetTag(AnchorTag, string.Join(";", new[] { from.X, y + 1, from.Z, rope }.Select(n => n.ToString("0.###", CultureInfo.InvariantCulture))));
                Body.Wake();
                return true;
            }
            return false;
        }

        public void RaiseAnchor()
        {
            anchor = null;
            Body.SetTag(AnchorTag, null);
            Body.Wake();
        }

        void Anchor(double dt)
        {
            if (anchor is not { } a) { capstan *= Math.Exp(-dt); return; }
            capstan = Math.Min(12, capstan + 9 * dt);
            var from = Hawse; var pull = a.At - from; double dist = pull.Length(), over = dist - a.Rope;
            if (over <= 0 || dist < .01) return;
            pull = pull * (1 / dist);
            var v = Body.VelocityAt(from);
            double leaving = -(v.X * pull.X + v.Y * pull.Y + v.Z * pull.Z), force = Body.Mass * (4 * over + 2.5 * leaving);
            if (force > 1) Body.AddForce(pull * Math.Min(force, Body.Mass * 8), from);
        }

        /// <summary>Air between the underside and the ground or water below it, up to 200 blocks.</summary>
        public double Height(IBlockAccessor ba)
        {
            int low = int.MaxValue;
            foreach (var p in Body.GetBlockPositions()) low = Math.Min(low, p.Y);
            var com = Body.LocalCenterOfMass;
            var keel = Body.LocalToWorld(new Vec3d(com.X, low, com.Z));
            var bp = new BlockPos((int)Math.Floor(keel.X), (int)Math.Floor(keel.Y - 0.05), (int)Math.Floor(keel.Z), 0);
            for (int d = 0; d < 200 && bp.Y > 0; d++, bp.Y--)
            {
                var b = ba.GetBlock(bp, BlockLayersAccess.MostSolid);
                if (b.CollisionBoxes is { Length: > 0 } || ba.GetBlock(bp, BlockLayersAccess.Fluid).IsLiquid()) return Math.Max(0, keel.Y - (bp.Y + 1));
            }
            return 200;
        }
    }
}
