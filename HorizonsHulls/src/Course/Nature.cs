using System;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// The formulas of the course, with the numbers of the real world. The pictures work out everything from here, so that they can't tell anything else than the text.
    /// The game's own air is <see cref="AtlasCore.Physics.Air"/>. It is the same gas law, but its height is drawn together, and chapter 16 says so.
    /// </summary>
    static class Nature
    {
        public const double G = 9.81, R = 287.05, Sea = 101325, Kelvin = 273.15, Water = 1000, Viscous = 1.46e-5;

        // ------------------------------------------------------------ air (chapters 3 and 4)

        public static double Density(double celsius, double pressure = Sea) => pressure / (R * (celsius + Kelvin));
        /// <summary>The standard atmosphere up to 11,000 metres, and above that at a constant temperature.</summary>
        public static double StandardCelsius(double metres) => 15 - .0065 * Math.Min(metres, 11000);
        public static double StandardPressure(double metres) => metres <= 11000 ? Sea * Math.Pow(1 - .0065 * metres / 288.15, G / (R * .0065)) : StandardPressure(11000) * Math.Exp(-G * (metres - 11000) / (R * 216.65));
        public static double StandardDensity(double metres) => Density(StandardCelsius(metres), StandardPressure(metres));
        public static double Push(double speed, double density = 1.225) => .5 * density * speed * speed;

        // ------------------------------------------------------------ the aeroplane of the course (chapters 6 to 11)

        public const double Weight = 1000 * G, WingArea = 16, Span = 10, Aspect = Span * Span / WingArea, Even = .8, Parasite = .03, MostLift = 1.5, NoLiftAt = -2, StallsAt = 18, Shaft = 100e3, Useful = .75;
        /// <summary>Lift coefficient gained with each degree, for a wing of this aspect ratio.</summary>
        public static readonly double Slope = 2 * Math.PI * Aspect / (Aspect + 2) * Math.PI / 180;
        public static double LiftNeeded(double speed, double load = 1) => load * Weight / (Push(speed) * WingArea);
        public static double ParasiteDrag(double speed) => Push(speed) * WingArea * Parasite;
        public static double InducedDrag(double speed, double load = 1) { double c = LiftNeeded(speed, load); return Push(speed) * WingArea * c * c / (Math.PI * Aspect * Even); }
        public static double Drag(double speed) => ParasiteDrag(speed) + InducedDrag(speed);
        public static readonly double StallSpeed = Math.Sqrt(2 * Weight / (1.225 * WingArea * MostLift));

        /// <summary>The lift coefficient of its wing at an angle of attack. Straight up to ten degrees, bending over to the most at 18, and falling after that, as wind tunnels show it.</summary>
        public static double Lift(double degrees) => Lift(degrees, NoLiftAt, StallsAt, MostLift);
        /// <summary>The same for a wing with other figures: with flaps or slats out.</summary>
        public static double Lift(double degrees, double zero, double stall, double most)
        {
            const double bend = 10; double straight = Slope * (Math.Min(degrees, bend) - zero); if (degrees <= bend) return straight;
            // From there each degree adds less than the one before, down to nothing at the top. How suddenly follows from how much is left to climb.
            if (degrees <= stall) { double t = (degrees - bend) / (stall - bend), even = Slope * (stall - bend), share = (most - straight) / even, n = share / (1 - share); return straight + even * (t - Math.Pow(t, n + 1) / (n + 1)); }
            double past = degrees - stall; return most - .55 * (1 - Math.Exp(-past * past / 9)) - .012 * past;
        }
        /// <summary>The angle at which it has this lift coefficient, or not a number where no angle gives it.</summary>
        public static double AngleFor(double lift) { if (lift > MostLift) return double.NaN; double a = NoLiftAt - 10, b = StallsAt; for (int i = 0; i < 50; i++) { double m = (a + b) / 2; if (Lift(m) < lift) a = m; else b = m; } return (a + b) / 2; }

        // ------------------------------------------------------------ propeller, rotor, balloon (chapters 12 to 14)

        public const double PropellerTurns = 40, PropellerRadius = .95, RotorTurns = 6.5, RotorRadius = 5, BalloonRoom = 2800;
        public static double Tip => 2 * Math.PI * RotorTurns * RotorRadius;
        /// <summary>What a balloon lifts, in kilograms.</summary>
        public static double BalloonLift(double room, double inside, double outside, double pressure = Sea) => room * (Density(outside, pressure) - Density(inside, pressure));
    }
}
