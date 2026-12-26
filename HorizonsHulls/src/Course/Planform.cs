using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// How lift is spread along a wing, by Prandtl's lifting line: the wing sheds whirls all along its span, and at every place they turn the air a little downwards.
    /// It is right for straight wings. For a swept one it is bent afterwards by what is measured, and the picture says so.
    /// </summary>
    sealed class LiftingLine
    {
        public const int Places = 40; public readonly double[] Side = new double[Places], Chord = new double[Places], PerDegree = new double[Places], PerTwist = new double[Places];
        /// <summary>The chord at a place, 0 in the middle and 1 at the tip. Span and area are those of the course's aeroplane.</summary>
        public LiftingLine(System.Func<double, double> chord)
        {
            const double span = Nature.Span, around = 2 * Math.PI; var m = new double[Places, Places + 2];
            for (int i = 0; i < Places; i++)
            {
                double t = (i + .5) / Places * Math.PI / 2, y = Math.Cos(t); Side[i] = y; Chord[i] = chord(y); double u = Chord[i] * around / (4 * span);
                for (int n = 0; n < Places; n++) { int k = 2 * n + 1; m[i, n] = Math.Sin(k * t) * (u * k + Math.Sin(t)); } m[i, Places] = u * Math.Sin(t) * Math.PI / 180; m[i, Places + 1] = -u * Math.Sin(t) * y * Math.PI / 180;      // the twist takes more angle away the nearer the tip
            }
            for (int c = 0; c < Places; c++) { int best = c; for (int r = c + 1; r < Places; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[best, c])) best = r; for (int k = c; k < Places + 2; k++) (m[c, k], m[best, k]) = (m[best, k], m[c, k]); for (int r = 0; r < Places; r++) if (r != c) { double f = m[r, c] / m[c, c]; if (f != 0) for (int k = c; k < Places + 2; k++) m[r, k] -= f * m[c, k]; } }
            for (int i = 0; i < Places; i++) { double t = (i + .5) / Places * Math.PI / 2; for (int n = 0; n < Places; n++) { double s = Math.Sin((2 * n + 1) * t) * 4 * span / Chord[i]; PerDegree[i] += m[n, Places] / m[n, n] * s; PerTwist[i] += m[n, Places + 1] / m[n, n] * s; } }
        }
        public double At(int i, double degrees, double twist) => PerDegree[i] * (degrees - Nature.NoLiftAt) + PerTwist[i] * twist;
    }

    /// <summary>The wing from above: what aspect ratio does to it (page 8.1), and which part of it stalls first (page 8.3).</summary>
    sealed class Planform : Picture
    {
        bool stall; Slider ratio, angle, twist; LiftingLine line; double span, chord, sweep, starts, where, last; const double Bears = 1.6; const double Cx = 174;
        public static Picture For(Dictionary<string, string> set) => set.TryGetValue("slider", out var s) && s == "aspect ratio" ? new Planform() : s == "angle,washout" ? new Planform { stall = true } : null;

        protected override void Begin()
        {
            Moves = false; if (!stall) { High = 206; ratio = Slide(L("aspect"), 4, 25, 6.25, x => N(x, 2)); return; }
            High = 276; Choices = new[] { L("rectangle"), L("ellipse"), L("tapered"), L("swept") }; angle = SlideOf(L("angle"), 6, 24, 16, x => N(x, 1) + "°"); twist = SlideOf(L("washout"), 0, 5, 0, x => N(x, 1) + "°");
        }

        protected override void Change()
        {
            if (!stall) { span = Math.Sqrt(ratio.Value * Nature.WingArea); chord = Nature.WingArea / span; return; }
            const double s = Nature.WingArea, b = Nature.Span; System.Func<double, double> c = Chosen switch { 0 => _ => s / b, 1 => y => 4 * s / (Math.PI * b) * Math.Sqrt(Math.Max(0, 1 - y * y)), 2 => y => 2 * s / b / 1.3 * (1 - .7 * y), _ => y => 2 * s / b / 1.5 * (1 - .5 * y) };
            sweep = Chosen == 3 ? 27 : 0; line = new LiftingLine(c); starts = 99; last = 0; for (int i = 0; i < LiftingLine.Places; i++) { double a = (Bears - Here(i, 0)) / (Here(i, 1) - Here(i, 0)); if (a > 0 && a < starts) (starts, where) = (a, line.Side[i]); if (line.Side[i] < .95) last = Math.Max(last, a); }
        }
        /// <summary>The lift coefficient at a place. Sweep brings load outwards: a rule from measurements, not worked out.</summary>
        double Here(int i, double a) => line.At(i, a, twist.Value) * (sweep > 0 ? .72 + .46 * line.Side[i] : 1);

        protected override void Still(Brush b)
        {
            if (stall) { Stalling(b); return; }
            b.Rect(Ink.Hole, 10, 10, 330, 186); const double per = 15; double half = span / 2 * per, root = chord * 1.18 * per, tip = chord * .82 * per, y = 84;
            b.Shape(Ink.Wood, Ink.Pale, 1.4, Cx - 5, 34, Cx + 5, 34, Cx + 9, 60, Cx + 8, 110, Cx + 3, 168, Cx - 3, 168, Cx - 8, 110, Cx - 9, 60); b.Shape(Ink.Pale, Ink.Hole, 1, Cx - 26, 156, Cx + 26, 156, Cx + 24, 168, Cx - 24, 168);
            b.Shape(Ink.Pale, Ink.Hole, 1, Cx, y - root * .4, Cx + half, y - tip * .4, Cx + half, y + tip * .6, Cx, y + root * .6, Cx - half, y + tip * .6, Cx - half, y - tip * .4);
            Between(b, Cx - half, 132, Cx + half, 132, N(span, 1) + " m", Ink.Gold, true); double m = Cx + half / 2, c = chord * per; b.Line(Ink.Blue, 2, m, y - c * .4, m, y + c * .6); b.Say(L("mean-chord") + " " + N(chord, 2) + " m", 16, 26, 12.5, Ink.Blue, 0, true);
            double q = Nature.Push(40), pull = Nature.Weight * Nature.Weight / (q * Math.PI * span * span * Nature.Even), bend = Nature.Weight * span / (3 * Math.PI), yy = 30; b.Tell(356, ref yy, L("span-square"), N(span * span) + " ÷ 16 = " + N(ratio.Value, 2), Ink.Gold); b.Tell(356, ref yy, L("area"), "16.0 m²"); b.Tell(356, ref yy, L("induced-at", 40), N(pull) + " N", Ink.Green); b.Tell(356, ref yy, L("bends-root"), N(bend / 1000, 1) + " kN m", Ink.Red);
        }
        internal static void Between(Brush b, double x1, double y1, double x2, double y2, string says, double[] k, bool ground = false)
        {
            double mx = (x1 + x2) / 2, my = (y1 + y2) / 2, dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy), ux = dx / len, uy = dy / len, gap = Math.Abs(ux) > .5 ? b.Wide(says, 12.5, true) / 2 + 5 : 10; if (gap * 2 + 12 > len) { b.Arrow(k, 1.6, x1 - 14 * ux, y1 - 14 * uy, x1, y1); b.Arrow(k, 1.6, x2 + 14 * ux, y2 + 14 * uy, x2, y2); b.Say(says, x2 + 20 * ux, y2 + 4.5, 12.5, k, 0, true); return; }
            b.Arrow(k, 1.6, mx - gap * ux, my - gap * uy, x1, y1); b.Arrow(k, 1.6, mx + gap * ux, my + gap * uy, x2, y2); if (ground) b.Tag(says, mx, my + 4.5, 12.5, k); else b.Say(says, mx, my + 4.5, 12.5, k, .5, true);
        }

        void Stalling(Brush b)
        {
            const double per = 32, y = 36, foot = 242, up = 42; b.Rect(Ink.Hole, 10, 10, 330, 256); double slant = Math.Tan(sweep * Math.PI / 180); int n = LiftingLine.Places;
            (double X, double Y) P(double side, double back, double c) => (Cx + side * Nature.Span / 2 * per, y + (Math.Abs(side) * Nature.Span / 2 * slant + back * c - (sweep > 0 ? 0 : .25 * c) + (sweep > 0 ? 0 : .5)) * per); double Chord(double t) => Chosen switch { 0 => 1.6, 1 => 2.037 * Math.Sqrt(Math.Max(0, 1 - t * t)), 2 => 3.2 / 1.3 * (1 - .7 * t), _ => 3.2 / 1.5 * (1 - .5 * t) };
            var edge = new List<double>(); for (double s = -1; s <= 1.001; s += .02) { var p = P(s, 0, Chord(Math.Abs(s))); edge.Add(p.X); edge.Add(p.Y); } for (double s = 1; s >= -1.001; s -= .02) { var p = P(s, 1, Chord(Math.Abs(s))); edge.Add(p.X); edge.Add(p.Y); } b.Shape(Ink.Pale, Ink.Hole, 1, edge.ToArray());
            // The part that is asked for more than the aerofoil can bear. It begins at the back edge and grows forwards.
            double lost = 0; foreach (int side in new[] { -1, 1 })
            {
                var front = new List<double>(); var back = new List<double>(); void Close() { if (front.Count > 2) { for (int k = back.Count - 2; k >= 0; k -= 2) { front.Add(back[k]); front.Add(back[k + 1]); } b.Fill(Ink.Red, front.ToArray()); } front.Clear(); back.Clear(); }
                for (int i = 0; i < n; i++)
                {
                    double much = Here(i, angle.Value) - Bears; if (much <= 0) { Close(); continue; } double t0 = i == 0 ? 1 : (line.Side[i] + line.Side[i - 1]) / 2, t1 = i == n - 1 ? 0 : (line.Side[i] + line.Side[i + 1]) / 2; lost += (t0 - t1) / 2;
                    foreach (double t in new[] { t0, t1 }) { var p = P(side * t, Math.Max(.1, .7 - much * 3), Chord(t)); var q = P(side * t, 1, Chord(t)); front.Add(p.X); front.Add(p.Y); back.Add(q.X); back.Add(q.Y); }
                } Close();
            }
            foreach (int side in new[] { -1, 1 }) { var a0 = P(side * .62, .76, Chord(.62)); var a1 = P(side * .95, .76, Chord(.95)); var a2 = P(side * .95, 1, Chord(.95)); var a3 = P(side * .62, 1, Chord(.62)); b.Line(Ink.Hole, 1.6, a3.X, a3.Y, a0.X, a0.Y, a1.X, a1.Y, a2.X, a2.Y); }
            b.Shape(Ink.Wood, Ink.Pale, 1.4, Cx - 9, 22, Cx, 14, Cx + 9, 22, Cx + 12, 60, Cx + 9, 146, Cx - 9, 146, Cx - 12, 60);
            // the lift coefficient along the span
            double X(double side) => Cx + side * Nature.Span / 2 * per; b.Line(Ink.Dim, 1.2, 14, foot, 336, foot); b.Dash(Ink.Red, 1.4, 4, 14, foot - Bears * up, 336, foot - Bears * up); b.Say(L("can-bear"), 336, foot - Bears * up - 5, 11, Ink.Red, 1);
            var curve = new List<double>(); void Add(double x, double v) { curve.Add(x); curve.Add(foot - Math.Clamp(v, 0, 2.05) * up); } Add(X(-1), Chosen == 0 || Chosen > 1 ? 0 : Here(0, angle.Value)); for (int i = 0; i < n; i++) Add(X(-line.Side[i]), Here(i, angle.Value)); for (int i = n - 1; i >= 0; i--) Add(X(line.Side[i]), Here(i, angle.Value)); Add(X(1), Chosen == 0 || Chosen > 1 ? 0 : Here(0, angle.Value)); b.Line(Ink.Gold, 2.2, curve.ToArray()); b.Say(L("cl-along"), 14, foot + 16, 11, Ink.Dim); if (sweep > 0) b.Say(L("sweep-rule"), 336, foot + 16, 11, Ink.Dim, 1);
            double yy = 30; bool now = angle.Value >= starts; b.Tell(356, ref yy, L("stalled-now"), L("of-span", N(100 * lost)), lost > 0 ? Ink.Red : Ink.Green); b.Tell(356, ref yy, L("stall-from"), N(starts, 1) + "°", now ? Ink.Red : Ink.Text); b.Tell(356, ref yy, L("stall-where"), last - starts < .8 ? L("everywhere") : where < .3 ? L("at-root") : where > .85 ? L("at-tip") : L("way-out", N(where * 100)), Ink.Text); b.Tell(356, ref yy, L("aileron-is"), Dead() ? L("aileron-dead") : L("aileron-alive"), Dead() ? Ink.Red : Ink.Green);
        }
        bool Dead() { int lost = 0, all = 0; for (int i = 0; i < LiftingLine.Places; i++) if (line.Side[i] is > .62 and < .95) { all++; if (Here(i, angle.Value) > Bears) lost++; } return lost * 2 > all; }
    }
}
