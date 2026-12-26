using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// The stream of air through a propeller (page 12.1) or down through a hovering rotor (page 13.1). How fast it is at the disc and far behind comes from the momentum it is given,
    /// how fast on the way there from the pull of the whirls round the stream, which is known exactly along its middle. Where it is faster it is narrower, since no air is lost.
    /// </summary>
    sealed class Stream : Picture
    {
        public readonly bool Lying; public Stream(bool lying) => Lying = lying;
        const double IntoTheAir = 81e3, Good = .7; Slider hand; double radius, ahead, gain, thrust, power, air; readonly List<(double Way, double Lane)> dots = new(); double turned;
        // The stream runs from 0 to Long, in pixels, with the disc at At. Per: pixels for a metre.
        double Long => Lying ? 176 : 316; double At => Lying ? 62 : 128; double Per => Lying ? 9.4 : 40;

        protected override void Begin() { High = 200; hand = Lying ? Slide(L("rotor-wide"), 3, 14, 10, x => N(x, 1) + " m") : Slide(L("speed"), 0, 60, 50, x => N(x) + " m/s"); }

        protected override void Change()
        {
            const double rho = 1.225; radius = Lying ? hand.Value / 2 : Nature.PropellerRadius; double disc = Math.PI * radius * radius; ahead = Lying ? 0 : hand.Value;
            if (Lying) { thrust = Nature.Weight; gain = Math.Sqrt(thrust / (2 * rho * disc)); power = thrust * gain / Good; }
            else { double lo = 0, hi = 80; for (int i = 0; i < 60; i++) { gain = (lo + hi) / 2; if (2 * rho * disc * (ahead + gain) * gain * (ahead + gain) > IntoTheAir) hi = gain; else lo = gain; } thrust = 2 * rho * disc * (ahead + gain) * gain; power = IntoTheAir; }
            air = rho * disc * (ahead + gain); Fill();
        }

        /// <summary>Speed along the middle, so many metres behind the disc: half of the gain has come at the disc, all of it far behind.</summary>
        double Speed(double behind) => Math.Max(ahead + gain * (1 + behind / Math.Sqrt(behind * behind + radius * radius)), .02 * (ahead + gain));
        double Metres(double way) => (way - At) / Per;
        /// <summary>Half the width of the stream there, in pixels. Far above a rotor all the air of the neighbourhood comes in, so it is wider than the picture.</summary>
        double Wide(double way) => Math.Min(radius * Math.Sqrt((ahead + gain) / Speed(Metres(way))) * Per, 420);
        double Pace(double way) => Speed(Metres(way)) * (Lying ? 5.2 : 1.5);

        /// <summary>About a hundred dots on seven lanes, at equal times.</summary>
        void Fill() { dots.Clear(); int lane = 0; double whole = 0; for (double w = 0; w < Long; w += .5) whole += .5 / Pace(w); double every = whole * 7 / 105; for (double a = -.86; a <= .87; a += .2867, lane++) { double t = 0, next = every * (lane * .41 % 1); for (double w = 0; w < Long; w += .5) { t += .5 / Pace(w); if (t >= next) { dots.Add((w, a)); next += every; } } } }

        (double X, double Y) Spot(double way, double side) => Lying ? (152 + side, 12 + way) : (12 + way, 98 + side);

        protected override void Still(Brush b)
        {
            double w = Lying ? 280 : 316; b.Rect(Ink.Hole, 12, 10, w, 180); var one = new List<double>(); var two = new List<double>(); for (double q = 0; q <= Long; q += 3) { var p = Spot(q, -Wide(q)); var r = Spot(q, Wide(q)); one.Add(p.X); one.Add(p.Y); two.Insert(0, r.Y); two.Insert(0, r.X); }
            var all = new List<double>(one); all.AddRange(two); b.Clip(12, 10, w, 180, () => { b.Fill(Ink.Blue.With(.1), all.ToArray()); b.Line(Ink.Blue.With(.5), 1.4, one.ToArray()); b.Line(Ink.Blue.With(.5), 1.4, two.ToArray()); });
            double x = w + 28, y = 30; void Tell(string name, string says, double[] k) { b.Say(name, x, y, 12.5); b.Say(says, x, y + 17, 14, k, 0, true); y += 41; }
            if (Lying) { Tell(L("air-second"), N(air) + " kg", Ink.Blue); Tell(L("at-disc"), N(gain, 1) + " m/s", Ink.Text); Tell(L("far-behind"), N(2 * gain, 1) + " m/s", Ink.Text); Tell(L("takes-power"), N(power / 1000) + " kW", Ink.Gold); return; }
            Tell(L("thrust"), N(thrust) + " N", Ink.Gold); Tell(L("air-second"), N(air) + " kg", Ink.Blue); Tell(L("gains-speed"), N(2 * gain, 1) + " m/s", Ink.Text); Tell(L("useful"), N(100 * ahead / (ahead + gain)) + " %", Ink.Text);
            b.Say(N(ahead) + " m/s", 18, 184, 12.5, Ink.Dim, 0, true); b.Say(N(ahead + gain, 1), 12 + At, 184, 12.5, Ink.Text, .5, true); b.Say(N(ahead + 2 * gain, 1) + " m/s", 322, 184, 12.5, Ink.Dim, 1, true);
        }

        public override void Step(double dt) { turned += dt * 11; for (int i = 0; i < dots.Count; i++) { var (w, a) = dots[i]; double mid = w + Pace(w) * dt / 2, now = w + Pace(mid) * dt; dots[i] = (now > Long ? (now - Long) * Pace(0) / Pace(Long) : now, a); } }
        public override void Moving(Stage s)
        {
            foreach (var (w, a) in dots) { double half = Wide(w), far = Lying ? 130 : 84; if (Math.Abs(a * half) > far) continue; var p = Spot(w, a * (half - 2)); s.Dot(Ink.Mix(Ink.Blue, Ink.White, gain < .01 ? 0 : (Speed(Metres(w)) - ahead) / (2 * gain) * .8), p.X, p.Y, 2.3); }
            // The blades seen from their edge: one goes up while the other comes down.
            double swing = Math.Cos(turned), big = radius * Per; foreach (int side in new[] { 1, -1 }) { double len = big * Math.Abs(swing); if (len < 1) continue; var p = Spot(At, side * Math.Sign(swing) * len / 2); s.Put("blade", 5, 60, b => b.Box(Ink.Pale, -2.5, -30, 5, 60, 2), p.X, p.Y, Lying ? 90 : 0, null, 1, len / 60); }
            var h = Spot(At, 0); if (Lying) s.Put("load", 60, 40, b => { b.Shape(Ink.Wood, Ink.Pale, 1.4, -14, -6, 10, -6, 18, 4, 10, 12, -12, 12, -20, 2); b.Line(Ink.Stone, 3, 0, -6, 0, -18); }, h.X, h.Y + 19); else s.Put("hub", 40, 22, b => b.Shape(Ink.Wood, Ink.Pale, 1.4, -9, 0, -4, -7, 16, -7, 19, 0, 16, 7, -4, 7), h.X + 2, h.Y);
        }
    }
}
