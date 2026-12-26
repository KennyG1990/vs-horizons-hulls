using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>The aeroplane of the course with an arrow for every push on it. Their lengths come from the formulas of chapter 9.</summary>
    static class Forces
    {
        public static Picture For(Dictionary<string, string> set) { set.TryGetValue("what", out var what); set.TryGetValue("slider", out var slider); set.TryGetValue("switch", out var choice); if (what == "planform") return Planform.For(set); if (what == "roll-out") return new RollOut(); if (what == "adverse yaw") return new AdverseYaw();
            return choice != null ? null : (what, slider) switch { ("plane", "speed") => new LevelFlight(), ("plane from behind", "bank") => new Turn(), ("plane", "climb") => new Climb(), ("glider", "speed") => new Glide(), ("axes", _) => new Axes(), ("arrow", _) => new SplitForce(), ("falling", _) => new Falling(), ("take-off", _) => TakeOff.For(set), ("helicopter", _) => new Helicopter(), ("push", _) => new PushRace(), ("controls", _) => new Controls(), ("plane from behind", "fin,dihedral") => new RollYaw(), ("plane from behind", "dihedral") => new Slip(), ("gust", _) => new Gust(), ("tail force", _) => new TailForce(), ("weighing", _) => new Weighing(), ("beam", _) => new Beam(), _ => null }; }

        /// <summary>From the side, nose to the right, with its centre of gravity at 0, 0. About 120 long.</summary>
        internal static void Side(Brush b)
        {
            b.Shape(Ink.Pale, Ink.Hole, 1, -58, -5, -52, -24, -43, -24, -38, -7); b.Shape(Ink.Wood, Ink.Pale, 1.6, 50, 0, 44, -8, 24, -11, 12, -20, -8, -20, -22, -9, -56, -5, -58, 1, -24, 9, 20, 11, 44, 8);
            b.Shape(Ink.Blue.With(.45), Ink.Pale, 1, 21, -11, 11, -18, 1, -18, 1, -11); b.Shape(Ink.Pale, Ink.Hole, 1, 17, 1, 14, -3, -14, 1, -16, 3, 14, 4); b.Shape(Ink.Pale, Ink.Hole, 1, -42, -3, -56, -2, -57, 0, -42, 0); b.Line(Ink.Stone, 2, 24, 11, 27, 19); b.Line(Ink.Stone, 2, -4, 10, -7, 19); b.Dot(Ink.Stone, 27, 20, 3.6); b.Dot(Ink.Stone, -7, 20, 3.6);
        }
        /// <summary>From behind, wings level. About 150 wide.</summary>
        internal static void Behind(Brush b)
        {
            b.Shape(Ink.Pale, Ink.Hole, 1, -76, -7, -76, -4, -10, 3, 10, 3, 76, -4, 76, -7, 10, -3, -10, -3); b.Line(Ink.Stone, 2.2, -7, 8, -15, 20); b.Line(Ink.Stone, 2.2, 7, 8, 15, 20); b.Rect(Ink.Stone, -18, 17, 5, 8); b.Rect(Ink.Stone, 13, 17, 5, 8);
            b.Oval(Ink.Wood, Ink.Pale, 1.6, 0, 0, 12, 13); b.Shape(Ink.Pale, Ink.Hole, 1, -1.8, -4, -1.2, -31, 1.2, -31, 1.8, -4); b.Shape(Ink.Pale, Ink.Hole, 1, -27, -7, 27, -7, 27, -5, -27, -5);
        }
    }

    /// <summary>Straight and level (page 9.1): lift equals weight and thrust equals drag at every speed. The angle of attack sets itself so that it is so.</summary>
    sealed class LevelFlight : Picture
    {
        const double Cx = 176, Cy = 98, Long = 62, Times = 4; Slider speed; double angle, drag; readonly List<(double X, double Y, double L)> wind = new();
        protected override void Begin() { High = 200; speed = Slide(L("speed"), 26, 60, 50, x => N(x, 1) + " m/s"); var r = new Random(4); for (int i = 0; i < 26; i++) wind.Add((r.NextDouble() * 330, 18 + i * 6.6, .5 + r.NextDouble())); }
        protected override void Change() { angle = Nature.AngleFor(Nature.LiftNeeded(speed.Value)); drag = Nature.Drag(speed.Value); }

        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 332, 180); double x = 358, y = 30; void Tell(string name, string says, double[] k) { b.Say(name, x, y, 12.5); b.Say(says, x, y + 17, 14, k, 0, true); y += 41; }
            Tell(L("lift") + " = " + L("weight"), N(Nature.Weight) + " N", Ink.Green); Tell(L("thrust") + " = " + L("drag"), N(drag) + " N", Ink.Gold); Tell(L("angle"), N(angle, 1) + "°", Ink.Text); Tell(L("power"), N(drag * speed.Value / 1000, 1) + " kW", Ink.Text);
            int i = 0; foreach (string s in L("times-four").Split('\n')) b.Say(s, 336, 170 + 13 * i++, 11, Ink.Dim, 1);
        }

        public override void Step(double dt) { for (int i = 0; i < wind.Count; i++) { var (x, y, l) = wind[i]; x -= speed.Value * 3.2 * l * dt; wind[i] = (x < 0 ? x + 326 : x, y, l); } }
        public override void Moving(Stage s)
        {
            foreach (var (x, y, l) in wind) { double w = speed.Value * .42 * l, from = Math.Max(13, 13 + x - w / 2), to = Math.Min(339, 13 + x + w / 2); if (to - from > 1) s.Put("wind", 40, 3, b => b.Rect(Ink.White, -20, -.7, 40, 1.4), (from + to) / 2, y, 0, Ink.Text.With(.2 * l), (to - from) / 40); }
            s.Put("plane", 128, 60, Forces.Side, Cx, Cy, -(angle - 2.8)); double d = drag / Nature.Weight * Long * Times;
            Push(s, "up", Ink.Green, L("lift"), Cx, Cy - 24, 0, -Long); Push(s, "down", Ink.Blue, L("weight"), Cx, Cy + 22, 0, Long); Push(s, "ahead" + (int)d, Ink.Gold, L("thrust"), Cx + 58, Cy, d, 0); Push(s, "back" + (int)d, Ink.Red, L("drag"), Cx - 64, Cy, -d, 0);
        }
        /// <summary>One arrow with its name, as a drawing of its own.</summary>
        internal static void Push(Stage s, string key, double[] k, string name, double x, double y, double dx, double dy)
        {
            double w = Math.Abs(dx) * 2 + 140, h = Math.Abs(dy) * 2 + 40; s.Put(key, w, h, b => { b.Arrow(k, 5, 0, 0, dx, dy); if (dx == 0) b.Say(name, dy < 0 ? 10 : -10, dy * .72 + 4, 13, k, dy < 0 ? 0 : 1, true); else b.Say(name, dx > 0 ? dx + 4 : dx - 4, 4.5, 13, k, dx > 0 ? 0 : 1, true); }, x, y);
        }
    }

    /// <summary>A steady climb (page 9.3): thrust takes over a part of the weight, and the lift has less to carry the steeper it goes.</summary>
    sealed class Climb : Picture
    {
        const double Cx = 160, Cy = 104, Unit = 62; Slider climb; double lift, thrust, drag; readonly List<(double X, double Y, double L)> wind = new();
        protected override void Begin() { High = 208; climb = Slide(L("climb-angle"), 0, 90, 8, x => N(x) + "°"); var r = new Random(4); for (int i = 0; i < 24; i++) wind.Add((r.NextDouble() * 400 - 200, i * 17 - 200, .5 + r.NextDouble())); }
        protected override void Change() { double a = climb.Value * Math.PI / 180, v = 38.2; lift = Nature.Weight * Math.Cos(a); drag = Nature.ParasiteDrag(v) + Nature.InducedDrag(v, Math.Cos(a)); thrust = drag + Nature.Weight * Math.Sin(a); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 300, 188); double a = climb.Value * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), k = Unit / Nature.Weight; (double, double) To(double along, double up) => (Cx + along * c - up * s, Cy - along * s - up * c);
            b.Dash(Ink.Faint, 1, 4, Cx - 140 * c, Cy + 140 * s, Cx + 140 * c, Cy - 140 * s); b.At(Cx, Cy, -climb.Value, () => Forces.Side(b));
            void Arrow(double along, double up, double[] k2, string name) { var (x, y) = To(along, up); double len = Math.Sqrt(along * along + up * up); b.Arrow(k2, 5, Cx, Cy, x, y); if (len > 8) { double fx = (x - Cx) / len, fy = (y - Cy) / len; b.Say(name, Math.Clamp(x + fx * 9, 14, 306), Math.Clamp(y + fy * 12 + 5, 24, 194), 13, k2, fx > .35 ? 0 : fx < -.35 ? 1 : .5, true); } }
            Arrow(-drag * k * 1.0, 0, Ink.Red, L("drag")); Arrow(thrust * k, 0, Ink.Gold, L("thrust")); Arrow(0, lift * k, Ink.Green, L("lift")); b.Arrow(Ink.Blue, 5, Cx, Cy, Cx, Cy + Unit); b.Say(L("weight"), Cx + (climb.Value > 60 ? 26 : -9), Cy + Unit + 4, 13, Ink.Blue, climb.Value > 60 ? 0 : 1, true);
            double y0 = 30; void Tell(string name, double n, double[] k2) { b.Say(name, 326, y0, 12.5); b.Say(N(n) + " N", 326, y0 + 17, 14, k2, 0, true); y0 += 41; } Tell(L("lift"), lift, Ink.Green); Tell(L("weight"), Nature.Weight, Ink.Blue); Tell(L("thrust"), thrust, Ink.Gold); Tell(L("drag"), drag, Ink.Red);
        }
        public override void Step(double dt) { for (int i = 0; i < wind.Count; i++) { var (x, y, l) = wind[i]; x -= 120 * l * dt; wind[i] = (x < -200 ? x + 400 : x, y, l); } }
        public override void Moving(Stage s) { double a = climb.Value * Math.PI / 180, c = Math.Cos(a), n = Math.Sin(a); foreach (var (x, y, l) in wind) { double px = Cx + x * c + y * n, py = Cy - x * n + y * c; if (px > 24 && px < 296 && py > 24 && py < 184 && Math.Abs(y) > 34) s.Put("wind", 22, 3, b => b.Rect(Ink.White, -11, -.7, 22, 1.4), px, py, -climb.Value, Ink.Text.With(.22 * l)); } }
    }

    /// <summary>Gliding from 1,000 metres (page 9.4): how far it gets is height times lift over drag, and that is best at one speed.</summary>
    sealed class Glide : Picture
    {
        Slider speed; double ratio, best, clock; const double X0 = 30, Y0 = 34, Ground = 150, Km = 34; double Far => ratio * 1000;
        protected override void Begin() { High = 204; speed = Slide(L("speed"), 26, 60, 38, x => N(x, 1) + " m/s"); for (double v = 26; v < 60; v += .1) best = Math.Max(best, Nature.Weight / Nature.Drag(v)); }
        protected override void Change() { ratio = Nature.Weight / Nature.Drag(speed.Value); clock = 0; }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 472, 168); b.Rect(new[] { .24, .27, .19, 1 }, 10, Ground, 472, 28); for (int k = 0; k <= 13; k++) { double x = X0 + k * Km; b.Line(Ink.Dim, 1, x, Ground, x, Ground + (k % 2 == 0 ? 7 : 4)); if (k % 2 == 0) b.Say(k + (k == 12 ? " km" : ""), x, Ground + 20, 11, Ink.Text, .5); }
            b.Line(Ink.Dim, 1, X0, Y0, X0, Ground); b.Say("1,000 m", X0 + 6, 28, 12, Ink.Dim); b.Dash(Ink.Green.With(.6), 1.4, 4, X0, Y0, X0 + best * Km, Ground); b.Line(Ink.Gold, 2, X0, Y0, X0 + ratio * Km, Ground); b.Dot(Ink.Gold, X0 + ratio * Km, Ground, 4.5);
            double sink = speed.Value / Math.Sqrt(ratio * ratio + 1); string[] says = { L("glide-ratio") + " " + N(ratio, 1), L("gets-far") + " " + N(ratio, 1) + " km", L("sinks-at") + " " + N(sink, 1) + " m/s" }; for (int i = 0; i < 3; i++) b.Say(says[i], 474, 30 + 19 * i, 13.5, i == 0 ? Ink.Gold : Ink.Text, 1, true); b.Say(L("steeper-drawn"), 14, 197, 11, Ink.Dim); b.Say(L("best-dashed"), 480, 197, 11, Ink.Green, 1);
        }
        public override void Step(double dt) => clock = (clock + dt * speed.Value / 38 / ratio * 1.6) % 1.08;
        public override void Moving(Stage s) { double t = Math.Min(clock, 1), slope = Math.Atan2(Ground - Y0, ratio * Km) * 180 / Math.PI; s.Put("plane", 64, 32, b => { b.C.Scale(.42, .42); Forces.Side(b); }, X0 + ratio * Km * t, Y0 + (Ground - Y0) * t - 7, slope * .6); }
    }

    /// <summary>A level turn (page 9.5): the lift leans over, its upper part still has to be as large as the weight, and its side part pulls the aeroplane round.</summary>
    sealed class Turn : Picture
    {
        const double Cx = 134, Cy = 108, Unit = 40, Speed = 40; Slider bank; double load, radius, clock;
        protected override void Begin() { High = 208; bank = Slide(L("bank"), 0, 75, 30, x => N(x) + "°"); }
        protected override void Change() { double a = bank.Value * Math.PI / 180; load = 1 / Math.Cos(a); radius = a < .01 ? double.PositiveInfinity : Speed * Speed / (Nature.G * Math.Tan(a)); }

        protected override void Still(Brush b)
        {
            double a = bank.Value * Math.PI / 180, up = Unit, side = Unit * Math.Tan(a), x = Cx + side, y = Cy - up; b.Rect(Ink.Hole, 10, 10, 290, 188); b.Line(Ink.Hair, 1, 14, Cy, 296, Cy); b.At(Cx, Cy, bank.Value, () => Forces.Behind(b));
            b.Dash(Ink.Dim, 1, 3, Cx, y, x, y); b.Dash(Ink.Dim, 1, 3, x, y, x, Cy); b.Arrow(Ink.Blue, 4.5, Cx, Cy, Cx, Cy + Unit); b.Say(L("weight"), Cx - 9, Cy + Unit + 2, 13, Ink.Blue, 1, true); b.Arrow(Ink.Green.With(.6), 3.5, Cx, Cy, Cx, y); if (side > 3) { b.Arrow(Ink.Gold, 4.5, Cx, Cy, x, Cy); if (side > 20) b.Say(L("pulls-round"), Math.Min(x + 5, 296), Cy + 18, 12.5, Ink.Gold, x > 210 ? 1 : 0, true); }
            b.Arrow(Ink.Green, 5, Cx, Cy, x, y); b.Say(L("lift"), Math.Min(x + 6, 292), y - 5, 13.5, Ink.Green, x > 250 ? 1 : 0, true);
            // the path on the ground, from above: four metres to a pixel
            const double mx = 312, my = 10, mw = 170, mh = 92, metre = .19; b.Rect(Ink.Hole, mx, my, mw, mh); b.Say(L("from-above"), mx + mw - 5, my + 14, 11, Ink.Dim, 1);
            b.Clip(mx, my, mw, mh, () => { double r = radius * metre; if (r > 4000) b.Line(Ink.Gold.With(.6), 1.6, mx + 34, my, mx + 34, my + mh); else b.Ring(Ink.Gold.With(.6), 1.6, mx + 34 + r, my + mh / 2, r); });
            double ty = 122; void Tell(string name, string says) { b.Say(name, 312, ty, 12.5); b.Say(says, 482, ty, 14, Ink.Gold, 1, true); ty += 21; }
            Tell(L("load-factor"), N(load, 2)); Tell(L("stall-speed"), N(Nature.StallSpeed * Math.Sqrt(load), 1) + " m/s"); Tell(L("radius"), radius > 20000 ? "-" : N(radius) + " m"); Tell(L("full-circle"), radius > 20000 ? "-" : N(2 * Math.PI * radius / Speed) + " s");
        }
        public override void Step(double dt) => clock += dt;
        public override void Moving(Stage s)
        {
            const double mx = 312, my = 10, mw = 170, mh = 92, metre = .19; double r = radius * metre, way = clock * Speed * metre * 3, x, y, turn;
            if (r > 400) { double along = (way + mh / 2) % mh; y = my + mh - along; double off = r > 4000 ? 0 : (y - my - mh / 2) * (y - my - mh / 2) / (2 * r); x = mx + 34 + off; turn = r > 4000 ? 0 : -(y - my - mh / 2) / r * 57.3; }
            else { double a = way / r; x = mx + 34 + r - r * Math.Cos(a); y = my + mh / 2 - r * Math.Sin(a); turn = a * 180 / Math.PI; }
            if (x > mx + 8 && x < mx + mw - 8 && y > my + 8 && y < my + mh - 8) s.Put("small", 22, 22, b => { b.Fill(Ink.Text, 0, -9, 1.7, -3, 9, 1, 9, 3, 1.5, 2, 1, 7, 4, 9, -4, 9, -1, 7, -1.5, 2, -9, 3, -9, 1, -1.7, -3); }, x, y, turn);
        }
    }
}
