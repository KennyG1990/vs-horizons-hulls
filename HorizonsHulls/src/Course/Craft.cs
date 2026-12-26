using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace HorizonsHulls.Course
{
    /// <summary>The aeroplane of the course as a solid body, made of flat faces, so that it can be seen from anywhere and its controls move. X goes ahead, Y to the left, Z up, in metres, from the centre of gravity.</summary>
    sealed class Craft
    {
        public double Roll, Pitch, Yaw, Aileron, Elevator, Rudder, Dihedral = 5, Fin = 1;          // degrees. Roll: right wing down. Pitch: nose up. Yaw: nose right. Aileron: the right one up. Elevator: up. Rudder: to the right
        public double Aside, Above, Per = 20, Cx, Cy;                                              // from where it is seen: degrees round it, 0 from behind, and degrees above. Pixels for a metre

        (double X, double Y, double Z) Turned((double X, double Y, double Z) p)
        {
            double r = Math.PI / 180, c, s; (c, s) = (Math.Cos(Roll * r), Math.Sin(Roll * r)); p = (p.X, p.Y * c - p.Z * s, p.Y * s + p.Z * c); (c, s) = (Math.Cos(Pitch * r), Math.Sin(Pitch * r)); p = (p.X * c - p.Z * s, p.Y, p.X * s + p.Z * c); (c, s) = (Math.Cos(Yaw * r), Math.Sin(-Yaw * r)); return (p.X * c - p.Y * s, p.X * s + p.Y * c, p.Z);
        }
        /// <summary>Where a place lies in the picture, and how near it is. In the world: not turned with the aircraft.</summary>
        public (double X, double Y, double Near) World(double x, double y, double z) { double r = Math.PI / 180, c = Math.Cos(Aside * r), s = Math.Sin(Aside * r), fx = x * c + y * s, fy = -x * s + y * c; (c, s) = (Math.Cos(Above * r), Math.Sin(Above * r)); return (Cx - fy * Per, Cy - (z * c + fx * s) * Per, z * s - fx * c); }
        public (double X, double Y, double Near) On(double x, double y, double z) { var p = Turned((x, y, z)); return World(p.X, p.Y, p.Z); }

        static (double X, double Y, double Z)[] Four(double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3, double x4, double y4, double z4) => new[] { (x1, y1, z1), (x2, y2, z2), (x3, y3, z3), (x4, y4, z4) };

        public void Show(Stage s)
        {
            var faces = new List<((double X, double Y, double Z)[] P, double[] K)>(); double r = Math.PI / 180;
            // the body: four sides between its frames
            var frames = new (double X, double W, double Up, double Down)[] { (2.3, .22, .16, .2), (1.9, .46, .3, .42), (.7, .56, .42, .55), (.2, .55, .95, .55), (-.9, .5, .9, .5), (-1.7, .36, .4, .4), (-4.4, .08, .22, .02) };
            for (int i = 0; i + 1 < frames.Length; i++) { var a = frames[i]; var b = frames[i + 1]; var k = i is 2 or 3 or 4 ? Ink.Mix(Ink.Blue, Ink.Wood, .55) : Ink.Wood; foreach (int side in new[] { -1, 1 }) faces.Add((Four(a.X, side * a.W, -a.Down, a.X, side * a.W, a.Up * .5, b.X, side * b.W, b.Up * .5, b.X, side * b.W, -b.Down), Ink.Wood)); foreach (int side in new[] { -1, 1 }) faces.Add((Four(a.X, side * a.W, a.Up * .5, b.X, side * b.W, b.Up * .5, b.X, side * b.W * .6, b.Up, a.X, side * a.W * .6, a.Up), k)); faces.Add((Four(a.X, -a.W * .6, a.Up, a.X, a.W * .6, a.Up, b.X, b.W * .6, b.Up, b.X, -b.W * .6, b.Up), k)); faces.Add((Four(a.X, -a.W, -a.Down, a.X, a.W, -a.Down, b.X, b.W, -b.Down, b.X, -b.W, -b.Down), Ink.Wood)); }
            // a flat surface with a hinged part at its back edge
            void Hinged(System.Func<double, double, double, (double, double, double)> at, double front, double hinge, double back, double from, double to, double turn, double[] k) { double c = Math.Cos(turn * r), q = Math.Sin(turn * r), len = hinge - back; faces.Add((new[] { at(hinge, from, 0), at(hinge, to, 0), at(hinge - len * c, to, len * q), at(hinge - len * c, from, len * q) }.Select(p => (p.Item1, p.Item2, p.Item3)).ToArray(), k)); if (front > hinge) faces.Add((new[] { at(front, from, 0), at(front, to, 0), at(hinge, to, 0), at(hinge, from, 0) }, Ink.Pale)); }
            double cd = Math.Cos(Dihedral * r), sd = Math.Sin(Dihedral * r); foreach (int side in new[] { -1, 1 })
            {
                (double, double, double) Wing(double x, double y, double up) => (x, side * (y * cd), y * sd + up - .3); int way = side; Hinged(Wing, .75, -.85, -.85, .4, 2.7, 0, Ink.Pale); Hinged(Wing, .75, -.45, -.85, 2.7, 4.7, side < 0 ? Aileron : -Aileron, Aileron != 0 ? Ink.Gold : Ink.Mix(Ink.Pale, Ink.Wood, .3)); Hinged(Wing, .75, -.85, -.85, 4.7, 5, 0, Ink.Pale);
                Hinged((x, y, up) => (x, side * y, .12 + up), -3.5, -4.05, -4.5, .08, 1.7, Elevator, Elevator != 0 ? Ink.Gold : Ink.Mix(Ink.Pale, Ink.Wood, .3));
            }
            double tall = .2 + 1.35 * Math.Sqrt(Fin); Hinged((x, y, up) => (x, up * -1, y), -3.4, -4.05, -4.6, .2, tall, Rudder, Rudder != 0 ? Ink.Gold : Ink.Mix(Ink.Pale, Ink.Wood, .3));
            // the farthest first
            foreach (var (p, k, _) in faces.Select(f => (P: f.P.Select(q => On(q.X, q.Y, q.Z)).ToArray(), f.K, f.P)).OrderBy(f => f.P.Average(q => q.Near)))
            {
                double ax = p[1].X - p[0].X, ay = p[1].Y - p[0].Y, bx = p[^1].X - p[0].X, by = p[^1].Y - p[0].Y, turned = Math.Abs(ax * by - ay * bx) / Math.Max(1e-6, Math.Sqrt((ax * ax + ay * ay + Sq(p[1].Near - p[0].Near)) * (bx * bx + by * by + Sq(p[^1].Near - p[0].Near)))); var o = new double[p.Length * 2]; for (int i = 0; i < p.Length; i++) (o[2 * i], o[2 * i + 1]) = (p[i].X, p[i].Y); var ink = Ink.Mix(Ink.Mix(k, Ink.Black, .5), k, .3 + .7 * turned); s.Shape(ink, Ink.Mix(ink, Ink.Text, .35), 1, o);
            }
        }
        static double Sq(double v) => v * v * 400;
    }

    /// <summary>How things that swing go on: the roots of their equation tell without waiting. A part below nothing dies out, above nothing it grows, and a pair of roots swings.</summary>
    static class Swings
    {
        public static Complex[] Roots(double[,] a)
        {
            int n = a.GetLength(0); var c = new double[n + 1]; c[n] = 1; var m = new double[n, n];
            for (int k = 1; k <= n; k++) { var t = new double[n, n]; for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { double v = i == j ? c[n - k + 1] : 0; t[i, j] = v; for (int q = 0; q < n; q++) t[i, j] += a[i, q] * m[q, j]; } m = t; double trace = 0; for (int i = 0; i < n; i++) for (int q = 0; q < n; q++) trace += a[i, q] * m[q, i]; c[n - k] = -trace / k; }
            var z = new Complex[n]; for (int i = 0; i < n; i++) z[i] = Complex.Pow(new Complex(.4, .9), i); double big = c.Max(Math.Abs); for (int round = 0; round < 300; round++) for (int i = 0; i < n; i++) { Complex p = 0, d = 1; for (int k = n; k >= 0; k--) p = p * z[i] * 1 + c[k]; for (int j = 0; j < n; j++) if (j != i) d *= z[i] - z[j]; z[i] -= p / d; } return z;
        }
        public static void Go(double[,] a, double[] x, double dt) { int n = x.Length; double[] F(double[] v) { var o = new double[n]; for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) o[i] += a[i, j] * v[j]; return o; } var k1 = F(x); var k2 = F(x.Select((v, i) => v + k1[i] * dt / 2).ToArray()); for (int i = 0; i < n; i++) x[i] += k2[i] * dt; }
    }

    /// <summary>A line that draws itself as time goes on.</summary>
    sealed class Trail
    {
        readonly List<double> all = new(); readonly double x0, w, y0, up, lasts; double next; public Trail(double x0, double w, double y0, double up, double lasts) => (this.x0, this.w, this.y0, this.up, this.lasts) = (x0, w, y0, up, lasts);
        public void Clear() { all.Clear(); next = 0; }
        public void Add(double t, double v, double most) { if (t < next || t > lasts || Math.Abs(v) > most) return; next = t + lasts / 80; all.Add(x0 + t / lasts * w); all.Add(y0 - v / most * up); }
        public void Show(Stage s, double[] k, double wide = 2) { if (all.Count > 3) s.Line(k, wide, all.ToArray()); }
        public static void Ground(Brush b, double x0, double w, double y0, double up) { b.Rect(Ink.Hole, x0, y0 - up - 6, w, 2 * up + 12); b.Line(Ink.Dim, 1, x0, y0, x0 + w, y0); }
    }

    /// <summary>Three axes and three motions (page 10.1).</summary>
    sealed class Axes : Picture
    {
        Slider pitch, roll, yaw; readonly Craft craft = new() { Aside = 32, Above = 24, Per = 25, Cx = 284, Cy = 122 };
        protected override void Begin() { High = 230; pitch = SlideOf(L("pitch"), -30, 30, 8, x => N(x) + "°"); roll = SlideOf(L("roll"), -60, 60, 0, x => N(x) + "°"); yaw = SlideOf(L("yaw"), -45, 45, 0, x => N(x) + "°"); }
        protected override void Change() => (craft.Pitch, craft.Roll, craft.Yaw) = (pitch.Value, roll.Value, yaw.Value);
        protected override void Still(Brush b) { b.Rect(Ink.Hole, 10, 10, 472, 210); double y = 30; foreach (var (k, n) in new[] { (Ink.Blue, "axis-lateral"), (Ink.Gold, "axis-long"), (Ink.Green, "axis-normal") }) { b.Rect(k, 18, y - 9, 10, 10); b.Say(L(n), 34, y, 12.5); y += 19; } }
        public override void Moving(Stage s)
        {
            void Axis(double[] k, double x, double y, double z, double far, bool before) { var a = craft.On(-x * far, -y * far, -z * far); var m = craft.On(x * .3, y * .3, z * .3); var b = craft.On(x * far, y * far, z * far); if (before) { s.Line(k.With(.55), 2, a.X, a.Y, m.X, m.Y); s.Line(k.With(.55), 2, m.X, m.Y, b.X, b.Y); } else { double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)); s.Arrow(k, 2.4, b.X - dx / l * Math.Min(26, l * .2), b.Y - dy / l * Math.Min(26, l * .2), b.X, b.Y); } }
            foreach (bool before in new[] { true, false }) { Axis(Ink.Blue, 0, 1, 0, 6.2, before); Axis(Ink.Gold, 1, 0, 0, 5.6, before); Axis(Ink.Green, 0, 0, 1, 2.9, before); if (before) craft.Show(s); }
            var o = craft.On(0, 0, 0); s.Dot(Ink.Red, o.X, o.Y, 4);
        }
    }

    /// <summary>Stick and pedals (page 10.5): what moves at the wings and the tail, and what the aircraft does then. As long as the stick is held to the side it goes on rolling.</summary>
    sealed class Controls : Picture
    {
        Slider back, aside, feet; double pitch, roll, yaw; readonly Craft craft = new() { Aside = 0, Above = 26, Per = 26, Cx = 166, Cy = 108 };
        protected override void Begin() { High = 212; static string Part(double v, string a, string b) => Math.Abs(v) < .03 ? L("middle") : N(Math.Abs(v) * 100) + " % " + (v > 0 ? a : b); back = SlideOf(L("stick-back"), -1, 1, .4, x => Part(x, L("is-back"), L("is-ahead"))); aside = SlideOf(L("stick-aside"), -1, 1, 0, x => Part(x, L("is-right"), L("is-left"))); feet = SlideOf(L("pedals"), -1, 1, 0, x => Part(x, L("is-right"), L("is-left"))); }
        static double Dead(double v) => Math.Abs(v) < .03 ? 0 : v;
        protected override void Change() { craft.Elevator = Dead(back.Value) * 24; craft.Aileron = Dead(aside.Value) * 20; craft.Rudder = Dead(feet.Value) * 24; }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 312, 192); double x = 408, y = 58; b.Box(Ink.Hole, x - 34, y - 34, 68, 68, 6); b.Line(Ink.Faint, 1, x - 30, y, x + 30, y); b.Line(Ink.Faint, 1, x, y - 30, x, y + 30); double sx = x + Dead(aside.Value) * 26, sy = y + Dead(back.Value) * 26; b.Line(Ink.Stone, 5, x, y, sx, sy); b.Dot(Ink.Gold, sx, sy, 7); b.Say(L("stick"), x, y + 48, 11, Ink.Dim, .5);
            double f = Dead(feet.Value) * 9; foreach (int side in new[] { -1, 1 }) b.Box(Ink.Stone, x + side * 18 - 9, 118 - side * f, 18, 16, 3); b.Say(L("pedals"), x, 158, 11, Ink.Dim, .5);
            double at = 172; void Tells(double v, string a, string c) { if (Dead(v) == 0) return; b.Say(L(v > 0 ? a : c), x, at, 11.5, Ink.Text, .5); at += 14; } Tells(back.Value, "says-back", "says-ahead"); Tells(aside.Value, "says-right", "says-left"); Tells(feet.Value, "says-foot-right", "says-foot-left");
        }
        public override void Step(double dt) { double k = 1 - Math.Exp(-dt * 2.2); pitch += (Dead(back.Value) * 16 - pitch) * k; yaw += (Dead(feet.Value) * 16 - yaw) * k; roll += Dead(aside.Value) * 48 * dt; if (roll > 180) roll -= 360; else if (roll < -180) roll += 360; }
        public override void Moving(Stage s) { (craft.Pitch, craft.Roll, craft.Yaw) = (pitch, roll, yaw); craft.Show(s); if (Math.Abs(roll) > 1) s.Say(L("bank-is", N(Math.Abs(roll))), 20, 194, 12, Ink.Dim); }
    }

    /// <summary>
    /// After a push the aircraft is left alone (page 10.4). Slip, roll and yaw work on each other as in the equations every builder uses, with figures of a small aeroplane at 40 metres a second.
    /// Large fin and little dihedral: it winds itself into a spiral. Much dihedral and a small fin: it goes on swinging, the Dutch roll.
    /// </summary>
    sealed class RollYaw : Picture
    {
        const double V = 40, Lasts = 14; Slider fin, dihedral; double[,] a; double[] x = new double[4]; double time, head; int ends; double half; readonly Craft craft = new() { Above = 16, Per = 24, Cx = 132, Cy = 96 }; readonly Trail bank = new(276, 206, 66, 40, Lasts), nose = new(276, 206, 66, 40, Lasts);
        protected override void Begin() { High = 196; fin = SlideOf(L("fin"), .3, 2, 1, x => N(x * 100) + " %"); dihedral = SlideOf(L("dihedral"), 0, 12, 5, x => N(x, 1) + "°"); }
        internal static double[,] Equation(double fin, double dihedral)
        {
            double q = Nature.Push(V), s = Nature.WingArea, b = Nature.Span, m = 1000, ix = 1200, iz = 2400, t = b / (2 * V), roll = q * s * b / ix, yaw = q * s * b / iz;
            return new[,] { { q * s * (-.1 - .21 * fin) / (m * V), 0, -1, Nature.G / V }, { roll * (-.0178 * dihedral - .008 * fin), roll * -.47 * t, roll * .12 * t, 0 }, { yaw * (-.03 + .095 * fin), yaw * -.04 * t, yaw * (-.02 - .08 * fin) * t, 0 }, { 0, 1, 0, 0 } };
        }
        protected override void Change()
        {
            a = Equation(craft.Fin = fin.Value, craft.Dihedral = dihedral.Value); Again(); var roots = Swings.Roots(a); double slow = double.MinValue, damp = 1; foreach (var z in roots) if (Math.Abs(z.Imaginary) > .01) damp = -z.Real / z.Magnitude; else slow = Math.Max(slow, z.Real);
            ends = slow > .002 ? 1 : damp < .15 ? 2 : 0; half = ends == 1 ? Math.Log(2) / slow : ends == 2 ? Math.Log(2) / Math.Max(1e-3, -roots.Where(z => Math.Abs(z.Imaginary) > .01).Max(z => z.Real)) : Math.Log(2) / Math.Max(1e-3, -slow);
        }
        void Again() { x = new[] { 0, 0, 0, 14 * Math.PI / 180 }; time = head = 0; bank.Clear(); nose.Clear(); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 252, 176); Trail.Ground(b, 276, 206, 66, 40); b.Say(L("bank"), 282, 124, 12.5, Ink.Gold, 0, true); b.Say(L("heading"), 282 + b.Wide(L("bank"), 12.5, true) + 16, 124, 12.5, Ink.Blue, 0, true); b.Say(L("seconds", N(Lasts)), 480, 124, 11, Ink.Dim, 1);
            b.Say(L(ends == 0 ? "it-settles" : ends == 1 ? "it-spirals" : "it-dutches"), 276, 150, 15, ends == 0 ? Ink.Green : Ink.Red, 0, true); b.Say(L(ends == 0 ? "bank-dies" : ends == 1 ? "bank-doubles" : "swing-halves", N(half)), 276, 170, 12.5);
        }
        public override void Step(double dt) { dt *= 1.3; for (int i = 0; i < 4; i++) Swings.Go(a, x, dt / 4); time += dt; head += x[2] * dt * 180 / Math.PI; bank.Add(time, x[3] * 180 / Math.PI, 60); nose.Add(time, head, 60); if (time > Lasts + 1.5 || Math.Abs(x[3]) > 1.4) Again(); }
        public override void Moving(Stage s) { (craft.Roll, craft.Yaw) = (x[3] * 180 / Math.PI, Math.Clamp(head, -60, 60)); craft.Show(s); nose.Show(s, Ink.Blue, 1.8); bank.Show(s, Ink.Gold, 2.2); }
    }

    /// <summary>Dihedral (page 10.3): the bank makes the aircraft slip, and only the slip lets the lower wing lift more. The yaw is left out here.</summary>
    sealed class Slip : Picture
    {
        const double V = 40, Start = 18; Slider dihedral; double beta, rate, bank, time, still; readonly Craft craft = new() { Above = 6, Per = 22, Cx = 166, Cy = 100 };
        protected override void Begin() { High = 208; dihedral = Slide(L("dihedral"), -5, 10, 5, x => N(x, 1) + "°"); }
        protected override void Change() { craft.Dihedral = dihedral.Value; Again(); }
        void Again() { beta = rate = time = still = 0; bank = Start * Math.PI / 180; }
        protected override void Still(Brush b) { b.Rect(Ink.Hole, 10, 10, 312, 188); double y = 30; foreach (string n in new[] { "slips", "angle-low", "angle-high" }) { b.Say(L(n), 338, y, 12.5); y += 41; } b.Say(dihedral.Value > .5 ? L("rolls-back") : dihedral.Value < -.5 ? L("rolls-on") : L("bank-stays"), 338, y, 14, dihedral.Value > .5 ? Ink.Green : dihedral.Value < -.5 ? Ink.Red : Ink.Text, 0, true); }
        public override void Step(double dt)
        {
            double q = Nature.Push(V), k = q * Nature.WingArea * Nature.Span / 1200; for (int i = 0; i < 4; i++) { double h = dt * 1.2 / 4; beta += (Nature.G / V * Math.Sin(bank) - .15 * beta) * h; rate += k * (-.0178 * dihedral.Value * beta - .47 * rate * Nature.Span / (2 * V)) * h; bank += rate * h; } time += dt;
            if (time > 9 || Math.Abs(bank) > 1 || dihedral.Value > .5 && bank < .01) still += dt; if (still > 0) { rate = 0; if (dihedral.Value > .5) bank = Math.Max(bank, 0); } if (still > 1.2) Again();
        }
        public override void Moving(Stage s)
        {
            craft.Roll = bank * 180 / Math.PI; craft.Show(s); double slip = beta * V, more = beta * dihedral.Value * Math.PI / 180 * 180 / Math.PI, level = Nature.AngleFor(Nature.LiftNeeded(V)), low = level + more, high = level - more;
            // the lift of each half of the wing, square to it
            foreach (int side in new[] { -1, 1 }) { double len = (side < 0 ? low : high) / level * 1.7; var a = craft.On(0, side * 2.6, .1); var e = craft.On(0, side * 2.6, .1 + len); s.Arrow(Ink.Green, 4, a.X, a.Y, e.X, e.Y); }
            if (slip > .3) { double w = Math.Min(70, slip * 7); foreach (double y in new[] { 150, 164, 178 }) s.Arrow(Ink.Blue.With(.8), 2, 306, y, 306 - w, y - 0); s.Say(L("slip-air"), 306, 194, 11.5, Ink.Blue, 1); }
            s.Say(N(slip, 1) + " m/s", 338, 47, 14, Ink.Blue, 0, true); s.Say(N(low, 2) + "°", 338, 88, 14, Ink.Gold, 0, true); s.Say(N(high, 2) + "°", 338, 129, 14, Ink.Gold, 0, true);
        }
    }

    /// <summary>Adverse yaw (page 10.6), seen from above: the wing that lifts more is held back more. How much the cures take away are typical shares.</summary>
    sealed class AdverseYaw : Picture
    {
        // Rolling to the left at 38 metres a second: half of it comes from the ailerons, half from the rolling itself. Both follow from the lift coefficient.
        static readonly double[] left = { 1, .5, .35, -.35, 0 }; double time, yaw, rate, bank, turning, most; readonly Craft craft = new() { Above = 90, Per = 17, Cx = 128, Cy = 118 }; readonly Trail nose = new(276, 206, 84, 40, 5);
        protected override void Begin() { High = 208; Choices = new[] { L("plain"), L("differential"), "Frise", L("spoiler"), L("with-rudder") }; }
        protected override void Change()
        {
            double v = 38, q = Nature.Push(v), cl = Nature.LiftNeeded(v), area = q * Nature.WingArea, half = .12; double each(double c) => area / 2 * c * c / (Math.PI * Nature.Aspect * Nature.Even); double by = (each(cl + half) - each(cl - half)) * 2.12 + cl / 8 * .6 * Nature.Span / (2 * v) * area * Nature.Span;
            turning = by * left[Chosen]; most = turning / (area * Nature.Span * .065) * 180 / Math.PI; time = yaw = rate = bank = 0; nose.Clear();
        }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 252, 188); Trail.Ground(b, 276, 206, 84, 40); b.Say(L("nose-right"), 282, 54, 11, Ink.Dim); b.Say(L("nose-left"), 282, 122, 11, Ink.Dim); b.Say(L("where-nose"), 276, 26, 12.5, Ink.Text); b.Say(L("roll-left"), 18, 26, 12.5, Ink.Text, 0, true);
            b.Say(Math.Abs(most) < .1 ? L("nose-stays") : L(most > 0 ? "nose-away" : "nose-into", N(Math.Abs(most), 1)), 276, 158, 14, most > .1 ? Ink.Red : Ink.Green, 0, true); b.Say(L("typical-shares"), 480, 194, 11, Ink.Dim, 1); b.Say(L("drag-more"), 276, 176, 12.5, Ink.Red);
        }
        public override void Step(double dt)
        {
            time += dt; bool on = time is > .5 and < 3; double push = on ? 1 : 0, area = Nature.Push(38) * Nature.WingArea * Nature.Span; craft.Aileron += ((on ? -18 : 0) - craft.Aileron) * Math.Min(1, dt * 9); craft.Rudder += ((on && Chosen == 4 ? -14 : 0) - craft.Rudder) * Math.Min(1, dt * 9);
            for (int i = 0; i < 4; i++) { double h = dt / 4; rate += ((turning * push - area * .065 * yaw) / 2400 - 1.6 * rate) * h; yaw += rate * h; } bank += (on ? -14 : 0) * dt; nose.Add(time, yaw * 180 / Math.PI, 10); if (time > 6) { time = yaw = rate = bank = 0; nose.Clear(); }
        }
        public override void Moving(Stage s)
        {
            craft.Yaw = yaw * 180 / Math.PI * 1.8; craft.Roll = bank; craft.Show(s); bool on = time is > .5 and < 3; double more = on ? turning / 2.12 * .042 : 0; foreach (int side in new[] { -1, 1 }) { var a = craft.On(-1, side * 2.6, 0); s.Arrow(Ink.Red, 4, a.X, a.Y, a.X, a.Y + 24 + (side < 0 ? 1 : -1) * more); }
            s.Line(Ink.Faint, 1, craft.Cx, 60, craft.Cx, 20); var n = craft.On(2.6, 0, 0); var m = craft.On(5.2, 0, 0); s.Arrow(Ink.Gold, 2.4, n.X, n.Y, m.X, m.Y); nose.Show(s, Ink.Gold, 2.2);
            if (on && Chosen == 3) { var p = craft.On(-.3, 2.6, .3); var q = craft.On(-.3, 4, .3); s.Line(Ink.Gold, 4, p.X, p.Y, q.X, q.Y); }
        }
    }
}
