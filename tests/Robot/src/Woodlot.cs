using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Everything the adze can do, laid out to be looked at: what becomes of a block, and boats made that way, afloat.</summary>
    public sealed partial class Robot
    {
        internal static BlockPos fresh;
        IEnumerable<double> Woodlot()
        {
            tour = null; fresh = null; Clear(); Calm(); Blow(_ => new Vec3d()); yield return .5; var ba = sapi.World.BlockAccessor; var views = new List<(string, Vec3d, Vec3d)>(); Vec3d W(double x, double y, double z) => new(h.O.X + x, h.Surface + y, h.O.Z + z); BlockPos P(int x, int y, int z) => new(h.O.X + x, h.Surface + y, h.O.Z + z, 0);
            void Cut1(BlockPos p, BlockFacing f, Cut cut, int strokes, double u = .5, double v = .5) { for (int i = 0; i < strokes; i++) Woodwork.Stroke(sapi.World, new BlockSelection { Position = p, Face = f, HitPosition = f.Axis switch { EnumAxis.X => new Vec3d(f.Normali.X > 0 ? 1 : 0, v, u), EnumAxis.Y => new Vec3d(u, f.Normali.Y > 0 ? 1 : 0, v), _ => new Vec3d(u, v, f.Normali.Z > 0 ? 1 : 0) } }, cut, null); }
            for (int x = -12; x <= 2; x++) for (int z = -26; z <= -19; z++) ba.SetBlock(h.Id("game:stonebricks-granite"), P(x, 1, z));
            string[] trees = { "pine", "oak", "walnut", "birch" }; for (int k = 0; k < 4; k++) { int log = h.Id($"game:log-placed-{trees[k]}-ud"), plank = h.Id($"game:planks-{trees[k]}-ud"); int[] cuts = { 0, 5, 10, 14 }; ba.SetBlock(log, P(-11 + cuts[k] / 1 * 0 + k * 3, 2, -24)); Cut1(P(-11 + k * 3, 2, -24), BlockFacing.UP, Cut.Board, cuts[k]); ba.SetBlock(plank, P(-11 + k * 3, 2, -22)); Cut1(P(-11 + k * 3, 2, -22), BlockFacing.UP, k == 0 ? Cut.Hollow : Cut.Slope, k == 0 ? 14 : 5 * k + 1, .1); }
            fresh = P(1, 2, -22); ba.SetBlock(h.Id("game:planks-oak-ud"), fresh); yield return .3; views.Add(("a-blocks", W(-5, 5.4, -17.5), W(-6, 2.2, -23)));
            // a trough of six logs, and a boat of boards with a sloped bow, in the pool
            int n = 6; for (int i = 0; i < n; i++) ba.SetBlock(h.Id("game:log-placed-pine-we") == 0 ? h.Id("game:log-placed-pine-ud") : h.Id("game:log-placed-pine-we"), P(14 + i, 0, -10)); yield return .2; for (int i = 0; i < n; i++) Cut1(P(14 + i, 0, -10), BlockFacing.UP, Cut.Hollow, 14); Cut1(P(14 + n - 1, 0, -10), BlockFacing.EAST, Cut.Slope, 5, .5, .05); var trough = atlas.Assemble("trough", Enumerable.Range(0, n).Select(i => P(14 + i, 0, -10)).ToList());
            var skiff = Skiff(14, -19, 9, 4, 2, 2); foreach (var t in Carved()) yield return t; var raft = atlas.CreateBody("raft", At(28, -18).ToVec3d().Add(0, .5, 0)); for (int i = 0; i < 6; i++) for (int k = 0; k < 6; k++) raft.SetBlock(i, 0, k, k % 2 == 0 ? "game:log-placed-pine-ud" : Pine); yield return .5; Run(12);
            foreach (var b in new[] { trough, skiff, raft }) if (b != null) Log($"{b.Name}: {b.Mass:0} kg, floor {b.LocalToWorld(new Vec3d()).Y - h.Surface:0.00} above the top layer of water, dry {((AtlasCore.Physics.SubGridBody)b).Map.Basins.Sum(q => q.Volume):0.0}");
            views.Add(("b-trough", W(17, 3, -6.5), W(17, .8, -9.5))); views.Add(("c-into-the-skiff", W(18, 5, -12.5), W(18.4, .6, -17))); views.Add(("d-skiff-at-the-water", W(10, 2.2, -13), W(17, .9, -17))); views.Add(("e-raft", W(26, 4.5, -10.5), W(31, .8, -15))); toured = skiff; tour = views;
        }
    }

    public sealed partial class Hands
    {
        IEnumerable<double> Lot()
        {
            double t = 0; capi.SendChatMessage("/robot wood"); while (Robot.tour == null && t < 60) { yield return .5; t += .5; } if (Robot.tour == null) { Log($"FAIL nothing was put up"); yield break; }
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            // the player's own hand, a fresh block of oak and an iron adze
            var p = Robot.fresh; capi.SendChatMessage("/giveitem horizonshulls:adze-iron 1"); capi.SendChatMessage(FormattableString.Invariant($"/tp ={p.X + .5:0.0} {p.Y} ={p.Z + 2.2:0.0}")); yield return 2; var bar = capi.World.Player.InventoryManager.GetOwnInventory("hotbar"); int slot = Enumerable.Range(0, 10).FirstOrDefault(i => bar[i].Itemstack?.Collectible is ItemAdze, -1); Check("the adze is in the bag", slot >= 0, $"slot {slot}"); if (slot < 0) yield break; capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = slot; yield return .6;
            double Left() => capi.World.BlockAccessor.GetBlockEntity(p) is BlockEntityMicroBlock be ? be.VolumeRel : 1; Look(p.ToVec3d().Add(.5, 1, .6)); yield return .5; foreach (var w in Shot("h1-adze-and-block", true)) yield return w;
            Look(p.ToVec3d().Add(.5, 1, .6)); Mouse(true); yield return 1.2; double some = Left(); foreach (var w in Shot("h2-at-work", true)) yield return w; Mouse(false); yield return .5; double left = Left(); Check("held down it takes one layer after the other off", some < .9 && left < some - .2 && left >= .05, $"{some * 16:0.0} sixteenths left after 1.2 s, then {left * 16:0.0}"); foreach (var w in Shot("h3-a-board", true)) yield return w;
            foreach (var w in Tap("toolmodeselect")) yield return w; yield return .5; foreach (var w in Shot("h4-the-three-cuts", true)) yield return w; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("ToolMode")) g.TryClose();
            foreach (var (name, eyeAt, at) in Robot.tour)
            {
                capi.SendChatMessage(FormattableString.Invariant($"/tp ={eyeAt.X:0.0} {eyeAt.Y - 1.6:0.0} ={eyeAt.Z:0.0}")); yield return .4; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; yield return 2; Look(at); yield return .5; Look(at); foreach (var w in Shot(name)) yield return w;
            }
            capi.Settings.Bool["noHandbookPause"] = true; foreach (string page in new[] { "horizonshulls-woodwork", "item-horizonshulls:adze-iron" }) { capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://" + page)); yield return 1.5; foreach (var w in Shot("p-" + page.Split(':')[^1], true)) yield return w; }
        }
    }
}
