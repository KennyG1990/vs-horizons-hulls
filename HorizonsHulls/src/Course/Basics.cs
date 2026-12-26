using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>One slanting force and the two that can stand in for it (page 1.6).</summary>
    sealed class SplitForce : Picture
    {
        Slider lean;
        protected override void Begin() { (High, Moves) = (190, false); lean = Slide(L("lean"), 0, 90, 30, x => N(x) + "°"); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 300, 170); const double x = 60, y = 162, len = 132; double a = lean.Value * Math.PI / 180, dx = len * Math.Sin(a), dy = len * Math.Cos(a); b.Dash(Ink.Faint, 1, 4, x, y - dy, x + dx, y - dy); b.Dash(Ink.Faint, 1, 4, x + dx, y, x + dx, y - dy); if (lean.Value > 4) b.Ring(Ink.Dim, 1.2, x, y, 34, -90, -90 + lean.Value);
            b.Arrow(Ink.Blue, 5, x, y, x, y - dy); b.Arrow(Ink.Gold, 5, x, y, x + dx, y); b.Arrow(Ink.Green, 6, x, y, x + dx, y - dy); double t = 30; b.Tell(330, ref t, L("the-force"), "1,000 N", Ink.Green); b.Tell(330, ref t, L("part-up"), "1,000 × cos = " + N(1000 * Math.Cos(a)), Ink.Blue); b.Tell(330, ref t, L("part-aside"), "1,000 × sin = " + N(1000 * Math.Sin(a)), Ink.Gold);
        }
    }

    /// <summary>The same molecules as a solid, a liquid and a gas (page 2.1). Drawn.</summary>
    sealed class ThreeStates : Picture
    {
        double time; readonly List<(double X, double Y, double Vx, double Vy)> gas = new(); readonly List<(double X, double Y)> wet = new(); const double W = 146, Top = 22, H = 128;
        protected override void Begin()
        {
            High = 190; var r = new Random(3); for (int i = 0; i < 36; i++) { double a = r.NextDouble() * 6.283; gas.Add((r.NextDouble() * (W - 14) + 7, r.NextDouble() * (H - 14) + 7, 60 * Math.Cos(a), 60 * Math.Sin(a))); }
            for (int i = 0; i < 36; i++) wet.Add((i % 12 * 11.5 + (i / 12 % 2) * 5 + r.NextDouble() * 1.2, H - 7 - i / 12 * 10.4 - r.NextDouble() * 1.5));
        }
        static double Left(int i) => 14 + i * (W + 13);
        protected override void Still(Brush b) { for (int i = 0; i < 3; i++) { b.Rect(Ink.Hole, Left(i), Top - 10, W, H + 10); b.Line(Ink.Stone, 3, Left(i), Top - 10, Left(i), Top + H, Left(i) + W, Top + H, Left(i) + W, Top - 10); b.Say(L(i == 0 ? "solid" : i == 1 ? "liquid" : "gas"), Left(i) + W / 2, Top + H + 22, 14, Ink.Gold, .5, true); } b.Say(L("motion-drawn"), 478, 186, 11, Ink.Dim, 1); }
        public override void Step(double dt) { time += dt; for (int i = 0; i < gas.Count; i++) { var (x, y, vx, vy) = gas[i]; x += vx * dt; y += vy * dt; if (x < 6 || x > W - 6) { vx = -vx; x = Math.Clamp(x, 6, W - 6); } if (y < 0 || y > H - 6) { vy = -vy; y = Math.Clamp(y, 0, H - 6); } gas[i] = (x, y, vx, vy); } }
        public override void Moving(Stage s)
        {
            for (int i = 0; i < 36; i++) { double x = Left(0) + 38 + i % 6 * 14 + 1.1 * Math.Sin(time * 19 + i * 2.4), y = Top + H - 8 - i / 6 * 14 + 1.1 * Math.Cos(time * 17 + i * 1.7); s.Dot(Ink.Pale, x, y, 5.5); } for (int i = 0; i < wet.Count; i++) { var (x, y) = wet[i]; int row = i / 12, n = i; double q = (x + time * (5 + row * 7) * (row % 2 * 2 - 1)) % 138; if (q < 0) q += 138; s.Dot(Ink.Blue, Left(1) + 4 + q, Top + y + 1.6 * Math.Sin(time * 6 + n), 5.5); } foreach (var (x, y, _, _) in gas) s.Dot(Ink.White.With(.85), Left(2) + x, Top + y, 5.5);
        }
    }

    /// <summary>A box of one cubic metre under water (page 2.3). The pressure on its lid and on its floor differ by one metre of water, and that is what lifts it.</summary>
    sealed class WaterBox : Picture
    {
        Slider depth; protected override void Begin() { (High, Moves) = (214, false); depth = Slide(L("depth"), 0, 20, 5, x => N(x, 1) + " m"); }
        protected override void Still(Brush b)
        {
            const double x = 150, side = 46, top = 34; double y = top + depth.Value * 3.4; b.Rect(Ink.Hole, 10, 10, 300, 194); b.Rect(Ink.Water, 10, top, 300, 170); for (int i = 0; i < 5; i++) b.Rect(Ink.Deep.With(.16 * i), 10, top + 34 * i, 300, 34); b.Line(Ink.Blue, 2, 10, top, 310, top); double up = (depth.Value + 1) * Nature.Water * Nature.G, down = depth.Value * Nature.Water * Nature.G; double Long(double p) => Math.Max(0, p / 9810 * 1.75 + (p > 0 ? 6 : 0));
            b.Shape(Ink.Wood, Ink.Pale, 2, x, y, x + side, y, x + side, y + side, x, y + side); foreach (double t in new[] { .2, .5, .8 }) { b.Arrow(Ink.Gold, 3.4, x + side * t, y - 2 - Long(down), x + side * t, y - 2); b.Arrow(Ink.Green, 3.4, x + side * t, y + side + 2 + Long(up), x + side * t, y + side + 2); double mid = down + (up - down) * t; b.Arrow(Ink.Dim, 2.6, x - 2 - Long(mid), y + side * t, x - 2, y + side * t); b.Arrow(Ink.Dim, 2.6, x + side + 2 + Long(mid), y + side * t, x + side + 2, y + side * t); }
            double t0 = 30; b.Tell(326, ref t0, L("on-lid"), N(down) + " Pa", Ink.Gold); b.Tell(326, ref t0, L("on-floor"), N(up) + " Pa", Ink.Green); b.Tell(326, ref t0, L("difference"), N(up - down) + " Pa"); b.Say(L("always-same"), 326, t0, 12.5); b.Say(L("beyond-air"), 326, t0 + 22, 11, Ink.Dim); b.Say(L("box-size"), 326, t0 + 38, 11, Ink.Dim);
        }
    }

    /// <summary>A barometer with mercury and a capsule (page 2.4).</summary>
    sealed class Barometers : Picture
    {
        Slider press; protected override void Begin() { (High, Moves) = (206, false); press = Slide(L("air-pressure"), 95000, 105000, 101325, x => N(x / 100, 1) + " hPa"); }
        protected override void Still(Brush b)
        {
            double mm = press.Value / (13595 * 9.80665) * 1000, lo = -800, hi = 1500; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Nature.StandardPressure(m) > press.Value) lo = m; else hi = m; }
            b.Rect(Ink.Hole, 10, 10, 200, 186); const double foot = 172, x = 92; double Y(double v) => foot - (v - 0) / 800 * 146; b.Rect(Ink.Stone, 52, foot - 4, 80, 14); b.Line(Ink.Pale, 2.4, 48, foot - 14, 48, foot + 12, 136, foot + 12, 136, foot - 14); b.Rect(Ink.Stone, x - 5, Y(mm), 10, foot - Y(mm)); b.Line(Ink.Pale, 2, x - 7, foot + 4, x - 7, 20, x + 7, 20, x + 7, foot + 4);
            for (int v = 200; v <= 600; v += 200) { b.Line(Ink.Dim, 1, x + 10, Y(v), x + 16, Y(v)); b.Say(v.ToString(), x + 20, Y(v) + 4, 10.5, Ink.Dim); } b.Line(Ink.Gold, 1.6, x + 9, Y(mm), x + 18, Y(mm)); b.Say(N(mm) + " mm", x + 22, Y(mm) + 5, 13, Ink.Gold, 0, true); b.Arrow(Ink.Blue, 4, 62, foot - 48, 62, foot - 10); b.Arrow(Ink.Blue, 4, 122, foot - 48, 122, foot - 10); b.Say(L("empty"), x - 12, 34, 11, Ink.Dim, 1); b.Say(L("mercury"), 170, foot + 6, 11, Ink.Dim, .5);
            // the capsule gives way by a hair, and the lever makes much of it
            b.Rect(Ink.Hole, 220, 10, 128, 186); double part = (press.Value - 95000) / 10000, squeeze = 5 + part * 9; b.Shape(Ink.Pale, Ink.Gold, 1.6, 246, 150 + squeeze - 14, 284, 146 + squeeze - 7, 322, 150 + squeeze - 14, 322, 168, 284, 172, 246, 168); b.Arrow(Ink.Blue, 3.4, 266, 112 + squeeze, 266, 134 + squeeze); b.Arrow(Ink.Blue, 3.4, 302, 112 + squeeze, 302, 134 + squeeze); b.Line(Ink.Stone, 2, 284, 140 + squeeze, 284, 86);
            const double cx = 284, cy = 74; b.Ring(Ink.Pale, 2, cx, cy, 46, 180, 360); for (int i = 0; i <= 10; i++) { double q = Math.PI * (1 - i / 10.0); b.Line(Ink.Dim, 1, cx + 40 * Math.Cos(q), cy - 40 * Math.Sin(q), cx + 45 * Math.Cos(q), cy - 45 * Math.Sin(q)); } double a = Math.PI * (1 - part); b.Line(Ink.Gold, 2.6, cx, cy, cx + 38 * Math.Cos(a), cy - 38 * Math.Sin(a)); b.Dot(Ink.Gold, cx, cy, 4); b.Say(L("empty"), 284, 164, 11, Ink.Text, .5);
            double y = 30; b.Tell(364, ref y, L("mercury"), N(mm, 1) + " mm", Ink.Text); b.Tell(364, ref y, L("capsule"), N(press.Value / 100, 1) + " hPa", Ink.Gold); b.Tell(364, ref y, L("as-height"), N(lo) + " m", Ink.Green); b.Say(L("squeeze-drawn"), 364, y, 11, Ink.Dim);
        }
    }

    /// <summary>Two pistons in one oil (page 2.5): the same pressure on more area is more force, over less way.</summary>
    sealed class Hydraulics : Picture
    {
        Slider ratio; double time; const double Foot = 172, Level = 106, Thin = 15; double Broad => Thin * Math.Sqrt(ratio.Value);
        protected override void Begin() { High = 206; ratio = Slide(L("area-ratio"), 1, 30, 20, x => N(x, 1) + " : 1"); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 320, 186); double y = 30; b.Tell(346, ref y, L("you-push"), "200 N", Ink.Gold); b.Tell(346, ref y, L("it-lifts"), N(200 * ratio.Value) + " N", Ink.Green); b.Tell(346, ref y, L("you-move"), "20 cm", Ink.Gold); b.Tell(346, ref y, L("it-moves"), N(20 / ratio.Value, 1) + " cm", Ink.Green);
        }
        public override void Step(double dt) => time += dt;
        public override void Moving(Stage s)
        {
            double t = .5 - .5 * Math.Cos(time * 1.1), down = 42 * t, up = down / ratio.Value, x1 = 70, x2 = 216, w = Broad / 2; double y1 = Level + down, y2 = Level - up;
            s.Shape(Ink.Gold.With(.55), null, 0, x1 - Thin / 2, y1, x1 + Thin / 2, y1, x1 + Thin / 2, Foot, x1 - Thin / 2, Foot); s.Shape(Ink.Gold.With(.55), null, 0, x2 - w, y2, x2 + w, y2, x2 + w, Foot, x2 - w, Foot); s.Shape(Ink.Gold.With(.55), null, 0, x1 - Thin / 2, Foot, x2 + w, Foot, x2 + w, Foot + 14, x1 - Thin / 2, Foot + 14);
            s.Line(Ink.Stone, 3, x1 - Thin / 2 - 2, 60, x1 - Thin / 2 - 2, Foot + 16, x2 + w + 2, Foot + 16, x2 + w + 2, 60); s.Line(Ink.Stone, 3, x1 + Thin / 2 + 2, 60, x1 + Thin / 2 + 2, Foot - 2, x2 - w - 2, Foot - 2, x2 - w - 2, 60);
            foreach (var (x, y, h) in new[] { (x1, y1, Thin / 2), (x2, y2, w) }) { s.Shape(Ink.Wood, Ink.Pale, 1.2, x - h, y - 8, x + h, y - 8, x + h, y, x - h, y); s.Line(Ink.Pale, 4, x, y - 9, x, y - 26); } s.Arrow(Ink.Gold, 4, x1, y1 - 54, x1, y1 - 28); double big = Math.Min(26, 8 + ratio.Value * .6); s.Arrow(Ink.Green, 3 + ratio.Value / 8, x2, y2 - 28, x2, y2 - 28 - big);
        }
    }

    /// <summary>
    /// A hull two metres broad and one high that has been tilted (page 2.7). How deep it lies and where the push acts is worked out for the tilted shape itself. The weight pulls down at its own place, and the distance between the two turns the hull.
    /// </summary>
    sealed class Tilt : Picture
    {
        Slider place; double angle, rate, time, over; const double Half = 1, Tall = 1, Deep = .5, Per = 62, Cx = 166, Sea = 118; readonly Trail trail = new(338, 144, 128, 34, 9);
        protected override void Begin() { High = 208; Choices = new[] { L("tilt-it") }; Hits = true; place = Slide(L("weight-above"), -.4, 1, .3, x => N(x, 2) + " m"); }
        protected override void Change() => Hit(0);
        protected override void Hit(int i) { (angle, rate, time, over) = (18 * Math.PI / 180, 0, 0, 0); trail.Clear(); }
        /// <summary>The hull tilted to the right by an angle: how far its keel point lies below the water, where the push acts beside that point, and the outline.</summary>
        static (double Keel, double Push, double PushUp) Lies(double a)
        {
            double c = Math.Cos(a), s = Math.Sin(a); var p = new (double X, double Y)[] { (-Half, 0), (Half, 0), (Half, Tall), (-Half, Tall) }; for (int i = 0; i < 4; i++) p[i] = (p[i].X * c + p[i].Y * s, -p[i].X * s + p[i].Y * c); double lo = -2, hi = 2, area = 0, mx = 0, my = 0;
            for (int n = 0; n < 40; n++)
            {
                double level = (lo + hi) / 2; var q = new List<(double X, double Y)>(); for (int i = 0; i < 4; i++) { var u = p[i]; var v = p[(i + 1) % 4]; if (u.Y <= level) q.Add(u); if (u.Y <= level != v.Y <= level) { double t = (level - u.Y) / (v.Y - u.Y); q.Add((u.X + (v.X - u.X) * t, level)); } }
                area = mx = my = 0; for (int i = 0; i < q.Count; i++) { var u = q[i]; var v = q[(i + 1) % q.Count]; double k = u.X * v.Y - v.X * u.Y; area += k / 2; mx += (u.X + v.X) * k / 6; my += (u.Y + v.Y) * k / 6; } if (Math.Abs(area) < 2 * Half * Deep) lo = level; else hi = level;
            }
            return ((lo + hi) / 2, area == 0 ? 0 : mx / area, area == 0 ? 0 : my / area);
        }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 312, 188); b.Rect(Ink.Water, 10, Sea, 312, 80); double limit = 2 * Half * 2 * Half / 12 / Deep + Deep / 2 - Deep; bool good = place.Value < limit; b.Say(L(good ? "comes-back" : "falls-over"), 338, 34, 15, good ? Ink.Green : Ink.Red, 0, true); b.Say(L("limit-is", N(limit, 2)), 338, 54, 12.5); Trail.Ground(b, 338, 144, 128, 34); b.Say(L("lean"), 344, 84, 11, Ink.Dim); b.Rect(Ink.Blue, 338, 178, 9, 9); b.Say(L("weight"), 352, 187, 12); b.Rect(Ink.Green, 410, 178, 9, 9); b.Say(L("push"), 424, 187, 12);
        }
        public override void Step(double dt)
        {
            time += dt; if (over > 0) { over += dt; if (over > 2) Hit(0); return; } for (int i = 0; i < 4; i++) { double h = dt / 4; var (_, push, _) = Lies(angle); double g = (Deep + place.Value) * Math.Sin(angle); rate += (-(push - g) * Nature.G / .75 - .55 * rate) * h; angle += rate * h; } trail.Add(time, angle * 180 / Math.PI, 60); if (Math.Abs(angle) > 1.25) over = .01; if (time > 10) Hit(0);
        }
        public override void Moving(Stage s)
        {
            var (keel, push, up) = Lies(angle); double c = Math.Cos(angle), n = Math.Sin(angle); (double X, double Y) On(double x, double y) => (Cx + (x * c + y * n) * Per, Sea - (-x * n + y * c - keel) * Per); double[] P(params double[] p) { var o = new double[p.Length]; for (int i = 0; i < p.Length; i += 2) (o[i], o[i + 1]) = On(p[i], p[i + 1]); return o; }
            s.Shape(Ink.Wood, Ink.Pale, 2, P(-Half, 0, Half, 0, Half, .07, -Half, .07)); s.Shape(Ink.Wood, Ink.Pale, 2, P(-Half, 0, -Half + .07, 0, -Half + .07, Tall, -Half, Tall)); s.Shape(Ink.Wood, Ink.Pale, 2, P(Half - .07, 0, Half, 0, Half, Tall, Half - .07, Tall)); double at = Deep + place.Value; s.Line(Ink.Stone, 3, P(0, .05, 0, at)); var w = On(0, at); s.Shape(Ink.Stone, Ink.Text, 1.2, P(-.13, at - .13, .13, at - .13, .13, at + .13, -.13, at + .13)); s.Line(Ink.Blue.With(.7), 2, 12, Sea, 320, Sea);
            s.Arrow(Ink.Blue, 4.5, w.X, w.Y, w.X, w.Y + 46); double px = Cx + push * Per, py = Sea - (up - keel) * Per; s.Dot(Ink.Green, px, py, 4); s.Arrow(Ink.Green, 4.5, px, py, px, py - 46); trail.Show(s, Ink.Gold); if (over > 0) s.Say(L("tips"), 316, 30, 13, Ink.Red, 1, true);
        }
    }

    /// <summary>Two scales beside one gas (page 3.1). How fast the dots go is the root of the absolute temperature.</summary>
    sealed class Scales : Picture
    {
        Slider warm; readonly List<(double X, double Y, double Vx, double Vy)> dots = new();
        protected override void Begin() { High = 210; warm = Slide(L("temperature"), 0, 600, 288, x => N(x) + " K"); var r = new Random(4); for (int i = 0; i < 60; i++) { double a = r.NextDouble() * 6.283, v = Math.Sqrt(-Math.Log(1 - r.NextDouble() * .95)); dots.Add((16 + r.NextDouble() * 178, 16 + r.NextDouble() * 178, v * Math.Cos(a), v * Math.Sin(a))); } }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 190, 190); b.BoxLine(Ink.Stone, 3, 10, 10, 190, 190, 3); double Y(double k) => 178 - k / 600 * 150; double t = warm.Value; foreach (var (x, off, unit) in new[] { (272.0, Nature.Kelvin, "°C"), (368.0, 0.0, "K") })
            {
                b.BoxLine(Ink.Pale, 2, x - 7, 18, 14, 172, 7); b.Dot(Ink.Red, x, 186, 11); b.Rect(Ink.Red, x - 4, Y(t), 8, 186 - Y(t)); for (double v = off > 0 ? -200 : 0; v <= (off > 0 ? 300 : 600); v += 100) { double y = Y(v + off); b.Line(Ink.Dim, 1, x + 9, y, x + 15, y); b.Say(N(v), x + 19, y + 4, 11, Ink.Dim); } b.Say(N(t - off) + " " + unit, x - 14, Y(t) + 5, 14, Ink.Gold, 1, true);
            }
            foreach (var (k, n) in new[] { (273.15, L("freezes")), (373.15, L("boils")) }) { b.Dash(Ink.Blue.With(.6), 1, 3, 262, Y(k), 484, Y(k)); b.Say(n, 484, Y(k) - 4, 11, Ink.Blue, 1); } b.Say(L("dots-speed", N(Math.Sqrt(t / 288.15) * 100)), 484, 204, 11, Ink.Dim, 1);
        }
        public override void Step(double dt) { double f = 60 * Math.Sqrt(warm.Value / 288); for (int i = 0; i < dots.Count; i++) { var (x, y, vx, vy) = dots[i]; x += vx * f * dt; y += vy * f * dt; if (x < 16 || x > 194) { vx = -vx; x = Math.Clamp(x, 16, 194); } if (y < 16 || y > 194) { vy = -vy; y = Math.Clamp(y, 16, 194); } dots[i] = (x, y, vx, vy); } }
        public override void Moving(Stage s) { var k = Ink.Mix(Ink.Blue, Ink.Red, (warm.Value - 100) / 450); foreach (var (x, y, _, _) in dots) s.Dot(k, x, y, 3.4); }
    }

    /// <summary>Falling (page 7.7): the drag grows with the square of the speed until it is as large as the weight.</summary>
    sealed class Falling : Picture
    {
        Slider weight; double v, time, way; readonly Trail trail = new(226, 116, 150, 122, 16); const double Broad = .7;
        protected override void Begin() { High = 206; weight = Slide(L("weight"), 10, 200, 80, x => N(x) + " kg"); }
        double Ends => Math.Sqrt(2 * weight.Value * Nature.G / (1.225 * Broad));
        protected override void Change() { v = time = 0; trail.Clear(); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 200, 186); b.Rect(Ink.Hole, 226, 20, 116, 136); b.Line(Ink.Dim, 1.2, 226, 150, 342, 150); double y = 150 - Ends / 75 * 122; b.Dash(Ink.Green, 1.4, 3, 226, y, 342, y); b.Say(L("speed-over-time"), 226, 172, 11, Ink.Dim); double t = 30; b.Tell(358, ref t, L("weight"), N(weight.Value * Nature.G) + " N", Ink.Blue); t += 82; b.Tell(358, ref t, L("ends-at"), N(Ends) + " m/s", Ink.Green);
        }
        public override void Step(double dt) { for (int i = 0; i < 4; i++) v += (Nature.G - Nature.Push(v) * Broad / weight.Value) * dt / 4; way = (way + v * dt * 4) % 60; time += dt; trail.Add(time, v, 75); if (time > 17) Change(); }
        public override void Moving(Stage s)
        {
            for (int k = 0; k < 7; k++) for (double y = 196 - (way * (1 + k % 2 * .25) + k * 23) % 60; y > 12; y -= 60) { double to = Math.Min(194, y + Math.Min(26, v * .5)); if (to > y + 2) s.Line(Ink.Text.With(.22), 1.4, 24 + k * 29, y, 24 + k * 29, to); }
            double drag = Nature.Push(v) * Broad, w = weight.Value * Nature.G, big = 60 / Math.Max(w, 1); s.Put("person", 80, 40, b => { b.Line(Ink.Pale, 7, -18, 2, 14, 2); b.Dot(Ink.Pale, 22, 0, 6); b.Line(Ink.Pale, 4, -18, 2, -32, -8); b.Line(Ink.Pale, 4, -16, 3, -31, 8); b.Line(Ink.Pale, 4, 10, 2, 16, -13); b.Line(Ink.Pale, 4, 8, 3, 15, 14); }, 110, 104); s.Arrow(Ink.Blue, 5, 106, 112, 106, 172); s.Arrow(Ink.Red, 5, 106, 96, 106, 96 - drag * big); trail.Show(s, Ink.Gold);
            s.Say(L("drag"), 358, 71, 12.5); s.Say(N(drag) + " N", 358, 88, 14, Ink.Red, 0, true); s.Say(L("speed-now"), 358, 112, 12.5); s.Say(N(v) + " m/s", 358, 129, 14, Ink.Gold, 0, true);
        }
    }

    /// <summary>How much runway it takes (pages 9.7 and 9.8): 196 metres on a standard day. The run goes with the square of the speed over the ground, and thin air takes speed from the wing and thrust from the engine.</summary>
    sealed class TakeOff : Picture
    {
        bool winds; Slider height, warm, weight, wind; double run, lifts, pace, dense, time; const double X0 = 26, Usual = 196, V = 28, A = 2; double Per => winds ? .92 : .62;
        public static Picture For(Dictionary<string, string> set) => new TakeOff { winds = set.TryGetValue("slider", out var s) && s == "wind" };
        protected override void Begin() { High = 152; if (winds) { wind = Slide(L("wind"), -10, 15, 0, x => Math.Abs(x) < .5 ? L("no-wind") : L(x > 0 ? "head-wind" : "tail-wind", N(Math.Abs(x), 1))); return; } height = SlideOf(L("height"), 0, 2500, 0, x => N(x) + " m"); warm = SlideOf(L("temperature"), -20, 45, 15, x => N(x) + " °C"); weight = SlideOf(L("weight"), 800, 1200, 1000, x => N(x) + " kg"); }
        protected override void Change()
        {
            if (winds) { (lifts, pace, dense) = (V - wind.Value, A, 1.225); run = lifts * lifts / (2 * A); } else { dense = Nature.Density(warm.Value, Nature.StandardPressure(height.Value)); double thin = dense / 1.225, load = weight.Value / 1000; lifts = V * Math.Sqrt(load / thin); pace = A * thin / load; run = lifts * lifts / (2 * pace); } time = 0;
        }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 88); b.Rect(Ink.Stone.With(.4), 10, 74, 472, 24); for (int m = 0; m <= (winds ? 450 : 700); m += 100) { double x = X0 + m * Per; b.Line(Ink.Dim, 1, x, 92, x, 98); b.Say(m + " m", x, 90, 10.5, Ink.Dim, m == 0 ? .3 : .5); } b.Dash(Ink.Dim, 1.4, 3, X0 + Usual * Per, 20, X0 + Usual * Per, 78); b.Say(L("usual-run"), X0 + Usual * Per + 5, 28, 11, Ink.Dim); double end = Math.Min(478, X0 + run * Per); b.Line(Ink.Gold, 2.4, end, 34, end, 80);
            double Cell(double x, string n, string v, double[] k) { b.Say(n, x, 118, 12.5); b.Say(v, x, 136, 14.5, k, 0, true); return x; } Cell(16, L("the-run"), N(run) + " m", Ink.Gold); if (winds) { Cell(150, L("over-ground"), N(lifts, 1) + " m/s", Ink.Text); Cell(300, L("through-air"), N(V) + " m/s", Ink.Blue); } else { Cell(130, L("lifts-off"), N(lifts, 1) + " m/s", Ink.Blue); Cell(262, L("speeds-up"), N(pace, 2) + " m/s²", Ink.Green); Cell(378, L("density"), N(dense, 3), Ink.Text); }
        }
        public override void Step(double dt) { time += dt * 2.2; if (time > lifts / pace + 5) time = 0; }
        public override void Moving(Stage s) { double roll = lifts / pace, t = Math.Min(time, roll), more = Math.Max(0, time - roll), x = X0 + (pace * t * t / 2 + lifts * more) * Per, up = more * more * 2.6 + more * 3; if (x < 462 && up < 44) s.Put("plane", 72, 36, b => { b.C.Scale(.5, .5); Forces.Side(b); }, Math.Max(44, x), 65 - up, more > 0 ? -8 : 0); }
    }
}
