using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>vs-horizons-hulls#48: what a helicopter lifts comes from the blades that were carved for it, and what else sits on its shaft works too.</summary>
    public sealed partial class Robot
    {
        /// <summary>Other blades on the same helicopter: how far they rise and how much they bow, in sixteenths of a block.</summary>
        void Reblade(Ship heli, int rise, double tip, double bow)
        {
            var sh = heli.Drive.All.First(s => s.HasSwash);
            foreach (var (at, side, hand) in sh.Rotors.ToList())
            {
                if (!sh.SwashHubs.Contains(at)) continue;
                var on = atlas.LivePos(heli.Body.Id, at.X, at.Y, at.Z); var hub = (HubEntity)sapi.World.BlockAccessor.GetBlockEntity(on);
                foreach (int arm in hub.Pieces.Select(p => p.Arm).Distinct().ToList()) hub.Cut(arm, 0);
                for (int k = 0; k < 4; k += 2) Board(on, side, k, 6, 14, 1, rise, Math.Sign(hand), tip, bow);
                hub.Fit(null);
            }
        }

        IEnumerable<double> HeliShapes()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); int groundY = ClearHelipad(sapi.World.BlockAccessor); yield return .2;
            // the same machine twice, hanging in the air at the same collective: once with flat boards, once with curved blades
            var got = new List<(double Most, double Now, double Watts)>();
            foreach (double bow in new[] { 0.0, 2.0 })
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45)); Reblade(heli, bow > 0 ? 3 : 0, bow > 0 ? 2 : 0, bow); var b = heli.Body; var place = b.Position.Clone();
                heli.ManualCollectiveOverride = .12; double sum = 0, watts = 0; int n = 0; void Pin() { Place(b, place); b.LinearVelocity = new Vec3d(); b.AngularVelocity = new Vec3d(); }
                Run(14, Pin); Run(2, () => { Pin(); sum += heli.SwashRotors[0].LastThrust / 9.81; watts += heli.HeliPowerWatts; n++; });
                got.Add((heli.MostRaised, sum / n, watts / n)); Clear(); yield return .1;
            }
            Check("a flat board lifts clearly less than a curved blade of the same size", got[0].Now > 100 && got[1].Now > got[0].Now * 1.4 && got[1].Most > got[0].Most * 1.1,
                $"at 7 degrees {got[0].Now:0} kg flat and {got[1].Now:0} curved, at most {got[0].Most:0} and {got[1].Most:0}, {got[0].Watts / 1000:0} and {got[1].Watts / 1000:0} kW");

            // a propeller where the tail rotor would be, on the shaft that turns the main rotor: with the stick at rest, and pushed all the way
            var two = new List<(double Thrust, double Watts, double Rotor, bool Lifts)>();
            foreach (int how in new[] { 0, 1, 2 })
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45)); var b = heli.Body;
                b.SetBlock(-7, 1, 1, null); b.SetBlock(-7, 1, 0, how > 0 ? "horizonshulls:propeller-east" : "horizonshulls:driveshaft-we"); Run(.2);
                heli = yard.Get(b.Id); var place = b.Position.Clone(); heli.ManualCollectiveOverride = .12; double thrust = 0, watts = 0, rotor = 0; int n = 0; void Pin() { Place(b, place); b.LinearVelocity = new Vec3d(); b.AngularVelocity = new Vec3d(); if (how > 1) heli.CyclicPitch = 1; }
                Run(14, Pin); Run(2, () => { Pin(); thrust += heli.Thrust; watts += heli.HeliPowerWatts; rotor += heli.SwashRotors.Count > 0 ? heli.SwashRotors[0].LastThrust : 0; n++; });
                two.Add((thrust / n, watts / n, rotor / n, heli.HasRotors)); Clear(); yield return .1;
            }
            string Told(int i) => $"{two[i].Thrust:0} N and {two[i].Watts / 1000:0.0} kW, the rotor {two[i].Rotor:0} N";
            Check("a propeller on the shaft of a helicopter pushes with the stick, takes its power, and rests when the stick does", two[0].Thrust == 0 && Math.Abs(two[1].Thrust) < 60 && two[1].Rotor > two[0].Rotor * .95 && two[2].Thrust > 600 && two[2].Watts > two[1].Watts * 1.1 && two[2].Rotor > two[0].Rotor * .8 && two.All(t => t.Lifts),
                $"without {Told(0)}; at rest {Told(1)}; pushed {Told(2)}");

            // a plain hub with blades in the same place turns whenever the rotor does, and what it takes the rotor has not got
            var most = new List<double>();
            foreach (bool plain in new[] { false, true })
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45)); var b = heli.Body;
                b.SetBlock(-7, 1, 1, null); b.SetBlock(-7, 1, 0, plain ? "horizonshulls:hub-west" : "horizonshulls:driveshaft-we"); Run(.2); heli = yard.Get(b.Id);
                if (plain) { var r = heli.Drive.All.First(q => q.HasSwash).Rotors.First(q => q.At.X == -7); var on = atlas.LivePos(b.Id, -7, 1, 0); for (int k = 0; k < 4; k += 2) Board(on, r.Side, k, 3, 12, 2, 9, Math.Sign(r.Hand)); ((HubEntity)sapi.World.BlockAccessor.GetBlockEntity(on)).Fit(null); }
                Run(2); most.Add(heli.MostRaised); Clear(); yield return .1;
            }
            Check("what a plain hub takes from the shaft the rotor cannot carry", most[1] > 0 && most[1] < most[0] * .97, $"at most {most[0]:0} kg without it and {most[1]:0} with it");

            // the lever held up, without anybody's help: it ends where the blades would stall
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45)); var b = heli.Body; var place = b.Position.Clone(); void Pin() { Place(b, place); b.LinearVelocity = new Vec3d(); b.AngularVelocity = new Vec3d(); }
                heli.Climb = 1; Run(8, Pin); heli.SetHeliManual(true); double top = 0, last = 0, seen = 0; Run(6, () => { Pin(); heli.Climb = 1; last = heli.SwashRotors[0].LastThrust; seen = heli.HeliCollective; top = Math.Max(top, last); });
                Check("the lever held up by hand does not go past the stall", heli.HeliManual && top > 1000 && last > top * .97, $"at the end {last:0} N of at most {top:0}, at {seen * 57.3:0.0} degrees"); Clear(); yield return .1;
            }

            // one tail rotor, and two that sit on the same shaft
            var held = new List<(double Turns, double Needs, int Tails)>();
            foreach (bool pair in new[] { false, true })
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45)); var b = heli.Body;
                b.SetBlock(-7, 1, 0, "horizonshulls:crossgear"); if (pair) b.SetBlock(-7, 1, -1, "horizonshulls:tailhub-north"); Run(.2); heli = yard.Get(b.Id); var sh = heli.Drive.All.First(q => q.HasSwash);
                foreach (var (at, side, hand) in sh.Rotors.ToList()) if (sh.TailHubs.Contains(at)) FitTailRotor(b, at.X, at.Y, at.Z, side, hand);
                Run(.2); var place = b.Position.Clone(); heli.ManualCollectiveOverride = .1; double turns = 0, needs = 0; int n = 0; void Pin() { Place(b, place); b.LinearVelocity = new Vec3d(); b.AngularVelocity = new Vec3d(); }
                Run(14, Pin); Run(1, () => { Pin(); turns += heli.TailRotors.Sum(t => t.LastThrust * t.LeverArm); needs += Math.Abs(heli.SwashRotors[0].LastTorque); n++; });
                held.Add((Math.Abs(turns / n), needs / n, heli.TailRotors.Count(t => Math.Abs(t.LastThrust) > 1))); Clear(); yield return .1;
            }
            Check("two tail rotors on one shaft share what one of them would have to hold", held[0].Tails == 1 && held[1].Tails == 2 && held.All(q => Math.Abs(q.Turns / q.Needs - 1) < .1), $"one holds {held[0].Turns:0} of {held[0].Needs:0} Nm, {held[1].Tails} hold {held[1].Turns:0} of {held[1].Needs:0}");
        }
    }
}
