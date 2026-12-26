using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>The outline of a wing by the old rule with four figures: how curved its middle line is, where most, and how thick it is around it.</summary>
    static class Foil
    {
        public const double Bent = .04, Most = .4, Thick = .13;
        public static double Middle(double x) => x < Most ? Bent / (Most * Most) * (2 * Most * x - x * x) : Bent / ((1 - Most) * (1 - Most)) * (1 - 2 * Most + 2 * Most * x - x * x);
        public static double Half(double x) => 5 * Thick * (.2969 * Math.Sqrt(Math.Max(0, x)) - .126 * x - .3516 * x * x + .2843 * x * x * x - .1036 * x * x * x * x);
        /// <summary>The piece between two places of the chord, both from 0 at the nose to 1. Y goes up.</summary>
        public static (double X, double Y)[] Piece(double from, double to) { var l = new List<(double, double)>(); const int n = 24; for (int i = 0; i <= n; i++) { double t = i / (double)n, x = from + (to - from) * t * t; l.Add((x, Middle(x) + Half(x))); } for (int i = n; i >= 0; i--) { double t = i / (double)n, x = from + (to - from) * t * t; l.Add((x, Middle(x) - Half(x))); } return l.ToArray(); }
        /// <summary>Turns a piece about a hinge, degrees nose up, and moves it.</summary>
        public static double[] Placed((double X, double Y)[] piece, double turn, double hx, double hy, double mx, double my, System.Func<double, double, (double, double)> on) { double a = turn * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a); var o = new double[piece.Length * 2]; for (int i = 0; i < piece.Length; i++) { double x = piece[i].X - hx, y = piece[i].Y - hy; var p = on(hx + x * c + y * s + mx, hy - x * s + y * c + my); (o[2 * i], o[2 * i + 1]) = p; } return o; }
    }

    /// <summary>Flap and slat (page 8.4): the same wing in four states, and the lift curve of each. The flap moves the curve up, the slat makes it longer. The gains are typical ones.</summary>
    sealed class HighLift : Picture
    {
        static readonly (double Zero, double Stall, double Most)[] kinds = { (-2, 18, 1.5), (-11, 15, 2.1), (-2, 25, 2.0), (-11, 22, 2.65) }; Slider angle;
        protected override void Begin() { (High, Moves) = (212, false); Choices = new[] { L("clean"), L("flap"), L("slat"), L("both") }; angle = Slide(L("angle"), -6, 26, 6, x => N(x, 1) + "°"); }
        static double Lift(int k, double a) => Nature.Lift(a, kinds[k].Zero, kinds[k].Stall, kinds[k].Most);

        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 236, 192); double a = angle.Value * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a); (double, double) On(double x, double y) { x = (x - .4) * 178; y *= 178; return (124 + x * c - -y * -s * -1, 112 + x * s - y * c); }
            bool flap = Chosen is 1 or 3, slat = Chosen >= 2; b.Dash(Ink.Faint, 1, 4, 16, 112, 240, 112);
            b.Shape(Ink.Wood, Ink.Pale, 1.8, Foil.Placed(Foil.Piece(slat ? .05 : 0, flap ? .74 : 1), 0, 0, 0, 0, 0, On)); if (flap) b.Shape(Ink.Gold.With(.85), Ink.Pale, 1.4, Foil.Placed(Foil.Piece(.72, 1), 30, .74, Foil.Middle(.74), .035, -.018, On)); if (slat) b.Shape(Ink.Blue.With(.85), Ink.Pale, 1.4, Foil.Placed(Foil.Piece(0, .13), -22, .06, 0, -.075, -.045, On));
            double k = Lift(Chosen, angle.Value); b.Arrow(k > 0 ? Ink.Green : Ink.Red, 5, 100, 106, 100, 106 - k * 34); if (Math.Abs(k) > .3) b.Say(L("lift"), 110, 106 - k * 34 + (k > 0 ? 8 : 4), 12.5, k > 0 ? Ink.Green : Ink.Red); b.Say(L("typical"), 240, 196, 11, Ink.Dim, 1);
            const double x0 = 270, w = 210, y0 = 174, up = 45; double X(double v) => x0 + (v + 6) / 32 * w; double Y(double v) => y0 - v * up;
            b.Line(Ink.Dim, 1.2, X(0), Y(2.95), X(0), Y(-.4)); b.Line(Ink.Dim, 1.2, x0, y0, x0 + w, y0); foreach (int v in new[] { 5, 10, 15, 20, 25 }) { b.Line(Ink.Dim, 1, X(v), y0 - 2, X(v), y0 + 2); b.Say(v + "°", X(v), y0 + 14, 10.5, Ink.Dim, .5); } foreach (int v in new[] { 1, 2 }) { b.Line(Ink.Hair, 1, x0, Y(v), x0 + w, Y(v)); b.Say(v.ToString(), X(0) - 5, Y(v) + 4, 10.5, Ink.Dim, 1); }
            for (int i = 0; i < 4; i++) { int n = (Chosen + 1 + i) % 4; bool on = n == Chosen; var up1 = new List<double>(); var after = new List<double>(); for (double v = -6; v <= 26.01; v += .25) { var to = v <= kinds[n].Stall ? up1 : after; if (to == after && after.Count == 0) { after.Add(up1[^2]); after.Add(up1[^1]); } to.Add(X(v)); to.Add(Y(Lift(n, v))); } var ink = on ? Ink.Gold : Ink.Blue.With(.45); b.Line(ink, on ? 2.6 : 1.4, up1.ToArray()); b.Dash(ink, on ? 2.2 : 1.2, 3, after.ToArray()); b.Say(Choices[n], X(kinds[n].Stall), Y(kinds[n].Most) - 6, 10.5, on ? Ink.Gold : Ink.Dim, .5); }
            b.Dot(Ink.Gold, X(angle.Value), Y(k), 5.5); b.Say("CL " + N(k, 2), x0 + w, 24, 13.5, Ink.Gold, 1, true); b.Say(angle.Value > kinds[Chosen].Stall ? L("stalled") : L("stall-speed") + " " + N(Math.Sqrt(2 * Nature.Weight / (1.225 * Nature.WingArea * kinds[Chosen].Most)), 1) + " m/s", 270, 24, 12.5, angle.Value > kinds[Chosen].Stall ? Ink.Red : Ink.Text); b.Say(L("dashed-typical"), x0 + w, 200, 11, Ink.Dim, 1);
        }
    }

    /// <summary>
    /// Rolling out after a landing (page 8.5): what holds the aircraft back. Spoilers take the lift away, so that the wheels carry the weight and their brakes can bite. A speed brake adds drag, that of a plate of half a square metre. Reverse thrust does not care about the speed.
    /// </summary>
    sealed class RollOut : Picture
    {
        const double Bite = .3, Fast = 28; Slider speed; double lift, wheels, drag, extra, way, rolled; const double Cx = 150, Line = 138;
        protected override void Begin() { High = 208; Choices = new[] { L("clean"), L("spoilers"), L("speed-brake"), L("reverse") }; speed = Slide(L("speed"), 5, 28, 25, x => N(x, 1) + " m/s"); }
        (double Lift, double Wheels, double Drag, double Extra) At(double v) { double q = Nature.Push(v), l = q * Nature.WingArea * (Chosen == 1 ? .15 : .6), e = Chosen switch { 1 => q * Nature.WingArea * .04, 2 => q * .5 * 1.28, 3 => 1400, _ => 0 }; return (l, Bite * (Nature.Weight - l), q * Nature.WingArea * .05, e); }
        protected override void Change() { (lift, wheels, drag, extra) = At(speed.Value); way = 0; for (double v = speed.Value; v > 0; v -= .1) { var (_, w, d, e) = At(v); way += v * .1 * 1000 / (w + d + e); } }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 312, 188); b.Rect(Ink.Stone.With(.35), 10, Line, 312, 60); double y = 30; b.Tell(338, ref y, L("on-wheels"), N(Nature.Weight - lift) + " N", Ink.Blue); b.Tell(338, ref y, L("holds-back"), N(wheels + drag + extra) + " N", Ink.Red); b.Tell(338, ref y, L("still-rolls"), N(way) + " m", Ink.Gold);
            // what holds it back, one after the other
            double x = 22, words = 22; const double per = 1 / 21.0; foreach (var (n, k, name) in new[] { (wheels, Ink.Stone, L("by-wheels")), (drag, Ink.Blue, L("drag")), (extra, Ink.Gold, Chosen > 0 ? Choices[Chosen] : "") }) if (n > 0) { b.Rect(k, x, Line + 26, n * per, 12); x += n * per; b.Rect(k, words, Line + 45, 8, 8); b.Say(name, words + 12, Line + 53, 11.5); words += b.Wide(name, 11.5) + 28; } b.Say(L("holds-by"), 22, Line + 19, 11, Ink.Dim);
        }
        public override void Step(double dt) => rolled = (rolled + speed.Value * 9 * dt) % 48;
        public override void Moving(Stage s)
        {
            for (double x = 312 - rolled; x > 10; x -= 48) { double from = Math.Max(12, x - 24); if (x > from) s.Line(Ink.Text.With(.4), 1.6, from, Line + 5, x, Line + 5); }
            s.Put("plane", 128, 60, Forces.Side, Cx, Line - 24); if (Chosen == 1) s.Line(Ink.Gold, 3, Cx - 2, Line - 25, Cx - 9, Line - 39); if (Chosen == 2) s.Line(Ink.Gold, 3.4, Cx + 12, Line - 12, Cx + 7, Line + 1); if (Chosen == 3) s.Arrow(Ink.Gold, 4, Cx + 96, Line - 25, Cx + 60, Line - 25);
            double l = lift / Nature.Weight * 74; s.Arrow(Ink.Green, 5, Cx + 4, Line - 42, Cx + 4, Line - 42 - l); if (l > 6) s.Say(L("lift"), Cx + 13, Line - 38 - Math.Max(l, 9), 12.5, Ink.Green, 0, true); double h = (wheels + drag + extra) / 70; s.Arrow(Ink.Red, 5, Cx - 62, Line - 22, Cx - 62 - h, Line - 22);
        }
    }
}
