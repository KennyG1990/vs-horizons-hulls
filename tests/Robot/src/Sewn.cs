using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>The practice ship without her balloon: a ring on the middle burner instead, and all the cloth in hand.</summary>
        (BlockPos Ring, int Cloth) Unsewn(BlockPos c, string onto = "horizonshulls:mouth")
        {
            Room(); var ba = sapi.World.BlockAccessor; h.Airship(c); int cloth = 0; for (int x = -30; x <= 30; x++) for (int y = 1; y <= 36; y++) for (int z = -16; z <= 16; z++) { var p = c.AddCopy(x, y, z); var b = ba.GetBlock(p); if (b is BlockBalloonCloth) cloth++; if (b is BlockBalloonCloth || b is BlockRigging) ba.SetBlock(0, p); }
            var ring = c.AddCopy(0, 2, 0); ba.SetBlock(h.Id(onto), ring); return (ring, cloth);
        }

        /// <summary>The ring on the ship, for somebody who comes to fill it by hand.</summary>
        public static BlockPos Ring; public static int InHand;
        IEnumerable<double> Launderette(Vintagestory.API.Server.IServerPlayer p)
        {
            Clear(); Ring = null; Blow(_ => new Vec3d(2, 0, .7)); yield return .5; var ba = sapi.World.BlockAccessor; var c = At(60, 45); c.Y = ba.GetTerrainMapheightAt(c) + 1; var here = p != null ? new[] { p } : sapi.World.AllOnlinePlayers.Cast<Vintagestory.API.Server.IServerPlayer>().ToArray(); int seat = 0;
            foreach (var q in here) { if (p == null) { sapi.Permissions.SetRole(q, "admin"); q.WorldData.CurrentGameMode = EnumGameMode.Creative; q.WorldData.FreeMove = q.Entity.Controls.IsFlying = true; q.BroadcastPlayerData(); } q.Entity.TeleportToDouble(c.X + 2 + 3 * seat++, c.Y + 2, c.Z + 12); } yield return 2; var (ring, cloth) = Unsewn(c, "game:air"); InHand = cloth;
            foreach (var who in here) { var bar = who.InventoryManager.GetHotbarInventory(); for (int i = 0; i < 10; i++) { bar[i].Itemstack = i == 0 ? new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:mouth"))) : i == 9 ? new ItemStack(sapi.World.GetItem(new AssetLocation("horizonshulls:canvas-red")), 64) : i < 8 ? new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:balloon-" + (i == 1 ? "red" : "plain"))), 64) : null; bar[i].MarkDirty(); } }
            Ring = ring; Log($"WAITING for {cloth} blocks of cloth"); while (true) yield return 1;
        }

        // a balloon sewn onto a ring: no cloth lost, no cloth made, and it flies like the one that was built by hand
        IEnumerable<double> SewnOn()
        {
            Clear(); Blow(_ => new Vec3d()); var ba = sapi.World.BlockAccessor; var tick = typeof(MouthEntity).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Instance); MouthEntity At(BlockPos p) => ba.GetBlockEntity(p) as MouthEntity; void Pass(BlockPos p, double sec) { for (double t = 0; t < sec; t += .25) tick.Invoke(At(p), new object[] { .25f }); } int Hung(BlockPos p) { int n = 0; for (int x = -30; x <= 30; x++) for (int y = 0; y <= 40; y++) for (int z = -30; z <= 30; z++) if (ba.GetBlock(p.AddCopy(x, y, z)) is BlockBalloonCloth) n++; return n; }
            foreach (var (cloth, stretched) in new[] { (100, false), (600, false), (2200, false), (2200, true), (6000, true) }) { var w = System.Diagnostics.Stopwatch.StartNew(); var e = SewnBag.From(cloth, stretched, true); double ms = w.Elapsed.TotalMilliseconds; double ball = 4 / 3.0 * Math.PI * e.Long * e.Wide * e.Wide; Check($"{cloth} blocks of cloth, {(stretched ? "long" : "round")}: as large as they are enough for", e.Skin.Count <= cloth && e.Skin.Count > cloth * .93 && Math.Abs(e.Volume / ball - 1) < .12 && e.Skin.Distinct().Count() == e.Skin.Count && ms < 400, $"{2 * e.Long:0} long, {2 * e.Wide:0} wide, {e.Skin.Count} used, {e.Volume} blocks of air, worked out in {ms:0} ms"); }
            Check("too little cloth is no balloon", SewnBag.From(59, false, true) == null, $"59 blocks");
            // the ship as she was built by hand, to compare
            var hand = Flyer(45, h.Surface + 1, 0); double byHand = hand.Body.Bags[0].Volume, handLift = hand.MostLift; Clear(); yield return .05;
            var c = new BlockPos(h.O.X + 45, h.Surface + 1, h.O.Z, 0); var (ring, have) = Unsewn(c); var mouth = At(ring); Check("the ring is on the burner and empty", mouth != null && mouth.Cloth == 0 && !mouth.Fill(null), $"{have} blocks of cloth in hand"); if (mouth == null) yield break;
            mouth.Sew("plain", have - 300); mouth.Sew("red", 300); typeof(MouthEntity).GetProperty("Stretched").SetValue(mouth, true); int before = mouth.Cloth; double kg = mouth.Kg;
            var stone = ring.AddCopy(3, 12, 0); ba.SetBlock(h.Id("game:rock-granite"), stone); bool blocked = !mouth.Fill(null); ba.SetBlock(0, stone); Check("something stands in the way: it does not fill", blocked && mouth.State == MouthState.Folded, $"{mouth.State}");
            bool lit = mouth.Fill(null); Pass(ring, mouth.Takes / 2); double half = mouth.Filled; int none = Hung(ring); var tree = new TreeAttribute(); mouth.ToTreeAttributes(tree); var copy = new MouthEntity { Block = mouth.Block, Pos = ring }; copy.FromTreeAttributes(tree, sapi.World); Check("saved and loaded while it fills, it goes on from there", lit && copy.State == MouthState.Filling && copy.Cloth == before && Math.Abs(copy.Filled - half) < .01 && none == 0, $"{copy.Filled:0} of {copy.Takes:0} s, {copy.Cloth} blocks, {none} standing already");
            var took = System.Diagnostics.Stopwatch.StartNew(); Pass(ring, mouth.Takes / 2 + .5); double set = took.Elapsed.TotalMilliseconds; int hung = Hung(ring), over = mouth.Cloth; Check("then it stands, and every block of cloth is accounted for", mouth.State == MouthState.Full && hung + over == before && over < before * .07, $"{hung} hang, {over} left over, {before} sewn on; ring weighed {kg:0} kg and now {mouth.Kg:0}; set in {set:0} ms"); yield return .5;
            var again = Hung(ring); mouth.Fold(null); int gone = Hung(ring); Check("folded up again, all of it is back", gone == 0 && mouth.Cloth == before && mouth.State == MouthState.Folded, $"{again} hung, {gone} left there, {mouth.Cloth} in the ring"); mouth.Fill(null); Pass(ring, mouth.Takes + .5); yield return .5;
            yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); if (s == null) { Check("she is launched", false, $"not"); yield break; } s.RaiseAnchor(); Warm(s, .97); double sewnAir = s.Body.Bags.Count > 0 ? s.Body.Bags[0].Volume : 0; Up(s, 12);
            Check("launched, she carries what the one built by hand carries, and flies", s.Body.Bags.Count == 1 && Math.Abs(sewnAir / byHand - 1) < .08 && Math.Abs(s.MostLift / handLift - 1) < .08 && s.Height(ba) > 9, $"{sewnAir:0} blocks of air, by hand {byHand:0}; lifts {s.MostLift:0} kg, by hand {handLift:0}; weighs {s.Body.Mass:0}; {s.Height(ba):0.0} up, tilt {Tilt(s.Body):0.0}"); yield return .05; Clear();
            // a corner of it torn off before it is folded: that much is missing
            (ring, have) = Unsewn(c); mouth = At(ring); mouth.Sew("blue", 900); mouth.Fill(null); Pass(ring, mouth.Takes + .5); int stood = Hung(ring) + mouth.Cloth; int torn = 0; for (int y = 30; y > 4 && torn < 5; y--) for (int x = -3; x <= 3 && torn < 5; x++) { var p = ring.AddCopy(x, y, 0); if (ba.GetBlock(p) is BlockBalloonCloth) { ba.SetBlock(0, p); torn++; } } mouth.Fold(null); Check("what was torn off is missing when it is folded", stood == 900 && mouth.Cloth == 900 - torn, $"{torn} torn off, {mouth.Cloth} of {stood} back"); foreach (var q in mouth.Stacks()) if (q.StackSize > 64) Check("it falls out in stacks", false, $"{q.StackSize}"); ba.SetBlock(0, ring); Room(); yield return .05;
        }
    }
}
