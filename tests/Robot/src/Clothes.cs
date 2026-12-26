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
                Check("a square of cloth across the wind pulls the ship along, as hard as the sum says", gone > drift0 * 1.02 && pulls / says is > .7 and < 1.25, $"in 6 s {gone:0.00} blocks downwind, without it {drift0:0.00}; pulls {pulls:0} N, a board would get {says:0}; a tick {ms1:0.00} ms, without it {ms0:0.00}");
                // and when the ship is gone
                int n = atlas.Cloths.Count; atlas.RemoveBody(s.Body.Id); Run(1.5); Check("the ship is gone: the cloth hangs on nothing", sail.Corners.All(c => c.Tie == RopeTie.Loose), $"{n} before, corners {string.Join(" ", sail.Corners.Select(c => c.Tie))}"); atlas.RemoveCloth(sail.Id);
            }
            atlas.ClothTore -= onTear; atlas.ClothCameOff -= onOff; Clear(); Blow(_ => new Vec3d()); yield return .05;
        }
    }
}
