using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// The air behind a wing, seen from behind: two whirls that turn against each other, of the strength that the weight asks for (Kutta and Joukowski). The span decides how far apart they are (page 7.5).
    /// The ground lets no air through. That is the same as two more whirls below it, the mirror image, and these push against the first ones (page 8.2).
    /// </summary>
    sealed class Wake : Picture
    {
        public static Picture For(Dictionary<string, string> set) { set.TryGetValue("slider", out var s); return s is "span" or "height" ? new Wake { ground = s == "height" } : null; }

        bool ground; Slider hand; double span, high, strong, apart, saved, pull; const double V = 40, Rho = 1.225, Mid = 172, Life = 2.6; double Per => ground ? 10.4 : 14; double Foot => 186;
        readonly (double X, double Y, double Age)[] bits = new (double, double, double)[170]; readonly Random chance = new(7);

        protected override void Begin() { High = 206; hand = ground ? Slide(L("height"), .1, 1.5, 1.5, x => L("spans", N(x, 2))) : Slide(L("span"), 6, 20, 10, x => N(x, 1) + " m"); for (int i = 0; i < bits.Length; i++) bits[i] = New(chance.NextDouble() * Life); }
        /// <summary>Every second one begins near the whirls, where there is most to see.</summary>
        (double, double, double) New(double age)
        {
            if (chance.Next(2) == 0) { double r = .3 + 3.2 * chance.NextDouble(), t = chance.NextDouble() * 6.283, x = (chance.Next(2) * 2 - 1) * apart / 2 + r * Math.Cos(t), y = high + r * Math.Sin(t); if (!ground || y > .1) return (x, y, age); }
            return ((chance.NextDouble() - .5) * 322 / Per, ground ? .1 + chance.NextDouble() * 16.6 : (chance.NextDouble() - .5) * 12.8, age);
        }

        protected override void Change()
        {
            span = ground ? Nature.Span : hand.Value; high = ground ? hand.Value * span : 0; apart = Math.PI / 4 * span; strong = Nature.Weight / (Rho * V * apart);
            saved = ground ? Math.Exp(-2.48 * Math.Pow(2 * high / span, .768)) : 0; pull = Nature.Weight * Nature.Weight / (Nature.Push(V) * Math.PI * span * span * Nature.Even) * (1 - saved);
        }

        /// <summary>The speed that the whirls give the air at a place, in metres from the middle and above the ground. In its core a whirl turns like a wheel.</summary>
        (double X, double Y) Air(double x, double y)
        {
            double vx = 0, vy = 0; void Whirl(double wx, double wy, double way) { double dx = x - wx, dy = y - wy, d = Math.Max(dx * dx + dy * dy, .5); double k = way * strong / (2 * Math.PI * d); vx -= k * dy; vy += k * dx; }
            Whirl(-apart / 2, high, -1); Whirl(apart / 2, high, 1); if (ground) { Whirl(-apart / 2, -high, 1); Whirl(apart / 2, -high, -1); } return (vx, vy);
        }
        double X(double x) => Mid + x * Per; double Y(double y) => ground ? Foot - y * Per : 104 - y * Per;

        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 324, 186); if (ground) { b.Rect(new[] { .24, .27, .19, 1 }, 10, Foot, 324, 10); }
            // the ways the air goes round at this moment
            b.Clip(10, 10, 324, ground ? Foot - 10 : 186, () => { foreach (double far in new[] { .5, 1.0, 1.7, 2.7, 4.2, 6.5 }) foreach (int side in new[] { -1, 1 }) { double px = side * (apart / 2 + far), py = high, sx = px, sy = py, gone = 0; var l = new List<double> { X(px), Y(py) }; for (int i = 0; i < 700; i++) { const double h = .1; var v = Air(px, py); double f = Math.Sqrt(v.X * v.X + v.Y * v.Y); if (f < 1e-4) break; var u = Air(px + v.X / f * h / 2, py + v.Y / f * h / 2); f = Math.Sqrt(u.X * u.X + u.Y * u.Y); px += u.X / f * h; py += u.Y / f * h; gone += h; l.Add(X(px)); l.Add(Y(py)); if (gone > 1 && (px - sx) * (px - sx) + (py - sy) * (py - sy) < .012 || Math.Abs(px) > 30 || Math.Abs(py) > 40) break; } b.Line(Ink.Hair, 1, l.ToArray()); } });
            double w = span / 2 * Per, y = Y(high); b.Shape(Ink.Pale, Ink.Hole, 1, Mid - w, y - 3, Mid - w, y, Mid - 5, y + 2.5, Mid + 5, y + 2.5, Mid + w, y, Mid + w, y - 3, Mid + 5, y - 2, Mid - 5, y - 2); b.Oval(Ink.Wood, Ink.Pale, 1.4, Mid, y + 1, 7, 8);
            double at = 30; b.Tell(350, ref at, L("lift"), N(Nature.Weight) + " N", Ink.Green); b.Tell(350, ref at, L("air-sinks"), N(-Air(0, high).Y, 1) + " m/s", Ink.Blue); b.Tell(350, ref at, L("induced-at", N(V)), N(pull) + " N", Ink.Gold); if (ground) b.Tell(350, ref at, L("ground-saves"), N(saved * 100) + " %", Ink.Text); else b.Tell(350, ref at, L("aspect"), N(span * span / Nature.WingArea, 1), Ink.Text);
        }
        public override void Step(double dt)
        {
            for (int i = 0; i < bits.Length; i++) { var (x, y, age) = bits[i]; var v = Air(x, y); var u = Air(x + v.X * dt / 2, y + v.Y * dt / 2); x += u.X * dt; y += u.Y * dt; age += dt; bits[i] = age > Life || Math.Abs(x) * Per > 159 || (ground ? y < .05 || y > 16.8 : Math.Abs(y) > 6.5) ? New(0) : (x, y, age); }
        }
        public override void Moving(Stage s)
        {
            foreach (var (x, y, age) in bits) { var v = Air(x, y); double fast = Math.Sqrt(v.X * v.X + v.Y * v.Y), show = Math.Min(1, Math.Min(age * 3, (Life - age) * 3)); if (show < .05) continue; double k = Math.Min(.28, .9 / Math.Max(fast, .1)); var tint = Ink.Mix(Ink.Blue, Ink.White, fast / 7); tint[3] = show * (.35 + .65 * Math.Min(1, fast / 3)); s.Line(tint, 1.8, X(x - v.X * k / 2), Y(y - v.Y * k / 2), X(x + v.X * k / 2), Y(y + v.Y * k / 2)); }
        }
    }
}
