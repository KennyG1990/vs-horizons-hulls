using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>Dots in a cylinder with a lid. Always the same dots, so what they show is the gas law: pressure × room ÷ temperature stays the same (chapter 3).</summary>
    sealed class Gas : Picture
    {
        enum Law { Boyle, Lid, Density, Damp, Fast }
        Law law; Slider room, warmth, press, damp; double p = 1, v = 1, t = 288;                           // pressure and room compared with the start, temperature in kelvin
        const double Left = 34, Deep = 176, Width = 190; double Unit => law is Law.Density or Law.Damp ? 46 : law == Law.Lid ? 60 : law == Law.Fast ? 110 : 62; double Lid => Deep - v * Unit;
        readonly List<(double X, double Y, double Vx, double Vy)> dots = new();

        public static Picture For(Dictionary<string, string> set)
        {
            set.TryGetValue("hold", out var hold); set.TryGetValue("switch", out var choice); set.TryGetValue("slider", out var slider);
            if (set.TryGetValue("show", out var show)) return show == "thermometer" ? new Scales() : show == "solid,liquid,gas" ? new ThreeStates() : null; if (set.ContainsKey("tub")) return new Hydraulics();
            return hold == "temperature" ? new Gas { law = Law.Boyle } : choice == "lid moves,lid fixed" ? new Gas { law = Law.Lid } : hold == "none" && slider == "pressure,temperature" ? new Gas { law = Law.Density } : hold == "none" && slider == "pressure,temperature,humidity" ? new Gas { law = Law.Damp } : set.TryGetValue("speed", out var pace) && pace == "slow,fast" ? new Gas { law = Law.Fast } : null;
        }

        protected override void Begin()
        {
            High = 196; string Room(double x) => N(x, 2) + " m³"; string Warm(double k) => N(k) + " K, " + N(k - Nature.Kelvin) + " °C";
            if (law == Law.Boyle) room = Slide(L("room"), .25, 2, 1, Room);
            else if (law == Law.Lid) { Choices = new[] { L("lid-moves"), L("lid-fixed") }; warmth = Slide(L("temperature"), 200, 600, 288, Warm); }
            else if (law == Law.Fast) { Choices = new[] { L("slowly"), L("quickly") }; room = Slide(L("room"), .5, 1, 1, Room); }
            else if (law == Law.Damp) { press = SlideOf(L("pressure"), .9, 1.05, 1, x => N(x * Nature.Sea / 100) + " hPa"); warmth = SlideOf(L("temperature"), 253.15, 313.15, 288.15, x => N(x - Nature.Kelvin) + " °C"); damp = SlideOf(L("humidity"), 0, 100, 0, x => N(x) + " %"); }
            else { press = SlideOf(L("pressure"), .5, 2.5, 1, x => N(x * Nature.Sea / 1000) + " kPa"); warmth = SlideOf(L("temperature"), 200, 400, 288, Warm); }
            var r = new Random(3); for (int i = 0; i < 70; i++) { double a = r.NextDouble() * Math.PI * 2, s = Math.Sqrt(-Math.Log(1 - r.NextDouble() * .98)); dots.Add((r.NextDouble(), r.NextDouble(), Math.Cos(a) * s, Math.Sin(a) * s)); }
        }

        protected override void Change()
        {
            switch (law)
            {
                case Law.Boyle: (v, t) = (room.Value, 288); p = 1 / v; break;
                case Law.Lid: t = warmth.Value; (p, v) = Chosen == 0 ? (1.0, t / 288) : (t / 288, 1.0); break;
                // Slowly the warmth has time to leave. Quickly it stays in, and air then follows pressure × room to the power of 1.4.
                case Law.Fast: v = room.Value; t = Chosen == 0 ? 288 : 288 * Math.Pow(v, -.4); p = t / 288 / v; break;
                default: (p, t) = (press.Value, warmth.Value); v = t / 288 / p; break;
            }
        }

        protected override void Still(Brush b)
        {
            // the cylinder
            b.Rect(Ink.Hole, Left, 14, Width, Deep - 14); b.Rect(Ink.Mix(Ink.Blue, Ink.Red, (t - 200) / 300).With(.13), Left, Lid, Width, Deep - Lid);
            b.Line(Ink.Stone, 5, Left - 3, 12, Left - 3, Deep + 3, Left + Width + 3, Deep + 3, Left + Width + 3, 12);
            b.Rect(Ink.Pale, Left, Lid - 9, Width, 9); b.Line(Ink.Black.With(.35), 1, Left, Lid, Left + Width, Lid);
            double mid = Left + Width / 2;
            if (law == Law.Lid && Chosen == 1) foreach (int s in new[] { -1, 1 }) b.Fill(Ink.Stone, mid + s * (Width / 2), Lid - 17, mid + s * (Width / 2 - 15), Lid - 17, mid + s * (Width / 2 - 15), Lid - 9, mid + s * (Width / 2), Lid - 9);
            else { double push = Math.Min(Lid - 14, 8 + 13 * p); if (push > 6) for (int i = -1; i <= 1; i++) b.Arrow(Ink.Gold, 3.5, mid + i * 46, Lid - 11 - push, mid + i * 46, Lid - 11); }
            if (law == Law.Boyle) Curve(b); else Bars(b);
        }

        /// <summary>Pressure over room: the curve of Boyle's law, and where the gas is on it.</summary>
        void Curve(Brush b)
        {
            const double x0 = 290, y0 = 142, w = 180, h = 122; double X(double q) => x0 + q / 2.1 * w; double Y(double q) => y0 - q / 4.2 * h;
            b.Line(Ink.Dim, 1.2, x0, y0 - h - 4, x0, y0, x0 + w, y0); b.Say(L("pressure"), x0 - 4, 14, 12, Ink.Dim); b.Say(L("room"), x0 + w, y0 + 15, 12, Ink.Dim, 1);
            var line = new List<double>(); for (double q = .24; q <= 2.06; q += .02) { line.Add(X(q)); line.Add(Y(1 / q)); } b.Line(Ink.Blue, 2.2, line.ToArray());
            b.Rect(Ink.Gold.With(.16), x0, Y(p), X(v) - x0, y0 - Y(p)); b.Dash(Ink.Gold.With(.6), 1, 3, x0, Y(p), X(v), Y(p), X(v), y0); b.Dot(Ink.Gold, X(v), Y(p), 5);
            b.Say(N(p * 100) + " kPa × " + N(v, 2) + " m³ = " + N(p * v * 100), x0 + w / 2 - 6, y0 + 36, 14, Ink.Gold, .5, true);
        }

        void Bars(Brush b)
        {
            bool density = law == Law.Density; double rho = p * Nature.Sea / (Nature.R * t); if (law == Law.Damp) { Damp(b, rho); return; }
            var all = new List<(string Name, double Part, string Says, double[] K)> { (L("temperature"), t / 288, N(t) + " K", Ink.Red), (L("room"), v, N(v, 2) + " m³", Ink.Blue), (L("pressure"), p, N(p * Nature.Sea / 1000) + " kPa", Ink.Gold) };
            if (density) all.Add((L("density"), rho / Nature.Density(288 - Nature.Kelvin), N(rho, 2), Ink.Green));
            double most = density ? 2.9 : 2.2, x0 = 262, step = density ? 56 : 74, bw = 26, foot = 152, tall = 112;
            b.Dash(Ink.Dim, 1, 3, x0 - 4, foot - tall / most, x0 + step * all.Count - 14, foot - tall / most); b.Line(Ink.Dim, 1.2, x0 - 4, foot, x0 + step * all.Count - 14, foot);
            for (int i = 0; i < all.Count; i++) { var (name, part, says, k) = all[i]; double x = x0 + i * step + step / 2 - 9, h = tall * Math.Min(part, most) / most; b.Rect(k.With(.85), x - bw / 2, foot - h, bw, h); b.Tag(says, x, foot - h - 6, 12.5, k); b.Say(name, x, foot + 15, density ? 11 : 12, Ink.Text, .5); }
            b.Say(density ? L("density-is") : L("start-line"), x0 + step * all.Count / 2 - 9, foot + 35, 12, Ink.Dim, .5);
        }

        /// <summary>The density of damp air: a part of its molecules is water, and these are lighter (page 4.4).</summary>
        void Damp(Brush b, double dry)
        {
            double celsius = t - Nature.Kelvin, vapour = damp.Value / 100 * 611.2 * Math.Exp(17.67 * celsius / (celsius + 243.5)), rho = (p * Nature.Sea - .378 * vapour) / (Nature.R * t); const double x0 = 268, x1 = 470, y = 74; double X(double r) => x0 + (r - 1.0) / .5 * (x1 - x0);
            b.Say(L("density"), (x0 + x1) / 2, 24, 13, null, .5); b.Say(N(rho, 3) + " kg/m³", (x0 + x1) / 2, 46, 18, Ink.Green, .5, true); b.Rect(Ink.Hole, x0, y - 8, x1 - x0, 16); b.Rect(Ink.Green.With(.8), x0, y - 8, Math.Clamp(X(rho), x0, x1) - x0, 16); for (double r = 1; r <= 1.51; r += .1) { b.Line(Ink.Dim, 1, X(r), y + 8, X(r), y + 13); b.Say(N(r, 1), X(r), y + 25, 11, Ink.Dim, .5); }
            b.Line(Ink.Gold, 1.6, X(1.225), y - 12, X(1.225), y + 8); b.Say(L("standard"), X(1.225), y + 42, 11, Ink.Gold, .5); b.Say(L("vapour-is"), x0, 150, 12.5); b.Say(N(100 * vapour / (p * Nature.Sea), 1) + " %", x1, 150, 14, Ink.Blue, 1, true); b.Say(L("damp-takes"), x0, 172, 12.5); b.Say(N(100 * (1 - rho / dry), 1) + " %", x1, 172, 14, Ink.Blue, 1, true); wet = vapour / (p * Nature.Sea);
        }
        double wet;

        public override void Step(double dt)
        {
            // Warmer bits are faster, by the root of the temperature. The box is as high as there is room.
            double fast = 62 * Math.Sqrt(t / 288) * dt, high = Deep - Lid;
            for (int i = 0; i < dots.Count; i++)
            {
                var (x, y, vx, vy) = dots[i]; x += vx * fast / Width; y += vy * fast / high; if (x < 0 || x > 1) { vx = -vx; x = Math.Clamp(x < 0 ? -x : 2 - x, 0, 1); } if (y < 0 || y > 1) { vy = -vy; y = Math.Clamp(y < 0 ? -y : 2 - y, 0, 1); } dots[i] = (x, y, vx, vy);
            }
        }
        public override void Moving(Stage s) { double high = Deep - Lid; var k = Ink.Mix(Ink.Blue, Ink.Red, (t - 200) / 300); int water = (int)Math.Round(wet * dots.Count * 3), i = 0; foreach (var d in dots) s.Dot(i++ < water ? Ink.White : k, Left + 4 + d.X * (Width - 8), Lid + 4 + d.Y * Math.Max(1, high - 8), 3); }
    }
}
