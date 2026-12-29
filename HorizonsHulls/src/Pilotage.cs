using System;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// How the clockwork flies an airship to a place. A ship of many tonnes in the air is like a boat on ice: hardly anything slows it down but its own engines, and the rudder only works in the stream of its propellers.
    /// So it is not steered at its target. It is worked out which way it has to be pushed to get there and to stop there, the bow is laid near that line, and the engines push ahead or astern along it.
    /// </summary>
    public sealed partial class Steersman
    {
        // The numbers were found by trying them on a model of a ship with the drag, the thrust and the rudder that were measured on one (tools/pilotage.py).
        internal const double Brakes = .11;
        const double LastPace = .2, Fastest = 6, Settles = 5.5, Wash = .2, SureOfWay = .15, Learns = .4, LearnsPush = .08, Patience = 200, GivesUp = 180, Rests = 60;
        // Close to the place the bow leans further from the wind to push the ship aside. On a long way that would make her weave.
        const double LeanNear = .5, LeanFar = .35, WindNear = 2.4, WindFar = 4;

        // In calm air nothing pushes her aside but herself. On the way to a quay she then leans as far as it takes, and takes her time.
        const double CalmSettles = 8, CalmLean = 1.25, CalmSwing = 1.05, CalmPatience = 90;

        double seenX, seenZ, otherX, otherZ, round, halting; bool seen, swinging; int along = 1, way = 1;

        /// <summary>Forgets what it has learned about wind and drag on the last voyage.</summary>
        internal void BeginFlight() { ResetDrive(); seen = swinging = false; otherX = otherZ = round = halting = 0; along = way = 1; Anew = false; }

        /// <summary>She kept going round a quay in calm air, and has stopped to try once more from where she was.</summary>
        internal bool Anew { get; private set; }

        /// <summary>Something else steers. What the propellers explain has to be counted from anew.</summary>
        internal void LoseCount() => seen = false;

        /// <summary>Flies towards a place that is so far away, no faster than the limit, and so that the ship comes to rest there.</summary>
        internal void FlyTo(double dx, double dz, double limit, double dt, bool quay = false)
        {
            var v = ship.Body.LinearVelocity; var wind = ship.Body.Wind; double kg = Math.Max(1, ship.Moves), most = ship.MostThrust / kg, pushed = .8 * ship.Thrust / kg;
            double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow), far = Math.Sqrt(dx * dx + dz * dz), calm = quay ? GameMath.Clamp((1.2 - Math.Sqrt(wind.X * wind.X + wind.Z * wind.Z)) / .4, 0, 1) : 0, ux = far > .01 ? dx / far : 0, uz = far > .01 ? dz / far : 0;
            if (ship.MostThrust < 1) { ship.Throttle = 0; return; }

            // What pushes the ship besides its propellers is what they do not explain.
            if (!seen || Math.Abs(v.X - seenX) + Math.Abs(v.Z - seenZ) > 6) { (seenX, seenZ) = (v.X, v.Z); seen = true; }
            double ex = v.X - seenX, ez = v.Z - seenZ;
            seenX += (pushed * fx + otherX + Learns * ex) * dt; seenZ += (pushed * fz + otherZ + Learns * ez) * dt;
            otherX = GameMath.Clamp(otherX + LearnsPush * ex * dt, -.3, .3); otherZ = GameMath.Clamp(otherZ + LearnsPush * ez * dt, -.3, .3);

            // The push it takes to go as fast as it can still stop. A ship that keeps going round the place without coming to it takes it slower.
            if (far < 130) round += dt; else if (far > 200) round = 0;
            // In calm air that is not always enough to come to a quay. Then she stops altogether, and tries again from where she is.
            if (halting <= 0 && calm > 0 && round > GivesUp) { halting = Rests; Anew = true; }
            if (halting > 0 && ((halting -= dt) <= 0 || v.X * v.X + v.Z * v.Z < .09)) { halting = 0; round = 60; }
            double pace = halting > 0 ? 0 : Math.Min(Math.Min(Fastest, limit), Math.Sqrt(2 * Math.Min(Brakes, .3 * most) / (1 + Math.Max(0, round - 60) / GameMath.Lerp(Patience, CalmPatience, calm)) * Math.Max(0, far - 3)) + LastPace);
            double settles = GameMath.Lerp(Settles, CalmSettles, calm), cx = (ux * pace - v.X) / settles - otherX, cz = (uz * pace - v.Z) / settles - otherZ;

            // The bow lies towards the place when it is far and into the wind when it is near, and leans from there to the side it has to be pushed to.
            double away = GameMath.Clamp((far - 50) / 60, 0, 1), against = WindNear + (WindFar - WindNear) * away, lean = GameMath.Lerp(LeanNear + (LeanFar - LeanNear) * away, CalmLean, calm);
            double ax = ux * pace - against * wind.X, az = uz * pace - against * wind.Z, axis = ax * ax + az * az > .09 ? Math.Atan2(-az, ax) : bow;
            double ahead = cx * Math.Cos(axis) - cz * Math.Sin(axis), aside = -(cx * Math.Sin(axis) + cz * Math.Cos(axis));
            if (ahead > .01) along = 1; else if (ahead < -.03) along = -1;
            double off = Ship.Wrap(axis + GameMath.Clamp(Math.Atan2(aside * along, Math.Max(Math.Abs(ahead), .06)), -lean, lean) - bow), push = (cx * fx + cz * fz) / .8;

            // To swing round it needs a stream on the rudder, and one that does not change its mind. Full power waits until the bow is nearly there, or the ship would circle the place instead of coming to it.
            swinging = Math.Abs(off) > (swinging ? .1 - .05 * calm : GameMath.Lerp(.5, CalmSwing, calm));
            if (swinging)
            {
                if (Math.Abs(push) > SureOfWay) way = Math.Sign(push);
                double wash = Math.Min(Wash, .45 * most), room = wash + Math.Max(0, most - wash) * GameMath.Clamp((Math.Cos(off) - .6) / .4, 0, 1);
                push = way * Math.Max(Math.Min(way * push, room), wash * Math.Min(1, Math.Abs(off) / .6));
            }
            Steer(bow + off, dt); Thrust(GameMath.Clamp(push, -.5 * most, .9 * most) * kg, dt);
        }
    }
}
