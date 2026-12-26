using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>The standard atmosphere from the sea to 11,000 metres: as many dots at each height as there is air, and beside it temperature, pressure and density as curves (chapter 4).</summary>
    sealed class Column : Picture
    {
        public static Picture For(Dictionary<string, string> set) { set.TryGetValue("of", out var of); set.TryGetValue("show", out var show); return of == "air" && show == "gauges" ? new Column() : show switch { "balloon lift" => new LiftByHeight(), "layers,dots" => new Shells(), "thermometers" => new Ladder(), "density altitude" => new TwoPointers(), _ => of == "water" ? new WaterBox() : of == "mercury" ? new Barometers() : null }; }

        const double Top = 30, Foot = 214, Most = 11000; Slider height; readonly List<(double X, double M)> dots = new(); double time;
        static double Y(double metres) => Foot - (Foot - Top) * metres / Most;

        protected override void Begin()
        {
            High = 236; height = Slide(L("height"), 0, Most, 0, x => N(Math.Round(x / 10) * 10) + " m"); var r = new Random(7);
            // Each dot stands for the same mass, so they are dealt out by density.
            while (dots.Count < 130) { double m = r.NextDouble() * Most; if (r.NextDouble() < Nature.StandardDensity(m) / 1.225) dots.Add((r.NextDouble(), m)); }
        }

        protected override void Still(Brush b)
        {
            double m = height.Value, y = Y(m); b.Clip(14, Top, 124, Foot - Top, () => { for (int i = 0; i < 46; i++) { double at = i / 45.0; b.Rect(Ink.Mix(new[] { .2, .42, .52, 1 }, new[] { .05, .08, .13, 1 }, at), 14, Foot - (Foot - Top) * (at + .023), 124, 5); } });
            b.Fill(new[] { .3, .33, .24, 1 }, 14, Foot, 14, Foot - 9, 40, Foot - 14, 62, Foot - 7, 96, Foot - 17, 118, Foot - 8, 138, Foot - 11, 138, Foot);
            foreach (int k in new[] { 2000, 4000, 6000, 8000, 10000 }) { b.Line(Ink.Hair, 1, 14, Y(k), 482, Y(k)); b.Say(N(k), 142, Y(k) + 4, 10.5, Ink.Dim); }
            void Panel(double x, string name, Func<double, double> part, string says, double[] c)
            {
                const double w = 82; b.Rect(Ink.Hole, x, Top, w, Foot - Top); b.Say(name, x + w / 2, Top - 8, 12.5, Ink.Text, .5); var line = new List<double>(); for (double h = 0; h <= Most; h += 250) { line.Add(x + 5 + (w - 12) * part(h)); line.Add(Y(h)); }
                foreach (int k in new[] { 2000, 4000, 6000, 8000, 10000 }) b.Line(Ink.Hair, 1, x, Y(k), x + w, Y(k)); b.Line(c, 2.4, line.ToArray()); b.Line(Ink.Faint, 1, x, Top, x, Foot, x + w, Foot); b.Dot(c, x + 5 + (w - 12) * part(m), y, 5); b.Say(says, x + w / 2, Foot + 16, 13.5, c, .5, true);
            }
            Panel(192, L("temperature"), h => (Nature.StandardCelsius(h) + 60) / 80, N(Nature.StandardCelsius(m), 1) + " °C", Ink.Red);
            Panel(292, L("pressure"), h => Nature.StandardPressure(h) / Nature.Sea, N(Nature.StandardPressure(m) / 100) + " hPa", Ink.Gold);
            Panel(392, L("density"), h => Nature.StandardDensity(h) / 1.225, N(Nature.StandardDensity(m), 3) + " kg/m³", Ink.Blue);
            b.Line(Ink.Gold.With(.75), 1.2, 14, y, 482, y);
        }

        public override void Step(double dt) => time += dt;
        public override void Moving(Stage s)
        {
            for (int g = 0; g < 6; g++) { int part = g; s.Put("air" + g, 124, Foot - Top, b => { for (int i = part; i < dots.Count; i += 6) b.Dot(Ink.White.With(.75), -58 + 116 * dots[i].X, Math.Min(Foot - 5, Y(dots[i].M)) - (Top + Foot) / 2, 1.7); }, 76 + 2.5 * Math.Sin(time * (.9 + .1 * g) + g * 2), (Top + Foot) / 2 + 2 * Math.Cos(time * (.7 + .1 * g) + g * 4)); }
            s.Put("bird", 26, 16, b => { b.Line(Ink.Black.With(.5), 4.5, -9, -3, -3, 2, 0, 0, 3, 2, 9, -3); b.Line(Ink.Gold, 2.6, -9, -3, -3, 2, 0, 0, 3, 2, 9, -3); }, 76, Math.Clamp(Y(height.Value), Top + 8, Foot - 8), 0, null, 1, .75 + .35 * Math.Sin(time * 5));
        }
    }
}
