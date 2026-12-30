using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Physics;
using HorizonsHulls;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// frt: what the instruments make of the air outside, and three ships in one cold front: 16 degrees warmer within 56 seconds, which is 450 blocks at 8 blocks a second, and back again.
        /// Worked out before: with three burners the small balloon loses .1 blocks, one three times as large is on the ground at 4.1 a second, and with one burner at 5.0. Into the cold all of them hold their altitude.
        /// The check is not that they fly on, but that whoever steers reads it in time.
        /// </summary>
        IEnumerable<double> Fronts()
        {
            string N(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            // ---- density altitude: a standard day, a hot damp low, a cold high
            double Damp(double c, double hPa, double part) { double steam = part * 6.112 * Math.Exp(17.62 * c / (243.12 + c)); return (hPa - steam) * 100 / (287.05 * (c + 273.15)) + steam * 100 / (461.5 * (c + 273.15)); }
            double at0 = Outlook.DensityAltitude(Air.Density(15, 0)), at60 = Outlook.DensityAltitude(Air.Density(15 - .158 * 60, 60)), hot = Outlook.DensityAltitude(Damp(30, 985, .95)), cold = Outlook.DensityAltitude(Damp(-10, 1035, 0));
            Check("on a standard day density altitude is the altitude itself, in a hot damp low it is 39 at the sea, in a cold high -46", Math.Abs(at0) < .5 && Math.Abs(at60 - 60) < .5 && Math.Abs(hot - 39) < 2 && Math.Abs(cold + 46) < 2, $"at the sea {N(at0)}, at 60 {N(at60)}, hot damp low {N(hot)}, cold high {N(cold)}");
            Check("no air, no number", Outlook.DensityAltitude(0) == 0 && Outlook.DensityAltitude(double.NaN) == 0, $"{Outlook.DensityAltitude(0):0}");

            // ---- warmer or colder on the way
            var look = new Outlook(); for (int t = 0; t < 30; t++) look.Read(t, 15, 50); double worst = 0, felt = 15;
            for (double t = 30; t < 90; t += .15) { double up = 50 + 2 * Math.Clamp(t - 35, 0, 25); felt += (15 - .158 * (up - 50) - felt) * .15 / 4; look.Read(t, felt, up); worst = Math.Max(worst, Math.Abs(look.PerMinute)); }          // up at 2 a second for 25 seconds, the air around her four seconds behind
            look.Forget(); for (int t = 0; t < 30; t++) look.Read(t, 15, 50); double climbing = worst;
            look.Forget(); worst = 0; for (double t = 0; t < 40; t += .15) { double down = 80 - 2 * t; look.Read(t, 15 - .158 * (down + 2 * 4 - 50), down); worst = Math.Max(worst, Math.Abs(look.PerMinute)); }          // somebody takes the helm while she sinks at 2 a second
            Check("whoever takes the helm while she sinks is told of no front", worst < Outlook.Fast, $"at most {N(worst)} degrees a minute");
            look.Forget(); for (int t = 0; t < 5; t++) look.Read(t, 10 + t, 50); double few = look.PerMinute; for (int t = 5; t < 30; t++) look.Read(t, 10 + t * 16 / 56.0, 50); look.Forget();
            for (int t = 0; t < 30; t++) look.Read(t, 10 + t * 16 / 56.0, 50); double front = look.PerMinute; for (int t = 30; t < 60; t++) look.Read(t, 10 + 30 * 16 / 56.0, 50); double past = look.PerMinute;
            for (int t = 60; t < 90; t++) look.Read(t, 20 - t * 16 / 56.0, 50); double colder = look.PerMinute;
            Check("climbing through steady weather is no change, a front of 16 degrees in 56 seconds is 17 a minute, and behind it all is quiet", Math.Abs(climbing) < .3 && few == 0 && Math.Abs(front - 17.1) < .3 && Math.Abs(past) < .05 && Math.Abs(colder + 17.1) < .3, $"climbing {N(climbing)}, after five seconds {N(few)}, in the front {N(front)}, behind it {N(past)}, the other way {N(colder)}");

            // ---- three ships in a front
            var usual = celsius; var ba = sapi.World.BlockAccessor; double sim = 0; var aloft = typeof(Ship).GetProperty("HoldHeight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var (burners, grow, holds) in new[] { (3, 1.0, true), (3, 1.5, false), (1, 1.5, false) })
            {
                celsius = 14; Clear(); Calm(); yield return .2;
                var s = Flyer(45, h.Surface, 0, grow); s.Climb = 1; Run(2); Up(s, 60);
                foreach (var p in s.Body.GetBlockPositions().Where(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner").Skip(burners).ToList()) s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-ebony");
                if (burners == 1) s.Body.SetBlock(3, 1, 1, "horizonshulls:alarmbell-north");
                string ship = $"{burners} burner{(burners > 1 ? "s" : "")}, {s.Bags.Sum(b => b.Volume):0} blocks of hot air";
                s.Climb = 0; for (int i = 0; i < 60; i++) { Run(5, () => Keep(s)); if (i % 4 == 0) yield return .02; if (i > 8 && Math.Abs(s.Body.LinearVelocity.Y) < .02) break; }

                double keel = s.Body.Position.Y - s.Keel, shown = Outlook.DensityAltitude(s.Body.AirDensity, s.Body.Position.Y, keel), over = keel - sapi.World.SeaLevel;
                Check($"one degree colder than a standard day the instrument shows 1.4 blocks less than the altimeter ({ship})", s.Flying && Math.Abs(shown - over + 1.4) < 1.6, $"{N(shown)} at {N(over)}, her middle {N(s.Keel)} above the keel");

                // Whoever lets go of the key while she sinks comes to rest by herself, with few burners after a long way. That is no emergency.
                {
                    s.Climb = -1; double start = s.Body.Position.Y; int down = 0; while (s.Body.Position.Y > start - 20 && down < 200) { Run(1, () => Keep(s)); if (++down % 10 == 0) yield return .02; }
                    double sank = s.Body.LinearVelocity.Y; s.Climb = 0; bool cried = false; int full = 0; for (int i = 0; i < 180; i++) { Run(1, () => Keep(s)); cried |= s.Overcome; if (s.Flame > .97 && s.Body.LinearVelocity.Y < -.15) full++; if (i % 10 == 0) yield return .02; }
                    Check($"coming to rest after a descent the helm says nothing ({ship})", sank < -.2 && !cried && Math.Abs(s.Body.LinearVelocity.Y) < .15 && s.Clearance(ba) > 5, $"20 blocks in {down} s, then {-sank:0.00} a second, {full} s with the flame full and sinking, three minutes later {-s.Body.LinearVelocity.Y:0.00}, {N(s.Clearance(ba))} over the ground");
                    aloft.SetValue(s, start - s.Keel); for (int i = 0; i < 100 && (i < 4 || Math.Abs(s.Body.Position.Y - start) > 1 || Math.Abs(s.Body.LinearVelocity.Y) > .02); i++) { Run(5, () => Keep(s)); if (i % 4 == 0) yield return .02; }
                }

                foreach (bool warmer in new[] { false, true })
                {
                    double from = celsius.Value, to = warmer ? 14 : -2, y0 = s.Body.Position.Y, low = y0, steep = 0, hit = 0; look.Forget(); double seenAt = -1, seenLoss = 0, saidAt = -1, saidLoss = 0, groundAt = -1; bool rang = false;
                    for (int t = 0; t < 240; t++)
                    {
                        celsius = from + (to - from) * Math.Min(1, t / 56.0); Run(1, () => Keep(s)); sim += 1; yard.StepAlarms(1, sim, emitSound: false); if (t % 10 == 0) yield return .02;
                        double y = s.Body.Position.Y, v = s.Body.LinearVelocity.Y; look.Read(t, s.Body.OutsideCelsius, y); low = Math.Min(low, y); steep = Math.Min(steep, v);
                        if (seenAt < 0 && look.PerMinute * (warmer ? 1 : -1) > Outlook.Fast) (seenAt, seenLoss) = (t, y0 - y);
                        if (saidAt < 0 && s.Overcome) (saidAt, saidLoss) = (t, y0 - y);
                        rang |= s.Overcome && s.Alarm.Level == AlarmLevel.Danger && s.Alarm.Cause == AlarmCause.Lift;
                        if (s.Clearance(ba) > .5) hit = v; else { groundAt = t; break; }
                    }
                    string log = $"instrument after {seenAt:0} s with {N(seenLoss)} blocks lost, helm {(saidAt < 0 ? "says nothing" : $"after {saidAt:0} s with {N(saidLoss)} lost")}, {(groundAt < 0 ? $"lost {N(y0 - low)} at most, sank {-steep:0.00} at most" : $"on the ground after {groundAt:0} s at {-hit:0.00}")}, {s.Celsius:0} degrees in the balloon, flame {s.Flame:0.00}";
                    if (!warmer || holds) Check($"into {(warmer ? "warm" : "cold")} air she holds her altitude, and the helm does not cry wolf ({ship})", groundAt < 0 && y0 - low < 1.5 && saidAt < 0 && seenAt >= 0 && seenAt < 25, $"{log}");
                    else Check($"into warm air she cannot hold it: the instrument shows it before she has lost three blocks, the helm says so with half her altitude left{(burners == 1 ? ", and the bell rings" : "")} ({ship})", groundAt > 0 && seenAt >= 0 && seenLoss < 3 && saidAt > 0 && saidLoss < 30 && groundAt - saidAt > 5 && (burners > 1 || rang), $"{log}");
                    if (groundAt >= 0) break;
                    for (int i = 0; i < 24; i++) { Run(5, () => Keep(s)); if (i % 4 == 0) yield return .02; }
                }
            }
            // ---- two engines on one burner, at full steam. By the sum they lift her by 13 to 15 blocks, run at four tenths after that, and when they stop she sinks by less than one. Before the engines were eased ten seconds ahead it was 22.
            {
                celsius = 14; Clear(); Calm(); yield return .2; var s = Flyer(45, h.Surface, 0, 1.5); s.Climb = 1; Run(2); Up(s, 40);
                foreach (var p in s.Body.GetBlockPositions().Where(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner").Skip(1).ToList()) s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-ebony");
                // One propeller takes no more than one engine gives: with two on it the shaft is at its fastest. So the second engine gets a propeller of its own on the same shaft.
                double one = s.MostThrust; var first = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:engine-")); string gears = s.Body.GetBlockCode(first.X - 1, first.Y, first.Z);
                void Put(int x, int y, string code) => s.Body.SetBlock(first.X + x, first.Y + y, first.Z, code); Put(-1, 0, "horizonshulls:crossgear"); Put(-2, 0, "horizonshulls:engine-west"); Put(-4, 3, "horizonshulls:propeller-east");
                // With one burner left she would run on for a hundred blocks. She is stopped by hand, holds the altitude she is at, and lies still there before the engines start.
                s.Body.LinearVelocity = new Vec3d(); s.Climb = 0; double still = 0; for (int i = 0; i < 160 && still < 30; i++) { Run(5, () => Keep(s)); still = Math.Abs(s.Body.LinearVelocity.Y) < .02 && Math.Abs(s.Body.Position.Y - s.Keel - s.HeldHeight) < .5 ? still + 5 : 0; if (i % 4 == 0) yield return .02; }
                int engines = s.Drive.All.Sum(d => d.Engines.Count); double two = s.MostThrust, y0 = s.Body.Position.Y, high = 0, eased = 1; s.SetSteam(1); for (int i = 0; i < 360; i++) { Run(1, () => Keep(s)); high = Math.Max(high, s.Body.Position.Y - y0); eased = Math.Min(eased, s.Eased); if (i % 10 == 0) yield return .02; }
                double held = s.Body.Position.Y - y0, low = held; s.SetSteam(0); for (int i = 0; i < 150; i++) { Run(1, () => Keep(s)); low = Math.Min(low, s.Body.Position.Y - y0); if (i % 10 == 0) yield return .02; }
                Check("two engines on one burner do not carry her off, and when they stop she does not fall", engines == 2 && two > 1.5 * one && high is > 1.5 and < 16 && eased < .9 && still >= 30 && Math.Abs(held) < 4 && low > -4, $"{(still < 30 ? "she never lay still before that, " : "")}{engines} engines on {s.Drive.All.Count(d => d.Engines.Count > 0)} shaft with {s.Drive.All.Sum(d => d.Propellers.Count)} propellers, built onto {gears}, with {two / 1000:0.0} kN, one had {one / 1000:0.0}; {N(high)} blocks up at most, eased to {eased:0.00}, after six minutes {N(held)}, engines off {N(low)} at the lowest");
            }
            celsius = usual; Blow(null); Clear();
        }
    }
}
