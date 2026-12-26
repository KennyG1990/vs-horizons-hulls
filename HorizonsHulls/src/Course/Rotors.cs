using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>Shapes that several rotor pictures share.</summary>
    static class Heli
    {
        /// <summary>From the side, flying to the right, with the middle of the rotor at hx, hy.</summary>
        public static void Side(Brush b, double hx, double hy)
        {
            b.Shape(Ink.Wood, Ink.Pale, 1.4, hx + 34, hy + 34, hx + 24, hy + 18, hx + 4, hy + 13, hx - 14, hy + 16, hx - 58, hy + 18, hx - 60, hy + 22, hx - 16, hy + 36, hx + 6, hy + 44, hx + 28, hy + 42); b.Shape(Ink.Blue.With(.4), Ink.Pale, 1, hx + 31, hy + 31, hx + 22, hy + 20, hx + 9, hy + 18, hx + 9, hy + 31); b.Shape(Ink.Pale, Ink.Hole, 1, hx - 56, hy + 19, hx - 62, hy + 4, hx - 56, hy + 4, hx - 48, hy + 19);
            b.Line(Ink.Stone, 2, hx - 14, hy + 52, hx + 30, hy + 52); b.Line(Ink.Stone, 2, hx - 6, hy + 40, hx - 8, hy + 52); b.Line(Ink.Stone, 2, hx + 18, hy + 43, hx + 20, hy + 52); b.Line(Ink.Stone, 4, hx, hy + 13, hx, hy);
        }
        /// <summary>A disc seen from above in small pieces, coloured by place. It turns against the clock, and the angle counts from the tail.</summary>
        public static void Disc(Brush b, double cx, double cy, double big, int rings, int steps, System.Func<double, double, double[]> colour)
        {
            for (int i = 0; i < rings; i++) for (int k = 0; k < steps; k++) { double r0 = i / (double)rings, r1 = (i + 1.0) / rings, a0 = k * 2 * Math.PI / steps, a1 = a0 + 2 * Math.PI / steps; var ink = colour((r0 + r1) / 2, (a0 + a1) / 2); r1 = Math.Min(1, r1 + .6 / big); a1 += .6 / (big * r1); double X(double r, double a) => cx + big * r * Math.Sin(a); double Y(double r, double a) => cy + big * r * Math.Cos(a); b.Fill(ink, X(r0, a0), Y(r0, a0), X(r1, a0), Y(r1, a0), X(r1, a1), Y(r1, a1), X(r0, a1), Y(r0, a1)); }
        }
        public static void Blades(Stage s, double cx, double cy, double big, double turned) => s.Put("blades" + big, 14, 2 * big, b => { b.Shape(Ink.Text.With(.9), Ink.Hole, 1, -3, -big, 3, -big, 3, big, -3, big); b.Dot(Ink.Stone, 0, 0, 6); }, cx, cy, -turned);
    }

    /// <summary>
    /// The three controls of a helicopter (page 13.2). The collective turns all blades alike. The cyclic lets each of them turn to and fro once in every round, and since a rotor gives way a quarter turn later, the smallest angle comes a quarter turn before the side to which the disc shall sink.
    /// </summary>
    sealed class Helicopter : Picture
    {
        Slider all, stick, feet; double turned, head, lean; const double Cx = 100, Cy = 104, Big = 84, Hover = 8, Most = 5;
        protected override void Begin() { High = 208; all = SlideOf(L("collective"), 4, 12, 8, x => N(x, 1) + "°"); stick = SlideOf(L("cyclic"), -1, 1, .6, x => Math.Abs(x) < .03 ? L("middle") : N(Math.Abs(x) * 100) + " % " + (x > 0 ? L("is-ahead") : L("is-back"))); feet = SlideOf(L("pedals"), -1, 1, 0, x => Math.Abs(x) < .03 ? L("middle") : N(Math.Abs(x) * 100) + " % " + (x > 0 ? L("is-right") : L("is-left"))); }
        double Stick => Math.Abs(stick.Value) < .03 ? 0 : stick.Value; double Feet => Math.Abs(feet.Value) < .03 ? 0 : feet.Value;
        /// <summary>The blade's angle at a place of the round, counted from the tail. A quarter turn before the front is the right side.</summary>
        double Angle(double a) => all.Value - Most * Stick * Math.Sin(a);
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 180, 188); Heli.Disc(b, Cx, Cy, Big, 1, 60, (_, a) => Ink.Mix(new[] { .1, .22, .3, 1 }, Ink.Gold, Math.Pow(Math.Clamp((Angle(a) + 1) / 18, 0, 1), 1.1))); b.Dot(Ink.Hole.With(.55), Cx, Cy, Big * .55); b.Arrow(Ink.Text, 3, 22, 40, 22, 16); b.Say(L("ahead"), 30, 25, 11.5); b.Say(N(Angle(Math.PI / 2), 1) + "°", Cx + Big - 4, Cy + 4, 12.5, Ink.Text, 1, true); b.Say(N(Angle(-Math.PI / 2), 1) + "°", Cx - Big + 4, Cy + 4, 12.5, Ink.Text, 0, true);
            b.Rect(Ink.Hole, 198, 10, 130, 88); b.Say(L("this-blade"), 204, 26, 11.5, Ink.Dim); b.Line(Ink.Hair, 1, 206, 66, 320, 66); b.Rect(Ink.Hole, 198, 104, 130, 94); double x = 344, y = 30; b.Tell(x, ref y, L("height"), all.Value > Hover + .15 ? L("it-rises") : all.Value < Hover - .15 ? L("it-sinks") : L("it-holds"), Ink.Green); b.Tell(x, ref y, L("the-disc"), Stick > 0 ? L("leans-ahead") : Stick < 0 ? L("leans-back") : L("is-level"), Ink.Gold); b.Tell(x, ref y, L("the-nose"), Feet > 0 ? L("turns-right") : Feet < 0 ? L("turns-left") : L("stays"), Ink.Blue); b.Say(L("quarter-later"), x, y + 2, 11, Ink.Dim); b.Say(L("motion-drawn"), x, y + 18, 11, Ink.Dim);
        }
        public override void Step(double dt) { turned = (turned + dt * 70) % 360; head = (head + dt * Feet * 40) % 360; lean += (Stick * 11 - lean) * (1 - Math.Exp(-dt * 3)); }
        public override void Moving(Stage s)
        {
            s.Put("above", 40, 120, b => { b.Shape(Ink.Wood, Ink.Pale, 1.4, -11, -22, 0, -34, 11, -22, 11, 6, 3, 18, 2, 54, -2, 54, -3, 18, -11, 6); b.Shape(Ink.Blue.With(.4), Ink.Pale, 1, -8, -20, 0, -29, 8, -20, 8, -10, -8, -10); b.Line(Ink.Stone, 2.4, 5, 46, 5, 58); }, Cx, Cy, head, null, .82, .82); Heli.Blades(s, Cx, Cy, Big, turned); double a = turned * Math.PI / 180; s.Dot(Ink.Gold, Cx + Big * .8 * Math.Sin(a), Cy + Big * .8 * Math.Cos(a), 5);
            double angle = Angle(a); s.Put("cut", 100, 40, b => Blade.Cut(b, 88, Ink.Wood, Ink.Pale), 262, 66, -angle * 1.6); s.Say(N(angle, 1) + "°", 322, 90, 13, Ink.Gold, 1, true);
            const double hx = 262, hy = 136; s.Put("side", 130, 60, b => Heli.Side(b, 13, -26), hx - 13, hy + 26); double c = Math.Cos(lean * Math.PI / 180), n = Math.Sin(lean * Math.PI / 180); s.Line(Ink.Text, 3, hx - 56 * c, hy - 56 * n, hx + 56 * c, hy + 56 * n); double up = 24 * all.Value / Hover; s.Arrow(Ink.Green, 4, hx, hy - 2, hx + up * n, hy - 2 - up * c);
        }
    }

    /// <summary>
    /// Hovering near the ground (page 13.3). How much power the ground saves is the rule that was measured in flight with many helicopters. The way of the air is the simplest one that ends at the ground and loses no air on the way.
    /// </summary>
    sealed class NearGround : Picture
    {
        Slider height; double part, high; readonly List<(double X, double Y)[]> ways = new(); double clock; const double R = Nature.RotorRadius, Per = 7.6, Foot = 192, Cx = 150, Draw = 7.14; const int Points = 70;
        protected override void Begin() { High = 208; height = Slide(L("height"), .45, 2, 2, x => L("diameters", N(x, 2))); }
        internal static double Share(double diameters) => Math.Min(1, 1 / (.9926 + .0379 / (diameters * diameters)));
        /// <summary>How fast it sinks at a height above the ground, along the middle.</summary>
        double Down(double y) { double behind = high - y; return Draw * part * (1 + behind / Math.Sqrt(behind * behind + R * R)) * (1 - Math.Exp(-2.4 * y / R)); }
        protected override void Change()
        {
            high = height.Value * 2 * R; part = Share(height.Value); ways.Clear();
            foreach (double a in new[] { .12, .36, .6, .84 }) { double x = a * R, y = high; var back = new List<(double, double)>(); (double, double) V(double px, double py) { const double e = .05; double w = Down(py), slope = (Down(py + e) - Down(Math.Max(0, py - e))) / (py < e ? py + e : 2 * e); return (px / 2 * slope, -w); } const double h = .012; for (int i = 0; i < 90 && y < high + 9; i++) { for (int q = 0; q < 3; q++) { var v = V(x, y); x -= v.Item1 * h; y -= v.Item2 * h; } back.Add((x, y)); } back.Reverse(); (x, y) = (a * R, high); back.Add((x, y)); for (int i = 0; i < 160 && x < 21; i++) { for (int q = 0; q < 3; q++) { var v = V(x, y); x += v.Item1 * h; y += v.Item2 * h; } back.Add((x, y)); } ways.Add(back.ToArray()); }
        }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 280, 188); b.Rect(new[] { .24, .27, .19, 1 }, 10, Foot, 280, 6); b.Clip(10, 10, 280, Foot - 10, () => { foreach (var w in ways) foreach (int side in new[] { -1, 1 }) { var l = new List<double>(); foreach (var (x, y) in w) { l.Add(Cx + side * x * Per); l.Add(Foot - y * Per); } b.Line(Ink.Hair, 1, l.ToArray()); } });
            double hy = Foot - high * Per; b.At(Cx, hy, 0, () => { b.C.Scale(.62, .62); Heli.Side(b, 0, 0); }); double yy = 30; b.Tell(306, ref yy, L("above-ground"), N(high, 1) + " m"); b.Tell(306, ref yy, L("at-disc"), N(Draw * part, 1) + " m/s", Ink.Blue); b.Tell(306, ref yy, L("takes-power"), N(30 + 70 * part) + " kW", Ink.Gold); b.Tell(306, ref yy, L("ground-saves"), N(70 * (1 - part)) + " kW", Ink.Green); b.Say(L("saving-measured"), 306, yy, 11, Ink.Dim);
        }
        public override void Step(double dt) => clock += dt;
        public override void Moving(Stage s)
        {
            int lane = 0; foreach (var w in ways) { lane++; for (int i = 0; i < 12; i++) { double t = (clock * 26 / w.Length + i / 12.0 + lane * .021) % 1 * (w.Length - 1); int k = (int)t; double f = t - k, x = w[k].X + (w[Math.Min(k + 1, w.Length - 1)].X - w[k].X) * f, y = Foot - Per * (w[k].Y + (w[Math.Min(k + 1, w.Length - 1)].Y - w[k].Y) * f); foreach (int side in new[] { -1, 1 }) { double px = Cx + side * x * Per; if (px > 13 && px < 287 && y > 13 && y < Foot - 1) s.Dot(Ink.Blue, px, y, 2.1); } } }
            double hy = Foot - high * Per; s.Line(Ink.Text, 3, Cx - R * Per, hy, Cx + R * Per, hy);
        }
    }

    /// <summary>
    /// What ends the speed of a helicopter (page 13.5): on one side the blade needs too large an angle, on the other it gets near the speed of sound. The angle at every place is worked out as in the picture before,
    /// with blades twisted by four degrees and a disc that leans forward as far as the drag asks for.
    /// </summary>
    sealed class RotorLimits : Picture
    {
        Slider speed, weight; double turned, th0, back, aside, lam, mu, stalled, tip, worst; const double Cx = 108, Cy = 106, Big = 90, Broad = .3, Twist = -4 * Math.PI / 180, Cone = .02, Stall = 12, Loud = .8, Sound = 340;
        protected override void Begin() { High = 216; speed = Slide(L("speed"), 0, 100, 60, x => N(x) + " m/s"); weight = SlideOf(L("weight"), 1000, 1800, 1500, x => N(x) + " kg"); }
        protected override void Change()
        {
            const double rho = 1.225, R = Nature.RotorRadius, disc = Math.PI * R * R; double v = speed.Value, w = weight.Value * Nature.G, drag = Nature.Push(v) * .9, tilt = Math.Atan(drag / w), thrust = Math.Sqrt(w * w + drag * drag), draw = Math.Sqrt(thrust / (2 * rho * disc)); for (int i = 0; i < 60; i++) { double through = v * Math.Sin(tilt) + draw, along = v * Math.Cos(tilt); draw = .5 * draw + .5 * thrust / (2 * rho * disc * Math.Sqrt(along * along + through * through)); }
            tip = Nature.Tip; lam = (v * Math.Sin(tilt) + draw) / tip; mu = v * Math.Cos(tilt) / tip; double solid = 2 * Broad / (Math.PI * R), ct = thrust / (rho * disc * tip * tip); th0 = (2 * ct / (solid * 5.7) - Twist / 4 * (1 + mu * mu) + lam / 2) * 3 / (1 + 1.5 * mu * mu); back = mu * (8 / 3.0 * th0 + 2 * Twist - 2 * lam) / (1 - mu * mu / 2); aside = 4 / 3.0 * mu * Cone / (1 + mu * mu / 2);
            double all = 0, bad = 0; worst = -99; for (int i = 0; i < 20; i++) for (int k = 0; k < 60; k++) { double r = (i + .5) / 20, a = (k + .5) / 60 * 2 * Math.PI, q = Attack(r, a); all += r; if (q > Stall) bad += r; } stalled = bad / all; worst = Attack(1, 1.5 * Math.PI);
        }
        /// <summary>Degrees between the blade and the air it meets. Where the air comes from behind there is none.</summary>
        double Attack(double r, double a) { double u = r + mu * Math.Sin(a); if (u <= .03) return double.NaN; double rate = back * Math.Sin(a) - aside * Math.Cos(a), flap = Cone - back * Math.Cos(a) - aside * Math.Sin(a); return (th0 + Twist * r - (lam + r * rate + mu * flap * Math.Cos(a)) / u) * 180 / Math.PI; }
        double Mach(double r, double a) => (r * tip + speed.Value * Math.Sin(a)) / Sound;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 196, 196); Heli.Disc(b, Cx, Cy, Big, 26, 90, (r, a) => { double q = Attack(r, a); return double.IsNaN(q) ? new[] { .2, .08, .06, 1 } : q > Stall ? Ink.Red : Mach(r, a) > Loud ? Ink.Gold : Ink.Mix(new[] { .1, .2, .26, 1 }, new[] { .3, .45, .5, 1 }, q / Stall); }); b.Ring(Ink.Dim, 1.2, Cx, Cy, Big); b.Arrow(Ink.Text, 3, 20, 40, 20, 16); b.Say(L("flight"), 28, 25, 11.5);
            b.Rect(Ink.Red, 222, 20, 11, 11); b.Say(L("too-steep"), 240, 30, 12.5); b.Rect(Ink.Gold, 222, 42, 11, 11); b.Say(L("too-fast-tip"), 240, 52, 12.5); b.Rect(new[] { .2, .08, .06, 1 }, 222, 64, 11, 11); b.Frame(Ink.Faint, 1, 222, 64, 11, 11); b.Say(L("from-behind"), 240, 74, 12.5);
            double y = 104, f = Mach(1, Math.PI / 2); b.Row(222, 480, ref y, L("tip-left"), N(worst, 1) + "°", worst > Stall ? Ink.Red : Ink.Text); b.Row(222, 480, ref y, L("tip-right"), L("of-sound", N(f, 2)), f > Loud ? Ink.Gold : Ink.Text); b.Row(222, 480, ref y, L("stalled-part"), N(100 * stalled) + " %", stalled > .005 ? Ink.Red : Ink.Text); b.Say(L("limits-are"), 222, 198, 11, Ink.Dim);
        }
        public override void Step(double dt) => turned = (turned + dt * 75) % 360;
        public override void Moving(Stage s) => Heli.Blades(s, Cx, Cy, Big, turned);
    }

    /// <summary>
    /// A rotor without an engine in a straight descent (page 13.6). For every piece of the blade it is worked out whether the air drives or brakes it. The rotor turns as fast as it takes for both to cancel, and sinks as fast as it takes to carry 1,000 kilograms.
    /// </summary>
    sealed class Autorotation : Picture
    {
        Slider all; double turns, up, turned; bool works; readonly (double At, double Attack, double Pull)[] pieces = new (double, double, double)[44]; const double X0 = 26, Long = 300, Y = 62, Cut = .12, Stall = 12, Twist = 10;
        protected override void Begin() { High = 210; all = Slide(L("collective"), 0, 8, 2, x => N(x, 1) + "°"); }
        double Sum(double om, double u, out double drive)
        {
            double lift = 0; drive = 0; const double rho = 1.225, R = Nature.RotorRadius, a0 = 12 * Math.PI / 180; int n = pieces.Length;
            for (int i = 0; i < n; i++) { double x = Cut + (i + .5) / n * (1 - Cut), t = om * x * R, way = Math.Atan2(u, t), a = (all.Value + Twist * (.75 - x)) * Math.PI / 180 + way, deg = a * 180 / Math.PI, cl = deg < Stall ? 5.7 * a : Math.Max(.75, 5.7 * a0 - .09 * (deg - Stall)), cd = .011 + .35 * (deg < Stall ? a * a : a0 * a0) + (deg < Stall ? 0 : .025 * (deg - Stall)), q = .5 * rho * (t * t + u * u) * .6 * R * (1 - Cut) / n, pull = q * (cl * Math.Sin(way) - cd * Math.Cos(way)); lift += q * (cl * Math.Cos(way) + cd * Math.Sin(way)); drive += pull * x * R; pieces[i] = (x, deg, pull); }
            return lift;
        }
        protected override void Change()
        {
            works = false; for (double om = 66; om > 12; om -= .5) { double lo = 0, hi = 40; for (int i = 0; i < 26; i++) { double m = (lo + hi) / 2; if (Sum(om, m, out _) < Nature.Weight) lo = m; else hi = m; } if (Sum(om, lo, out double drive) < .98 * Nature.Weight) continue; if (drive > 0) { (turns, up, works) = (om * 60 / (2 * Math.PI), lo, true); return; } } { double lo = 0, hi = 40; for (int i = 0; i < 26; i++) { double m = (lo + hi) / 2; if (Sum(27, m, out _) < Nature.Weight) lo = m; else hi = m; } Sum(27, lo, out _); } turns = 0;
        }
        static double[] Colour((double, double Attack, double Pull) p) => p.Attack > Stall && p.Pull < 0 ? Ink.Red : p.Pull > 0 ? Ink.Green : Ink.Blue;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 334, 190); b.Rect(Ink.Stone, X0, Y - 3, Long * Cut, 6); b.Dot(Ink.Stone, X0, Y, 11); int n = pieces.Length; double wide = Long * (1 - Cut) / n; for (int i = 0; i < n; i++) b.Rect(Colour(pieces[i]), X0 + pieces[i].At * Long - wide / 2, Y - 13, wide + .5, 26); b.BoxLine(Ink.Pale, 1.4, X0 + Cut * Long, Y - 13, Long * (1 - Cut), 26, 1); b.Say(L("one-blade"), X0 + Cut * Long, 28, 11.5, Ink.Dim);
            // what pulls each piece forwards or back
            const double foot = 142; b.Line(Ink.Dim, 1.2, X0, foot, X0 + Long, foot); double most = 1; foreach (var p in pieces) most = Math.Max(most, Math.Abs(p.Pull)); foreach (var p in pieces) { double h = p.Pull / most * 38; b.Rect(Colour(p).With(.85), X0 + p.At * Long - wide / 2, h > 0 ? foot - h : foot, wide - 1, Math.Abs(h)); } b.Say(L("pulls-on"), 338, 106, 11, Ink.Dim, 1); b.Say(L("holds-up"), 338, 192, 11, Ink.Dim, 1);
            double from = 2, to = 0, dead = 0; foreach (var p in pieces) { if (p.Pull > 0) { from = Math.Min(from, p.At); to = Math.Max(to, p.At); } if (p.Attack > Stall && p.Pull < 0) dead = Math.Max(dead, p.At); } double y = 30;
            if (!works) { b.Say(L("rotor-stops"), 358, 36, 14, Ink.Red, 0, true); y = 60; foreach (string l in L("rotor-stops-why").Split('\n')) { b.Say(l, 358, y, 12.5); y += 18; } } else { b.Tell(358, ref y, L("rotor-turns"), N(turns)); b.Tell(358, ref y, L("air-comes-up"), N(up, 1) + " m/s"); b.Tell(358, ref y, L("drives"), from > 1 ? "-" : N(100 * from) + " - " + N(100 * to) + " %", Ink.Green); }
            y = 160; foreach (var (k, w) in new[] { (Ink.Red, L("zone-stalled")), (Ink.Green, L("zone-drives")), (Ink.Blue, L("zone-driven")) }) { b.Rect(k, 358, y - 9, 10, 10); b.Say(w, 374, y, 12.5); y += 18; }
        }
        public override void Step(double dt) => turned = (turned + dt * (works ? turns / 4 : 14)) % 360;
        public override void Moving(Stage s) { double a = turned * Math.PI / 180; s.Line(Ink.Text, 3, 316 - 18 * Math.Cos(a), 30 - 5 * Math.Sin(a), 316 + 18 * Math.Cos(a), 30 + 5 * Math.Sin(a)); }
    }
}
