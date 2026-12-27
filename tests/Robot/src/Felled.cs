using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HeavyWorld;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Trees: how they come down, what they are worth, and that they float.</summary>
    public sealed partial class Robot
    {
        BlockPos glade; EntityAgent woodcutter;
        /// <summary>A meadow high above the harbour with nothing on it.</summary>
        void Glade(int half = 30)
        {
            Blow(_ => new Vec3d()); glade ??= At(40, 0).AddCopy(0, 40, 0); var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false); int soil = h.Id("game:soil-medium-none"); var p = new BlockPos(0);
            for (int x = -half; x <= half; x++) for (int z = -half; z <= half; z++) for (int y = -1; y < 48; y++) { p.Set(glade.X + x, glade.Y + y, glade.Z + z); ba.SetBlock(y < 0 ? soil : 0, p); } ba.Commit();
            foreach (var e in sapi.World.LoadedEntities.Values.OfType<EntityItem>().ToList()) e.Die();
        }
        List<BlockPos> Wood() { var all = new List<BlockPos>(); sapi.World.BlockAccessor.WalkBlocks(glade.AddCopy(-30, 0, -30), glade.AddCopy(30, 47, 30), (b, x, y, z) => { if (b.BlockMaterial == EnumBlockMaterial.Wood) all.Add(new BlockPos(x, y, z, 0)); }); return all; }
        BlockPos Grow(string kind, int seed, float size = 1)
        {
            var gen = sapi.World.TreeGenerators[new AssetLocation("game", kind)]; gen.GrowTree(sapi.World.BlockAccessor, glade.DownCopy(), new TreeGenParams { size = size, skipForestFloor = true }, new NormalRandom(seed));
            return Wood().Where(p => p.Y < glade.Y + 2 && Tree.Grown(sapi.World.BlockAccessor.GetBlock(p))).OrderBy(p => p.Y).ThenBy(p => p.HorDistanceSqTo(glade.X, glade.Z)).FirstOrDefault();
        }
        readonly DummySlot axe = new(); int stroke;
        bool Strike(BlockPos at, Vec3d from)
        {
            axe.Itemstack = new ItemStack(sapi.World.GetItem(new AssetLocation("game:axe-felling-copper"))); woodcutter ??= Standing("villager", from).Who; woodcutter.Pos.SetPos(from.X, from.Y, from.Z);
            return axe.Itemstack.Collectible.OnBlockBrokenWith(sapi.World, woodcutter, axe, new BlockSelection { Position = at, Face = BlockFacing.WEST, HitPosition = new Vec3d(0, .5, .5) });
        }
        double minding; void Fall(double sec, Action each = null) => Run(sec, () => { if (stroke++ % 2 == 0) { double c = Toil.Now; HeavyWorldSystem.Woods.Tick(.1f); minding += Toil.Now - c; } each?.Invoke(); });
        List<ISubGridBody> Trees => atlas.GetAllBodies().Where(Timber.IsTree).ToList();
        List<BlockPos> WoodOf(ISubGridBody b) => b.GetBlockPositions().Where(c => sapi.World.GetBlock(new AssetLocation(b.GetBlockCode(c.X, c.Y, c.Z))).BlockMaterial == EnumBlockMaterial.Wood).ToList();
        /// <summary>The lowest corner of its wood.</summary>
        double Lowest(ISubGridBody b, List<BlockPos> wood) { double low = 999; foreach (var c in wood) for (int k = 0; k < 8; k++) low = Math.Min(low, b.LocalToWorld(new Vec3d(c.X + (k & 1), c.Y + (k >> 1 & 1), c.Z + (k >> 2))).Y); return low; }

        IEnumerable<double> Felled()
        {
            Clear(); int fell = 0, whole = 0, away = 0, flat = 0, above = 0, still = 0, n = 0; double worst = 0, dearest = 0; string dear = ""; var odd = new List<string>(); yield return .1;
            // One to warm up the server, which is slow the first time it does anything.
            { Glade(); var c = Grow("englishoak", 1); Strike(c, c.ToVec3d().Add(-1.5, 0, .5)); Fall(20); foreach (var t in Trees) atlas.RemoveBody(t.Id); yield return .1; }
            foreach (var kind in sapi.World.TreeGenerators.Keys.Select(k => k.Path).ToList())
            {
                Glade(); BlockPos cut = null; try { cut = Grow(kind, 7 + n); } catch (Exception e) { Log($"{kind} does not grow here: {e.Message}"); } if (cut == null) { Log($"{kind}: no trunk to cut"); continue; }
                int had = Wood().Count(p => Tree.Grown(sapi.World.BlockAccessor.GetBlock(p))); if (!Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)) || Trees.Count != 1) { Log($"{kind}: {had} logs, left to the game"); foreach (var t in Trees) atlas.RemoveBody(t.Id); continue; }
                n++; var b = Trees[0]; var wood = WoodOf(b); int blocks = b.BlockCount, left = Wood().Count(p => Tree.Grown(sapi.World.BlockAccessor.GetBlock(p))); double kg = b.Mass, time = 0, down = 0, slept = 0, fast = 0, clock = Toil.Now; var top = wood.OrderByDescending(c => c.Y).First(); var from = b.LocalToWorld(new Vec3d(top.X + .5, top.Y + .5, top.Z + .5));
                Fall(16, () => { time += .05; if (Trees.Count == 0) return; var t = Trees.OrderByDescending(x => x.BlockCount).First(); fast = Math.Max(fast, t.LinearVelocity.Length()); if (down == 0 && Tilt(t) > 75) down = time; if (slept == 0 && t.IsSleeping) slept = time; }); double ms = (Toil.Now - clock) / 320; if (ms > dearest) (dearest, dear) = (ms, kind);
                b = Trees.OrderByDescending(x => x.BlockCount).FirstOrDefault(); if (b == null) { odd.Add(kind + " is gone"); continue; } var after = WoodOf(b); int all = Trees.Sum(t => WoodOf(t).Count); double tilt = Tilt(b), low = Lowest(b, after) - glade.Y; var to = b.LocalToWorld(new Vec3d(top.X + .5, top.Y + .5, top.Z + .5)) - from; double off = Math.Abs(Math.Atan2(to.Z, to.X)) * 180 / Math.PI;
                int stems = Wood().Count(p => p.Y == glade.Y); bool broad = tilt < 15 && stems > 3; if (broad) Log($"{kind} stands on {stems - 1} more stems");
                bool Good(bool ok, string what) { if (!ok) odd.Add($"{kind} {what}"); return ok; }
                if (Good(tilt > 60 || broad, $"leans at {tilt:0}")) fell++; if (Good(all + left == had && left >= 1, $"had {had} logs, now {all} and {left} standing")) whole++; if (off < 45 || broad) away++; if (Good(low > -.12, $"{-low:0.00} in the ground")) above++; if (Good(slept > 0, "never lies still")) still++; worst = Math.Min(worst, low); if (tilt > 80) flat++;
                Log($"{kind}: {had} logs, {blocks} blocks, {kg:0} kg; down after {down:0.0} s, still after {slept:0.0} s, fastest {fast:0.0}, tilt {tilt:0}, {off:0} degrees off, {b.BlockCount} blocks left, lowest {low:0.00}, {Trees.Count} parts, {ms:0.00} ms a tick{(slept > 0 ? "" : $"; moves {b.LinearVelocity.Length():0.000} and turns {b.AngularVelocity.Length():0.000}, on the ground {b.OnGround}")}");
                if (slept == 0 || tilt < 60)
                {
                    var tr = atlas.GetType().Assembly.GetType("AtlasCore.Physics.GroundContacts").GetField("Trace", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    for (int y = 0; y < 3; y++) Log($"  layer {y}: {string.Join(" ", Wood().Where(p => p.Y == glade.Y + y).Select(p => $"{p.X - cut.X},{p.Z - cut.Z}"))} | aboard {string.Join(" ", after.Select(c => b.LocalToWorld(new Vec3d(c.X + .5, c.Y + .5, c.Z + .5))).Where(w => (int)Math.Floor(w.Y) == glade.Y + y).Select(w => $"{w.X - cut.X - .5:0.0},{w.Z - cut.Z - .5:0.0}"))}");
                    for (int i = 0; i < 3; i++) { var lines = new List<string>(); tr.SetValue(null, (System.Action<string>)(q => lines.Add(q))); Run(.05); tr.SetValue(null, null); Log($"  v {b.LinearVelocity.X:0.000} {b.LinearVelocity.Y:0.000} {b.LinearVelocity.Z:0.000} w {b.AngularVelocity.X:0.000} {b.AngularVelocity.Y:0.000} {b.AngularVelocity.Z:0.000}: {string.Join(" / ", lines.Take(8))}"); }
                }
                foreach (var t in Trees) atlas.RemoveBody(t.Id); yield return .05;
            }
            Check("every kind of tree falls over", n >= 25 && fell == n, $"{fell} of {n}, {flat} lie flat; {string.Join("; ", odd.Take(8))}"); Check("as one piece, and none of its wood is lost", whole == n, $"{whole} of {n}"); Check("away from whoever cut it", away >= n * .85, $"{away} of {n}");
            Check("it lies on the ground and not in it", above == n, $"{above} of {n}, deepest {-worst:0.00}"); Check("and comes to rest", still == n, $"{still} of {n}"); Check("the dearest one costs little", dearest < 1.5, $"{dear} {dearest:0.00} ms a tick, on its way and lying"); Clear(); Glade(); yield return .1;
        }

        int Lying(string code) => sapi.World.LoadedEntities.Values.OfType<EntityItem>().Where(e => e.Alive && e.Itemstack?.Collectible.Code.Path.StartsWith(code) == true).Sum(e => e.Itemstack.StackSize);
        IEnumerable<double> CutUp()
        {
            Clear(); Glade(); yield return .1; double twigs = 0, usual = 0; int logs = 0, had = 0;
            // The same tree the way the game does it, and then ours, cut up log by log.
            for (int k = 0; k < 4; k++)
            {
                Glade(); sapi.World.Config.SetBool("heavyWorldTrees", false); var cut = Grow("englishoak", 20 + k); had += Wood().Count; Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); yield return .6; usual += Lying("stick"); int game = Lying("log-"); sapi.World.Config.SetBool("heavyWorldTrees", true);
                Glade(); cut = Grow("englishoak", 20 + k); int n = Wood().Count(p => Tree.Grown(sapi.World.BlockAccessor.GetBlock(p))); Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); Fall(9); if (k == 0)
                {
                    var b = Trees[0]; var w = WoodOf(b).OrderBy(c => c.Y).ToList(); var mid = w[2]; int before = b.BlockCount; Strike(atlas.LivePos(b.Id, mid.X, mid.Y, mid.Z), b.Position.AddCopy(0, 1, 2)); Fall(.3); var parts = Trees; Check("cut through where it lies, the trunk is in two", parts.Count == 2 && parts.Sum(t => WoodOf(t).Count) == n - 2, $"{parts.Count} parts of {string.Join(" and ", parts.Select(t => $"{WoodOf(t).Count} logs"))} from {n - 1}, {before} blocks before, {parts.Sum(t => t.BlockCount)} now");
                    double low = parts.Min(t => Lowest(t, WoodOf(t))) - glade.Y; Fall(3); Check("and both lie there", Trees.All(t => t.IsSleeping) && low > -.12, $"lowest {low:0.00}");
                }
                for (int i = 0; i < 400 && Trees.Count > 0; i++) { var b = Trees[0]; var c = WoodOf(b).OrderBy(q => q.Y).FirstOrDefault(); if (c == null) { Fall(.2); continue; } Strike(atlas.LivePos(b.Id, c.X, c.Y, c.Z), b.Position.AddCopy(0, 1, 2)); Fall(.2); if (i % 6 == 0) yield return .02; }
                sapi.World.BlockAccessor.BreakBlock(cut, null); yield return .6; logs += Lying("log-"); twigs += Lying("stick"); if (k == 0) Check("all cut up, nothing is left in the air", Trees.Count == 0, $"{Trees.Count} parts"); Check("as many logs as the game gives", Lying("log-") == game && game > 3, $"{Lying("log-")}, the game {game}, standing {n}");
            }
            Check("and about as many sticks", twigs > usual * .5 && twigs < usual * 2, $"{twigs / 4:0.0} a tree, the game {usual / 4:0.0}");

            // Nobody comes back for it.
            { Glade(); var cut = Grow("scotspine", 5); int n = Wood().Count(p => Tree.Grown(sapi.World.BlockAccessor.GetBlock(p))); Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); Fall(10); var b = Trees[0]; int logsIn = WoodOf(b).Count; double y = b.Position.Y, tilt = Tilt(b); for (int i = 0; i < 40 && Trees.Count > 0; i++) { Fall(1); yield return .01; }
              var lie = Wood().Where(p => sapi.World.BlockAccessor.GetBlock(p).Code.Path.StartsWith("log-placed")).ToList(); int flat = lie.Count(p => !sapi.World.BlockAccessor.GetBlock(p).Code.Path.EndsWith("-ud")); Check("a trunk nobody comes back for turns into blocks, lying down", Trees.Count == 0 && lie.Count == logsIn && flat > logsIn * .6, $"{logsIn} logs at {tilt:0} degrees, {lie.Count} blocks, {flat} of them lying, between {(lie.Count > 0 ? lie.Min(p => p.Y) - glade.Y : -1)} and {(lie.Count > 0 ? lie.Max(p => p.Y) - glade.Y : -1)} above the ground"); }

            // Somebody stands where it comes down.
            var lost = new List<double>(); foreach (double far in new[] { 5.0, 11.5 })
            { Glade(); var cut = Grow("scotspine", 5); var (who, hp) = Standing("villager", cut.ToVec3d().Add(far, 0, .5)); yield return .2; float had1 = hp.Health; Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); Fall(7, () => { if (hp.Health > had1 - .1) who.Pos.SetPos(cut.X + far, glade.Y, cut.Z + .5); }); lost.Add(had1 - hp.Health); who.Die(EnumDespawnReason.Removed); }
            Check("whoever stands under it is hit, and the harder the further out", lost[0] > 1 && lost[1] > lost[0] * 1.8 && lost[1] > 15, $"{lost[0]:0.0} health gone near the stump, {lost[1]:0.0} under the top; a healthy person has 15");
            Clear(); Glade(); yield return .1;
        }

        /// <summary>How deep its wood sits in something solid: every log is asked at eight places near its corners.</summary>
        double Buried(ISubGridBody b, List<BlockPos> wood)
        {
            double most = 0; var ba = sapi.World.BlockAccessor; var p = new BlockPos(0); foreach (var c in wood) for (int k = 0; k < 8; k++) foreach (double inset in new[] { .12, .3 })
            { var w = b.LocalToWorld(new Vec3d(c.X + ((k & 1) == 0 ? inset : 1 - inset), c.Y + ((k & 2) == 0 ? inset : 1 - inset), c.Z + ((k & 4) == 0 ? inset : 1 - inset))); p.Set((int)Math.Floor(w.X), (int)Math.Floor(w.Y), (int)Math.Floor(w.Z)); var there = ba.GetBlock(p); if (there.BlockMaterial != EnumBlockMaterial.Leaves && there.CollisionBoxes is { Length: > 0 }) most = Math.Max(most, inset); } return most;
        }
        IEnumerable<double> OnSlopes()
        {
            Clear(); yield return .1; int soil = h.Id("game:soil-medium-none"), rock = h.Id("game:rock-granite"); var lands = new (string Name, System.Func<int, int, int> High, double Least, string[] Trees)[]
            {
                ("down a slope", (x, z) => (int)Math.Floor(-Math.Min(x, 13) * .6), 60, null), ("up a slope", (x, z) => (int)Math.Floor(x * .6), 35, null), ("across a slope", (x, z) => (int)Math.Floor(z * .6), 60, null), ("beside a cliff", (x, z) => x >= 3 ? 14 : 0, 60, null),
                ("over the edge of a cliff", (x, z) => x >= 4 ? -14 : 0, 45, null), ("in a pit", (x, z) => Math.Abs(x) > 3 || Math.Abs(z) > 3 ? 5 : 0, 20, null), ("next to another tree", (_, _) => 0, 20, new[] { "4,0" }), ("in a dense wood", (_, _) => 0, 20, new[] { "5,1", "-5,0", "1,5", "0,-5", "5,-5", "-5,5", "6,6" })
            };
            foreach (var (name, high, least, others) in lands) foreach (var kind in new[] { "englishoak", "scotspine", "silverbirch" })
            {
                Glade(24); var ba = sapi.World.BlockAccessor; var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false); var p = new BlockPos(0); for (int x = -24; x <= 24; x++) for (int z = -24; z <= 24; z++) { int top = high(x, z); p.Set(glade.X + x, glade.Y - 1, glade.Z + z); bulk.SetBlock(0, p); for (int y = Math.Min(top - 3, -1); y < top; y++) { p.Y = glade.Y + y; bulk.SetBlock(y == top - 1 ? soil : rock, p); } } bulk.Commit();
                foreach (var o in others ?? Array.Empty<string>()) { var at = o.Split(',').Select(int.Parse).ToArray(); sapi.World.TreeGenerators[new AssetLocation("game", "englishoak")].GrowTree(ba, glade.AddCopy(at[0], -1, at[1]), new TreeGenParams { size = .8f, skipForestFloor = true }, new NormalRandom(at[0] * 31 + at[1])); }
                sapi.World.TreeGenerators[new AssetLocation("game", kind)].GrowTree(ba, glade.DownCopy(), new TreeGenParams { size = 1, skipForestFloor = true }, new NormalRandom(9)); var cut = glade.Copy(); if (!Tree.Grown(ba.GetBlock(cut))) { Log($"{name}, {kind}: no trunk"); continue; }
                bool did = Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); if (Trees.Count == 0) { Check($"{kind} {name}", false, $"did not come loose"); continue; } int logs = WoodOf(Trees[0]).Count; double still = 0, t = 0; Fall(20, () => { t += .05; if (still == 0 && Trees.All(b => b.IsSleeping)) still = t; }); var tree = Trees.OrderByDescending(b => b.BlockCount).First(); var wood = WoodOf(tree); double deep = Buried(tree, wood); var way = tree.DirectionToWorld(new Vec3d(0, 1, 0)); bool cliff = name == "beside a cliff";
                Check($"{kind} {name}", Tilt(tree) > least && still > 0 && deep < (others == null ? .2 : .35) && Trees.Sum(b => WoodOf(b).Count) == logs && (!cliff || way.X < .7), $"{Tilt(tree):0} degrees over, towards {way.X:0.0} {way.Z:0.0}, still after {still:0.0} s, {(deep == 0 ? "not in the ground" : $"{deep:0.00} in the ground")}, its middle {tree.Position.Y - glade.Y:0.0} high, {logs} logs"); foreach (var b in Trees) atlas.RemoveBody(b.Id); yield return .05;
            }
            Clear(); Glade(); yield return .1;
        }

        /// <summary>A hundred trees, first as the game does it and then ours, cut up to the last log: what they give, and what the axe loses.</summary>
        IEnumerable<double> Counted()
        {
            Clear(); yield return .1; string[] kinds = { "englishoak", "scotspine", "silverbirch", "larch", "sugarmaple", "walnut", "mountainpine", "riverbirch", "crimsonkingmaple", "deepforestlarch" }; var got = new Dictionary<string, double>[2] { new(), new() }; double[] wear = new double[2]; int felled = 0;
            for (int i = 0; i < 100; i++) for (int ours = 0; ours < 2; ours++)
            {
                Glade(14); sapi.World.Config.SetBool("heavyWorldTrees", ours == 1); var cut = Grow(kinds[i % 10], 100 + i); if (cut == null) continue; felled += ours; axe.Itemstack = null; void Stroke(BlockPos at, Vec3d from) { Strike(at, from); wear[ours] += axe.Itemstack == null ? 0 : axe.Itemstack.Collectible.GetMaxDurability(axe.Itemstack) - axe.Itemstack.Collectible.GetRemainingDurability(axe.Itemstack); }
                Stroke(cut, cut.ToVec3d().Add(-1.5, 0, .5)); if (ours == 1) { Fall(5); for (int k = 0; k < 400 && Trees.Count > 0; k++) { var b = Trees[0]; var c = WoodOf(b).OrderBy(q => q.Y).FirstOrDefault(); if (c == null) { Fall(.2); continue; } Stroke(atlas.LivePos(b.Id, c.X, c.Y, c.Z), b.Position.AddCopy(0, 1, 2)); Fall(.1); } sapi.World.BlockAccessor.BreakBlock(cut, null); wear[1]++; }
                yield return .06; foreach (var e in sapi.World.LoadedEntities.Values.OfType<EntityItem>().Where(e => e.Alive && e.Itemstack != null)) { string what = e.Itemstack.Collectible.Code.Path.Split('-')[0]; got[ours][what] = got[ours].GetValueOrDefault(what) + e.Itemstack.StackSize; }
            }
            sapi.World.Config.SetBool("heavyWorldTrees", true); double G(int k, string w) => got[k].GetValueOrDefault(w); Log($"the game: {string.Join(", ", got[0].Select(q => $"{q.Value} {q.Key}"))}; ours: {string.Join(", ", got[1].Select(q => $"{q.Value} {q.Key}"))}");
            bool Alike(double a, double c) => Math.Abs(a - c) < 3.3 * Math.Sqrt(a + c);          // what chance alone makes of two such counts
            Check("a hundred trees give as many logs as in the game", felled == 100 && G(1, "log") == G(0, "log"), $"{G(1, "log")}, the game {G(0, "log")}, {felled} trees"); Check("and about as many sticks and seeds", Alike(G(1, "stick"), G(0, "stick")) && Alike(G(1, "treeseed"), G(0, "treeseed")), $"{G(1, "stick")} and {G(1, "treeseed")}, the game {G(0, "stick")} and {G(0, "treeseed")}"); Check("and wear the axe as much, but for the one stroke that fells it", wear[1] == wear[0] + felled, $"{wear[1]}, the game {wear[0]}"); Clear(); Glade(); yield return .1;
        }

        IEnumerable<double> Afloat()
        {
            Clear(); Glade(); yield return .1; var cut = Grow("scotspine", 5); Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); Fall(8); var b = Trees[0]; Place(b, At(30, 0).ToVec3d().Add(0, 4, 0)); b.LinearVelocity = new Vec3d(); b.Wake(); double t = 0, kg = b.Mass; for (int i = 0; i < 30; i++) { Fall(1); t++; yield return .01; }
            var w = WoodOf(b); double under = b.SubmergedBlocks, wood = w.Count, high = w.Average(c => b.LocalToWorld(new Vec3d(c.X + .5, c.Y + .5, c.Z + .5)).Y) - h.Surface; Check("a tree in the lake floats, lying down", Trees.Count >= 1 && Math.Abs(under - b.Mass / 1000) < .15 * b.Mass / 1000 + .1 && Tilt(b) > 60, $"{b.Mass:0} kg, {under:0.0} of {wood} blocks' worth under water, {Tilt(b):0} degrees over, its middle {high:0.00} above the shore");
            // Ten at once, three times over: the first time a server does anything, it is still turning the program into its own language, and that counts as work.
            for (int again = 0; again < 3; again++)
            {
            Clear(); Glade(); var gen = sapi.World.TreeGenerators[new AssetLocation("game", "englishoak")]; var feet = new List<BlockPos>(); for (int i = 0; i < 10; i++) { var at = glade.AddCopy(-28 + i % 5 * 10, -1, -12 + i / 5 * 22); gen.GrowTree(sapi.World.BlockAccessor, at, new TreeGenParams { size = 1, skipForestFloor = true }, new NormalRandom(40 + i)); feet.Add(at.UpCopy()); }
            yield return .2; int ok = feet.Count(f => Tree.Grown(sapi.World.BlockAccessor.GetBlock(f)) && Strike(f, f.ToVec3d().Add(-1.5, 0, .5))); int many = Trees.Count; double worst = 0; minding = 0; double clock = Toil.Now, last = 0; int tick = 0; var slow = new List<(int, double)>(); Fall(6, () => { double now = Toil.Now - clock; worst = Math.Max(worst, now - last); slow.Add((tick++, now - last)); last = now; }); Log($"minding the trees took {minding:0.0} of {Toil.Now - clock:0} ms; slowest {string.Join(", ", slow.OrderByDescending(q => q.Item2).Take(8).Select(q => $"{q.Item2:0.0} at {q.Item1 * .05:0.00} s"))}; every second {string.Join(" ", slow.Chunk(20).Select(q => $"{q.Average(v => v.Item2):0.0}"))}"); double ms = last / 120; if (again == 2) Check("ten people felling at once", many >= 8 && ms < 3, $"{many} trees with {Trees.Sum(x => x.BlockCount)} blocks: {ms:0.00} ms a tick while they fall, {worst:0.0} at worst"); Fall(8); clock = Toil.Now; Fall(8); ms = (Toil.Now - clock) / 160; foreach (var x in Trees.Where(x => !x.IsSleeping)) Log($"restless: {x.BlockCount} blocks, tilt {Tilt(x):0}, moves {x.LinearVelocity.Length():0.000} and turns {x.AngularVelocity.Length():0.000}, on the ground {x.OnGround}, {Lowest(x, WoodOf(x)) - glade.Y:0.00} above it, at {x.Position.X - glade.X:0.0} {x.Position.Z - glade.Z:0.0}"); if (again == 2) Check("and lying there", Trees.All(x => x.IsSleeping) && ms < .3, $"{ms:0.00} ms a tick, {Trees.Count(x => x.IsSleeping)} of {Trees.Count} still"); yield return 3;
            }
            Clear(); Glade(); yield return .1;
        }
    }
}
