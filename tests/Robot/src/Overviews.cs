using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using AtlasCore.Physics;
using HorizonsHulls;
using HorizonsHulls.Overview;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using HullsHarbour;

namespace HullsRobot
{
    /// <summary>The ship overview: what it says she weighs is what she weighs, what it says she does is what she then does, and whoever follows it gets her level.</summary>
    public sealed partial class Robot
    {
        OverviewYard Over => sapi.ModLoader.GetModSystem<OverviewYard>();
        static Vec3d UpIn(ISubGridBody b) => b.DirectionToLocal(new Vec3d(0, 1, 0));
        static string Say(Vec3d v) => FormattableString.Invariant($"{v.X:0.00} {v.Y:0.00} {v.Z:0.00}");
        static string Says(Vec3d up, BlockFacing bow) { var (p, r) = Balance.Angles(up, bow); return FormattableString.Invariant($"{Balance.Degrees(up):0.00} degrees (bow {p:+0.00;-0.00} up, {r:+0.00;-0.00} to starboard)"); }
        /// <summary>Between two ways of lying, in degrees.</summary>
        static double Between(Vec3d a, Vec3d b) => Math.Acos(GameMath.Clamp(a.Dot(b) / a.Length() / b.Length(), -1, 1)) * GameMath.RAD2DEG;
        /// <summary>The way she lies in the middle of her swinging. She swings like a lamp, once in about 30 seconds, and it takes minutes to die down: so from one far end to the same one some swings later.</summary>
        Vec3d Rests(Ship s, double most = 260)
        {
            var all = new List<Vec3d>(); Run(most, () => { Both(s); all.Add(UpIn(s.Body)); }); double bx = s.Bow.Normali.X, bz = s.Bow.Normali.Z; double Nose(int i) => all[i].X * bx + all[i].Z * bz; var tops = new List<int>();
            for (int i = 60; i < all.Count - 60; i++) { bool top = true; for (int k = i - 60; k <= i + 60 && top; k += 4) top = Nose(k) <= Nose(i); if (top && (tops.Count == 0 || i - tops[^1] > 120)) tops.Add(i); }
            int from = tops.Count > 1 ? tops[0] : 0, to = tops.Count > 1 ? tops[^1] : all.Count; var sum = new Vec3d(); for (int i = from; i < to; i++) sum.Add(all[i]); return sum * (1 / sum.Length());
        }

        /// <summary>What a block of this kind weighs, by its material and its size.</summary>
        double Kg(string code) { var b = sapi.World.GetBlock(new AssetLocation(code)); return AtlasCore.Physics.Weights.Of(b, b.CollisionBoxes); }
        /// <summary>What a ship's blocks weigh and where the middle of that is, added up block by block and not by the physics.</summary>
        (double Kg, Vec3d At, int Count) ByHand(ISubGridBody b)
        {
            double kg = 0; var sum = new Vec3d(); int n = 0;
            foreach (var p in b.GetBlockPositions())
            {
                var block = sapi.World.GetBlock(new AssetLocation(b.GetBlockCode(p.X, p.Y, p.Z))); double own = Kg(block.Code.ToString());
                kg += own; sum += new Vec3d(p.X + .5, p.Y + .5, p.Z + .5) * own; n++;
            }
            return (kg, sum * (1 / kg), n);
        }

        /// <summary>Free places on deck, the one furthest out on that side first.</summary>
        List<BlockPos> Out(Ship s, double x, double z) { var all = Frame.Of(s.Body).Places(s.Body).ToList(); double mx = all.Average(p => p.X), mz = all.Average(p => p.Z); return all.OrderByDescending(p => (p.X - mx) * x + (p.Z - mz) * z).ToList(); }

        /// <summary>Back to sixty blocks up, balloon and all: over the minutes she drifts off the height she holds, and on the ground or at her ceiling she would tell nothing.</summary>
        void Lower(Ship s, double to = 60)
        {
            if (!s.Flying) Up(s, to); double by = s.Height(sapi.World.BlockAccessor) - to; if (Math.Abs(by) > 15) foreach (var b in new List<ISubGridBody>(s.Balloons) { s.Body }) { Place(b, b.Position.AddCopy(0, -by, 0)); b.LinearVelocity = new Vec3d(); } Run(20, () => Both(s));
        }

        IEnumerable<double> OverAir(bool roped)
        {
            string which = roped ? "balloon on ropes" : "airship"; const double most = 1;
            Clear(); Blow(_ => new Vec3d()); yield return .2; var s = Flyer(66, h.Surface + 1, 0, 1.3, roped); var b = s.Body; double took = Up(s, 60); Run(30, () => Both(s)); yield return .05;
            var r = Over.Report(s); var bow = s.Bow; Log($"{which}: {r.Blocks} blocks, {took:0} s to go up, empty {r.Empty:0} kg, load {r.Load:0.0}, lifts {r.LiftNow:0} of {r.MostLift:0}, most at takeoff {r.MostTakeoff:0}, left {r.Left(true):0}, {r.Outside:0.0} C, keel {r.Height:0.0} above the sea; {string.Join(", ", r.KindCodes.Zip(r.KindCounts, r.KindKg).Select(k => $"{k.Second} {k.First.Split(':')[1]} {k.Third:0} kg"))}");
            // weight and its middle, counted from the blocks. A balloon on ropes sways, so there the middle of its swaying counts
            double kg = 0; int count = 0; var hands = s.Balloons.Prepend(b).Select(x => (Body: x, Hand: ByHand(x))).ToList(); foreach (var x in hands) { kg += x.Hand.Kg; count += x.Hand.Count; } Vec3d Hand() { var sum = new Vec3d(); foreach (var (x, (k, at, _)) in hands) sum += (x == b ? at : b.WorldToLocal(x.LocalToWorld(at))) * k; return sum * (1 / kg); }
            var middle = new Vec3d(); int looks = roped ? 240 : 1; for (int i = 0; i < looks; i++) { if (roped) Run(.5, () => Both(s)); middle += Hand() * (1.0 / looks); } r = Over.Report(s);
            Check($"{which}: it weighs what its blocks weigh, and the middle of it is where they say", Math.Abs(r.Empty - kg) < .5 && ((Vec3d)r.Weight).DistanceTo(middle) < (roped ? .1 : .01) && r.Blocks == count, $"{r.Empty:0.0} kg, by hand {kg:0.0}; at {Say(r.Weight)}, by hand {Say(middle)}; {r.Blocks} of {count} blocks");
            // lift from the size of the bags alone
            double Air(double c, double up) => 101325 * Math.Exp(-up * 25 / 8400) / (287.05 * (c + 273.15)); double lift = 0; var pull = new Vec3d(); int cells = 0;
            foreach (var x in s.Balloons.Prepend(b)) foreach (var g in x.Bags) { double up = x.Position.Y - sapi.World.SeaLevel, l = g.Volume * (Air(x.OutsideCelsius, up) - Air(120, up)); lift += l; foreach (var (cx, cy, cz) in g.Space) { pull += new Vec3d(cx + .5, cy + .5, cz + .5); cells++; } }
            var spot = pull * (1.0 / cells); if (roped) { var ball = s.Balloons[0]; var at = spot; spot = new Vec3d(); for (int i = 0; i < 240; i++) { Run(.5, () => Both(s)); spot += b.WorldToLocal(ball.LocalToWorld(at)) * (1 / 240.0); } r = Over.Report(s); }
            Check($"{which}: the most it lifts, and where", Math.Abs(r.MostLift / lift - 1) < .01 && ((Vec3d)r.Lift).DistanceTo(spot) < (roped ? .15 : .01), $"{r.MostLift:0} kg, by hand {lift:0} from {cells} blocks of hot air; at {Say(r.Lift)}, by hand {Say(spot)}"); yield return .05;
            var rests = Rests(s); Check($"{which}: how it hangs", r.Hangs && Between(rests, r.Aloft) < most, $"hangs {Says(rests, bow)}, the window says {Says(r.Aloft, bow)}"); yield return .05;

            // one crate as far out as one gets
            Lower(s);
            string crate = "horizonshulls:planking-oak"; double each = Kg(crate); var far = Out(s, -1, .6)[0]; var told = r.With(true, each, new Vec3d(far.X + .5, far.Y + .5, far.Z + .5)); b.SetBlock(far.X, far.Y, far.Z, crate); Run(60, () => Both(s)); r = Over.Report(s); rests = Rests(s); double lean = Balance.Degrees(rests);
            Check($"{which}: a crate off centre, asked before and after", Between(rests, r.Aloft) < most && Between(told, r.Aloft) < .1 && lean > .5, $"{each:0} kg at {far}: hangs {Says(rests, bow)}, the window says {Says(r.Aloft, bow)}, and before the crate was there {Says(told, bow)}"); yield return .05;
            Lower(s); // ballast where the window says
            foreach (float piece in new[] { (float)Kg(crate), (float)Kg("horizonshulls:steersman-east") })
            {
                var had = b.GetBlockPositions().ToHashSet(); var tell = Over.Places(Gather.Of(atlas, s), new OverviewAsk { Piece = piece, Air = true }); var into = Enumerable.Range(0, tell.Cells.Length / 3).Select(i => new BlockPos(tell.Cells[i * 3], tell.Cells[i * 3 + 1], tell.Cells[i * 3 + 2], 0)).ToList();
                foreach (var p in into) b.SetBlock(p.X, p.Y, p.Z, piece == (float)Kg(crate) ? crate : "horizonshulls:steersman-east"); Run(60, () => Both(s)); rests = Rests(s); double left = Balance.Degrees(rests);
                Check($"{which}: ballast of {piece:0} kg where the window says brings it level", tell.Outcome == Balance.Outcome.Done && left < 1 && Between(rests, tell.Up) < most, $"{into.Count} at {string.Join(", ", into.Select(p => $"{p.X} {p.Y} {p.Z}"))}: from {lean:0.00} to {left:0.00} degrees, said {Balance.Degrees(tell.Up):0.00}, {tell.Outcome}"); foreach (var p in into) b.SetBlock(p.X, p.Y, p.Z, null); Run(20, () => Both(s)); yield return .05;
            }
            b.SetBlock(far.X, far.Y, far.Z, null); foreach (var p in Gather.Of(atlas, s).Ballast(true, Kg(crate), Frame.Of(b).Places(b)).Places) b.SetBlock(p.X, p.Y, p.Z, crate); Run(60, () => Both(s)); yield return .05;

            // level now. A load on one rope, at the hook point and beside it
            foreach (double beside in new[] { 0.0, 3 })
            {
                Lower(s);
                r = Over.Report(s); var bal = Gather.Of(atlas, s); if (bal.Hook() is not { } hook) { Check($"{which}: there is a hook point", false, $""); break; }
                var cell = hook.Cell; var knot = hook.Knot; if (beside > 0) { var near = bal.Frame.Undersides.OrderBy(u => Math.Abs(u.Key.X + .5 - hook.Knot.X - beside) + Math.Abs(u.Key.Z + .5 - hook.Knot.Z)).First(); cell = new BlockPos(near.Key.X, (int)near.Value, near.Key.Z, 0); knot = new Vec3d(near.Key.X + .5, near.Value - .08, near.Key.Z + .5); }
                double high = s.Height(sapi.World.BlockAccessor), weighed = r.Load; var said = r.With(true, Kg("game:planks-aged-ud"), knot); var load = Load(b.LocalToWorld(knot).AddCopy(0, -6, 0), (0, 0, 0, "planks-aged-ud")); var top = new Vec3d(.5, 1, .5); Place(load, load.Position + (b.LocalToWorld(knot).AddCopy(0, -4.98, 0) - load.LocalToWorld(top))); load.LinearVelocity = b.LinearVelocity.Clone();
                bool enough = r.Left(true) > load.Mass; var rope = atlas.AddRope(Flax(), RopeEnd.ToBody(b.Id, knot, cell), RopeEnd.ToBody(load.Id, top, new BlockPos(0, 0, 0, 0)), 5, 5); rests = Rests(s, 150); r = Over.Report(s); lean = Balance.Degrees(rests);
                Check($"{which}: half a tonne on a rope {(beside == 0 ? "at the hook point" : "three blocks beside it")}", (beside == 0 ? lean < 1 && hook.Beside < .5 : lean > 1) && Between(rests, r.Aloft) < most && Between(said, r.Aloft) < .3 && Math.Abs(r.Load - weighed - load.Mass) < 5, $"block {cell}, {hook.Beside:0.00} beside the spot; enough lift for it {enough}; hangs {Says(rests, bow)}, the window says {Says(r.Aloft, bow)}, before it hung there {Says(said, bow)}; load now {r.Load:0} kg, {high:0} up before and {s.Height(sapi.World.BlockAccessor):0} after"); atlas.RemoveRope(rope.Id); atlas.RemoveBody(load.Id); Run(40, () => Both(s)); yield return .05;
            }
            // four ropes from the four hooks to one ring below
            Lower(s); var set = Gather.Of(atlas, s).Hooks(); if (set == null) Check($"{which}: there are four hooks", false, $"");
            else
            {
                var ring = new Vec3d(); foreach (var (_, k) in set) ring += k * .25; double level = Balance.Degrees(Over.Report(s).Aloft); ring.Y -= 6; var load = Load(b.LocalToWorld(ring), (0, 0, 0, "planks-aged-ud")); var top = new Vec3d(.5, 1, .5); Place(load, load.Position + (b.LocalToWorld(ring) - load.LocalToWorld(top))); load.LinearVelocity = b.LinearVelocity.Clone();
                foreach (var (cell, k) in set) { double len = k.DistanceTo(ring) + .02; atlas.AddRope(Flax(), RopeEnd.ToBody(b.Id, k, cell), RopeEnd.ToBody(load.Id, top, new BlockPos(0, 0, 0, 0)), len, len); } rests = Rests(s, 150); r = Over.Report(s); var pulls = atlas.Ropes.Where(q => q.A.BodyId == load.Id || q.B.BodyId == load.Id).Select(q => q.Tension / 9.81).ToList();
                Check($"{which}: half a tonne on four ropes from the four hooks", Balance.Degrees(rests) < 1 && Between(rests, r.Aloft) < most && pulls.Count == 4 && pulls.Min() > 60, $"hooks at {string.Join(", ", set.Select(q => $"{q.Cell.X} {q.Cell.Y} {q.Cell.Z}"))}; {level:0.00} degrees before, hangs {Says(rests, bow)}, the window says {Says(r.Aloft, bow)}; the ropes pull {string.Join(", ", pulls.Select(q => q.ToString("0")))} kg"); yield return .05;
            }
            Clear(); yield return .1;
        }
    }
}

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>How high the water stands on a body: from its lowest corner up to the surface of the pool.</summary>
        double Draws(ISubGridBody b) { double low = double.MaxValue; foreach (var p in b.GetBlockPositions()) for (int i = 0; i < 8; i++) low = Math.Min(low, b.LocalToWorld(new Vec3d(p.X + (i & 1), p.Y + (i >> 1 & 1), p.Z + (i >> 2))).Y); return h.Surface + 7 / 8.0 - low; }

        /// <summary>An airship lies on the water and cools down, crates on one side: how she leans, second by second. Only told.</summary>
        IEnumerable<double> Tipping()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; foreach (bool cold in new[] { false, true }) { var s = Flyer(66, h.Surface, 0, 1.3, false, cold); var b = s.Body; void Tell(double t) { var m = (b as AtlasCore.Physics.SubGridBody).Map; Log($"TIP {t:0} s: leans {Balance.Degrees(UpIn(b)):0.0}, lift {b.Bags.Sum(q => q.LiftKg):0} of {b.Mass:0} kg, height {b.LocalToWorld(new Vec3d()).Y - h.Surface:0.00}, turning {b.AngularVelocity.Length() * 57.3:0.0} degrees a second, moving {b.LinearVelocity.X:0.0} {b.LinearVelocity.Y:0.0} {b.LinearVelocity.Z:0.0}, under water {b.SubmergedBlocks:0.0}, rooms {m.Basins.Count} of {m.Basins.Sum(q => q.Volume):0} with {m.Basins.Sum(q => q.Water):0.0}, asleep {b.IsSleeping}"); }
                for (int i = 0; i < 10; i++) { Run(4); Tell(i * 4 + 4); } var far = Out(s, -.3, 1).Take(3).ToList(); foreach (var p in far) b.SetBlock(p.X, p.Y, p.Z, "game:planks-aged-ud"); for (int i = 0; i < 20; i++) { Run(3); Tell(100 + i * 3 + 3); } Clear(); yield return .3; }
        }

        IEnumerable<double> OverWater()
        {
            foreach (string which in new[] { "boat", "airship", "balloon on ropes" })
            {
                Clear(); Blow(_ => new Vec3d()); yield return .2; bool boat = which == "boat"; var s = boat ? Launch(50, -6, 7, out _) : Flyer(66, h.Surface, 0, 1.3, which != "airship"); var b = s.Body; var bow = s.Bow; Run(40); var r = Over.Report(s); double draws = Draws(b); var rests = UpIn(b);
                Check($"{which}: how deep it lies, and how", Math.Abs(r.Draught - draws) < .08 && Between(rests, r.Up) < (which == "balloon on ropes" ? 1.6 : 1) && r.Floats && r.Stands && r.Afloat, $"{b.Mass:0} kg, draught {draws:0.00}, the window says {r.Draught:0.00}, freeboard {r.Freeboard:0.00}; lies {Says(rests, bow)}, the window says {Says(r.Up, bow)}; room for {r.Left(false):0} kg"); yield return .05;
                // crates on one side
                const string plank = "game:planks-aged-ud"; double each = Kg(plank); var far = Out(s, -.3, 1).Take(which == "balloon on ropes" ? 4 : boat ? 2 : 3).ToList(); foreach (var p in far) { b.SetBlock(p.X, p.Y, p.Z, plank); Run(boat ? 10 : 45); } Run(boat ? 50 : 150); r = Over.Report(s); /* one after the other, as a crew would: under a high balloon she swings for minutes, and all at once could tip her over */ rests = UpIn(b); draws = Draws(b); double lean = Balance.Degrees(rests);
                Check($"{which}: and with cargo on one side", Math.Abs(r.Draught - draws) < .1 && Between(rests, r.Up) < 1 && lean > 1, $"{far.Count} crates of {each:0} kg at {string.Join(", ", far.Select(p => $"{p.X} {p.Y} {p.Z}"))}: lies {Says(rests, bow)}, the window says {Says(r.Up, bow)}; draught {draws:0.00} and {r.Draught:0.00}"); yield return .05;
                float piece = (float)Kg(plank); var clock = Stopwatch.StartNew(); var tell = Over.Places(Gather.Of(atlas, s), new OverviewAsk { Piece = piece }); double took = clock.Elapsed.TotalMilliseconds; var into = Enumerable.Range(0, tell.Cells.Length / 3).Select(i => new BlockPos(tell.Cells[i * 3], tell.Cells[i * 3 + 1], tell.Cells[i * 3 + 2], 0)).ToList(); foreach (var p in into) b.SetBlock(p.X, p.Y, p.Z, plank); Run(60); rests = UpIn(b);
                Check($"{which}: ballast on the water brings it level", tell.Outcome == Balance.Outcome.Done && Balance.Degrees(rests) < 1, $"{into.Count} of {piece:0} kg at {string.Join(", ", into.Select(p => $"{p.X} {p.Y} {p.Z}"))}: from {lean:0.00} to {Balance.Degrees(rests):0.00} degrees, said {Balance.Degrees(tell.Up):0.00}, {tell.Outcome}, in {took:0.0} ms"); yield return .05;
                if (!boat) continue;
                // the last ton: with what it says there is room for she stays dry, with more she fills
                Clear(); s = Launch(50, -6, 7, out _); b = s.Body; b.SetBlock(-12, 0, 0, "horizonshulls:planking-oak"); Run(20); r = Over.Report(s); Check("boat: with her stern closed the rim is what counts", Math.Abs(r.Freeboard + r.Draught - 2) < .15, $"draught {r.Draught:0.00} and freeboard {r.Freeboard:0.00} of a hull two blocks high");          // the harbour builds her open at the stern
                var deck = Frame.Of(b).Places(b).OrderBy(p => Math.Abs(p.X + .5 - r.Flotation.X) + Math.Abs(p.Z + .5 - r.Flotation.Z)).ToList(); const string heavy = "game:metalblock-new-plain-iron"; double m0 = b.Mass; b.SetBlock(deck[0].X, deck[0].Y, deck[0].Z, heavy); double one = b.Mass - m0; b.SetBlock(deck[0].X, deck[0].Y, deck[0].Z, null); int n = (int)(r.Left(false) / one), up = 0; double room = r.Left(false);
                void Stow() { var q = Over.Report(s); var p = deck.Where(d => b.GetBlockCode(d.X, d.Y, d.Z) == null).OrderBy(d => Balance.Degrees(q.With(false, one, new Vec3d(d.X + .5, d.Y + .5, d.Z + .5)))).First(); b.SetBlock(p.X, p.Y, p.Z, heavy); up++; }          // always where it leans her least
                // one after the other: a hull that drops deeper all at once dips its rim. As long as the window says she stays upright and dry she does, and lies the way it says
                double worst = 0; int bad = 0; string last = ""; r = Over.Report(s); while (up < n + 4) { Stow(); r = Over.Report(s); if (!r.Stands || r.Fills || !r.Floats) break; Run(12); double off = Between(UpIn(b), Over.Report(s).Up); worst = Math.Max(worst, off); if (Tilt(b) > 15 || Inside(b) > .01) bad++; last = FormattableString.Invariant($"{up} of them make her lean {Tilt(b):0.0}, freeboard {r.Freeboard:0.00}"); }
                Check("boat: loaded piece by piece she stays upright and dry as long as the window says so", bad == 0 && worst < 1.5 && (up - 1) * one > room * .6, $"blocks of iron, {one:0} kg each, room for {room:0} kg of level cargo; {last}; never more than {worst:0.00} degrees from what the window says"); yield return .05;
                string says = !r.Stands ? "falls over" : r.Fills ? "fills up" : "sinks"; Run(60); Check("boat: and with the one too many she does what it says", up <= n + 4 && (r.Stands ? Inside(b) > 1 : Tilt(b) > 25 || Inside(b) > 1), $"number {up}: it says she {says}; a minute later she leans {Tilt(b):0} degrees with {Inside(b):0.0} blocks of water inside"); yield return .05;
                // iron up the mast
                Clear(); s = Launch(50, -6, 7, out _); b = s.Body; Run(20); var mast = b.GetBlockPositions().Where(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:log")).OrderByDescending(p => p.Y).First(); var was = Over.Report(s); int iron = 0; for (; iron < 6 && Over.Report(s).Stands; iron++) b.SetBlock(mast.X, mast.Y + 1 + iron, mast.Z, "game:metalblock-new-plain-iron"); r = Over.Report(s); Run(1); b.AngularVelocity = new Vec3d(.05, 0, 0); Run(60); double over = Tilt(b);
                Check("boat: iron at the top of the mast, and the window says she does not stay upright", was.Stands && !r.Stands && over > 25, $"with {iron} blocks up there; pushed a little she leans {over:0} degrees a minute later"); yield return .05;
            }
            Clear(); yield return .1;
        }

        // the same ship before and after casting off, and one that cannot go
        IEnumerable<double> OverBuilds()
        {
            Blow(_ => new Vec3d()); yield return .2;
            foreach (string which in new[] { "boat", "airship", "balloon on ropes" })
            {
                Clear(); bool boat = which == "boat"; var c = boat ? At(50, -6) : new BlockPos(h.O.X + 74, h.Surface, h.O.Z, 0); if (boat) h.Boat(c, 7); else h.Airship(c, 1.3, 0, which != "airship"); var cap = c.AddCopy(boat ? 5 : 6, 1, 0); Run(.1); long version = atlas.GetAllBodies().Count;
                var helm = Around(cap, "helm"); var build = Gather.Take(sapi, atlas, helm, out var why); var was = build == null ? null : Over.Report(build); if (was == null) { Check($"{which}: can be weighed before it is launched", false, $"{why}"); continue; }
                bool untouched = atlas.GetAllBodies().Count == version && sapi.World.BlockAccessor.GetBlock(helm).Code.Path.StartsWith("helm") && build.Capstan.Equals(cap); if (!yard.CastOff(null, cap, out var s)) { Check($"{which}: casts off", false, $""); continue; } s.RaiseAnchor(); Run(.05); var now = Over.Report(s);
                Vec3d Moved(Spot p) { var w = new Vec3d((double)p.X + build.Origin.X, (double)p.Y + build.Origin.Y, (double)p.Z + build.Origin.Z); return new Vec3d(w.X - cap.X, w.Y - cap.Y, w.Z - cap.Z); }           // the ship counts from her capstan, the build from the block that was clicked
                double off = Moved(was.Weight).DistanceTo(now.Weight), lift = was.CanFly ? Moved(was.Lift).DistanceTo(now.Lift) : 0, held = was.CanFly ? Moved(was.Held).DistanceTo(now.Held) : 0; string Size(OverviewReport q) => string.Join("x", Enumerable.Range(0, 3).Select(i => (q.Hull[i + 3] - q.Hull[i]).ToString("0"))) + " and " + string.Join("x", Enumerable.Range(0, 3).Select(i => (q.All[i + 3] - q.All[i]).ToString("0")));
                Check($"{which}: weighed as blocks it is the ship it becomes", untouched && was.Blocks == now.Blocks && Math.Abs(was.Weighs - now.Weighs) < .5 && off < (which == "balloon on ropes" ? .02 : .001) && lift < .03 && held < .3 && Math.Abs(was.MostLift - now.MostLift) < now.MostLift * .01 + .1 && (which == "balloon on ropes" || Size(was) == Size(now)) && Between(was.Leans(false), now.Leans(false)) < .3 && Math.Abs(was.Draught - now.Draught) < .05 && (!was.CanFly || Between(was.Aloft, now.Aloft) < .3) && was.Bow == now.Bow,
                    $"{was.Blocks} and {now.Blocks} blocks, {was.Weighs:0.0} and {now.Weighs:0.0} kg, lift {was.MostLift:0} and {now.MostLift:0}, middle of weight {off:0.000} apart, of lift {lift:0.000}, hangs from {held:0.00} apart; {Size(was)}, {Size(now)}; in the air {Says(was.Aloft, s.Bow)} and {Says(now.Aloft, s.Bow)}, on the water {Says(was.Up, s.Bow)} and {Says(now.Up, s.Bow)}, draught {was.Draught:0.00} and {now.Draught:0.00}, bow {was.Bow}"); yield return .05;
            }
            // without helm or capstan it can still be looked over, and nothing at all is refused
            Clear(); var bare = At(50, -6); h.Boat(bare, 7, false); var b2 = Gather.Take(sapi, atlas, bare, out _); var r2 = b2 == null ? null : Over.Report(b2); Check("a hull without helm and capstan can be weighed too", r2 is { Blocks: > 50, Floats: true, CanFly: false } && b2.Capstan == null, $"{r2?.Blocks} blocks, {r2?.Weighs:0} kg"); Check("where nothing is, there is nothing to weigh", Gather.Take(sapi, atlas, bare.AddCopy(0, 20, 0), out var none) == null && none != null, $"{none}");
            foreach (var p in b2.Blocks) sapi.World.BlockAccessor.SetBlock(0, p);
            foreach (var w in OverAsked()) yield return w;
            // whoever asks too often gets no answer
            var last = new Dictionary<string, long>(); int answers = 0; for (long t = 0; t < 10000; t += 20) if (OverviewYard.Due(last, "a", t, OverviewYard.ShipEvery)) answers++; bool other = OverviewYard.Due(last, "b", 10000, OverviewYard.ShipEvery); Check("asking fifty times a second gets two answers a second, and nobody else waits for it", answers == 20 && other, $"{answers} answers in 10 seconds, somebody else at once {other}"); Clear(); yield return .1;
        }
        /// <summary>Stands in for a player and for the line to them.</summary>
        public class Stand : DispatchProxy
        {
            public System.Func<string, object[], object> Does; public static T Of<T>(System.Func<string, object[], object> does) where T : class { var t = Create<T, Stand>(); ((Stand)(object)t).Does = does; return t; }
            protected override object Invoke(MethodInfo m, object[] a) => Does(m.Name, a) ?? (m.ReturnType == typeof(void) || !m.ReturnType.IsValueType ? null : Activator.CreateInstance(m.ReturnType));
        }

        /// <summary>The questions a window asks, over the same way as from a player's game, and who gets which answer.</summary>
        IEnumerable<double> OverAsked()
        {
            Clear(); var s = Launch(50, -6, 7, out _); s.RaiseAnchor(); Run(2); var got = new List<object>(); var who = new EntityPlayer { EntityId = 987654321 }; var type = HarmonyLib.AccessTools.TypeByName("Vintagestory.Server.ServerPlayer"); var data = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(HarmonyLib.AccessTools.TypeByName("Vintagestory.Server.ServerWorldPlayerData")); data.GetType().GetField("PlayerUID", (BindingFlags)62).SetValue(data, "robot-one"); data.GetType().GetField("Entityplayer", (BindingFlags)62).SetValue(data, who);
            var by = (IServerPlayer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type); type.GetField("worlddata", (BindingFlags)62).SetValue(by, data); type.GetProperty("LanguageCode").SetValue(by, "en");          // a player of the game's own kind, without anybody behind it
            var line = typeof(OverviewYard).GetField("net", (BindingFlags)62); var was = line.GetValue(Over); line.SetValue(Over, Stand.Of<IServerNetworkChannel>((n, a) => { if (n == "SendPacket") got.Add(a[0]); return null; })); void Ask(OverviewAsk m) => typeof(OverviewYard).GetMethod("Answer", (BindingFlags)62).Invoke(Over, new object[] { by, m });
            void Stands(Vec3d at) { who.Pos.SetPos(at); } string id = s.Body.Id.ToString(); Stands(s.Body.LocalToWorld(new Vec3d(-5, 1, .5)));
            Ask(new OverviewAsk { Ship = id, Open = true }); var first = got.OfType<OverviewReport>().SingleOrDefault(); Ask(new OverviewAsk { Ship = id }); int hurried = got.Count; yield return .7; Ask(new OverviewAsk { Ship = id }); var next = got.OfType<OverviewReport>().Last(); yield return .7; Ask(new OverviewAsk { Ship = id, Piece = 300 }); var places = got.OfType<OverviewPlaces>().SingleOrDefault();
            Check("somebody aboard, not the captain, gets the report, then a fresh one, then the places for ballast", first is { Open: true, Blocks: > 50, Gone: false } && hurried == 1 && got.Count == 3 && !next.Open && places is { Piece: 300 } && s.Helmsman == null, $"{got.Count} answers to 4 questions, the hurried one got none; {first?.Blocks} blocks, ballast {places?.Outcome}");
            got.Clear(); yield return .7; Stands(s.Body.LocalToWorld(new Vec3d(60, 1, .5))); Ask(new OverviewAsk { Ship = id }); yield return .7; Ask(new OverviewAsk { Ship = Guid.NewGuid().ToString() }); Check("from sixty blocks away, or about a ship that is not there, there is only a goodbye", got.Count == 2 && got.All(g => g is OverviewReport { Gone: true, Blocks: 0 }), $"{string.Join(", ", got.Select(g => g.GetType().Name))}");
            // still blocks: opened with a click, ballast from the same notes, and nothing after the window was closed
            Clear(); got.Clear(); var c = At(50, -6); h.Boat(c, 7); var cap = c.AddCopy(5, 1, 0); var helm = Around(cap, "helm"); yield return 1.6; Over.Show(by, helm); double cost = Over.Cost; Over.Show(by, helm); yield return 1; var build = got.OfType<OverviewReport>().SingleOrDefault(); got.Clear(); if (build == null) { Check("a click on the helm of a build", false, $"no answer"); line.SetValue(Over, was); yield break; }
            Ask(new OverviewAsk { At = build.At, Piece = 300 }); yield return .7; int answered = got.OfType<OverviewPlaces>().Count(); Ask(new OverviewAsk { At = new[] { 1, 2, 3 }, Piece = 300 }); yield return .7; int stranger = got.Count - answered; Ask(new OverviewAsk { Closed = true }); yield return .7; Ask(new OverviewAsk { At = build.At, Piece = 300 }); yield return .7; int after = got.Count - answered - stranger;
            Check("a build answers a click, and questions about ballast until the window is closed", build is { Open: true, Ship: null, Refused: null, Floats: true } && answered == 1 && stranger == 0 && after == 0 && sapi.World.BlockAccessor.GetBlock(cap).Code.Path == "capstan", $"{build.Blocks} blocks at {string.Join(" ", build.At)} in {cost:0.0} ms, refused: '{build.Refused}'; {answered} answer, {stranger} about another place, {after} after closing");
            // out of the water it says why it cannot go
            got.Clear(); var dry = new BlockPos(h.O.X + Harbour.PoolL + 9, h.Surface + 1, h.O.Z + 12, 0); h.Boat(dry, 4); yield return 1; Over.Show(by, dry.AddCopy(2, 1, 0)); yield return 1; var beached = got.OfType<OverviewReport>().SingleOrDefault(); Check("on dry land it is weighed too, and says why it cannot be launched", beached is { Refused: { Length: > 20 } }, $"'{beached?.Refused}'");
            foreach (var q in new[] { c, dry }) if (atlas.TryScanBuild(q, 64, out var left, out _)) foreach (var p in left) sapi.World.BlockAccessor.SetBlock(0, p); line.SetValue(Over, was); Ask(new OverviewAsk { Closed = true }); yield return .1;
        }
        BlockPos Around(BlockPos from, string code) { BlockPos at = null; sapi.World.BlockAccessor.WalkBlocks(from.AddCopy(-16, -2, -5), from.AddCopy(3, 3, 5), (b, x, y, z) => { if (b.Code?.Domain == "horizonshulls" && b.Code.Path.StartsWith(code)) at = new BlockPos(x, y, z, 0); }); return at; }

        // what it costs the server
        IEnumerable<double> OverCost()
        {
            Blow(_ => new Vec3d()); yield return .2; sapi.World.BlockAccessor.WalkBlocks(new BlockPos(h.O.X - 40, h.Surface + 6, h.O.Z - 30, 0), new BlockPos(h.O.X + 60, h.Surface + 40, h.O.Z + 30, 0), (b, x, y, z) => { if (b.Id != 0) sapi.World.BlockAccessor.SetBlock(0, new BlockPos(x, y, z, 0)); });          // the airship at the jetty is in the way of a large one
            bool warm = false;
            foreach (var (grow, roped) in new[] { (1.25, false), (2.1, false), (2.1, true) })
            {
                Clear(); var c = new BlockPos(h.O.X + 45, h.Surface, h.O.Z, 0); h.Airship(c, grow, 0, roped); Run(.1); var cap = c.AddCopy(6, 1, 0); double Ms(Action a) { long t = Stopwatch.GetTimestamp(); a(); return Stopwatch.GetElapsedTime(t).TotalMilliseconds; } static double Mid(List<double> d) { d.Sort(); return d[d.Count / 2]; }
                Gather.Build build = null; double look = Ms(() => build = Gather.Take(sapi, atlas, cap, out _)), ready = Ms(() => yard.Ready(cap, "en", build.Blocks, build.BalloonSeeds.ToList())), beside = Ms(() => Over.Report(build)); yield return .05; look = Math.Min(look, Ms(() => build = Gather.Take(sapi, atlas, cap, out _))); beside = Math.Min(beside, Ms(() => Over.Report(build)));
                if (!yard.CastOff(null, cap, out var s)) { Check($"a ship of size {grow} casts off", false, $""); continue; } s.RaiseAnchor(); Run(1); var fresh = new List<double>(); var again = new List<double>(); var put = new List<double>(); OverviewReport r = null; int size = 0;
                // The first ship would pay for code that has never run before, and the smallest one comes first: forty rounds that do not count.
                if (!warm) { warm = true; for (int i = 0; i < 40; i++) { s.Body.SetBlock(1, 0, 0, i % 2 == 0 ? "horizonshulls:plywood-pine" : null); Run(.05); Over.Report(s); if (i % 10 == 9) yield return .3; } }
                for (int i = 0; i < 9; i++) { s.Body.SetBlock(1, 0, 0, i % 2 == 0 ? "horizonshulls:plywood-pine" : null); Run(.2); fresh.Add(Ms(() => r = Over.Report(s))); again.Add(Ms(() => Over.Report(s))); put.Add(Ms(() => Over.Places(Gather.Of(atlas, s), new OverviewAsk { Piece = 50, Air = true }))); yield return .02; }
                using (var m = new System.IO.MemoryStream()) { r.Ship = s.Body.Id.ToString("N"); ProtoBuf.Serializer.Serialize(m, r); size = (int)m.Length; }
                Check($"{r.Blocks} blocks{(roped ? ", balloon on ropes" : "")}: one answer is cheap", Mid(fresh) < 10 && Mid(again) < 10 && size < 1024, $"{Mid(fresh):0.0} ms after a block has changed, {Mid(again):0.0} ms otherwise, ballast {Mid(put):0.0} ms, {size} bytes. Not launched yet: {look:0.0} ms to read the blocks and {ready:0.0} ms to ask whether she is ready in the game's own turn, {beside:0} ms beside it"); yield return .05;
            }
            Clear(); yield return .1;
        }
    }

    public sealed partial class Robot
    {
        /// <summary>Writes a ship down, block by block, with what the server says about her: for tests/Stage, which draws the window without the game.</summary>
        IEnumerable<double> OverDump()
        {
            Blow(_ => new Vec3d()); yield return .2; string to = Environment.GetEnvironmentVariable("HULLS_STAGE"); if (string.IsNullOrEmpty(to)) { Log($"nowhere to write"); yield break; } System.IO.Directory.CreateDirectory(to);
            foreach (string which in new[] { "airship", "roped", "boat" })
            {
                Clear(); var s = which == "boat" ? Launch(50, -6, 7, out _) : Flyer(66, h.Surface + 1, 0, 1.3, which == "roped"); if (which == "boat") { foreach (var p in Out(s, -.3, 1).Take(3)) s.Body.SetBlock(p.X, p.Y, p.Z, "game:planks-aged-ud"); Run(40); } else { Up(s, 15); var p = Out(s, -1, .6)[0]; s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-oak"); Run(40, () => Both(s)); }
                var bodies = s.Balloons.Prepend(s.Body).ToList(); var codes = new HashSet<string>(); object Body(ISubGridBody b) => new { id = b.Id.ToString("N"), at = new[] { b.Position.X, b.Position.Y, b.Position.Z }, turn = new[] { b.Rotation.X, b.Rotation.Y, b.Rotation.Z, b.Rotation.W }, fill = b.GetSignal("fill"), cells = b.GetBlockPositions().Select(p => { var c = b.GetBlockCode(p.X, p.Y, p.Z); codes.Add(c); return new object[] { p.X, p.Y, p.Z, c }; }).ToArray() };
                byte[] Pack<T>(T m) { using var mem = new System.IO.MemoryStream(); ProtoBuf.Serializer.Serialize(mem, m); return mem.ToArray(); } var report = Over.Report(s); report.Open = true; bool air = report.CanFly; var places = Over.Places(Gather.Of(atlas, s), new OverviewAsk { Piece = air ? 100 : 600, Air = air });
                var made = bodies.Select(Body).ToArray(); var kinds = codes.ToDictionary(c => c, c => { var b = sapi.World.GetBlock(new AssetLocation(c)); return new { name = b.GetHeldItemName(new ItemStack(b)), boxes = (b.CollisionBoxes ?? Array.Empty<Cuboidf>()).Select(x => new[] { x.X1, x.Y1, x.Z1, x.X2, x.Y2, x.Z2 }).ToArray(), attributes = b.Attributes?.ToString() ?? "{}", material = b.BlockMaterial.ToString(), density = b.MaterialDensity }; });
                System.IO.File.WriteAllText(System.IO.Path.Combine(to, which + ".json"), JsonUtil.ToString(new { report = Convert.ToBase64String(Pack(report)), places = Convert.ToBase64String(Pack(places)), bodies = made, kinds })); Log($"wrote {which}: {report.Blocks} blocks"); yield return .1;
            }
            Clear(); yield return .1;
        }
    }
}
