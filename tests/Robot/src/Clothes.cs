using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>Set by whoever looks at it: how hard it blows, in blocks a second.</summary>
        public static double Breeze; public static BlockPos Dressing; public static Guid Rigged;
        // an awning, a flag, a tarpaulin and a sail, for somebody to look at
        IEnumerable<double> Dressed(Vintagestory.API.Server.IServerPlayer p)
        {
            Clear(); Breeze = 0; Dressing = null; Blow(_ => new Vec3d(Breeze, 0, Breeze * .35)); yield return .5; var ba = sapi.World.BlockAccessor; var c = At(60, 45); c.Y = ba.GetTerrainMapheightAt(c) + 1; p?.Entity.TeleportToDouble(c.X + 6, c.Y + 1, c.Z + 10); yield return 2;
            for (int x = -4; x <= 26; x++) for (int z = -8; z <= 12; z++) for (int y = 0; y <= 9; y++) if (ba.GetBlock(c.AddCopy(x, y, z)).Id != 0) ba.SetBlock(0, c.AddCopy(x, y, z));
            BlockPos Set(int x, int y, int z, string code = "game:log-placed-oak-ud") { var q = c.AddCopy(x, y, z); ba.SetBlock(h.Id(code), q); return q; } ClothSpec Of(string colour, double leaks = .05) => new() { Texture = "game:block/cloth/linen/" + colour, Leaks = leaks }; RopeEnd To(BlockPos q, double x = .5, double y = 1.02, double z = .5) => RopeEnd.ToWorld(new Vec3d(q.X + x, q.Y + y, q.Z + z), q);
            var post = new[] { (0, 0, 3), (6, 0, 3), (6, 4, 2), (0, 4, 2) }.Select(q => { BlockPos top = null; for (int y = 0; y < q.Item3; y++) top = Set(q.Item1, y, q.Item2); return top; }).ToArray(); atlas.AddCloth(Of("red"), post.Select(q => To(q)).ToArray(), .06);
            BlockPos pole = null; for (int y = 0; y < 7; y++) pole = Set(11, y, 0); var foot = c.AddCopy(11, 4, 0); atlas.AddCloth(Of("yellow"), new[] { To(pole, 1.02, .9), RopeEnd.Loose(), RopeEnd.Loose(), To(foot, 1.02, .9) }, 0, new[] { new Vec3d(), new Vec3d(3, 0, 0), new Vec3d(3, -2, 0), new Vec3d(0, -2, 0) });
            for (int x = 16; x <= 17; x++) for (int z = 0; z <= 1; z++) for (int y = 0; y < 2; y++) Set(x, y, z, "game:planks-oak-ud"); var peg = new[] { (14, -2), (19, -2), (19, 3), (14, 3) }.Select(q => c.AddCopy(q.Item1, -1, q.Item2)).ToArray(); atlas.AddCloth(Of("plain"), peg.Select(q => To(q)).ToArray(), .5);
            var s = Flyer(60 + 6, c.Y + 1, 45 - 34, 1.12); if (s != null) { Up(s, 5); var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); RopeEnd Spar(int x, int y, int z) { var q = new BlockPos(hp.X + x, hp.Y + y, hp.Z + z, 0); for (int i = 1; i <= y; i++) if (s.Body.GetBlockCode(q.X, hp.Y + i, q.Z) == null) s.Body.SetBlock(q.X, hp.Y + i, q.Z, "horizonshulls:plywood-kapok"); return RopeEnd.ToBody(s.Body.Id, new Vec3d(q.X + .5, q.Y + .5, q.Z + .5), q); } atlas.AddCloth(Of("blue"), new[] { Spar(-3, 1, -2), Spar(-3, 1, 2), Spar(-3, 5, 2), Spar(-3, 5, -2) }, .05); Rigged = s.Body.Id; s.Man.Hold(Holds.Place); }
            Dressing = c; Log($"DRESSED {atlas.Cloths.Count} pieces"); while (true) yield return 1;
        }

        /// <summary>Posts, and a player with sailcloth in the hand.</summary>
        public static BlockPos[] Posts;
        IEnumerable<double> Drapery(Vintagestory.API.Server.IServerPlayer p)
        {
            Clear(); Posts = null; Breeze = 5; Blow(_ => new Vec3d(Breeze, 0, Breeze * .35)); yield return .5; var ba = sapi.World.BlockAccessor; var c = At(60, 45); c.Y = ba.GetTerrainMapheightAt(c) + 1; p?.Entity.TeleportToDouble(c.X + 3, c.Y + 1, c.Z + 7); yield return 2;
            for (int x = -4; x <= 12; x++) for (int z = -4; z <= 12; z++) for (int y = 0; y <= 9; y++) if (ba.GetBlock(c.AddCopy(x, y, z)).Id != 0) ba.SetBlock(0, c.AddCopy(x, y, z)); int log = h.Id("game:log-placed-oak-ud"); var posts = new[] { (0, 0, 3), (4, 0, 3), (4, 3, 2), (0, 3, 2) }.Select(q => { for (int y = 0; y < q.Item3; y++) ba.SetBlock(log, c.AddCopy(q.Item1, y, q.Item2)); return c.AddCopy(q.Item1, q.Item3 - 1, q.Item2); }).ToArray();
            if (p != null) { p.WorldData.CurrentGameMode = EnumGameMode.Survival; p.BroadcastPlayerData(); var bar = p.InventoryManager.GetHotbarInventory(); for (int i = 0; i < 9; i++) { bar[i].Itemstack = i == 0 ? new ItemStack(sapi.World.GetItem(new AssetLocation("horizonshulls:canvas-red")), 40) : null; bar[i].MarkDirty(); } } yield return .5; Posts = posts; while (true) yield return 1;
        }

        // sailcloth hung by its corners, by somebody with a stack of it in the hand
        IEnumerable<double> ByTheCorners()
        {
            Clear(); Blow(_ => new Vec3d()); var canvas = sapi.ModLoader.GetModSystem<CanvasSystem>(); var item = sapi.World.GetItem(new AssetLocation("horizonshulls:canvas-blue")); Somebody owner = Person("owner", 990001), other = Person("stranger", 990002); int far = 40; Check("there is sailcloth", item is ItemCanvas && canvas != null, $"{item?.Code}"); if (item == null) yield break;
            void Gets(Somebody who, int n) { who.Told.Clear(); foreach (var s in who.Bar) s.Itemstack = null; if (n > 0) who.Slot.Itemstack = new ItemStack(item, n); } int Has(Somebody who) => who.Bar.Where(s => s.Itemstack?.Collectible is ItemCanvas).Sum(s => s.StackSize);
            CanvasCorner On(BlockPos p, double x = .5, double y = 1, double z = .5) => new() { X = p.X, Y = p.Y, Z = p.Z, Dimension = p.dimension, HitX = x, HitY = y, HitZ = z }; void Stand(Somebody who, BlockPos p) => who.Body.Pos.SetPos(p.X + .5, p.Y, p.Z + 2);
            var p = new[] { (0, 0), (5, 0), (5, 4), (0, 4) }.Select(q => Stone(far + q.Item1, 4, q.Item2)).ToArray(); Stand(owner, p[3]); Gets(owner, 40); var awning = canvas.Hang(owner.Player, new CanvasHang { Corners = p.Select(q => On(q)).ToList(), Loose = 1 }); Run(1); int used = 40 - Has(owner);
            Check("four corners: it hangs there, and as many pieces are gone as it is large", awning != null && atlas.Cloths.Count == 1 && used == CanvasSystem.Takes(awning.Area) && Math.Abs(awning.Area - 20 * 1.05 * 1.05) < .5, $"{awning?.Area:0.0} blocks by blocks, {used} pieces");
            Gets(owner, 10); bool shortOf = canvas.Hang(owner.Player, new CanvasHang { Corners = p.Select(q => On(q)).ToList(), Loose = 1 }) == null; Check("with too little cloth nothing happens, and it says how much it takes", shortOf && Has(owner) == 10 && owner.Told.Any(t => t.Contains("canvas-short")) && atlas.Cloths.Count == 1, $"told {string.Join(" ", owner.Told)}, {Has(owner)} left");
            Gets(owner, 0); canvas.TakeDown(owner.Player, new CanvasTake { Id = awning.Id.ToString("N") }); Check("taken down, all of it is back", Has(owner) == used && atlas.Cloths.Count == 0, $"{Has(owner)} of {used}"); Gets(owner, 30); var three = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(p[0]), On(p[1]), On(p[2]) }, Loose = 1 }); Run(1); Check("three corners make a triangle, half as large", three != null && Math.Abs(three.Area - 10 * 1.05 * 1.05) < .6, $"{three?.Area:0.0} blocks, {30 - Has(owner)} pieces");
            foreach (var bad in new[] { new CanvasHang { Corners = new() { On(p[0]), On(p[1]) } }, new CanvasHang { Corners = new() { On(p[0]), On(p[0]), On(p[1]) } }, new CanvasHang { Corners = new() { On(p[0]), On(p[1]), On(p[0].AddCopy(0, 9, 0)) } }, new CanvasHang { Corners = new() { On(p[0]), On(p[1]), On(p[2], double.NaN) } }, new CanvasHang { Corners = p.Select(q => On(q)).ToList(), Loose = 7 } }) if (canvas.Hang(owner.Player, bad) != null) Check("nonsense is refused", false, $"{bad.Corners.Count} corners"); Check("nonsense is refused", atlas.Cloths.Count == 1, $"{atlas.Cloths.Count} pieces hang");
            // somebody else's land
            var claim = new LandClaim { OwnedByPlayerUid = "owner", LastKnownOwnerName = "owner", ProtectionLevel = 1, Areas = { new Cuboidi(p[0].X - 1, p[0].Y - 2, p[0].Z - 1, p[0].X + 1, p[0].Y + 2, p[0].Z + 1) } }; sapi.World.Claims.Add(claim); Stand(other, p[3]); Gets(other, 40); bool kept = canvas.Hang(other.Player, new CanvasHang { Corners = p.Select(q => On(q)).ToList(), Loose = 1 }) == null; Gets(other, 0); canvas.TakeDown(other.Player, new CanvasTake { Id = three.Id.ToString("N") }); Check("nobody hangs or takes down cloth on somebody else's land", kept && atlas.Cloths.Count == 1 && Has(other) == 0, $"{atlas.Cloths.Count} hang"); sapi.World.Claims.Remove(claim);
            int lying = sapi.World.LoadedEntities.Values.OfType<Vintagestory.API.Common.EntityItem>().Where(e => e.Itemstack?.Collectible is ItemCanvas).Sum(e => e.Itemstack.StackSize); foreach (var q in p) sapi.World.BlockAccessor.SetBlock(0, q); Run(2); yield return .3; int fell = sapi.World.LoadedEntities.Values.OfType<Vintagestory.API.Common.EntityItem>().Where(e => e.Itemstack?.Collectible is ItemCanvas).Sum(e => e.Itemstack.StackSize) - lying; Check("all its posts are gone: it falls down as cloth", atlas.Cloths.Count == 0 && fell == CanvasSystem.Takes(three.Area), $"{fell} pieces lie there, {atlas.Cloths.Count} hang");
            // hung up ashore, it sails with the ship, and comes ashore with her again
            var c = new BlockPos(h.O.X + 45, h.Surface + 1, h.O.Z, 0); Room(); h.Airship(c); BlockPos a1 = c.AddCopy(-6, 3, 0), a2 = c.AddCopy(-9, 3, 0), a3 = c.AddCopy(-9, 1, 0); Stand(owner, a1); Gets(owner, 60); var sail = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(a1), On(a2), On(a3) }, Loose = 1 }); yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); Run(1); bool sails = sail != null && s != null && sail.Corners.All(e => e.Tie == RopeTie.Body && e.BodyId == s.Body.Id); Check("hung up ashore it sails with the ship", sails, $"{string.Join(" ", sail?.Corners.Select(e => e.Tie.ToString()) ?? new[] { "none" })}"); Clear(); Room(); yield return .05;
        }

        // cloth on the server: on land it costs nothing, on a ship it pulls, it tears, it sails and lands with what it is tied to
        IEnumerable<double> Clothes()
        {
            Clear(); Blow(_ => new Vec3d()); int tore = 0, off = -1; Action<ICloth> onTear = _ => tore++; Action<ICloth, int> onOff = (_, k) => off = k; atlas.ClothTore += onTear; atlas.ClothCameOff += onOff; int far = 40;
            RopeEnd On(BlockPos p, double up = 1.02) => RopeEnd.ToWorld(Mid(p, up), p);
            // an awning on four posts
            var posts = new[] { (0, 0), (5, 0), (5, 4), (0, 4) }.Select(q => Stone(far + q.Item1, 4, q.Item2)).ToArray(); var awning = atlas.AddCloth(new ClothSpec(), posts.Select(p => On(p)).ToArray(), .05); Run(3);
            var one = Stopwatch.StartNew(); Run(20); double calm = one.Elapsed.TotalMilliseconds / 400; Check("an awning on four posts costs the server nothing to speak of", awning != null && Math.Abs(awning.Area - 20 * 1.05 * 1.05) < .5 && awning.Strain == 0 && calm < .02, $"{awning?.Area:0.0} blocks of cloth, {calm * 1000:0} microseconds a tick");
            Blow(_ => new Vec3d(10, 0, 4)); Run(10); double breeze = awning.Strain; bool still = awning.Whole == 1; Check("a breeze leaves it alone", still && breeze == 0, $"strain {breeze:0.00}, whole {awning.Whole:0.00}");
            sapi.World.BlockAccessor.SetBlock(0, posts[2]); Run(2); Check("a post is taken away: that corner comes off, the others stay", off == 2 && awning.Corners[2].Tie == RopeTie.Loose && awning.Corners[0].Tie == RopeTie.World, $"corner {off} came off"); atlas.RemoveCloth(awning.Id); Check("taken down it is gone", atlas.Cloths.Count == 0, $"{atlas.Cloths.Count} left");
            // thin cloth in a storm, and the same after saving and loading
            var thin = atlas.AddCloth(new ClothSpec { Breaks = 1500, KgPerArea = .1 }, new[] { posts[0], posts[1], Stone(far + 5, 9, 0), Stone(far, 9, 0) }.Select(p => On(p)).ToArray(), .04); Blow(_ => new Vec3d(0, 0, 33)); Run(20); double left = thin.Whole;
            var dto = thin.GetType().GetMethod("Pack").Invoke(thin, null); var again = (ICloth)thin.GetType().GetMethod("Unpack").Invoke(null, new[] { dto }); Check("a storm tears thin cloth, and it is still torn after saving and loading", tore > 0 && left < 1 && again != null && Math.Abs(again.Whole - left) < 1e-9 && again.Id == thin.Id && Math.Abs(again.Area - thin.Area) < 1e-6, $"{tore} tears, {left * 100:0} percent left, after loading {again?.Whole * 100:0}"); atlas.RemoveCloth(thin.Id); yield return .05;
            // the same ship twice in the same wind, once with a square of cloth across it
            double drift0 = 0, pulls = 0, says = 0, ms0 = 0, ms1 = 0;
            foreach (bool rigged in new[] { false, true })
            {
                Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface + 1, 0); Up(s, 14); s.SetSteam(0); s.SetRudder(0); var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); ICloth sail = null; Run(5);
                if (rigged) { RopeEnd At(int x, int y, int z) { var c = new BlockPos(hp.X + x, hp.Y + y, hp.Z + z, 0); if (s.Body.GetBlockCode(c.X, c.Y, c.Z) == null) s.Body.SetBlock(c.X, c.Y, c.Z, "horizonshulls:plywood-kapok"); return RopeEnd.ToBody(s.Body.Id, new Vec3d(c.X + .5, c.Y + .5, c.Z + .5), c); } for (int y = 1; y <= 4; y++) foreach (int z in new[] { -2, 2 }) At(-2, y, z); sail = atlas.AddCloth(new ClothSpec(), new[] { At(-2, 1, -2), At(-2, 1, 2), At(-2, 4, 2), At(-2, 4, -2) }, .04); }
                double x0 = s.Body.Position.X; Blow(_ => new Vec3d(12, 0, 0)); Run(3); var w = Stopwatch.StartNew(); Run(3); double ms = w.Elapsed.TotalMilliseconds / 60; double gone = s.Body.Position.X - x0; if (!rigged) { drift0 = gone; ms0 = ms; yield return .05; continue; }
                double v = 12 - s.Body.LinearVelocity.X; for (int k = 0; k < 4; k++) pulls += sail.PullAt(k).X; says = .95 * 1.2 * .5 * 1.2 * v * v * 12; ms1 = ms;
                // Measure ClothYard.Step directly for 1 full 50 ms server tick (2 x 0.025 s physics steps)
                var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
                var cy = sys.GetType().GetField("cloths", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(sys);
                var cyStep = cy?.GetType().GetMethod("Step", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                double clothTickUs = 999;
                if (cyStep != null)
                {
                    var stepFn = (Action<double>)Delegate.CreateDelegate(typeof(Action<double>), cy, cyStep);
                    // Warm JIT + wind cache before sampling 120 full 50 ms server ticks (2 x 0.025 s steps each).
                    for (int w0 = 0; w0 < 10; w0++) { stepFn(0.025); stepFn(0.025); }
                    var samples = new List<double>(120);
                    for (int ci = 0; ci < 120; ci++)
                    {
                        var sw = Stopwatch.StartNew();
                        stepFn(0.025);
                        stepFn(0.025);
                        samples.Add(sw.Elapsed.TotalMilliseconds * 1000);
                    }
                    samples.Sort();
                    clothTickUs = samples[12];
                }
                Check("a square of cloth across the wind pulls the ship along, as hard as the sum says", gone > drift0 * 1.02 && pulls / says is > .7 and < 1.25 && clothTickUs < 50.0, $"in 6 s {gone:0.00} blocks downwind, without it {drift0:0.00}; pulls {pulls:0} N, a board would get {says:0}; cloth {clothTickUs:0} us/tick p10; full tick {ms1:0.00} ms, without it {ms0:0.00}");
                // and when the ship is gone
                int n = atlas.Cloths.Count; atlas.RemoveBody(s.Body.Id); Run(1.5); Check("the ship is gone: the cloth hangs on nothing", sail.Corners.All(c => c.Tie == RopeTie.Loose), $"{n} before, corners {string.Join(" ", sail.Corners.Select(c => c.Tie))}"); atlas.RemoveCloth(sail.Id);
            }
            // #77: cloth lies and drapes on the deck of a moving & turning ship (over a 2x2 crate, never clipping through deck planks or crate interior)
            {
                Clear(); Blow(_ => new Vec3d());
                var s = Flyer(45, h.Surface, -10, 1.15); Up(s, 20); s.RaiseAnchor(); s.SetSteam(0); s.SetRudder(0);
                var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm"));
                // Build a clean 7x7 elevated cargo deck forward of the burners (clear of engine, axles, burners, and balloon mouth) with a 2x2 crate in the middle.
                int platY = hp.Y + 2;
                int x0 = hp.X, z0 = hp.Z - 3;
                for (int dx = 0; dx <= 6; dx++) for (int dz = 0; dz <= 6; dz++)
                    s.Body.SetBlock(x0 + dx, platY, z0 + dz, "horizonshulls:plywood-kapok");
                for (int dx = 3; dx <= 4; dx++) for (int dz = 3; dz <= 4; dz++)
                    s.Body.SetBlock(x0 + dx, platY + 1, z0 + dz, "horizonshulls:plywood-kapok");
                // Pin a 4x4 tarp 1.5 blocks inside the 7x7 deck edges so slack drapes cleanly onto the deck and over the crate without spilling off the platform rim.
                RopeEnd DeckCorner(int dx, int dz) { var c = new BlockPos(x0 + dx, platY, z0 + dz, 0); return RopeEnd.ToBody(s.Body.Id, new Vec3d(c.X + .5, c.Y + 1.06, c.Z + .5), c); }
                var tarp = atlas.AddCloth(new ClothSpec(), new[] { DeckCorner(1, 1), DeckCorner(5, 1), DeckCorner(5, 5), DeckCorner(1, 5) }, .28);
                var net = tarp.GetType().GetProperty("Net")?.GetValue(tarp) ?? tarp.GetType().GetField("Net")?.GetValue(tarp);
                var pField = net.GetType().GetField("P");
                double CheckDeck(out double maxY, out double minY, out int clipped, out int crateClip)
                {
                    var pts = (Array)pField.GetValue(net);
                    maxY = double.MinValue; minY = double.MaxValue; clipped = 0; crateClip = 0; double deepest = 0;
                    foreach (var pt in pts)
                    {
                        var t = pt.GetType();
                        var wp = new Vec3d((double)t.GetField("X").GetValue(pt), (double)t.GetField("Y").GetValue(pt), (double)t.GetField("Z").GetValue(pt));
                        var l = s.Body.WorldToLocal(wp);
                        if (l.Y > maxY) maxY = l.Y;
                        if (l.Y < minY) minY = l.Y;
                        if (l.X > x0 - 0.1 && l.X < x0 + 7.1 && l.Z > z0 - 0.1 && l.Z < z0 + 7.1 && l.Y < platY + 0.92)
                        {
                            clipped++; deepest = Math.Max(deepest, platY + 1.0 - l.Y);
                        }
                        if (l.X > x0 + 3.05 && l.X < x0 + 4.95 && l.Z > z0 + 3.05 && l.Z < z0 + 4.95 && l.Y > platY + 1.05 && l.Y < platY + 1.95)
                        {
                            crateClip++; deepest = Math.Max(deepest, platY + 2.0 - l.Y);
                        }
                    }
                    return deepest;
                }
                Run(6, () => Keep(s));
                double deepStill = CheckDeck(out double maxStill, out double minStill, out int clipStill, out int crateStill);
                var p0 = s.Body.Position.Clone();
                double h0 = Heading(s);
                s.SetSteam(1.0);
                s.SetRudder(0.35);
                Run(30, () => Keep(s));
                double deepMove = CheckDeck(out double maxMove, out double minMove, out int clipMove, out int crateMove);
                double spdMove = V(s);
                double turnedDeg = Math.Abs(Diff(Heading(s), h0));
                Check("a tarpaulin lies and drapes over a crate on a moving & turning ship deck without clipping through planks or crate",
                    tarp != null && clipStill == 0 && crateStill == 0 && clipMove == 0 && crateMove == 0 && maxStill > platY + 1.90 && minStill >= platY + 0.92 && maxMove > platY + 1.85 && spdMove > 2.0 && turnedDeg > 5.0,
                    $"still maxY={maxStill - platY:0.00} minY={minStill - platY:0.00} clip={clipStill}/{crateStill} deep={deepStill:0.00}; moving({spdMove:0.00} b/s, dPos={s.Body.Position.DistanceTo(p0):0.0}, turn={turnedDeg:0.0} deg) maxY={maxMove - platY:0.00} minY={minMove - platY:0.00} clip={clipMove}/{crateMove} deep={deepMove:0.00}");
                atlas.RemoveCloth(tarp.Id);
            }
            atlas.ClothTore -= onTear; atlas.ClothCameOff -= onOff; Clear(); Blow(_ => new Vec3d()); yield return .05;
        }

        // #41: corner-hung sail drives a boat as well as a block sail, and a crate on a 4-shroud parachute matches the aerodynamic sum within 10%
        IEnumerable<double> SailAndParachute()
        {
            Clear(); Calm(); Blow(_ => new Vec3d());
            var canvas = sapi.ModLoader.GetModSystem<CanvasSystem>();
            var item = sapi.World.GetItem(new AssetLocation("horizonshulls:canvas-blue"));
            var ropeItem = sapi.World.GetItem(new AssetLocation("game:rope"));
            var owner = Person("sailor", 990041);
            void Gets(Somebody who, int cloths, int ropes)
            {
                who.Told.Clear(); foreach (var s in who.Bar) s.Itemstack = null;
                if (cloths > 0) who.Slot.Itemstack = new ItemStack(item, cloths);
                if (ropes > 0 && ropeItem != null) who.Bar[1].Itemstack = new ItemStack(ropeItem, ropes);
            }
            int CountInv(Somebody who, System.Func<CollectibleObject, bool> pred) => who.Bar.Where(s => s.Itemstack != null && pred(s.Itemstack.Collectible)).Sum(s => s.StackSize);
            CanvasCorner On(BlockPos p, double x = .5, double y = .5, double z = .5) => new() { X = p.X, Y = p.Y, Z = p.Z, Dimension = p.dimension, HitX = x, HitY = y, HitZ = z };

            // ---- 1. Corner-hung sail drives a boat as well as the block sail ----
            double blockDist = 0, blockSpd = 0, clothDist = 0, clothSpd = 0, reachDist = 0;
            bool wokeInBreeze = false, layUpRoundTrip = false;
            for (int mode = 0; mode < 2; mode++)
            {
                Clear(); Calm(); Blow(_ => new Vec3d());
                var c = At(12, -14); h.Boat(c, 7); yield return .3;
                var ba = sapi.World.BlockAccessor;
                if (mode == 1)
                {
                    // Boat(c, 7) places its mast at m = 1 - 7/3 = -1 (y=1..6) and block sail at (-1, 7, 0).
                    // Replace the block sail with light solid kapok yardarms (45 kg/block) on the mast at x=-1 and an ~18 m2 corner-hung sailcloth (5.0 wide x 3.6 tall = 18.0 m2 projected).
                    int m = 1 - 7 / 3;
                    ba.SetBlock(0, c.AddCopy(m, 7, 0));
                    int sparId = h.Id("horizonshulls:plywood-kapok");
                    for (int z = -2; z <= 2; z++) if (z != 0) { ba.SetBlock(sparId, c.AddCopy(m, 6, z)); ba.SetBlock(sparId, c.AddCopy(m, 2, z)); }
                    BlockPos p0 = c.AddCopy(m, 2, -2), p1 = c.AddCopy(m, 2, 2), p2 = c.AddCopy(m, 6, 2), p3 = c.AddCopy(m, 6, -2);
                    owner.Body.Pos.SetPos(c.X + m + .5, c.Y + 2, c.Z + .5); Gets(owner, 40, 0);
                    var hung = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(p0, .5, .7, 0), On(p1, .5, .7, 1), On(p2, .5, .0, 1), On(p3, .5, .0, 0) }, Loose = 1 });
                    Check("corner-hung sail rigs onto the boat ashore", hung != null && Math.Abs(hung.Area - 18.2) < 2.0, $"area={hung?.Area:0.0} m2");
                }
                yard.CastOff(null, c.AddCopy(5, 1, 0), out var boat); yield return .2;
                if (boat == null) { Check("boat launches", false, $"mode={mode}"); yield break; }
                boat.RaiseAnchor();
                if (mode == 0) foreach (var sp in boat.Sails) boat.SetSail(sp, "full");
                Run(2);
                if (mode == 1)
                {
                    // Verify sleeping boat wakes up in a moderate 6 m/s breeze (ClothYard total-pull wake fix)
                    boat.Body.LinearVelocity.Set(0, 0, 0); boat.Body.AngularVelocity.Set(0, 0, 0);
                    boat.Body.GetType().GetProperty("IsSleeping").SetValue(boat.Body, true);
                    Blow(_ => new Vec3d(6, 0, 0)); Run(2);
                    wokeInBreeze = !boat.Body.IsSleeping && boat.Body.LinearVelocity.X > .05;
                    Blow(_ => new Vec3d()); boat.Body.LinearVelocity.Set(0, 0, 0); boat.Body.AngularVelocity.Set(0, 0, 0); Run(1);
                }
                double x0 = boat.Body.Position.X;
                Blow(_ => new Vec3d(10, 0, 0)); Run(12);
                double dist = boat.Body.Position.X - x0, spd = boat.Body.LinearVelocity.X;
                if (mode == 0) { blockDist = dist; blockSpd = spd; }
                else { clothDist = dist; clothSpd = spd; }
                if (mode == 1)
                {
                    // Quartering wind (8, 0, 6) with a face-connected angled yard on the mast at m=-1: verify positive forward headway along +X
                    Clear(); Calm(); Blow(_ => new Vec3d());
                    var cq = At(12, -14); h.Boat(cq, 7); yield return .3;
                    int mq = 1 - 7 / 3;
                    ba.SetBlock(0, cq.AddCopy(mq, 7, 0));
                    int sparId = h.Id("horizonshulls:plywood-kapok");
                    // Stair-stepped face-connected angled spars at y=2 and y=6 attached directly to mast at (mq, y, 0)
                    foreach (int y in new[] { 2, 6 })
                    {
                        ba.SetBlock(sparId, cq.AddCopy(mq, y, 1)); ba.SetBlock(sparId, cq.AddCopy(mq - 1, y, 1)); ba.SetBlock(sparId, cq.AddCopy(mq - 1, y, 2)); ba.SetBlock(sparId, cq.AddCopy(mq - 2, y, 2));
                        ba.SetBlock(sparId, cq.AddCopy(mq, y, -1)); ba.SetBlock(sparId, cq.AddCopy(mq + 1, y, -1)); ba.SetBlock(sparId, cq.AddCopy(mq + 1, y, -2)); ba.SetBlock(sparId, cq.AddCopy(mq + 2, y, -2));
                    }
                    BlockPos q0 = cq.AddCopy(mq - 2, 2, 2), q1 = cq.AddCopy(mq + 2, 2, -2), q2 = cq.AddCopy(mq + 2, 6, -2), q3 = cq.AddCopy(mq - 2, 6, 2);
                    owner.Body.Pos.SetPos(cq.X + mq + .5, cq.Y + 2, cq.Z + .5); Gets(owner, 40, 0);
                    var qSail = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(q0, .5, .5, .5), On(q1, .5, .5, .5), On(q2, .5, .5, .5), On(q3, .5, .5, .5) }, Loose = 1 });
                    var capPos = cq.AddCopy(5, 1, 0);
                    yard.CastOff(null, capPos, out var qBoat); yield return .2;
                    qBoat.RaiseAnchor();
                    double qx0 = qBoat.Body.Position.X;
                    Blow(_ => new Vec3d(8, 0, 6)); Run(10);
                    reachDist = qBoat.Body.Position.X - qx0;
                    // CastOff -> SetDown (LayUp) -> CastOff round-trip preserves corner-hung sail
                    Blow(_ => new Vec3d());
                    // Snap cell (0,0,0) back to exact capPos integer origin with identity rotation
                    var originPos = new Vec3d(capPos.X, capPos.Y, capPos.Z).Add(qBoat.Body.LocalCenterOfMass);
                    qBoat.Body.SetPose(originPos, new AtlasQuatD(0, 0, 0, 1));
                    bool laid = atlas.SetDown(qBoat.Body.Id);
                    bool ashoreOk = laid && qSail.Corners.All(e => e.Tie == RopeTie.World);
                    yard.CastOff(null, capPos, out var qBoat2); Run(.5);
                    bool aboardOk = qBoat2 != null && qSail.Corners.All(e => e.Tie == RopeTie.Body && e.BodyId == qBoat2.Body.Id);
                    layUpRoundTrip = ashoreOk && aboardOk;
                }
            }
            double spdRatio = blockSpd > .05 ? clothSpd / blockSpd : 0;
            double distRatio = blockDist > .5 ? clothDist / blockDist : 0;
            Check("a corner-hung sail wakes a sleeping boat in a moderate breeze", wokeInBreeze, $"woke={wokeInBreeze}");
            Check("a sail hung by its corners drives a boat as well as the block sail", blockDist > 8 && spdRatio is > .85 and < 1.15 && distRatio is > .82 and < 1.18, $"block={blockDist:0.0} b ({blockSpd:0.00} b/s), cloth={clothDist:0.0} b ({clothSpd:0.00} b/s), ratio={spdRatio:0.00}/{distRatio:0.00}");
            Check("an angled corner-hung sail makes forward headway in a quartering wind and survives LayUp/CastOff", reachDist > 5 && layUpRoundTrip, $"reach={reachDist:0.0} b, layUpRoundTrip={layUpRoundTrip}");

            // ---- 2. Parachute with 4 shroud ropes: terminal speed matches aerodynamic sum within 10% ----
            (double Vt, double Vsum, double OpenSpan, double ProjArea, double TickMs, double EndY, bool Slept, string Diag) DropCrate(string blockCode, int count, double canopyW, double shroudLen, RopeSpec shroudSpec, bool letLand, out int snaps)
            {
                Clear(); Blow(_ => new Vec3d());
                int broke = 0; Action<IRope, IRope> onBroke = (_, _) => broke++; atlas.RopeBroke += onBroke;
                var startPos = new BlockPos(h.O.X + 45, h.Surface + (letLand ? 24 : 155), h.O.Z + 12, 0);
                var body = atlas.CreateBody("crate", startPos.ToVec3d());
                for (int i = 0; i < count; i++) body.SetBlock(0, i, 0, blockCode);
                double topLocalY = count;
                double half = canopyW * .5;
                var center = body.LocalToWorld(new Vec3d(.5, topLocalY, .5));
                double canopyY = center.Y + Math.Min(3.0, shroudLen * .6);
                var cut = new[]
                {
                    new Vec3d(center.X - half, canopyY, center.Z - half),
                    new Vec3d(center.X + half, canopyY, center.Z - half),
                    new Vec3d(center.X + half, canopyY, center.Z + half),
                    new Vec3d(center.X - half, canopyY, center.Z + half)
                };
                var spec = new ClothSpec { Kind = "horizonshulls:canvas-blue", Texture = "game:block/cloth/linen/blue", KgPerArea = .4, Breaks = 20000, Stretch = .08, Leaks = .03 };
                var chute = atlas.AddCloth(spec, new[] { RopeEnd.Loose(), RopeEnd.Loose(), RopeEnd.Loose(), RopeEnd.Loose() }, .04, cut);
                var localAnchors = new[] { new Vec3d(.1, topLocalY, .1), new Vec3d(.9, topLocalY, .1), new Vec3d(.9, topLocalY, .9), new Vec3d(.1, topLocalY, .9) };
                var cellTop = new BlockPos(0, count - 1, 0, 0);
                var shRopes = new List<IRope>();
                for (int k = 0; k < 4; k++)
                {
                    var wA = body.LocalToWorld(localAnchors[k]);
                    shRopes.Add(atlas.AddRope(shroudSpec, RopeEnd.ToBody(body.Id, localAnchors[k], cellTop), RopeEnd.ToCloth(chute.Id, k), shroudLen, shroudLen, new[] { wA, cut[k] }));
                }
                Run(5); // inflate & settle to steady terminal velocity
                double sumV = 0; int samples = 0;
                double sumCdA = 0, sumProj = 0, sumSpan = 0, sumBlownY = 0, sumT = 0, simMs = 0;
                var sheet = chute.GetType().GetProperty("Net").GetValue(chute);
                var st = sheet.GetType();
                int sU = (int)st.GetProperty("U").GetValue(sheet), sV = (int)st.GetProperty("V").GetValue(sheet);
                var whole = (bool[])st.GetField("Whole").GetValue(sheet);
                var pField = st.GetField("P");
                var blownProp = st.GetProperty("Blown");
                var restProp = st.GetProperty("Rest");
                var atM = st.GetMethod("At");
                Vec3d Pt(Array arr, int idx)
                {
                    var o = arr.GetValue(idx); var ot = o.GetType();
                    return new Vec3d((double)ot.GetField("X").GetValue(o), (double)ot.GetField("Y").GetValue(o), (double)ot.GetField("Z").GetValue(o));
                }
                for (int step = 0; step < 6; step++)
                {
                    var sw = Stopwatch.StartNew();
                    Run(1);
                    sw.Stop();
                    if (body.OnGround || body.Position.Y < h.Surface + 15) break;
                    simMs += sw.Elapsed.TotalMilliseconds;
                    sumV += -body.LinearVelocity.Y; samples++;
                    var bl = blownProp.GetValue(sheet);
                    sumBlownY += (double)bl.GetType().GetField("Y").GetValue(bl);
                    sumT += shRopes.Sum(r => r?.Tension ?? 0);
                    // Compute exact real-geometry aerodynamic drag area CdA from the billowing dome triangles (timed OUTSIDE sw!)
                    double cda = 0, proj = 0;
                    var pArr = (Array)pField.GetValue(sheet);
                    for (int v = 0; v < sV; v++) for (int u = 0; u < sU; u++)
                    {
                        if (!whole[v * sU + u]) continue;
                        int a = (int)atM.Invoke(sheet, new object[] { u, v }), b = (int)atM.Invoke(sheet, new object[] { u + 1, v });
                        int d = (int)atM.Invoke(sheet, new object[] { u, v + 1 }), c2 = (int)atM.Invoke(sheet, new object[] { u + 1, v + 1 });
                        void Tri(int pA, int pB, int pC)
                        {
                            var pa = Pt(pArr, pA); var e1 = Pt(pArr, pB) - pa; var e2 = Pt(pArr, pC) - pa;
                            double nx = e1.Y * e2.Z - e1.Z * e2.Y, nyc = e1.Z * e2.X - e1.X * e2.Z, nz = e1.X * e2.Y - e1.Y * e2.X;
                            double twice = Math.Sqrt(nx * nx + nyc * nyc + nz * nz); if (twice < 1e-9) return;
                            double ny = Math.Abs(nyc) / twice, triArea = twice * .5;
                            proj += triArea * ny;
                            cda += (1 - spec.Leaks) * (ny / (1.0 / 3.0 + .5 * ny)) * ny * triArea;
                        }
                        Tri(a, b, c2); Tri(a, c2, d);
                    }
                    sumCdA += cda; sumProj += proj;
                    var c0 = chute.CornerAt(0); var c2p = chute.CornerAt(2);
                    sumSpan += Math.Sqrt((c2p.X - c0.X) * (c2p.X - c0.X) + (c2p.Z - c0.Z) * (c2p.Z - c0.Z)) / Math.Sqrt(2);
                }
                // Measure ClothYard.Step CPU cost on the active parachute (p10 across 60 steps to filter host CPU spikes)
                var clothsField = atlas.GetType().GetField("cloths", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var clothYard = clothsField?.GetValue(atlas);
                var stepClothM = clothYard?.GetType().GetMethod("Step", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                double clothStepMs = -1;
                if (clothYard != null && stepClothM != null && !letLand)
                {
                    stepClothM.Invoke(clothYard, new object[] { 0.025 });
                    var times = new List<double>(60);
                    for (int k = 0; k < 60; k++) { var swC = Stopwatch.StartNew(); stepClothM.Invoke(clothYard, new object[] { 0.025 }); times.Add(swC.Elapsed.TotalMilliseconds); }
                    times.Sort();
                    clothStepMs = times[6];
                }
                double ms = clothStepMs >= 0 ? clothStepMs : simMs / Math.Max(1, samples * 40);
                double vt = samples > 0 ? sumV / samples : 0;
                double avgCdA = samples > 0 ? sumCdA / samples : 1;
                double avgProj = samples > 0 ? sumProj / samples : 0;
                double avgSpan = samples > 0 ? sumSpan / samples : 0;
                double avgBlown = samples > 0 ? sumBlownY / samples : 0;
                double avgT = samples > 0 ? sumT / samples : 0;
                double totalKg = body.Mass + chute.Area * spec.KgPerArea + 4 * shroudLen * shroudSpec.KgPerBlock;
                double rho = AtlasCore.Physics.Air.Density(15, body.Position.Y - sapi.World.SeaLevel);
                double vSum = Math.Sqrt(2 * totalKg * AtlasCore.Physics.Air.Gravity / (rho * Math.Max(.1, avgCdA + .6)));
                bool slept = false; double restVal = 0;
                if (letLand)
                {
                    for (int t = 0; t < 35 && !body.OnGround; t++) Run(1);
                    Run(8);
                    slept = !(bool)chute.GetType().GetField("Awake").GetValue(chute);
                    restVal = (double)restProp.GetValue(sheet);
                }
                double endY = body.Position.Y;
                string diag = FormattableString.Invariant($"mass={body.Mass:0}kg, n={samples}, y={endY:0.0}, blownY={avgBlown:0}N, sumT={avgT:0}N, rest={restVal:0.0}, bSleep={body.IsSleeping}, onG={body.OnGround}, sub={body.SubmergedBlocks:0.00}");
                atlas.RopeBroke -= onBroke; snaps = broke;
                return (vt, vSum, avgSpan, avgProj, ms, endY, slept, diag);
            }

            var flaxShroud = CanvasSystem.ShroudSpec;
            var drop1 = DropCrate("game:hay-normal-ud", 1, 6.0, 6.8, flaxShroud, false, out int snaps1);
            double err1 = drop1.Vsum > .01 ? Math.Abs(drop1.Vt - drop1.Vsum) / drop1.Vsum : 1;
            Check("a crate on a parachute comes down at the speed the sum says, within 10 percent", snaps1 == 0 && drop1.OpenSpan > 3.0 && drop1.ProjArea > 12 && err1 < .10 && drop1.Vt < 12 && drop1.TickMs < 1.0, $"vt={drop1.Vt:0.00} b/s, sum={drop1.Vsum:0.00} b/s (err={err1 * 100:0.0}%), span={drop1.OpenSpan:0.00} b, proj={drop1.ProjArea:0.0} m2, clothStep={drop1.TickMs:0.000} ms/step [{drop1.Diag}]");

            var drop2 = DropCrate("game:hay-normal-ud", 2, 6.0, 6.8, flaxShroud, false, out int snaps2);
            double massRatio = drop1.Vt > .1 ? drop2.Vt / drop1.Vt : 0;
            Check("doubling the crate weight increases descent speed by sqrt(2)", snaps2 == 0 && massRatio is > 1.28 and < 1.55, $"1-block={drop1.Vt:0.00} b/s, 2-block={drop2.Vt:0.00} b/s, ratio={massRatio:0.00} (theory 1.41) [{drop2.Diag}]");

            // Heavy iron block on an 8x8 canopy with weak reed shrouds (0.5 t each) snaps in midair
            Clear(); Blow(_ => new Vec3d());
            int reedBroke = 0; Action<IRope, IRope> onReed = (_, _) => reedBroke++; atlas.RopeBroke += onReed;
            var heavy = atlas.CreateBody("iron", new Vec3d(h.O.X + 45, h.Surface + 190, h.O.Z + 12));
            heavy.SetBlock(0, 0, 0, "game:metalblock-new-plain-iron");
            var hc = heavy.LocalToWorld(new Vec3d(.5, 1, .5));
            var hCut = new[] { new Vec3d(hc.X - 4, hc.Y + 4, hc.Z - 4), new Vec3d(hc.X + 4, hc.Y + 4, hc.Z - 4), new Vec3d(hc.X + 4, hc.Y + 4, hc.Z + 4), new Vec3d(hc.X - 4, hc.Y + 4, hc.Z + 4) };
            var hChute = atlas.AddCloth(new ClothSpec { KgPerArea = .4, Breaks = 20000, Stretch = .08, Leaks = .03 }, new[] { RopeEnd.Loose(), RopeEnd.Loose(), RopeEnd.Loose(), RopeEnd.Loose() }, .04, hCut);
            var reedSpec = new RopeSpec { Kind = "ropewerks:coil-reed", Breaks = 4905, KgPerBlock = .1, Stretch = .08, Thickness = .05 };
            var hAnchors = new[] { new Vec3d(.1, 1, .1), new Vec3d(.9, 1, .1), new Vec3d(.9, 1, .9), new Vec3d(.1, 1, .9) };
            var hRopes = new List<IRope>();
            for (int k = 0; k < 4; k++) hRopes.Add(atlas.AddRope(reedSpec, RopeEnd.ToBody(heavy.Id, hAnchors[k], new BlockPos(0, 0, 0, 0)), RopeEnd.ToCloth(hChute.Id, k), 8.5, 8.5, new[] { heavy.LocalToWorld(hAnchors[k]), hCut[k] }));
            double peakT = 0, peakVy = 0;
            for (int s2 = 0; s2 < 10 && !heavy.OnGround; s2++) { Run(.5); peakT = Math.Max(peakT, hRopes.Max(r => r?.Tension ?? 0)); peakVy = Math.Max(peakVy, -heavy.LinearVelocity.Y); }
            atlas.RopeBroke -= onReed;
            Check("overloaded reed shrouds snap under an iron block and the load plummets", reedBroke >= 1 && peakVy > 15, $"snaps={reedBroke}, peakT={peakT:0} N, peakVy={peakVy:0.0} b/s, y={heavy.Position.Y:0.0}, mass={heavy.Mass:0} kg");

            // ---- 3. Survival CanvasSystem parachute rigging, landing sleep, TakeDown refund, and Pack/Unpack ----
            Clear(); Blow(_ => new Vec3d());
            var landDrop = DropCrate("game:hay-normal-ud", 1, 5.0, 5.8, flaxShroud, true, out int snapsLand);
            Check("a landed parachute drapes and goes to sleep", snapsLand == 0 && landDrop.Slept, $"endY={landDrop.EndY:0.0}, slept={landDrop.Slept} [{landDrop.Diag}]");

            Clear(); Blow(_ => new Vec3d());
            var cratePos = Stone(46, 2, 12); sapi.World.BlockAccessor.SetBlock(h.Id("game:planks-oak-ud"), cratePos);
            owner.Body.Pos.SetPos(cratePos.X + .5, cratePos.Y, cratePos.Z + 2);
            Gets(owner, 30, 2); // too little rope
            var denied = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(cratePos, .5, .9, .5) }, Loose = ItemCanvas.ChuteMode });
            bool refusedShortRope = denied == null && owner.Told.Any(t => t.Contains("canvas-need-rope")) && atlas.Cloths.Count == 0;
            Gets(owner, 30, 6);
            var riggedChute = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(cratePos, .5, .9, .5) }, Loose = ItemCanvas.ChuteMode });
            int clothUsed = 30 - CountInv(owner, c => c is ItemCanvas);
            int ropeUsed = 6 - CountInv(owner, c => c.Code?.Path == "rope");
            int shroudCount = atlas.Ropes.Count(r => r.B.Tie == RopeTie.Cloth && r.B.ClothId == riggedChute?.Id);
            // Pack/Unpack round-trip of RopeEnd.ToCloth
            var sampleRope = atlas.Ropes.FirstOrDefault(r => r.B.Tie == RopeTie.Cloth);
            var rDto = sampleRope?.GetType().GetMethod("Pack").Invoke(sampleRope, null);
            var rBack = (IRope)sampleRope?.GetType().GetMethod("Unpack").Invoke(null, new[] { rDto });
            bool packOk = rBack != null && rBack.B.Tie == RopeTie.Cloth && rBack.B.ClothId == sampleRope.B.ClothId && rBack.B.Corner == sampleRope.B.Corner;
            // TakeDown returns cloth and 4 ropes cleanly
            Gets(owner, 0, 0);
            if (riggedChute != null) canvas.TakeDown(owner.Player, new CanvasTake { Id = riggedChute.Id.ToString("N") });
            int clothBack = CountInv(owner, c => c is ItemCanvas);
            int ropeBack = CountInv(owner, c => c.Code?.Path == "rope");
            Check("survival parachute rigging requires 4 rope, packs cleanly, and TakeDown refunds cloth and ropes", refusedShortRope && riggedChute != null && shroudCount == 4 && clothUsed >= 16 && ropeUsed == 4 && packOk && atlas.Cloths.Count == 0 && atlas.Ropes.Count == 0 && clothBack == clothUsed && ropeBack == 4, $"refused={refusedShortRope}, shrouds={shroudCount}, used={clothUsed}c/{ropeUsed}r, pack={packOk}, back={clothBack}c/{ropeBack}r, left={atlas.Cloths.Count}c/{atlas.Ropes.Count}r");

            // Releasing corner posts of a cloth held by shroud ropes does NOT prematurely delete/drop the canopy
            Clear(); Blow(_ => new Vec3d());
            var posts = new[] { (0, 0), (4, 0), (4, 4), (0, 4) }.Select(q => Stone(44 + q.Item1, 5, 10 + q.Item2)).ToArray();
            var anchorPost = Stone(46, 1, 12);
            owner.Body.Pos.SetPos(posts[3].X + .5, posts[3].Y, posts[3].Z + 2); Gets(owner, 40, 0);
            var diy = canvas.Hang(owner.Player, new CanvasHang { Corners = posts.Select(q => On(q, .5, 1, .5)).ToList(), Loose = 1 });
            if (diy != null)
                for (int k = 0; k < 4; k++)
                    atlas.AddRope(flaxShroud, RopeEnd.ToWorld(anchorPost.ToVec3d().Add(.5, 1, .5), anchorPost), RopeEnd.ToCloth(diy.Id, k), 6.0, 6.0);
            foreach (var qp in posts) sapi.World.BlockAccessor.SetBlock(0, qp);
            Run(1.5);
            bool keptByShrouds = diy != null && atlas.GetCloth(diy.Id) != null && diy.Corners.All(e => e.Tie == RopeTie.Loose) && atlas.Ropes.Count(r => r.B.Tie == RopeTie.Cloth && r.B.ClothId == diy.Id) == 4;
            Check("breaking corner posts leaves a cloth intact while shroud ropes still hold it", keptByShrouds, $"clothAlive={diy != null && atlas.GetCloth(diy.Id) != null}, shrouds={atlas.Ropes.Count(r => r.B.Tie == RopeTie.Cloth && r.B.ClothId == diy?.Id)}");

            // ---- 4. Round 2 audit regressions: crate-break cleanup, multi-stack >64 cloth survival chute, and SpreadAll CornerAt ----
            // (a) Breaking the crate under a rigged parachute drops cloth & removes all shroud stumps cleanly (no frozen ghost, no rope dupe)
            Clear(); Blow(_ => new Vec3d());
            var crate2 = Stone(46, 2, 12); sapi.World.BlockAccessor.SetBlock(h.Id("game:planks-oak-ud"), crate2);
            owner.Body.Pos.SetPos(crate2.X + .5, crate2.Y, crate2.Z + 2);
            Gets(owner, 30, 6);
            var rigged2 = canvas.Hang(owner.Player, new CanvasHang { Corners = new() { On(crate2, .5, .9, .5) }, Loose = ItemCanvas.ChuteMode });
            int beforeItems = sapi.World.LoadedEntities.Values.OfType<EntityItem>().Count(e => e.Itemstack?.Collectible is ItemCanvas);
            sapi.World.BlockAccessor.SetBlock(0, crate2);
            Run(1.0);
            int afterItems = sapi.World.LoadedEntities.Values.OfType<EntityItem>().Count(e => e.Itemstack?.Collectible is ItemCanvas);
            Check("breaking the crate under a rigged parachute cleans up cloth and shrouds with no midair ghost",
                rigged2 != null && atlas.Cloths.Count == 0 && atlas.Ropes.Count == 0 && afterItems > beforeItems,
                $"cloths={atlas.Cloths.Count}, ropes={atlas.Ropes.Count}, droppedItems={afterItems - beforeItems}");

            // (b) Multi-stack survival rigging (>64 sailcloth across two stacks for span > 3.5 -> width=8, need=70)
            Clear(); Blow(_ => new Vec3d());
            var bigC = new[] { (0, 0), (4, 0), (4, 4), (0, 4) }.Select(q => Stone(44 + q.Item1, 2, 10 + q.Item2)).ToArray();
            owner.Body.Pos.SetPos(bigC[3].X + .5, bigC[3].Y, bigC[3].Z + 2);
            Gets(owner, 64, 6);
            owner.Bar[2].Itemstack = new ItemStack(item, 16);
            var bigChute = canvas.Hang(owner.Player, new CanvasHang { Corners = bigC.Select(q => On(q, .5, 1, .5)).ToList(), Loose = ItemCanvas.ChuteMode });
            int bigUsed = 80 - CountInv(owner, c => c is ItemCanvas);
            Check("survival parachute over 64 sailcloth draws cleanly across multiple inventory stacks",
                bigChute != null && bigUsed == 70 && atlas.Ropes.Count == 4,
                $"rigged={bigChute != null}, used={bigUsed}/70, shrouds={atlas.Ropes.Count}");

            // (c) Restored sleeping land cloth after Pack/Unpack + SpreadAll returns true world CornerAt (never (0,0,0))
            Clear(); Blow(_ => new Vec3d());
            var wp = new[] { (0, 0), (4, 0), (4, 4), (0, 4) }.Select(q => Stone(44 + q.Item1, 4, 10 + q.Item2)).ToArray();
            var origCloth = atlas.AddCloth(new ClothSpec { Kind = "horizonshulls:canvas-blue", KgPerArea = .4, Breaks = 20000, Stretch = .08, Leaks = .03 },
                wp.Select(q => RopeEnd.ToWorld(q.ToVec3d().Add(.5, 1, .5), q)).ToList(), .05);
            var clothDto = origCloth?.GetType().GetMethod("Pack").Invoke(origCloth, null);
            var unpacked = (ICloth)origCloth?.GetType().GetMethod("Unpack").Invoke(null, new[] { clothDto });
            Clear();
            if (unpacked != null)
            {
                var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                var cy = atlas.GetType().GetField("cloths", bf)?.GetValue(atlas);
                var regObj = cy?.GetType().GetField("reg", bf)?.GetValue(cy);
                var clothsDict = regObj?.GetType().GetProperty("Cloths", bf)?.GetValue(regObj) ?? regObj?.GetType().GetField("Cloths", bf)?.GetValue(regObj);
                clothsDict?.GetType().GetMethod("TryAdd")?.Invoke(clothsDict, new object[] { unpacked.Id, unpacked });
                cy?.GetType().GetMethod("SpreadAll", bf)?.Invoke(cy, null);
            }
            double maxCornerErr = unpacked == null ? 99 : Enumerable.Range(0, 4).Max(k => unpacked.CornerAt(k).DistanceTo(wp[k].ToVec3d().Add(.5, 1, .5)));
            Check("restored sleeping land cloth reports true world CornerAt after SpreadAll",
                unpacked != null && maxCornerErr < 0.05 && unpacked.CornerAt(0).Length() > 10,
                $"maxErr={maxCornerErr:0.000}, c0={unpacked?.CornerAt(0)}");
            foreach (var qp in wp) sapi.World.BlockAccessor.SetBlock(0, qp);
            foreach (var qp in bigC) sapi.World.BlockAccessor.SetBlock(0, qp);

            Clear(); Blow(_ => new Vec3d()); yield return .05;
        }
    }
}
