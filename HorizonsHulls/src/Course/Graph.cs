using System;
using System.Collections.Generic;
using System.Linq;

namespace HorizonsHulls.Course
{
    /// <summary>Curves with a dot that follows the slider. Every curve is a formula from <see cref="Nature"/>, at the place where the slider stands.</summary>
    static class Graph
    {
        public static Picture For(Dictionary<string, string> set)
        {
            set.TryGetValue("curves", out var c);
            return c switch { "parasite,induced,total" => new DragCurve(), "power required,power available" => new PowerCurve(), "pressure by height" => new PressureCurve(), "cg envelope" => new Loading(), "direct,inverse,square,root,cube" => new Growth(), "flight envelope" => new Envelope(), "form drag,skin friction,sum" => new Fineness(), _ => null };
        }
    }

    abstract class Curves : Picture
    {
        protected const double X0 = 56, X1 = 330; protected double Y0 = 180, Y1 = 26, FromX, ToX, ToY; protected Slider At; protected string Across = "", Up = "";
        protected double X(double v) => X0 + (v - FromX) / (ToX - FromX) * (X1 - X0);
        protected double Y(double v) => Y0 - v / ToY * (Y0 - Y1);
        protected Curves() => Moves = false;

        protected void Axes(Brush b, double stepX, double stepY)
        {
            b.Rect(Ink.Hole, X0, Y1 - 8, X1 - X0, Y0 - Y1 + 8);
            for (double v = Math.Ceiling(FromX / stepX) * stepX; v <= ToX + 1e-6; v += stepX) { b.Line(Ink.Hair, 1, X(v), Y1 - 8, X(v), Y0); b.Say(N(v), X(v), Y0 + 15, 11, Ink.Dim, .5); }
            for (double v = 0; v <= ToY + 1e-6; v += stepY) { b.Line(Ink.Hair, 1, X0, Y(v), X1, Y(v)); b.Say(N(v), X0 - 6, Y(v) + 4, 11, Ink.Dim, 1); }
            b.Line(Ink.Dim, 1.3, X0, Y1 - 8, X0, Y0, X1, Y0); b.Say(Across, X1, Y0 + 30, 12, Ink.Dim, 1); b.Say(Up, X0 - 40, Y1 - 13, 12, Ink.Dim);
        }
        protected void Curve(Brush b, Func<double, double> f, double[] k, double w = 2.4) { var l = new List<double>(); for (int i = 0; i <= 90; i++) { double v = FromX + (ToX - FromX) * i / 90, y = f(v); if (y > ToY * 1.03) continue; l.Add(X(v)); l.Add(Y(y)); } b.Line(k, w, l.ToArray()); }
        protected void Mark(Brush b, double v, params (double Y, double[] K)[] on) { b.Line(Ink.Gold.With(.5), 1.2, X(v), Y1 - 8, X(v), Y0); foreach (var (y, k) in on) if (y <= ToY * 1.02) { b.Dot(Ink.Hole, X(v), Y(y), 6); b.Dot(k, X(v), Y(y), 4.6); } }
        /// <summary>Names and figures beside the curves, one below the other.</summary>
        protected static void List(Brush b, double x, double y, params (string Name, string Says, double[] K)[] all) { foreach (var (name, says, k) in all) { b.Rect(k, x, y - 9, 10, 10); b.Say(name, x + 17, y, 12.5, Ink.Text); b.Say(says, x + 17, y + 17, 14, k, 0, true); y += 40; } }
    }

    /// <summary>A body with one frontal area that gets longer (page 7.3), by Hoerner's rule for streamlined bodies: rubbing grows with the length, and what is left behind shrinks.</summary>
    sealed class Fineness : Curves
    {
        const double Rubs = .0035; static double Skin(double f) => 3 * f * Rubs; static double Sum(double f) => Rubs * (3 * f + 4.5 / Math.Sqrt(f) + 21 / (f * f)); static double Form(double f) => Sum(f) - Skin(f);
        protected override void Begin() { High = 216; (FromX, ToX, ToY) = (1, 10, .12); (Across, Up) = (L("long-thick"), L("drag-number")); At = Slide(L("long-thick"), 1, 10, 4, x => N(x, 1)); }
        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, X0, Y1 - 8, X1 - X0, Y0 - Y1 + 8); for (int v = 1; v <= 10; v++) { b.Line(Ink.Hair, 1, X(v), Y1 - 8, X(v), Y0); if (v % 2 == 0) b.Say(N(v), X(v), Y0 + 15, 11, Ink.Dim, .5); } for (int i = 0; i <= 6; i++) { double v = i * .02; b.Line(Ink.Hair, 1, X0, Y(v), X1, Y(v)); b.Say(N(v, 2), X0 - 6, Y(v) + 4, 11, Ink.Dim, 1); } b.Line(Ink.Dim, 1.3, X0, Y1 - 8, X0, Y0, X1, Y0); b.Say(Across, X1, Y0 + 30, 12, Ink.Dim, 1); b.Say(Up, X0 - 40, Y1 - 13, 12, Ink.Dim);
            double f = At.Value; Curve(b, Form, Ink.Blue); Curve(b, Skin, Ink.Green); Curve(b, Sum, Ink.Gold, 3); Mark(b, f, (Form(f), Ink.Blue), (Skin(f), Ink.Green), (Sum(f), Ink.Gold)); List(b, 348, 34, (L("form-drag"), N(Form(f), 3), Ink.Blue), (L("skin-drag"), N(Skin(f), 3), Ink.Green), (L("both-drag"), N(Sum(f), 3), Ink.Gold)); double half = 13, len = f * half * 2, x = 352, k = Math.Min(1, 128 / len); half *= k; len *= k; var p = new List<double>(); for (int side = -1; side <= 1; side += 2) for (int i = 0; i <= 20; i++) { double t = side < 0 ? i / 20.0 : 1 - i / 20.0, h = t < .3 ? Math.Sqrt(1 - Math.Pow(1 - t / .3, 2)) : 1 - Math.Pow((t - .3) / .7, 1.8); p.Add(x + t * len); p.Add(172 + side * half * h); } b.Shape(Ink.Wood, Ink.Pale, 1.4, p.ToArray());
        }
    }

    /// <summary>Drag of the aeroplane over speed (page 7.6). It is least where both kinds are equal.</summary>
    sealed class DragCurve : Curves
    {
        protected override void Begin() { High = 216; (FromX, ToX, ToY) = (25, 65, 1600); (Across, Up) = (L("speed-ms"), L("newtons")); At = Slide(L("speed"), 25, 65, 38, x => N(x, 1) + " m/s"); }
        protected override void Still(Brush b)
        {
            double v = At.Value, p = Nature.ParasiteDrag(v), i = Nature.InducedDrag(v); Axes(b, 10, 400); Curve(b, Nature.ParasiteDrag, Ink.Blue); Curve(b, x => Nature.InducedDrag(x), Ink.Green); Curve(b, Nature.Drag, Ink.Gold, 3); Mark(b, v, (p, Ink.Blue), (i, Ink.Green), (p + i, Ink.Gold));
            List(b, 348, 32, (L("parasite"), N(p) + " N", Ink.Blue), (L("induced"), N(i) + " N", Ink.Green), (L("total"), N(p + i) + " N", Ink.Gold)); b.Say(L("lift-per-drag") + " " + N(Nature.Weight / (p + i), 1), 348, 158, 14, Ink.Text, 0, true);
            if (v < Nature.StallSpeed) b.Say(L("too-slow"), 348, 180, 12.5, Ink.Red);
        }
    }

    /// <summary>Power that level flight takes, and power that engine and propeller give (page 9.2). Between them lies what is left for climbing.</summary>
    sealed class PowerCurve : Curves
    {
        protected override void Begin() { High = 216; (FromX, ToX, ToY) = (25, 65, 100); (Across, Up) = (L("speed-ms"), "kW"); At = Slide(L("speed"), 25, 65, 50, x => N(x, 1) + " m/s"); }
        protected override void Still(Brush b)
        {
            double Needs(double x) => Nature.Drag(x) * x / 1000; double has = Nature.Shaft * Nature.Useful / 1000, v = At.Value, spare = has - Needs(v); Axes(b, 10, 25); var area = new List<double>(); for (double x = FromX; x <= ToX && Needs(x) <= has; x += .5) { area.Add(X(x)); area.Add(Y(Needs(x))); } area.Add(X0); area.Add(Y(has)); b.Fill(Ink.Green.With(.13), area.ToArray());
            Curve(b, Needs, Ink.Gold, 3); Curve(b, _ => has, Ink.Blue); Mark(b, v, (Needs(v), Ink.Gold), (has, Ink.Blue)); if (spare > 2) b.Arrow(Ink.Green, 4, X(v), Y(Needs(v)) - 7, X(v), Y(has) + 6);
            List(b, 348, 32, (L("power-needs"), N(Needs(v), 1) + " kW", Ink.Gold), (L("power-has"), N(has) + " kW", Ink.Blue), spare >= 0 ? (L("climbs"), N(spare * 1000 / Nature.Weight, 1) + " m/s", Ink.Green) : (L("sinks"), N(-spare * 1000 / Nature.Weight, 1) + " m/s", Ink.Red)); if (v < Nature.StallSpeed) b.Say(L("too-slow"), 348, 170, 12.5, Ink.Red);
        }
    }

    /// <summary>Pressure over height (page 4.2): the same share is lost with each equal step.</summary>
    sealed class PressureCurve : Curves
    {
        protected override void Begin() { High = 216; (FromX, ToX, ToY) = (0, 15000, 1000); (Across, Up) = (L("height-m"), "hPa"); At = Slide(L("height"), 0, 15000, 0, x => N(Math.Round(x / 50) * 50) + " m"); }
        protected override void Still(Brush b)
        {
            double P(double x) => Nature.StandardPressure(x) / 100; double h = At.Value; Axes(b, 5000, 250); foreach (int k in new[] { 1, 2 }) { double at = k * 5500; b.Dash(Ink.Blue.With(.5), 1, 3, X0, Y(P(at)), X(at), Y(P(at)), X(at), Y0); b.Say(k == 1 ? "½" : "¼", X(at) + 7, Y(P(at)) - 5, 14, Ink.Blue, 0, true); }
            Curve(b, P, Ink.Gold, 3); Mark(b, h, (P(h), Ink.Gold)); List(b, 348, 32, (L("pressure"), N(P(h)) + " hPa", Ink.Gold), (L("of-sea"), N(P(h) / 10.1325) + " %", Ink.Text));
        }
    }

    /// <summary>The five ways in which one thing goes with another (page 1.5).</summary>
    sealed class Growth : Picture
    {
        Slider x;
        protected override void Begin() { (High, Moves) = (190, false); x = Slide("x", .5, 3, 1, v => N(v, 2)); }
        protected override void Still(Brush b)
        {
            double v = x.Value; var all = new[] { (L("direct"), v), (L("inverse"), 1 / v), (L("square"), v * v), (L("root"), Math.Sqrt(v)), (L("cube"), v * v * v) }; const double foot = 158, one = 15; b.Dash(Ink.Dim, 1, 3, 20, foot - one, 472, foot - one); b.Say("1", 12, foot - one + 4, 11, Ink.Dim, .5); b.Line(Ink.Dim, 1.2, 20, foot, 472, foot);
            for (int i = 0; i < 5; i++) { double m = 70 + i * 88, h = Math.Min(all[i].Item2 * one, 128); bool more = all[i].Item2 * one > 128; var k = i == 1 ? Ink.Blue : Ink.Gold; b.Rect(k.With(.85), m - 20, foot - h, 40, h); if (more) b.Fill(k, m - 20, foot - h - 3, m + 20, foot - h - 3, m, foot - h - 13); b.Tag(N(all[i].Item2, 2), m, foot - h - (more ? 17 : 6), 13, k); b.Say(all[i].Item1, m, foot + 17, 12.5, Ink.Text, .5); }
        }
    }

    /// <summary>Where the aeroplane may fly (page 9.6): on the left it stalls, above it breaks, on the right it is too fast.</summary>
    sealed class Envelope : Curves
    {
        const double Most = 3.8, Least = -1.5, Never = 72; Slider load;
        protected override void Begin() { High = 216; (FromX, ToX, ToY) = (0, 80, 1); At = SlideOf(L("speed"), 0, 80, Number("start", 40), x => N(x) + " m/s"); load = SlideOf(L("load-factor"), -2, 5, Number("start2", 1), x => N(x, 1)); }
        double Load(double n) => 146 - n * 27;
        protected override void Still(Brush b)
        {
            double S(double v) => v * v / (Nature.StallSpeed * Nature.StallSpeed); double u = At.Value, n = load.Value; b.Rect(Ink.Hole, X0, 10, X1 - X0, 188); var room = new List<double>(); void Add(double v, double k) { room.Add(X(v)); room.Add(Load(k)); }
            double va = Nature.StallSpeed * Math.Sqrt(Most), vn = Nature.StallSpeed * Math.Sqrt(-Least / .7); for (double v = 0; v <= va; v += 1) Add(v, S(v)); Add(va, Most); Add(Never, Most); Add(Never, 0); Add(60, Least); Add(vn, Least); for (double v = vn; v >= 0; v -= 1) Add(v, -S(v) * .7);
            b.Shape(Ink.Green.With(.2), Ink.Green, 2, room.ToArray()); foreach (int k in new[] { -1, 0, 1, 2, 3, 4 }) { b.Line(k == 0 ? Ink.Dim : Ink.Hair, 1, X0, Load(k), X1, Load(k)); b.Say(N(k), X0 - 6, Load(k) + 4, 11, Ink.Dim, 1); } foreach (int k in new[] { 20, 40, 60, 80 }) { b.Line(Ink.Hair, 1, X(k), 10, X(k), 198); b.Say(N(k), X(k), 211, 11, Ink.Dim, .5); }
            b.Say(L("stalls"), X(12), Load(3.2), 12, Ink.Dim); b.Say(L("breaks"), X(40), Load(4.35), 12, Ink.Dim, .5); b.Dash(Ink.Gold.With(.8), 1.2, 3, X(va), Load(Most), X(va), 198); b.Say("VA", X(va) + 5, Load(Most) + 16, 12, Ink.Gold);
            double most = Math.Min(S(u), Most), least = -Math.Min(S(u) * .7, -Least); bool stall = n > S(u) || n < -S(u) * .7, much = n > Most || n < Least, fast = u > Never, fine = !stall && !much && !fast; b.Dot(Ink.Hole, X(u), Load(n), 7); b.Dot(fine ? Ink.Gold : Ink.Red, X(u), Load(n), 5.5);
            b.Say(fine ? L("flies") : stall ? L("it-stalls") : much ? L("it-breaks") : L("too-fast"), 344, 40, 15, fine ? Ink.Green : Ink.Red, 0, true); b.Say(L("stall-at"), 344, 78, 12.5); b.Say(N(Nature.StallSpeed * Math.Sqrt(Math.Max(0, n)), 1) + " m/s", 344, 96, 14, Ink.Gold, 0, true); b.Say(L("bank-for"), 344, 130, 12.5); b.Say(n >= 1 ? N(Math.Acos(1 / n) * 180 / Math.PI) + "°" : "-", 344, 148, 14, Ink.Gold, 0, true);
        }
    }

    /// <summary>Loading the aeroplane of page 11.2: weights with their arms, the sum of moments, and the frame in which the point has to stay.</summary>
    sealed class Loading : Picture
    {
        const double Empty = 650, EmptyArm = 2.10, MostWeight = 1000, Front = 2.10, Back = 2.35; static readonly double[] Arms = { 2.2, 3.0, 2.5, 3.6 };
        protected override void Begin()
        {
            (High, Moves) = (204, false); var start = Get("start", "160,80,90,20").Split(',').Select(s => double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : 0).ToArray(); double[] most = { 200, 200, 120, 80 }; string[] names = { L("front"), L("rear"), L("fuel"), L("baggage") };
            for (int i = 0; i < 4; i++) SlideOf(names[i], 0, most[i], start[i], x => N(Math.Round(x)) + " kg");
        }
        protected override void Still(Brush b)
        {
            double kg = Empty, moment = Empty * EmptyArm; for (int i = 0; i < 4; i++) { double w = Math.Round(Sliders[i].Value); kg += w; moment += w * Arms[i]; } double cg = moment / kg; bool heavy = kg > MostWeight + .01, front = cg < Front, back = cg > Back;
            // The aeroplane from the side, with everything at its arm. Its nose is the datum.
            const double nose = 26, metre = 44, floor = 128; double At(double arm) => nose + arm * metre;
            b.Fill(Ink.Pale.With(.35), At(0), 104, At(.35), 92, At(1.5), 86, At(1.9), 66, At(3.1), 64, At(3.9), 84, At(5.2), 92, At(5.5), 60, At(5.8), 60, At(5.75), 104, At(3.8), 118, At(.6), 122, At(.1), 114); b.Fill(Ink.Pale, At(1.8), 92, At(1.95), 88, At(3.3), 93, At(3.4), 96, At(1.95), 97); b.Line(Ink.Dim, 3, At(.02), 84, At(.02), 126);
            double[][] ks = { Ink.Gold, Ink.Gold, Ink.Blue, Ink.Stone }; for (int i = 0; i < 4; i++) { double w = Sliders[i].Value, s = Math.Sqrt(w) * 1.55; if (w >= 1) b.Shape(ks[i].With(.85), Ink.Hole, 1, At(Arms[i]) - s / 2, 112 - s, At(Arms[i]) + s / 2, 112 - s, At(Arms[i]) + s / 2, 112, At(Arms[i]) - s / 2, 112); }
            b.Line(Ink.Dim, 1.2, At(0), floor + 14, At(5.8), floor + 14); for (int i = 0; i <= 5; i++) { b.Line(Ink.Dim, 1, At(i), floor + 11, At(i), floor + 17); b.Say(i + " m", At(i), floor + 30, 11, Ink.Dim, .5); }
            b.Rect(Ink.Green.With(.4), At(Front), floor + 9, At(Back) - At(Front), 5); var k = front || back ? Ink.Red : Ink.Gold; b.Fill(k, At(cg), floor - 1, At(cg) - 7, floor + 11, At(cg) + 7, floor + 11); b.Say(N(cg, 3) + " m", At(cg), 34, 14, k, .5, true); b.Dash(k.With(.7), 1.2, 3, At(cg), 40, At(cg), floor - 2);
            b.Say(heavy ? L("too-heavy") : front ? L("too-far-front") : back ? L("too-far-back") : L("loaded-well"), 26, 190, 14.5, heavy || front || back ? Ink.Red : Ink.Green, 0, true);
            // weight over centre of gravity
            const double x0 = 344, x1 = 480, y0 = 158, y1 = 12; double X(double c) => x0 + (c - 2.0) / .5 * (x1 - x0); double Y(double m) => y0 - (m - 600) / 550 * (y0 - y1); b.Rect(Ink.Hole, x0, y1, x1 - x0, y0 - y1); b.Shape(Ink.Green.With(.2), Ink.Green, 1.8, X(Front), Y(620), X(Front), Y(MostWeight), X(Back), Y(MostWeight), X(Back), Y(620));
            foreach (int m in new[] { 700, 800, 900, 1000, 1100 }) { b.Line(Ink.Hair, 1, x0, Y(m), x1, Y(m)); b.Say(N(m), x0 - 5, Y(m) + 4, 10.5, Ink.Dim, 1); } foreach (double c in new[] { 2.1, 2.2, 2.3, 2.4 }) { b.Line(Ink.Hair, 1, X(c), y1, X(c), y0); b.Say(N(c, 1), X(c), y0 + 14, 10.5, Ink.Dim, .5); }
            double px = Math.Clamp(X(cg), x0 + 5, x1 - 5), py = Math.Clamp(Y(kg), y1 + 5, y0 - 5); b.Dot(Ink.Hole, px, py, 7); b.Dot(heavy || front || back ? Ink.Red : Ink.Gold, px, py, 5.5); b.Say(N(kg) + " kg", (x0 + x1) / 2, y0 + 35, 14, heavy ? Ink.Red : Ink.Gold, .5, true);
        }
    }
}
