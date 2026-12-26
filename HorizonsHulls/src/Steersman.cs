using System;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    [Flags] public enum Holds { None = 0, Height = 1, Heading = 2, Speed = 4, Place = 8 }

    /// <summary>
    /// The clockwork beside the helm. It has two hands: one on the wheel, one on the steam valve, and moves them no further than the helmsman could.
    /// When the air does not carry the ship where it should go, the clockwork cannot either, and says so.
    /// </summary>
    public sealed class Steersman
    {
        readonly Ship ship;
        public double? Heading;                 // radians, towards port from east, as the ship's own Bearing
        public double? Speed;                   // through the air
        public Vec3d Place;
        double helm, valve;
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
            if (what == Holds.Speed) { Speed = ship.Airspeed; valve = ship.Thrust / Math.Max(1, ship.MostThrust); tooSlow = 0; }
            if (what != Holds.Place) return;
            Heading = Speed = null;
            Place = ship.Body.Position.Clone();
            Begin(); valve = 0; adrift = 0; windy = fetching = turning = astern = false;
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

        /// <summary>
        /// Turns the wheel towards a heading. A big ship takes a minute to get into a turn and as long to get out of it, so it never turns faster than its rudder can stop again on the way that is left.
        /// How strong the rudder is hangs on the ship and on the stream of air past it. What a steady side wind needs, it learns.
        /// </summary>
        double Steer(double to, double dt)
        {
            double off = Ship.Wrap(to - ship.Bearing), turning = ship.Body.AngularVelocity.Y, power = GameMath.Clamp(ship.TurnPower, 1e-4, .3), flow = ship.RudderFlow;
            if (Math.Abs(off) < .2) helm = GameMath.Clamp(helm + off * .1 * dt, -.6, .6);
            double fast = Math.Sign(off) * Math.Min(.3, Math.Min(Math.Sqrt(1.1 * power * Math.Abs(off)), 2 * Math.Sqrt(power) * Math.Abs(off)));
            double want = GameMath.Clamp((fast - turning) / (2 * power) + helm, -1, 1) * GameMath.Clamp(flow / .3, -1, 1);
            ship.Steer += GameMath.Clamp(want - ship.Steer, -1.5 * dt, 1.5 * dt);
            return off;
        }

        /// <summary>A speed through the air. What it lacks says how hard the propellers have to push, and what the air takes at that speed, it learns. Least is a thrust it does not go below, ahead or astern.</summary>
        double Push(double speed, double dt, double least = 0)
        {
            double off = speed - ship.Airspeed, most = Math.Max(1, ship.MostThrust), force = valve * most + ship.Moves * off / 8;
            if (force > -.5 * most && force < most || off * valve < 0) valve = GameMath.Clamp(valve + ship.Moves * off / 8 / most * .06 * dt, -.5, 1);
            if (least != 0 && force / least < 1) force = least; Thrust(force, dt); return off;
        }

        /// <summary>The valve for a thrust in newtons. A propeller takes seconds to get to its speed, so it opens further while the thrust is not there yet.</summary>
        void Thrust(double force, double dt)
        {
            double most = Math.Max(1, ship.MostThrust), want = GameMath.Clamp(force / most, -.5, 1); want += GameMath.Clamp(2 * (want - ship.Thrust / most), -.4, .4);
            ship.Throttle += GameMath.Clamp(GameMath.Clamp(want, -.5, 1) - ship.Throttle, -.5 * dt, .5 * dt);
        }

        /// <summary>
        /// A ship over one spot in the wind is a ship flying forwards through the air as fast as the wind blows against it. So the bow looks into the wind and leans a little to the side when the spot lies there: then the wind
        /// carries the ship across by itself, no faster than the rudder can follow. The propeller gives what the wind takes, and more when the ship has fallen back. While the stern still looks into the wind it does the same astern.
        /// </summary>
        void StayOver(double dt)
        {
            var at = ship.Body.Position; var wind = ship.Body.Wind; var v = ship.Body.LinearVelocity; double blows = Math.Sqrt(wind.X * wind.X + wind.Z * wind.Z), dx = at.X - Place.X, dz = at.Z - Place.Z, far = Math.Sqrt(dx * dx + dz * dz);
            adrift = far > 15 ? adrift + dt : 0; windy = blows > (windy ? .8 : 1);
            if (!windy) { InStillAir(dx, dz, far, v, dt); return; }
            double ux = wind.X / blows, uz = wind.Z / blows, down = dx * ux + dz * uz, falls = v.X * ux + v.Z * uz, side = dz * ux - dx * uz, slides = v.Z * ux - v.X * uz;
            double quick = GameMath.Clamp(.6 * Math.Sqrt(ship.TurnPower), .008, .04), back = quick * side * (1 + Math.Min(2, Math.Abs(side) / 15)), lean = GameMath.Clamp((back + 2 * slides) / blows, -.35, .35), lx = -ux * Math.Cos(lean) + uz * Math.Sin(lean), lz = -uz * Math.Cos(lean) - ux * Math.Sin(lean);
            double off = Steer(Math.Atan2(-lz, lx), dt), go = Math.Max(0, blows * Math.Cos(lean) + 3 * (falls + GameMath.Clamp(.035 * down, -2, 2))); bool stern = Math.Cos(off) < -.1;
            // A rudder needs a stream of air to work, so while the ship turns the propeller never stops.
            Push(stern ? -go : go * Math.Max(0, Math.Cos(off)), dt, Math.Abs(off) > .3 ? (stern ? -.3 : .3) * ship.MostThrust : 0);
        }

        /// <summary>
        /// Without a wind to lean on, a few blocks off are near enough: it only takes the speed off. When the ship has drifted too far it points its bow or its stern back there, whichever is nearer. It turns on the spot as captains do in a
        /// harbour, ahead and astern by turns, with the rudder put over each time, and then goes back slowly.
        /// </summary>
        void InStillAir(double dx, double dz, double far, Vec3d v, double dt)
        {
            double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow), goes = v.X * fx + v.Z * fz, pace = 0, tx = 0, tz = 0; fetching = far > (fetching ? 2 : 6); valve = 0;
            if (fetching)
            {
                (pace, tx, tz) = (Math.Min(.5, .015 * far), -dx / far, -dz / far); bool ahead = tx * fx + tz * fz >= 0; double off = Steer(Math.Atan2(-tz, tx) + (ahead ? 0 : Math.PI), dt); turning = Math.Abs(off) > (turning ? .12 : .3);
                if (turning) { astern = goes > .15 || goes >= -.15 && astern; ship.Throttle += GameMath.Clamp((astern ? -.5 : .8) - ship.Throttle, -.6 * dt, .6 * dt); return; }
            }
            else { double power = GameMath.Clamp(ship.TurnPower, 1e-4, .3), want = GameMath.Clamp(-ship.Body.AngularVelocity.Y / (2 * power), -1, 1) * GameMath.Clamp(ship.RudderFlow / .3, -1, 1); ship.Steer += GameMath.Clamp(want - ship.Steer, -1.5 * dt, 1.5 * dt); }
            Thrust(((pace * tx - v.X) * fx + (pace * tz - v.Z) * fz) * ship.Moves / 8, dt);
        }
    }
}
