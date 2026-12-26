using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using RealRopes;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace HullsRobot
{
    /// <summary>Everything new put up side by side, for the player robot to walk round and take pictures of.</summary>
    public sealed partial class Robot
    {
        /// <summary>Name, where the eye is, what it looks at.</summary>
        internal static List<(string Name, Vec3d Eye, Vec3d At)> tour; internal static ISubGridBody toured;

        IEnumerable<double> Tour()
        {
            tour = null; Clear(); Blow(_ => new Vec3d(9, 0, 0)); yield return .5; var ba = sapi.World.BlockAccessor; var views = new List<(string, Vec3d, Vec3d)>(); void Set(int x, int y, int z, string code) => ba.SetBlock(h.Id(code), new BlockPos(h.O.X + x, h.Surface + y, h.O.Z + z, 0)); Vec3d W(double x, double y, double z) => new(h.O.X + x, h.Surface + y, h.O.Z + z);
            // the airship over the pool, engine running
            var s = Flyer(45, h.Surface, 0); Up(s, 14); s.SetSteam(.6); s.SetRudder(.3); Run(20, () => Keep(s)); s.Body.IsAnchored = true; toured = s.Body; yield return .5; var m = s.Body.LocalToWorld(s.Body.WeightAt); var bag = s.Body.LocalToWorld(s.Body.Bags[0].LocalCentre);
            views.Add(("a-ship-side", m.AddCopy(0, 2, -52), bag.AddCopy(0, -5, 0))); views.Add(("b-ship-quarter", m.AddCopy(-26, 0, 20), m.AddCopy(4, 5, 0))); views.Add(("c-hull-close", m.AddCopy(-6, 3, 9), m.AddCopy(0, 0, 0))); views.Add(("d-propeller", m.AddCopy(-13, 5, 5), m.AddCopy(-5, 2, 0)));
            var helmAt = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm")); views.Add(("e-from-the-deck", s.Body.LocalToWorld(new Vec3d(helmAt.X - 1.2, helmAt.Y + .1, helmAt.Z + 1.6)), bag.AddCopy(-4, -6, 0)));
            // one mill of the game's own, three winches in a row on its shaft, a stone on each chain
            const int wx = 6, wy = 8, wz = -18; for (int x = wx - 1; x <= wx + 5; x++) Set(x, wy - 1, wz + 1, "game:stonebricks-granite"); foreach (int x in new[] { wx - 1, wx + 5 }) for (int y = -3; y < wy - 1; y++) Set(x, y, wz + 1, "game:stonebricks-granite"); for (int x = wx; x < wx + 3; x++) Set(x, wy - 1, wz, "game:stonebricks-granite");
            foreach (int x in new[] { 0, 1, 2 }) Set(wx + x, wy, wz, "realropes:winch-south"); Set(wx + 3, wy, wz, "game:woodenaxle-we"); Set(wx + 3, wy - 1, wz, "game:stonebricks-granite"); Set(wx + 4, wy, wz, "game:windmillrotor-wood-east"); yield return .5; for (int x = wx; x < wx + 3; x++) Set(x, wy - 1, wz + 1, "game:air");
            var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62); var rotorAt = new BlockPos(h.O.X + wx + 4, h.Surface + wy, h.O.Z + wz, 0); void Sails4() { if (ba.GetBlockEntity(rotorAt)?.GetBehavior<BEBehaviorWindmillRotor>() is { } r) { len.SetValue(r, 4); r.Blockentity.MarkDirty(true); } } Sails4();
            var who = Person("miller", 990020); var coil = (ItemCoil)sapi.World.GetItem(new AssetLocation("realropes:coil-iron")); var winch = (BlockWinch)sapi.World.GetBlock(new AssetLocation("realropes:winch-south"));
            foreach (int x in new[] { 0, 1, 2 }) { var sel = new BlockSelection { Position = new BlockPos(h.O.X + wx + x, h.Surface + wy, h.O.Z + wz, 0), Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }; who.Slot.Itemstack = coil.Roll(20); winch.OnBlockInteractStart(sapi.World, who.Player, sel); winch.OnBlockInteractStop(.1f, sapi.World, who.Player, sel); if ((ba.GetBlockEntity(sel.Position) as WinchEntity)?.Rope is not { } r) continue; for (double at = r.Length; at < 3 + x * 1.5; at += .4) { atlas.SetRopeLength(r.Id, at + .4, r.Full); Run(.1); } var stone = Load(r.PointAt(0).AddCopy(0, 40, 4), (0, 0, 0, "planks-oak-ud")); var ring = new Vec3d(.5, 1, .5); Place(stone, stone.Position + (r.PointAt(0).AddCopy(0, .1, 0) - stone.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(stone.Id, ring, new BlockPos(0, 0, 0, 0))); }
            views.Add(("f-winch-row", W(wx + 1.5, wy + 1, wz + 9), W(wx + 2.5, wy - 1, wz))); views.Add(("g-winches-close", W(wx - 1.6, wy + 1, wz + 3), W(wx + 1.5, wy, wz + .5)));
            // the mill head on a mast on the quay, a winch at its foot
            const int hx = -4, hz = 12; Set(hx, 1, hz, "game:angledgears-wu"); Set(hx - 1, 1, hz, "game:woodenaxle-we"); Set(hx - 2, 1, hz, "realropes:winch-south"); for (int y = 2; y < 8; y++) Set(hx, y, hz, "game:woodenaxle-ud"); Set(hx, 8, hz, "horizonshulls:millhead"); yield return .5;
            var head = ba.GetBlockEntity(new BlockPos(h.O.X + hx, h.Surface + 8, h.O.Z + hz, 0))?.GetBehavior<MillHead>(); for (int k = 0; k < 5 && head != null; k++) { who.Slot.Itemstack = new ItemStack(sapi.World.GetItem(new AssetLocation("game:sail")), 4); head.AddSails(who.Player); }
            views.Add(("h-mill-head", W(hx - 11, 7, hz + 9), W(hx, 7, hz))); views.Add(("i-mill-head-close", W(hx + 1, 11, hz + 4.5), W(hx - .3, 8.4, hz)));
            // half open drawbridge
            var bridge = Span(72, 8, Boards, NoTail, up: 40); Chain(bridge, 0); Chain(bridge, 3); Run(3); views.Add(("j-drawbridge", bridge.Pivot.AddCopy(9, 5, 11), bridge.Pivot.AddCopy(3, 2, 1)));
            // what hulls can be built of
            int n = 0; foreach (string code in new[] { "planking-oak", "planking-kapok", "plywood-kapok", "plywood-oak", "plywood-ebony", "wicker", "sheet-iron", "sheet-steel", "sheet-copper", "timber-oak", "millhead", "burner" }) { for (int y = 1; y <= (n < 9 ? 3 : 1); y++) for (int q = 0; q < (n < 9 ? 2 : 1); q++) Set(-8 + 0, y, -20 + n * 3 + q, "horizonshulls:" + code); n++; }
            views.Add(("k-materials", W(-1, 3.5, -6), W(-8, 1.5, -6)));
            Log($"TOUR READY winches {(ba.GetBlockEntity(rotorAt)?.GetBehavior<BEBehaviorWindmillRotor>()?.Network?.nodes.Count)}, head {head?.Sails}, ship {s.Body.BlockCount}"); tour = views; for (int i = 0; i < 400; i++) { Sails4(); yield return 1; }
        }
    }

    public partial class Hands
    {
        IEnumerable<double> Tour()
        {
            double t = 0; while (Robot.tour == null && t < 60) { yield return .5; t += .5; } if (Robot.tour == null) { Log($"FAIL nothing was put up"); yield break; }
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            foreach (var (name, eyeAt, at) in Robot.tour)
            {
                capi.SendChatMessage(FormattableString.Invariant($"/tp ={eyeAt.X:0.0} {eyeAt.Y - 1.6:0.0} ={eyeAt.Z:0.0}")); yield return .4; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; yield return name[0] == 'a' ? 9 : 2.2; Look(at); yield return .3; Look(at); var b = mine.GetBody(Robot.toured.Id); if (b != null) { Watch(b, new BlockPos(0, 0, 0, 0)); eye.Seen.Clear(); }
                yield return 2; var dts = eye.Seen.Select(q => q.Dt).Where(q => q > 0).OrderBy(q => q).ToList(); eye.Spot = null; Log($"FRAMES {name}: {(dts.Count == 0 ? 0 : dts.Average() * 1000):0.0} ms on average, {(dts.Count == 0 ? 0 : dts[(int)(dts.Count * .95)] * 1000):0.0} for the slowest twentieth, {b?.BlockCount} blocks of ship here"); foreach (var w in Shot(name)) yield return w;
            }
            // the same world without the ship in view
            var last = Robot.tour[0]; Look(last.Eye.AddCopy(0, 0, -30)); capi.Settings.Bool["noHandbookPause"] = true;
            foreach (string page in new[] { "realropes-rigging-1", "realropes-rigging-3", "realropes-rigging-6", "horizonshulls-building" })
            {
                capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://" + page)); yield return 1.6; var book = capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")) as GuiDialog; Check($"the handbook opens at {page}", book != null, $"open: {string.Join(",", capi.Gui.OpenedGuis.Select(q => q.GetType().Name))}"); foreach (var w in Shot("p-" + page, true)) yield return w; book?.TryClose(); yield return .5;
            }
        }
        /// <summary>The course in the handbook: opens, looks right, moves, and costs little while it is open.</summary>
        IEnumerable<double> Course()
        {
            yield return 3; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            capi.Settings.Bool["noHandbookPause"] = true; Clock beat = new(); capi.Event.RegisterRenderer(beat, EnumRenderStage.Ortho, "hullsrobot-beat"); yield return 2; double bare = beat.Mean();
            foreach (string page in new[] { "horizonshulls-course", "horizonshulls-course-3-2", "horizonshulls-course-5-2", "horizonshulls-course-5-3", "horizonshulls-course-6-2", "horizonshulls-course-12-1", "horizonshulls-course-13-1", "horizonshulls-course-14-1", "horizonshulls-course-17-3" })
            {
                long t0 = capi.ElapsedMilliseconds; capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://" + page)); long took = capi.ElapsedMilliseconds - t0; yield return 1.5; beat.Mean(); yield return 2; double mean = beat.Mean(); var book = capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")) as GuiDialog; Check($"{page} opens", book != null, $"in {took} ms, a frame takes {mean:0.0} ms, {bare:0.0} without it"); foreach (var w in Shot("q-" + page.Substring(14), true)) yield return w;
            }
            (capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")) as GuiDialog)?.TryClose(); capi.Event.UnregisterRenderer(beat, EnumRenderStage.Ortho);
        }
        sealed class Clock : IRenderer { double sum; int n; public double RenderOrder => 1; public int RenderRange => 1; public void OnRenderFrame(float dt, EnumRenderStage s) { sum += dt; n++; } public double Mean() { double m = n == 0 ? 0 : sum / n * 1000; (sum, n) = (0, 0); return m; } public void Dispose() { } }
    }
}
