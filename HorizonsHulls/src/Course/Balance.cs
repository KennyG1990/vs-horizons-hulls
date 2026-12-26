using System;
using System.Collections.Generic;
using System.Linq;

namespace HorizonsHulls.Course
{
    /// <summary>The aeroplane of the course from the side and to scale, measured in metres behind its nose as in chapter 11. Wheels at 0.50 and 2.70, the wing's chord from 1.80 to 3.40, the tail 5 metres behind the usual centre of gravity.</summary>
    static class ToScale
    {
        public const double Front = 1.8, Chord = 1.6, NeutralAt = .42, Usual = 2.254, TailAt = Usual + 5, Mid = 3.7;
        /// <summary>Drawn with the nose on the left. The place at Mid metres, on the thrust line, is at 0, 0.</summary>
        public static void Draw(Brush b, double per)
        {
            double[] P(params double[] p) { var o = new double[p.Length]; for (int i = 0; i < p.Length; i += 2) (o[i], o[i + 1]) = ((p[i] - Mid) * per, p[i + 1] * per); return o; }
            b.Shape(Ink.Pale, Ink.Hole, 1, P(6.5, -.2, 7.05, -1.15, 7.55, -1.15, 7.6, -.05)); b.Line(Ink.Stone, 2, P(.62, .4, .5, .78)); b.Line(Ink.Stone, 2, P(2.5, .4, 2.7, .78)); b.Dot(Ink.Stone, (.5 - Mid) * per, .78 * per, .14 * per); b.Dot(Ink.Stone, (2.7 - Mid) * per, .78 * per, .16 * per);
            b.Shape(Ink.Wood, Ink.Pale, 1.4, P(.08, 0, .3, -.32, 1.25, -.42, 1.75, -.9, 3.0, -.92, 3.9, -.42, 6.7, -.2, 7.6, -.14, 7.6, .04, 3.8, .46, 1.1, .5, .3, .28)); b.Shape(Ink.Blue.With(.4), Ink.Pale, 1, P(1.4, -.44, 1.82, -.8, 2.45, -.82, 2.45, -.44)); b.Line(Ink.Stone, 2.4, P(0, -.75, 0, .72));
            b.Shape(Ink.Pale, Ink.Hole, 1, P(Front, .06, Front + .25, -.07, Front + .7, -.06, Front + Chord, .1, Front + .4, .15)); b.Shape(Ink.Pale, Ink.Hole, 1, P(6.85, -.12, 7.0, -.17, 7.7, -.09, 7.0, -.06));
        }
        public static void Show(Stage s, double per, double x, double y, double turn = 0) => s.Put("whole" + per, 8.2 * per, 2.6 * per, b => Draw(b, per), x, y, turn);
    }

    /// <summary>A gust lifts the nose (page 10.2). The extra lift of wing and tail acts at the neutral point. If the weight lies ahead of it, that turns the nose back, and if it lies behind, further up.</summary>
    sealed class Gust : Picture
    {
        const double V = 40, Per = 40, X0 = 24, Y = 82, Lasts = 6; Slider place; double angle, rate, time, lost, stiff; readonly Trail trail = new(10, 330, 186, 24, Lasts);
        protected override void Begin() { High = 224; Choices = new[] { L("gust") }; Hits = true; place = Slide(L("cg-place"), .15, .55, .28, x => L("of-chord", N(x, 2))); }
        double Margin => ToScale.NeutralAt - place.Value;
        protected override void Change() { stiff = Nature.Push(V) * Nature.WingArea * ToScale.Chord * Nature.Slope * 180 / Math.PI / 1800; Hit(0); }
        protected override void Hit(int i) { (angle, rate, time, lost) = (4, 0, 0, 0); trail.Clear(); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 330, 142); Trail.Ground(b, 10, 330, 186, 24); b.Say(L("nose-up"), 16, 170, 11, Ink.Dim); double y = 30; b.Tell(356, ref y, L("neutral-at"), L("of-chord", "0.42")); b.Tell(356, ref y, L("static-margin"), N(Margin * 100) + " %", Margin > .005 ? Ink.Green : Margin < -.005 ? Ink.Red : Ink.Text); b.Say(L(Margin > .005 ? "stable" : Margin < -.005 ? "unstable" : "neutral"), 356, y + 2, 15, Margin > .005 ? Ink.Green : Margin < -.005 ? Ink.Red : Ink.Text, 0, true);
        }
        public override void Step(double dt) { if (lost > 0) { lost += dt; if (lost > 2) Hit(0); return; } for (int i = 0; i < 4; i++) { double h = dt / 4; rate += (-stiff * Margin * angle - 2.9 * rate) * h; angle += rate * h; } time += dt; trail.Add(time, angle, 12); if (Math.Abs(angle) > 16) lost = .01; if (time > Lasts + .5) Hit(0); }
        public override void Moving(Stage s)
        {
            double cg = ToScale.Front + place.Value * ToScale.Chord, np = ToScale.Front + ToScale.NeutralAt * ToScale.Chord, cx = X0 + cg * Per, a = angle * Math.PI / 180, c = Math.Cos(a), n = Math.Sin(a); (double, double) At(double x) => (cx + (x - cg) * Per * c, Y + (x - cg) * Per * n); var (mx, my) = At(ToScale.Mid); ToScale.Show(s, Per, mx, my, angle); trail.Show(s, Ink.Gold);
            var (ox, oy) = At(np); s.Line(Ink.Green, 1.6, ox, oy - 7, ox, oy + 7); double up = angle * 5.5; s.Arrow(Ink.Green, 5, ox, oy, ox, oy - up); if (Math.Abs(up) > 14) s.Say(L("extra-lift"), ox + 9, oy - up + (up > 0 ? 8 : 0), 12.5, Ink.Green, 0, true); s.Arrow(Ink.Blue, 5, cx, Y, cx, Y + 52); s.Say(L("weight"), cx - 9, Y + 54, 12.5, Ink.Blue, 1, true); s.Dot(Ink.Blue, cx, Y, 4.5); if (lost > 0) s.Say(L("out-of-hand"), 334, 30, 13, Ink.Red, 1, true);
        }
    }

    /// <summary>What the tail has to do in steady flight at 40 metres a second (page 11.4), from the balance of moments about the centre of gravity.</summary>
    sealed class TailForce : Picture
    {
        const double Per = 40, X0 = 24, Y = 96, Own = -155; Slider place;                          // Own: the wing's own nose-down moment, in kilogram-metres, as large as the example on page 10.2 needs it
        internal static (double Wing, double Tail, double At) Balance(double cg) { double arm = ToScale.TailAt - cg, ahead = cg - 2.2, tail = (1000 * ahead + Own) / (arm + ahead), wing = 1000 - tail; return (wing, tail, 2.2 - Own / wing); }
        protected override void Begin() { (High, Moves) = (196, false); place = Slide(L("cg"), 2.0, 2.5, 2.25, x => N(x, 2) + " m"); }
        protected override void Still(Brush b)
        {
            var (wing, tail, at) = Balance(place.Value); double X(double m) => X0 + m * Per; double margin = (ToScale.Front + ToScale.NeutralAt * ToScale.Chord - place.Value) / ToScale.Chord; b.Rect(Ink.Hole, 10, 10, 330, 176); b.At(X(ToScale.Mid), Y, 0, () => ToScale.Draw(b, Per));
            b.Rect(Ink.Green.With(.5), X(2.1), Y + 58, .25 * Per, 5); b.Line(Ink.Dim, 1, X(1.8), Y + 63, X(3.4), Y + 63); b.Say(L("allowed"), X(3.4) + 6, Y + 66, 11, Ink.Dim); bool good = place.Value is >= 2.0999 and <= 2.3501;
            b.Arrow(Ink.Green, 5, X(at), Y, X(at), Y - 66 * wing / 1000); b.Say(L("wing"), X(at) + 9, Y - 58, 12.5, Ink.Green, 0, true); b.Arrow(Ink.Blue, 5, X(place.Value), Y, X(place.Value), Y + 54); b.Say(L("weight"), X(place.Value) - 8, Y + 50, 12.5, Ink.Blue, 1, true); double t = tail * .66; b.Arrow(Ink.Gold, 5, X(ToScale.TailAt), Y - 4, X(ToScale.TailAt), Y - 4 - t); b.Say(L("tail"), X(ToScale.TailAt) - 9, Y - 4 - t + (t < 0 ? 0 : 8), 12.5, Ink.Gold, 1, true); b.Say(L("tail-longer"), 334, 180, 11, Ink.Dim, 1);
            double y = 30; b.Tell(356, ref y, L("tail"), N(Math.Abs(tail)) + " kg " + L(tail < 0 ? "downwards" : "upwards"), Ink.Gold); b.Tell(356, ref y, L("wing-carries"), N(wing) + " kg", Ink.Green); b.Tell(356, ref y, L("static-margin"), N(margin * 100) + " %", margin > .07 ? Ink.Text : Ink.Red); b.Say(good ? L("in-limits") : L(place.Value < 2.1 ? "too-far-ahead" : "too-far-back"), 356, y + 2, 14, good ? Ink.Green : Ink.Red, 0, true);
        }
    }

    /// <summary>Three scales under the wheels (page 11.5).</summary>
    sealed class Weighing : Picture
    {
        const double Per = 40, X0 = 24, Y = 78; Slider place;
        protected override void Begin() { (High, Moves) = (196, false); place = Slide(L("cg"), 1.8, 2.6, 2.1, x => N(x, 2) + " m"); }
        protected override void Still(Brush b)
        {
            double X(double m) => X0 + m * Per; double nose = 650 * (2.7 - place.Value) / 2.2, main = (650 - nose) / 2, foot = Y + .92 * Per; b.Rect(Ink.Hole, 10, 10, 330, 176); b.At(X(ToScale.Mid), Y, 0, () => ToScale.Draw(b, Per)); b.Line(Ink.Dim, 1.2, 10, foot + 12, 340, foot + 12);
            foreach (var (m, kg, n) in new[] { (.5, nose, ""), (2.7, main, "2 × ") }) { b.Box(Ink.Stone, X(m) - 22, foot, 44, 12, 3); b.Say(n + N(kg, 1) + " kg", X(m), foot + 28, 13, Ink.Gold, .5, true); Planform.Between(b, X(0), foot + (m < 1 ? 42 : 56), X(m), foot + (m < 1 ? 42 : 56), N(m, 2) + " m", Ink.Dim); }
            b.Dot(Ink.Blue, X(place.Value), Y, 5); b.Dash(Ink.Blue, 1.4, 3, X(place.Value), Y, X(place.Value), foot); double y = 30; b.Tell(356, ref y, L("all-together"), N(nose + 2 * main) + " kg"); b.Tell(356, ref y, L("moments"), N(nose * .5, 1) + " + " + N(2 * main * 2.7), Ink.Text); b.Tell(356, ref y, L("balances-at"), N((nose * .5 + 2 * main * 2.7) / 650, 2) + " m", Ink.Blue);
        }
    }

    /// <summary>A beam with two weights, and the one place where a support holds both (page 11.1).</summary>
    sealed class Beam : Picture
    {
        Slider w1, p1, w2, p2; const double X0 = 34, Per = 68, Y = 92;
        protected override void Begin() { (High, Moves) = (152, false); w1 = SlideOf(L("weight-n", 1), 10, 100, 30, x => N(x) + " kg"); p1 = SlideOf(L("arm-n", 1), 0, 6, 1, x => N(x, 1) + " m"); w2 = SlideOf(L("weight-n", 2), 10, 100, 60, x => N(x) + " kg"); p2 = SlideOf(L("arm-n", 2), 0, 6, 4, x => N(x, 1) + " m"); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 132); double X(double m) => X0 + m * Per; double cg = (w1.Value * p1.Value + w2.Value * p2.Value) / (w1.Value + w2.Value); b.Line(Ink.Red, 2, X0, 30, X0, Y + 12); b.Say(L("datum"), X0 + 6, 28, 11.5, Ink.Red); b.Rect(Ink.Wood, X0, Y, 6 * Per, 6); for (int i = 0; i <= 6; i++) { b.Line(Ink.Dim, 1, X(i), Y + 6, X(i), Y + 10); if (i > 0) b.Say(i.ToString(), X(i), Y + 22, 10.5, Ink.Dim, .5); }
            foreach (var (w, p, k) in new[] { (w1, p1, Ink.Gold), (w2, p2, Ink.Blue) }) { double s = Math.Sqrt(w.Value) * 4.2; b.Rect(k, X(p.Value) - s / 2, Y - s, s, s); b.Say(N(w.Value * p.Value) + " kg m", Math.Clamp(X(p.Value), 60, 440), Y - s - 6, 12, k, .5, true); }
            b.Fill(Ink.Green, X(cg), Y + 6, X(cg) - 10, Y + 24, X(cg) + 10, Y + 24); b.Tag("(" + N(w1.Value * p1.Value) + " + " + N(w2.Value * p2.Value) + ") ÷ " + N(w1.Value + w2.Value) + " = " + N(cg, 2) + " m", Math.Clamp(X(cg), 110, 380), Y + 42, 13, Ink.Green);
        }
    }

    /// <summary>
    /// Flutter (page 10.7): a slice of a wing on its own spring, and an aileron on its cables. If the aileron's weight lies behind the hinge, the two feed each other, and from a certain speed on they take more out of the stream than they lose.
    /// The equations are the real ones, the figures those of an example.
    /// </summary>
    sealed class Flutter : Picture
    {
        const double M = 12, I = .12, Spring = M * 144, Loss = 5.76, Cable = I * 1024, Rub = .23, Lifts = 1.2, Slow = 6, Lasts = 8; Slider speed; double[,] a; double[] x = new double[4]; double time, broken, from; readonly Trail trail = new(276, 206, 62, 38, Lasts);
        protected override void Begin() { High = 188; Choices = new[] { L("unbalanced"), L("balanced") }; speed = Slide(L("speed"), 20, 90, 30, v => N(v) + " m/s"); }
        internal static double[,] Equation(double v, bool balanced) { double s = balanced ? 0 : .25, r = .6125 * v, d = M * I - s * s; double[,] F = { { -Spring, r * v * Lifts, -Loss - r * 2, 0 }, { 0, -Cable - r * v * .012, 0, -Rub - r * .012 } }; var o = new double[4, 4]; o[0, 2] = o[1, 3] = 1; for (int j = 0; j < 4; j++) { o[2, j] = (I * F[0, j] + s * F[1, j]) / d; o[3, j] = (s * F[0, j] + M * F[1, j]) / d; } return o; }
        static double Grows(double v, bool b) => Swings.Roots(Equation(v, b)).Max(z => z.Real);
        protected override void Change() { a = Equation(speed.Value, Chosen == 1); from = 0; if (Chosen == 0) for (double v = 20; v < 120; v++) if (Grows(v, false) > 0) { from = v; break; } Again(); }
        void Again() { x = new[] { 0, 0, .16, 0 }; time = broken = 0; trail.Clear(); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 252, 168); Trail.Ground(b, 276, 206, 62, 38); b.Say(L("wing-bends"), 282, 30, 11, Ink.Dim); b.Say(L("slowed", N(Slow)), 480, 118, 11, Ink.Dim, 1); bool grows = Chosen == 0 && speed.Value >= from; b.Say(L(grows ? "it-grows" : "it-dies"), 276, 142, 15, grows ? Ink.Red : Ink.Green, 0, true); b.Say(Chosen == 0 ? L("flutter-from", N(from)) : L("flutter-never"), 276, 162, 12.5); b.Say(L("example-figures"), 256, 172, 11, Ink.Dim, 1);
        }
        public override void Step(double dt) { time += dt; if (broken > 0) { broken += dt; if (broken > 1.5) Again(); return; } for (int i = 0; i < 12; i++) Swings.Go(a, x, dt / Slow / 12); trail.Add(time, x[0], .05); if (Math.Abs(x[0]) > .055) broken = .01; if (time > Lasts) Again(); }
        public override void Moving(Stage s)
        {
            double y = 92 - x[0] * 720, turn = Math.Clamp(x[1] * 180 / Math.PI * 1.6, -40, 40); (double, double) On(double u, double v) => (30 + u * 206, y - v * 206); s.Line(Ink.Faint, 1, 16, 92, 256, 92);
            s.Shape(Ink.Wood, Ink.Pale, 1.6, Foil.Placed(Foil.Piece(0, .72), 0, 0, 0, 0, 0, On)); s.Shape(Ink.Gold, Ink.Pale, 1.4, Foil.Placed(Foil.Piece(.74, 1), turn, .74, Foil.Middle(.74), 0, 0, On)); var h = On(.74, Foil.Middle(.74)); s.Dot(Ink.Hole, h.Item1, h.Item2, 2.6);
            // where the aileron's weight lies
            double t = turn * Math.PI / 180, far = Chosen == 1 ? 0 : .09; s.Dot(Ink.Blue, h.Item1 + far * 206 * Math.Cos(t), h.Item2 + far * 206 * Math.Sin(t), 4.5); if (Chosen == 1) { s.Line(Ink.Stone, 3, h.Item1, h.Item2, h.Item1 - 17 * Math.Cos(t), h.Item2 - 17 * Math.Sin(t)); s.Dot(Ink.Stone, h.Item1 - 19 * Math.Cos(t), h.Item2 - 19 * Math.Sin(t), 5); }
            trail.Show(s, broken > 0 ? Ink.Red : Ink.Gold); if (broken > 0) s.Say(L("it-breaks"), 136, 34, 15, Ink.Red, .5, true);
        }
    }
}
