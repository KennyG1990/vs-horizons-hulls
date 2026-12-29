using System;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    [Flags] public enum Holds { None = 0, Height = 1, Heading = 2, Speed = 4, Place = 8 }

    /// <summary>
    /// The clockwork beside the helm. It has two hands: one on the wheel, one on the steam valve, and moves them no further than the helmsman could.
    /// When the air does not carry the ship where it should go, the clockwork cannot either, and says so.
    /// </summary>
    public sealed partial class Steersman
    {
        readonly Ship ship;
        public double? Heading;                 // radians, towards port from east, as the ship's own Bearing
        public double? Speed;                   // through the air
        public Vec3d Place;
        double helm, valve, sideTrim;
        double offCourse, tooSlow, adrift;
        bool windy, fetching, turning, astern;

        public Steersman(Ship ship) => this.ship = ship;

        public Holds On => (Heading != null ? Holds.Heading : 0) | (Speed != null ? Holds.Speed : 0) | (Place != null ? Holds.Place : 0);
        /// <summary>The holds that have not managed for a while.</summary>
        public Holds Failing => (Heading != null && offCourse > 60 ? Holds.Heading : 0) | (Speed != null && tooSlow > 60 ? Holds.Speed : 0) | (Place != null && adrift > 90 ? Holds.Place : 0);

        public void Hold(Holds what)
        {
            if (what is Holds.Heading or Holds.Speed) Place = null;
            if (what == Holds.Heading) { Heading = Ship.Wrap(ship.Bearing + ship.Body.AngularVelocity.Y * 1.5); Begin(); }
            if (what == Holds.Speed) { Speed = ship.Airspeed; valve = GameMath.Clamp(ship.Thrust / Math.Max(1, ship.MostThrust), -.5, 1); sideTrim = 0; tooSlow = 0; }
            if (what != Holds.Place) return;
            Heading = Speed = null;
            Place = ship.Body.Position.Clone();
            Begin(); valve = 0; sideTrim = 0; adrift = 0; windy = fetching = turning = astern = false;
        }
        void Begin() { helm = 0; offCourse = 0; }

        public Holds Release(Holds what)
        {
            var was = On & what;
            if ((was & Holds.Heading) != 0) Heading = null;
            if ((was & Holds.Speed) != 0) Speed = null;
            if ((was & Holds.Place) != 0) Place = null;
            return was;
        }

        public void Work(double dt)
        {
            if (On == Holds.None) return;
            if (Place != null) { StayOver(dt); return; }
            if (Heading is { } h)
            {
                double off = Steer(h, dt);
                offCourse = Math.Abs(off) > .12 ? offCourse + dt : 0;
            }
            if (Speed is { } v)
            {
                double off = Push(v, dt);
                tooSlow = Math.Abs(off) > .6 ? tooSlow + dt : 0;
            }
        }

        /// <summary>Resets internal station-keeping integrators before a voyage hands terminal approach to <see cref="DriveTo"/>.</summary>
        internal void ResetDrive()
        {
            Begin(); valve = 0; sideTrim = 0; adrift = 0; windy = fetching = turning = astern = false;
        }

        /// <summary>Uses the steersman's proven wind-crabbed / still-air station-keeping controller to bring the ship smoothly onto <paramref name="target"/> without mutating player holds.</summary>
        internal void DriveTo(Vec3d target, double dt)
        {
            var saved = Place;
            Place = target;
            try { StayOver(dt, voyage: true); }
            finally { Place = saved; }
        }

        /// <summary>
        /// Turns the wheel towards a heading. A big ship takes a minute to get into a turn and as long to get out of it, so it never turns faster than its rudder can stop again on the way that is left.
        /// How strong the rudder is hangs on the ship and on the stream of air past it. What a steady side wind needs, it learns.
        /// </summary>
        double Steer(double to, double dt)
        {
            double off = Ship.Wrap(to - ship.Bearing), turning = ship.Turning;
            if (ship.IsHelicopter)
            {
                if (Math.Abs(off) < .25) helm = GameMath.Clamp(helm + off * .25 * dt, -.35, .35);
                double wantH = GameMath.Clamp(off * 1.8 - turning * 1.1 + helm, -1, 1);
                ship.Steer += GameMath.Clamp(wantH - ship.Steer, -2.5 * dt, 2.5 * dt);
                return off;
            }
            double power = GameMath.Clamp(ship.TurnPower, 1e-4, .3), flow = ship.RudderFlow;
            if (Math.Abs(off) < .2) helm = GameMath.Clamp(helm + off * .1 * dt, -.6, .6);
            double fast = Math.Sign(off) * Math.Min(.3, Math.Min(Math.Sqrt(1.1 * power * Math.Abs(off)), 2 * Math.Sqrt(power) * Math.Abs(off)));
            double want = GameMath.Clamp((fast - turning) / (3 * power) + helm, -1, 1) * GameMath.Clamp(flow / .3, -1, 1);
            ship.Steer += GameMath.Clamp(want - ship.Steer, -1.5 * dt, 1.5 * dt);
            return off;
        }

        /// <summary>A speed through the air. What it lacks says how hard the propellers have to push, and what the air takes at that speed, it learns. Least is a thrust it does not go below, ahead or astern.</summary>
        double Push(double speed, double dt, double least = 0)
        {
            double off = speed - ship.Airspeed;
            if (ship.IsHelicopter)
            {
                valve = GameMath.Clamp(valve + off * 0.06 * dt, -0.5, 0.8);
                double wantH = GameMath.Clamp(valve + off * 0.22, -0.75, 0.85);
                ship.Throttle += GameMath.Clamp(wantH - ship.Throttle, -2.2 * dt, 2.2 * dt);
                // Keep helicopter flight coordinated along heading (cancels tail-rotor lateral translating tendency while holding Speed).
                double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow);
                double rx = -fz, rz = fx;
                var vAir = ship.Body.LinearVelocity - ship.Body.Wind;
                double vRight = vAir.X * rx + vAir.Z * rz;
                sideTrim = GameMath.Clamp(sideTrim - vRight * 0.06 * dt, -0.45, 0.45);
                double wantR = GameMath.Clamp(sideTrim - vRight * 0.25, -0.55, 0.55);
                ship.AutoRoll += GameMath.Clamp(wantR - ship.AutoRoll, -2.5 * dt, 2.5 * dt);
                return off;
            }
            double most = ship.MostThrust;
            if (most < 1) { ship.Throttle = 0; return off; }
            double force = valve * most + ship.Moves * off / 8;
            if (force > -.5 * most && force < most || off * valve < 0) valve = GameMath.Clamp(valve + ship.Moves * off / 8 / most * .06 * dt, -.5, 1);
            if (least != 0 && force / least < 1) force = least; Thrust(force, dt); return off;
        }

        /// <summary>The valve for a thrust in newtons. A propeller takes seconds to get to its speed, so it opens further while the thrust is not there yet.</summary>
        void Thrust(double force, double dt)
        {
            double most = ship.MostThrust;
            if (most < 1) { ship.Throttle = 0; return; }
            double want = GameMath.Clamp(force / most, -.5, 1); want += GameMath.Clamp(2 * (want - ship.Thrust / most), -.4, .4);
            ship.Throttle += GameMath.Clamp(GameMath.Clamp(want, -.5, 1) - ship.Throttle, -.5 * dt, .5 * dt);
        }

        /// <summary>
        /// A ship over one spot in the wind flies forwards through the air as fast as the wind blows against it, leaning gently to cancel lateral drift.
        /// In moderate/strong wind (>= 2.1 m/s) it uses steady bow/stern wash while turning into the wind so it comes round quickly without drifting downwind.
        /// In light breeze (1.0..2.1 m/s) it pivots on the spot with gentle alternating wash so it does not blast off station (#35).
        /// </summary>
        void StayOver(double dt, bool voyage = false)
        {
            var at = ship.Body.Position; var wind = ship.Body.Wind; var v = ship.Body.LinearVelocity;
            double dx = at.X - Place.X, dz = at.Z - Place.Z, far = Math.Sqrt(dx * dx + dz * dz);
            adrift = far > 15 ? adrift + dt : 0;
            if (ship.IsHelicopter)
            {
                // Critically-damped 4-axis helicopter station-keeping / voyage guidance (kp=0.22..0.25, kv=0.32 -> zeta ~ 0.94, zero orbiting or windup).
                double maxSpd = voyage ? Math.Min(9.0, far * 0.22) : Math.Min(4.5, far * 0.25);
                double vxWant = far > 0.15 ? (-dx / far) * maxSpd : 0.0;
                double vzWant = far > 0.15 ? (-dz / far) * maxSpd : 0.0;
                double ex = vxWant - v.X, ez = vzWant - v.Z;
                double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow);
                double rx = -fz, rz = fx; // starboard unit vector
                double eFwd = ex * fx + ez * fz;
                double eRight = ex * rx + ez * rz;
                if (far <= 10.0)
                {
                    valve = GameMath.Clamp(valve + eFwd * 0.08 * dt, -0.55, 0.55);
                    sideTrim = GameMath.Clamp(sideTrim + eRight * 0.08 * dt, -0.55, 0.55);
                }
                else
                {
                    valve *= Math.Max(0, 1.0 - 0.8 * dt);
                    sideTrim = GameMath.Clamp(sideTrim + eRight * 0.04 * dt, -0.45, 0.45);
                }
                double wantP = GameMath.Clamp(valve + eFwd * 0.32, -0.80, 0.80);
                double wantR = GameMath.Clamp(sideTrim + eRight * 0.32, -0.75, 0.75);
                ship.Throttle += GameMath.Clamp(wantP - ship.Throttle, -2.5 * dt, 2.5 * dt);
                ship.AutoRoll += GameMath.Clamp(wantR - ship.AutoRoll, -2.5 * dt, 2.5 * dt);
                if (voyage && far > 6.0) Steer(Math.Atan2(-(-dz), -dx), dt);
                else ship.Steer = GameMath.Clamp(-ship.Turning * 1.1, -0.6, 0.6);
                return;
            }
            double blows = Math.Sqrt(wind.X * wind.X + wind.Z * wind.Z);
            bool wasWindy = windy;
            windy = blows > (windy ? .8 : 1);
            if (windy != wasWindy) { turning = fetching = astern = false; valve = 0; }
            if (!windy) { InStillAir(dx, dz, far, v, wind, dt, voyage); return; }

            double ux = wind.X / blows, uz = wind.Z / blows;
            double down = dx * ux + dz * uz, falls = v.X * ux + v.Z * uz, side = dz * ux - dx * uz, slides = v.Z * ux - v.X * uz;
            double quick = GameMath.Clamp(.6 * Math.Sqrt(ship.TurnPower), .008, .04);
            double back = quick * side * (1 + Math.Min(2, Math.Abs(side) / 15));
            double maxLean = voyage ? .55 : .35;
            double lean = GameMath.Clamp((back + 2.2 * slides) / blows, -maxLean, maxLean);
            double lx = -ux * Math.Cos(lean) + uz * Math.Sin(lean), lz = -uz * Math.Cos(lean) - ux * Math.Sin(lean);
            double intoHead = Math.Atan2(uz, -ux), wantHead = Math.Atan2(-lz, lx);
            double offWind = Ship.Wrap(intoHead - ship.Bearing), offWant = Ship.Wrap(wantHead - ship.Bearing);

            bool wasTurning = turning;
            // Light breeze (< 2.1 m/s, hysteresis to 2.3 while turning): on-spot alternating wash pivot prevents wide downwind swing and runaway blast while requiring offWant > 0.35 so crab+gusts never falsely trip it.
            turning = blows < (turning ? 2.3 : 2.1) && (turning ? Math.Abs(offWind) > .22 : (Math.Abs(offWind) > .42 && Math.Abs(offWant) > .35));
            if (turning)
            {
                Steer(intoHead, dt);
                double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow), goes = v.X * fx + v.Z * fz;
                double wantAlong = GameMath.Clamp(-.06 * (dx * fx + dz * fz), -.6, .6);
                // In a near-direct tailwind (> 126 deg off wind), favor forward prop wash over the rudder to turn out of the dead zone quickly; otherwise stay tight on station.
                bool tail = Math.Abs(offWind) > 2.2;
                if (!wasTurning) astern = tail ? goes > wantAlong + .35 : ((wind.X * fx + wind.Z * fz) > 0 || goes > wantAlong);
                else astern = tail ? (goes > wantAlong + .35 || (goes >= wantAlong - .05 && astern)) : (goes > wantAlong + .10 || (goes >= wantAlong - .10 && astern));
                double wash = GameMath.Clamp(.20 + .22 * Math.Abs(offWind), .24, .40);
                Thrust((astern ? -wash : wash) * ship.MostThrust, dt);
                return;
            }
            if (wasTurning) valve = ship.MostThrust > 1 ? GameMath.Clamp(ship.Thrust / ship.MostThrust, 0, .25) : 0;

            double off = Steer(wantHead, dt);
            double go = Math.Max(0, blows * Math.Cos(lean) + 3 * (falls + GameMath.Clamp(.035 * down, -2, 2)));
            bool stern = blows >= 2.1 && Math.Cos(off) < -.1;
            double turnNeed = GameMath.Clamp((Math.Abs(off) - .42) / .45, 0, 1);
            double least = blows >= 2.1 && turnNeed > 0 ? (stern ? -.3 : .3) * turnNeed * ship.MostThrust : 0;
            Push(stern ? -go : go * Math.Max(0, Math.Cos(off)), dt, least);
        }

        /// <summary>
        /// Without a steady wind to lean on, brake drift and compensate for any light breeze along the bow.
        /// When the ship has drifted off, pivot gently on the spot using small ahead/astern wash pulses and glide smoothly back.
        /// </summary>
        void InStillAir(double dx, double dz, double far, Vec3d v, Vec3d wind, double dt, bool voyage = false)
        {
            double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow), goes = v.X * fx + v.Z * fz, wF = wind.X * fx + wind.Z * fz;
            double pace = 0, tx = 0, tz = 0;
            fetching = far > (fetching ? 2 : 5);
            if (fetching)
            {
                double maxPace = voyage ? Math.Min(1.6, Math.Sqrt(2 * .03 * Math.Max(0, far - 1.5)) + .25) : Math.Min(.65, .035 * far);
                (pace, tx, tz) = (maxPace, -dx / far, -dz / far);
                bool ahead = tx * fx + tz * fz >= 0;
                double wantHead = Math.Atan2(-tz, tx) + (ahead ? 0 : Math.PI);
                double off;
                // Do not throw hard rudder into reverse braking wash while gliding ahead or pivoting during a voyage:
                // strong reverse slipstream on a stern rudder shoves a low-drag airship sideways off its approach corridor.
                if (voyage && ship.RudderFlow < -0.5 && (ahead || turning))
                {
                    off = Ship.Wrap(wantHead - ship.Bearing);
                    ship.Steer += GameMath.Clamp(-ship.Steer, -1.5 * dt, 1.5 * dt);
                }
                else
                    off = Steer(wantHead, dt);
                bool wasTurning = turning;
                double lo = voyage ? .06 : .14, hi = voyage ? .14 : .32;
                double perp = Math.Abs(dx * fz - dz * fx);
                turning = !(voyage && far < 25.0 && perp < 3.0) && Math.Abs(off) > (turning ? lo : hi);
                if (turning)
                {
                    astern = goes > .10 || (goes >= -.10 && astern);
                    double wash = (astern ? -.22 : .26) * ship.MostThrust;
                    Thrust(wash, dt);
                    return;
                }
                if (wasTurning) valve = 0;
            }
            else
            {
                if (turning) { turning = false; valve = 0; }
                double power = GameMath.Clamp(ship.TurnPower, 1e-4, .3);
                double want = GameMath.Clamp(-ship.Turning / (3 * power), -1, 1) * GameMath.Clamp(ship.RudderFlow / .3, -1, 1);
                ship.Steer += GameMath.Clamp(want - ship.Steer, -1.5 * dt, 1.5 * dt);
            }
            double wantGround = pace * (tx * fx + tz * fz);
            double wantAir = (wantGround - wF) + 1.4 * (wantGround - goes);
            double airCap = voyage ? 2.5 : 1.5;
            Push(GameMath.Clamp(wantAir, -airCap, airCap), dt, 0);
        }
    }
}
