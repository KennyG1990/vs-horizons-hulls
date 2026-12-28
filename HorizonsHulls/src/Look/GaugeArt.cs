using System;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    public enum Dial { Airspeed, Horizon, Altimeter, Turn, Heading, Climb }

    /// <summary>
    /// How the gauges are drawn. All in the game's own window colours: parchment on dark wood, a brass rim, the pale blue of a chosen slot for what is held.
    /// The board, the icons at the helm and the pictures in the handbook all come from here, so they always show the same thing.
    /// </summary>
    static class GaugeArt
    {
        public static readonly double[] White = { 1, 1, 1, 1 }, Face = { .11, .085, .065, 1 }, Ink = { .93, .86, .72, 1 }, Faint = { .93, .86, .72, .45 }, Brass = { .62, .47, .27, 1 }, Dark = { 0, 0, 0, .55 },
            Sky = { .33, .43, .48, 1 }, Earth = { .33, .23, .15, 1 }, Ship = { .95, .74, .36, 1 }, Held = { .38, .77, .86, 1 }, BeaconCol = { .28, .88, .55, 1 };
        public static readonly Vec4f LampOn = new(.38f, .77f, .86f, 1), LampOff = new(.05f, .04f, .03f, .6f), LampBad = new(1, .55f, .2f, 1);

        /// <summary>Half the sweep of a round scale, in degrees either side of the top.</summary>
        public const double Sweep = 130;
        public const double MostSpeed = 12, MostHeight = 200, MostClimb = 3, MostTurn = 20, MostPitch = 20;
        public static double AtSpeed(double v) => -Sweep + 2 * Sweep * GameMath.Clamp(v / MostSpeed, -.04, 1.04);
        public static double AtHeight(double y) => -Sweep + 2 * Sweep * GameMath.Clamp(y / MostHeight, -.04, 1.04);
        /// <summary>Level points left, climbing swings it up, as in an aircraft.</summary>
        public static double AtClimb(double v) => -90 + 135 * GameMath.Clamp(v / MostClimb, -1.05, 1.05);
        public static double AtTurn(double rate) => -60 * GameMath.Clamp(rate / MostTurn, -1.1, 1.1);

        static void Set(Context c, double[] col) => c.SetSourceRGBA(col[0], col[1], col[2], col[3]);
        public static void Dot(Context c, double x, double y, double r, double[] col) { c.NewPath(); c.Arc(x, y, r, 0, Math.PI * 2); Set(c, col); c.Fill(); }
        static void Line(Context c, double x1, double y1, double x2, double y2, double w, double[] col) { c.NewPath(); c.MoveTo(x1, y1); c.LineTo(x2, y2); c.LineWidth = w; Set(c, col); c.Stroke(); }
        /// <summary>From the middle outwards, clockwise from the top.</summary>
        static (double X, double Y) On(double m, double r, double deg) => (m + r * Math.Sin(deg * GameMath.DEG2RAD), m - r * Math.Cos(deg * GameMath.DEG2RAD));
        static void Tick(Context c, double m, double r1, double r2, double deg, double w, double[] col) { var a = On(m, r1, deg); var b = On(m, r2, deg); Line(c, a.X, a.Y, b.X, b.Y, w, col); }
        static void Words(Context c, string s, double x, double y, double size, double[] col, bool bold = false)
        {
            c.SelectFontFace(GuiStyle.StandardFontName, FontSlant.Normal, bold ? FontWeight.Bold : FontWeight.Normal);
            c.SetFontSize(size);
            var e = c.TextExtents(s);
            Set(c, col);
            c.MoveTo(x - e.Width / 2 - e.XBearing, y - e.Height / 2 - e.YBearing);
            c.ShowText(s);
        }

        /// <summary>The still part of a dial: rim, face and scale. Everything is measured in parts of its size s.</summary>
        public static void Plate(Context c, Dial d, double x, double y, double s)
        {
            c.Save();
            c.Translate(x, y);
            double m = s / 2, r = m * .9;
            c.LineCap = LineCap.Butt;
            Dot(c, m, m, m * .98, Dark);
            Dot(c, m, m, m * .95, Brass);
            c.NewPath(); c.Arc(m, m, m * .925, Math.PI * .75, Math.PI * 1.75); c.LineWidth = m * .035; c.SetSourceRGBA(1, .93, .78, .35); c.Stroke();
            c.NewPath(); c.Arc(m, m, m * .925, -Math.PI * .25, Math.PI * .75); c.LineWidth = m * .035; c.SetSourceRGBA(0, 0, 0, .4); c.Stroke();
            if (d == Dial.Horizon) { c.Operator = Operator.Clear; c.NewPath(); c.Arc(m, m, r * .97, 0, Math.PI * 2); c.Fill(); c.Operator = Operator.Over; }
            else Dot(c, m, m, r * .97, Face);
            double big = m * .032, thin = m * .02, font = m * .22;
            switch (d)
            {
                case Dial.Airspeed:
                    for (int v = 0; v <= MostSpeed; v++) Tick(c, m, r * (v % 2 == 0 ? .76 : .84), r * .92, AtSpeed(v), v % 2 == 0 ? big : thin, v % 2 == 0 ? Ink : Faint);
                    for (int v = 0; v <= MostSpeed; v += 4) { var p = On(m, r * .6, AtSpeed(v)); Words(c, v.ToString(), p.X, p.Y, font, Ink); }
                    break;
                case Dial.Altimeter:
                    for (int v = 0; v <= MostHeight; v += 10) Tick(c, m, r * (v % 50 == 0 ? .76 : .84), r * .92, AtHeight(v), v % 50 == 0 ? big : thin, v % 50 == 0 ? Ink : Faint);
                    for (int v = 0; v <= MostHeight; v += 50) { var p = On(m, r * (v is 50 or 150 ? .54 : .6), AtHeight(v)); Words(c, v.ToString(), p.X, p.Y, font * .92, Ink); }
                    break;
                case Dial.Climb:
                    for (int v = -6; v <= 6; v++) Tick(c, m, r * (v % 2 == 0 ? .76 : .84), r * .92, AtClimb(v / 2.0), v % 2 == 0 ? big : thin, v % 2 == 0 ? Ink : Faint);
                    foreach (int v in new[] { -2, 0, 2 }) { var p = On(m, r * .58, AtClimb(v)); Words(c, Math.Abs(v).ToString(), p.X, p.Y, font, Ink); }
                    break;
                case Dial.Turn:
                    foreach (int v in new[] { -20, -10, 0, 10, 20 }) Tick(c, m, r * .76, r * .92, AtTurn(v), big, v == 0 ? Ink : Faint);
                    // The tube the ball runs in.
                    c.NewPath(); c.Rectangle(m - r * .46, m + r * .28, r * .92, r * .26); Set(c, new[] { .22, .17, .12, 1 }); c.Fill();
                    foreach (int k in new[] { -1, 1 }) Line(c, m + k * r * .15, m + r * .28, m + k * r * .15, m + r * .54, thin, Ink);
                    break;
                case Dial.Heading:
                    c.NewPath(); c.MoveTo(m - r * .1, m - r * .97); c.LineTo(m + r * .1, m - r * .97); c.LineTo(m, m - r * .78); c.ClosePath(); Set(c, Ship); c.Fill();
                    break;
            }
            c.Restore();
        }

        /// <summary>The letters and marks under the heading dial's pointer. They turn, the pointer does not.</summary>
        public static void Rose(Context c, double s)
        {
            double m = s / 2, r = m * .9;
            for (int a = 0; a < 360; a += 15) if (a % 90 != 0) Tick(c, m, r * (a % 45 == 0 ? .62 : .68), r * .76, a, m * (a % 45 == 0 ? .032 : .02), a % 45 == 0 ? Ink : Faint);
            foreach (var (letter, a) in new[] { ("N", 0), ("E", 90), ("S", 180), ("W", 270) })
            {
                c.Save(); c.Translate(m, m); c.Rotate(a * GameMath.DEG2RAD); Words(c, letter, 0, -r * .63, m * .3, letter == "N" ? Ship : Ink, true); c.Restore();
            }
        }

        /// <summary>Sky over ground with marks for every ten degrees, twice as high as the dial so that it can slide.</summary>
        public static void Card(Context c, double w, double h, double s = 0)
        {
            if (s == 0) s = w;
            Set(c, Sky); c.Rectangle(0, 0, w, h / 2); c.Fill();
            Set(c, Earth); c.Rectangle(0, h / 2, w, h / 2); c.Fill();
            Line(c, 0, h / 2, w, h / 2, s * .018, Ink);
            foreach (int a in new[] { -20, -10, 10, 20 }) { double y = h / 2 - PerDegree(s) * a, half = s * (a % 20 == 0 ? .14 : .1); Line(c, w / 2 - half, y, w / 2 + half, y, s * .012, Faint); }
        }
        public static double PerDegree(double s) => s * .45 / MostPitch * .8;

        /// <summary>The rim of the horizon with a hole for the card, square outside so that it hides the card's corners.</summary>
        public static void Window(Context c, double s) => Plate(c, Dial.Horizon, 0, 0, s);

        /// <summary>The ship as seen from behind, on the horizon.</summary>
        public static void Self(Context c, double s)
        {
            double m = s / 2;
            foreach (var (col, w) in new[] { (Dark, .07), (Ship, .042) })
            {
                Line(c, m - s * .26, m, m - s * .09, m, s * w, col); Line(c, m + s * .09, m, m + s * .26, m, s * w, col);
                Dot(c, m, m, s * w * .75, col);
            }
        }

        public static void Needle(Context c, double s)
        {
            double m = s / 2, r = m * .9;
            foreach (var (grow, col) in new[] { (m * .025, Dark), (0.0, Ink) })
            {
                c.NewPath(); c.MoveTo(m - m * .045 - grow, m + r * .16 + grow); c.LineTo(m - m * .02 - grow, m - r * .8); c.LineTo(m, m - r * .88 - grow); c.LineTo(m + m * .02 + grow, m - r * .8); c.LineTo(m + m * .045 + grow, m + r * .16 + grow);
                c.ClosePath(); Set(c, col); c.Fill();
            }
            Dot(c, m, m, m * .1, Brass); Dot(c, m, m, m * .05, Face);
        }

        /// <summary>A small mark on the rim where the clockwork keeps the needle.</summary>
        public static void Bug(Context c, double s)
        {
            double m = s / 2, r = m * .9;
            c.NewPath(); c.MoveTo(m - r * .1, m - r * 1.02); c.LineTo(m + r * .1, m - r * 1.02); c.LineTo(m, m - r * .82); c.ClosePath(); Set(c, Held); c.FillPreserve(); Set(c, Dark); c.LineWidth = m * .02; c.Stroke();
        }
        /// <summary>Beacon homing diamond marker on the heading dial rim. Turn until it sits at the top.</summary>
        public static void BeaconMarker(Context c, double s)
        {
            double m = s / 2, r = m * .9;
            c.NewPath();
            c.MoveTo(m, m - r * 1.02);
            c.LineTo(m + r * .11, m - r * .86);
            c.LineTo(m, m - r * .72);
            c.LineTo(m - r * .11, m - r * .86);
            c.ClosePath();
            Set(c, BeaconCol); c.FillPreserve(); Set(c, Dark); c.LineWidth = m * .025; c.Stroke();
        }
        /// <summary>VOR selected course pointer (outer top arrow, bottom tail, and lateral deviation dots).</summary>
        public static void VorCourse(Context c, double s)
        {
            double m = s / 2, r = m * .9;
            Line(c, m, m - r * .76, m, m - r * .46, m * .035, BeaconCol);
            Line(c, m, m + r * .46, m, m + r * .76, m * .035, BeaconCol);
            c.NewPath(); c.MoveTo(m, m - r * .88); c.LineTo(m + r * .11, m - r * .68); c.LineTo(m - r * .11, m - r * .68); c.ClosePath();
            Set(c, BeaconCol); c.FillPreserve(); Set(c, Dark); c.LineWidth = m * .02; c.Stroke();
            foreach (int k in new[] { -2, -1, 1, 2 }) Dot(c, m + k * r * .17, m, m * .03, Faint);
        }
        /// <summary>VOR Course Deviation Indicator (CDI) center bar; shifted perpendicular to course by GaugeBoard.</summary>
        public static void VorCdiBar(Context c, double s)
        {
            double m = s / 2, r = m * .9;
            Line(c, m, m - r * .44, m, m + r * .44, m * .06, Dark);
            Line(c, m, m - r * .44, m, m + r * .44, m * .04, BeaconCol);
        }
        /// <summary>VOR TO (up triangle) / FROM (down triangle) flag beside center.</summary>
        public static void VorToFrom(Context c, double s, bool to)
        {
            double m = s / 2, r = m * .9, dir = to ? -1 : 1;
            double cy = m + dir * r * .24;
            c.NewPath();
            c.MoveTo(m + r * .22, cy + dir * r * .11);
            c.LineTo(m + r * .31, cy - dir * r * .07);
            c.LineTo(m + r * .13, cy - dir * r * .07);
            c.ClosePath();
            Set(c, BeaconCol); c.FillPreserve(); Set(c, Dark); c.LineWidth = m * .02; c.Stroke();
        }
        public static void Pointer(Context c, double s, double[] col)
        {
            c.NewPath(); c.MoveTo(s * .1, 0); c.LineTo(s * .9, 0); c.LineTo(s * .5, s * .95); c.ClosePath(); Set(c, col); c.FillPreserve(); Set(c, Dark); c.LineWidth = s * .1; c.Stroke();
        }
        /// <summary>Points up; the board turns it to where the wind blows.</summary>
        public static void WindArrow(Context c, double s)
        {
            double m = s / 2;
            foreach (var (w, col) in new[] { (.16, Dark), (.09, Ink) })
            {
                Line(c, m, s * .88, m, s * .3, s * w, col);
                c.NewPath(); c.MoveTo(m, s * (.12 - w * .3)); c.LineTo(m + s * (.17 + w * .4), s * (.36 + w * .2)); c.LineTo(m - s * (.17 + w * .4), s * (.36 + w * .2)); c.ClosePath(); Set(c, col); c.Fill();
            }
        }
        /// <summary>The hull from above, bow up, for the wind to blow against.</summary>
        public static void Hull(Context c, double s)
        {
            Dot(c, s / 2, s / 2, s * .49, Dark); Dot(c, s / 2, s / 2, s * .46, Face);
            c.NewPath(); c.MoveTo(s * .5, s * .2); c.CurveTo(s * .64, s * .38, s * .62, s * .6, s * .59, s * .78); c.LineTo(s * .41, s * .78); c.CurveTo(s * .38, s * .6, s * .36, s * .38, s * .5, s * .2); c.ClosePath(); Set(c, new[] { .62, .47, .27, .55 }); c.Fill();
        }

        public static LoadedTexture Texture(ICoreClientAPI capi, double w, double h, Action<Context, double, double> draw)
        {
            int pw = (int)Math.Ceiling(GuiElement.scaled(w)), ph = (int)Math.Ceiling(GuiElement.scaled(h));
            using var surface = new ImageSurface(Format.Argb32, Math.Max(1, pw), Math.Max(1, ph));
            using var c = new Context(surface) { Antialias = Antialias.Best };
            draw(c, pw, ph);
            var t = new LoadedTexture(capi);
            capi.Gui.LoadOrUpdateCairoTexture(surface, true, ref t);
            return t;
        }

        // ------------------------------------------------------------ pictures for the handbook and the helm window

        static void Turned(Context c, double s, double deg, Action<Context, double> what) { c.Save(); c.Translate(s / 2, s / 2); c.Rotate(deg * GameMath.DEG2RAD); c.Translate(-s / 2, -s / 2); what(c, s); c.Restore(); }

        /// <summary>A whole dial with its needle somewhere, as a picture.</summary>
        public static void Picture(Context c, Dial d, double x, double y, double s)
        {
            c.Save();
            c.PushGroup();
            c.Translate(x, y);
            if (d == Dial.Horizon)
            {
                c.Save(); c.NewPath(); c.Arc(s / 2, s / 2, s * .44, 0, Math.PI * 2); c.Clip();
                c.Translate(s / 2, s / 2); c.Rotate(-8 * GameMath.DEG2RAD); c.Translate(-s / 2, -s + PerDegree(s) * 5); Card(c, s, s * 2); c.Restore();
                c.PushGroup(); Plate(c, d, 0, 0, s); c.PopGroupToSource(); c.Paint();
                Self(c, s);
            }
            else
            {
                Plate(c, d, 0, 0, s);
                if (d == Dial.Heading) { Turned(c, s, -40, Rose); Turned(c, s, 25, Bug); }
                else
                {
                    if (d == Dial.Turn) Dot(c, s / 2 + s * .03, s / 2 + s * .185, s * .05, Ink);
                    if (d is Dial.Altimeter or Dial.Airspeed) Turned(c, s, d == Dial.Altimeter ? AtHeight(64) : AtSpeed(7), Bug);
                    Turned(c, s, d switch { Dial.Airspeed => AtSpeed(6.6), Dial.Altimeter => AtHeight(60), Dial.Turn => AtTurn(7), _ => AtClimb(.8) }, Needle);
                }
            }
            c.PopGroupToSource(); c.Paint();
            c.Restore();
        }

        public static void RegisterIcons(ICoreClientAPI capi)
        {
            foreach (Dial d in Enum.GetValues(typeof(Dial))) capi.Gui.Icons.CustomIcons["horizonshulls-" + d.ToString().ToLowerInvariant()] = (c, x, y, w, h, _) => Picture(c, d, x, y, w);
        }

        static void Stroke(Context c, double[] col, double w) { Set(c, col); c.LineWidth = w; c.LineCap = LineCap.Round; c.LineJoin = LineJoin.Round; c.Stroke(); }
        static void Chevron(Context c, double x, double y, double w, double up, double[] col) { c.NewPath(); c.MoveTo(x + w * .28, y + up * w * .11); c.LineTo(x + w * .5, y - up * w * .11); c.LineTo(x + w * .72, y + up * w * .11); Stroke(c, col, w * .08); }
        public static void UpIcon(Context c, int x, int y, float w, float h, double[] col) { Chevron(c, x, y + h * .36, w, 1, col); Chevron(c, x, y + h * .62, w, 1, col); }
        public static void DownIcon(Context c, int x, int y, float w, float h, double[] col) { Chevron(c, x, y + h * .38, w, -1, col); Chevron(c, x, y + h * .64, w, -1, col); }
        public static void LevelIcon(Context c, int x, int y, float w, float h, double[] col) { foreach (double k in new[] { .4, .6 }) { c.NewPath(); c.MoveTo(x + w * .24, y + h * k); c.LineTo(x + w * .76, y + h * k); Stroke(c, col, w * .08); } }
        public static void HeightIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            c.NewPath(); c.MoveTo(x + w * .15, y + h * .5); c.LineTo(x + w * .85, y + h * .5); Stroke(c, col, w * .07);
            foreach (int k in new[] { -1, 1 }) { c.NewPath(); c.MoveTo(x + w * .5, y + h * (.5 + k * .4)); c.LineTo(x + w * .5, y + h * (.5 + k * .14)); c.MoveTo(x + w * .38, y + h * (.5 + k * .27)); c.LineTo(x + w * .5, y + h * (.5 + k * .14)); c.LineTo(x + w * .62, y + h * (.5 + k * .27)); Stroke(c, col, w * .06); }
        }
        /// <summary>From a hill up to an arrow head: above the ground.</summary>
        public static void GroundIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            c.NewPath(); c.MoveTo(x + w * .12, y + h * .84); c.LineTo(x + w * .34, y + h * .84); c.LineTo(x + w * .5, y + h * .66); c.LineTo(x + w * .66, y + h * .84); c.LineTo(x + w * .88, y + h * .84); Stroke(c, col, w * .07);
            c.NewPath(); c.MoveTo(x + w * .5, y + h * .54); c.LineTo(x + w * .5, y + h * .16); c.MoveTo(x + w * .37, y + h * .3); c.LineTo(x + w * .5, y + h * .16); c.LineTo(x + w * .63, y + h * .3); Stroke(c, col, w * .07);
        }
        public static void HeadingIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            c.NewPath(); c.Arc(x + w / 2, y + h / 2, w * .4, 0, Math.PI * 2); Stroke(c, col, w * .06);
            c.NewPath(); c.MoveTo(x + w * .5, y + h * .2); c.LineTo(x + w * .62, y + h * .62); c.LineTo(x + w * .5, y + h * .54); c.LineTo(x + w * .38, y + h * .62); c.ClosePath(); Set(c, col); c.Fill();
        }
        public static void SpeedIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            c.NewPath(); c.Arc(x + w / 2, y + h * .6, w * .4, Math.PI, Math.PI * 2); Stroke(c, col, w * .06);
            c.NewPath(); c.MoveTo(x + w * .5, y + h * .6); c.LineTo(x + w * .72, y + h * .36); Stroke(c, col, w * .07); Dot(c, x + w * .5, y + h * .6, w * .07, col);
        }
        public static void PlaceIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            c.NewPath(); c.Arc(x + w / 2, y + h / 2, w * .22, 0, Math.PI * 2); Stroke(c, col, w * .06); Dot(c, x + w / 2, y + h / 2, w * .06, col);
            for (int i = 0; i < 4; i++) { double a = i * Math.PI / 2; c.NewPath(); c.MoveTo(x + w * (.5 + .22 * Math.Cos(a)), y + h * (.5 + .22 * Math.Sin(a))); c.LineTo(x + w * (.5 + .42 * Math.Cos(a)), y + h * (.5 + .42 * Math.Sin(a))); Stroke(c, col, w * .06); }
        }
        public static void WheelIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            c.NewPath(); c.Arc(x + w / 2, y + h / 2, w * .26, 0, Math.PI * 2); Stroke(c, col, w * .06);
            for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; c.NewPath(); c.MoveTo(x + w / 2, y + h / 2); c.LineTo(x + w * (.5 + .42 * Math.Cos(a)), y + h * (.5 + .42 * Math.Sin(a))); Stroke(c, col, w * .045); }
        }
        public static void GaugesIcon(Context c, int x, int y, float w, float h, double[] col)
        {
            for (int i = 0; i < 6; i++) { double px = x + w * (.22 + .28 * (i % 3)), py = y + h * (.36 + .28 * (i / 3)); c.NewPath(); c.Arc(px, py, w * .105, 0, Math.PI * 2); Stroke(c, col, w * .045); c.NewPath(); c.MoveTo(px, py); c.LineTo(px + w * .04, py - w * .06); Stroke(c, col, w * .035); }
        }
    }
}
