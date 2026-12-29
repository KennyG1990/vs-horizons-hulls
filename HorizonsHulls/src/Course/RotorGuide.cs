using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>Interactive step-by-step handbook diagrams for building rotor blades and a 4-corner shrouded rotor airship.</summary>
    static class RotorGuide
    {
        public static Picture For(Dictionary<string, string> set) =>
            set.TryGetValue("show", out var show) && show == "quad" ? new QuadShip()
            : show == "heli" ? new HeliBuild()
            : new BladeCraft();
    }

    /// <summary>Interactive 5-step blade manufacturing walkthrough: Place -> Thin (Board) -> Slope -> Copy/Mirror -> Bolt & Ring.</summary>
    sealed class BladeCraft : Picture
    {
        double clock;
        protected override void Begin()
        {
            High = 216;
            Choices = new[] { L("step-place"), L("step-board"), L("step-slope"), L("step-mirror"), L("step-bolt") };
        }
        public override void Step(double dt) => clock += dt;

        protected override void Still(Brush b)
        {
            // Left: top view of hub. Right: cross-section of one blade block (or opposite hub in step 3 / shrouded pod in step 4).
            b.Rect(Ink.Hole, 10, 10, 232, 166);
            b.Rect(Ink.Hole, 250, 10, 232, 166);
            b.Rect(Ink.Hole, 10, 182, 472, 26);

            const double hx = 126, hy = 96, rx = 366, ry = 96;
            if (Chosen == 0)
            {
                b.Say(L("top-hub"), 18, 25, 11.5, Ink.Dim);
                b.Say(L("block-cut"), 258, 25, 11.5, Ink.Dim);
                // Ghost arms on the other 3 sides (compact so zero overlap with header/footer)
                foreach (var (dx, dy) in new[] { (-1, 0), (0, -1), (0, 1) })
                    for (int i = 1; i <= 3; i++) b.Frame(Ink.Hair, 1, hx + dx * i * 18 - 7.5, hy + dy * i * 18 - 7.5, 15, 15);
                // Solid arm 1 blocks
                for (int i = 1; i <= 3; i++) { b.Rect(Ink.Wood, hx + i * 18 - 7.5, hy - 7.5, 15, 15); b.Frame(Ink.Pale, 1.3, hx + i * 18 - 7.5, hy - 7.5, 15, 15); }
                DrawHub(b, hx, hy);
                b.Say(L("free-arm"), 126, 168, 11, Ink.Gold, .5);
                // Right: whole 16x16 block
                b.Rect(Ink.Wood, rx - 36, ry - 36, 72, 72); b.Frame(Ink.Pale, 1.6, rx - 36, ry - 36, 72, 72);
                for (int i = 1; i < 4; i++) b.Line(Ink.Hair, 1, rx - 36, ry - 36 + i * 18, rx + 36, ry - 36 + i * 18);
                b.Say(L("whole-block"), rx, 153, 11.5, Ink.Text, .5);
                b.Say(L("no-knap"), rx, 168, 11, Ink.Dim, .5);
                b.Say(L("cap-place"), 246, 199, 12, Ink.Gold, .5, true);
            }
            else if (Chosen == 1)
            {
                b.Say(L("top-hub"), 18, 25, 11.5, Ink.Dim);
                b.Say(L("adze-board"), 258, 25, 11.5, Ink.Gold, 0, true);
                for (int i = 1; i <= 3; i++) { b.Rect(Ink.Pale.With(.75), hx + i * 20 - 8, hy - 7, 16, 14); b.Frame(Ink.Gold, 1.2, hx + i * 20 - 8, hy - 7, 16, 14); }
                DrawHub(b, hx, hy);
                b.Say(L("thin-arm"), 126, 168, 11, Ink.Dim, .5);
                // Right: original block outline + thinned 3/16 board
                b.Frame(Ink.Faint, 1, rx - 44, ry - 38, 88, 76);
                b.Rect(Ink.Wood.With(.25), rx - 44, ry - 38, 88, 56);
                b.Rect(Ink.Pale, rx - 44, ry + 18, 88, 20); b.Frame(Ink.Gold, 1.5, rx - 44, ry + 18, 88, 20);
                b.Arrow(Ink.Gold, 2.4, rx - 22, ry - 32, rx - 22, ry + 12);
                b.Arrow(Ink.Gold, 2.4, rx + 22, ry - 32, rx + 22, ry + 12);
                b.Say(L("thin-spec"), rx, 162, 11.5, Ink.Text, .5);
                b.Say(L("cap-board"), 246, 199, 12, Ink.Gold, .5, true);
            }
            else if (Chosen == 2)
            {
                b.Say(L("top-hub"), 18, 25, 11.5, Ink.Dim);
                b.Say(L("adze-slope"), 258, 25, 11.5, Ink.Gold, 0, true);
                // Top view showing leading (front, high) vs trailing (back, thin)
                for (int i = 1; i <= 3; i++)
                {
                    double bx = hx + i * 20 - 8;
                    b.Rect(Ink.Wood, bx, hy - 7, 16, 14);
                    b.Line(Ink.Gold, 2.6, bx, hy - 7, bx + 16, hy - 7);
                    b.Line(Ink.Dim, 1.2, bx, hy + 7, bx + 16, hy + 7);
                }
                DrawHub(b, hx, hy);
                // Spin arrow cleanly on the left-top side, clear of text labels
                b.Ring(Ink.Blue, 1.6, hx, hy, 44, -155, -100);
                b.Arrow(Ink.Blue, 2, hx - 12, hy - 42, hx - 24, hy - 38);
                b.Say(L("lead-hi"), hx + 40, hy - 17, 10.5, Ink.Gold, .5);
                b.Say(L("trail-lo"), hx + 40, hy + 22, 10.5, Ink.Dim, .5);
                // Right: sloped airfoil cross-section (~12 deg)
                b.Frame(Ink.Hair, 1, rx - 46, ry - 22, 92, 48);
                b.Shape(Ink.Pale, Ink.Gold, 1.6, rx - 44, ry - 4, rx + 44, ry + 14, rx + 44, ry + 22, rx - 44, ry + 10);
                b.Dot(Ink.Red, rx + 30, ry + 11, 4.5);
                // Leader line from red dot up-right to label, well clear of green Lift arrow on the left
                b.Line(Ink.Red, 1.2, rx + 32, ry + 6, rx + 48, ry - 14);
                b.Say(L("aim-back"), rx + 104, ry - 18, 10.5, Ink.Red, 1, true);
                b.Arrow(Ink.Blue, 2.2, rx - 84, ry + 4, rx - 52, ry + 4);
                b.Arrow(Ink.Blue, 2.2, rx + 50, ry + 18, rx + 82, ry + 32);
                b.Arrow(Ink.Green, 3.2, rx - 22, ry - 6, rx - 22, ry - 44);
                b.Say(L("lift-up"), rx - 14, ry - 30, 11.5, Ink.Green, 0, true);
                b.Say(L("pitch-deg"), rx, 166, 11, Ink.Text, .5);
                b.Say(L("cap-slope"), 246, 199, 12, Ink.Gold, .5, true);
            }
            else if (Chosen == 3)
            {
                // Left: Port hub (CCW) — Copy
                b.Say(L("same-hub"), 18, 25, 11.5, Ink.Blue, 0, true);
                DrawStaticRotor(b, hx, hy - 3, 4, true, Ink.Blue);
                b.Say(L("use-copy"), hx, 166, 10.5, Ink.Text, .5);
                // Right: Starboard hub (CW) — Mirror
                b.Say(L("opp-hub"), 258, 25, 11.5, Ink.Gold, 0, true);
                DrawStaticRotor(b, rx, ry - 3, 4, false, Ink.Gold);
                b.Say(L("use-mirror"), rx, 166, 10.5, Ink.Gold, .5, true);
                b.Say(L("cap-mirror"), 246, 199, 12, Ink.Gold, .5, true);
            }
            else
            {
                // Step 5: Bolted + Ring shroud
                b.Say(L("bolted-top"), 18, 26, 11.5, Ink.Gold, 0, true);
                b.Say(L("shroud-side"), 258, 26, 11.5, Ink.Blue, 0, true);
                // Outer shroud ring in left panel
                b.Ring(Ink.Stone, 6, hx, hy, 58);
                b.Ring(Ink.Pale, 1.5, hx, hy, 61);
                b.Ring(Ink.Pale, 1.2, hx, hy, 55);
                for (int i = 0; i < 4; i++) { double a = (i + .5) * Math.PI / 2; b.Line(Ink.Stone, 2, hx, hy, hx + Math.Cos(a) * 56, hy + Math.Sin(a) * 56); }
                b.Say(L("rclick-ring"), hx, 169, 10.5, Ink.Dim, .5);
                // Right: side view of shrouded rotor pod
                b.Rect(Ink.Wood, rx - 10, ry + 14, 20, 26); b.Frame(Ink.Pale, 1.2, rx - 10, ry + 14, 20, 26); // nacelle/gearbox
                b.Rect(Ink.Stone, rx - 9, ry - 4, 18, 18); b.Frame(Ink.Pale, 1.2, rx - 9, ry - 4, 18, 18); // hub
                b.Rect(Ink.Stone, rx - 62, ry - 12, 10, 26); b.Frame(Ink.Pale, 1.2, rx - 62, ry - 12, 10, 26); // left ring wall
                b.Rect(Ink.Stone, rx + 52, ry - 12, 10, 26); b.Frame(Ink.Pale, 1.2, rx + 52, ry - 12, 10, 26); // right ring wall
                b.Line(Ink.Pale, 2.5, rx - 52, ry + 4, rx + 52, ry + 4); // blades edge
                b.Arrow(Ink.Green, 3.2, rx, ry - 16, rx, ry - 52);
                b.Say(L("ring-bonus"), rx, 166, 11, Ink.Green, .5, true);
                b.Say(L("cap-bolt"), 246, 199, 12, Ink.Gold, .5, true);
            }
        }

        public override void Moving(Stage s)
        {
            const double hx = 126, hy = 96, rx = 366, ry = 96;
            if (Chosen == 1)
            {
                // Animated chip flying off block while thinning
                double p = (clock * 1.4) % 1;
                s.Dot(Ink.Pale, rx + (p - .5) * 32, ry + 14 - Math.Sin(p * Math.PI) * 18, 2.5);
            }
            else if (Chosen == 4)
            {
                // Live spinning 4-blade rotor inside shroud
                double deg = (clock * 110) % 360;
                s.Put("craft-blades", 112, 112, b =>
                {
                    for (int i = 0; i < 4; i++)
                    {
                        b.At(0, 0, i * 90, () =>
                        {
                            b.Shape(Ink.Pale, Ink.Gold, 1.2, 8, -5, 52, -4, 52, 4, 8, 5);
                        });
                    }
                    b.Dot(Ink.Stone, 0, 0, 9);
                    b.Dot(Ink.Gold, 0, 0, 3.5);
                }, hx, hy, -deg);
                // Animated downwash dots through the shroud on the right
                for (int i = 0; i < 6; i++)
                {
                    double t = (clock * .8 + i / 6.0) % 1;
                    double dy = ry - 20 + t * 76;
                    s.Dot(Ink.Blue.With(.85), rx - 30, dy, 2.3);
                    s.Dot(Ink.Blue.With(.85), rx + 30, dy, 2.3);
                }
            }
        }

        static void DrawHub(Brush b, double x, double y)
        {
            b.Rect(Ink.Stone, x - 11, y - 11, 22, 22);
            b.Frame(Ink.Text, 1.4, x - 11, y - 11, 22, 22);
            b.Dot(Ink.Gold, x, y, 4);
        }

        static void DrawStaticRotor(Brush b, double cx, double cy, int n, bool ccw, double[] col)
        {
            for (int i = 0; i < n; i++)
            {
                double a = i * 90;
                b.At(cx, cy, a, () =>
                {
                    b.Rect(Ink.Wood, 11, -5, 34, 10);
                    double leadY = ccw ? -5 : 5;
                    b.Line(Ink.Gold, 2.4, 11, leadY, 45, leadY);
                });
            }
            DrawHub(b, cx, cy);
            b.Ring(col, 1.8, cx, cy, 49, -55, 10);
            if (ccw) b.Arrow(col, 2.2, cx + 32, cy - 37, cx + 22, cy - 43);
            else b.Arrow(col, 2.2, cx + 48, cy + 4, cx + 46, cy + 15);
        }
    }

    /// <summary>Interactive 4-corner shrouded rotor ship diagram (Skyfire layout): top view of both shafts & side cut of the nacelle stack.</summary>
    sealed class QuadShip : Picture
    {
        double clock;
        protected override void Begin()
        {
            High = 224;
            Choices = new[] { L("quad-top"), L("quad-side") };
        }
        public override void Step(double dt) => clock += dt;

        protected override void Still(Brush b)
        {
            if (Chosen == 0)
            {
                b.Rect(Ink.Hole, 10, 10, 304, 204);
                b.Rect(Ink.Hole, 322, 10, 160, 204);
                const double cx = 162, cy = 112;
                // Ship hull pointing right (Bow ->)
                b.Shape(Ink.Wood, Ink.Pale, 1.6, cx - 88, cy - 22, cx + 58, cy - 22, cx + 92, cy, cx + 58, cy + 22, cx - 88, cy + 22);
                b.Say(L("bow"), cx + 100, cy + 4, 11, Ink.Text, 0, true);
                // Gold lift shaft: two cross gears + two engines + four stub wings + four corner nacelles
                foreach (double sx in new[] { cx - 50, cx + 36 })
                {
                    b.Line(Ink.Gold, 4, sx, cy - 60, sx, cy + 60); // stub wings out to port & stbd
                    b.Rect(Ink.Gold, sx - 7, cy - 7, 14, 14); // cross gear
                    b.Rect(Ink.Pale, sx + 11, cy - 7, 14, 14); b.Frame(Ink.Gold, 1.2, sx + 11, cy - 7, 14, 14); // lift engine
                    foreach (int sgn in new[] { -1, 1 })
                    {
                        double ry = cy + sgn * 60;
                        b.Ring(Ink.Stone, 4.5, sx, ry, 25);
                        b.Ring(Ink.Pale, 1.2, sx, ry, 27);
                        b.Say(sgn < 0 ? "CCW" : "CW", sx, ry + (sgn < 0 ? -30 : 37), 10, sgn < 0 ? Ink.Blue : Ink.Gold, .5, true);
                    }
                }
                // Blue separate thrust shaft (stern engine -> stern/side prop)
                b.Rect(Ink.Blue.With(.4), cx - 82, cy - 6, 14, 12); b.Frame(Ink.Blue, 1.4, cx - 82, cy - 6, 14, 12);
                b.Line(Ink.Blue, 3, cx - 82, cy, cx - 102, cy);
                b.Line(Ink.Text, 3, cx - 102, cy - 12, cx - 102, cy + 12);
                // Right legend
                double y = 28;
                b.Rect(Ink.Gold, 332, y - 9, 10, 10); b.Say(L("lift-shaft"), 348, y, 12, Ink.Gold, 0, true); y += 16;
                b.Say(L("lift-line1"), 332, y, 11, Ink.Text); y += 15;
                b.Say(L("lift-line2"), 332, y, 11, Ink.Dim); y += 26;
                b.Rect(Ink.Blue, 332, y - 9, 10, 10); b.Say(L("thrust-shaft"), 348, y, 12, Ink.Blue, 0, true); y += 16;
                b.Say(L("thrust-line1"), 332, y, 11, Ink.Text); y += 15;
                b.Say(L("thrust-line2"), 332, y, 11, Ink.Dim); y += 26;
                b.Say(L("mirror-rule"), 332, y, 11.5, Ink.Gold, 0, true); y += 15;
                b.Say(L("mirror-line1"), 332, y, 11, Ink.Text); y += 15;
                b.Say(L("mirror-line2"), 332, y, 11, Ink.Text);
            }
            else
            {
                // Side cut: Hull -> Cross gear -> Stub wings -> Nacelle -> Gear box (9x) -> Hub (UP) -> Blades + Ring
                b.Rect(Ink.Hole, 10, 10, 472, 204);
                const double baseY = 152;
                // Hull section on left
                b.Shape(Ink.Wood, Ink.Pale, 1.6, 26, baseY - 22, 114, baseY - 22, 114, baseY + 34, 42, baseY + 34, 26, baseY + 14);
                b.Say(L("hull"), 70, baseY + 24, 11.5, Ink.Text, .5);
                // Cross gear inside hull
                b.Rect(Ink.Gold, 76, baseY - 14, 28, 28); b.Frame(Ink.Text, 1.3, 76, baseY - 14, 28, 28);
                b.Say(L("part-cross"), 90, baseY - 26, 11, Ink.Gold, .5, true);
                // Stub wings out to right
                for (int i = 0; i < 4; i++)
                {
                    double x = 114 + i * 34;
                    b.Rect(Ink.Wood, x, baseY - 11, 32, 22); b.Frame(Ink.Pale, 1.2, x, baseY - 11, 32, 22);
                    b.Dash(Ink.Gold, 2.2, 5, x + 2, baseY, x + 30, baseY);
                }
                b.Say(L("part-stub"), 182, baseY + 28, 11.5, Ink.Text, .5);
                // Nacelle at tip (centered at nx = 268)
                const double nx = 268;
                b.Rect(Ink.Pale, nx - 18, baseY - 14, 36, 28); b.Frame(Ink.Gold, 1.5, nx - 18, baseY - 14, 36, 28);
                b.Say(L("part-nacelle"), nx, baseY + 30, 11.5, Ink.Gold, .5, true);
                b.Say("3x", nx, baseY + 4, 11, Ink.Black, .5, true);
                // Gear box on top of nacelle (copper band UP -> 9x total)
                b.Rect(Ink.Wood, nx - 14, baseY - 46, 28, 30); b.Frame(Ink.Pale, 1.4, nx - 14, baseY - 46, 28, 30);
                b.Rect(Ink.Red, nx - 14, baseY - 46, 28, 7); // copper band at top
                b.Say(L("part-gearbox"), nx + 24, baseY - 28, 11, Ink.Text, 0);
                // Rotor hub on top of gearbox
                const double hy = baseY - 64;
                b.Rect(Ink.Stone, nx - 13, hy - 14, 26, 28); b.Frame(Ink.Text, 1.4, nx - 13, hy - 14, 26, 28);
                // Ring shroud around hub blades
                b.Rect(Ink.Stone, nx - 84, hy - 14, 12, 28); b.Frame(Ink.Pale, 1.2, nx - 84, hy - 14, 12, 28);
                b.Rect(Ink.Stone, nx + 72, hy - 14, 12, 28); b.Frame(Ink.Pale, 1.2, nx + 72, hy - 14, 12, 28);
                b.Line(Ink.Pale, 3, nx - 72, hy, nx + 72, hy);
                b.Arrow(Ink.Green, 3.2, nx, hy - 20, nx, hy - 56);
                b.Say(L("lift-up"), nx + 10, hy - 38, 11.5, Ink.Green, 0, true);
                // Label Rotor hub cleanly to the right of the shroud ring with a leader line
                b.Line(Ink.Gold, 1.2, nx + 13, hy - 10, nx + 90, hy - 22);
                b.Say(L("part-hub"), nx + 94, hy - 18, 11, Ink.Gold, 0, true);
                b.Say(L("part-ring"), nx - 90, hy + 4, 11, Ink.Blue, 1, true);
                b.Say(L("stack-note"), 246, 205, 11.5, Ink.Dim, .5);
            }
        }

        public override void Moving(Stage s)
        {
            if (Chosen == 0)
            {
                const double cx = 162, cy = 112;
                double deg = (clock * 120) % 360;
                foreach (double sx in new[] { cx - 50, cx + 36 })
                    foreach (int sgn in new[] { -1, 1 })
                    {
                        double ry = cy + sgn * 60;
                        s.Put("quad-rotor", 46, 46, b =>
                        {
                            for (int i = 0; i < 4; i++) b.At(0, 0, i * 90, () => b.Rect(Ink.Pale, 4, -2, 17, 4));
                            b.Dot(Ink.Gold, 0, 0, 4);
                        }, sx, ry, sgn < 0 ? -deg : deg);
                    }
            }
            else
            {
                const double nx = 268, hy = 88;
                for (int i = 0; i < 5; i++)
                {
                    double t = (clock * .8 + i / 5.0) % 1;
                    s.Dot(Ink.Blue.With(.85), nx - 42, hy - 10 + t * 76, 2.2);
                    s.Dot(Ink.Blue.With(.85), nx + 42, hy - 10 + t * 76, 2.2);
                }
            }
        }
    }

    /// <summary>Interactive helicopter drivetrain guide: Tab 1 = Single-Rotor + Tail Rotor, Tab 2 = Twin-Rotor Tandem Chinook.</summary>
    sealed class HeliBuild : Picture
    {
        double clock;
        protected override void Begin()
        {
            High = 216;
            Choices = new[] { L("heli-tab-single"), L("heli-tab-chinook") };
        }
        public override void Step(double dt) => clock += dt;

        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 166);
            b.Rect(Ink.Hole, 10, 182, 472, 26);
            if (Chosen == 0)
            {
                // Single-rotor side schematic: Engine -> Clutch -> CrossGear -> SwashHub (up) + DriveShaft -> TailBox -> TailHub
                b.Say(L("heli-single-title"), 22, 28, 12, Ink.Gold, 0, true);
                // Fuselage + tail boom
                b.Shape(Ink.Wood, Ink.Pale, 1.5, 110, 124, 240, 124, 265, 100, 235, 76, 130, 76);
                b.Rect(Ink.Wood, 240, 96, 170, 16); b.Frame(Ink.Pale, 1.2, 240, 96, 170, 16);
                // Skids underneath
                b.Line(Ink.Stone, 3, 130, 144, 240, 144);
                b.Line(Ink.Stone, 2, 155, 124, 155, 144); b.Line(Ink.Stone, 2, 215, 124, 215, 144);
                // Engine -> Clutch -> Crossgear -> Mast -> SwashHub
                b.Rect(Ink.Red, 142, 92, 26, 22); b.Say(L("part-engine"), 155, 162, 10.5, Ink.Text, .5);
                b.Rect(Ink.Blue, 172, 96, 16, 14); b.Say(L("part-clutch"), 180, 140, 10, Ink.Blue, .5);
                b.Rect(Ink.Gold, 192, 92, 22, 22);
                b.Line(Ink.Gold, 3, 203, 92, 203, 52);
                b.Rect(Ink.Pale, 190, 44, 26, 14); b.Frame(Ink.Gold, 1.4, 190, 44, 26, 14);
                b.Line(Ink.Pale, 3, 108, 49, 298, 49);
                b.Say(L("part-swash"), 203, 36, 11, Ink.Gold, .5, true);
                // Tail driveshaft -> TailBox -> TailHub
                b.Dash(Ink.Gold, 2.2, 6, 214, 104, 405, 104);
                b.Rect(Ink.Gold, 404, 95, 18, 18);
                b.Ring(Ink.Blue, 2.2, 413, 104, 24);
                b.Say(L("part-tail"), 413, 146, 10.5, Ink.Blue, .5, true);
                b.Say(L("heli-cap-single"), 246, 199, 11.5, Ink.Gold, .5, true);
            }
            else
            {
                // Tandem Chinook side schematic: 2 counter-rotating SwashHubs linked by Driveshaft + RevGear + Clutches + 2 Engines
                b.Say(L("heli-chinook-title"), 22, 28, 12, Ink.Gold, 0, true);
                b.Shape(Ink.Wood, Ink.Pale, 1.5, 96, 128, 386, 128, 404, 98, 376, 82, 114, 82, 86, 106);
                // Sync shaft running along fuselage roof through RevGear
                b.Dash(Ink.Gold, 2.4, 6, 134, 94, 356, 94);
                b.Rect(Ink.Red, 230, 84, 28, 20); b.Frame(Ink.Gold, 1.4, 230, 84, 28, 20);
                b.Say(L("part-revgear"), 244, 76, 10.5, Ink.Gold, .5, true);
                // Twin engines + clutches
                b.Rect(Ink.Red, 165, 104, 24, 18); b.Rect(Ink.Blue, 192, 106, 14, 14);
                b.Rect(Ink.Red, 298, 104, 24, 18); b.Rect(Ink.Blue, 280, 106, 14, 14);
                b.Say(L("heli-twin-eng"), 244, 148, 10.5, Ink.Text, .5);
                // Fore and aft counter-rotating swashhub masts
                b.Line(Ink.Gold, 3, 134, 94, 134, 52);
                b.Line(Ink.Gold, 3, 356, 94, 356, 44);
                b.Line(Ink.Blue, 3, 62, 50, 206, 50);
                b.Line(Ink.Gold, 3, 284, 42, 428, 42);
                b.Say("CCW", 134, 38, 10.5, Ink.Blue, .5, true);
                b.Say("CW", 356, 32, 10.5, Ink.Gold, .5, true);
                b.Say(L("heli-cap-chinook"), 246, 199, 11.5, Ink.Gold, .5, true);
            }
        }

        public override void Moving(Stage s)
        {
            double w = (clock * 220) % 360;
            if (Chosen == 0)
            {
                s.Put("heli-tail-spin", 42, 42, b =>
                {
                    for (int i = 0; i < 4; i++) b.At(0, 0, i * 90, () => b.Rect(Ink.Pale, 3, -1.5, 16, 3));
                    b.Dot(Ink.Gold, 0, 0, 3.5);
                }, 413, 104, w * 2);
            }
            else
            {
                double p = 0.5 + 0.5 * Math.Sin(clock * 4.0);
                s.Dot(Ink.Blue, 134, 50, 3 + p * 2);
                s.Dot(Ink.Gold, 356, 42, 3 + (1 - p) * 2);
            }
        }
    }
}
