using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>Things that a fluid carries (chapters 2 and 14). Two columns stand beside them: what it weighs, and what it pushes aside.</summary>
    static class Floats
    {
        public static Picture For(Dictionary<string, string> set)
        {
            set.TryGetValue("in", out var fluid); set.TryGetValue("slider", out var slider);
            if (set.ContainsKey("button")) return new Burner(); if (set.ContainsKey("gas")) return new GasBalloon(); if (set.ContainsKey("ballonets")) return new Ballonets(); if (set.ContainsKey("tilt")) return new Tilt(); if (slider == "lapse rate") return new Bubble();
            return fluid == "water" && slider == "load" ? new Boat() : fluid == "air" && slider == "inside" ? new Balloon() : null;
        }

        /// <summary>A column of so many kilograms, standing on y.</summary>
        internal static void Column(Brush b, double x, double y, double w, double high, double[] k, string says, string name)
        {
            b.Rect(k.With(.8), x - w / 2, y - high, w, high); b.Frame(k, 1, x - w / 2, y - high, w, high); if (says != "") b.Say(says, x, y - high - 6, 13, k, .5, true);
            int i = 0; foreach (string s in name.Split('\n')) b.Say(s, x, y + 15 + 14 * i++, 12, Ink.Text, .5);
        }
    }

    /// <summary>A flat boat two metres long and one wide. It really floats: weight pulls it down, the water it pushes aside carries it, and it swings until both are the same.</summary>
    sealed class Boat : Picture
    {
        const double Own = 200, Area = 2, Scale = 88, Line = 104, Deep = .62; Slider load; double mass = Own + 100, low = .15, fast;       // low: how deep it lies, in metres

        protected override void Begin() { High = 194; load = Slide(L("load"), 0, 600, 100, x => N(x) + " kg"); low = (Own + load.Value) / (Nature.Water * Area); }
        protected override void Change() => mass = Own + load.Value;

        protected override void Still(Brush b)
        {
            b.Clip(10, 10, 270, 176, () => { b.Rect(Ink.Hole, 10, 10, 270, 176); b.Rect(Ink.Water, 10, Line, 270, 90); b.Rect(Ink.Deep.With(.6), 10, Line + 50, 270, 40); });
            Floats.Column(b, 340, 152, 44, mass / 800 * 118, Ink.Gold, N(mass) + " kg", L("weighs")); b.Line(Ink.Dim, 1.2, 306, 152, 474, 152);
        }

        public override void Step(double dt)
        {
            for (int i = 0; i < 4; i++) { double step = dt / 4, pushed = Nature.Water * Area * Math.Clamp(low, 0, Deep); fast += ((mass - pushed) * Nature.G - 900 * fast * Math.Sqrt(mass / 300)) / (mass * 1.4) * step; low += fast * step; }
        }

        public override void Moving(Stage s)
        {
            double pushed = Nature.Water * Area * Math.Clamp(low, 0, Deep), y = Line + low * Scale, size = Math.Round(load.Value / 20) * 20;
            s.Put("boat", 200, 70, b => { double h = Deep * Scale; b.Shape(Ink.Wood, Ink.Pale, 2, -Scale, -h / 2, Scale, -h / 2, Scale - 7, h / 2, -Scale + 7, h / 2); b.Rect(Ink.Hole, -Scale + 9, -h / 2, 2 * Scale - 18, h - 9); for (int i = -2; i <= 2; i++) b.Line(Ink.Black.With(.25), 1, i * 32, h / 2 - 8, i * 32, h / 2); }, 145, y - Deep * Scale / 2);
            if (size > 0) { double w = Math.Sqrt(size / 600) * 62; s.Put("load" + size, 70, 70, b => { b.Shape(Ink.Stone, Ink.Text.With(.5), 1.5, -w / 2, -w / 2, w / 2, -w / 2, w / 2, w / 2, -w / 2, w / 2); }, 145, y - 9 - w / 2); }
            s.Put("sea", 270, 4, b => b.Line(Ink.Blue, 2, -134, 0, 134, 0), 145, Line);
            double high = pushed / 800 * 118; s.Put("aside", 44, 118, b => { b.Rect(Ink.Blue.With(.8), -22, -59, 44, 118); }, 438, 152 - high / 2, 0, null, 1, high / 118);
            string says = N(Math.Round(pushed / 5) * 5) + " kg"; s.Say(says, 438, 146 - high, 13, Ink.Blue, .5, true); s.Put("name", 110, 34, b => { int i = 0; foreach (string t in L("aside").Split('\n')) b.Say(t, 0, -4 + 14 * i++, 12, Ink.Text, .5); }, 438, 170);
        }
    }

    /// <summary>The hot-air balloon of chapter 14, 2,800 cubic metres. The air inside gets thinner with warmth by the gas law, and what is left of the push carries.</summary>
    sealed class Balloon : Picture
    {
        const double Outside = 15; Slider inside; double aside, within, lift, bob; readonly List<(double X, double Y)> outer = new(); readonly List<(double X, double Y, double Vx, double Vy)> inner = new(); int inBag;
        const double Cx = 138, Cy = 82, Rad = 66;

        protected override void Begin()
        {
            High = 214; inside = Slide(L("inside"), 15, 120, 100, x => N(x) + " °C"); var r = new Random(5); double V() => (r.NextDouble() - .5) * 2;
            while (outer.Count < 120) { double x = 17 + r.NextDouble() * 242, y = 17 + r.NextDouble() * 180; if (!Bag(x, y, 7) && !(Math.Abs(x - Cx) < 20 && y > 130)) outer.Add((x, y)); }
            while (inner.Count < 60) { double x = Cx + V() * Rad, y = Cy + V() * Rad; if (Bag(x, y, -5)) inner.Add((x, y, V(), V())); }
        }
        static bool Bag(double x, double y, double more) { double dx = x - Cx, dy = y - Cy; return dx * dx + dy * dy < (Rad + more) * (Rad + more) || y > Cy && y < 152 && Math.Abs(dx) < (152 - y) / (152 - Cy) * (Rad - 14) + 14 + more; }
        protected override void Change()
        {
            aside = Nature.BalloonRoom * Nature.Density(Outside); within = Nature.BalloonRoom * Nature.Density(inside.Value); lift = aside - within;
            inBag = (int)Math.Round(54 * Nature.Density(inside.Value) / Nature.Density(Outside));        // as many as it would hold at the same thickness as outside, less what flowed out below
        }

        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 256, 194); var skin = new List<double>(); for (double a = 145; a <= 395; a += 5) { skin.Add(Cx + Rad * Math.Cos(a * Math.PI / 180)); skin.Add(Cy + Rad * Math.Sin(a * Math.PI / 180)); } skin.Add(Cx + 14); skin.Add(152); skin.Add(Cx - 14); skin.Add(152);
            b.Shape(Ink.Mix(Ink.Gold, Ink.Red, (inside.Value - 15) / 140).With(.1 + .16 * (inside.Value - 15) / 105), Ink.Pale, 2.5, skin.ToArray()); foreach (double f in new[] { -.45, 0, .45 }) b.Oval(null, Ink.Pale.With(.25), 1, Cx, Cy, Rad * Math.Abs(f) + .01, Rad);
            b.Line(Ink.Pale, 1, Cx - 14, 152, Cx - 10, 176); b.Line(Ink.Pale, 1, Cx + 14, 152, Cx + 10, 176); b.Shape(Ink.Wood, Ink.Pale, 1.5, Cx - 12, 176, Cx + 12, 176, Cx + 10, 193, Cx - 10, 193);
            double k = 118 / 3500.0, y = 158; b.Line(Ink.Dim, 1.2, 286, y, 482, y);
            Floats.Column(b, 326, y, 56, aside * k, Ink.Blue, N(aside) + " kg", L("air-aside")); double high = within * k; Floats.Column(b, 434, y, 56, high, Ink.Red, "", L("air-within")); b.Say(N(within) + " kg", 434, y - high / 2 + 4, 13, Ink.Text, .5, true);
            if (lift > 20) { b.Rect(Ink.Gold, 406, y - aside * k, 56, lift * k); b.Dash(Ink.Dim, 1, 3, 354, y - aside * k, 406, y - aside * k); }
            b.Say(L("lift") + " " + N(lift) + " kg", 434, y - aside * k - 6, 14, Ink.Gold, .5, true);
        }

        public override void Step(double dt)
        {
            bob += dt; double warm = Math.Sqrt((inside.Value + Nature.Kelvin) / (Outside + Nature.Kelvin));
            for (int i = 0; i < inner.Count; i++) { var (x, y, vx, vy) = inner[i]; double nx = x + vx * 26 * warm * dt, ny = y + vy * 26 * warm * dt; if (Bag(nx, ny, -5)) inner[i] = (nx, ny, vx, vy); else { double c = Math.Cos(2.2), s = Math.Sin(2.2); inner[i] = (x, y, vx * c - vy * s, vx * s + vy * c); } }
        }
        public override void Moving(Stage s)
        {
            for (int g = 0; g < 6; g++) { int part = g; s.Put("air" + g, 256, 194, b => { for (int i = part; i < outer.Count; i += 6) b.Dot(Ink.Blue.With(.8), outer[i].X - 138, outer[i].Y - 107, 2.2); }, 138 + 3 * Math.Sin(bob * (.9 + .13 * g) + g * 2), 107 + 3 * Math.Cos(bob * (1.1 - .1 * g) + g * 4)); } var k = Ink.Mix(Ink.Blue, Ink.Red, (inside.Value - 15) / 60); for (int i = 0; i < inBag; i++) s.Dot(k, inner[i].X, inner[i].Y, 2.2);
            double flame = (inside.Value - 15) / 105; if (flame > .03) s.Put("flame", 14, 30, b => { b.Fill(Ink.Gold, -5, 14, 0, -14, 5, 14); b.Fill(Ink.White.With(.6), -2, 14, 0, 0, 2, 14); }, Cx, 172 - 13 * flame, 0, null, 1, flame * (.9 + .1 * Math.Sin(bob * 17)));
        }
    }
}
