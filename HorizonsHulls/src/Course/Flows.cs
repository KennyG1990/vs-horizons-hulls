using System;
using System.Collections.Generic;
using System.Linq;

namespace HorizonsHulls.Course
{
    /// <summary>The air round a ball, without friction (page 5.1). It is known exactly: halved to nothing at the nose, and half as fast again at the side.</summary>
    sealed class BallFlow : Picture
    {
        Slider speed; double clock; readonly List<(double Y0, (double X, double Y)[] Way)> lanes = new(); const double R = 40, Cx = 176, Cy = 100, Span = 340; const int Points = 80;
        protected override void Begin()
        {
            High = 206; speed = Slide(L("speed"), 1, 10, 3, x => N(x, 1) + " m/s"); const double whole = Span / R / 80 * 1.7; foreach (double y0 in new[] { .06, .3, .6, .95, 1.35, 1.8 }) { double x = -(Cx - 10) / R, y = y0; var w = new (double, double)[Points + 1]; for (int i = 0; i <= Points; i++) { w[i] = (x, y); for (int k = 0; k < 8; k++) { double h = whole / 8; var v = Air(x, y); var u = Air(x + v.X * h / 2, y + v.Y * h / 2); x += u.X * h; y += u.Y * h; } } lanes.Add((y0, w)); }
        }
        static (double X, double Y) Air(double x, double y) { double r2 = x * x + y * y, r = Math.Sqrt(r2), c = x / r, s = y / r, k = 1 / (r2 * r), along = c * (1 - k), across = -s * (1 + k / 2); return (along * c - across * s, along * s + across * c); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, Span, 186); b.Clip(10, 10, Span, 186, () => { foreach (var (_, w) in lanes) foreach (int side in new[] { -1, 1 }) b.Line(Ink.Faint, 1, w.SelectMany(p => new[] { Cx + p.X * R, Cy + side * p.Y * R }).ToArray()); }); b.Oval(Ink.Wood, Ink.Pale, 2, Cx, Cy, R, R); b.Dot(Ink.Red, Cx - R, Cy, 4); double y = 30, v = speed.Value; b.Tell(366, ref y, L("far-ahead"), N(v, 1) + " m/s", Ink.Text); b.Tell(366, ref y, L("at-side"), N(1.5 * v, 1) + " m/s", Ink.Gold); b.Tell(366, ref y, L("at-nose"), "0 m/s", Ink.Red); b.Say(L("no-friction-1"), 366, y, 11, Ink.Dim); b.Say(L("no-friction-2"), 366, y + 15, 11, Ink.Dim);
        }
        public override void Step(double dt) => clock = (clock + dt * speed.Value * .03) % 1;
        public override void Moving(Stage s) { foreach (var (y0, w) in lanes) for (int i = 0; i < 12; i++) { double t = (clock + i / 12.0) % 1 * Points; int k = Math.Min(Points - 1, (int)t); double f = t - k, x = w[k].X + (w[k + 1].X - w[k].X) * f, y = w[k].Y + (w[k + 1].Y - w[k].Y) * f, px = Cx + x * R; if (px < 13 || px > 347) continue; var v = Air(x, y); double fast = Math.Sqrt(v.X * v.X + v.Y * v.Y); foreach (int side in new[] { -1, 1 }) { double py = Cy + side * y * R; if (py > 13 && py < 193) s.Dot(Ink.Mix(Ink.Blue, Ink.White, (fast - .9) * 1.8), px, py, 2.3); } } }
    }

    /// <summary>Pitot tube and static holes with a gauge of water between them (page 5.4).</summary>
    sealed class Pitot : Picture
    {
        Slider speed; double clock, push; const double Nose = 118, Y = 54;
        protected override void Begin() { High = 210; speed = Slide(L("speed"), 0, 80, 50, x => N(x) + " m/s"); }
        protected override void Change() => push = Nature.Push(speed.Value);
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 316, 190); b.Line(Ink.Pale, 2, 320, Y - 12, Nose + 12, Y - 12); b.Ring(Ink.Pale, 2, Nose + 12, Y, 12, 90, 160); b.Ring(Ink.Pale, 2, Nose + 12, Y, 12, 200, 270); b.Line(Ink.Pale, 2, 320, Y + 12, 270, Y + 12); b.Line(Ink.Pale, 2, 256, Y + 12, 196, Y + 12); b.Line(Ink.Pale, 2, 182, Y + 12, Nose + 12, Y + 12); b.Line(Ink.Pale, 1.6, Nose + 2, Y - 4, 186, Y - 4, 186, Y + 12); b.Line(Ink.Pale, 1.6, Nose + 2, Y + 4, 178, Y + 4, 178, Y + 12); foreach (double x in new[] { 230.0, 238, 246 }) { b.Line(Ink.Hole, 3, x, Y - 13, x + 3, Y - 13); }
            // the gauge: a bent pipe with water
            const double mid = 142, low = 182; double h = push / (Nature.Water * Nature.G) * 1000, half = h * 66 / 400 / 2; foreach (double x in new[] { 182.0, 263 }) { b.Line(Ink.Pale, 1.6, x - 7, Y + 12, x - 7, low); b.Line(Ink.Pale, 1.6, x + 7, Y + 12, x + 7, low - 7); } b.Line(Ink.Pale, 1.6, 175, low, 175, low + 7, 270, low + 7, 270, low); b.Line(Ink.Pale, 1.6, 189, low - 7, 256, low - 7); b.Rect(Ink.Blue.With(.7), 176, low - 6, 93, 12); b.Rect(Ink.Blue.With(.7), 176, mid + half, 12, low - 6 - mid - half); b.Rect(Ink.Blue.With(.7), 257, mid - half, 12, low - 6 - mid + half);
            b.Say(L("total-side"), 170, 108, 12.5, Ink.Gold, 1, true); b.Say(L("static"), 276, 108, 12.5, Ink.Blue, 0, true); if (half > 3) { b.Dash(Ink.Dim, 1, 3, 190, mid + half, 226, mid + half); b.Dash(Ink.Dim, 1, 3, 226, mid - half, 256, mid - half); b.Say(N(h) + " mm", 223, mid + 4, 12.5, Ink.Text, .5, true); }
            double y = 30; b.Tell(342, ref y, L("static-pressure"), "101,325 Pa", Ink.Blue); b.Tell(342, ref y, L("dynamic-pressure"), N(push) + " Pa", Ink.Text); b.Tell(342, ref y, L("total-pressure"), N(Nature.Sea + push) + " Pa", Ink.Gold); b.Tell(342, ref y, "√(2 × q ÷ ρ)", N(Math.Sqrt(2 * push / 1.225)) + " m/s", Ink.Green);
        }
        public override void Step(double dt) => clock += dt * speed.Value * 2.2;
        public override void Moving(Stage s)
        {
            foreach (double y0 in new[] { -36.0, -22, -9, 9, 22 }) for (int i = 0; i < 8; i++) { double x = 14 + (clock + i * 39 + y0 * 3 + 900) % 308, near = Math.Clamp((x - Nose + 26) / 40, 0, 1), room = 13 * near * near * (3 - 2 * near), y = Y + Math.Sign(y0) * Math.Sqrt(y0 * y0 + room * room + room * 8); if (y > 13 && y < 92 && x < 322 && !(y > Y + 10 && x > 170)) s.Dot(Ink.White.With(.8), x, y, 2); }
            for (int i = 0; i < 3; i++) { double t = (clock / 200 + i / 3.0) % 1, x = 14 + (Nose - 14) * (1 - (1 - t) * (1 - t)); s.Dot(Ink.Gold.With(Math.Min(1, (1 - t) * 5)), x, Y, 2.4); }
        }
    }

    /// <summary>Close to a surface (page 5.5): one metre behind the front edge of a plate, at five metres a second. How thick the slow layer is follows from the viscosity, and its shape is that of a laminar one.</summary>
    sealed class SlowLayer : Picture
    {
        Slider sticky; double thick; readonly double[] gone = new double[14]; const double Foot = 184, X0 = 30, Long = 196, Per = 1.72;
        protected override void Begin() { High = 206; sticky = Slide(L("viscosity"), 1, 100, 10, x => L("times-air", N(x))); }
        protected override void Change() => thick = 5 * Math.Sqrt(Nature.Viscous * sticky.Value / 5) * 1000;
        /// <summary>Part of the free speed at a part of the layer's thickness, by Pohlhausen. Below nothing where the bend is so sharp that the lowest layer runs back.</summary>
        internal static double Part(double up, double bend = 0) { if (up >= 1) return 1; double n = 1 - up; return 2 * up - 2 * up * up * up + up * up * up * up + bend / 6 * up * n * n * n; }
        static double Height(int i) => 2 + i * 7.2;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 310, 176); b.Rect(Ink.Wood, 10, Foot, 310, 12); b.Line(Ink.Pale, 1.6, 10, Foot, 320, Foot); double edge = Foot - thick * Per; b.Rect(Ink.Blue.With(.1), 10, edge, 310, Foot - edge); b.Dash(Ink.Blue, 1.4, 4, 10, edge, 320, edge); b.Line(Ink.Dim, 1, X0, 16, X0, Foot); var l = new List<double>(); for (double mm = 0; mm <= 96; mm += 1.5) { l.Add(X0 + Long * Part(mm / thick)); l.Add(Foot - mm * Per); } b.Line(Ink.Gold, 2, l.ToArray());
            for (double mm = 7; mm <= 96; mm += 11) b.Arrow(Ink.Gold.With(.8), 2.4, X0, Foot - mm * Per, X0 + Long * Part(mm / thick), Foot - mm * Per); double y = 30; b.Tell(336, ref y, L("free-stream"), "5.0 m/s", Ink.Gold); b.Tell(336, ref y, L("at-surface"), "0.0 m/s", Ink.Red); b.Tell(336, ref y, L("layer-thick"), N(thick, thick < 20 ? 1 : 0) + " mm", Ink.Blue); b.Say(L("a-metre-back"), 336, y, 11, Ink.Dim);
        }
        public override void Step(double dt) { for (int i = 0; i < gone.Length; i++) gone[i] = (gone[i] + dt * 90 * Part(Height(i) / thick)) % 76; }
        public override void Moving(Stage s) { for (int i = 0; i < gone.Length; i++) for (int k = 0; k < 4; k++) { double x = 16 + (gone[i] + k * 76 + i * 31) % 302; double y = Foot - Height(i) * Per; if (y > 14) s.Dot(Ink.White.With(.6), x, y, 1.9); } }
    }

    /// <summary>A ball from creeping to roaring (page 5.6). The curve is the one that many measurements gave. What happens behind the ball is drawn after experiments.</summary>
    sealed class Reynolds : Picture
    {
        Slider power; double clock, re, drag; const double Cx = 70, Cy = 100, R = 27;
        protected override void Begin() { High = 208; power = SlideOf(L("reynolds"), 0, 6, 2, x => N(Math.Pow(10, x))); }
        internal static double Drag(double re) => 24 / re + 2.6 * (re / 5) / (1 + Math.Pow(re / 5, 1.52)) + .411 * Math.Pow(re / 2.63e5, -7.94) / (1 + Math.Pow(re / 2.63e5, -8)) + .25 * (re / 1e6) / (1 + re / 1e6);
        protected override void Change() { re = Math.Pow(10, power.Value); drag = Drag(re); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 248, 188); b.Oval(Ink.Wood, Ink.Pale, 2, Cx, Cy, R, R); b.Say(L(re < 20 ? "re-creeps" : re < 250 ? "re-two" : re < 2.8e5 ? "re-sheds" : "re-narrow"), 134, 186, 12.5, Ink.Text, .5); b.Say(L("wake-drawn"), 252, 24, 11, Ink.Dim, 1);
            const double x0 = 300, w = 180, y0 = 172, h = 140; double X(double p) => x0 + p / 6 * w; double Y(double c) => y0 - (Math.Log10(c) + 1.2) / 2.8 * h; b.Rect(Ink.Hole, x0, y0 - h, w, h); foreach (double c in new[] { .1, 1, 10 }) { b.Line(Ink.Hair, 1, x0, Y(c), x0 + w, Y(c)); b.Say(c.ToString(System.Globalization.CultureInfo.InvariantCulture), x0 - 5, Y(c) + 4, 10.5, Ink.Dim, 1); } for (int p = 0; p <= 6; p += 2) { b.Line(Ink.Hair, 1, X(p), y0 - h, X(p), y0); b.Say(p == 0 ? "1" : p == 2 ? "100" : p == 4 ? "10,000" : "1 million", X(p), y0 + 14, 10.5, Ink.Dim, p == 6 ? .8 : .5); }
            var l = new List<double>(); for (double p = 0; p <= 6; p += .05) { double c = Drag(Math.Pow(10, p)); if (c > 38) continue; l.Add(X(p)); l.Add(Y(c)); } b.Line(Ink.Blue, 2.4, l.ToArray()); b.Dot(Ink.Gold, X(power.Value), Math.Max(y0 - h, Y(drag)), 5.5); b.Say(L("drag-number") + " " + N(drag, drag < 1 ? 2 : 1), x0 + w, 24, 13.5, Ink.Gold, 1, true); b.Say(L("curve-measured"), x0 + w, 202, 11, Ink.Dim, 1);
        }
        public override void Step(double dt) => clock += dt;
        public override void Moving(Stage s)
        {
            double wake = re < 20 ? 0 : re < 2.8e5 ? 1 : .5; foreach (double y0 in new[] { 8.0, 22, 40, 60 }) foreach (int side in new[] { -1, 1 }) for (int i = 0; i < 7; i++)
            {
                double x = 14 + (clock * 40 + i * 35 + y0 * 1.7) % 240 - Cx, body = Math.Abs(x) < R ? Math.Sqrt(R * R - x * x) : 0, before = x < 0 ? R * Math.Pow(Math.Max(0, 1 + x / (R * 2.4)), 1.5) : 0, behind = x >= 0 ? wake > 0 ? R * wake * (re < 250 ? Math.Max(0, 1 - Math.Max(0, x - R * .4) / 60) : 1) : R * Math.Pow(Math.Max(0, 1 - x / (R * 2.4)), 1.5) : 0, room = Math.Max(body, Math.Max(before, behind)), y = Cy + side * Math.Sqrt(y0 * y0 + room * room); if (y > 14 && y < 172) s.Dot(Ink.Blue, Cx + x, y, 2);
            }
            if (re is >= 20 and < 250) foreach (int side in new[] { -1, 1 }) Bodies.Swirl(s, Cx + R + 13, Cy + side * 12, 11, side * clock * 140, .6, side); else if (re >= 250) for (int i = 0; i < 6; i++) { double t = (clock * .42 + i / 6.0) % 1, x = Cx + R + 8 + t * 142, big = R * wake * (.45 + .3 * t), show = Math.Min(1, Math.Min(t * 6, (1 - t) * 4)) * .6; if (x + big > 254) continue; int side = i % 2 * 2 - 1; Bodies.Swirl(s, x, Cy + side * R * wake * .55, big, side * clock * 260, show, side); }
        }
    }

    /// <summary>The rear of a wing's upper side, very close (page 5.7). The shape of the slow layer is worked out for the pressure that rises against it. At which angle it stops is taken from the wing of chapter 6.</summary>
    sealed class Separation : Picture
    {
        Slider angle; double stop; readonly double[] dots = new double[24]; const double X0 = 24, Long = 440;
        protected override void Begin() { High = 208; angle = Slide(L("angle"), 0, 16, 4, x => N(x, 1) + "°"); for (int i = 0; i < dots.Length; i++) dots[i] = i * .37 % 1; }
        protected override void Change() => stop = angle.Value <= 10 ? 1 + (10 - angle.Value) * .07 : 1 - .88 * Math.Pow((angle.Value - 10) / 12, .8);
        // From half of the chord to its end.
        static double Chord(double t) => .5 + t / 2; double Bend(double t) => Math.Max(-26, -12 * Math.Pow(Chord(t) / Math.Max(.3, stop), 4)); double Thick(double t) => 28 + 40 * t + Math.Max(0, Chord(t) - stop) * 120; static double Floor(double t) => 146 + 34 * t * t;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 188); var skin = new List<double>(); var edge = new List<double>(); for (double t = 0; t <= 1.001; t += .04) { skin.Add(X0 + t * Long); skin.Add(Floor(t)); edge.Add(X0 + t * Long); edge.Add(Math.Max(14, Floor(t) - Thick(t))); } b.Dash(Ink.Blue.With(.7), 1.3, 4, edge.ToArray()); var all = new List<double>(skin) { X0 + Long, 198, X0, 198 }; b.Fill(Ink.Wood, all.ToArray()); b.Line(Ink.Pale, 2, skin.ToArray());
            foreach (double t in new[] { .04, .3, .56, .8 }) { double x = X0 + t * Long, y = Floor(t), h = Thick(t); b.Line(Ink.Dim, 1, x, y, x, y - h - 8); var l = new List<double>(); for (double u = 0; u <= 1.12; u += .04) { l.Add(x + 74 * SlowLayer.Part(u, Bend(t))); l.Add(y - u * h); } b.Line(Ink.Gold, 2, l.ToArray()); foreach (double u in new[] { .12, .3, .5, .72, 1.0 }) { double v = 74 * SlowLayer.Part(u, Bend(t)); b.Arrow(v < 0 ? Ink.Red : Ink.Gold.With(.85), 2.2, x, y - u * h, x + (v < 0 ? v * 2.2 : v), y - u * h); } }
            if (stop < 1) { double t = Math.Max(.01, (stop - .5) * 2), x = X0 + t * Long; b.Line(Ink.Red, 2, x, Floor(t) + 3, x, Floor(t) + 14); b.Say(L("stops-here"), Math.Clamp(x, 60, 430), Math.Min(196, Floor(t) + 27), 12.5, Ink.Red, .5, true); } b.Say(stop < 1 ? L("runs-back") : L("holds-on"), 18, 28, 13.5, stop < 1 ? Ink.Red : Ink.Green, 0, true); b.Say(L("pressure-rises"), 476, 28, 12, Ink.Dim, 1); b.Say(L("very-close"), 476, 44, 11, Ink.Dim, 1);
        }
        public override void Step(double dt) { for (int i = 0; i < dots.Length; i++) { double u = .1 + i % 6 * .22, v = SlowLayer.Part(u, Bend(dots[i])); dots[i] += v * dt * .28; if (dots[i] > 1 || dots[i] < 0 || Math.Abs(v) < .015) dots[i] = (i * .37 + dots[i]) % .3; } }
        public override void Moving(Stage s) { for (int i = 0; i < dots.Length; i++) { double u = .1 + i % 6 * .22, t = dots[i], y = Floor(t) - u * Thick(t); if (y > 14) s.Dot(Ink.White.With(.65), X0 + t * Long, y, 2); } }
    }

    /// <summary>The parts of an aerofoil (page 6.1), drawn by the old rule with four figures, so that camber and thickness can be moved.</summary>
    sealed class FoilParts : Picture
    {
        Slider camber, thick; protected override void Begin() { (High, Moves) = (196, false); camber = SlideOf(L("camber"), 0, 9, 4, x => N(x, 1) + " %"); thick = SlideOf(L("thickness"), 6, 21, 14, x => N(x) + " %"); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 176); const double x0 = 66, w = 360, y = 116; double m = camber.Value / 100, d = thick.Value / 100; double Mid(double x) => Foil.Middle(x) / Foil.Bent * m; double Half(double x) => Foil.Half(x) / Foil.Thick * d; double X(double x) => x0 + x * w; double Y(double v) => y - v * w; var o = new List<double>(); for (int i = 0; i <= 40; i++) { double t = i / 40.0, x = t * t; o.Add(X(x)); o.Add(Y(Mid(x) + Half(x))); } for (int i = 40; i >= 0; i--) { double t = i / 40.0, x = t * t; o.Add(X(x)); o.Add(Y(Mid(x) - Half(x))); } b.Shape(Ink.Wood.With(.75), Ink.Pale, 2, o.ToArray());
            b.Dash(Ink.Text, 1.6, 6, X(0), y, X(1), y); var line = new List<double>(); for (double x = 0; x <= 1.001; x += .02) { line.Add(X(x)); line.Add(Y(Mid(x))); } b.Line(Ink.Blue, 2.2, line.ToArray()); b.Line(Ink.Gold, 2.4, X(.3), Y(Mid(.3) + Half(.3)), X(.3), Y(Mid(.3) - Half(.3))); b.Say(L("thickness"), X(.3) - 7, Y(Mid(.3) - Half(.3)) + 17, 13, Ink.Gold, .5, true);
            if (m > .008) { b.Line(Ink.Green, 3, X(.4), y, X(.4), Y(m)); b.Line(Ink.Dim, 1, X(.4) + 4, Y(m / 2), X(.52), Y(Half(.3) + m) - 14); b.Say(L("camber"), X(.52) + 4, Y(Half(.3) + m) - 14, 13, Ink.Green, 0, true); } else b.Say(L("symmetrical"), X(.5), Y(Half(.3)) - 14, 13, Ink.Green, .5, true);
            if (m > .008) b.Line(Ink.Dim, 1, X(.75), Y(Mid(.75)) - 2, X(.8), Y(Half(.4) * .6) - 26); if (m > .008) b.Say(L("mean-line"), X(.8) + 2, Y(Half(.4) * .6) - 30, 13, Ink.Blue, .3, true); b.Say(L("chord-line"), X(.78), y + 22, 13, Ink.Text, .5, true); b.Say(L("leading-edge"), 16, y + 40, 12.5); b.Line(Ink.Dim, 1, 48, y + 28, X(0) + 1, y + 4); b.Say(L("trailing-edge"), 476, y + 40, 12.5, Ink.Text, 1); b.Line(Ink.Dim, 1, 446, y + 28, X(1), y + 4);
        }
    }

    /// <summary>The pressure round a wing (page 6.3), from the same flow as in the race of page 6.2. Where the resultant acts is summed up from the arrows.</summary>
    sealed class PressureArrows : Picture
    {
        Slider angle; (double X, double Y, double Push)[] skin; double lift, acts, low; const double Cx = 190, Cy = 112, Scale = 62;
        protected override void Begin() { (High, Moves) = (216, false); angle = Slide(L("angle"), -4, 16, 4, x => N(x, 1) + "°"); }
        protected override void Change()
        {
            var air = new Airflow(angle.Value); skin = air.Skin(120); double a = angle.Value * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), fx = 0, fy = 0, turn = 0; double nose = skin.Min(p => p.X * c - p.Y * s); low = 0; int n = skin.Length;
            for (int i = 0; i < n; i++) { var p = skin[i]; var q = skin[(i + 1) % n]; double push = (p.Push + q.Push) / 2, dx = q.X - p.X, dy = q.Y - p.Y, gx = -push * dy, gy = push * dx, mx = (p.X + q.X) / 2, my = (p.Y + q.Y) / 2, bx = mx * c - my * s - nose, by = mx * s + my * c, hx = gx * c - gy * s, hy = gx * s + gy * c; fx += hx; fy += hy; turn += bx * hy - by * hx; low = Math.Min(low, p.Push); } lift = (fy * c - fx * s) / Airflow.Chord; acts = Math.Abs(fy) > .2 ? turn / fy / Airflow.Chord : double.NaN;
        }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 340, 196); double X(double x) => Cx + x * Scale; double Y(double y) => Cy - y * Scale; int n = skin.Length; b.Clip(10, 10, 340, 196, () => { for (int i = 2; i < n - 2; i += 3) { var p = skin[i]; var u = skin[i - 1]; var v = skin[i + 1]; double dx = v.X - u.X, dy = v.Y - u.Y, l = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy)), nx = dy / l, ny = -dx / l, k = Math.Clamp(p.Push, -4.2, 1) * 24; if (p.Push < 0) b.Arrow(Ink.Blue, 1.8, X(p.X), Y(p.Y), X(p.X) - nx * k, Y(p.Y) + ny * k); else b.Arrow(Ink.Red, 1.8, X(p.X) + nx * k, Y(p.Y) - ny * k, X(p.X), Y(p.Y)); } }); b.Shape(Ink.Wood, Ink.Pale, 2, skin.SelectMany(p => new[] { X(p.X), Y(p.Y) }).ToArray());
            double a = angle.Value * Math.PI / 180; if (!double.IsNaN(acts) && acts is > 0 and < 1) { double along = acts * Airflow.Chord + skin.Min(p => p.X * Math.Cos(a) - p.Y * Math.Sin(a)), px = X(along * Math.Cos(a)), py = Y(-along * Math.Sin(a)); b.Arrow(Ink.Green, 5, px, py, px, py - Math.Clamp(lift * 34, -80, 84)); b.Dot(Ink.Green, px, py, 5); }
            double y = 30; b.Tell(366, ref y, L("section-lift"), "CL " + N(lift, 2), Ink.Green); b.Tell(366, ref y, L("acts-at"), double.IsNaN(acts) || acts is < 0 or > 1 ? "-" : L("of-chord-back", N(100 * acts)), Ink.Green); b.Tell(366, ref y, L("deepest"), N(-low, 1) + " × q", Ink.Blue); b.Rect(Ink.Blue, 366, y - 9, 9, 9); b.Say(L("lower-than"), 380, y, 12); b.Rect(Ink.Red, 366, y + 9, 9, 9); b.Say(L("higher-than"), 380, y + 18, 12); b.Say(L("no-friction-1"), 366, y + 42, 11, Ink.Dim); b.Say(L("no-friction-2"), 366, y + 56, 11, Ink.Dim);
        }
    }
}
