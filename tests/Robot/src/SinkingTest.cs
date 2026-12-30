using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// snk: a balloon stops only as fast as her burners add heat. Let go while sinking, landing with the key held, and coming down at the end of a voyage: with three burners, with one, and with one in a
        /// balloon three times as large. snc: the same at ten degrees below zero with a balloon five times as large. There a ship that keeps
        /// her altitude correction while the key is held cannot stop from eight blocks up.
        /// </summary>
        IEnumerable<double> Sinking(bool cold = false)
        {
            var usual = celsius; if (cold) celsius = -10; int n = 0; var ba = sapi.World.BlockAccessor; var held = typeof(HorizonsHulls.Ship).GetProperty("HoldHeight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var (burners, grow) in new[] { (3, 1.0), (1, 1.0), (1, cold ? 1.7 : 1.5) })
            {
                Clear(); Calm(); Blow(_ => new Vec3d()); yield return .2;
                var s = Flyer(45, h.Surface, 0, grow); s.Climb = 1; Run(2); Up(s, 30);
                foreach (var p in s.Body.GetBlockPositions().Where(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner").Skip(burners).ToList()) s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-ebony");
                string ship = $"{burners} burner{(burners > 1 ? "s" : "")}, {s.Bags.Sum(b => b.Volume):0} blocks of hot air, {s.Mass:0} kg{(cold ? ", 10 degrees below zero" : "")}";
                // Up again, and quiet: every case begins the same way.
                IEnumerable<double> Settle(double above) { s.Climb = 0; held.SetValue(s, s.Body.Position.Y - s.Keel + above - s.Clearance(ba)); for (int i = 0; i < 60 && (i < 10 || Math.Abs(s.Clearance(ba) - above) > 1.5 || Math.Abs(s.Body.LinearVelocity.Y) > .1); i++) { Run(10, () => Keep(s)); yield return .02; } }

                foreach (int at in new[] { 40, 20, 8 })
                {
                    foreach (var w in Settle(at + 30)) yield return w;
                    s.Climb = -1; double t = 0; while (s.Clearance(ba) > at && t < 300) { Run(.25, () => Keep(s)); t += .25; }
                    double v = s.Body.LinearVelocity.Y, least = s.Clearance(ba); s.Climb = 0;
                    for (int i = 0; i < 40; i++) { Run(5, () => { Keep(s); if (++n % 5 == 0) least = Math.Min(least, s.Clearance(ba)); }); yield return .02; }
                    Check($"let go while sinking, {at} blocks up, she stops over the ground ({ship})", s.Flying && t < 300 && least > .5 && Math.Abs(s.Body.LinearVelocity.Y) < .15, $"sank {-v:0.00} a second after {t:0} s, came down to {least:0.0} blocks, and holds {s.Clearance(ba):0.0}");
                }

                foreach (var w in Settle(45)) yield return w;
                double low = 99, took = 0; held.SetValue(s, s.Body.Position.Y - s.Keel + 3 - s.Clearance(ba));
                for (int i = 0; i < 80; i++) { Run(5, () => { Keep(s); if (++n % 5 == 0) low = Math.Min(low, s.Clearance(ba)); }); if (took == 0 && Math.Abs(s.Clearance(ba) - 3) < 1 && Math.Abs(s.Body.LinearVelocity.Y) < .15) took = i * 5 + 5; yield return .02; }
                Check($"sent down to three blocks as at the end of a voyage, she does not touch down ({ship})", low > .5 && took > 0, $"lowest {low:0.0} blocks, there after {took:0} s");

                // Three blocks away: the steersman must not take a slow ship for one that is stuck. She is at her place long before she is down, and coming nearer would count as getting on.
                // Eighty blocks away: how fast she sinks while she flies.
                foreach (int away in new[] { 3, 80 })
                {
                    foreach (var w in Settle(56)) yield return w;
                    s.Body.SetPose(new Vec3d(h.O.X, s.Body.Position.Y, h.O.Z), s.Trip.UprightQuat(0)); s.Body.LinearVelocity = new Vec3d(); Run(2); double keel = s.Body.Position.Y - s.Keel, sec = 0;
                    var go = yard.GoThere(s.Body.Id, new Vec3d(h.O.X + away, keel - 42, h.O.Z), 0); double quick = 0, along = 0; void Watch() { var v = s.Body.LinearVelocity; if (v.Y < quick) (quick, along) = (v.Y, Math.Sqrt(v.X * v.X + v.Z * v.Z)); }
                    while (s.Trip.Running && sec < 500) { Run(1, Watch); if (++sec % 10 == 0) yield return .02; }
                    // Her engine hangs far below the balloon and pushes her up a little while it runs. When she has let out hot air for that, it is missing when the engine stops: the largest balloon with one burner loses five of the fourteen blocks then. Half of them have to be left.
                    bool arrived = s.Trip.State == HorizonsHulls.VoyageState.Arrived; double still = s.Body.LinearVelocity.Y, off = s.Body.Position.Y - s.Keel - keel + 42, least2 = 99, bump = 0;
                    for (int i = 0; i < 30; i++) { Run(5, () => { if (++n % 5 == 0) { double air = s.Clearance(ba); least2 = Math.Min(least2, air); if (air > .3) bump = s.Body.LinearVelocity.Y; } }); if (i % 4 == 0) yield return .02; if (least2 < .3) break; }
                    Check($"on a voyage to a place {away} blocks away and 42 lower she arrives and comes to rest up there, 14 over the ground ({ship})", go[0] == "underway" && arrived && least2 > 7, $"{string.Join("/", go)}, {s.Trip.State} {s.Trip.LastError} after {sec:0} s, {off:0.0} above it and sinking {-still:0.00}. Sank {-quick:0.00} at most, at {along:0.0} along. Afterwards {(least2 < .3 ? $"she came down to the ground at {-bump:0.00}" : $"never lower than {least2:0.0} over the ground")}");
                    s.Trip.CancelVoyage(); s.Man.Release(HorizonsHulls.Holds.Heading | HorizonsHulls.Holds.Speed | HorizonsHulls.Holds.Place); s.Body.LinearVelocity = new Vec3d(); s.Throttle = 0; s.Steer = 0;
                }
                s.Body.SetPose(new Vec3d(h.O.X + 45, s.Body.Position.Y, h.O.Z), s.Trip.UprightQuat(0)); Run(2);          // back over the open water: elsewhere the balloon may lie on the shore

                foreach (var w in Settle(40)) yield return w;
                double hard = 0, down = 0; s.Climb = -1; while (s.Flying && down < 300) { if (s.Clearance(ba) > .3) hard = s.Body.LinearVelocity.Y; Run(.25, () => Keep(s)); down += .25; if (down % 20 == 0) yield return .02; }
                s.Climb = 0; Check($"with the key held she comes down softly ({ship})", !s.Flying && hard > -.7, $"40 blocks in {down:0} s, {-hard:0.00} a second at the end{(s.Flying ? $", still {s.Clearance(ba):0.0} up, {s.Lift:0} of {s.Mass:0} kg carried by the air and {s.Body.SubmergedBlocks:0.00} blocks in the water, flame {s.Flame:0.00}, vent {s.Vent:0.00}, {Math.Sqrt(Math.Pow(s.Body.LinearVelocity.X, 2) + Math.Pow(s.Body.LinearVelocity.Z, 2)):0.0} along" : "")}");
            }
            celsius = usual; Blow(null); Clear();
        }
    }
}
