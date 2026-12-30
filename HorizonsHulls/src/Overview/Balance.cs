using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    /// <summary>All that is tied to a hull, and all that lies on it besides its blocks.</summary>
    public sealed class Tackle
    {
        /// <summary>Balloons first, then what hangs free below. The ropes count them from 0, the hull is -1.</summary>
        public readonly List<RigPart> Parts = new(); public int Balloons; public readonly List<RigRope> Ropes = new();
        /// <summary>Weights on the hull itself: ends of ropes, and what they pull with where the other end lies on something.</summary>
        public readonly List<(double Kg, Vec3d At)> Loads = new();
        /// <summary>A rope leads to the shore. It pulls, but it is no weight.</summary>
        public bool Moored;
    }

    /// <summary>
    /// Where a ship's weight pulls down and where she is held up, how she comes to lie because of it, and what one more weight would do. Works for a ship under way and for one that is still blocks. Docs: ship-overview-sums.
    /// </summary>
    public sealed class Balance
    {
        /// <summary>The burner's governor does not take off with less to spare: see Ship.TooHeavy.</summary>
        public const double Margin = 1.01;
        /// <summary>Less than this counts as level, in degrees.</summary>
        public const double Level = .7;
        public const int MostPieces = 16;

        public readonly ISubGridBody Hull; public readonly BlockFacing Bow; public readonly Frame Frame;
        /// <summary>In kilograms. Empty: structural blocks without container cargo. Cargo: contents inside containers. Load: what hangs on ropes, riders, and water that has come in.</summary>
        public double Empty, Cargo, Load, LiftNow, MostLift;
        /// <summary>What of that the rotors carry at most.</summary>
        public double MostRotors;
        public double Weighs => Empty + Cargo + Load;
        /// <summary>The middle of all weight and of all lift, with everything on ropes where it comes to rest.</summary>
        public Vec3d Weight = new(), Lift = new();
        /// <summary>
        /// What she hangs from. In one piece with her balloon that is the middle of her lift. A balloon on ropes holds her as if she hung from a lower spot, and not equally low along and across: X, Z and Y for leaning along x, HeldZ is the height for leaning along z.
        /// </summary>
        public Vec3d Held = new(); public double HeldZ;
        /// <summary>It has cloth that holds hot air, and a burner.</summary>
        public bool CanFly;
        public bool Moored => tackle.Moored;
        public IEnumerable<RigPart> Balloons => tackle.Parts.Take(tackle.Balloons);
        /// <summary>Which way up is, in her own space, when she hangs still in the air. And whether she hangs at all: her lift has to be above her weight.</summary>
        public Vec3d Aloft = new(0, 1, 0); public bool Hangs;
        public FloatState Water;
        /// <summary>Kilograms of cargo that she still carries on her lowest deck, stowed so that she stays level: until water comes in, or until she is top-heavy and falls over, whichever is first.</summary>
        public double WaterRoom { get; private set; }

        readonly Tackle tackle; readonly List<(double Kg, Vec3d At)> hung = new(), afloat = new();         // what pulls on the hull itself: in the air, with her own weight and bags, and on the water, without
        readonly double share;

        /// <param name="flying">Then the air in her bags is as warm as it takes. Otherwise it lifts what it lifts right now.</param>
        /// <param name="rotors">Every rotor that lifts: what it carries at most, and where.</param>
        public Balance(ISubGridBody hull, BlockFacing bow, Tackle tackle, bool flying, IReadOnlyList<(double Kg, Vec3d At)> rotors = null)
        {
            (Hull, Bow, Frame, this.tackle) = (hull, bow, Frame.Of(hull), tackle); int burners = Frame.Burners; var balloons = tackle.Parts.Take(tackle.Balloons).ToList();
            Cargo = Paper.Cargo(hull) + balloons.Sum(b => Paper.Cargo(b.Body));
            Empty = hull.Mass;
            LiftNow = HotAir.Of(hull).Sum(g => g.LiftKg) + balloons.Sum(b => HotAir.Of(b.Body).Sum(g => g.LiftKg)); MostLift = HotAir.Of(hull).Sum(g => g.MostLiftKg) + balloons.Sum(b => HotAir.Of(b.Body).Sum(g => g.MostLiftKg));
            foreach (var b in balloons) { Empty += b.Weighs; burners += Frame.Of(b.Body).Burners; } Empty = Math.Max(0, Empty - Cargo); foreach (var p in tackle.Parts.Skip(tackle.Balloons)) Load += p.Weighs; foreach (var (kg, _) in tackle.Loads) Load += kg;
            var bilge = Paper.Bilge(hull).ToList(); foreach (var (kg, _) in bilge) Load += kg; double bags = MostLift; MostRotors = Math.Max(0, rotors?.Sum(r => r.Kg) ?? 0); CanFly = bags > 0 && burners > 0 || MostRotors > 0;

            // In the air. All bags are equally warm, so each lifts by its size. Together they carry just what everything weighs.
            bool warm = flying && LiftNow > .5 * Weighs; double lifts = warm ? LiftNow : bags;
            // The rotors carry what they can, next to a balloon up to four fifths, and the balloon the rest.
            double turned = Math.Min(MostRotors, bags > 0 ? .8 * Weighs : Weighs); share = lifts > 0 ? (Weighs - turned) / lifts : 0; if (turned > 0) { foreach (var (kg, at) in rotors) hung.Add((-kg / MostRotors * turned, at)); LiftNow += flying ? turned : 0; MostLift += MostRotors; } double Of(IGasBag g) => warm ? g.LiftKg : g.MostLiftKg;
            hung.Add((hull.Mass, hull.WeightAt)); hung.AddRange(tackle.Loads); hung.AddRange(bilge); foreach (var g in HotAir.Of(hull)) hung.Add((-Of(g) * share, g.LocalCentre));
            foreach (var b in balloons) { b.Lifts = HotAir.Of(b.Body).Sum(Of); b.LiftAt = Middle(HotAir.Of(b.Body)); }
            if (CanFly) (Aloft, Hangs) = Rig.Rest(hung, tackle.Parts, tackle.Ropes, share);
            var down = new Vec3d(); var up = new Vec3d(); foreach (var (kg, at) in hung) if (kg > 0) down += at * kg; else up -= at * kg; foreach (var p in tackle.Parts) { down += p.Into(p.WeightAt) * p.Weighs; up += p.Into(p.LiftAt) * (p.Lifts * share); }
            Weight = down * (1 / Weighs); if (lifts > 0 || turned > 0) Lift = up * (1 / Weighs); (Held, HeldZ) = (Lift, Lift.Y);
            if (CanFly && Hangs && tackle.Parts.Count > 0)
            {   // A little weight moved to one side, first along x, then along z: how far she leans for it says how low she hangs.
                double some = Weighs * .05; var (x0, z0) = Lean(Aloft); Vec3d Pushed(double x, double z) => Rig.Rest(hung.Append((some, Weight + new Vec3d(x, 0, z))).Append((-some, Weight)).ToList(), tackle.Parts, tackle.Ropes, share).Up;
                double hx = .05 / Math.Max(1e-4, Lean(Pushed(1, 0)).X - x0), hz = .05 / Math.Max(1e-4, Lean(Pushed(0, 1)).Z - z0); Held = new Vec3d(Weight.X - hx * x0, Weight.Y + hx, Weight.Z - hz * z0); HeldZ = Weight.Y + hz;
                Rig.Rest(hung, tackle.Parts, tackle.Ropes, share);          // and back
            }

            // On the water. What a balloon on ropes has to spare, and what hangs below, pulls at the knots in the rail.
            afloat.AddRange(tackle.Loads); if (!flying) foreach (var g in HotAir.Of(hull)) if (g.LiftKg > 0) afloat.Add((-g.LiftKg, g.LocalCentre));
            for (int i = 0; i < tackle.Parts.Count; i++)
            {
                var p = tackle.Parts[i]; var knots = tackle.Ropes.Where(r => r.A == i && r.B == -1 || r.B == i && r.A == -1).Select(r => r.A == -1 ? r.AtA : r.AtB).ToList(); var at = p.Into(p.WeightAt); if (knots.Count > 0) { at = new Vec3d(); foreach (var k in knots) at += k * (1.0 / knots.Count); }
                afloat.Add((p.Weighs - (flying || i >= tackle.Balloons ? 0 : HotAir.Of(p.Body).Sum(g => g.LiftKg)), at));
            }
            Water = Hydrostatics.Settle(hull, afloat, hull.DirectionToLocal(new Vec3d(0, 1, 0)));
            var deck = Frame.Places(hull).Select(p => p.Y).OrderBy(y => y).ToList(); WaterRoom = Hydrostatics.Carries(hull, Water, deck.Count == 0 ? Frame.HullLow.Y + 1.5 : deck[deck.Count / 10] + .5);          // the hold is filled before the deck above it
        }

        /// <summary>The middle of all their hot air.</summary>
        static Vec3d Middle(IReadOnlyList<IGasBag> bags) { double all = bags.Sum(b => b.Volume); var sum = new Vec3d(); foreach (var b in bags) sum += b.LocalCentre * (b.Volume / Math.Max(1, all)); return sum; }

        // ------------------------------------------------------------ in the air

        /// <summary>The most she may weigh to take off, and what of that is left.</summary>
        public double MostTakeoff => MostLift / Margin;
        public double AirRoom => MostTakeoff - Weighs;

        /// <summary>
        /// She hangs like a lamp: the middle of her weight comes to lie straight below what she hangs from. So up is the way from the one to the other. The player's game asks this too: one formula in one place.
        /// </summary>
        public static (Vec3d Up, bool Hangs) Hanging(double weighs, Vec3d weight, Vec3d held, double heldZ, double kg, Vec3d at)
        {
            var g = kg == 0 || at == null ? weight : (weight * weighs + at * kg) * (1 / (weighs + kg)); double hx = held.Y - g.Y, hz = heldZ - g.Y; if (hx < .1 || hz < .1) return (new Vec3d(0, 1, 0), false);
            var up = new Vec3d((held.X - g.X) / hx, 1, (held.Z - g.Z) / hz); return (up * (1 / up.Length()), true);
        }

        /// <summary>The spot straight below that, seen from above. A load there never tips her further.</summary>
        public Vec3d Under => new(Held.X, Frame.HullLow.Y, Held.Z);

        // ------------------------------------------------------------ leaning

        /// <summary>The way she leans, as long as the tangent of the angle: x and z of the side that goes down.</summary>
        public static (double X, double Z) Lean(Vec3d up) => up.Y < .01 ? (99, 0) : (-up.X / up.Y, -up.Z / up.Y);
        public static double Degrees(Vec3d up) => Math.Acos(GameMath.Clamp(up.Y / up.Length(), -1, 1)) * GameMath.RAD2DEG;
        /// <summary>Bow up and leaning to starboard, both in degrees, less than nothing for the other way. As on the horizon dial.</summary>
        public static (double Pitch, double Heel) Angles(Vec3d up, BlockFacing bow) => (Math.Asin(GameMath.Clamp(up.X * bow.Normali.X + up.Z * bow.Normali.Z, -1, 1)) * GameMath.RAD2DEG, -Math.Asin(GameMath.Clamp(-up.X * bow.Normali.Z + up.Z * bow.Normali.X, -1, 1)) * GameMath.RAD2DEG);

        /// <summary>Which way up is on the water with one more weight, as long as it does not lean her much further than she leans now.</summary>
        public static Vec3d Afloat(Vec3d up, Vec3d flotation, IReadOnlyList<double> gives, double kg, Vec3d at)
        {
            var (x, z) = Lean(up); double mx = (at.X - flotation.X) * kg, mz = (at.Z - flotation.Z) * kg; x += gives[0] * mx - gives[2] * mz; z += gives[1] * mz - gives[2] * mx; double len = Math.Sqrt(1 + x * x + z * z); return new Vec3d(-x / len, 1 / len, -z / len);
        }

        /// <summary>How she lies with more aboard, worked out in full.</summary>
        public Vec3d With(bool air, double kg, Vec3d at) => kg == 0 ? (air ? Aloft : Water.Up) : air ? Hung(kg, at) : Loaded(kg, at).Up;
        FloatState Loaded(double kg, Vec3d at) => Hydrostatics.Settle(Hull, afloat.Append((kg, at)).ToList(), Water.Up);
        Vec3d Hung(double kg, Vec3d at)
        {
            if (tackle.Parts.Count == 0) return Hanging(Weighs, Weight, Held, HeldZ, kg, at).Up;
            double more = (Weighs + kg) / Weighs;
            lock (tackle)
            {
                var up = Rig.Rest(hung.Select(h => h.Kg < 0 ? (h.Kg * more, h.At) : h).Append((kg, at)).ToList(), tackle.Parts, tackle.Ropes, share * more).Up;
                Rig.Rest(hung, tackle.Parts, tackle.Ropes, share);
                return up;
            }
        }

        // ------------------------------------------------------------ hooks

        /// <summary>
        /// The block below the ship where one rope should be tied, and where on it: nearest to the spot straight below her lift. Beside says how far from that spot the knot is, in blocks. Null: there is none.
        /// </summary>
        public (BlockPos Cell, Vec3d Knot, double Beside)? Hook()
        {
            (BlockPos, Vec3d, double)? best = null; double least = double.MaxValue; var t = Under;
            foreach (var ((x, z), y) in Frame.Undersides)
            {
                double kx = GameMath.Clamp(t.X, x + .15, x + .85), kz = GameMath.Clamp(t.Z, z + .15, z + .85), off = Math.Sqrt((kx - t.X) * (kx - t.X) + (kz - t.Z) * (kz - t.Z)), mid = Math.Abs(x + .5 - t.X) + Math.Abs(z + .5 - t.Z);
                if (off + mid * 1e-3 >= least) continue; least = off + mid * 1e-3; best = (new BlockPos(x, (int)Math.Floor(y + 1e-3), z, 0), new Vec3d(kx, y - .08, kz), off);
            }
            return best;
        }

        /// <summary>Four blocks at the corners of the largest rectangle around that spot. A load that hangs evenly on all four pulls right there. Null: no such four.</summary>
        public List<(BlockPos Cell, Vec3d Knot)> Hooks()
        {
            var t = Under; var u = Frame.Undersides; if (u.Count < 4) return null; bool alongX = Bow.Axis == EnumAxis.X; int most = 0; (int, int, int, int) best = default;
            int Longest(bool x) => alongX == x ? Math.Max(2, (x ? Frame.HullHigh.X - Frame.HullLow.X : Frame.HullHigh.Z - Frame.HullLow.Z) * 2 / 3) : 64;
            IEnumerable<(int, int)> Pairs(double at, int lo, int hi, int longest) { for (int a = lo; a < at; a++) foreach (int b in new[] { (int)Math.Floor(2 * at - a - 1), (int)Math.Ceiling(2 * at - a - 1) }.Distinct()) if (b - a >= 2 && b - a <= longest && b < hi && Math.Abs((a + b + 1) * .5 - at) <= .35) yield return (a, b); }
            var across = Pairs(t.Z, Frame.HullLow.Z, Frame.HullHigh.Z, Longest(false)).ToList();
            foreach (var (x0, x1) in Pairs(t.X, Frame.HullLow.X, Frame.HullHigh.X, Longest(true))) foreach (var (z0, z1) in across)
                if ((x1 - x0) * (z1 - z0) > most && u.ContainsKey((x0, z0)) && u.ContainsKey((x1, z0)) && u.ContainsKey((x0, z1)) && u.ContainsKey((x1, z1))) (most, best) = ((x1 - x0) * (z1 - z0), (x0, x1, z0, z1));
            if (most == 0) return null; var (a0, a1, b0, b1) = best; double dx = t.X - (a0 + a1 + 1) * .5, dz = t.Z - (b0 + b1 + 1) * .5;
            return new[] { (a0, b0), (a1, b0), (a1, b1), (a0, b1) }.Select(c => (new BlockPos(c.Item1, (int)Math.Floor(u[c] + 1e-3), c.Item2, 0), new Vec3d(c.Item1 + .5 + dx, u[c] - .08, c.Item2 + .5 + dz))).ToList();
        }

        // ------------------------------------------------------------ ballast

        public enum Outcome { Level, Done, Short, NoPlace, TooHeavy, Unsound }

        /// <summary>
        /// Where some pieces of this weight bring her level: as few as will do. Each goes where it leaves the least lean, and at the end single ones are moved once more if that helps.
        /// </summary>
        public (Outcome Outcome, List<BlockPos> Places, Vec3d Up) Ballast(bool air, double kg, IReadOnlyList<BlockPos> places)
        {
            var into = new List<BlockPos>(); var up = air ? Aloft : Water.Up; double level = Math.Tan(Level * GameMath.DEG2RAD), room = air ? AirRoom : WaterRoom;
            if (air ? !Hangs : !Water.Floats || !Water.Stands) return (Outcome.Unsound, into, up); if (Degrees(up) < Level) return (Outcome.Level, into, up);
            if (kg > room) return (Outcome.TooHeavy, into, up); if (places.Count == 0) return (Outcome.NoPlace, into, up);
            static Vec3d Mid(BlockPos p) => new(p.X + .5, p.Y + .5, p.Z + .5); static double Size(Vec3d up) { var (x, z) = Lean(up); return x * x + z * z; }
            var sum = new Vec3d(); var free = new List<BlockPos>(places); var from = Water; bool enough = true; Vec3d All() => into.Count == 0 ? null : sum * (1.0 / into.Count);
            // On the water the quick sum holds near the way she lies, so after every piece it starts from how she lies then.
            Vec3d Try(Vec3d at, double more, Vec3d with, int had) => air ? Hanging(Weighs, Weight, Held, HeldZ, had * kg + more, had == 0 ? at : (with * (had * kg) + at * more) * (1 / (had * kg + more))).Up : Afloat(from.Up, from.Flotation, from.Gives, more, at);
            while (into.Count < MostPieces && free.Count > 0 && Size(up) > level * level)
            {
                if ((into.Count + 1) * kg > room) { enough = false; break; }
                BlockPos pick = null; double least = Size(up) * .98; var with = All(); foreach (var p in free) { double s = Size(Try(Mid(p), kg, with, into.Count)); if (s < least) (least, pick) = (s, p); }
                if (pick == null) break;
                into.Add(pick); free.Remove(pick); sum += Mid(pick); up = air ? With(true, into.Count * kg, All()) : (from = Loaded(into.Count * kg, All())).Up; if (!air && (!from.Floats || !from.Stands)) break;
            }
            for (int round = 0; round < 2 && into.Count > 1 && Size(up) > level * level * .04; round++) for (int i = 0; i < into.Count; i++)
            {
                var old = into[i]; var rest = (sum - Mid(old)) * (1.0 / (into.Count - 1)); BlockPos pick = null; double least = Size(up) * .8;
                foreach (var p in free) { double s = Size(air ? Try(Mid(p), kg, rest, into.Count - 1) : Afloat(Afloat(from.Up, from.Flotation, from.Gives, -kg, Mid(old)), from.Flotation, from.Gives, kg, Mid(p))); if (s < least) (least, pick) = (s, p); }
                if (pick == null) continue;
                free.Add(old); free.Remove(pick); into[i] = pick; sum += Mid(pick) - Mid(old); up = air ? With(true, into.Count * kg, All()) : (from = Loaded(into.Count * kg, All())).Up;
            }
            return (into.Count == 0 ? enough ? Outcome.NoPlace : Outcome.TooHeavy : Size(up) <= level * level ? Outcome.Done : enough ? Outcome.Short : Outcome.TooHeavy, into, up);
        }

        /// <summary>A single loaded container that can be relocated on deck to reduce lean without adding any ballast weight.</summary>
        public readonly record struct CargoMove(BlockPos From, BlockPos To, string Code, double TotalKg, double CargoKg, Vec3d Up);

        /// <summary>Finds whether moving one existing loaded container onto a reachable free deck cell meaningfully reduces lean.</summary>
        public CargoMove? ShiftCargo(bool air, IReadOnlyList<BlockPos> places)
        {
            var curUp = air ? Aloft : Water.Up; double curDeg = Degrees(curUp);
            if ((air ? !Hangs : !Water.Floats || !Water.Stands) || curDeg < Level || places == null || places.Count == 0 || Weighs < 1) return null;
            var boxes = Paper.Containers(Hull).Where(c => c.CargoKg >= 10.0).OrderByDescending(c => c.ShellKg + c.CargoKg).Take(16).ToList();
            if (boxes.Count == 0) return null;
            static Vec3d Mid(int x, int y, int z) => new(x + .5, y + .5, z + .5);
            static double Size(Vec3d up) { var (x, z) = Lean(up); return x * x + z * z; }

            // Fast linearized screen per container, keeping each container's best destination for exact verification.
            var candidates = new List<(double EstSize, int X, int Y, int Z, BlockPos To, string Code, double TotalKg, double CargoKg)>();
            foreach (var (cx, cy, cz, code, shellKg, cargoKg) in boxes)
            {
                double m = shellKg + cargoKg; if (m < 10) continue;
                var from = Mid(cx, cy, cz);
                BlockPos bestTo = null; double bestSize = Size(curUp) * .92;
                foreach (var p in places)
                {
                    if (p.X == cx && p.Y == cy && p.Z == cz) continue;
                    var to = Mid(p.X, p.Y, p.Z);
                    Vec3d est;
                    if (air)
                    {
                        var h = Hanging(Weighs, Weight + (to - from) * (m / Weighs), Held, HeldZ, 0, null);
                        if (!h.Hangs) continue;
                        est = h.Up;
                    }
                    else est = Afloat(Afloat(Water.Up, Water.Flotation, Water.Gives, -m, from), Water.Flotation, Water.Gives, m, to);
                    double s = Size(est);
                    if (s < bestSize) { bestSize = s; bestTo = p; }
                }
                if (bestTo != null) candidates.Add((bestSize, cx, cy, cz, bestTo, code, m, cargoKg));
            }
            if (candidates.Count == 0) return null;

            CargoMove? winner = null; double winDeg = curDeg;
            foreach (var cand in candidates.OrderBy(c => c.EstSize).Take(3))
            {
                var from = Mid(cand.X, cand.Y, cand.Z); var to = Mid(cand.To.X, cand.To.Y, cand.To.Z);
                Vec3d exactUp;
                if (air)
                {
                    if (tackle.Parts.Count == 0)
                    {
                        var h = Hanging(Weighs, Weight + (to - from) * (cand.TotalKg / Weighs), Held, HeldZ, 0, null);
                        if (!h.Hangs) continue;
                        exactUp = h.Up;
                    }
                    else
                    {
                        (Vec3d Up, bool Hangs) moved;
                        lock (tackle)
                        {
                            moved = Rig.Rest(hung.Append((-cand.TotalKg, from)).Append((cand.TotalKg, to)).ToList(), tackle.Parts, tackle.Ropes, share);
                            Rig.Rest(hung, tackle.Parts, tackle.Ropes, share);
                        }
                        if (!moved.Hangs) continue;
                        exactUp = moved.Up;
                    }
                }
                else
                {
                    var moved = Hydrostatics.Settle(Hull, afloat.Append((-cand.TotalKg, from)).Append((cand.TotalKg, to)).ToList(), Water.Up);
                    if (!moved.Floats || !moved.Stands || moved.Fills) continue;
                    exactUp = moved.Up;
                }
                double deg = Degrees(exactUp);
                if (deg < winDeg)
                {
                    winDeg = deg;
                    winner = new CargoMove(new BlockPos(cand.X, cand.Y, cand.Z, 0), cand.To, cand.Code, cand.TotalKg, cand.CargoKg, exactUp);
                }
            }
            if (winner == null) return null;
            bool helpful = winDeg < Level || (winDeg < curDeg * .75 && curDeg - winDeg >= .4);
            return helpful ? winner : null;
        }
    }
}
