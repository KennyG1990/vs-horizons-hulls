using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Cloth in the real game: an awning, a flag, a tarpaulin and a sail, in calm air, a breeze and a storm, and what it costs a frame. runclient.sh cloth</summary>
    public sealed partial class Hands
    {
        /// <summary>A balloon from one ring: set it, sew cloth on, light it, watch it stand up, launch. runclient.sh fill</summary>
        IEnumerable<double> Fills()
        {
            capi.SendChatMessage("/gamemode creative"); foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            foreach (var w in Until(() => Robot.Ring != null, 60)) yield return w; if (Robot.Ring == null) { Check("the ship is there", false, $"no ship"); yield break; } var r = Robot.Ring; var ba = capi.World.BlockAccessor; yield return 2; Vec3d At(double x, double y, double z) => r.ToVec3d().Add(x + .5, y, z + .5); HorizonsHulls.MouthEntity M() => ba.GetBlockEntity(r) as HorizonsHulls.MouthEntity;
            foreach (var w in Stand(At(1.2, -1, 2), () => At(0, -.4, 0))) yield return w; Pick(0); yield return .4; Look(At(0, -.15, 0)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => M() != null, 4)) yield return w; Check("one click sets the ring on the burner", M() != null, $"{ba.GetBlock(r).Code}"); if (M() == null) yield break;
            int clicks = 0, want = Robot.InHand; while (M().Cloth + 64 <= want && clicks < 60) { Pick(1 + (clicks < 4 ? 0 : 1 + clicks % 6)); yield return .05; Look(At(0, .5, 0)); yield return .05; int was = M().Cloth; foreach (var w in Click()) yield return w; clicks++; foreach (var w in Until(() => M().Cloth > was, 3)) yield return w; if (clicks is 1 or 12) foreach (var w in Shot("f1-heap-" + clicks)) yield return w; }
            Check("the cloth goes on a stack at a time", M().Cloth > want - 64, $"{clicks} clicks for {M().Cloth} blocks of cloth");
            Pick(8); yield return .2; Look(At(0, .5, 0)); yield return .2; Key("ctrl", true); yield return .2; foreach (var w in Click()) yield return w; Key("ctrl", false); foreach (var w in Until(() => M().Stretched, 3)) yield return w; Check("Ctrl and click makes it a long one", M().Stretched, $"{Says(r)}"); foreach (var w in Shot("f2-what-it-says", true)) yield return w; { var shade = AppDomain.CurrentDomain.GetAssemblies().First(q => q.GetName().Name == "AtlasCore" || q.GetTypes().Any(t => t.Name == "ClothView")).GetTypes().First(t => t.Name == "ClothView").GetField("Shade", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static); foreach (var w in Stand(At(4, 1.6, 5), () => At(0, 0, 0))) yield return w; Look(At(0, 0, 0)); foreach (int k in new[] { 0, 1, 2 }) { shade.SetValue(null, k); yield return 1; foreach (var w in Shot("g" + k)) yield return w; } shade.SetValue(null, 0); }
            foreach (var w in Stand(At(16, 5, 24), () => At(0, 5, 0))) yield return w; Look(At(0, 5, 0)); foreach (var w in Shot("f3-before")) yield return w; foreach (var w in Stand(At(1.2, -1, 2), () => At(0, .5, 0))) yield return w; Look(At(0, .5, 0)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => M().State == HorizonsHulls.MouthState.Filling, 3)) yield return w; Check("an empty hand lights it", M().State == HorizonsHulls.MouthState.Filling, $"{M().State}"); double takes = M().Takes;
            foreach (var w in Stand(At(22, 6, 32), () => At(0, 9, 0))) yield return w; var took = new List<double>(); long last = capi.ElapsedMilliseconds; for (int k = 1; k <= 7; k++) { while (M() is { State: HorizonsHulls.MouthState.Filling } m && m.Filled < takes * k / 7.2) { yield return .001; long now = capi.ElapsedMilliseconds; took.Add(now - last); last = now; } Look(At(0, 9, 0)); foreach (var w in Shot("f4-fills-" + k)) yield return w; last = capi.ElapsedMilliseconds; }
            took.Sort(); Check("while it fills the game stays smooth", took[took.Count * 19 / 20] < 40, $"a look every {took[took.Count / 2]:0} ms, one in twenty {took[took.Count * 19 / 20]:0}"); foreach (var w in Until(() => M().State == HorizonsHulls.MouthState.Full, 20)) yield return w; for (int k = 0; k < 4; k++) { foreach (var w in Shot("f4-then-" + k)) yield return w; yield return .3; } yield return 1.5; Check("it stands", M().State == HorizonsHulls.MouthState.Full, $"{Says(r)}"); Look(At(0, 9, 0)); foreach (var w in Shot("f5-stands")) yield return w;
            var cap = r.AddCopy(6, -1, 0); foreach (var w in Stand(At(4.4, -1, 1), () => cap.ToVec3d().Add(.5, .5, .5))) yield return w; Look(cap.ToVec3d().Add(.5, .5, .5)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => mine.GetAllBodies().Count > 0, 5)) yield return w; var ship = mine.GetAllBodies().FirstOrDefault(); Check("the capstan launches her", ship is { Bags.Count: 1 }, $"{ship?.BlockCount} blocks, {ship?.Bags.FirstOrDefault()?.Volume:0} blocks of air"); yield return 2; foreach (var w in Stand(At(22, 6, 32), () => At(0, 9, 0))) yield return w; Look(At(0, 9, 0)); foreach (var w in Shot("f6-launched")) yield return w;
        }

        /// <summary>Two players on a server: one sews and lights a balloon and hangs up a cloth, the other only looks. Both have to see the same. two.py cloth</summary>
        IEnumerable<double> Duo(bool sews)
        {
            string me = "I look"; if (!listening) { listening = true; capi.Event.ChatMessage += (_, m, _, _) => { int i = m.IndexOf("cue "); if (i >= 0) heard.Add(m[(i + 4)..].Trim()); }; } foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            BlockPos engine = null; foreach (var w in Until(() => (engine = FindBlock("horizonshulls:engine", 30)) != null, 60, "the ship without a balloon is there")) yield return w; if (engine == null) { Check("the ship is there", false, $"no engine"); yield break; } yield return 3; var r = engine.AddCopy(3, 1, 0); var ba = capi.World.BlockAccessor; Vec3d At(double x, double y, double z) => r.ToVec3d().Add(x + .5, y, z + .5); HorizonsHulls.MouthEntity M() => ba.GetBlockEntity(r) as HorizonsHulls.MouthEntity;
            var view = mine.GetType().GetField("clothView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(mine); int Bags() => ((System.Collections.ICollection)view.GetType().GetField("bags", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(view)).Count; int Hung() { int n = 0; for (int y = 1; y < 24; y++) for (int x = -14; x <= 14; x++) for (int z = -14; z <= 14; z++) if (ba.GetBlock(r.AddCopy(x, y, z)) is HorizonsHulls.BlockBalloonCloth) n++; return n; }
            if (sews)
            {
                foreach (var w in Hear("I look", 60)) yield return w; foreach (var w in Stand(At(1.2, -1, 2), () => At(0, -.4, 0))) yield return w; Pick(0); yield return .5; Look(At(0, -.15, 0)); yield return .4; foreach (var w in Click()) yield return w; foreach (var w in Until(() => M() != null, 6, "the ring is set")) yield return w; if (M() == null) yield break;
                for (int k = 0; k < 10; k++) { Pick(1 + k % 7); yield return .1; Look(At(0, .5, 0)); yield return .1; int was = M().Cloth; foreach (var w in Click()) yield return w; foreach (var w in Until(() => M().Cloth > was, 4, "a stack is sewn on")) yield return w; }
                Say("sewn " + M().Cloth); foreach (var w in Hear("seen it", 30)) yield return w; Pick(8); yield return .3; Look(At(0, .5, 0)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => M().State == HorizonsHulls.MouthState.Filling, 5, "it is lit")) yield return w; Say("lit");
            }
            else { yield return 3; Say(me); foreach (var w in Until(() => heard.Any(q => q.StartsWith("sewn ")), 90, "the other one has sewn")) yield return w; yield return 1; string says = heard.First(q => q.StartsWith("sewn ")); Check("the onlooker sees the ring and as much cloth on it", M() != null && says == "sewn " + M().Cloth && Bags() == 1, $"the other says '{says}', I read {M()?.Cloth}, {Bags()} heap"); if (M() == null) yield break; Say("seen it"); foreach (var w in Hear("lit", 20)) yield return w; }
            foreach (var w in Stand(At(sews ? 14 : -14, 6, 20), () => At(0, 7, 0))) yield return w; double takes = M().Takes; long begun = capi.ElapsedMilliseconds; foreach (double share in new[] { .35, .7, .95 }) { while (M() is { State: HorizonsHulls.MouthState.Filling } m && m.Filled < takes * share) yield return .02; Look(At(0, 7, 0)); foreach (var w in Shot($"{(sews ? "sewer" : "onlooker")}-{share * 100:0}")) yield return w; }
            foreach (var w in Until(() => M()?.State == HorizonsHulls.MouthState.Full, 20, "it is full")) yield return w; foreach (var w in Until(() => Hung() > 500 && Bags() == 0, 15, "the balloon stands and the loose cloth is gone")) yield return w; int hung = Hung(); Check("it stands, block for block", M()?.State == HorizonsHulls.MouthState.Full && hung + M().Cloth == 640 && Bags() == 0, $"{hung} blocks hang, {M()?.Cloth} left over, {Bags()} loose"); foreach (var w in Shot((sews ? "sewer" : "onlooker") + "-stands")) yield return w;
            // a cloth between three things on the ship, seen by both
            var a = r.AddCopy(-6, 1, 0); var b = r.AddCopy(-9, 1, 0); var c = r.AddCopy(-9, -1, 0);
            if (sews)
            {
                foreach (var w in Hear("stands here too", 30)) yield return w; Pick(9); yield return .4; foreach (var q in new[] { a, b, c }) { foreach (var w in Stand(q.ToVec3d().Add(.5, .2, 3), () => q.ToVec3d().Add(.5, .6, 1))) yield return w; Look(q.ToVec3d().Add(.5, .6, .8)); yield return .4; if (q == c) { Key("shift", true); Key("sneak", true); yield return .2; } foreach (var w in Click()) yield return w; } Key("shift", false); Key("sneak", false); foreach (var w in Until(() => mine.Cloths.Count > 0, 6, "the cloth hangs")) yield return w; var hangs = mine.Cloths.FirstOrDefault(); Say(FormattableString.Invariant($"hung {hangs?.Area ?? 0:0.00}")); foreach (var w in Hear("seen the cloth", 30)) yield return w;
            }
            else { Say("stands here too"); foreach (var w in Until(() => heard.Any(q => q.StartsWith("hung ")), 60, "the other one has hung up a cloth")) yield return w; foreach (var w in Until(() => mine.Cloths.Count > 0, 6, "I see it")) yield return w; string says = heard.FirstOrDefault(q => q.StartsWith("hung ")) ?? "?"; var hangs = mine.Cloths.FirstOrDefault(); Check("the onlooker sees the same cloth", hangs != null && says == FormattableString.Invariant($"hung {hangs.Area:0.00}") && hangs.Area > .5, $"the other says '{says}', I see {hangs?.Area:0.00}"); foreach (var w in Stand(At(-8, 1.5, 6), () => At(-7.5, .5, 0))) yield return w; foreach (var w in Shot("onlooker-cloth")) yield return w; Say("seen the cloth"); }
        }

        /// <summary>Sailcloth hung by hand, corner by corner, and taken down again. runclient.sh hang</summary>
        IEnumerable<double> Hangs()
        {
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            foreach (var w in Until(() => Robot.Posts != null, 60)) yield return w; if (Robot.Posts == null) { Check("the posts are there", false, $"no posts"); yield break; } yield return 1.5; var p = Robot.Posts; capi.ModLoader.GetModSystem<HorizonsHulls.CanvasSystem>().Forced = true; Pick(0); yield return .4; Vec3d Top(int k) => p[k].ToVec3d().Add(.5, .8, k < 2 ? 1 : 1); Vec3d Mid = p[0].ToVec3d().Add(2.5, 0, 2); int have = InHand?.StackSize ?? 0; double floor = Me.Pos.Y;
            Check("sailcloth in the hand", InHand?.Collectible.Code.Path == "canvas-red" && have == 40, $"{InHand?.Collectible.Code} {have}");
            for (int k = 0; k < 4; k++)
            {
                foreach (var w in Walk(() => new Vec3d(p[k].X + (k is 0 or 3 ? 1.6 : -.6), floor, p[k].Z + 2.4))) yield return w; Look(Top(k)); yield return .5; if (k == 3) { yield return 1.5; foreach (var w in Shot("h1-before-the-last-corner", true)) yield return w; } foreach (var w in Click()) yield return w; yield return .5;
            }
            foreach (var w in Until(() => mine.Cloths.Count > 0, 4)) yield return w; var c = mine.Cloths.FirstOrDefault(); yield return .5; int left = InHand?.StackSize ?? 0; Check("four clicks, and it hangs", c != null && have - left == HorizonsHulls.CanvasSystem.Takes(c.Area), $"{c?.Area:0.0} blocks, {have - left} pieces gone, {left} left"); if (c == null) yield break;
            foreach (var w in Walk(() => new Vec3d(p[3].X + 2.5, floor, p[3].Z + 6))) yield return w; Look(Mid); yield return 1; foreach (var w in Shot("h2-hangs")) yield return w;
            Pick(4); foreach (var w in Walk(() => new Vec3d(p[3].X + 2.5, floor, p[3].Z + 1.6))) yield return w; Vec3d On() { var eye = Me.Pos.XYZ.Add(Me.LocalEyePos); var hits = new List<Vec3d>(); for (double y = 2.4; y > -.6; y -= .1) for (double z = 0; z > -2.5; z -= .5) { var at = p[3].ToVec3d().Add(2.5, y, z); if (c.Nearest(eye, at.SubCopy(eye), 4.2, out _)) hits.Add(at); } return hits.Count > 0 ? hits[hits.Count / 2] : p[3].ToVec3d().Add(2.5, 1, 0); } Look(On()); yield return .4; foreach (var w in Shot("h3-what-it-says", true)) yield return w; Check("it says how to take it down", capi.ModLoader.GetModSystem<HorizonsHulls.CanvasSystem>().Hint.Contains("14"), $"'{capi.ModLoader.GetModSystem<HorizonsHulls.CanvasSystem>().Hint}'"); { Mouse(true); for (int i = 0; i < 40 && mine.Cloths.Count > 0; i++) { Look(On()); yield return .03; } Mouse(false); } foreach (var w in Until(() => mine.Cloths.Count == 0, 4)) yield return w; yield return .5; int back = capi.World.Player.InventoryManager.GetHotbarInventory().Where(q => q.Itemstack?.Collectible is HorizonsHulls.ItemCanvas).Sum(q => q.StackSize); Check("held with an empty hand it comes down, and all of it is back", mine.Cloths.Count == 0 && back == have, $"{mine.Cloths.Count} hang, {back} of {have} pieces");
        }

        IEnumerable<double> Clothed()
        {
            capi.SendChatMessage("/gamemode creative"); foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            foreach (var w in Until(() => Robot.Dressing != null && mine.Cloths.Count >= 3, 60)) yield return w; if (Robot.Dressing == null) { Check("the show is there", false, $"{mine.Cloths.Count} pieces"); yield break; } var c = Robot.Dressing.ToVec3d(); yield return 2; Vec3d At(double x, double y, double z) => c.AddCopy(x + .5, y, z + .5);
            Check("four pieces of cloth hang there", mine.Cloths.Count == 4, $"{mine.Cloths.Count} pieces, {string.Join(", ", mine.Cloths.Select(q => q.Area.ToString("0")))} blocks");
            var ship = mine.GetBody(Robot.Rigged); var hp = ship == null ? null : Part(ship, "helm");
            foreach (var (name, blows) in new[] { ("calm", 0.0), ("breeze", 6.0), ("storm", 20.0) })
            {
                Robot.Breeze = blows; yield return 4;
                foreach (var w in Stand(At(8, 2.6, 13), () => At(8, 2.2, 0))) yield return w; Look(At(8, 2.2, 0)); var took = new List<double>(); long last = capi.ElapsedMilliseconds; for (int i = 0; i < 120; i++) { yield return .001; long now = capi.ElapsedMilliseconds; took.Add(now - last); last = now; } foreach (var w in Shot("k1-all-" + name)) yield return w;
                took.Sort(); Log($"{name}: a look every {took[60]:0} ms, one in twenty {took[114]:0}");
                foreach (var w in Stand(At(13.4, 5.6, 3.6), () => At(12.4, 5.6, 0))) yield return w; Look(At(12.4, 5.6, 0)); foreach (var w in Shot("k2-flag-" + name)) yield return w;
                foreach (var w in Stand(At(12.6, 2.4, 5.5), () => At(16.5, 1, .5))) yield return w; Look(At(16.5, 1, .5)); foreach (var w in Shot("k3-tarpaulin-" + name)) yield return w;
                if (ship != null) { foreach (var w in Stand(World(ship, hp, 6, 3.5, 7), () => World(ship, hp, -3, 3, 0))) yield return w; Look(World(ship, hp, -3, 3, 0)); foreach (var w in Shot("k4-sail-" + name)) yield return w; }
            }
            Robot.Breeze = 0; Check("nothing has torn", mine.Cloths.All(q => q.Whole == 1), $"{string.Join(" ", mine.Cloths.Select(q => q.Whole.ToString("0.00")))}");
        }
    }
}
