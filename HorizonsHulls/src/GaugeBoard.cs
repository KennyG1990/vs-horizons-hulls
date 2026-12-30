using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// The gauges on screen. The dials are drawn once; every frame only turns the needles and sets the figures, from where this player's own game sees the ship.
    /// Steam, heat, wind and holds are the server's news.
    /// </summary>
    public sealed class GaugeBoard : HudElement
    {
        const double Size = 88, Gap = 6, Pad = 9, Head = 15, Row = 17;
        readonly HelmClient helm;
        readonly Dictionary<string, LoadedTexture> art = new();
        readonly Dictionary<(string Text, double Size), LoadedTexture> words = new();
        readonly Stopwatch watch = new();
        bool wanted, small, agl, drag, moved;
        double scale, dragX, dragY, ground;
        HelmStatus news;
        float sinceNews;

        // What the needles show, following the ship within a tenth of a second.
        public double Airspeed { get; private set; }
        public double Ground { get; private set; }
        public double Pitch { get; private set; }
        public double Heel { get; private set; }
        /// <summary>Above the sea.</summary>
        public double Altitude { get; private set; }
        /// <summary>Above the ground or water below.</summary>
        public double Above { get; private set; }
        /// <summary>The one of both on the needle.</summary>
        public double OnTheDial => agl ? Above : Altitude;
        public double Turning { get; private set; }
        public double Slip { get; private set; }
        public double Course { get; private set; }
        public double Climbing { get; private set; }
        /// <summary>What drawing it costs, in milliseconds a frame.</summary>
        public double Cost { get; private set; }
        /// <summary>The longest it took in one frame while painting the dials, once, when they appeared.</summary>
        public double Painting { get; private set; }
        bool painted;
        bool settled;

        public GaugeBoard(ICoreClientAPI capi, HelmClient helm) : base(capi) => this.helm = helm;
        public override bool Focusable => false;
        public override bool ShouldReceiveKeyboardEvents() => false;
        public override bool ShouldReceiveMouseEvents() => IsOpened() && !capi.Input.MouseGrabbed;

        public void Want(bool on)
        {
            bool s = helm.Settings.Gauges == 1, a = helm.Settings.AboveGround;
            if (on && (!IsOpened() || s != small || a != agl)) { (small, agl) = (s, a); Build(); if (!IsOpened()) { settled = false; TryOpen(false); } }
            else if (!on && IsOpened()) TryClose();
        }

        static readonly Dial[] all = { Dial.Airspeed, Dial.Horizon, Dial.Altimeter, Dial.Turn, Dial.Heading, Dial.Climb }, two = { Dial.Airspeed, Dial.Altimeter };
        Dial[] Shown => small ? two : all;
        int Columns => small ? 2 : 3;
        double Wide => Columns * Size + (Columns - 1) * Gap;
        double DialsHigh => Math.Ceiling(Shown.Length / (double)Columns) * (Head + Size + 4);
        string[] Wanted => small ? Array.Empty<string>() : !helm.Status.CanFly ? (helm.Status.CanDive ? new[] { "rudder", "steam", "ballast", "air" } : new[] { "rudder", "steam" }) : helm.Status.IsHelicopter ? new[] { "rpm", "torque", "rotors", "lift", "density" } : !helm.Status.HasBalloon ? (helm.Status.MostRotors > 0 ? new[] { "rudder", "steam", "rotors", "lift", "density" } : new[] { "rudder", "steam", "lift", "density" }) : helm.Status.MostRotors > 0 ? new[] { "rudder", "steam", "heat", "rotors", "lift", "outside", "density" } : new[] { "rudder", "steam", "heat", "lift", "outside", "density" };
        /// <summary>The bars it was laid out with. The game may draw it anew at any time, for another interface size, and by then the ship may be another one.</summary>
        string[] Rows = Array.Empty<string>(); int rows => Rows.Length;
        const double WindSize = 58;
        /// <summary>How much of the screen it takes from the right, so that the line of keys can stay clear of it.</summary>
        internal double Takes => helm.Settings.X == null ? Wide + 2 * Pad + 10 : 0;
        double High => DialsHigh + (rows == 0 ? 0 : Math.Max(rows * Row, WindSize + 14) + 4) + 16;
        (double X, double Y) Spot(int i) => (i % Columns * (Size + Gap), i / Columns * (Head + Size + 4) + Head);
        static string Key(Dial d) => d.ToString().ToLowerInvariant();

        /// <summary>Where the row of tools in the middle of the screen would cover it, it sits above that row and the health bar.</summary>
        double Lifted()
        {
            const double tools = 855, above = 94;
            double w = capi.Render.FrameWidth / RuntimeEnv.GUIScale, h = capi.Render.FrameHeight / RuntimeEnv.GUIScale;
            return (w - tools) / 2 > Wide + 2 * Pad + 12 ? 10 : GameMath.Clamp(h - High - 2 * Pad - 2, 2, above);
        }
        double lifted;

        void Build()
        {
            if (scale != RuntimeEnv.GUIScale) Forget();
            scale = RuntimeEnv.GUIScale;
            Rows = Wanted;
            lifted = Lifted();
            var set = helm.Settings;
            var box = set.X is { } px && set.Y is { } py ? ElementBounds.Fixed(px, py, Wide + 2 * Pad, High + 2 * Pad)
                : ElementBounds.Fixed(EnumDialogArea.RightBottom, -10, -lifted, Wide + 2 * Pad, High + 2 * Pad);
            var back = ElementBounds.Fixed(0, 0, Wide + 2 * Pad, High + 2 * Pad);
            var inside = ElementBounds.Fixed(Pad, Pad, Wide, High);
            SingleComposer?.Dispose();
            var c = capi.Gui.CreateCompo("horizonshulls-gauges", box).AddShadedDialogBG(back, false, 3).AddStaticCustomDraw(inside, Still).AddCustomRender(inside.FlatCopy(), Moving);
            void Tip(string key, double x, double y, double w, double h) => c.AddHoverText("<strong>" + HelmClient.L("dial-" + key) + "</strong>\n" + HelmClient.L("dial-" + key + "-desc"), CairoFont.WhiteDetailText(), 260, ElementBounds.Fixed(Pad + x, Pad + y, w, h));
            for (int i = 0; i < Shown.Length; i++) { var (x, y) = Spot(i); Tip(Key(Shown[i]), x, y - Head, Size, Size + Head); }
            for (int i = 0; i < rows; i++) Tip(Rows[i], 0, DialsHigh + i * Row, Wide - WindSize - 10, Row);
            if (rows > 0) Tip("wind", Wide - WindSize, DialsHigh, WindSize, WindSize + 12);
            Tip("lamps", 0, High - 15, Wide, 15);
            SingleComposer = c.Compose();
        }

        // ------------------------------------------------------------ drawn once

        double BarLeft => 46;
        double BarWide => Wide - WindSize - 10 - BarLeft - 66;

        void Still(Context c, ImageSurface surface, ElementBounds b)
        {
            c.Save();
            c.Translate(b.drawX, b.drawY);
            c.Scale(scale, scale);
            c.Antialias = Antialias.Best;
            void Write(string s, double x, double y, double size, double[] col, double align, bool bold = false)
            {
                c.SelectFontFace(GuiStyle.StandardFontName, FontSlant.Normal, bold ? FontWeight.Bold : FontWeight.Normal); c.SetFontSize(size); var e = c.TextExtents(s);
                c.SetSourceRGBA(col[0], col[1], col[2], col[3]); c.MoveTo(x - e.XAdvance * align, y); c.ShowText(s);
            }
            for (int i = 0; i < Shown.Length; i++)
            {
                var (x, y) = Spot(i);
                Write(HelmClient.L("dial-" + Key(Shown[i])) + (Shown[i] == Dial.Altimeter ? " " + HelmClient.L(agl ? "unit-agl" : "unit-msl") : ""), x + Size / 2, y - 4, 11.5, GuiStyle.DialogDefaultTextColor, .5);
                if (Shown[i] != Dial.Horizon) GaugeArt.Plate(c, Shown[i], x, y, Size);
            }
            for (int i = 0; i < rows; i++)
            {
                double y = DialsHigh + i * Row;
                Write(HelmClient.L("dial-" + Rows[i]), 0, y + 11, 11.5, GuiStyle.DialogDefaultTextColor, 0);
                c.SetSourceRGBA(0, 0, 0, .55); c.Rectangle(BarLeft, y + 3, BarWide, 9); c.Fill();
                c.SetSourceRGBA(1, .93, .78, .18); c.Rectangle(BarLeft + .5, y + 3.5, BarWide - 1, 8); c.LineWidth = 1; c.Stroke();
                double[] marks = Rows[i] is "outside" or "density" ? new[] { .5 } : Rows[i] == "rudder" ? new[] { 0, 1 / 7.0, 2 / 7.0, 3 / 7.0, .5, 4 / 7.0, 5 / 7.0, 6 / 7.0, 1 } : Rows[i] == "steam" ? new[] { 0, 1 / 3.0, 2 / 3.0, 1 } : Array.Empty<double>();
                foreach (double k in marks)
                {
                    bool main = Rows[i] == "steam" ? k == 1 / 3.0 : k == .5;
                    c.SetSourceRGBA(.93, .86, .72, main ? .9 : .35); c.Rectangle(BarLeft + k * (BarWide - 1), y + (main ? 2 : 5), 1, main ? 11 : 5); c.Fill();
                }
            }
            if (rows > 0) { c.Save(); c.Translate(Wide - WindSize, DialsHigh); GaugeArt.Hull(c, WindSize); c.Restore(); }
            double at = 0, step = Wide / 4;
            foreach (var h in lamps) { Write(HelmClient.L(small ? "lamp-short-" + h.ToString().ToLowerInvariant() : "lamp-" + h.ToString().ToLowerInvariant()), at + 13, High - 3, 11, GuiStyle.DialogDefaultTextColor, 0); at += step; }
            c.Restore();
        }
        static readonly Holds[] lamps = { Holds.Height, Holds.Heading, Holds.Speed, Holds.Place };

        // ------------------------------------------------------------ every frame

        void Read(float dt)
        {
            var body = helm.Body; var s = helm.Status;
            if (body == null) return;
            var bow = BlockFacing.FromCode(s.Bow ?? "east") ?? BlockFacing.EAST;
            var f = body.DirectionToWorld(new Vec3d(bow.Normali.X, 0, bow.Normali.Z)); var side = body.DirectionToWorld(new Vec3d(-bow.Normali.Z, 0, bow.Normali.X));      // to starboard
            var v = body.LinearVelocity; double ax = v.X - s.WindX, az = v.Z - s.WindZ, ahead = ax * f.X + v.Y * f.Y + az * f.Z, across = ax * side.X + v.Y * side.Y + az * side.Z;
            double k = settled ? 1 - Math.Exp(-dt / .1) : 1;
            double To(double was, double now) => was + (now - was) * k;
            Airspeed = To(Airspeed, ahead);
            Ground = To(Ground, Math.Sqrt(v.X * v.X + v.Z * v.Z));
            Pitch = To(Pitch, Math.Asin(GameMath.Clamp(f.Y, -1, 1)) * GameMath.RAD2DEG);
            Heel = To(Heel, Math.Asin(GameMath.Clamp(-side.Y, -1, 1)) * GameMath.RAD2DEG);                         // to starboard
            double up = s.KeelAt(body) - capi.World.SeaLevel;
            if (!ReferenceEquals(s, news)) { news = s; ground = up - s.Height; }                                      // the server finds the ground, the needle follows the ship
            Altitude = To(Altitude, up);
            Above = To(Above, Math.Max(0, up - ground));
            Turning = To(Turning, body.AngularVelocity.Y * GameMath.RAD2DEG);                                         // to port
            Slip = To(Slip, Math.Sqrt(ax * ax + az * az) < .4 ? 0 : Math.Atan2(across, Math.Max(.4, Math.Abs(ahead))) * GameMath.RAD2DEG);
            Climbing = To(Climbing, v.Y);
            Course = GameMath.Mod(Math.Atan2(f.X, -f.Z) * GameMath.RAD2DEG, 360);
            settled = true;
        }

        /// <summary>Painting everything at once would make the picture stutter. So what does not get done in a few milliseconds appears one frame later.</summary>
        bool Late => painted && watch.Elapsed.TotalMilliseconds > 5;
        LoadedTexture Art(string key, double w, double h, Action<Context, double, double> draw)
        {
            if (art.TryGetValue(key, out var t)) return t;
            if (Late) return null;
            painted = true;
            return art[key] = GaugeArt.Texture(capi, w, h, draw);
        }
        float left, top;
        void Put(LoadedTexture t, double x, double y, double w, double h, float z, double turn = 0, Vec4f tint = null)
        {
            if (t == null) return;
            float pw = (float)(w * scale), ph = (float)(h * scale), px = left + (float)(x * scale), py = top + (float)(y * scale);
            if (turn == 0) { capi.Render.Render2DTexturePremultipliedAlpha(t.TextureId, px, py, pw, ph, z, tint); return; }
            capi.Render.GlPushMatrix();
            capi.Render.GlTranslate(px + pw / 2, py + ph / 2, 0f);
            capi.Render.GlRotate((float)turn, 0, 0, 1);
            capi.Render.Render2DTexturePremultipliedAlpha(t.TextureId, -pw / 2, -ph / 2, pw, ph, z, tint);
            capi.Render.GlPopMatrix();
        }

        /// <summary>A few words at exactly the size they are shown in, so that the smallest stay legible too. The same figures come back again and again, so they are kept.</summary>
        LoadedTexture Words(string s, double size, bool bold)
        {
            if (words.TryGetValue((s, size), out var t)) return t;
            if (Late) return null;
            painted = true;
            if (words.Count > 600) { foreach (var w in words.Values) w.Dispose(); words.Clear(); }
            double px = size * scale, edge = Math.Ceiling(scale), wide;
            void Font(Context c) { c.SelectFontFace(GuiStyle.StandardFontName, FontSlant.Normal, bold ? FontWeight.Bold : FontWeight.Normal); c.SetFontSize(px); }
            using (var probe = new ImageSurface(Format.Argb32, 1, 1)) using (var pc = new Context(probe)) { Font(pc); wide = pc.TextExtents(s).XAdvance; }
            return words[(s, size)] = GaugeArt.Texture(capi, (wide + 2 * edge) / scale, size * 1.35, (c, w, h) =>
            {
                Font(c); c.MoveTo(edge, Math.Round(px));
                c.TextPath(s); c.SetSourceRGBA(0, 0, 0, .7); c.LineWidth = 1.6 * scale; c.LineJoin = LineJoin.Round; c.StrokePreserve(); c.SetSourceRGBA(.93, .86, .72, 1); c.Fill();
            });
        }
        void Say(string s, double x, double y, bool big, double align, double shrink = 1)
        {
            var t = Words(s, (big ? 14 : 11) * shrink, big);
            if (t == null) return;
            double edge = Math.Ceiling(scale);
            capi.Render.Render2DTexturePremultipliedAlpha(t.TextureId, (float)Math.Round(left + x * scale - (t.Width - 2 * edge) * align - edge), (float)Math.Round(top + y * scale), t.Width, t.Height, 56);
        }
        static string N(double v, string f) { string s = v.ToString(f, GlobalConstants.DefaultCultureInfo); return s.Trim('0', '.', '-', '+') == "" ? s.TrimStart('-', '+') : s; }

        string shipUnits, msl, aglName, points, per, degrees, tons, perMinute; string[] winds;
        void Units()
        {
            (shipUnits, msl, aglName, per, degrees, tons) = (HelmClient.L("unit-ground"), HelmClient.L("unit-msl"), HelmClient.L("unit-agl"), HelmClient.L("unit-speed"), "°", " t");
            perMinute = HelmClient.L("unit-per-minute");
            points = HelmClient.L("compass-points"); winds = points.Split(' ');
        }

        void Moving(float dt, ElementBounds b)
        {
            watch.Restart();
            var s = helm.Status;
            if (scale != RuntimeEnv.GUIScale) { capi.Event.EnqueueMainThreadTask(Build, "horizonshulls-gauges"); return; }
            if (!Rows.SequenceEqual(Wanted) || lifted != Lifted()) { capi.Event.EnqueueMainThreadTask(Build, "horizonshulls-gauges"); return; }
            if (winds == null) Units();
            Read(dt);
            left = (float)(int)b.renderX; top = (float)(int)b.renderY;
            var needle = Art("needle", Size, Size, (c, w, _) => GaugeArt.Needle(c, w)); var bug = Art("bug", Size, Size, (c, w, _) => GaugeArt.Bug(c, w));
            bool holdsHeight = (s.On & Holds.Height) != 0 && !float.IsNaN(s.HeldHeight);
            for (int i = 0; i < Shown.Length; i++)
            {
                var (x, y) = Spot(i); double mid = x + Size / 2, low = y + Size * .66;
                switch (Shown[i])
                {
                    case Dial.Airspeed:
                        if ((s.On & Holds.Speed) != 0) Put(bug, x, y, Size, Size, 53, GaugeArt.AtSpeed(s.HeldSpeed));
                        Say(N(Airspeed, "0.0"), mid, low - 7, true, .5); Say(shipUnits + " " + N(Ground, "0.0"), mid, low + 8, false, .5, .84);
                        Put(needle, x, y, Size, Size, 54, GaugeArt.AtSpeed(Airspeed));
                        break;
                    case Dial.Horizon:
                        Card(x, y);
                        Say(N(Pitch, "+0;-0;0") + degrees, mid, low + 6, true, .5);
                        break;
                    case Dial.Altimeter:
                        if (holdsHeight) Put(bug, x, y, Size, Size, 53, GaugeArt.AtHeight(s.HeldHeight - capi.World.SeaLevel - (agl ? Altitude - Above : 0)));
                        string over = s.Height >= 199 ? "200+" : N(Above, Above < 10 ? "0.0" : "0"), sea = N(Altitude, "0");
                        Say(agl ? over : sea, mid, low - 7, true, .5); Say(agl ? msl + " " + sea : aglName + " " + over, mid, low + 8, false, .5, .84);
                        Put(needle, x, y, Size, Size, 54, GaugeArt.AtHeight(OnTheDial));
                        break;
                    case Dial.Turn:
                        Put(Art("ball", 10, 10, (c, w, _) => GaugeArt.Dot(c, w / 2, w / 2, w * .46, GaugeArt.Ink)), mid - 5 + GameMath.Clamp(Slip / 20, -1, 1) * Size * .15, y + Size * .685 - 5, 10, 10, 53);
                        Put(needle, x, y, Size, Size, 54, GaugeArt.AtTurn(Turning) == 0 ? .001 : GaugeArt.AtTurn(Turning));
                        Say(N(Math.Abs(Turning), "0") + degrees + "/s", mid, y + Size * .755, false, .5);
                        break;
                    case Dial.Heading:
                        Put(Art("rose", Size, Size, (c, w, _) => GaugeArt.Rose(c, w)), x, y, Size, Size, 53, -Course);
                        if ((s.On & Holds.Heading) != 0 && !float.IsNaN(s.HeldHeading)) Put(bug, x, y, Size, Size, 54, s.HeldHeading - Course);
                        if (s.HasReceiver && s.NavState == (int)BeaconSignalState.Locked)
                        {
                            if (!s.NavVorMode && !float.IsNaN(s.NavBearing))
                            {
                                Put(Art("navbug", Size, Size, (c, w, _) => GaugeArt.BeaconMarker(c, w)), x, y, Size, Size, 55, s.NavBearing - Course);
                                Say(N(s.NavDistance, "0") + "b", mid, y + Size * .68, false, .5, .82);
                            }
                            else if (s.NavVorMode)
                            {
                                double rel = s.NavCourse - Course;
                                double rad = rel * GameMath.DEG2RAD;
                                double shift = GameMath.Clamp(s.NavCdi, -1, 1) * Size * .16;
                                Put(Art("vorcourse", Size, Size, (c, w, _) => GaugeArt.VorCourse(c, w)), x, y, Size, Size, 54, rel);
                                Put(Art("vorcdi", Size, Size, (c, w, _) => GaugeArt.VorCdiBar(c, w)), x + shift * Math.Cos(rad), y + shift * Math.Sin(rad), Size, Size, 55, rel);
                                if (s.NavToFrom != 0)
                                    Put(Art(s.NavToFrom > 0 ? "vorto" : "vorfrom", Size, Size, (c, w, _) => GaugeArt.VorToFrom(c, w, s.NavToFrom > 0)), x, y, Size, Size, 55, rel);
                                Say(N(s.NavDistance, "0") + "b", mid, y + Size * .68, false, .5, .80);
                            }
                        }
                        else if (s.HasReceiver && s.NavState >= (int)BeaconSignalState.Unpowered)
                        {
                            string tagKey = s.NavState switch
                            {
                                (int)BeaconSignalState.Unpowered => "nav-tag-unpowered",
                                (int)BeaconSignalState.OutOfRange => "nav-tag-range",
                                (int)BeaconSignalState.Private => "nav-tag-private",
                                _ => "nav-tag-removed"
                            };
                            Say(HelmClient.L(tagKey), mid, y + Size * .68, false, .5, .78);
                        }
                        Say(N(Math.Round(Course) % 360, "0") + degrees, mid, y + Size / 2 - 9, true, .5);
                        break;
                    case Dial.Climb:
                        if (s.Trim != 0) Put(bug, x, y, Size, Size, 53, GaugeArt.AtClimb(s.Trim));
                        Say(N(Climbing, "+0.0;-0.0;0.0"), mid + Size * .19, y + Size / 2 - 17, true, .5); Say(per, mid + Size * .2, y + Size / 2, false, .5, .84);
                        Put(needle, x, y, Size, Size, 54, GaugeArt.AtClimb(Climbing));
                        break;
                }
            }
            for (int i = 0; i < rows; i++) Bar(Rows[i], DialsHigh + i * Row, s);
            if (rows > 0)
            {
                // The arrow flies with the wind; the hull under it points its bow up.
                double x = Wide - WindSize, y = DialsHigh, to = Math.Atan2(s.WindX, -s.WindZ) * GameMath.RAD2DEG - Course;
                if (s.Wind > .1) Put(Art("wind", WindSize * .8, WindSize * .8, (c, w, _) => GaugeArt.WindArrow(c, w)), x + WindSize * .1, y + WindSize * .1, WindSize * .8, WindSize * .8, 53, to);
                Say(HelmClient.L("dial-wind") + " " + N(s.Wind, "0.0"), x + WindSize / 2, y + WindSize - 1, false, .5);
            }
            var lamp = Art("lamp", 10, 10, (c, w, _) => GaugeArt.Dot(c, w / 2, w / 2, w * .42, GaugeArt.White));
            for (int i = 0; i < lamps.Length; i++) Put(lamp, i * Wide / 4 + 1, High - 12, 10, 10, 53, 0, (s.On & lamps[i]) == 0 ? GaugeArt.LampOff : (s.Failing & lamps[i]) != 0 ? GaugeArt.LampBad : GaugeArt.LampOn);
            if (s.AlarmLevel > 0 && !string.IsNullOrEmpty(s.AlarmText))
            {
                // Crew alerting annunciator bar (flips below board if dragged near top of screen, and shrinks text to fit compact 2-dial width).
                var fillTex = Art("fill", 4, 4, (c, w, h) => { c.SetSourceRGBA(1, 1, 1, 1); c.Paint(); });
                double by = top - (Pad + 24) * scale >= 2 ? -Pad - 24 : High + Pad + 3;
                bool pulse = s.AlarmLevel >= 3 && !s.AlarmSilenced && ((capi.ElapsedMilliseconds / 350) & 1) == 0;
                Vec4f bg = s.AlarmSilenced ? alarmMuted
                    : s.AlarmLevel >= 3 ? (pulse ? alarmRedHi : alarmRed)
                    : s.AlarmLevel == 2 ? alarmYellow
                    : alarmNotice;
                double barW = Wide + 2 * Pad;
                Put(fillTex, -Pad, by, barW, 21, 55, 0, bg);
                string tag = s.AlarmSilenced ? HelmClient.L("alarm-muted-tag", s.AlarmText) : s.AlarmText;
                var tex = Words(tag, 10.5, false);
                if (tex != null)
                {
                    double maxPx = (barW - 8) * scale;
                    float drawW = tex.Width, drawH = tex.Height;
                    if (drawW > maxPx && drawW > 1)
                    {
                        float ratio = (float)(maxPx / drawW);
                        drawW *= ratio;
                        drawH *= ratio;
                    }
                    float tx = left + (float)((Wide / 2) * scale) - drawW * 0.5f;
                    float ty = top + (float)((by + 10.5) * scale) - drawH * 0.5f;
                    capi.Render.Render2DTexturePremultipliedAlpha(tex.TextureId, tx, ty, drawW, drawH, 56);
                }
            }
            double took = watch.Elapsed.TotalMilliseconds;
            if (painted) Painting = Math.Max(Painting, took); else Cost += (took - Cost) * .02;
            painted = false;
        }

        /// <summary>Sky and ground slide and tilt behind a round window.</summary>
        void Card(double x, double y)
        {
            var card = Art("card", Size * 1.5, Size * 3, (c, w, h) => GaugeArt.Card(c, w, h, w / 1.5));
            if (card == null) return;
            float pw = (float)(Size * 1.5 * scale), ph = (float)(Size * 3 * scale), cx = left + (float)((x + Size / 2) * scale), cy = top + (float)((y + Size / 2) * scale);
            // The game only cuts out rectangles, so nine of them make the round window. Their corners stay under the brass rim.
            double r = Size * .4415 * scale, rim = Size * .484 * scale, step = rim * rim - r * r, from = -r;
            for (int i = -4; i <= 4; i++)
            {
                double to = i < 0 ? -Math.Sqrt(-i * step) : i == 4 ? r : Math.Sqrt((i + 1) * step), near = i == 0 ? 0 : Math.Min(Math.Abs(from), Math.Abs(to)), half = Math.Sqrt(Math.Max(0, r * r - near * near));
                var hole = ElementBounds.Fixed(0, 0, 1, 1); hole.ParentBounds = capi.Gui.WindowBounds;
                (hole.absFixedX, hole.absFixedY, hole.absInnerWidth, hole.absInnerHeight) = (cx - half, cy + from, 2 * half, to - from + 1);
                from = to;
                capi.Render.PushScissor(hole);
                capi.Render.GlPushMatrix();
                capi.Render.GlTranslate(cx, cy, 0f);
                capi.Render.GlRotate((float)-Heel, 0, 0, 1);
                capi.Render.Render2DTexturePremultipliedAlpha(card.TextureId, -pw / 2, -ph / 2 + (float)(GameMath.Clamp(Pitch, -GaugeArt.MostPitch - 5, GaugeArt.MostPitch + 5) * GaugeArt.PerDegree(Size) * scale), pw, ph, 51);
                capi.Render.GlPopMatrix();
                capi.Render.PopScissor();
            }
            Put(Art("window", Size, Size, (c, w, _) => GaugeArt.Window(c, w)), x, y, Size, Size, 52);
            Put(Art("self", Size, Size, (c, w, _) => GaugeArt.Self(c, w)), x, y, Size, Size, 53);
        }

        void Bar(string what, double y, HelmStatus s)
        {
            var fill = Art("fill", 4, 4, (c, w, h) => { c.SetSourceRGBA(1, 1, 1, 1); c.Paint(); });
            void Fill(double from, double to, Vec4f col) { if (to > from) Put(fill, BarLeft + from * BarWide, y + 4, (to - from) * BarWide, 7, 52, 0, col); }
            void Mark(double at, bool held) => Put(held ? Art("mark-held", 9, 9, (c, w, _) => GaugeArt.Pointer(c, w, GaugeArt.Held)) : Art("mark", 9, 9, (c, w, _) => GaugeArt.Pointer(c, w, GaugeArt.Ink)), BarLeft + GameMath.Clamp(at, 0, 1) * BarWide - 4.5, y, 9, 9, 54);
            string say = "";
            switch (what)
            {
                case "rudder":
                    double real = helm.Body?.GetSignal("rudder") / Ship.RudderMost ?? 0;
                    Fill(Math.Min(.5, .5 - real / 2), Math.Max(.5, .5 - real / 2), brass);
                    Mark(.5 - s.Rudder / 2, (s.On & (Holds.Heading | Holds.Place)) != 0);                        // port is left
                    say = HelmClient.RudderText(s.Rudder);
                    break;
                case "steam":
                    if (!s.HasEngine) { say = "-"; break; }
                    double t = (s.Steam + .5) / 1.5; Fill(Math.Min(t, 1 / 3.0), Math.Max(t, 1 / 3.0), brass); Mark((s.Throttle + .5) / 1.5, (s.On & (Holds.Speed | Holds.Place)) != 0);
                    say = N(s.Steam * 100, "0") + "%";
                    break;
                case "heat":
                    double most = Math.Max(120, s.NeedsCelsius + 10); Fill(0, GameMath.Clamp(s.Celsius / most, 0, 1), s.Flame > .05 ? warm : brass); Mark(s.NeedsCelsius / most, false);
                    say = N(s.Celsius, "0") + " / " + N(s.NeedsCelsius, "0") + "°C";
                    break;
                case "rotors":
                    // As much of what they can carry as they do. When a hub shakes, how hard, against what its bolts hold.
                    if (s.Shakes > .3) { Fill(0, GameMath.Clamp(s.Shakes, 0, 1), bad); say = HelmClient.L("bar-shakes", N(s.Shakes * 100, "0")); break; }
                    Fill(0, GameMath.Clamp(s.Rotors / Math.Max(.01, s.MostRotors), 0, 1), brass); say = N(s.Rotors, "0.0") + " / " + N(s.MostRotors, "0.0") + tons;
                    break;
                case "lift":
                    bool wingOnly = !s.HasBalloon && s.MostRotors <= 0 && s.HasWings;
                    double top = Math.Max(wingOnly ? Math.Max(s.Lift, s.Weight) : Math.Max(s.MostLift, s.Weight), 0.01) * 1.02;
                    Fill(0, GameMath.Clamp(s.Lift / top, 0, 1), !wingOnly && s.MostLift < s.Weight ? bad : brass);
                    Mark(s.Weight / top, false);
                    say = N(s.Lift, "0.0") + " / " + N(s.Weight, "0.0") + tons;
                    break;
                case "outside":
                    // The middle is steady weather. To the right it gets warmer, and warm air around her carries less.
                    double change = helm.Outlook.PerMinute, turns = GameMath.Clamp(change / 40, -.5, .5);
                    Fill(.5 + Math.Min(0, turns), .5 + Math.Max(0, turns), change >= Outlook.Fast ? warm : brass);
                    say = N(s.Outside, "0") + degrees + " " + N(change, "+0;-0;0") + perMinute;
                    break;
                case "density":
                    // The middle is the air of a standard day at the altitude she really has. To the right it is thinner.
                    if (!(s.AirDensity > 0) || helm.Body is not { } flies) { say = "-"; break; }
                    double like = Outlook.DensityAltitude(s.AirDensity, flies.Position.Y, s.KeelAt(flies)), thinner = GameMath.Clamp((like - Altitude) / 200, -.5, .5);
                    Fill(.5 + Math.Min(0, thinner), .5 + Math.Max(0, thinner), brass);
                    say = N(like, "0") + " " + msl;
                    break;
                case "ballast":
                    Fill(0, GameMath.Clamp(s.BallastShare, 0, 1), s.HullStrain >= 0.75 ? bad : brass);
                    say = N(s.BallastShare * 100, "0") + "% · " + N(s.Depth, "0") + "m";
                    break;
                case "air":
                    Fill(0, GameMath.Clamp(s.CabinAir, 0, 1), s.CabinAir <= 0.25 ? bad : brass);
                    say = N(s.CabinAir * 100, "0") + "%";
                    break;
                case "rpm":
                    double rpmF = s.RotorRpmPct / 120.0;
                    Fill(0, GameMath.Clamp(rpmF, 0, 1), (s.Flying && s.RotorRpmPct < 88f) || s.RotorRpmPct > 115f ? bad : brass);
                    Mark(100.0 / 120.0, false);
                    say = N(s.RotorRpmPct, "0") + "%";
                    break;
                case "torque":
                    Fill(0, GameMath.Clamp(s.TorquePct / 100.0, 0, 1), s.TorquePct >= 95f ? bad : s.TorquePct >= 82f ? warm : brass);
                    say = N(s.TorquePct, "0") + "%";
                    break;
            }
            Say(say, BarLeft + BarWide + 6, y, false, 0);
        }
        static readonly Vec4f brass = new(.62f, .47f, .27f, 1), warm = new(.85f, .45f, .15f, 1), bad = new(.7f, .2f, .15f, 1);
        static readonly Vec4f alarmNotice = new(.22f, .20f, .16f, .92f), alarmYellow = new(.68f, .50f, .08f, .94f), alarmRed = new(.72f, .12f, .10f, .95f), alarmRedHi = new(.90f, .18f, .14f, .98f), alarmMuted = new(.30f, .28f, .25f, .88f);

        // ------------------------------------------------------------ dragging

        public override void OnMouseDown(MouseEvent a)
        {
            if (a.Button == EnumMouseButton.Left && SingleComposer?.Bounds.PointInside(a.X, a.Y) == true) { (drag, moved) = (true, false); (dragX, dragY) = (a.X - SingleComposer.Bounds.absX, a.Y - SingleComposer.Bounds.absY); a.Handled = true; return; }
            base.OnMouseDown(a);
        }
        public override void OnMouseMove(MouseEvent a)
        {
            if (!drag) { base.OnMouseMove(a); return; }
            var b = SingleComposer.Bounds;
            if (!moved && Math.Abs(a.X - dragX - b.absX) + Math.Abs(a.Y - dragY - b.absY) < 5) return;                  // a click with an unsteady hand
            moved = true;
            double x = GameMath.Clamp((a.X - dragX) / scale, 0, capi.Render.FrameWidth / scale - Wide - 2 * Pad), y = GameMath.Clamp((a.Y - dragY) / scale, 0, capi.Render.FrameHeight / scale - High - 2 * Pad);
            b.Alignment = EnumDialogArea.None; (b.fixedOffsetX, b.fixedOffsetY, b.fixedX, b.fixedY) = (0, 0, x, y); b.absMarginX = b.absMarginY = 0; b.MarkDirtyRecursive(); b.CalcWorldBounds();
            a.Handled = true;
        }
        /// <summary>A click on the altitude dial changes what it counts from.</summary>
        void Click(double mx, double my)
        {
            var b = SingleComposer.Bounds; var (x, y) = Spot(Array.IndexOf(Shown, Dial.Altimeter));
            double px = (mx - b.absX) / scale - Pad - x, py = (my - b.absY) / scale - Pad - y;
            if (px < 0 || py < -Head || px > Size || py > Size) return;
            helm.Settings.AboveGround = !helm.Settings.AboveGround;
            helm.Save();
            capi.Gui.PlaySound("menubutton_press");
        }
        /// <summary>Where on the screen the altitude dial is, for the robot player to click.</summary>
        public (int X, int Y) AltitudeAt { get { var b = SingleComposer.Bounds; var (x, y) = Spot(Array.IndexOf(Shown, Dial.Altimeter)); return ((int)(b.absX + (Pad + x + Size / 2) * scale), (int)(b.absY + (Pad + y + Size / 2) * scale)); } }
        public override void OnMouseUp(MouseEvent a)
        {
            if (!drag) { base.OnMouseUp(a); return; }
            drag = false;
            if (!moved) { Click(a.X, a.Y); a.Handled = true; return; }
            (helm.Settings.X, helm.Settings.Y) = ((int)SingleComposer.Bounds.fixedX, (int)SingleComposer.Bounds.fixedY);
            helm.Save();
            a.Handled = true;
        }

        void Forget()
        {
            foreach (var t in art.Values) t.Dispose();
            foreach (var t in words.Values) t.Dispose();
            art.Clear(); words.Clear(); winds = null;
        }
        public override void Dispose() { Forget(); base.Dispose(); }
    }
}
