using System;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// How a steersman brings a ship to a place in still air. No rule of thumb does it: a push takes ten seconds to come and as long to go, she turns for a minute, nothing but her own propellers stops her, and every push makes her swing under her balloon.
    /// So he thinks ahead. He carries a plan of steam and rudder for the next minute and a small copy of the ship in his head. In every tick he tries two changes of the plan on the copy, and keeps it when she comes home sooner, lies quieter or needs less steam.
    /// tools/foresight.py flies the same thing on its own and says how it does.
    /// </summary>
    sealed class Foresight
    {
        /// <summary>The ship at one moment, and what she is like. Speeds and pushes are for each kilogram that moves.</summary>
        public struct Copy
        {
            public double X, Z, VX, VZ, Bow, Turning, Pitch, Swing, WindX, WindZ;
            /// <summary>How far the valve is open, and how fast the propellers turn, both from -1 to 1.</summary>
            public double Valve, Spin;
            /// <summary>What the propellers give at most; what a stream of one block a second gives the rudder to turn her with; how much she is pushed aside with it; the stream behind the propellers at a push of one.</summary>
            public double Most, Bite, Aside, Stream;
            /// <summary>What the air takes, how far a push of one leans her back, and how she swings: the square of the turns in a second, in radians.</summary>
            public double Sleek, Leans, Swings;
        }

        const int Knots = 8, Tries = 40, First = 200;          // a second long two tries a tick, and ten a tick when he starts without a plan
        const double Apart = 8, Look = (Knots - 1) * Apart;          // the plan has a knot every 8 seconds, and in between it changes evenly
        const double Close = 6, AtTheEnd = 2, Moving = 40, Costs = 2, Rocks = .11;
        const double Follows = .25, Settles = .007;          // how fast the propellers follow the valve, and how slowly she stops swinging: it goes on for minutes. Measured on the robot's ship
        readonly double[] steam = new double[Knots + 1], rudder = new double[Knots + 1], otherSteam = new double[Knots + 1], otherRudder = new double[Knots + 1];
        readonly Random chance = new(5);
        Copy now; double best, into, lasts; int tried = First, looks;

        public void Forget() { Array.Clear(steam); Array.Clear(rudder); into = 0; tried = First; looks = 0; }

        /// <summary>The valve and the rudder for this tick. The rudder is given as the way she is to turn, whichever way the stream runs past it.</summary>
        public (double Steam, double Turn) Next(Func<Copy> look, double dt)
        {
            into += dt; lasts += dt;
            if (into >= Apart)
            {
                into -= Apart; from -= Apart;
                for (int i = 0; i < Knots; i++) { steam[i] = steam[i + 1]; rudder[i] = rudder[i + 1]; }
                steam[Knots] = rudder[Knots] = 0;
            }
            int all = looks < 2 ? First : Tries;
            if (tried >= all || lasts >= 1.5) { looks = Math.Min(2, looks + 1); now = look(); tried = 0; lasts = 0; from = into; best = Worth(steam, rudder); }
            else for (int i = 0; i < all / 20 && tried < all; i++) Try(tried++, all);
            return (At(steam, into), At(rudder, into));
        }
        double from;

        void Try(int which, int all)
        {
            double much = which % 3 == 0 ? .6 : which % 3 == 1 ? .25 : .1; bool anew = which == all - 1;
            for (int i = 0; i <= Knots; i++) { otherSteam[i] = anew ? 0 : steam[i]; otherRudder[i] = anew ? 0 : rudder[i]; }
            int first = chance.Next(Knots), last = Math.Min(Knots, first + chance.Next(3)), what = chance.Next(3); double s = (chance.NextDouble() * 2 - 1) * much, r = (chance.NextDouble() * 2 - 1) * much * 1.5;
            for (int i = first; i <= last; i++)
            {
                if (what != 1) otherSteam[i] = GameMath.Clamp(otherSteam[i] + s, -.5, .9);
                if (what != 0) otherRudder[i] = GameMath.Clamp(otherRudder[i] + r, -1, 1);
            }
            double worth = Worth(otherSteam, otherRudder); if (worth >= best) return;
            best = worth; Array.Copy(otherSteam, steam, Knots + 1); Array.Copy(otherRudder, rudder, Knots + 1);
        }

        static double At(double[] plan, double t) { double k = t / Apart; int i = (int)k; if (i >= Knots) return plan[Knots]; k -= i; return plan[i] * (1 - k) + plan[i + 1] * k; }

        /// <summary>Flies the copy along a plan. The less comes out, the better the plan.</summary>
        double Worth(double[] steam, double[] rudder)
        {
            var c = now; double sum = 0;
            for (int i = 0; i < Look; i++)
            {
                double want = At(steam, i + from), turn = At(rudder, i + from), fx = Math.Cos(c.Bow), fz = -Math.Sin(c.Bow), ux = c.VX - c.WindX, uz = c.VZ - c.WindZ, fore = ux * fx + uz * fz, right = uz * fx - ux * fz;
                c.Valve += GameMath.Clamp(want - c.Valve, -.5, .5); c.Spin += Follows * (c.Valve - c.Spin * Math.Abs(c.Spin));
                double push = c.Spin * Math.Abs(c.Spin) * c.Most, flow = .2 * fore + c.Stream * Math.Sign(push) * Math.Sqrt(Math.Abs(push)), bites = Math.Min(.3, c.Bite * flow * flow) * turn;
                double ahead = .78 * push - c.Sleek * fore * (Math.Abs(fore) + 4.5), aside = c.Aside * bites - c.Sleek * right * (5.75 * Math.Abs(right) + 8.1);
                c.VX += ahead * fx - aside * fz; c.VZ += ahead * fz + aside * fx; c.X += c.VX; c.Z += c.VZ;
                c.Turning += bites - c.Turning * (.0077 + .0085 * Math.Abs(fore)); c.Bow += c.Turning;
                c.Swing -= c.Swings * (c.Pitch - c.Leans * push) + Settles * c.Swing; c.Pitch += c.Swing;
                sum += Far(c) + Costs * want * want + Rocks * c.Pitch * c.Pitch;
            }
            return sum / Look + AtTheEnd * Far(c) + Moving * (c.VX * c.VX + c.VZ * c.VZ);
        }
        static double Far(in Copy c) => Math.Sqrt(c.X * c.X + c.Z * c.Z + Close * Close) - Close;
    }
}
