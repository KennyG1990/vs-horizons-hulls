using System;
using System.Collections.Generic;
using System.Linq;
using HorizonsHulls.Overview;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>The ship overview in the real game: opened the way a player opens it, before and after launching, with pictures to look at. runclient.sh look</summary>
    public sealed partial class Hands
    {
        OverviewClient Over => capi.ModLoader.GetModSystem<OverviewClient>();
        bool Looking => Over.Window?.IsOpened() == true;
        /// <summary>From the click until the first whole picture.</summary>
        IEnumerable<double> Until(System.Func<bool> done, double most) { for (double t = 0; t < most && !done(); t += .1) yield return .1; yield return .5; }

        void Told(string when, bool ship)
        {
            var w = Over.Window; var r = w?.Report; if (r == null) { Check($"{when}: the window opens", false, $"open: {string.Join(",", capi.Gui.OpenedGuis.Select(q => q.GetType().Name))}"); return; }
            var box = w.SingleComposer.Bounds; bool fits = box.absX >= 0 && box.absY >= 0 && box.absX + box.OuterWidth <= capi.Render.FrameWidth && box.absY + box.OuterHeight <= capi.Render.FrameHeight;
            Check($"{when}: the window opens and fits", Looking && fits && r.Ship != null == ship && r.Refused == null, $"{box.OuterWidth:0} by {box.OuterHeight:0} of {capi.Render.FrameWidth} by {capi.Render.FrameHeight}, {r.Blocks} blocks, {r.Weighs:0} kg, lifts {r.MostLift:0} at most; '{w.Lean}' '{w.Note}'");
            var off = w.Marked().Select(m => (m.Mark, At: w.View.At(m.At))).Where(m => m.At.X < 0 || m.At.Y < 0 || m.At.X > w.View.Wide || m.At.Y > w.View.High).ToList(); Check($"{when}: its marks are in the picture", off.Count == 0 && w.Marked().Count >= 3, $"{w.Marked().Count} marks, outside {string.Join(",", off.Select(m => m.Mark))}");
            Check($"{when}: it costs little", w.Whole && w.WorstPainting > 0 && w.Painting < 60 && w.WorstPainting < 60 && w.Opening < 60 && w.Cost < 1.5, $"whole {w.Whole}, open {w.Opening:0.0} ms, worst picture {w.WorstPainting:0.0} ms, last {w.Painting:0.0} ms, idle frame {w.Cost:0.00} ms");
        }

        IEnumerable<double> LookOver()
        {
            double w0 = 0; while ((FindBlock("horizonshulls:capstan", 24) == null || FindBlock("horizonshulls:engine", 24) == null) && w0 < 40) { yield return .5; w0 += .5; }
            yield return 4; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            var wheel = FindBlock("horizonshulls:engine", 24).AddCopy(6, 0, 0); var cap = wheel.AddCopy(3, 0, 0); Vec3d Rel(double x, double z) => wheel.ToVec3d().Add(x - 3 + .5, 0, z + .5);
            foreach (var (x, z, j) in new[] { (-3.0, 4.9, false), (1.0, 4.9, false), (1.0, .8, true), (4.4, .6, false) }) foreach (var w in Walk(() => Rel(x, z), j)) yield return w;

            // still blocks: a click on the helm, and sneaking on the capstan
            Look(wheel.ToVec3d().Add(.5, .8, .5)); yield return .4; foreach (var w in Click()) yield return w; foreach (var w in Until(() => Looking && Over.Window.Whole, 15)) yield return w; yield return 1.5; Told("ashore, at the helm", false); var ashore = Over.Window?.Report; foreach (var w in Shot("o1-ashore", true)) yield return w; Over.Window?.TryClose(); yield return 2;
            Look(cap.ToVec3d().Add(.5, .6, .5)); Key("sneak", true); yield return .4; foreach (var w in Click()) yield return w; Key("sneak", false); foreach (var w in Until(() => Looking && Over.Window.Whole, 15)) yield return w; Check("sneaking on the capstan opens it too, and launches nothing", Looking && Body() == null, $"open {Looking}, launched {Body() != null}"); Over.Window?.TryClose(); yield return 1;

            // launched: the same ship, the same numbers — also verify launch first-frame meshing does not stall (#38)
            var resetLaunchMetrics = typeof(AtlasCore.Client.Picture).Assembly.GetType("AtlasCore.Client.SubGridRenderer")?.GetMethod("ResetMetrics", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var worstPrepareProp = typeof(AtlasCore.Client.Picture).Assembly.GetType("AtlasCore.Client.SubGridRenderer")?.GetProperty("WorstPrepareMs", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            resetLaunchMetrics?.Invoke(null, null);
            foreach (var w in Click()) yield return w; yield return 2.5; var b = Body(); if (b == null) { Check("the ship is launched", false, $"no ship"); yield break; }
            double launchPrepareMs = worstPrepareProp != null ? (double)worstPrepareProp.GetValue(null) : -1;
            Check("launching the ship does not stall a frame while meshing", launchPrepareMs > 0 && launchPrepareMs < 60, $"worst prepare frame {launchPrepareMs:0.0} ms");
            var hp = Part(b, "helm"); foreach (var w in Walk(() => World(b, hp, -.9, 0, .9))) yield return w; foreach (var w in Walk(() => World(b, hp, -1, 0, 0), false, .2)) yield return w;
            Key("sneak", true); yield return .4; Look(World(b, hp, 0, .8, 0)); yield return .2; Log($"aboard helm aim: {capi.World.Player.CurrentBlockSelection?.Block?.Code} at {capi.World.Player.CurrentBlockSelection?.Position}, helm={hp}"); foreach (var w in Click()) yield return w; Key("sneak", false); foreach (var w in Until(() => Looking && Over.Window.Whole, 15)) yield return w; yield return 1; Told("aboard, sneaking at the helm", true); if (!Looking) yield break; var o = Over.Window; var r = o.Report;
            Check("and nobody has taken the helm by it", !helm.Status.Steering, $"steering {helm.Status.Steering}"); Check("the same ship before and after launching", ashore != null && ashore.Blocks == r.Blocks && Math.Abs(ashore.Empty - r.Empty) < 1 && Math.Abs((r.Weighs - ashore.Weighs) - 80) < 2 && Math.Abs(ashore.MostLift - r.MostLift) < r.MostLift * .03, $"{ashore?.Blocks} and {r.Blocks} blocks, empty {ashore?.Empty:0} and {r.Empty:0} kg, weighs {ashore?.Weighs:0} and {r.Weighs:0} kg (+rider), lift {ashore?.MostLift:0} and {r.MostLift:0}");
            foreach (string side in new[] { "side", "front", "top" }) { o.From(side); foreach (var w in Shot("o2-" + side, true)) yield return w; }
            o.From("side"); o.Bag(false); o.View.Look(35, 35); foreach (var w in Shot("o3-hull-without-balloon", true)) yield return w; o.Weigh(50); o.Where(); foreach (var w in Until(() => o.Ballast != "", 5)) yield return w; Check("it says where ballast goes", o.Ballast != "", $"'{o.Ballast}', {o.Marked().Count(m => m.Mark == Mark.Ballast)} marks"); foreach (var w in Shot("o4-ballast", true)) yield return w;
            o.Way(false); foreach (var w in Shot("o5-on-the-water", true)) yield return w; o.Way(true); o.Bag(true); o.From("side"); float usual = RuntimeEnv.GUIScale;
            foreach (float size in new[] { .75f, 1f, 1.5f }) { capi.Settings.Float["guiScale"] = size; yield return 3.5; Told($"at interface size {size}", true); foreach (var w in Shot($"o6-size-{size * 100:0}", true)) yield return w; } capi.Settings.Float["guiScale"] = usual; yield return 2; o.TryClose(); yield return 1;

            // the helmsman's own way in
            Look(World(b, hp, 0, .8, 0)); foreach (var w in Click()) yield return w; yield return .8; foreach (var w in Tap("toolmodeselect")) yield return w; foreach (var w in Shot("o7-window-of-holds", true)) yield return w; helm.Window.LookOver(); foreach (var w in Until(() => Looking, 6)) yield return w; Check("the helmsman opens it from the window of holds", Looking && helm.Status.Steering && !helm.Window.IsOpened(), $"open {Looking}, steering {helm.Status.Steering}"); foreach (var w in Shot("o8-while-steering", true)) yield return w; o.TryClose(); foreach (var w in Click()) yield return w;
            capi.Settings.Bool["noHandbookPause"] = true; capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://horizonshulls-overview")); yield return 1.5; var book = capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")); Check("the handbook opens at Looking one over", book != null, $""); foreach (var w in Shot("o9-handbook", true)) yield return w; book?.TryClose(); yield return .5;
        }
    }
}
