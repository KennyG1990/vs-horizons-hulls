using System;
using Cairo;
using Vintagestory.API.Client;

namespace HorizonsHulls.Course
{
    /// <summary>Colours of the pictures in the course, the same parchment on dark wood as the gauges and the rigging manual. Two things that differ are blue and gold, never red and green.</summary>
    static class Ink
    {
        public static readonly double[] Back = { .125, .1, .078, 1 }, Hole = { .075, .06, .048, 1 }, Text = { .93, .86, .72, 1 }, Dim = { .93, .86, .72, .62 }, Faint = { .93, .86, .72, .28 }, Hair = { .93, .86, .72, .13 },
            Blue = { .38, .77, .86, 1 }, Gold = { .95, .74, .36, 1 }, Green = { .6, .8, .45, 1 }, Red = { .93, .45, .3, 1 }, Wood = { .45, .32, .2, 1 }, Pale = { .72, .56, .38, 1 }, Stone = { .47, .48, .5, 1 },
            Water = { .16, .33, .42, 1 }, Deep = { .1, .22, .3, 1 }, White = { 1, 1, 1, 1 }, Black = { 0, 0, 0, 1 };
        public static double[] With(this double[] c, double alpha) => new[] { c[0], c[1], c[2], alpha };
        public static double[] Mix(double[] a, double[] b, double t) { t = Math.Clamp(t, 0, 1); var r = new double[4]; for (int i = 0; i < 4; i++) r[i] = a[i] + (b[i] - a[i]) * t; return r; }
    }

    /// <summary>Draws with Cairo, measured in the handbook's own unscaled pixels.</summary>
    sealed class Brush
    {
        public readonly Context C;
        public Brush(Context c) { C = c; c.LineCap = LineCap.Round; c.LineJoin = LineJoin.Round; c.Antialias = Antialias.Best; }
        void Set(double[] k) => C.SetSourceRGBA(k[0], k[1], k[2], k[3]);
        void Path(double[] p) { C.NewPath(); C.MoveTo(p[0], p[1]); for (int i = 2; i < p.Length; i += 2) C.LineTo(p[i], p[i + 1]); }
        public void Line(double[] k, double w, params double[] p) { if (p.Length < 4) return; Path(p); C.LineWidth = w; Set(k); C.Stroke(); }
        public void Dash(double[] k, double w, double on, params double[] p) { C.SetDash(new[] { on, on }, 0); C.LineCap = LineCap.Butt; Line(k, w, p); C.SetDash(Array.Empty<double>(), 0); C.LineCap = LineCap.Round; }
        public void Fill(double[] k, params double[] p) { Path(p); C.ClosePath(); Set(k); C.Fill(); }
        public void Shape(double[] fill, double[] edge, double w, params double[] p) { Path(p); C.ClosePath(); Set(fill); C.FillPreserve(); C.LineWidth = w; Set(edge); C.Stroke(); }
        public void Rect(double[] k, double x, double y, double w, double h) { C.NewPath(); C.Rectangle(x, y, w, h); Set(k); C.Fill(); }
        public void Frame(double[] k, double t, double x, double y, double w, double h) { C.NewPath(); C.Rectangle(x, y, w, h); C.LineWidth = t; Set(k); C.Stroke(); }
        void Rounded(double x, double y, double w, double h, double r) { C.NewPath(); C.Arc(x + w - r, y + r, r, -Math.PI / 2, 0); C.Arc(x + w - r, y + h - r, r, 0, Math.PI / 2); C.Arc(x + r, y + h - r, r, Math.PI / 2, Math.PI); C.Arc(x + r, y + r, r, Math.PI, Math.PI * 1.5); C.ClosePath(); }
        public void Box(double[] k, double x, double y, double w, double h, double r = 4) { Rounded(x, y, w, h, r); Set(k); C.Fill(); }
        public void BoxLine(double[] k, double t, double x, double y, double w, double h, double r = 4) { Rounded(x, y, w, h, r); C.LineWidth = t; Set(k); C.Stroke(); }
        public void Dot(double[] k, double x, double y, double r) { C.NewPath(); C.Arc(x, y, r, 0, Math.PI * 2); Set(k); C.Fill(); }
        public void Ring(double[] k, double w, double x, double y, double r, double from = 0, double to = 360) { C.NewPath(); C.Arc(x, y, r, from * Math.PI / 180, to * Math.PI / 180); C.LineWidth = w; Set(k); C.Stroke(); }
        public void Oval(double[] fill, double[] edge, double w, double x, double y, double rx, double ry) { C.Save(); C.Translate(x, y); C.Scale(rx, ry); C.NewPath(); C.Arc(0, 0, 1, 0, Math.PI * 2); C.Restore(); if (fill != null) { Set(fill); C.FillPreserve(); } if (edge != null) { C.LineWidth = w; Set(edge); C.Stroke(); } C.NewPath(); }
        /// <summary>A shaft and a head. One that is too short for a head gets a smaller one, one of no length is not drawn.</summary>
        public void Arrow(double[] k, double w, double x1, double y1, double x2, double y2)
        {
            double len = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)); if (len < 1.5) return;
            double a = Math.Atan2(y2 - y1, x2 - x1), h = Math.Min(w * 3.4, len * .7), t = Math.Min(w, h / 2);
            C.LineCap = LineCap.Butt; Line(k, t, x1, y1, x2 - Math.Cos(a) * h * .85, y2 - Math.Sin(a) * h * .85); C.LineCap = LineCap.Round;
            Fill(k, x2, y2, x2 - h * Math.Cos(a - .48), y2 - h * Math.Sin(a - .48), x2 - h * Math.Cos(a + .48), y2 - h * Math.Sin(a + .48));
        }
        public void Clip(double x, double y, double w, double h, Action what) { C.Save(); C.NewPath(); C.Rectangle(x, y, w, h); C.Clip(); what(); C.Restore(); }
        public void At(double x, double y, double degrees, Action what) { C.Save(); C.Translate(x, y); C.Rotate(degrees * Math.PI / 180); what(); C.Restore(); }

        void Font(double size, bool bold) { C.SelectFontFace(GuiStyle.StandardFontName, FontSlant.Normal, bold ? FontWeight.Bold : FontWeight.Normal); C.SetFontSize(size); }
        public double Wide(string s, double size, bool bold = false) { Font(size, bold); return C.TextExtents(s).XAdvance; }
        /// <summary>Words on a line of writing at y, with a dark edge so that they can be read on anything. Side 0 begins at x, .5 is centred on it, 1 ends there.</summary>
        public void Say(string s, double x, double y, double size = 13, double[] k = null, double side = 0, bool bold = false) { Font(size, bold); double w = side == 0 ? 0 : C.TextExtents(s).XAdvance; x -= w * side; C.SetSourceRGBA(.06, .045, .035, .6); foreach (var (dx, dy) in edge) { C.MoveTo(x + dx, y + dy); C.ShowText(s); } Set(k ?? Ink.Text); C.MoveTo(x, y); C.ShowText(s); C.NewPath(); }
        /// <summary>Words without the dark edge.</summary>
        public void Plain(string s, double x, double y, double size, double[] k, bool bold) { Font(size, bold); Set(k); C.MoveTo(x, y); C.ShowText(s); C.NewPath(); }
        /// <summary>A name with its figure below it, one after the other down the side of a picture.</summary>
        public void Tell(double x, ref double y, string name, string says, double[] k = null) { Say(name, x, y, 12.5); Say(says, x, y + 17, 14, k ?? Ink.Text, 0, true); y += 41; }
        /// <summary>The same in one line: the name on the left, its figure on the right.</summary>
        public void Row(double x, double to, ref double y, string name, string says, double[] k = null) { Say(name, x, y, 12.5); Say(says, to, y, 13.5, k ?? Ink.Text, 1, true); y += 21; }
        /// <summary>The same with the picture's own ground behind it, for figures that a line may run through.</summary>
        public void Tag(string s, double x, double y, double size, double[] k, double side = .5) { double w = Wide(s, size, true); Box(Ink.Back, x - w * side - 3, y - size + 1, w + 6, size + 2, 2); Say(s, x, y, size, k, side, true); }
        static readonly (double, double)[] edge = { (-1.1, 0), (1.1, 0), (0, -1.1), (0, 1.1) };
    }
}
