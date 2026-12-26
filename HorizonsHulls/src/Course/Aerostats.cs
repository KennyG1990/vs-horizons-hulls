using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>A hot-air balloon to be flown (page 14.2): warmth goes in by the burner and out through the skin and the vent, and all of its mass has to be set moving, that of the air as well.</summary>
    sealed class Burner : Picture
    {
        const double Load = 690, Skin = 960, Faster = 6, Top = 700; double warm, high, fast, flame, open, time; readonly Trail trail = new(248, 234, 104, 84, 150); double Outside => Nature.StandardCelsius(high); double Dense => Nature.StandardDensity(high);
        protected override void Begin() { High = 208; Choices = new[] { L("burner"), L("vent") }; Hits = true; }
        protected override void Change() { if (time > 0 || warm > 0) return; high = 300; double lo = 20, hi = 140; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Lift(m) < Load) lo = m; else hi = m; } warm = lo; }
        double Lift(double t) => Nature.BalloonLift(Nature.BalloonRoom, t, Outside, Nature.StandardPressure(high));
        protected override void Hit(int i) { if (i == 0) flame = 1; else open = 1; }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 220, 188); b.Rect(new[] { .24, .27, .19, 1 }, 10, 190, 220, 8); for (int m = 0; m <= 600; m += 200) { b.Line(Ink.Hair, 1, 12, Y(m), 228, Y(m)); b.Say(m + " m", 226, Y(m) - 3, 10.5, Ink.Dim, 1); } b.Rect(Ink.Hole, 248, 20, 234, 168); b.Line(Ink.Green.With(.7), 1.4, 248, 104, 482, 104); b.Say(L("hold-here"), 476, 99, 11, Ink.Green, 1); b.Say(L("fast-time", N(Faster)), 482, 202, 11, Ink.Dim, 1);
        }
        static double Y(double m) => 190 - m / Top * 172;
        public override void Step(double dt)
        {
            for (int i = 0; i < 6; i++)
            {
                double h = dt * Faster / 6, inside = Nature.BalloonRoom * Nature.Density(warm, Nature.StandardPressure(high)), heat = (flame > 0 ? 2.5e6 : 0) - 9 * Skin * (warm - Outside); warm += heat / (inside * 1005) * h; if (open > 0) warm -= (warm - Outside) * .012 * h; warm = Math.Clamp(warm, Outside, 120);
                double push = (Lift(warm) - Load) * Nature.G - Math.Sign(fast) * .5 * Dense * fast * fast * 240 * .45, mass = Load + inside + .5 * Nature.BalloonRoom * Dense; fast += push / mass * h; high += fast * h; if (high <= 0) (high, fast) = (0, Math.Max(0, fast)); if (high > Top - 60) (high, fast) = (Top - 60, Math.Min(0, fast));
            }
            flame -= dt; open -= dt; time += dt * Faster; if (time > 150) { time = .1; trail.Clear(); } trail.Add(time, high - 300, 330);
        }
        public override void Moving(Stage s)
        {
            double y = Y(high) - 46; const double x = 92; s.Put("bag", 84, 100, b => { b.Shape(Ink.Mix(Ink.Gold, Ink.Red, .4).With(.55), Ink.Pale, 2, Round(33, 60)); b.Line(Ink.Pale, 1, -6, 26, -5, 36); b.Line(Ink.Pale, 1, 6, 26, 5, 36); b.Shape(Ink.Wood, Ink.Pale, 1.2, -6, 36, 6, 36, 5, 45, -5, 45); }, x, y); if (flame > 0) s.Put("flame", 10, 18, b => b.Fill(Ink.Gold, -4, 8, 0, -8, 4, 8), x, y + 25, 0, null, 1, .9 + .2 * Math.Sin(time * 5)); if (open > 0) { s.Line(Ink.Blue, 3, x - 9, y - 42, x + 9, y - 42); s.Arrow(Ink.Blue, 3, x, y - 44, x, y - 60); }
            trail.Show(s, Ink.Gold, 2.2); s.Say(L("inside") + " " + N(warm) + " °C", 254, 36, 12.5, Ink.Red, 0, true); s.Say(N(high) + " m", 254, 178, 12.5, Ink.Gold, 0, true); s.Say((fast > .05 ? "+" : "") + N(fast, 1) + " m/s", 340, 178, 12.5, Ink.Text, 0, true); double lack = Lift(warm) - Load; s.Say(L("lift") + " " + (lack > .5 ? "+" : "") + N(lack) + " kg", 476, 178, 12.5, Ink.Green, 1, true);
        }
        /// <summary>A bag that is round above and runs to a mouth below. Middle at 0, -10.</summary>
        internal static double[] Round(double r, int steps) { var p = new List<double>(); for (double a = 145; a <= 395; a += 250.0 / steps) { p.Add(r * Math.Cos(a * Math.PI / 180)); p.Add(-10 + r * Math.Sin(a * Math.PI / 180)); } p.Add(6); p.Add(r - 6); p.Add(-6); p.Add(r - 6); return p.ToArray(); }
    }

    /// <summary>A balloon with helium (page 14.3): room for 1,000 cubic metres, 500 kilograms to carry. Slack, it keeps its lift. From the moment it is full it loses gas, and lift with it.</summary>
    sealed class GasBalloon : Picture
    {
        Slider fill; double full, top, high, wait; const double Load = 500, X0 = 244, W = 128, Y0 = 186, Most = 8000, Tall = 166, Light = 1.225 - .1692;
        protected override void Begin() { High = 208; fill = Slide(L("filled"), .5, 1, .8, x => N(x * 100) + " %"); }
        static double Thin(double m) => Nature.StandardDensity(m) / 1.225;
        static double Where(double thin) { double lo = 0, hi = 11000; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Thin(m) > thin) lo = m; else hi = m; } return lo; }
        double Lift(double m) => 1000 * Light * Math.Min(fill.Value, Thin(m)); double Room(double m) => Math.Min(1, fill.Value / Thin(m));
        protected override void Change() { full = Where(fill.Value); top = Where(Load / (1000 * Light)); high = wait = 0; }
        double X(double kg) => X0 + kg / 1100 * W; double Y(double m) => Y0 - m / Most * Tall;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 190, 188); b.Rect(new[] { .24, .27, .19, 1 }, 10, 190, 190, 8); b.Rect(Ink.Hole, X0, Y0 - Tall, W, Tall); for (int m = 0; m <= 8000; m += 2000) { b.Line(Ink.Hair, 1, X0, Y(m), X0 + W, Y(m)); b.Say(N(m), X0 - 5, Y(m) + 4, 10.5, Ink.Dim, 1); } b.Say(L("lift-kg"), X0 + W, 200, 11, Ink.Dim, 1); b.Line(Ink.Blue, 1.8, X(Load), Y0, X(Load), Y0 - Tall); b.Say(L("load"), X(Load) - 5, Y0 - 6, 11.5, Ink.Blue, 1);
            var l = new List<double>(); for (double m = 0; m <= top + 1; m += top / 60) { l.Add(X(Lift(m))); l.Add(Y(m)); } b.Line(Ink.Gold, 2.2, l.ToArray()); b.Dash(Ink.Green, 1.4, 3, X0, Y(full), X0 + W, Y(full)); double y = 30; b.Tell(388, ref y, L("pressure-height"), N(full) + " m", Ink.Green); b.Tell(388, ref y, L("ceiling"), N(top) + " m", Ink.Gold); b.Tell(388, ref y, L("gas-lost"), N(100 * Math.Max(0, 1 - Thin(top) / fill.Value)) + " %", Ink.Red);
        }
        public override void Step(double dt) { if (high < top - 1) high = Math.Min(top, high + dt * Math.Max(120, 1500 * Math.Min(1, (Lift(high) - Load) / 120 + .1))); else { wait += dt; if (wait > 2.5) high = wait = 0; } }
        public override void Moving(Stage s)
        {
            double k = Math.Pow(Room(high), 1 / 3.0), y = 146 - high / Most * 96, r = 34 * k, neck = y + 38; const double x = 122; var p = new List<double>(); double slope = Math.Asin(Math.Min(.98, r / Math.Max(r + 2, neck - y + 8))); for (double a = Math.PI - slope; a <= 2 * Math.PI + slope + .001; a += (Math.PI + 2 * slope) / 30) { p.Add(x + r * Math.Cos(a)); p.Add(y + r * Math.Sin(a)); } p.Add(x + 3); p.Add(neck); p.Add(x - 3); p.Add(neck); s.Shape(Ink.Blue.With(.3), Ink.Pale, 1.8, p.ToArray());
            s.Line(Ink.Pale, 1, x - 3, neck, x - 5, neck + 5); s.Line(Ink.Pale, 1, x + 3, neck, x + 5, neck + 5); s.Shape(Ink.Wood, Ink.Pale, 1, x - 6, neck + 5, x + 6, neck + 5, x + 5, neck + 13, x - 5, neck + 13); if (high > full && high < top - 1) for (int i = 0; i < 3; i++) s.Dot(Ink.Blue.With(.7), x + 9 + i * 7, neck + 2 + i * 3, 2);
            s.Dot(Ink.Gold, X(Lift(high)), Y(high), 5); s.Say(N(high) + " m", 18, 28, 13, Ink.Text, 0, true); s.Say(L("full-to", N(100 * Room(high))), 18, 46, 12.5, high > full ? Ink.Green : Ink.Blue); s.Say(N(Lift(high)) + " kg", 388, 172, 14, Ink.Gold, 0, true);
        }
    }

    /// <summary>What a hot-air balloon lifts at a height, for the warmth of the day at the ground (page 14.4). 2,800 cubic metres at 100 degrees.</summary>
    sealed class LiftByHeight : Picture
    {
        Slider height, ground; const double X0 = 240, W = 108, Y0 = 178, Tall = 156;
        protected override void Begin() { (High, Moves) = (208, false); height = SlideOf(L("height"), 0, 3000, 1000, x => N(x) + " m"); ground = SlideOf(L("at-ground"), -10, 40, 15, x => N(x) + " °C"); }
        static double Lift(double m, double g) => Nature.BalloonLift(Nature.BalloonRoom, 100, g - .0065 * m, Nature.StandardPressure(m));
        protected override void Still(Brush b)
        {
            double m = height.Value, g = ground.Value, now = Lift(m, g); double Y(double h) => Y0 - h / 3000 * Tall; double X(double kg) => X0 + (kg - 400) / 700 * W; b.Rect(Ink.Hole, 10, 10, 190, 188); b.Rect(new[] { .24, .27, .19, 1 }, 10, 190, 190, 8); double y = 146 - m / 3000 * 92; b.At(136, y, 0, () => { b.Shape(Ink.Mix(Ink.Gold, Ink.Red, .4).With(.55), Ink.Pale, 2, Burner.Round(33, 60)); b.Line(Ink.Pale, 1, -6, 26, -5, 36); b.Line(Ink.Pale, 1, 6, 26, 5, 36); b.Shape(Ink.Wood, Ink.Pale, 1.2, -6, 36, 6, 36, 5, 45, -5, 45); }); b.Say("100 °C", 136, y - 6, 12, Ink.Text, .5, true); b.Say(L("outside") + " " + N(g - .0065 * m, 1) + " °C", 18, 28, 12.5, Ink.Blue, 0, true);
            b.Rect(Ink.Hole, X0, Y0 - Tall, W, Tall); foreach (int h in new[] { 0, 1000, 2000, 3000 }) { b.Line(Ink.Hair, 1, X0, Y(h), X0 + W, Y(h)); b.Say(N(h), X0 - 5, Y(h) + 4, 10.5, Ink.Dim, 1); } foreach (int kg in new[] { 500, 750, 1000 }) b.Say(N(kg), X(kg), Y0 + 13, 10.5, Ink.Dim, .5); b.Say(L("lift-kg"), X0 + W, 206, 11, Ink.Dim, 1);
            foreach (var (t, k, w) in new[] { (15.0, Ink.Dim, 1.4), (g, Ink.Gold, 2.4) }) { var l = new List<double>(); for (double h = 0; h <= 3000; h += 100) { l.Add(X(Lift(h, t))); l.Add(Y(h)); } if (t == 15) b.Dash(k, w, 3, l.ToArray()); if (w > 2) b.Line(k, w, l.ToArray()); } b.Dot(Ink.Gold, X(now), Y(m), 5); double yy = 30; b.Tell(362, ref yy, L("lift"), N(now) + " kg", Ink.Gold); double half = Nature.BalloonLift(Nature.BalloonRoom, 100, g, Nature.StandardPressure(m)) - Lift(0, g); b.Tell(362, ref yy, L("pressure-takes"), N(half) + " kg", Ink.Red); b.Tell(362, ref yy, L("cold-gives"), "+" + N(now - Lift(0, g) - half) + " kg", Ink.Green); b.Say(L("dashed-day"), 362, yy + 2, 11, Ink.Dim);
        }
    }

    /// <summary>A ship with ballonets (page 14.5): the outer shape stays. The gas grows as the air gets thinner, and pushes the air out of the bags. 3,000 cubic metres, a quarter of it ballonets.</summary>
    sealed class Ballonets : Picture
    {
        Slider height; double thin, gas, limit; const double Room = 3000, Air = .25, Cx = 170, Cy = 92, Half = 142, Thick = 44; double clock;
        protected override void Begin() { High = 200; height = Slide(L("height"), 0, 3000, 500, x => N(x) + " m"); }
        protected override void Change() { thin = Nature.StandardDensity(height.Value) / 1.225; gas = Math.Min(1, (1 - Air) / thin); double lo = 0, hi = 6000; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Nature.StandardDensity(m) / 1.225 > 1 - Air) lo = m; else hi = m; } limit = lo; }
        static double Hull(double t) => Thick * Math.Sqrt(Math.Max(0, 1 - Math.Pow(Math.Abs(t < -.2 ? (t + .2) / .8 : (t + .2) / 1.2), t < -.2 ? 2 : 1.7)));
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 324, 180); foreach (int side in new[] { -1, 1 }) b.Shape(Ink.Pale, Ink.Hole, 1, Cx + 104, Cy + side * 20, Cx + 142, Cy + side * 48, Cx + 156, Cy + side * 48, Cx + 146, Cy + side * 5); var hull = new List<double>(); for (double t = -1; t <= 1.0001; t += .04) { hull.Add(Cx + t * Half); hull.Add(Cy - Hull(t)); } for (double t = 1; t >= -1.0001; t -= .04) { hull.Add(Cx + t * Half); hull.Add(Cy + Hull(t)); } b.Shape(Ink.Blue.With(.28), Ink.Pale, 2, hull.ToArray());
            // Two bags at the bottom, seen from the side: as high as their share of the room asks for.
            double left = Math.Max(0, 1 - gas) / Air; if (left > .01) foreach (double mid in new[] { -.5, .34 }) { const double w = .36; var bag = new List<double>(); double tall = 56 * Math.Pow(left, .75); for (double t = -1; t <= 1.001; t += .1) { double x = mid + t * w, low = Cy + Hull(x) - 1.5; bag.Add(Cx + x * Half); bag.Add(low - tall * Math.Sqrt(Math.Max(0, 1 - t * t))); } for (double t = 1; t >= -1.001; t -= .1) { double x = mid + t * w; bag.Add(Cx + x * Half); bag.Add(Cy + Hull(x) - 1.5); } b.Shape(Ink.Gold.With(.5), Ink.Gold, 1.4, bag.ToArray()); if (tall > 20) b.Say(L("air"), Cx + mid * Half, Cy + Hull(mid) - tall * .35, 12.5, Ink.Text, .5, true); }
            b.Say(L("helium"), Cx - 14, Cy - 18, 13, Ink.Text, .5, true); b.Shape(Ink.Wood, Ink.Pale, 1.4, Cx - 34, Cy + 46, Cx + 26, Cy + 46, Cx + 20, Cy + 60, Cx - 28, Cy + 60); bool over = height.Value > limit; double y = 30; b.Tell(350, ref y, L("gas-kilos"), N(Room * (1 - Air) * .1692) + " kg", Ink.Text); b.Tell(350, ref y, L("gas-room"), N(gas * Room) + " m³", Ink.Blue); b.Tell(350, ref y, L("air-room"), N((1 - gas) * Room) + " m³", Ink.Gold); b.Tell(350, ref y, L("pressure-height"), N(limit) + " m", Ink.Green);
        }
        public override void Step(double dt) => clock += dt;
        public override void Moving(Stage s) { for (int i = 0; i < 9; i++) { double x = 330 - (clock * 46 + i * 41) % 318, y = 22 + i * 53 % 160; double t = (x - Cx) / Half; if (Math.Abs(t) < 1.12 && Math.Abs(y - Cy) < Hull(Math.Clamp(t, -1, 1)) + 20) continue; s.Line(Ink.Text.With(.2), 1.4, x, y, Math.Min(330, x + 20), y); } }
    }

    /// <summary>The same push on two loads of the same weight (page 14.6). One slides on ice, the other hangs below a balloon and has to take all its air along.</summary>
    sealed class PushRace : Picture
    {
        const double Push = 500, Crate = 781, Balloon = 5150, X0 = 60, Per = 7.4, Lasts = 10; double time;
        protected override void Begin() => High = 210;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 190); b.Rect(Ink.Blue.With(.25), 10, 66, 472, 5); b.Rect(new[] { .24, .27, .19, 1 }, 10, 186, 472, 6); for (int m = 0; m <= 50; m += 10) { double x = X0 + m * Per; b.Line(Ink.Hair, 1, x, 16, x, 186); b.Say(m + (m == 50 ? " m" : ""), x, 198, 10.5, Ink.Dim, .5); }
            b.Say(L("crate-moves", N(Crate)), 476, 28, 12.5, Ink.Gold, 1); b.Say(L("balloon-moves", N(Balloon)), 476, 92, 12.5, Ink.Blue, 1);
        }
        public override void Step(double dt) { time += dt; if (time > Lasts + 2) time = 0; }
        public override void Moving(Stage s)
        {
            double t = Math.Min(time, Lasts), a = Push / Crate, c = Push / Balloon, x1 = X0 + a * t * t / 2 * Per, x2 = X0 + c * t * t / 2 * Per; s.Shape(Ink.Wood, Ink.Pale, 1.6, x1 - 12, 42, x1 + 12, 42, x1 + 12, 66, x1 - 12, 66); s.Arrow(Ink.Red, 4, x1 - 40, 54, x1 - 14, 54);
            s.Put("bag", 84, 100, b => { b.Shape(Ink.Mix(Ink.Gold, Ink.Red, .4).With(.45), Ink.Pale, 2, Burner.Round(33, 60)); b.Line(Ink.Pale, 1, -6, 26, -5, 36); b.Line(Ink.Pale, 1, 6, 26, 5, 36); b.Shape(Ink.Wood, Ink.Pale, 1.2, -6, 36, 6, 36, 5, 45, -5, 45); }, x2, 136); s.Arrow(Ink.Red, 4, x2 - 34, 176, x2 - 8, 176);
            s.Say(N(a * t, 1) + " m/s", 476, 46, 14, Ink.Gold, 1, true); s.Say(N(c * t, 1) + " m/s", 476, 110, 14, Ink.Blue, 1, true); s.Say(L("after", N(t, 1)), 476, 178, 12.5, Ink.Dim, 1);
        }
    }
}
