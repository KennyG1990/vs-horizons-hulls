using System;
using System.Collections.Generic;

namespace HorizonsHulls.Course
{
    /// <summary>Propellers and rotors (chapters 12 and 13).</summary>
    static class Disc
    {
        public static Picture For(Dictionary<string, string> set)
        {
            set.TryGetValue("view", out var view); set.TryGetValue("slider", out var s); if (view == null && !set.ContainsKey("ground") && s is "speed" or "diameter") return new Stream(s == "diameter");
            if (view == "screw line") return new ScrewLine(); if (view == "limits") return new RotorLimits(); if (view == "blade zones") return new Autorotation(); if (view == null && s == "height") return new NearGround(); if (view == "governor") return new Governor(); if (view == "forces on a blade") return new BladeForces(); if (view == "turning effects") return new TurningEffects();
            return view == "blade" && s == "place" ? new Blade() : view == "from above" && set.ContainsKey("flapping") ? new Rotor() : null;
        }
    }

    /// <summary>One piece of a propeller blade (page 12.2): it goes round and forward at the same time, so it moves along a screw line, and has to stand steeper the nearer it is to the hub.</summary>
    sealed class Blade : Picture
    {
        const double Forward = 50, Bite = 4, Hx = 104, Hy = 98, Long = 78, Ox = 236, Oy = 150, Metre = .86; Slider place; double round, helix, turned;
        protected override void Begin() { High = 204; place = Slide(L("place"), .2, Nature.PropellerRadius, .6, x => N(x, 2) + " m"); }
        static double Round(double r) => 2 * Math.PI * r * Nature.PropellerTurns;
        static double Helix(double r) => Math.Atan2(Forward, Round(r)) * 180 / Math.PI;
        protected override void Change() { round = Round(place.Value); helix = Helix(place.Value); }

        /// <summary>The blade cut through, nose to the right, with its middle at 0, 0.</summary>
        internal static void Cut(Brush b, double wide, double[] fill, double[] edge)
        {
            var p = new List<double>(); for (int i = 0; i <= 16; i++) { double t = i / 16.0; p.Add(wide * (.5 - t)); p.Add(-wide * .13 * Math.Sqrt(Math.Max(0, t)) * (1 - t) * 2.6); } for (int i = 16; i >= 0; i--) { double t = i / 16.0; p.Add(wide * (.5 - t)); p.Add(wide * .035 * Math.Sqrt(Math.Max(0, t)) * (1 - t) * 2.6); } b.Shape(fill, edge, 1.5, p.ToArray());
        }

        protected override void Still(Brush b)
        {
            double r = place.Value / Nature.PropellerRadius * Long; b.Rect(Ink.Hole, 10, 10, 188, 176); b.Dash(Ink.Gold.With(.7), 1.4, 4, Circle(Hx, Hy, r)); b.Ring(Ink.Faint, 1, Hx, Hy, Long);
            double w = round * Metre * .8, f = Forward * Metre * .8, tx = Ox + w, ty = Oy - f; b.Rect(Ink.Hole, 206, 10, 276, 176); b.Line(Ink.Hair, 1, 210, Oy, 478, Oy);
            b.At(Ox, Oy, -(helix + Bite), () => b.Line(Ink.Dim.With(.5), 1, -34, 0, 74, 0)); b.Arrow(Ink.Blue, 4, Ox, Oy, tx, Oy); b.Arrow(Ink.Green, 4, tx, Oy, tx, ty); b.Arrow(Ink.Gold, 4, Ox, Oy, tx, ty); b.At(Ox, Oy, -(helix + Bite), () => Cut(b, 58, Ink.Wood, Ink.Pale));
            b.Say(L("goes-round") + " " + N(round) + " m/s", Math.Min(Ox + w / 2, 400), Oy + 19, 12.5, Ink.Blue, .5, true); b.Say(N(Forward) + " m/s", Math.Min(tx + 7, 478), Oy - f / 2 + 4, 12.5, Ink.Green, tx > 424 ? 1 : 0, true); b.Say(L("path") + " " + N(Math.Sqrt(round * round + Forward * Forward)) + " m/s", Math.Clamp(tx - 6, 330, 474), ty - 9, 12.5, Ink.Gold, 1, true);
            double y = 27; void Tell(string name, string says) { b.Say(name, 440, y, 12.5, Ink.Text, 1); b.Say(says, 474, y, 13.5, Ink.Gold, 1, true); y += 17; } Tell(L("helix-angle"), N(helix) + "°"); Tell(L("attack-angle"), N(Bite) + "°"); Tell(L("blade-angle"), N(helix + Bite) + "°");
            b.Say(L("from-front"), Hx, 199, 11.5, Ink.Dim, .5); b.Say(L("cut-through"), 344, 199, 11.5, Ink.Dim, .5);
        }
        static double[] Circle(double x, double y, double r) { var p = new double[122]; for (int i = 0; i <= 60; i++) (p[2 * i], p[2 * i + 1]) = (x + r * Math.Cos(i * Math.PI / 30), y + r * Math.Sin(i * Math.PI / 30)); return p; }

        public override void Step(double dt) => turned = (turned + dt * 60) % 360;
        public override void Moving(Stage s)
        {
            double r = place.Value / Nature.PropellerRadius * Long, a = turned * Math.PI / 180;
            s.Put("propeller", 30, 2 * Long + 6, b =>
            {
                // As broad as one sees it from the front: a steep piece shows its edge, a flat one its whole width.
                foreach (int side in new[] { 1, -1 }) { var p = new List<double>(); for (double q = .1; q <= 1.001; q += .05) { p.Add(-side * Wide(q) * .45); p.Add(-side * q * Long); } for (double q = 1; q >= .1; q -= .05) { p.Add(side * Wide(q) * .55); p.Add(-side * q * Long); } b.Shape(Ink.Wood, Ink.Pale, 1.4, p.ToArray()); }
                b.Dot(Ink.Stone, 0, 0, 9); b.Dot(Ink.Pale, 0, 0, 4);
            }, Hx, Hy, turned);
            s.Dot(Ink.Gold, Hx + r * Math.Sin(a), Hy - r * Math.Cos(a), 5);
        }
        static double Wide(double part) => 15 * Math.Cos((Helix(part * Nature.PropellerRadius) + Bite) * Math.PI / 180) * (part > .9 ? Math.Sqrt(Math.Max(.05, 1 - (part - .9) * (part - .9) * 80)) : 1);
    }

    /// <summary>
    /// A helicopter's rotor from above, flying up the page (page 13.4). Each place has its own airspeed: rotation, plus or minus the flight. Lift is worked out for small pieces of the blade all round the circle,
    /// once with stiff blades and once with blades that flap on hinges, by the usual blade element sums: hinged at the middle, evenly drawn stream, two blades 30 centimetres broad.
    /// </summary>
    sealed class Rotor : Picture
    {
        const double Cx = 104, Cy = 104, Big = 86, Broad = .3, Blades = 2, PerRadian = 5.7, Swing = 250; Slider speed; double left, right, back, cone, turned; const double Turning = 2 * Math.PI * Nature.RotorTurns;
        protected override void Begin() { High = 212; Choices = new[] { L("flapping"), L("stiff") }; speed = Slide(L("speed"), 0, 80, 50, x => N(x) + " m/s"); }

        /// <summary>Airspeed of a piece of blade, straight onto its front edge. Below nothing it comes from behind.</summary>
        double Air(double r, double a) => Turning * r + speed.Value * Math.Sin(a);

        protected override void Change()
        {
            const double R = Nature.RotorRadius; double v = speed.Value, rho = 1.225, disc = Math.PI * R * R, mu = v / Nature.Tip, thrust = Nature.Weight, draw = Math.Sqrt(thrust / (2 * rho * disc)); for (int i = 0; i < 30; i++) draw = .5 * draw + .5 * thrust / (2 * rho * disc * Math.Sqrt(v * v + draw * draw));
            double inflow = draw / Nature.Tip, solid = Blades * Broad / (Math.PI * R), ct = thrust / (rho * disc * Nature.Tip * Nature.Tip), pitch = 3 * (2 * ct / (PerRadian * solid) + inflow / 2) / (1 + 1.5 * mu * mu); bool stiff = Chosen == 1;
            double moment = thrust / Blades * R * .7; cone = moment / (Swing * Turning * Turning); back = stiff ? 0 : mu * (8 / 3.0 * pitch - 2 * inflow) / (1 - mu * mu / 2); double aside = stiff ? 0 : 4 / 3.0 * mu * cone / (1 + mu * mu / 2), up = stiff ? 0 : cone;
            // How hard each half turns the helicopter over: the lift of every piece of blade times its distance to the side, all round. When a blade rises the air meets it more from above, and it lifts less.
            left = right = 0; const int Rings = 24, Steps = 72; for (int i = 0; i < Rings; i++) for (int k = 0; k < Steps; k++)
            {
                double r = (i + .5) / Rings * R, a = (k + .5) / Steps * 2 * Math.PI, u = Air(r, a), flap = up - back * Math.Cos(a) - aside * Math.Sin(a), rate = Turning * (back * Math.Sin(a) - aside * Math.Cos(a)), down = draw + r * rate + v * flap * Math.Cos(a), lift = u <= 0 ? 0 : .5 * rho * Broad * PerRadian * (u * u * pitch - u * down) * R / Rings * Blades / Steps, arm = r * Math.Sin(a); if (arm > 0) right += lift * arm; else left -= lift * arm;
            }
        }

        protected override void Still(Brush b)
        {
            b.Rect(Ink.Hole, 10, 10, 188, 192); double fast = Nature.Tip + 80; Heli.Disc(b, Cx, Cy, Big, 9, 40, (r, a) => Shade(Air(r * Nature.RotorRadius, a), fast));
            double back0 = speed.Value / Turning / Nature.RotorRadius * Big; if (back0 > 3) { b.Ring(Ink.Red, 1.6, Cx - back0 / 2, Cy, back0 / 2); }
            b.Ring(Ink.Dim, 1.2, Cx, Cy, Big); b.Arrow(Ink.Text, 3, 22, 40, 22, 40 - 24); b.Say(L("flight"), 30, 25, 11.5, Ink.Text);
            b.Say(N(Nature.Tip - speed.Value) + " m/s", 14, 199, 12, Ink.Blue, 0, true); b.Say(N(Nature.Tip + speed.Value) + " m/s", 194, 199, 12, Ink.Gold, 1, true);
            // the lift of both sides
            const double foot = 120, k1 = .024 / 9.81; double Tall(double n) => Math.Max(0, n) * k1; b.Line(Ink.Dim, 1.2, 208, foot, 344, foot); b.Say(L("lift-sides"), 276, 24, 12.5, Ink.Text, .5);
            b.Rect(Ink.Blue.With(.85), 218, foot - Tall(left), 44, Tall(left)); b.Rect(Ink.Gold.With(.85), 290, foot - Tall(right), 44, Tall(right)); b.Say(N(left / Nature.G) + " kg m", 238, foot - Tall(left) - 6, 11.5, Ink.Blue, .5, true); b.Say(N(right / Nature.G) + " kg m", 315, foot - Tall(right) - 6, 11.5, Ink.Gold, .5, true);
            b.Say(L("retreating"), 240, foot + 15, 11.5, Ink.Dim, .5); b.Say(L("advancing"), 312, foot + 15, 11.5, Ink.Dim, .5); bool even = Math.Abs(left - right) < .04 * (left + right); b.Say(even ? L("even") : L("rolls-over"), 276, foot + 38, 13, even ? Ink.Green : Ink.Red, .5, true);
            // from the side, flying to the right
            b.Rect(Ink.Hole, 350, 10, 132, 146); const double hx = 420, hy = 74; Heli.Side(b, hx, hy);
            b.Dash(Ink.Faint, 1, 3, hx - 58, hy, hx + 58, hy); b.Say(L("from-side"), 416, 148, 11.5, Ink.Dim, .5); b.Say(Chosen == 1 ? L("disc-straight") : L("disc-leans", N(back * 180 / Math.PI, 1)), 416, 174, 12.5, Ink.Text, .5);
        }
        static double[] Shade(double u, double fast) => u < 0 ? new[] { .3, .1, .08, 1 } : Ink.Mix(new[] { .1, .2, .26, 1 }, Ink.Gold, Math.Pow(u / fast, 1.25));

        public override void Step(double dt) => turned = (turned + dt * 75) % 360;
        public override void Moving(Stage s)
        {
            Heli.Blades(s, Cx, Cy, Big, turned);
            // From the side the tips go up and down. Ahead is where the angle is half a turn.
            double a = turned * Math.PI / 180; foreach (double q in new[] { a, a + Math.PI }) { double along = -Math.Cos(q), flap = Chosen == 1 ? cone : cone - back * Math.Cos(q), far = 56 * Math.Abs(along); if (far < 2) continue; s.Put("side", 56, 4, b => b.Rect(Ink.Text, -28, -1.4, 56, 2.8), 420 + 28 * along, 74 - 28 * flap, -Math.Atan2(flap * 56, Math.Max(8, far)) * 180 / Math.PI * Math.Sign(along), null, far / 56); }
        }
    }
}
