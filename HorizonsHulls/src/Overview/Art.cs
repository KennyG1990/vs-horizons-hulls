using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    public enum Mark { Weight, Lift, Buoyancy, Loading, Hook, Ballast }

    /// <summary>What the ship overview draws by itself: the marks in the picture and the table beside it. In the game's own window colours, like the gauges.</summary>
    public static class Art
    {
        static readonly double[] ink = { .93, .86, .72, 1 }, quiet = { .8, .73, .6, 1 }, dark = { 0, 0, 0, .6 }, bad = { .95, .5, .35, 1 }, amber = { .95, .74, .36, 1 };
        /// <summary>Weight as good as black and white, lift like the sky, water like water, hooks brass, ballast green.</summary>
        public static Vec4f Colour(Mark m) => m switch { Mark.Weight => new(.95f, .88f, .72f, 1), Mark.Lift => new(.98f, .7f, .3f, 1), Mark.Buoyancy => new(.4f, .72f, .95f, 1), Mark.Loading => new(.62f, .82f, .92f, 1), Mark.Hook => new(.86f, .66f, .36f, 1), _ => new(.6f, .85f, .45f, 1) };
        static void Set(Context c, double[] col) => c.SetSourceRGBA(col[0], col[1], col[2], col[3]);
        static void Set(Context c, Vec4f col) => c.SetSourceRGBA(col.X, col.Y, col.Z, col.W);
        static void Font(Context c, double size, bool bold = false) { c.SelectFontFace(GuiStyle.StandardFontName, FontSlant.Normal, bold ? FontWeight.Bold : FontWeight.Normal); c.SetFontSize(size); }

        /// <summary>One mark, s pixels across.</summary>
        public static void Draw(Context c, Mark m, double s)
        {
            double h = s / 2, r = s * .42; c.LineCap = LineCap.Round; c.LineJoin = LineJoin.Round; void Ring(Vec4f fill) { c.NewPath(); c.Arc(h, h, r + s * .06, 0, Math.PI * 2); Set(c, dark); c.Fill(); c.NewPath(); c.Arc(h, h, r, 0, Math.PI * 2); Set(c, fill); c.Fill(); }
            void Line(double w, params (double X, double Y)[] p) { c.NewPath(); c.MoveTo(p[0].X * s, p[0].Y * s); foreach (var q in p.Skip(1)) c.LineTo(q.X * s, q.Y * s); c.LineWidth = w * s; c.Stroke(); }
            var black = new[] { .12, .1, .08, 1 };
            switch (m)
            {
                case Mark.Weight:           // the sign every aircraft has for it
                    Ring(Colour(m)); Set(c, black); foreach (double a in new[] { 0, Math.PI }) { c.NewPath(); c.MoveTo(h, h); c.Arc(h, h, r, a, a + Math.PI / 2); c.ClosePath(); c.Fill(); } break;
                case Mark.Lift: Ring(Colour(m)); Set(c, black); Line(.09, (.5, .72), (.5, .3)); Line(.09, (.33, .46), (.5, .29), (.67, .46)); break;
                case Mark.Buoyancy: Ring(Colour(m)); Set(c, black); Line(.09, (.5, .56), (.5, .24)); Line(.09, (.37, .37), (.5, .24), (.63, .37)); Line(.08, (.27, .7), (.42, .64), (.58, .7), (.73, .64)); break;
                case Mark.Loading: Ring(Colour(m)); Set(c, black); Line(.09, (.5, .26), (.5, .6)); Line(.09, (.37, .48), (.5, .61), (.63, .48)); Line(.09, (.3, .73), (.7, .73)); break;
                case Mark.Hook:
                    Ring(Colour(m)); Set(c, black); Line(.09, (.5, .22), (.5, .42)); c.NewPath(); c.Arc(h, s * .56, s * .14, -Math.PI / 2, Math.PI * .85); c.LineWidth = .09 * s; c.Stroke(); break;
                case Mark.Ballast: c.NewPath(); c.Rectangle(s * .14, s * .14, s * .72, s * .72); Set(c, dark); c.Fill(); c.NewPath(); c.Rectangle(s * .2, s * .2, s * .6, s * .6); Set(c, Colour(m)); c.Fill(); Set(c, black); Line(.09, (.5, .34), (.5, .66)); Line(.09, (.34, .5), (.66, .5)); break;
            }
        }

        /// <summary>Letters as plain shapes. The way Windows draws them has coloured edges, which are for a white page and not for a window that lets the wood shine through.</summary>
        static void Put(Context c, string s, double x, double y) { c.NewPath(); c.MoveTo(x, y); c.TextPath(s); c.Fill(); }

        /// <summary>Words with a dark edge, to be read on any ship.</summary>
        public static double Measure(Context c, string s, double size) { Font(c, size); return c.TextExtents(s).XAdvance; }
        public static void Words(Context c, string s, double x, double size, Vec4f col) { Font(c, size); c.MoveTo(x, Math.Round(size)); c.TextPath(s); c.SetSourceRGBA(0, 0, 0, .75); c.LineWidth = size * .24; c.LineJoin = LineJoin.Round; c.StrokePreserve(); Set(c, col); c.Fill(); }

        // ------------------------------------------------------------ the table

        public const double Row = 16.5, Head = 19;
        static string L(string key, params object[] a) => Lang.Get("horizonshulls:" + key, a);
        public static string Num(double v, string f = "0.0") { string s = v.ToString(f, GlobalConstants.DefaultCultureInfo); return s.Trim('0', '.', ',', '-', '+') == "" ? s.TrimStart('-', '+') : s; }
        /// <summary>Kilograms up to ten tons, tons above.</summary>
        public static string Kg(double kg) => Math.Abs(kg) < 9999.5 ? L("over-kg", Num(kg, "#,0")) : L("over-tons", Num(kg / 1000, "#,0.0"));

        /// <summary>One line: a heading, or a name with what it is. Bad ones are red, and a bar shows a share.</summary>
        public readonly record struct Line(string Name, string Is = null, bool Heading = false, bool Bad = false, double Bar = -1);

        public static List<Line> Table(OverviewReport r, System.Func<string, string> name, bool air, bool withRopes = true)
        {
            var t = new List<Line>(); void H(string key) => t.Add(new(L("over-" + key), Heading: true)); void A(string key, string v, bool bad = false) => t.Add(new(L("over-" + key), v, Bad: bad));
            bool x = r.Bow is "east" or "west"; double Side(float[] b, int i) => b[i + 3] - b[i]; string Len(double v) => Num(v, Math.Abs(v - Math.Round(v)) < .3 ? "0" : "0.0"); bool lifted = r.MostLift > 0, bag = r.MostLift > r.MostRotors + .5; string Both(int i) => bag ? L("over-hull-and-all", Len(Side(r.Hull, i)), Len(Side(r.All, i))) : L("over-blocks-long", Len(Side(r.Hull, i)));
            H("size"); A("length", Both(x ? 0 : 2)); A("width", Both(x ? 2 : 0)); A("height", Both(1)); A("blocks", Num(r.Blocks, "#,0"));
            H("weight"); A("empty", Kg(r.Empty)); if (r.Cargo > .5f) A("cargo-aboard", Kg(r.Cargo)); A(withRopes ? "load" : "load-water", Kg(r.Load)); A("weighs", Kg(r.Weighs));
            if (lifted)
            {
                H("lift"); if (r.Ship != null && bag) A("lift-now", Kg(r.LiftNow)); if (bag) A("lift-most", Kg(r.MostLift - r.MostRotors)); if (r.MostRotors > 0) A("lift-rotors", Kg(r.MostRotors));
                if (r.CanFly) { A("takeoff", Kg(r.MostTakeoff)); A("cargo", Kg(r.Left(true)), r.Left(true) < 0); } t.Add(new(L("over-air", Num(r.Outside, "0"), Num(r.Height, "0")), ""));
            }
            H("water"); A("draught", L("over-blocks-long", Num(r.Draught))); if (r.Floats) A("freeboard", L("over-blocks-long", Num(r.Freeboard)), r.Freeboard < AtlasCore.Physics.Hydrostatics.Spare); if (r.Floats && r.Stands) A("cargo", Kg(Math.Max(0, r.Room)), r.Room <= 0);
            A("upright", L(!r.Floats && !r.Fills ? "over-sinks" : r.Fills ? "over-fills" : r.Stands ? "over-yes" : "over-no"), !r.Floats || !r.Stands);
            if (r.KindCodes != null) { H("heaviest"); double all = Math.Max(1, r.Empty + r.Cargo); for (int i = 0; i < r.KindCodes.Length; i++) t.Add(new(L("over-kind", Num(r.KindCounts[i], "#,0"), name(r.KindCodes[i])), Kg(r.KindKg[i]), Bar: r.KindKg[i] / all)); }
            return t;
        }

        public static double Height(IEnumerable<Line> t) => t.Sum(l => l.Heading ? Head : Row);

        /// <summary>The table, at its natural size. The caller has scaled the paper. Nothing in it is see-through: the game would mix that twice.</summary>
        public static void Paint(Context c, IReadOnlyList<Line> t, double wide)
        {
            double y = 0;
            foreach (var l in t)
            {
                if (l.Heading) { Font(c, 13, true); Set(c, amber); Put(c, l.Name, 0, y + 14); double from = c.TextExtents(l.Name).XAdvance + 6; c.SetSourceRGB(.42, .35, .26); c.Rectangle(from, y + 10, wide - from, 1); c.Fill(); y += Head; continue; }
                if (l.Bar >= 0) { c.NewPath(); c.SetSourceRGB(.4, .31, .2); c.Rectangle(0, y + 1.5, Math.Max(1, wide * Math.Min(1, l.Bar)), Row - 3); c.Fill(); }
                Font(c, 12.5, true); double taken = string.IsNullOrEmpty(l.Is) ? 0 : c.TextExtents(l.Is).XAdvance; if (taken > 0) { Set(c, l.Bad ? bad : ink); Put(c, l.Is, wide - taken, y + 12.5); }
                Font(c, 12.5); Set(c, l.Is == "" ? quiet : ink); Put(c, Short(c, l.Name, wide - taken - 10), l.Bar >= 0 ? 4 : 0, y + 12.5); y += Row;
            }
        }

        static string Short(Context c, string s, double wide) { if (c.TextExtents(s).XAdvance <= wide) return s; while (s.Length > 3 && c.TextExtents(s + "...").XAdvance > wide) s = s[..^1]; return s.TrimEnd() + "..."; }

        // ------------------------------------------------------------ in words

        /// <summary>How she leans, in words: which end is up and which side is down.</summary>
        public static string Leans(Vec3d up, BlockFacing bow)
        {
            var (pitch, heel) = Balance.Angles(up, bow); var say = new List<string>(); double p = Math.Round(pitch, 1), h = Math.Round(heel, 1); if (Math.Abs(p) >= .1) say.Add(L(p > 0 ? "over-bow-up" : "over-bow-down", Num(Math.Abs(p)))); if (Math.Abs(h) >= .1) say.Add(L(h > 0 ? "over-starboard" : "over-port", Num(Math.Abs(h))));
            return say.Count == 0 ? L("over-level") : say.Count == 1 ? say[0] : L("over-and", say[0], say[1]);
        }

        /// <summary>Plain ship-frame wording for relocating a loaded container (e.g. "Move Chest (578 kg) 3 forward, 2 to port (0.3°).").</summary>
        public static string MoveHint(OverviewPlaces p, BlockFacing bow, System.Func<string, string> name)
        {
            if (p?.MoveFrom is not { Length: 3 } f || p.MoveTo is not { Length: 3 } t || p.MoveUp == null || string.IsNullOrEmpty(p.MoveCode)) return "";
            int dx = t[0] - f[0], dy = t[1] - f[1], dz = t[2] - f[2];
            int fwd = dx * bow.Normali.X + dz * bow.Normali.Z, stbd = -dx * bow.Normali.Z + dz * bow.Normali.X;
            var dirs = new List<string>();
            if (fwd != 0) dirs.Add(L(fwd > 0 ? "over-dir-fwd" : "over-dir-aft", Math.Abs(fwd)));
            if (stbd != 0) dirs.Add(L(stbd > 0 ? "over-dir-stbd" : "over-dir-port", Math.Abs(stbd)));
            if (dy != 0) dirs.Add(L(dy > 0 ? "over-dir-up" : "over-dir-down", Math.Abs(dy)));
            string where = dirs.Count == 0 ? L("over-level") : string.Join(", ", dirs);
            return L("over-move-cargo", name(p.MoveCode), Kg(p.MoveKg), where, Num(Balance.Degrees(p.MoveUp)));
        }
    }
}
