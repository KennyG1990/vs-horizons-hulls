using System;
using System.Collections.Generic;
using System.Numerics;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// Air past a wing, worked out and not drawn by eye. A circle is turned into the outline of a wing by Joukowski's formula, and with it the known flow round the circle into the flow round the wing.
    /// That is exact for air without friction, and close to the truth until the stall. The dots go along with it, so one sees that those above are past the wing first.
    /// Beyond the stall nobody can work it out here: the stream is then lifted off the upper side by a line, and the picture says that this part is drawn.
    /// </summary>
    sealed class Airflow
    {
        static readonly Complex Mid = new(-.092, .038); static readonly double Around = (1 - Mid).Magnitude, Bent = Math.Asin(Mid.Imaginary / Around);
        /// <summary>From the nose to the back edge, in the measure of this flow.</summary>
        public const double Chord = 4.02;
        readonly Complex turn; readonly double swirl; public readonly double Angle; readonly Complex ahead;

        public Airflow(double degrees) { Angle = degrees; double a = degrees * Math.PI / 180; turn = Complex.FromPolarCoordinates(1, -a); ahead = turn; swirl = 4 * Math.PI * Around * Math.Sin(a + Bent); }
        static Complex Out(Complex k) => k + 1 / k;
        static Complex In(Complex z) { var r = Complex.Sqrt(z * z / 4 - 1); Complex a = z / 2 + r, b = z / 2 - r; return (a - Mid).Magnitude > (b - Mid).Magnitude ? a : b; }
        /// <summary>How the image of a bit of air moves in the plane of the circle.</summary>
        Complex Move(Complex k) { var q = k - Mid; var w = ahead - Around * Around * Complex.Conjugate(ahead) / (q * q) + Complex.ImaginaryOne * swirl / (2 * Math.PI * q); double d = (1 - 1 / (k * k)).Magnitude; return Complex.Conjugate(w) / Math.Max(d * d, 1e-4); }
        /// <summary>The stream function: the same all along a streamline.</summary>
        double Line(Complex k) { var q = k - Mid; return (ahead * q + Around * Around * Complex.Conjugate(ahead) / q + Complex.ImaginaryOne * swirl / (2 * Math.PI) * Complex.Log(q)).Imaginary; }

        /// <summary>The outline, seen with the air coming level from the left.</summary>
        public (double X, double Y)[] Outline() { var o = new (double, double)[90]; for (int i = 0; i < o.Length; i++) { var z = Out(Mid + Around * Complex.FromPolarCoordinates(1, -Bent + i * 2 * Math.PI / o.Length)) * turn; o[i] = (z.Real, z.Imaginary); } return o; }
        /// <summary>The same outline with the pressure on it, compared with the push of the free stream: 1 where the air comes to rest, below nothing where it is faster than far ahead.</summary>
        public (double X, double Y, double Push)[] Skin(int n)
        {
            var o = new (double, double, double)[n]; for (int i = 0; i < n; i++) { var q = Around * Complex.FromPolarCoordinates(1, -Bent + (i + .5) * 2 * Math.PI / n); var k = Mid + q; var w = (ahead - Around * Around * Complex.Conjugate(ahead) / (q * q) + Complex.ImaginaryOne * swirl / (2 * Math.PI * q)) / (1 - 1 / (k * k)); var z = Out(k) * turn; o[i] = (z.Real, z.Imaginary, 1 - w.Magnitude * w.Magnitude); } return o;
        }
        public (double X, double Y) Edge { get { var z = Out(1) * turn; return (z.Real, z.Imaginary); } }

        /// <summary>How high, far in front, the air comes that divides at the nose.</summary>
        public double Divide(double from)
        {
            double wall = Line(Mid + Around * Complex.FromPolarCoordinates(1, -Bent)), lo = -3, hi = 3;
            for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Line(In(new Complex(from, m) / turn)) < wall) lo = m; else hi = m; } return (lo + hi) / 2;
        }

        /// <summary>The way of a bit of air that starts at this place, at equal times.</summary>
        public (double X, double Y)[] Path(double x, double y, double time, int points)
        {
            var way = new (double, double)[points + 1]; var k = In(new Complex(x, y) / turn); const int fine = 12; double h = time / points / fine;
            for (int i = 0; i <= points; i++)
            {
                var z = Out(k) * turn; way[i] = (z.Real, z.Imaginary);
                for (int n = 0; n < fine; n++) { var a = Move(k); var b = Move(k + a * (h / 2)); var c = Move(k + b * (h / 2)); var d = Move(k + c * h); k += (a + 2 * b + 2 * c + d) * (h / 6); var q = k - Mid; if (q.Magnitude < Around * 1.0005) k = Mid + q / q.Magnitude * (Around * 1.0005); }
            }
            return way;
        }
    }

    sealed class Wing : Picture
    {
        public static Picture For(Dictionary<string, string> set) { set.TryGetValue("shape", out var shape); set.TryGetValue("race", out var race); set.TryGetValue("curve", out var curve); set.TryGetValue("switch", out var choice); if (set.TryGetValue("view", out var view)) return view == "behind" ? Wake.For(set) : null; if (shape == null && choice != null) return Bodies.For(set); if (choice == "clean,flap,slat,both") return new HighLift(); if (shape == "wing with aileron") return new Flutter(); if (shape == "source") return new Rings(); if (shape == "pitot tube") return new Pitot(); if (shape == "board") return new SlowLayer(); if (shape == "ball") return set.ContainsKey("lines") ? new BallFlow() : new Reynolds(); if (set.ContainsKey("close")) return new Separation(); if (set.ContainsKey("labels")) return new FoilParts(); if (set.ContainsKey("arrows")) return new PressureArrows(); return shape == "wing" && choice == null && (race == "yes" || curve == "lift") ? new Wing { race = race == "yes" } : null; }

        bool race; Slider angle; Airflow air; double wide, cx, cy, scale; readonly List<((double X, double Y)[] Way, bool Above, bool Close)> lanes = new(); const int Points = 60; double clock, lifted; const double Whole = 9.4, Waves = 5;
        (double X, double Y)[] outline; double breaks;                                          // where the stream leaves the upper side, in parts of the chord from the nose. 1: at the back edge

        protected override void Begin() { High = race ? 226 : 206; wide = race ? Wide - 20 : 270; scale = race ? 74 : 44; cx = race ? 224 : 134; cy = race ? 112 : 104; angle = Slide(L("angle"), -4, 14, 6, x => N(x, 1) + "°"); }

        protected override void Change()
        {
            air = new Airflow(angle.Value); outline = air.Outline(); lanes.Clear(); double from = -cx / scale + .1, zero = air.Divide(from), gap = race ? .2 : .3, most = race ? 1.3 : 2.1;
            // The stream begins to leave the wing at the back edge after ten degrees, and at 22 nearly at the nose.
            double past = race ? 0 : Math.Clamp((angle.Value - 10) / 12, 0, 1); breaks = 1 - .88 * Math.Pow(past, .8); lifted = past;
            for (double off = race ? .06 : .09; off < most; off += gap) foreach (int side in new[] { 1, -1 }) { var way = air.Path(from, zero + side * off, Whole, Points); if (side > 0 && past > 0) Lift(way, off); lanes.Add((way, side > 0, off < .1)); }
        }

        /// <summary>Beyond the stall: from where it leaves, the stream goes straight on, and what is above goes with it.</summary>
        void Lift((double X, double Y)[] way, double off)
        {
            var (ex, ey) = air.Edge; double a = -angle.Value * Math.PI / 180, nx = ex - Airflow.Chord * Math.Cos(a), ny = ey - Airflow.Chord * Math.Sin(a), bx = nx + (ex - nx) * breaks, by = ny + (ey - ny) * breaks + .28 * Math.Sin(Math.PI * Math.Min(1, breaks + .12));
            for (int i = 0; i < way.Length; i++) { double x = way[i].X, behind = x - bx; if (behind <= 0) continue; double ground = x < ex ? ny + (ey - ny) * (x - nx) / (ex - nx) : ey - .12 * (x - ex), edge = by - .05 * behind + off, up = Math.Max(0, edge - way[i].Y), soft = 1 - Math.Exp(-behind * behind * 6); way[i].Y += up * soft * Math.Exp(-off * .5); }
        }
        /// <summary>How long the large dots take from the nose to the back edge, if air that meets no wing takes 1.</summary>
        double Past(bool above)
        {
            var way = lanes.Find(l => l.Close && l.Above == above).Way; double edge = air.Edge.X, nose = double.MaxValue; foreach (var p in outline) nose = Math.Min(nose, p.X); double When(double x) { for (int i = 1; i < way.Length; i++) if (way[i].X >= x) return i - (way[i].X - x) / (way[i].X - way[i - 1].X); return way.Length; }
            return (When(edge) - When(nose)) * Whole / Points / (edge - nose);
        }
        (double X, double Y) On((double X, double Y) p) => (cx + p.X * scale, cy - p.Y * scale);

        protected override void Still(Brush b)
        {
            double x0 = 10, y0 = 10, h = High - (race ? 42 : 20); b.Rect(Ink.Hole, x0, y0, wide, h);
            b.Clip(x0, y0, wide, h, () => { foreach (var (way, _, _) in lanes) { var l = new List<double>(); foreach (var p in way) { var q = On(p); l.Add(q.X); l.Add(q.Y); } b.Line(Ink.Hair, 1, l.ToArray()); } });
            var o = new List<double>(); foreach (var p in outline) { var q = On(p); o.Add(q.X); o.Add(q.Y); } b.Shape(Ink.Wood, Ink.Pale, 2, o.ToArray());
            if (race) { b.Say(L("race"), 14, High - 14, 12.5); b.Say(L("race-above", N(Past(true), 2)), 380, High - 14, 13.5, Ink.Blue, 1, true); b.Say(L("race-below", N(Past(false), 2)), Wide - 14, High - 14, 13.5, Ink.Gold, 1, true); b.Say(L("no-friction"), Wide - 14, 24, 11, Ink.Dim, 1); return; }
            if (lifted > .02) b.Say(L("drawn"), x0 + wide - 6, y0 + 14, 11, Ink.Dim, 1);
            double c = Nature.Lift(angle.Value); var at = On((-.45, .1)); b.Arrow(c >= 0 ? Ink.Green : Ink.Red, 5, at.X, at.Y, at.X, at.Y - c * 46); if (Math.Abs(c) > .25) b.Say(L("lift"), at.X + 9, at.Y - c * 46 + (c > 0 ? 8 : 12), 12.5, c >= 0 ? Ink.Green : Ink.Red);
            Curve(b, c);
        }

        /// <summary>The lift curve of the course's aeroplane, with a dot for the wing beside it.</summary>
        void Curve(Brush b, double c)
        {
            const double x0 = 312, w = 168, y0 = 140, up = 68; double X(double a) => x0 + (a + 6) / 28 * w; double Y(double k) => y0 - k * up;
            b.Rect(Ink.White.With(.04), X(Nature.StallsAt), Y(1.62), X(22) - X(Nature.StallsAt), Y(-.42) - Y(1.62)); b.Say(L("stalled"), X(22), Y(-.42) - 6, 11, Ink.Dim, 1);
            b.Line(Ink.Dim, 1.2, X(0), Y(1.62), X(0), Y(-.42)); b.Line(Ink.Dim, 1.2, x0, y0, x0 + w, y0); foreach (int a in new[] { 5, 10, 15, 20 }) { b.Line(Ink.Dim, 1, X(a), y0 - 2, X(a), y0 + 2); b.Say(a + "°", X(a), y0 + 14, 10.5, Ink.Dim, .5); } foreach (double k in new[] { .5, 1, 1.5 }) { b.Line(Ink.Hair, 1, X(0), Y(k), x0 + w, Y(k)); b.Say(N(k, 1), X(0) - 5, Y(k) + 4, 10.5, Ink.Dim, 1); }
            var line = new List<double>(); for (double a = -6; a <= Nature.StallsAt + .01; a += .25) { line.Add(X(a)); line.Add(Y(Nature.Lift(a))); } b.Line(Ink.Blue, 2.4, line.ToArray()); line.Clear(); for (double a = Nature.StallsAt; a <= 22.01; a += .25) { line.Add(X(a)); line.Add(Y(Nature.Lift(a))); } b.Dash(Ink.Blue, 2.4, 3, line.ToArray()); b.Say(L("dashed-typical"), x0 + w, 186, 11, Ink.Dim, 1);
            b.Dot(Ink.Gold, X(angle.Value), Y(c), 5.5); b.Say(L("lift-number") + " " + N(c, 2), x0 + w, 20, 13.5, Ink.Gold, 1, true);
        }

        public override void Step(double dt) => clock = (clock + dt * (race ? .95 : 1.25)) % Whole;
        public override void Moving(Stage s)
        {
            double top = 14, low = High - (race ? 40 : 14), end = 10 + wide - 4;
            foreach (var (way, above, close) in lanes)
                for (int i = 0; i < Waves; i++)
                {
                    double t = (clock / Whole + i / Waves) % 1 * Points; int n = Math.Min(Points - 1, (int)t); double f = t - n; var p = On((way[n].X + (way[n + 1].X - way[n].X) * f, way[n].Y + (way[n + 1].Y - way[n].Y) * f)); if (p.X > end || p.X < 13 || p.Y < top || p.Y > low) continue;
                    s.Dot(above ? Ink.Blue : Ink.Gold, p.X, p.Y, race ? close ? 4.6 : 2.6 : 2.2);
                }
            if (lifted > .02) Swirls(s, end);
        }

        /// <summary>Drawn, not worked out: whirls that roll off behind the place where the stream leaves.</summary>
        void Swirls(Stage s, double end)
        {
            var (ex, ey) = air.Edge; double a = -angle.Value * Math.PI / 180, nx = ex - Airflow.Chord * Math.Cos(a), ny = ey - Airflow.Chord * Math.Sin(a);
            for (int i = 0; i < 7; i++)
            {
                double t = (clock / Whole * 3 + i / 7.0) % 1, far = t * (1 - breaks + 1.1), x = nx + (ex - nx) * (breaks + far), over = (breaks + far) < 1 ? ny + (ey - ny) * (breaks + far) : ey, top = ny + (ey - ny) * breaks + .22, y = (over + top) / 2 - .06, big = Math.Clamp((top - over) * .46, .05, .5) * scale; var p = On((x, y + .1 * lifted));
                if (p.X + big > end || lifted < .1) continue; double show = Math.Min(1, Math.Min(t * 5, (1 - t) * 3)) * .8;
                s.Put("swirl", 72, 72, b => { foreach (double turn in new[] { 0, Math.PI }) { var l = new List<double>(); for (double q = .5; q < 5.4; q += .2) { double far = 6 * q; l.Add(far * Math.Cos(q + turn)); l.Add(far * Math.Sin(q + turn)); } b.Line(Ink.White, 3, l.ToArray()); } }, p.X, p.Y, clock * 230 + i * 70, Ink.Text.With(show * .75), big / 34, big / 34);
            }
        }
    }
}
