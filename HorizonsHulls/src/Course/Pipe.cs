using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>Water through a pipe that narrows and widens again. What flows in flows out (chapter 5): speed × area is the same everywhere. With tubes on it, they show the pressure by Bernoulli's rule.</summary>
    sealed class Pipe : Picture
    {
        const double First = 2, From = 14, To = 478, Half = 30, Slow = 26;                        // metres a second in the wide part, and pixels a second for each of them
        Slider narrow; bool tubes; double middle, area; readonly List<(double X, double Lane)> dots = new(); readonly double[] gates = { 92, 246 }; readonly int[] passed = new int[2]; double since;

        protected override void Begin()
        {
            tubes = Get("tubes") == "yes"; High = tubes ? 214 : 158; middle = tubes ? 160 : 74; narrow = Slide(L("opening"), 1, .25, .5, x => N(x * 100) + " %");
        }
        protected override void Change() { area = narrow.Value; passed[0] = passed[1] = 0; since = 0; Fill(); }

        /// <summary>Area of the pipe at a place, compared with its wide part.</summary>
        double Area(double x) { double d = Math.Abs(x - 246), t = Math.Clamp((d - 48) / 74, 0, 1); t = t * t * (3 - 2 * t); return area + (1 - area) * t; }
        double Radius(double x) => Half * Math.Sqrt(Area(x));                                      // a round pipe: half as wide is a quarter of the area
        double Speed(double x) => First / Area(x);

        void Fill()
        {
            // Along each lane the dots stand at equal times, not at equal distances. So where the water is fast they are far apart.
            dots.Clear(); const double every = .56; int lane = 0;
            for (double a = -.82; a <= .85; a += .41, lane++) { double t = 0, next = every * (lane * .37 % 1); for (double x = From; x < To; x += .5) { t += .5 / (Speed(x) * Slow); if (t >= next) { dots.Add((x, a)); next += every; } } }
        }

        protected override void Still(Brush b)
        {
            var up = new List<double>(); var down = new List<double>(); for (double x = From; x <= To; x += 4) { up.Add(x); up.Add(middle - Radius(x)); } for (double x = To; x >= From; x -= 4) { down.Add(x); down.Add(middle + Radius(x)); }
            if (tubes) Tubes(b);
            var all = new List<double>(up); all.AddRange(down); b.Fill(Ink.Water, all.ToArray()); b.Line(Ink.Pale, 4, up.ToArray()); b.Line(Ink.Pale, 4, down.ToArray());
            if (tubes) foreach (double x in new[] { 62.0, 246, 430 }) b.Rect(Ink.Water, x - 4, middle - Radius(x) - 3, 8, 6);
            foreach (double x in new[] { gates[0], gates[1] })
            {
                double r = Radius(x), v = Speed(x); if (!tubes) b.Dash(Ink.Gold, 1.4, 3, x, middle - r - 12, x, middle + r + 12);
                b.Say(N(v, 1) + " m/s", x, middle + Half + (tubes ? 19 : 26), 13, Ink.Text, .5, true);
            }
            if (!tubes) b.Say(L("same-count"), Wide / 2, 151, 12, Ink.Dim, .5);
        }

        void Tubes(Brush b)
        {
            const double metre = 36, foot = 126; double head = 2.75;                               // how high the water stands in the first tube, and one metre of it on paper
            b.Dash(Ink.Dim.With(.35), 1, 3, 40, foot - head * metre, 452, foot - head * metre);
            foreach (double x in new[] { 62.0, 246, 430 })
            {
                double v = Speed(x), h = head - (v * v - First * First) / (2 * Nature.G), top = foot - h * metre, low = middle - Radius(x); b.Rect(Ink.Hole, x - 7, 14, 14, low - 14); b.Rect(Ink.Water, x - 7, top, 14, low - top); b.Line(Ink.Blue, 2, x - 6, top, x + 6, top);
                b.Line(Ink.Pale, 2, x - 7, 14, x - 7, low); b.Line(Ink.Pale, 2, x + 7, 14, x + 7, low); bool last = x > 400; b.Say(N(h * Nature.Water * Nature.G / 1000, 1) + " kPa", x + (last ? -14 : 14), Math.Max(24, top + 4), 13, Ink.Blue, last ? 1 : 0, true);
            }
        }

        public override void Step(double dt)
        {
            since += dt;
            for (int i = 0; i < dots.Count; i++)
            {
                var (x, lane) = dots[i]; double mid = x + Speed(x) * Slow * dt / 2, now = x + Speed(mid) * Slow * dt; for (int g = 0; g < 2; g++) if (x < gates[g] && now >= gates[g]) passed[g]++;
                dots[i] = (now > To ? From + (now - To) : now, lane);
            }
        }
        public override void Moving(Stage s)
        {
            foreach (var (x, lane) in dots) s.Dot(Ink.Mix(Ink.Blue, Ink.White, (Speed(x) / First - 1) / 4), x, middle + lane * (Radius(x) - 3), 2.6);
            if (!tubes) for (int g = 0; g < 2; g++) s.Say(passed[g].ToString(), gates[g], 23, 14, Ink.Gold, .5, true);
        }
    }
}
