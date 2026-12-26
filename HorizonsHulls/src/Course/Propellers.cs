using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// The propeller of chapter 12, worked out at the one place that stands for the whole blade, three quarters of the way out: its angle of attack gives lift and drag, and the stream it makes gives the thrust (blade element and momentum together).
    /// Its two free figures are set so that it does what the text says: 1,500 newtons from 100 kilowatts at 50 metres a second and 40 turns.
    /// </summary>
    static class Screw
    {
        public const double Place = .75 * Nature.PropellerRadius, Pitch = 1.5, Turns = 40, Power = 100e3; public static readonly double Usual = Math.Atan(Pitch / (2 * Math.PI * Place)) * 180 / Math.PI, Torque = Power / (2 * Math.PI * Turns);
        /// <summary>Thrust, power taken, angle of attack and the extra speed of the stream at the disc. Curved: whether the blade lifts at no angle, as a curved one does.</summary>
        public static (double Thrust, double Power, double Attack, double Extra) At(double speed, double turns, double angle, bool curved)
        {
            double big = curved ? .0966 : .2622, rubs = curved ? .027 : .0108, zero = curved ? 3 : 0, round = 2 * Math.PI * Place * turns, disc = Math.PI * Nature.PropellerRadius * Nature.PropellerRadius, lo = -20, hi = 60; (double, double, double, double) all = default;
            for (int i = 0; i < 50; i++)
            {
                double v = (lo + hi) / 2, way = Math.Atan2(speed + v, round), a = angle - way * 180 / Math.PI, k = a + zero, w = (speed + v) * (speed + v) + round * round, cl = k < 13 ? .1 * k : Math.Max(.8, 1.3 - .05 * (k - 13)), cd = rubs + .012 * cl * cl + (k < 13 ? 0 : .02 * (k - 13)); double t = big * w * (cl * Math.Cos(way) - cd * Math.Sin(way)), q = big * w * (cl * Math.Sin(way) + cd * Math.Cos(way));
                all = (t, q * round, a, v); if (t > 2 * 1.225 * disc * Math.Abs(speed + v) * v) lo = v; else hi = v;
            }
            return all;
        }
        public static double Useful(double speed, (double Thrust, double Power, double, double) at) => at.Thrust <= 0 || at.Power <= 0 ? 0 : at.Thrust * speed / at.Power;
    }

    /// <summary>Two screw lines (page 12.3): how far one turn would carry it in butter, and how far it really gets.</summary>
    sealed class ScrewLine : Picture
    {
        const double X0 = 34, Y = 98, Per = 104, Tall = Screw.Place * Per; Slider speed; double real, slip, useful, turned;
        protected override void Begin() { High = 200; speed = Slide(L("speed"), 0, 60, 50, x => N(x) + " m/s"); }
        protected override void Change() { real = speed.Value / Screw.Turns; slip = 1 - real / Screw.Pitch; useful = Screw.Useful(speed.Value, Screw.At(speed.Value, Screw.Turns, Screw.Usual, false)); }
        static (double X, double Y) On(double pitch, double turns) => (X0 + pitch * turns * Per, Y - Tall * Math.Cos(turns * 2 * Math.PI));
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 352, 180); b.Line(Ink.Hair, 1, X0, Y, 356, Y); foreach (var (pitch, k) in new[] { (Screw.Pitch, Ink.Blue), (real, Ink.Gold) }) foreach (bool front in new[] { false, true }) for (int part = 0; part < 5; part++) { double from = part * .5, to = from + .5; if (part % 2 == 0 != front || from >= 2) continue; var l = new List<double>(); for (double t = from; t <= to + 1e-6; t += .02) { var p = On(pitch, t); l.Add(p.X); l.Add(p.Y); } b.Line(front ? k : k.With(.3), front ? 2.2 : 1.4, l.ToArray()); }
            double g = X0 + Screw.Pitch * Per, e = X0 + real * Per; b.Dash(Ink.Blue.With(.6), 1, 3, g, Y - Tall, g, 22); if (real > .05) b.Dash(Ink.Gold.With(.6), 1, 3, e, Y - Tall, e, 22); if (g - e > 4) { b.Line(Ink.Red, 2.4, e, 22, g, 22); b.Say(L("slip"), g + 6, 26, 12.5, Ink.Red, 0, true); } b.Say(L("one-turn"), X0, 184, 11, Ink.Dim);
            double y = 30; b.Tell(376, ref y, L("geometric"), "1.50 m", Ink.Blue); b.Tell(376, ref y, L("effective"), N(real, 2) + " m", Ink.Gold); b.Tell(376, ref y, L("slip"), N(100 * slip) + " %", Ink.Red); b.Tell(376, ref y, L("efficiency"), N(useful, 2));
        }
        public override void Step(double dt) => turned = (turned + dt * .42) % 2;
        public override void Moving(Stage s) { foreach (var (pitch, k) in new[] { (Screw.Pitch, Ink.Blue), (real, Ink.Gold) }) { double x = X0 + pitch * turned * Per, up = Tall * Math.Cos(turned * 2 * Math.PI); s.Line(k.With(.55), 3, x, Y - up, x, Y + up); s.Dot(k, x, Y - up, 4.5); } }
    }

    /// <summary>The same engine with a fixed propeller and with a governor (page 12.4). The engine gives the same turning force at any speed. The fixed one lets it race or holds it down, the governor turns the blades instead.</summary>
    sealed class Governor : Picture
    {
        Slider speed; double turns, angle, turned; (double Thrust, double Power, double Attack, double Extra) at; const double Ox = 66, Oy = 158, Metre = 1.04;
        protected override void Begin() { High = 206; Choices = new[] { L("fixed"), L("constant") }; speed = Slide(L("speed"), 0, 70, 30, x => N(x) + " m/s"); }
        internal static (double Turns, double Angle, (double, double, double, double) At) Settle(bool governed, double v)
        {
            double lo = governed ? 0 : 10, hi = governed ? 50 : 70; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; bool light = governed ? Screw.At(v, Screw.Turns, m, true).Power < Screw.Power : Screw.At(v, m, Screw.Usual, true).Power / (2 * Math.PI * m) < Screw.Torque; if (light) lo = m; else hi = m; }
            double t = governed ? Screw.Turns : lo, a = governed ? lo : Screw.Usual; return (t, a, Screw.At(v, t, a, true));
        }
        protected override void Change() => (turns, angle, at) = Settle(Chosen == 1, speed.Value);
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 316, 186); double w = 2 * Math.PI * Screw.Place * turns * Metre, f = (speed.Value + at.Extra) * Metre, tx = Ox + w, ty = Oy - f; b.Line(Ink.Hair, 1, 16, Oy, 320, Oy);
            b.At(Ox, Oy, -angle, () => b.Line(Ink.Dim.With(.5), 1, -40, 0, 96, 0)); b.Arrow(Ink.Blue, 4, Ox, Oy, tx, Oy); b.Arrow(Ink.Green, 4, tx, Oy, tx, ty); b.Arrow(Ink.Gold, 4, Ox, Oy, tx, ty); b.At(Ox, Oy, -angle, () => Blade.Cut(b, 66, Ink.Wood, Ink.Pale)); b.Say(L("goes-round"), Ox + w / 2, Oy + 18, 12.5, Ink.Blue, .5, true); b.Say(L("through-disc"), 320, 28, 12.5, Ink.Green, 1, true); b.Say(L("path"), Ox + w * .55, Oy - f * .55 - 12, 12.5, Ink.Gold, 1, true);
            double y = 30; bool races = turns * 60 > 2700; b.Tell(340, ref y, L("turns-minute"), N(turns * 60) + (races ? " " + L("races") : ""), races ? Ink.Red : Ink.Text); b.Tell(340, ref y, L("blade-turned"), (angle > Screw.Usual + .05 ? "+" : "") + N(angle - Screw.Usual, 1) + "°"); b.Tell(340, ref y, L("angle"), N(at.Attack + 3, 1) + "°", at.Attack > 7 ? Ink.Red : Ink.Gold); b.Tell(340, ref y, L("thrust"), N(at.Thrust) + " N", Ink.Green); b.Say(L("efficiency") + " " + N(Screw.Useful(speed.Value, at), 2), 340, y - 4, 12.5);
        }
        public override void Step(double dt) => turned = (turned + dt * turns * 5) % 360;
        public override void Moving(Stage s) { double a = turned * Math.PI / 180; s.Line(Ink.Pale, 3, 292 - 17 * Math.Cos(a), 60 - 17 * Math.Sin(a), 292 + 17 * Math.Cos(a), 60 + 17 * Math.Sin(a)); s.Dot(Ink.Stone, 292, 60, 4); }
    }

    /// <summary>What a blade has to bear (page 12.5). How it bends is drawn much too large, the figures belong to the blade of the text: four kilograms, half a metre out.</summary>
    sealed class BladeForces : Picture
    {
        Slider turns; double swing;
        protected override void Begin() { High = 200; Choices = new[] { "1", "2", "3", "4", "5" }; turns = SlideOf(L("turns-minute"), 1000, 2800, 2400, x => N(x)); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 220, 180); double w = turns.Value * 2 * Math.PI / 60, share = Math.Pow(turns.Value / 2400, 2), a = Screw.Usual * Math.PI / 180; var (name, says, figure) = Chosen switch { 0 => (L("bears-1"), L("bears-1-does"), N(4 * w * w * .5) + " N"), 1 => (L("bears-2"), L("bears-2-does"), N(750 * share * .66) + " N m"), 2 => (L("bears-3"), L("bears-3-does"), N(199 * share) + " N m"), 3 => (L("bears-4"), L("bears-4-does"), N(.0048 * w * w * Math.Sin(2 * a) / 2) + " N m"), _ => (L("bears-5"), L("bears-5-does"), N(750 * share * .012, 1) + " N m") };
            b.Say(name, 246, 34, 15, Ink.Gold, 0, true); double y = 58; foreach (string l in says.Split('\n')) { b.Say(l, 246, y, 12.5); y += 18; } b.Say(figure, 246, y + 14, 19, Ink.Red, 0, true); if (Chosen == 0) b.Say(L("as-tonnes", N(4 * w * w * .5 / 9810, 1)), 246, y + 34, 12.5); b.Say(L(Chosen < 3 ? "bent-drawn" : "example-figures"), 480, 186, 11, Ink.Dim, 1);
            if (Chosen < 3) { b.Say(L(Chosen == 1 ? "from-side" : "from-front"), 120, 184, 11, Ink.Dim, .5); return; } b.Say(L("along-blade"), 120, 184, 11, Ink.Dim, .5); b.Line(Ink.Hair, 1, 16, 104, 224, 104);
        }
        public override void Step(double dt) => swing += dt;
        public override void Moving(Stage s)
        {
            const double cx = 120, foot = 150; double bend = .5 - .5 * Math.Cos(swing * 1.4), share = Math.Pow(turns.Value / 2400, 2);
            if (Chosen < 3)
            {
                double Off(double t) => Chosen == 0 ? 0 : 34 * share * bend * t * t * (3 - t) / 2; int way = Chosen == 1 ? 1 : -1; double half = Chosen == 1 ? 3 : 8; var p = new List<double>(); for (double t = 0; t <= 1.001; t += .1) { p.Add(cx + way * Off(t) - half * (t > .95 ? .5 : 1)); p.Add(foot - t * 118 - (Chosen == 0 ? 3 * bend * t : 0)); } for (double t = 1; t >= -.001; t -= .1) { p.Add(cx + way * Off(t) + half * (t > .95 ? .5 : 1)); p.Add(foot - t * 118 - (Chosen == 0 ? 3 * bend * t : 0)); } s.Shape(Ink.Wood, Ink.Pale, 1.4, p.ToArray()); s.Dot(Ink.Stone, cx, foot + 3, 10);
                if (Chosen == 0) { s.Dot(Ink.Blue, cx, foot - 62, 4.5); s.Arrow(Ink.Red, 6, cx + 24, foot - 62, cx + 24, foot - 62 - 60 * share); }
                else foreach (double t in new[] { .45, .65, .85 }) { double x = cx + way * (Off(t) + half + 4), y = foot - t * 118; s.Arrow(Ink.Red, 3.4, x, y, x + way * 46 * share * t * t, y); }
                if (Chosen == 2) { var arc = new List<double>(); for (double q = -40; q <= 10; q += 5) { arc.Add(cx + 74 * Math.Sin((q + 45) * Math.PI / 180)); arc.Add(foot - 12 - 74 * Math.Cos((q + 45) * Math.PI / 180) + 20); } s.Line(Ink.Dim, 1.6, arc.ToArray()); int n = arc.Count; s.Arrow(Ink.Dim, 1.8, arc[n - 4], arc[n - 3], arc[n - 2] + 3, arc[n - 1] + 4); } if (Chosen == 1) { s.Arrow(Ink.Dim, 1.8, 172, 40, 212, 40); s.Say(L("flight"), 192, 32, 11, Ink.Dim, .5); }
                return;
            }
            // from the end of the blade: it turns to the right and flies up the page
            double angle = 30 + (Chosen == 3 ? -9 : 7) * bend, c = Math.Cos(angle * Math.PI / 180), n0 = Math.Sin(angle * Math.PI / 180); s.Put("cut", 170, 60, b => Blade.Cut(b, 150, Ink.Wood, Ink.Pale), cx, 104, -angle); s.Dot(Ink.Hole, cx, 104, 4); (double, double) At(double t) => (cx + 150 * (.5 - t) * c, 104 - 150 * (.5 - t) * n0);
            if (Chosen == 3) foreach (double t in new[] { .16, .84 }) { var (x, y) = At(t); s.Dot(Ink.Blue, x, y, 5); s.Arrow(Ink.Red, 4, x, y, x, y + (t < .5 ? 1 : -1) * 40); } else { var (x, y) = At(.26); s.Arrow(Ink.Green, 5, x, y, x - 52 * n0, y - 52 * c); s.Say(L("lift"), x - 52 * n0 - 6, y - 52 * c + 4, 12.5, Ink.Green, 1, true); }
            double from = angle * Math.PI / 180, dir = Chosen == 3 ? 1 : -1; var turn = new List<double>(); for (double q = 0; q <= 40; q += 5) { double g = from - dir * (q - 20) * Math.PI / 180; turn.Add(cx + 90 * Math.Cos(g)); turn.Add(104 - 90 * Math.Sin(g)); } s.Line(Ink.Gold, 2, turn.ToArray()); int m = turn.Count; s.Arrow(Ink.Gold, 2.4, turn[m - 4], turn[m - 3], turn[m - 2], turn[m - 1]); s.Say(Chosen == 3 ? L("to-fine") : L("to-coarse"), 222, 28, 12.5, Ink.Gold, 1, true);
        }
    }

    /// <summary>Four causes that turn an aircraft with one propeller (page 12.6), seen from behind. The propeller turns with the clock. How far the aircraft gives way is drawn.</summary>
    sealed class TurningEffects : Picture
    {
        Slider power; double roll, yaw, pitch, time; readonly Craft craft = new() { Above = 17, Per = 25, Cx = 166, Cy = 112 };
        protected override void Begin() { High = 212; Choices = new[] { L("torque"), L("slipstream"), L("p-factor"), L("gyro") }; power = SlideOf(L("power"), 0, 100, 80, x => N(x) + " %"); }
        protected override void Change() => time = 0;
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 312, 192); double y = 34, p = power.Value / 100; b.Say(L(Chosen == 0 ? "goes-roll-left" : "goes-nose-left"), 338, y, 14.5, Ink.Gold, 0, true); y += 24; foreach (string l in (Chosen switch { 0 => L("torque-does"), 1 => L("slip-does"), 2 => L("p-does"), _ => L("gyro-does") }).Split('\n')) { b.Say(l, 338, y, 12.5); y += 18; }
            if (Chosen is 0 or 3) b.Say(N(Chosen == 0 ? Screw.Power * p / 251 : 2.4 * 251 * .4) + " N m", 338, y + 14, 17, Ink.Red, 0, true); b.Say(L("motion-drawn"), 316, 196, 11, Ink.Dim, 1);
        }
        public override void Step(double dt)
        {
            time += dt; double p = power.Value / 100, k = 1 - Math.Exp(-dt * 2.4), wantRoll = 0, wantYaw = 0, wantPitch = 0; if (Chosen == 0) wantRoll = -20 * p; if (Chosen == 1) wantYaw = -20 * p; if (Chosen == 2) (wantPitch, wantYaw) = (14, -16 * p);
            if (Chosen == 3) { double t = time % 5; wantPitch = t < 1.2 ? 14 : -2; wantYaw = t is > 1.2 and < 3 ? -18 : 0; } roll += (wantRoll - roll) * k; yaw += (wantYaw - yaw) * k; pitch += (wantPitch - pitch) * k;
        }
        public override void Moving(Stage s)
        {
            (craft.Roll, craft.Yaw, craft.Pitch) = (roll, yaw, pitch); double p = power.Value / 100; void Ring(double from, double to) { var l = new List<double>(); for (double q = from; q <= to; q += 10) { var at = craft.On(2.4, -.95 * Math.Sin(q * Math.PI / 180), .95 * Math.Cos(q * Math.PI / 180)); l.Add(at.X); l.Add(at.Y); } s.Line(Ink.Text.With(.7), 1.6, l.ToArray()); int n = l.Count; s.Arrow(Ink.Text, 2, l[n - 4], l[n - 3], l[n - 2], l[n - 1]); }
            Ring(20, 330); craft.Show(s);
            if (Chosen == 1) { var l = new List<double>(); for (double t = 0; t <= 1; t += .02) { double q = (t * 400 + 190 + time * 200 % 360) * Math.PI / 180; var at = craft.On(2.2 - 6 * t, -.95 * Math.Sin(q), .95 * Math.Cos(q)); l.Add(at.X); l.Add(at.Y); } s.Line(Ink.Blue.With(.4 + .5 * p), 2, l.ToArray()); var f = craft.On(-4, 1.7, 1.0); var g = craft.On(-4, .1, 1.0); s.Arrow(Ink.Blue, 4, f.X, f.Y, f.X + (g.X - f.X) * Math.Max(.3, p), g.Y); }
            if (Chosen == 2) foreach (int side in new[] { -1, 1 }) { double long_ = (side < 0 ? 2.6 : 1.2) * (.3 + .7 * p); var a = craft.On(2.6, side * .75, 0); var e = craft.On(2.6 + long_, side * .75, 0); s.Arrow(Ink.Gold, 4, a.X, a.Y, e.X, e.Y - 6); }
            if (Chosen == 0) foreach (int side in new[] { -1, 1 }) { var a = craft.On(0, side * 4.6, .3); s.Arrow(Ink.Gold, 4, a.X, a.Y, a.X, a.Y + side * 34 * p); }
            if (Chosen == 3 && time % 5 is > 1 and < 2.6) { var a = craft.On(2.6, 0, 1.4); s.Arrow(Ink.Gold, 4, a.X, a.Y - 26, a.X, a.Y); s.Arrow(Ink.Green, 4, a.X - 20, a.Y + 14, a.X - 54, a.Y + 14); }
        }
    }

    /// <summary>
    /// Bodies in the wind (pages 7.2 and 12.7). Their drag is measured. The ways of the air are drawn: they make room for the body and its wake, and between them no air is lost, so they are faster where they are narrow.
    /// </summary>
    sealed class Bodies : Picture
    {
        public static Picture For(Dictionary<string, string> set) => set.TryGetValue("switch", out var s) ? s == "board,wedge,ball,drop" ? new Bodies() : s == "bare engine,nacelle,nacelle with strut" ? new Bodies { engine = true } : null : null;
        bool engine; double clock; const double Cx = 120, Cy = 100, Tall = 34, Whole = 330; readonly List<(double Y0, double[] Way)> lanes = new();
        (double Drag, double Wake, double Front, double Back) Kind => engine ? Chosen switch { 0 => (1.0, 1.25, 16, 34), 1 => (.1, .16, 40, 110), _ => (.16, .26, 40, 110) } : Chosen switch { 0 => (1.28, 1.6, 6, 5), 1 => (1.14, 1.45, 6, 40), 2 => (.47, .95, 34, 26), _ => (.045, .1, 34, 116) };
        double Speed => engine ? 50 : 40; double Size => engine ? .4 : .1;

        /// <summary>Half as high as the room that body and wake take, at a place behind the thickest one.</summary>
double Room(double x)
        {
            var (_, wake, front, back) = Kind; double soft(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); } double end = Tall * wake; if (x < 0) return Math.Max(Half(x), Tall * soft(1 + x / (front + 34)));
            return Math.Max(Half(x), wake > .5 ? (Tall + (end - Tall) * soft(x / Math.Max(40, back))) * Math.Exp(-Math.Max(0, x - back) / 600) : end);
        }
        /// <summary>Half the height of a drop at a place, and of a ball.</summary>
        double Half(double x)
        {
            var (drag, _, front, back) = Kind; if (drag < .3) { double t = (x + front) / (front + back), m = front / (front + back); return t is <= 0 or >= 1 ? 0 : Tall * (t < m ? Math.Sqrt(Math.Max(0, 1 - Math.Pow(1 - t / m, 2))) : Math.Pow(1 - (t - m) / (1 - m), .9) * (1 + .7 * (t - m) / (1 - m))); } return Chosen == 2 && !engine && Math.Abs(x) < Tall ? Math.Sqrt(Tall * Tall - x * x) : 0;
        }
        protected override void Begin() { High = 204; Choices = engine ? new[] { L("bare-engine"), L("nacelle"), L("with-strut") } : new[] { L("board"), L("wedge"), L("ball"), L("drop") }; }
        protected override void Change()
        {
            lanes.Clear(); foreach (double y0 in new[] { 4.0, 14, 26, 40, 56, 74 }) { var way = new List<double>(); double x = -Cx + 12; for (int i = 0; i < 130 && x < Whole - Cx; i++) { double r = Room(x), y = Math.Sqrt(y0 * y0 + r * r); way.Add(x); way.Add(y); x += 4.2 * Math.Min(2.2, 1 / Math.Max(.45, y / Math.Sqrt(y * y + r * r * .2)) * (y0 < 8 ? 1 : 1)); } lanes.Add((y0, way.ToArray())); }
        }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, Whole, 184); b.Clip(10, 10, Whole, 184, () => { foreach (var (_, w) in lanes) foreach (int side in new[] { -1, 1 }) { var l = new double[w.Length]; for (int i = 0; i < w.Length; i += 2) (l[i], l[i + 1]) = (Cx + w[i], Cy + side * w[i + 1]); b.Line(Ink.Hair, 1, l); } }); Body(b);
            var (drag, _, _, back) = Kind; double push = Nature.Push(Speed) * Size * drag; b.Arrow(Ink.Red, 6, Cx + back + 4, Cy, Cx + back + 4 + push * (engine ? .2 : 1.02), Cy); double y = 30; b.Tell(356, ref y, L("drag-number"), N(drag, drag < .1 ? 3 : 2), Ink.Text); b.Tell(356, ref y, L("frontal"), N(Size, 1) + " m²"); b.Tell(356, ref y, L("drag-at", N(Speed)), N(push, push < 10 ? 1 : 0) + " N", Ink.Red); b.Say(engine ? L("typical-figures") : L("drag-measured"), 356, y + 2, 11, Ink.Dim); b.Say(L("ways-drawn"), 356, y + 18, 11, Ink.Dim);
        }
        void Body(Brush b)
        {
            double[] Drop(double front, double back, double tall) { var p = new List<double>(); for (int side = -1; side <= 1; side += 2) for (int i = 0; i <= 30; i++) { double t = side < 0 ? i / 30.0 : 1 - i / 30.0, x = -front + t * t * (front + back); p.Add(Cx + x); p.Add(Cy + side * Half(x)); } return p.ToArray(); }
            if (!engine) { if (Chosen == 0) b.Shape(Ink.Wood, Ink.Pale, 1.5, Cx - 4, Cy - Tall, Cx + 4, Cy - Tall, Cx + 4, Cy + Tall, Cx - 4, Cy + Tall); else if (Chosen == 1) b.Shape(Ink.Wood, Ink.Pale, 1.5, Cx - 4, Cy - Tall, Cx + 40, Cy, Cx - 4, Cy + Tall); else if (Chosen == 2) b.Oval(Ink.Wood, Ink.Pale, 1.5, Cx, Cy, Tall, Tall); else b.Shape(Ink.Wood, Ink.Pale, 1.5, Drop(34, 116, Tall)); return; }
            if (Chosen == 2) b.Shape(Ink.Pale, Ink.Hole, 1, Cx + 4, Cy + 10, Cx + 52, Cy + 10, Cx + 60, 194, Cx + 12, 194); if (Chosen > 0) { b.Shape(Ink.Wood, Ink.Pale, 1.5, Drop(40, 110, Tall)); b.Line(Ink.Hole, 1.4, Cx - 14, Cy - 30, Cx - 14, Cy + 30); }
            else { b.Shape(Ink.Stone, Ink.Pale, 1.4, Cx - 14, Cy - 22, Cx + 32, Cy - 22, Cx + 32, Cy + 22, Cx - 14, Cy + 22); for (int i = 0; i < 4; i++) foreach (int side in new[] { -1, 1 }) b.Shape(Ink.Stone, Ink.Hole, 1, Cx - 11 + i * 11, Cy + side * 22, Cx - 4 + i * 11, Cy + side * 22, Cx - 4 + i * 11, Cy + side * Tall, Cx - 11 + i * 11, Cy + side * Tall); }
            b.Line(Ink.Pale, 3, Cx - (Chosen > 0 ? 42 : 20), Cy - 44, Cx - (Chosen > 0 ? 42 : 20), Cy + 44);
        }
        public override void Step(double dt) => clock += dt;
        public override void Moving(Stage s)
        {
            foreach (var (y0, w) in lanes) foreach (int side in new[] { -1, 1 }) { int n = w.Length / 2; for (int i = 0; i < 5; i++) { double t = (clock * .55 + i / 5.0 + y0 * .013) % 1 * (n - 1); int k = (int)t; double f = t - k, x = Cx + w[2 * k] + (w[Math.Min(2 * k + 2, 2 * n - 2)] - w[2 * k]) * f, y = Cy + side * (w[2 * k + 1] + (w[Math.Min(2 * k + 3, 2 * n - 1)] - w[2 * k + 1]) * f); if (x > 13 && x < Whole + 6 && y > 13 && y < 191) s.Dot(Ink.Blue, x, y, 2.2); } }
            var (_, wake, _, back) = Kind; if (wake < .12) return; for (int i = 0; i < 6; i++) { double t = (clock * .5 + i / 6.0) % 1, x = Cx + back + 14 + t * (Whole - Cx - back - 8), big = Tall * wake * (.35 + .2 * t), show = Math.Min(1, Math.Min(t * 6, (1 - t) * 4)); if (x + big > Whole + 8) continue; int side = i % 2 * 2 - 1; Swirl(s, x, Cy + side * Tall * wake * .42, big, side * clock * 260 + i * 60, show * .6, side); }
        }
        /// <summary>A whirl, drawn.</summary>
        internal static void Swirl(Stage s, double x, double y, double big, double turn, double show, int way = 1) => s.Put("swirl", 72, 72, b => { foreach (double t in new[] { 0, Math.PI }) { var l = new List<double>(); for (double q = .5; q < 5.4; q += .2) { double far = 6 * q; l.Add(far * Math.Cos(q + t)); l.Add(far * Math.Sin(q + t)); } b.Line(Ink.White, 3, l.ToArray()); } }, x, y, turn, Ink.Text.With(show), big / 34 * way, big / 34);
    }
}
