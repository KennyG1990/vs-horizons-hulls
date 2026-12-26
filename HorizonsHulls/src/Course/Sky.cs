using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>The air up to 20,000 metres (page 4.1). Every dot is the same mass, so half of them lie where half of the pressure is gone.</summary>
    sealed class Shells : Picture
    {
        Slider height; const double Top = 14, Foot = 214, Most = 20000; static double Y(double m) => Foot - (Foot - Top) * m / Most;
        protected override void Begin() { (High, Moves) = (228, false); height = Slide(L("height"), 0, Most, 5500, x => N(Math.Round(x / 50) * 50) + " m"); }
        protected override void Still(Brush b)
        {
            b.Clip(10, Top, 330, Foot - Top, () => { for (int i = 0; i < 50; i++) { double at = i / 49.0; b.Rect(Ink.Mix(new[] { .2, .42, .52, 1 }, new[] { .04, .05, .09, 1 }, Math.Pow(at, .8)), 10, Foot - (Foot - Top) * (at + .021), 330, 5); } var r = new Random(7); int n = 0; while (n < 260) { double p = 1 - r.NextDouble(), m = At(p); n++; if (m < Most) b.Dot(Ink.White.With(.75), 14 + 322 * r.NextDouble(), Y(m), 1.7); } });
            b.Dash(Ink.Dim, 1.2, 4, 10, Y(11000), 340, Y(11000)); b.Say(L("tropopause"), 334, Y(11000) - 5, 11.5, Ink.Text, 1); b.Say(L("troposphere"), 16, Y(11000) + 16, 12, Ink.Text, 0, true); b.Say(L("stratosphere"), 16, Y(11000) - 8, 12, Ink.Text, 0, true); double y = Y(height.Value); b.Line(Ink.Gold, 1.8, 10, y, 340, y); double t = 30, below = 1 - Nature.StandardPressure(height.Value) / Nature.Sea;
            b.Tell(356, ref t, L("air-below"), N(100 * below) + " %", Ink.Gold); b.Tell(356, ref t, L("air-above"), N(100 - 100 * below) + " %", Ink.Text); b.Tell(356, ref t, L("temperature"), N(Nature.StandardCelsius(height.Value), 1) + " °C", Ink.Red); b.Tell(356, ref t, L("density"), N(Nature.StandardDensity(height.Value), 3) + " kg/m³", Ink.Blue);
        }
        /// <summary>The height above which this part of all air lies.</summary>
        internal static double At(double part) { double lo = 0, hi = 60000; for (int i = 0; i < 36; i++) { double m = (lo + hi) / 2; if (Nature.StandardPressure(m) / Nature.Sea > part) lo = m; else hi = m; } return lo; }
    }

    /// <summary>Thermometers on a ladder (page 4.3): the usual fall of 6.5 degrees in 1,000 metres, and a morning with cold air at the bottom. The smoke is drawn.</summary>
    sealed class Ladder : Picture
    {
        Slider height; double time; const double Top = 22, Foot = 196, Most = 2000; static double Y(double m) => Foot - (Foot - Top) * m / Most;
        protected override void Begin() { High = 214; Choices = new[] { L("usual-day"), L("inversion") }; height = Slide(L("height"), 0, Most, 400, x => N(x) + " m"); }
        double Warm(double m) => Chosen == 0 ? 15 - .0065 * m : m < 400 ? 4 + .02 * m : 12 - .0065 * (m - 400);
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 196, 192); if (Chosen == 1) { b.Rect(Ink.Gold.With(.16), 10, Y(400) - 4, 196, 8); b.Say(L("lid"), 16, Y(400) - 9, 11, Ink.Gold); } b.Fill(new[] { .24, .27, .19, 1 }, 10, 202, 10, Foot, 206, Foot, 206, 202); b.Shape(Ink.Stone, Ink.Hole, 1, 40, Foot, 40, Foot - 22, 58, Foot - 22, 58, Foot);
            const double x0 = 250, w = 110; double X(double c) => x0 + (c + 2) / 20 * w; b.Rect(Ink.Hole, x0, Top - 8, w, Foot - Top + 8); for (int m = 0; m <= 2000; m += 500) { b.Line(Ink.Hair, 1, x0, Y(m), x0 + w, Y(m)); b.Say(N(m), x0 - 5, Y(m) + 4, 10.5, Ink.Dim, 1); } foreach (int c in new[] { 0, 5, 10, 15 }) b.Say(c + "°", X(c), Foot + 14, 10.5, Ink.Dim, .5); var l = new List<double>(); for (double m = 0; m <= 2000; m += 50) { l.Add(X(Warm(m))); l.Add(Y(m)); } b.Line(Ink.Red, 2.4, l.ToArray());
            for (int m = 0; m <= 2000; m += 250) { double y = Y(m) - 1; b.BoxLine(Ink.Pale, 1, 150, y - 5, 44, 7, 3); b.Rect(Ink.Red, 151.5, y - 3.5, 4 + (Warm(m) + 2) / 20 * 36, 4); } double at = height.Value; b.Dot(Ink.Gold, X(Warm(at)), Y(at), 5); double t = 30; b.Tell(376, ref t, L("temperature"), N(Warm(at), 1) + " °C", Ink.Red); double slope = (Warm(at + 10) - Warm(Math.Max(0, at - 10))) / (at < 10 ? at + 10 : 20) * 1000; b.Tell(376, ref t, L("in-1000"), (slope > 0 ? "+" : "") + N(slope, 1) + "°", slope > 0 ? Ink.Gold : Ink.Text); b.Say(L(slope > 0 ? "warmer-up" : "colder-up"), 376, t, 12.5, slope > 0 ? Ink.Gold : Ink.Text); b.Say(L("smoke-drawn"), 480, 210, 11, Ink.Dim, 1);
        }
        public override void Step(double dt) => time += dt;
        public override void Moving(Stage s) { for (int i = 0; i < 26; i++) { double t = (time * .12 + i / 26.0) % 1, x, y; if (Chosen == 0) { x = 49 + 12 * Math.Sin(t * 7 + i) * t + t * 34; y = Foot - 24 - t * 150; } else { double rise = Math.Min(1, t * 2.4), aside = Math.Max(0, t - .42) / .58; x = 49 + 4 * Math.Sin(i * 2.1) * rise + aside * (i % 2 == 0 ? 90 : -30); y = Foot - 24 - rise * (Foot - 24 - Y(400) - 6 - i % 3 * 3); } s.Dot(Ink.Text.With(.45 * Math.Min(1, (1 - t) * 4)), x, y, 4.2); } }
    }

    /// <summary>Density altitude (page 4.6): the height in the standard atmosphere that has the same density.</summary>
    sealed class TwoPointers : Picture
    {
        Slider height, warm; const double Top = 18, Foot = 192, Low = -2500, Most = 6000; static double Y(double m) => Foot - (Foot - Top) * (m - Low) / (Most - Low);
        protected override void Begin() { (High, Moves) = (210, false); height = SlideOf(L("height"), 0, 4000, 1500, x => N(x) + " m"); warm = SlideOf(L("temperature"), -30, 45, 30, x => N(x) + " °C"); }
        internal static double Like(double density) { double lo = -4000, hi = 11000; for (int i = 0; i < 44; i++) { double m = (lo + hi) / 2; if (Nature.StandardDensity(m) > density) lo = m; else hi = m; } return lo; }
        protected override void Still(Brush b)
        {
            double h = height.Value, d = Nature.Density(warm.Value, Nature.StandardPressure(h)), like = Like(d), x = 170; b.Rect(Ink.Hole, 10, 10, 320, 190); b.Rect(new[] { .24, .27, .19, 1 }, 10, Y(0), 320, 200 - Y(0)); b.Rect(Ink.Stone.With(.6), x - 9, Top, 18, Foot - Top); for (int m = -2000; m <= 6000; m += 1000) { b.Line(Ink.Text, 1, x - 9, Y(m), x + 9, Y(m)); if (m % 2000 == 0) b.Say(N(m), x, Y(m) - 3, 10.5, Ink.Text, .5); }
            void Point(double m, int side, string name, double[] k) { double y = Y(m); b.Fill(k, x + side * 10, y, x + side * 24, y - 7, x + side * 24, y + 7); b.Say(name, x + side * 30, y - 2, 12.5, k, side > 0 ? 0 : 1); b.Say(N(m) + " m", x + side * 30, y + 14, 14, k, side > 0 ? 0 : 1, true); } Point(h, -1, L("you-are"), Ink.Blue); Point(like, 1, L("air-says"), Ink.Gold);
            double t = 30; b.Tell(346, ref t, L("pressure"), N(Nature.StandardPressure(h) / 100) + " hPa"); b.Tell(346, ref t, L("density"), N(d, 3) + " kg/m³", Ink.Gold); b.Tell(346, ref t, L("standard-here"), N(Nature.StandardCelsius(h), 1) + " °C", Ink.Blue); b.Tell(346, ref t, L("as-if"), N(Math.Abs(like - h)) + " m " + L(like > h ? "higher" : "lower"), like > h ? Ink.Red : Ink.Green);
        }
    }

    /// <summary>A lump of air that is lifted and let go (page 4.7). It cools by its own rule, 9.8 degrees in 1,000 metres. The air around it does as it likes.</summary>
    sealed class Bubble : Picture
    {
        Slider lapse; double high, fast, time; const double Base = 500, Faster = 60, Lasts = 14; readonly Trail trail = new(238, 104, 106, 82, Lasts); static double Y(double m) => 190 - m / 1000 * 168;
        protected override void Begin() { High = 208; Choices = new[] { L("lift-it") }; Hits = true; lapse = Slide(L("lapse"), -5, 12, 6.5, x => L("per-1000", N(x, 1))); }
        protected override void Change() => Hit(0);
        protected override void Hit(int i) { (high, fast, time) = (Base + 150, 0, 0); trail.Clear(); }
        double Around(double m) => 15 - lapse.Value * m / 1000; double Own(double m) => Around(Base) - .0098 * (m - Base);
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 214, 188); for (int i = 0; i < 40; i++) { double m = i * 25; b.Rect(Ink.Mix(Ink.Hole, Ink.Mix(Ink.Blue, Ink.Red, (Around(m) - 2) / 18), .28), 10, Y(m) - 4.2, 214, i == 0 ? 4.2 : 5); } b.Dash(Ink.Text.With(.6), 1, 4, 10, Y(Base), 224, Y(Base)); b.Say(L("let-go-from"), 16, Y(Base) + 14, 11, Ink.Text); b.Rect(Ink.Hole, 238, 24, 104, 166); b.Line(Ink.Dim, 1, 238, 106, 342, 106);
            bool stable = lapse.Value < 9.75; b.Say(L(stable ? "stable" : "unstable"), 358, 150, 15, stable ? Ink.Green : Ink.Red, 0, true); b.Say(L(stable ? "sinks-back" : "goes-on"), 358, 168, 12.5); b.Say(L("own-rule"), 358, 190, 11, Ink.Dim); b.Say(L("fast-time", N(Faster)), 342, 204, 11, Ink.Dim, 1);
        }
        public override void Step(double dt) { time += dt; for (int i = 0; i < 6; i++) { double h = dt * Faster / 6, push = Nature.G * (Own(high) - Around(high)) / (Around(high) + Nature.Kelvin) / 1.5; fast += (push - .0014 * fast) * h; high += fast * h; } trail.Add(time, high - Base, 500); if (high > 960 || high < 40 || time > Lasts) { if (time > Lasts || time > 1 && (high > 960 || high < 40)) { high = Math.Clamp(high, 40, 960); fast = 0; if (time > Lasts) Hit(0); } } }
        public override void Moving(Stage s) { double y = Y(high), own = Own(high), a = Around(high); s.Put("lump", 44, 44, b => { b.Dot(Ink.White, 0, 0, 18); }, 117, y, 0, Ink.Mix(Ink.Blue, Ink.Red, (own - 2) / 18)); s.Put("lump-edge", 44, 44, b => b.Ring(Ink.White, 2, 0, 0, 18), 117, y, 0, Ink.Text); if (Math.Abs(own - a) > .05) s.Arrow(own > a ? Ink.Red : Ink.Blue, 4, 150, y, 150, y - Math.Clamp((own - a) * 26, -46, 46)); trail.Show(s, Ink.Gold); s.Say(L("lump-is"), 358, 34, 12.5); s.Say(N(own, 2) + " °C", 358, 51, 14, own > a ? Ink.Red : Ink.Blue, 0, true); s.Say(L("around-is"), 358, 76, 12.5); s.Say(N(a, 2) + " °C", 358, 93, 14, Ink.Text, 0, true); s.Say(own > a + .01 ? L("lighter") : own < a - .01 ? L("heavier") : L("equal"), 358, 118, 12.5, Ink.Gold); }
    }

    /// <summary>Rings of sound from something that moves (page 15.1). Each ring grows with the speed of sound from where it was made. From Mach 1 on the maker leaves them behind, and they line up in a cone.</summary>
    sealed class Rings : Picture
    {
        Slider mach; double time; const double Sound = 62, Every = .5, Lasts = 5.2;
        protected override void Begin() { High = 206; mach = Slide(L("mach"), 0, 2, .6, x => "Mach " + N(x, 2)); }
        protected override void Change() { }
        double At => mach.Value > .9 ? 300 : 170 + mach.Value * 90;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 340, 186); double t = 30, m = mach.Value; b.Tell(366, ref t, L("sound-is"), "340 m/s"); b.Tell(366, ref t, L("it-moves-at"), N(m * 340) + " m/s", Ink.Gold); b.Say(m < .98 ? L("news-ahead") : L("no-news"), 366, t, 12.5, m < .98 ? Ink.Green : Ink.Red); t += 26; if (m > 1.001) { double a = Math.Asin(1 / m); b.Tell(366, ref t, L("cone"), N(a * 180 / Math.PI) + "°", Ink.Red); double x = At, y = 103, len = 330; b.Clip(10, 10, 340, 186, () => { foreach (int side in new[] { -1, 1 }) b.Line(Ink.Red.With(.8), 2, x, y, x - len * Math.Cos(a), y + side * len * Math.Sin(a)); }); }
        }
        public override void Step(double dt) => time += dt;
        public override void Moving(Stage s)
        {
            double x = At, y = 103; for (double age = time % Every; age < Lasts; age += Every)
            {
                double r = age * Sound, cx = x - age * Sound * mach.Value; if (r < 1) continue; var part = new List<double>(); void End() { if (part.Count > 3) s.Line(Ink.Blue.With(.85 * (1 - age / Lasts) + .1), 1.6, part.ToArray()); part.Clear(); }
                for (int i = 0; i <= 48; i++) { double q = i * Math.PI / 24, px = cx + r * Math.Cos(q), py = y + r * Math.Sin(q); if (px > 12 && px < 348 && py > 12 && py < 194) { part.Add(px); part.Add(py); } else End(); } End();
            }
            s.Put("dart", 40, 16, b => b.Shape(Ink.Pale, Ink.Hole, 1, 14, 0, -4, -3, -14, -7, -11, 0, -14, 7, -4, 3), x - 8, y);
        }
    }
}
