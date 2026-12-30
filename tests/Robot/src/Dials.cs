using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>The controls that stay, the gauges and the holds, worked with the keys of a player and compared with what the ship really does.</summary>
    public sealed partial class Hands
    {
        ISubGridBody flown; BlockPos wheelAt;

        /// <summary>From the jetty to the helm, twelve blocks up.</summary>
        IEnumerable<double> TakeOff(double up, bool aboard = false)
        {
            double w0 = 0; while ((FindBlock("horizonshulls:capstan", 24) == null || FindBlock("horizonshulls:engine", 24) == null) && w0 < 40) { yield return .5; w0 += .5; }
            yield return 4; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            var wheel = FindBlock("horizonshulls:engine", 24).AddCopy(6, 0, 0); var cap = wheel.AddCopy(3, 0, 0); Vec3d Rel(double x, double z) => wheel.ToVec3d().Add(x - 3 + .5, 0, z + .5);
            foreach (var (x, z, j) in new[] { (-3.0, 4.9, false), (1.0, 4.9, false), (1.0, .8, true), (4.4, .6, false) }.Skip(aboard ? 3 : 0)) foreach (var w in Walk(() => Rel(x, z), j)) yield return w;
            Look(cap.ToVec3d().Add(.5, .6, .5)); yield return .3; foreach (var w in Click()) yield return w; yield return 1.5; var b = flown = Body(); if (b == null) { Check("the ship is launched", false, $"no ship"); yield break; }
            var hp = wheelAt = Part(b, "helm"); Look(World(b, Part(b, "capstan"), 0, .6, 0)); yield return .3; foreach (var w in Click()) yield return w; yield return 1;
            foreach (var w in Walk(() => World(b, hp, -.9, 0, .9))) yield return w; foreach (var w in Walk(() => World(b, hp, -1, 0, 0), false, .2)) yield return w;
            Look(World(b, hp, 1, .6, -1)); foreach (var w in Shot("g0-steersman-and-board")) yield return w;
            Look(World(b, hp, 0, .8, 0)); yield return .4; foreach (var w in Click()) yield return w; yield return .8; Look(World(b, hp, 9, 1, 0));
            Check("the gauges appear with the helm", helm.Status.Steering && helm.Board.IsOpened(), $"steering {helm.Status.Steering}, board aboard {helm.Status.HasBoard}, '{Hud()}'");
            if (helm.Status.Berthed) yield break;          // a berth beside her has her, and only steam casts off
            Key("jump", true); double t = 0; while (helm.Status.Height + Math.Clamp(helm.Status.Climb, 0, .6) * 11 < up && t < 300) { yield return .1; t += .1; } Key("jump", false); yield return 25;
        }

        ISubGridBody Real => atlas.GetBody(flown.Id);
        static double Off(double a, double b) => Math.Abs(GameMath.Mod(a - b + 540, 360) - 180);
        static double Compass(ISubGridBody b) { var f = b.DirectionToWorld(new Vec3d(1, 0, 0)); return GameMath.Mod(Math.Atan2(f.X, -f.Z) * GameMath.RAD2DEG, 360); }

        /// <summary>The dials beside what the server's ship does, averaged over some seconds.</summary>
        IEnumerable<double> Compare(string when, double sec)
        {
            var g = helm.Board; var d = new double[6]; int n = 0; double lowest = Real.GetBlockPositions().Min(p => p.Y); var says = "";
            for (double t = 0; t < sec; t += .05)
            {
                var b = Real; var v = b.LinearVelocity; var f = b.DirectionToWorld(new Vec3d(1, 0, 0)); double air = (v.X - b.Wind.X) * f.X + v.Y * f.Y + (v.Z - b.Wind.Z) * f.Z, keel = b.LocalToWorld(new Vec3d(b.LocalCenterOfMass.X, lowest, b.LocalCenterOfMass.Z)).Y - capi.World.SeaLevel;
                var real = new[] { air, Math.Sqrt(v.X * v.X + v.Z * v.Z), keel, Compass(b), v.Y, b.AngularVelocity.Y * GameMath.RAD2DEG }; var read = new[] { g.Airspeed, g.Ground, g.Altitude, g.Course, g.Climbing, g.Turning };
                for (int i = 0; i < 6; i++) d[i] += i == 3 ? Off(read[i], real[i]) : Math.Abs(read[i] - real[i]); n++;
                says = FormattableString.Invariant($"dials {string.Join(" ", read.Select(q => q.ToString("0.0", GlobalConstants.DefaultCultureInfo)))}, ship {string.Join(" ", real.Select(q => q.ToString("0.0", GlobalConstants.DefaultCultureInfo)))}"); yield return .05;
            }
            for (int i = 0; i < 6; i++) d[i] /= n;
            Check($"the dials tell the truth, {when}", d[0] < .2 && d[1] < .2 && d[2] < .3 && d[3] < 2 && d[4] < .2 && d[5] < 1.5, $"off by speed {d[0]:0.00}, ground {d[1]:0.00}, altitude {d[2]:0.00}, heading {d[3]:0.0}, climb {d[4]:0.00}, turn {d[5]:0.0}; {says}");
        }

        /// <summary>What carries the ship just now.</summary>
        void Air(string when) { var s = helm.Status; Log($"AIR {when}: weighs {s.Weight:0}, lift {s.Lift:0} of at most {s.MostLift:0}, air {s.Celsius:0} degrees, flame {s.Flame:0.00}, {s.Height:0.0} up, climbs {s.Climb:0.00}, speed {s.Speed:0.0}, steam {s.Throttle:0.00}, wind {s.Wind:0.0}, held {s.HeldHeight:0.0}, on {s.On}, failing {s.Failing}"); }
        IEnumerable<double> Gauges()
        {
            foreach (var w in TakeOff(12)) yield return w; if (flown == null) yield break; var b = flown; var s = helm.Status;
            foreach (var w in Shot("g1-gauges-hovering", true)) yield return w; Air("hovering");
            // taps are small steps
            foreach (var w in Tap("walkforward")) yield return w; double a1 = helm.Status.Throttle; foreach (var w in Tap("walkforward")) yield return w; double a2 = helm.Status.Throttle; foreach (var w in Tap("walkbackward")) yield return w;
            Check("a tap moves the steam five percent", Math.Abs(a1 - .05) < .001 && Math.Abs(a2 - .1) < .001 && Math.Abs(helm.Status.Throttle - .05) < .001, $"{a1 * 100:0}, {a2 * 100:0}, back to {helm.Status.Throttle * 100:0}%");
            foreach (var w in Valve(.7)) yield return w; double left = helm.Status.Throttle; yield return 30; Check("the steam stays where it was left", helm.Status.Throttle == left && left > .6 && left < .85, $"{left * 100:0}%"); foreach (var w in Compare("flying straight", 3)) yield return w;
            foreach (var w in Tap("walkleft")) yield return w; foreach (var w in Tap("walkleft")) yield return w; yield return 6; double rudder = (mine.GetBody(b.Id) ?? b).GetSignal("rudder") * GameMath.RAD2DEG;
            Check("two taps on A leave the rudder ten degrees to port, with no key held", Math.Abs(helm.Status.Rudder * 35 - 10) < .1 && Math.Abs(rudder - 10) < .3, $"wheel {helm.Status.Rudder * 35:0.0}, rudder {rudder:0.0}"); foreach (var w in Compare("in a turn", 3)) yield return w; foreach (var w in Shot("g2-gauges-turning", true)) yield return w;
            foreach (var w in Middle()) yield return w; Check("A and D together put it in the middle", helm.Status.Rudder == 0, $"{helm.Status.Rudder * 35:0.0}"); yield return 5;

            // the window behind F
            foreach (var w in Tap("toolmodeselect")) yield return w; Check("F opens the holds at the helm", helm.Window.IsOpened(), $"open: {string.Join(",", capi.Gui.OpenedGuis.Select(q => q.GetType().Name))}");
            helm.Window.Click("heading"); helm.Window.Click("speed"); yield return .6; double to = helm.Status.HeldHeading, v0 = helm.Status.HeldSpeed; Check("heading and speed are held", helm.Status.On == (Holds.Height | Holds.Heading | Holds.Speed), $"on {helm.Status.On}, heading {to:0}, speed {v0:0.0}"); foreach (var w in Shot("g3-window-of-holds", true)) yield return w;
            foreach (var w in Tap("toolmodeselect")) yield return w; Check("and F closes it", !helm.Window.IsOpened(), $"open {helm.Window.IsOpened()}");
            // above the sea or above the ground
            foreach (var w in Tap("toolmodeselect")) yield return w; var at = helm.Board.AltitudeAt; double msl = helm.Board.OnTheDial;
            helm.Board.OnMouseDown(new MouseEvent(at.X, at.Y, EnumMouseButton.Left, 0)); helm.Board.OnMouseUp(new MouseEvent(at.X, at.Y, EnumMouseButton.Left, 0)); yield return 1.2;
            Check("a click on the altitude dial changes it to AGL", helm.Settings.AboveGround && Math.Abs(helm.Board.OnTheDial - helm.Status.Height) < .5 && Math.Abs(helm.Board.Altitude - msl) < .5, $"dial {helm.Board.OnTheDial:0.0}, above the ground {helm.Status.Height:0.0}, above the sea {helm.Board.Altitude:0.0}, was {msl:0.0}"); foreach (var w in Shot("g3b-above-ground", true)) yield return w;
            helm.Window.Click("agl"); yield return 1.2; Check("and the icon in the window back to MSL", !helm.Settings.AboveGround && Math.Abs(helm.Board.OnTheDial - helm.Board.Altitude) < .01, $"dial {helm.Board.OnTheDial:0.0}"); foreach (var w in Tap("toolmodeselect")) yield return w;
            Air("holding course and speed"); double worst = 0, slow = 0, y0 = Real.Position.Y, high = 0; for (int i = 0; i < 200; i++) { yield return .05; worst = Math.Max(worst, Off(Compass(Real), to)); slow = Math.Max(slow, Math.Abs(helm.Board.Airspeed - v0)); high = Math.Max(high, Math.Abs(Real.Position.Y - y0)); }
            Check("it flies itself for ten seconds", worst < 2 && slow < .5 + helm.Status.Wind * .1 && high < .5, $"at most {worst:0.0} degrees, {slow:0.0} blocks/s and {high:0.00} blocks of height off, wind {helm.Status.Wind:0.0}");
            foreach (var w in Tap("walkright")) yield return w; Check("a hand on the wheel ends the heading, not the speed", helm.Status.On == (Holds.Height | Holds.Speed) && Math.Abs(helm.Status.Rudder * 35 + 5) < 5.1, $"on {helm.Status.On}, wheel {helm.Status.Rudder * 35:0.0}"); foreach (var w in Middle()) yield return w; foreach (var w in Valve(0)) yield return w; Check("and one on the steam ends the speed", helm.Status.On == Holds.Height, $"on {helm.Status.On}");

            Air("before the climb");
            // steady climb and sink
            helm.Window.Click("climb"); helm.Window.Click("climb"); yield return 6; Air("climbing"); double y1 = Real.Position.Y; yield return 5; Air("five seconds later"); double rate = (Real.Position.Y - y1) / 5; Check("two clicks climb half a block a second", Math.Abs(rate - .5) < .12 && helm.Status.Trim == .5f, $"{rate:0.00} blocks/s, set {helm.Status.Trim:0.00}"); foreach (var w in Compare("climbing", 2)) yield return w;
            helm.Window.Click("level"); yield return 20; y1 = Real.Position.Y; yield return 5; Check("and one click holds the height again", Math.Abs(Real.Position.Y - y1) < .3 && (helm.Status.On & Holds.Height) != 0, $"{Real.Position.Y - y1:0.00} in 5 s, on {helm.Status.On}");
            // over one place
            var spot = Real.Position.Clone(); helm.Window.Click("place"); double gone = 0, last = 0; int since = 0, took = 0; for (; took < 420 && since < 20; took++) { yield return 1; double q = Math.Sqrt(Math.Pow(Real.Position.X - spot.X, 2) + Math.Pow(Real.Position.Z - spot.Z, 2)); gone = Math.Max(gone, q); if (q < 1.8) { since++; last = Math.Max(last, q); } else { since = 0; last = 0; } }
            Check("stays over the place it was told to", since >= 20 && (helm.Status.On & Holds.Place) != 0, $"swung out {gone:0.0}, there after {took - since} s and then at most {last:0.0} off for {since} s, wind {helm.Status.Wind:0.0}, on {helm.Status.On}, failing {helm.Status.Failing}"); foreach (var w in Shot("g4-over-one-place", true)) yield return w; helm.Window.Click("place"); yield return .5;

            // somebody else aboard reads along
            foreach (var w in Click()) yield return w; yield return .8; Check("the gauges go with the helm", !helm.Status.Steering && !helm.Board.IsOpened(), $"steering {helm.Status.Steering}, open {helm.Board.IsOpened()}");
            Look(World(b, wheelAt, 0, .7, -1)); yield return .4; string hint = helm.HudText; foreach (var w in Click()) yield return w; yield return .8; Check("the instrument board shows them to anybody aboard", helm.Status.Watching && helm.Board.IsOpened(), $"'{hint}', watching {helm.Status.Watching}"); foreach (var w in Compare("read by a passenger", 2)) yield return w; foreach (var w in Shot("g5-passenger", true)) yield return w;
            foreach (var w in Click()) yield return w; yield return .8; Check("and hides them again", !helm.Board.IsOpened(), $"watching {helm.Status.Watching}");
        }

        /// <summary>How it looks: three interface sizes, two dials or none, the window and the handbook page.</summary>
        IEnumerable<double> Sizes()
        {
            foreach (var w in TakeOff(8)) yield return w; if (flown == null) yield break; foreach (var w in Valve(.5)) yield return w; foreach (var w in Tap("walkleft")) yield return w; yield return 3; float usual = RuntimeEnv.GUIScale;
            // over land the two altitudes differ
            for (int i = 0; i < 40 && Math.Abs(helm.Board.Altitude - helm.Board.Above) < 2; i++) yield return .5;
            helm.Window.Click("agl"); yield return 1.2; Check("over land AGL shows less than MSL", helm.Board.Altitude - helm.Board.OnTheDial > 1.5 && Math.Abs(helm.Board.OnTheDial - helm.Status.Height) < .5, $"AGL {helm.Board.OnTheDial:0.0}, the server says {helm.Status.Height:0.0}, MSL {helm.Board.Altitude:0.0}"); foreach (var w in Shot("h-above-land", true)) yield return w; helm.Window.Click("agl"); yield return .5;
            // another interface size in the moment the ship has changed: that once ended the game
            { bool flies = helm.Status.CanFly; helm.Status.CanFly = !flies; capi.Settings.Float["guiScale"] = 1.25f; yield return .5; helm.Status.CanFly = flies; yield return 1; Check("another size while the gauges are open, and a ship of another kind", helm.Board.IsOpened(), $"open {helm.Board.IsOpened()}"); }
            foreach (float size in new[] { .75f, 1f, 1.5f })
            {
                capi.Settings.Float["guiScale"] = size; yield return 3.5; var box = helm.Board.SingleComposer.Bounds; bool fits = box.absX >= 0 && box.absY >= 0 && box.absX + box.OuterWidth <= capi.Render.FrameWidth && box.absY + box.OuterHeight <= capi.Render.FrameHeight;
                double cost = helm.Board.Cost; Check($"the gauges fit at size {size}", RuntimeEnv.GUIScale == size && fits, $"scale {RuntimeEnv.GUIScale}, {box.OuterWidth:0} by {box.OuterHeight:0} at {box.absX:0},{box.absY:0} of {capi.Render.FrameWidth} by {capi.Render.FrameHeight}"); Check($"and cost next to nothing", cost < .5, $"{cost:0.000} ms a frame, and at most {helm.Board.Painting:0} ms in one frame while painting them"); foreach (var w in Shot($"h-size-{size * 100:0}", true)) yield return w;
                foreach (var w in Tap("toolmodeselect")) yield return w; foreach (var w in Shot($"h-window-{size * 100:0}", true)) yield return w; foreach (var w in Tap("toolmodeselect")) yield return w;
            }
            capi.Settings.Float["guiScale"] = usual; yield return 1;
            helm.Window.Click("gauges"); yield return 1; Check("two dials only", helm.Board.IsOpened() && helm.Settings.Gauges == 1, $"{helm.Settings.Gauges}"); foreach (var w in Shot("h-two-dials", true)) yield return w; helm.Window.Click("gauges"); yield return .6; Check("none, and the figures as text", !helm.Board.IsOpened() && helm.HudText.Contains("teer") | helm.HudText.Contains("udder"), $"'{Hud()}'"); foreach (var w in Shot("h-no-dials", true)) yield return w; helm.Window.Click("gauges"); yield return .6; Check("and all six again", helm.Board.IsOpened() && helm.Settings.Gauges == 0, $"{helm.Settings.Gauges}");
            capi.Settings.Bool["noHandbookPause"] = true; capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://horizonshulls-gauges")); yield return 1.5; var book = capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")) as GuiDialog; Check("the handbook opens at Reading the gauges", book != null, $"open: {string.Join(",", capi.Gui.OpenedGuis.Select(q => q.GetType().Name))}"); foreach (var w in Shot("h-handbook", true)) yield return w;
            book?.TryClose(); yield return .5;
        }
    }
}
