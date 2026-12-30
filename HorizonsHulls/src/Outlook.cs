using System;
using System.Collections.Generic;
using AtlasCore.Physics;

namespace HorizonsHulls
{
    /// <summary>What the air outside means for whatever flies in it: how thin it is today, and whether the weather is getting warmer or colder on the way.</summary>
    public sealed class Outlook
    {
        /// <summary>
        /// Density altitude, as pilots use it: how many blocks above the sea standard air is as thin as this. Standard air is 15 degrees warm at the sea and gets colder with every block up.
        /// Heat, low pressure and damp air all make it higher than the ship really is, cold and high pressure lower.
        /// </summary>
        public static double DensityAltitude(double density)
        {
            if (!(density > 0)) return 0;
            double low = -400, high = 1500;                // the air of any world lies in between
            for (int i = 0; i < 24; i++) { double mid = (low + high) / 2; if (Air.Density(15 - Air.Cooler * mid, mid) > density) low = mid; else high = mid; }
            return (low + high) / 2;
        }

        /// <summary>The same for a ship whose air is known at her middle, which is far up in the balloon, as an altitude of her keel. That is the one the altimeter shows.</summary>
        public static double DensityAltitude(double density, double middle, double keel) => density > 0 ? DensityAltitude(density) - (middle - keel) : 0;

        /// <summary>From here on a change is more than the time of day makes: she flies into other air.</summary>
        public const double Fast = 3;
        const double Every = 1, Back = 20;
        readonly Queue<(double At, double Celsius)> seen = new();
        const double Follows = 4;          // seconds: the air around a body changes only as fast as Atlas Core lets it
        double last = double.NegativeInfinity, asked, begun, followed = double.NaN;

        /// <summary>How many degrees a minute it gets warmer, seen over the last twenty seconds. Less than nothing: colder.</summary>
        public double PerMinute { get; private set; }

        public void Forget() { seen.Clear(); PerMinute = 0; last = double.NegativeInfinity; followed = double.NaN; }

        /// <summary>
        /// It is colder higher up, so a climb alone would look like colder weather. What her altitude makes is taken out before, and it follows her as slowly as the air around her does.
        /// Otherwise the beginning of every climb would look like a front.
        /// </summary>
        public void Read(double seconds, double celsius, double altitude)
        {
            if (seconds < last || seconds - last > 5) Forget();
            if (double.IsNaN(followed)) (followed, begun) = (altitude, seconds);
            followed = followed + (altitude - followed) * (1 - Math.Exp(-(seconds - asked) / Follows)); asked = seconds;
            if (seconds - last < Every) return;
            last = seconds;
            if (seconds - begun < 2 * Follows) return;          // how fast she sank before somebody took the helm is not known, and the air around her still tells of it
            seen.Enqueue((seconds, celsius + Air.Cooler * followed));
            while (seen.Peek().At < seconds - Back) seen.Dequeue();
            if (seen.Count < 6) { PerMinute = 0; return; }
            double n = seen.Count, t = 0, c = 0, tt = 0, tc = 0;
            foreach (var (at, warm) in seen) { double x = at - seconds; t += x; c += warm; tt += x * x; tc += x * warm; }
            PerMinute = (n * tc - t * c) / Math.Max(1e-9, n * tt - t * t) * 60;
        }
    }
}
