using System;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    public sealed partial class Steersman
    {
        // Found on the ship model of tools/station.py: 240 ships with weak and strong engines and rudders, in winds from 1 to 5 blocks a second, from every heading.
        const double HomePull = .00086, HomeBrake = .055, BrakeAcross = .77, HomeFastest = 5.95, SidePush = .57, IntoWind = 2.7, WashMost = .74, WashFrom = .8, WashFull = .44;
        double sleek = .0008;                   // what the air takes along the bow, for each kilogram that moves. Every ship learns her own
        double leftX, leftZ;                    // what gusts and a ship unlike the model leave over, learned slowly while she is close

        /// <summary>
        /// Keeps the ship over a place in the wind, and brings her back to it. A ship this heavy and this smooth keeps moving for minutes, so what counts is not how fast she flies but which way she is pushed.
        /// Towards the place, against the way she drifts, and against what the air does to her: the sum of these is what the propellers have to give, and there the bow goes. Over the place nothing is left but the wind, and the bow points into it.
        /// While she comes round she lies across the wind, which carries her off fastest that way. The propellers then run hard, since the rudder works only in their stream, ahead or astern, whichever pushes against the wind.
        /// </summary>
        void InWind(double dx, double dz, double far, double blows, Vec3d v, Vec3d wind, double dt)
        {
            double ux = wind.X / blows, uz = wind.Z / blows, bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow), heavy = Math.Max(1, ship.Moves), most = ship.MostThrust / heavy;
            if (most <= 0) { ship.Throttle = 0; Steer(Math.Atan2(uz, -ux), dt); return; }
            double rel = GameMath.Clamp(blows, .8, 6) / 2.5, pull = HomePull * Math.Pow(rel, .58), brake = HomeBrake * Math.Pow(rel, .06);

            // What she lacks, along the wind and across it. Across it she answers only by turning, so there she is asked more gently.
            double down = dx * ux + dz * uz, side = dz * ux - dx * uz, falls = v.X * ux + v.Z * uz, slides = v.Z * ux - v.X * uz;
            double home = Math.Min(pull * far, brake * HomeFastest) / Math.Max(far, .01), along = -home * down - brake * falls, across = -(home * side + brake * slides) * BrakeAcross;
            double asks = Math.Sqrt(along * along + across * across), can = .8 * most; if (asks > can) { along *= can / asks; across *= can / asks; }

            if (far < 25) { double learns = 5e-6 * rel * GameMath.Clamp(1 - Math.Sqrt(v.X * v.X + v.Z * v.Z) / .3, 0, 1) * dt; leftX = GameMath.Clamp(leftX - learns * dx, -.02, .02); leftZ = GameMath.Clamp(leftZ - learns * dz, -.02, .02); }
            double ax = along * ux - across * uz + leftX, az = along * uz + across * ux + leftZ;

            // What the air does already. Of its push from the side only a part, because that goes away as she turns.
            var air = ship.AllDrag * (1 / heavy); double fore = (v.X - wind.X) * fx + (v.Z - wind.Z) * fz, slows = air.X * fx + air.Z * fz, shoves = air.Z * fx - air.X * fz;
            if (Math.Abs(fore) > .6 && slows * fore < 0) sleek += (GameMath.Clamp(-slows / (fore * (Math.Abs(fore) + 4.5)), .0002, .004) - sleek) * Math.Min(1, dt / 10);
            shoves *= SidePush * Math.Pow(rel, -.58);
            double tx = ax - slows * fx + shoves * fz, tz = az - slows * fz - shoves * fx, hold = sleek * blows * (blows + 4.5) * IntoWind * Math.Pow(rel, -.45);
            double want = Math.Atan2(-(tz - uz * hold), tx - ux * hold), off = Ship.Wrap(want - bow), facing = Math.Cos(off);
            if (facing < .1 - .18 * (rel - 1)) astern = true; else if (facing > .52 * Math.Pow(rel, -.32)) astern = false;

            double wash = Math.Min(1, WashMost * Math.Pow(rel, .12)) * GameMath.Clamp((Math.Abs(off) - WashFrom) / WashFull, 0, 1) * most, push = (ax * fx + az * fz) / .8 - slows;          // her own push is a fifth weaker than on paper, what the air takes is measured
            push = astern ? Math.Min(push, -Math.Min(.5 * most, wash)) : Math.Max(push, wash);
            Steer(want, dt);
            Thrust(GameMath.Clamp(push, -.5 * most, .9 * most) * heavy, dt);
        }

        /// <summary>The same without a wind to lean on: see <see cref="Foresight"/>.</summary>
        void InStillAir(double dx, double dz, Vec3d v, Vec3d wind, double dt)
        {
            if (ship.MostThrust < 1) { ship.Throttle = 0; return; }
            var (steam, turn) = ahead.Next(() =>
            {
                double heavy = Math.Max(1, ship.Moves), most = ship.MostThrust / heavy, push = ship.Thrust / heavy, flow = Math.Abs(ship.RudderFlow), side = ship.RudderShove;
                if (Math.Abs(push) > .1 * most && flow > 1) streams += (GameMath.Clamp(flow / Math.Sqrt(Math.Abs(push)), 15, 200) - streams) * .2;
                var (swings, leans) = ship.Rocking;
                return new Foresight.Copy
                {
                    X = dx, Z = dz, VX = v.X, VZ = v.Z, Bow = ship.Bearing, Turning = ship.Turning, WindX = wind.X, WindZ = wind.Z, Valve = ship.Throttle, Spin = Math.Sign(push) * Math.Sqrt(Math.Min(1, Math.Abs(push) / most)),
                    Pitch = Math.Asin(GameMath.Clamp(ship.Forward.Y, -1, 1)) * GameMath.RAD2DEG, Swing = ship.Nodding * GameMath.RAD2DEG, Leans = leans, Swings = swings,
                    Most = most, Bite = .8 * ship.RudderBite, Aside = side, Stream = streams, Sleek = sleek
                };
            }, dt);
            ship.Throttle += GameMath.Clamp(steam - ship.Throttle, -.5 * dt, .5 * dt);
            ship.Steer += GameMath.Clamp(turn * (ship.RudderFlow < 0 ? -1 : 1) - ship.Steer, -1.5 * dt, 1.5 * dt);
        }
        readonly Foresight ahead = new();
        double streams = 58;                    // the stream behind the propellers at a push of one newton for each kilogram that moves, learned as they push
    }
}
