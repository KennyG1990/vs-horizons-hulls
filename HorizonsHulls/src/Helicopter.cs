using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>Automatically detected helicopter rotorcraft configuration inferred strictly from physical block layout.</summary>
    public enum HeliLayout
    {
        None = 0,
        SingleRotor = 1,
        TandemChinook = 2,
        Coaxial = 3,
        MultiRotor = 4
    }

    /// <summary>
    /// Closed-form O(1)-per-rotor helicopter aerodynamics, Tip-Path-Plane (a0, a1, b1) blade flapping with true
    /// 90-degree gyroscopic phase lag, sub-clamped rigid-body gyroscopic precession -(Omega x L), Effective Translational
    /// Lift (ETL), Vortex Ring State (VRS) + Vuichard recovery, RPM droop/governor, overrunning freewheel clutch
    /// autorotation, automatic Single-Rotor / Tandem Chinook / Coaxial control mixing, and belly sling-hook airlift.
    /// </summary>
    public sealed partial class Ship
    {
        public const string SlingTag = "horizonshulls.sling";
        public const string HeliModeTag = "horizonshulls.heliman";

        /// <summary>Maximum Tip-Path-Plane disc tilt before mast-bump stops (18 degrees).</summary>
        public const double MaxDiscTiltRad = 18.0 * GameMath.DEG2RAD;
        /// <summary>Fraction of rigid-wheel rotor angular momentum transmitted directly through an articulated flapping-hinge mast (real semi-rigid/articulated rotors transmit ~15-20% directly; the rest manifests via TPP flapping).</summary>
        public const double GyroCoupling = 0.18;
        /// <summary>Maximum cyclic command pitch authority (18 degrees).</summary>
        const double MaxCyclicRad = 18.0 * GameMath.DEG2RAD;
        const double MinCollectiveRad = -0.035; // -2.0 deg (autorotation spin-up)
        const double MaxCollectiveRad = 0.42;   // +24.0 deg (max climb / high-altitude / autorotation flare)
        const double BladeLiftSlope = 5.7;      // for how fast the disc follows (Lock number) only: what the blades lift comes from their sections
        const double SteamThermalEff = 0.12;    // compact wood-fired aircraft boiler + reciprocating steam thermal efficiency (~12%)

        /// <summary>Precomputed O(1) flapping/Lock/inertia constants and live TPP state for one swashplate hub.</summary>
        public sealed class HeliRotor
        {
            public BlockPos At;
            public BlockFacing Side;
            public double Hand;
            public string ShaftKey;
            public int SpecVersion = -1;
            // Precomputed once per HubEntity.Version change (0 per-blade loops in flight)
            public double Radius, Area, Inertia, BladeInertia, AvgChord, Solidity, LockNumber, NominalTipSpeed, NominalOmega;
            public int BladeCount;
            /// <summary>The blades as they were carved, and the collective at which they push hardest just now. Zero: not looked for yet.</summary>
            public RotorShape Shape;
            public double BestPitch;
            // Body-frame offsets relative to CoM
            public double ForeOffset, SideOffset, UpOffset;
            // Live Tip-Path-Plane (TPP) scalar state (rad)
            public double A0, A1, B1, Collective;
            // Diagnostic outputs
            public double LastThrust, LastTorque, LastVrs, LastEtl, LastStall, LastMu;
        }

        /// <summary>Cached anti-torque variable-pitch tail rotor hub.</summary>
        public sealed class HeliTail
        {
            public BlockPos At;
            public BlockFacing Side;
            public double Hand;
            public string ShaftKey;
            public double LeverArm; // signed distance along Bow from CoM (negative = aft)
            /// <summary>How much of its push goes to the right of the ship: 1, -1, or nothing for a hub that looks ahead or astern.</summary>
            public double ToRight;
            /// <summary>The pitch at which its blades push hardest, towards where the hub looks and the other way, in radians. Beyond it they stall, so the pedals stop there.</summary>
            public double Most, Least;
            internal int SpecVersion = -1;
            /// <summary>The push to the right in newtons, and the pitch of the blades in degrees.</summary>
            public double LastThrust, LastPitch;
        }

        readonly List<HeliRotor> heliSwash = new();
        readonly List<HeliTail> heliTails = new();
        static double TailArm(HeliTail t) => Math.Max(1.5, Math.Abs(t.LeverArm));
        /// <summary>How much of its whole pitch a full pedal turns the tail rotor.</summary>
        const double PedalTurns = .75;
        /// <summary>Where the governor stops raising the lever because the tail rotor could not hold the nose any more.</summary>
        double heliTailStop = MaxCollectiveRad;
        /// <summary>The tail rotor is near its stop: it has hardly anything left to hold the nose with.</summary>
        public bool TailAtStop { get; private set; }
        /// <summary>How far the blades of the propellers on a rotor's shaft are turned to push ahead, from -1 to 1.</summary>
        double heliBite;
        readonly List<BlockPos> slingCells = new();
        readonly HashSet<(int X, int Y, int Z)> disabledEngines = new();
        readonly Dictionary<string, double> heliGovInts = new();

        public HeliLayout HelicopterLayout { get; private set; } = HeliLayout.None;
        public bool IsHelicopter => HelicopterLayout != HeliLayout.None;
        public bool HasSkids { get; private set; }
        public bool HasSling => slingCells.Count > 0;
        public IReadOnlyList<HeliRotor> SwashRotors => heliSwash;
        public IReadOnlyList<HeliTail> TailRotors => heliTails;

        // Pilot & autopilot helicopter flight controls
        /// <summary>Longitudinal cyclic command in [-1, 1] (+1 forward / W, -1 aft / S).</summary>
        public double CyclicPitch;
        /// <summary>Lateral cyclic command in [-1, 1] (+1 right / E, -1 left / Q).</summary>
        public double CyclicRoll;
        /// <summary>Anti-torque yaw pedal command in [-1, 1] (+1 yaw left / A, -1 yaw right / D).</summary>
        public double Pedal;
        /// <summary>Lateral cyclic command produced by Steersman / Voyage 4-axis station-keeping.</summary>
        internal double AutoRoll;
        /// <summary>Manual cyclic cruise trim (Ctrl+WASD/QE in Full Manual mode).</summary>
        public double TrimPitch, TrimRoll;
        /// <summary>False = Stabilized Assist (default Bell/Hiller attitude stabilization); True = Full Manual raw cyclic.</summary>
        public bool HeliManual { get; private set; }
        /// <summary>When true, all helicopter shaft engines produce zero torque (for autorotation testing / fuel cut).</summary>
        public bool EngineCut;
        /// <summary>Direct collective override (NaN = normal Climb/Assist control; finite rad = explicit collective pitch).</summary>
        public double ManualCollectiveOverride = double.NaN;

        // Optional raw azimuthal cyclic test hook (bypasses mechanical 90-deg swashplate phase advance to verify pure 90-deg lag).
        bool rawSwashTestActive;
        double rawTheta1c, rawTheta1s;

        // Live helicopter telemetry (0 extra packets: published on Body signals + HelmStatus)
        public double HeliRpmFrac { get; private set; }
        public double HeliTorqueFrac { get; private set; }
        public double HeliCollective { get; private set; } = 0.08;
        public double HeliPowerWatts { get; private set; }
        public double HeliThermalWatts => HeliPowerWatts / SteamThermalEff;
        public double TotalHeliThermalJoules { get; private set; }
        public double TotalBalloonThermalJoules { get; private set; }
        public bool HeliVrsWarning { get; private set; }
        public Vec3d LastGyroTorque { get; private set; } = new();
        public Guid SlingRopeId { get; private set; }
        public bool SlingAttached => SlingRopeId != Guid.Empty && atlas?.GetRope(SlingRopeId) != null;

        double heliPitchTrimInt, heliRollTrimInt, heliColTrimInt;
        double heliAltHold = double.NaN;
        /// <summary>The most the governor lowers the lever at once in the air. Taken down hard at little speed she would sink into her own downwash, and in that ring the rotor does not catch her any more.</summary>
        const double Unload = .05;
        double heliWashLevel;
        double heliSignalA0, heliSignalA1, heliSignalB1;

        // Per-tick shared helicopter control & multi-shaft accumulators (zero per-tick heap allocations)
        Vec3d heliFwdW = new(), heliRightW = new(), heliUpW = new(), heliOmegaW = new();
        double heliPRate, heliQRate, heliRRate, heliMaxGyroPerRotor;
        double heliEffPitchCmd, heliEffRollCmd, heliEffPedal;
        double heliMidFore, heliHalfForeSpan = 1.0;
        double heliAccumPower, heliAccumA0, heliAccumA1, heliAccumB1, heliAccumWash, heliAccumRpmSum, heliAccumTorqueMax, heliAccumValveMax;
        Vec3d heliAccumGyro = new();
        bool heliAccumVrs;
        int heliActiveShafts, heliActiveSwash;

        /// <summary>
        /// Analytical 90-degree gyroscopic phase lag mapping cyclic blade pitch (theta1c at aft psi=0, theta1s at advancing side psi=90)
        /// to Tip-Path-Plane disc tilt (a1 forward, b1 starboard). Max upward flap occurs 90 degrees AFTER max pitch in spin direction.
        /// </summary>
        public static void CyclicToFlap(double theta1c, double theta1s, int spinSign, out double a1, out double b1)
        {
            // Pitch peak at advancing side (psi=90, +theta1s) -> max upward flap 90 deg later at nose (psi=180) -> disc tilts aft (-a1).
            // Pitch peak at aft (psi=0, +theta1c) -> max upward flap 90 deg later at advancing side (psi=90) -> disc tilts toward retreating side (-spinSign * b1).
            a1 = -theta1s;
            b1 = -spinSign * theta1c;
        }

        /// <summary>Toggles Stabilized Assist vs Full Manual helicopter flight mode (persisted in body tag).</summary>
        public void SetHeliManual(bool manual)
        {
            HeliManual = manual;
            Body.SetTag(HeliModeTag, manual ? "1" : null);
            if (!manual) { TrimPitch = 0; TrimRoll = 0; }
        }

        /// <summary>Sets hands-off cruise cyclic trim from current cyclic input (Full Manual mode).</summary>
        public void CaptureHeliTrim()
        {
            TrimPitch = GameMath.Clamp(TrimPitch + CyclicPitch * 0.5, -0.75, 0.75);
            TrimRoll = GameMath.Clamp(TrimRoll + CyclicRoll * 0.5, -0.75, 0.75);
        }

        /// <summary>Disables or re-enables a specific engine block (for twin-engine 1-engine-out clutch verification).</summary>
        public void SetEngineDisabled(BlockPos cell, bool disabled)
        {
            if (cell == null) return;
            var k = (cell.X, cell.Y, cell.Z);
            if (disabled) disabledEngines.Add(k);
            else disabledEngines.Remove(k);
        }

        /// <summary>Applies raw swashplate cyclic pitch (theta1c at aft, theta1s at advancing side) without mechanical 90-deg advance (for phase-lag tests).</summary>
        public void SetRawCyclicTest(bool active, double theta1c = 0, double theta1s = 0)
        {
            rawSwashTestActive = active;
            rawTheta1c = theta1c;
            rawTheta1s = theta1s;
        }

        void RestoreHeliTags()
        {
            if (Body.Tags.TryGetValue(HeliModeTag, out var hm) && hm == "1") HeliManual = true;
            if (Body.Tags.TryGetValue(SlingTag, out var sid) && Guid.TryParse(sid, out var rid)) SlingRopeId = rid;
        }

        /// <summary>Rebuilds cached helicopter layout and rotor descriptors whenever Body.BlocksVersion changes (0.000 ms in flight).</summary>
        void RefreshHelicopter(List<BlockPos> slings, bool skids)
        {
            HasSkids = skids;
            slingCells.Clear();
            slingCells.AddRange(slings);

            var prevStates = new Dictionary<(int, int, int), (double A0, double A1, double B1, double Col)>(heliSwash.Count);
            for (int i = 0; i < heliSwash.Count; i++)
            {
                var r = heliSwash[i];
                prevStates[(r.At.X, r.At.Y, r.At.Z)] = (r.A0, r.A1, r.B1, r.Collective);
            }
            heliSwash.Clear();
            heliTails.Clear();

            var com = Body.LocalCenterOfMass;
            var bowN = Bow.Normali;
            int rightX = -bowN.Z, rightZ = bowN.X;

            for (int si = 0; si < Drive.All.Count; si++)
            {
                var shaft = Drive.All[si];
                if (!shaft.HasSwash && shaft.TailHubs.Count == 0) continue;
                for (int ri = 0; ri < shaft.Rotors.Count; ri++)
                {
                    var (at, side, hand) = shaft.Rotors[ri];
                    double dx = at.X + 0.5 - com.X, dy = at.Y + 0.5 - com.Y, dz = at.Z + 0.5 - com.Z;
                    double fore = dx * bowN.X + dz * bowN.Z;
                    double right = dx * rightX + dz * rightZ;

                    if (shaft.SwashHubs.Contains(at) && side.IsVertical)
                    {
                        var hr = new HeliRotor
                        {
                            At = at, Side = side, Hand = hand, ShaftKey = shaft.Key,
                            ForeOffset = fore, SideOffset = right, UpOffset = dy,
                            Collective = 0.08
                        };
                        if (prevStates.TryGetValue((at.X, at.Y, at.Z), out var st))
                            (hr.A0, hr.A1, hr.B1, hr.Collective) = st;
                        heliSwash.Add(hr);
                    }
                    else if (shaft.TailHubs.Contains(at) && side.IsHorizontal)
                    {
                        heliTails.Add(new HeliTail
                        {
                            At = at, Side = side, Hand = hand, ShaftKey = shaft.Key,
                            LeverArm = fore, ToRight = side.Normali.X * rightX + side.Normali.Z * rightZ
                        });
                    }
                }
            }

            if (heliSwash.Count == 0) HelicopterLayout = HeliLayout.None;
            else if (heliSwash.Count == 1) HelicopterLayout = HeliLayout.SingleRotor;
            else if (heliSwash.Count == 2)
            {
                double df = Math.Abs(heliSwash[0].ForeOffset - heliSwash[1].ForeOffset);
                double ds = Math.Abs(heliSwash[0].SideOffset - heliSwash[1].SideOffset);
                double dh = Math.Sqrt(df * df + ds * ds);
                if (dh < 1.5) HelicopterLayout = HeliLayout.Coaxial;
                else if (df >= 3.5) HelicopterLayout = HeliLayout.TandemChinook;
                else HelicopterLayout = HeliLayout.MultiRotor;
            }
            else HelicopterLayout = HeliLayout.MultiRotor;
        }

        /// <summary>Precomputes blade-element flapping, solidity, inertia, and Lock number ONCE per HubEntity.Version change.</summary>
        static void SyncRotorSpec(HeliRotor hr, HubEntity hub)
        {
            if (hub?.Shape is not { Radius: > 0 } s) { hr.Radius = 0; hr.SpecVersion = -1; hr.Shape = null; return; }
            if (hr.SpecVersion == hub.Version && hr.Radius > 0) return;
            hr.SpecVersion = hub.Version;
            hr.Radius = s.Radius;
            hr.Area = s.Area;
            hr.BladeCount = Math.Max(2, s.Blades.Count);
            double chordSum = 0;
            int sliceCount = 0;
            for (int bi = 0; bi < s.Blades.Count; bi++)
            {
                var slices = s.Blades[bi].Slices;
                for (int si = 0; si < slices.Count; si++)
                {
                    var sec = slices[si].Fore ?? slices[si].Back;
                    if (sec != null && sec.Chord > 0.02) { chordSum += sec.Chord; sliceCount++; }
                }
            }
            hr.AvgChord = sliceCount > 0 ? GameMath.Clamp(chordSum / sliceCount, 0.18, 1.1) : 0.45;
            hr.Solidity = GameMath.Clamp(hr.BladeCount * hr.AvgChord / Math.Max(1.0, Math.PI * hr.Radius), 0.05, 0.24);
            // Include heavy iron/wood swashplate hub head rotational inertia alongside carved blades for realistic governor + autorotation energy storage.
            hr.Inertia = Math.Max(600.0, s.Inertia + 240.0);
            hr.BladeInertia = Math.Max(20.0, hr.Inertia / hr.BladeCount);
            double lockRaw = 1.225 * BladeLiftSlope * hr.AvgChord * Math.Pow(hr.Radius, 4.0) / Math.Max(10.0, hr.BladeInertia);
            hr.LockNumber = GameMath.Clamp(lockRaw, 4.5, 9.5);
            hr.NominalTipSpeed = TipSpeedOf(hr.Radius);
            hr.NominalOmega = hr.NominalTipSpeed / Math.Max(1.0, hr.Radius);
            hr.Shape = s;
            hr.BestPitch = 0;
        }

        /// <summary>
        /// What a tail rotor pushes towards where its hub looks, and the torque it takes, with its blades at this pitch. Turned back beyond nothing they push the other way,
        /// and then they are the blades as they look from behind.
        /// </summary>
        static (double Push, double Torque) TailBlades(HubEntity hub, double w, double through, double across, double rho, double pitch)
        {
            if (pitch >= 0) return hub.Shape.At(w, through, across, rho, pitch);
            var (push, torque) = hub.Behind.At(-w, -through, across, rho, -pitch); return (-push, -torque);
        }

        /// <summary>Where the pedals stop: the pitch, each way, at which these blades push hardest at a standstill. Looked for once for each set of blades.</summary>
        static void SyncTailSpec(HeliTail tail, HubEntity hub, double w)
        {
            if (tail.SpecVersion == hub.Version || Math.Abs(w) * hub.Shape.Radius < 2) return;
            tail.SpecVersion = hub.Version; tail.Most = Stall(1); tail.Least = Stall(-1);
            double Stall(int way) { double at = .05, most = 0; for (double p = .05; p < MaxCollectiveRad; p += .05) { double push = way * TailBlades(hub, w, 0, 0, 1.2, way * p).Push; if (push > most) (at, most) = (p, push); } return at; }
        }

        /// <summary>The pitch at which a tail rotor pushes that hard with the air coming past it like this, or its stop when it cannot.</summary>
        static double TailPitchFor(HeliTail tail, HubEntity hub, double w, double through, double across, double rho, double push)
        {
            double lo = -tail.Least, hi = tail.Most;
            for (int i = 0; i < 12; i++) { double mid = .5 * (lo + hi); if (TailBlades(hub, w, through, across, rho, mid).Push < push) lo = mid; else hi = mid; }
            return .5 * (lo + hi);
        }

        static double TipSpeedOf(double radius) => GameMath.Clamp(38.0 + 4.5 * radius, 50.0, 74.0);

        /// <summary>
        /// The collective at which a rotor pushes hardest while the air comes past it so fast from the side and from above. Beyond it the blades stall.
        /// The faster the air from the side, the less of it the rotor has to draw down itself, and the sooner that is.
        /// It is followed in small steps from where it was, because every state of a rotor costs a quarter of a millisecond the first time.
        /// </summary>
        static double FollowBestPitch(HeliRotor hr, double w, double through, double across, double rho)
        {
            const double step = 0.025;
            double T(double p) => hr.Shape.At(w, through, across, rho, p).Thrust;
            bool fresh = hr.BestPitch <= 0;
            double at = fresh ? 0.05 : hr.BestPitch, here = T(at);
            for (int i = 0; i < (fresh ? 16 : 1); i++)
            {
                double up = Math.Min(MaxCollectiveRad, at + step), down = Math.Max(0.05, at - step), more;
                if (up > at && (more = T(up)) > here) (at, here) = (up, more);
                else if (!fresh && down < at && (more = T(down)) > here) (at, here) = (down, more);
                else break;
            }
            return hr.BestPitch = at;
        }

        /// <summary>How fast a rotor turns now, or two thirds of what its governor wants while it is still coming up to speed.</summary>
        double Turns(HeliRotor hr)
        {
            shafts.TryGetValue(hr.ShaftKey, out var st);
            return Math.Max(0.65 * GameMath.Clamp(hr.NominalOmega / Math.Max(0.05, Math.Abs(hr.Hand)), 8.0, Fastest * 0.92), Math.Abs(st.Speed)) * hr.Hand;
        }

        /// <summary>The collective at which the first of the rotors would stall, with the air coming past them like this. No hand on the lever goes beyond it.</summary>
        double CollectiveStop(double through, double across, double rho)
        {
            double most = Math.Min(MaxCollectiveRad, HeliManual && !Trip.Running && !Trip.ActiveBerth ? MaxCollectiveRad : heliTailStop);
            for (int i = 0; i < heliSwash.Count; i++) if (heliSwash[i].Shape != null) most = Math.Min(most, FollowBestPitch(heliSwash[i], Turns(heliSwash[i]), through, across, rho));
            return most;
        }

        /// <summary>The collective at which all the rotors together push that hard at their speed of this moment, with the air coming past them like this.</summary>
        double CollectiveFor(double newtons, double through, double across, double rho, double most)
        {
            double lo = 0.0, hi = most;
            for (int it = 0; it < 10; it++)
            {
                double mid = 0.5 * (lo + hi), sum = 0;
                for (int i = 0; i < heliSwash.Count; i++)
                    if (heliSwash[i].Shape is { } s) sum += Up(heliSwash[i].Side) * s.At(Turns(heliSwash[i]), through, across, rho, mid).Thrust;
                if (sum < newtons) lo = mid; else hi = mid;
            }
            return 0.5 * (lo + hi);
        }

        /// <summary>A hub that hangs under the hull pushes down.</summary>
        static double Up(BlockFacing side) => side == BlockFacing.UP ? 1 : -1;

        /// <summary>What the rotors on a shaft can carry at a standstill, in kilograms: their own blades at the collective that lifts most with the power there is, after what plain hubs on the same shaft take. A propeller there takes only what is left.</summary>
        public static IEnumerable<(BlockPos At, double Kg)> HeliCarriers(Shafts.Shaft shaft, System.Func<BlockPos, HubEntity> hubFn, double density)
        {
            var list = new List<(BlockPos At, RotorShape Shape, double Hand, double Up)>();
            double turns = 0;
            for (int i = 0; i < shaft.Rotors.Count; i++)
            {
                var r = shaft.Rotors[i];
                if (!shaft.SwashHubs.Contains(r.At) || !r.Side.IsVertical) continue;
                if (hubFn(r.At)?.Shape is not { Radius: > 0 } s) continue;
                list.Add((r.At, s, r.Hand, Up(r.Side)));
                turns += TipSpeedOf(s.Radius) / Math.Max(1.0, s.Radius) / Math.Max(0.05, Math.Abs(r.Hand));
            }
            if (list.Count == 0 || shaft.Engines.Count == 0) yield break;
            double w = GameMath.Clamp(turns / list.Count, 8.0, Fastest * 0.92), rho = Math.Max(0.15, density);
            // The tail has to hold against the rotors, and takes power for it. The more of the lift it has to hold, the harder its blades have to push.
            double midX = list.Average(l => l.At.X), midZ = list.Average(l => l.At.Z); var tails = new List<(HeliTail Tail, HubEntity Hub, double W, double Turns)>();
            foreach (var r in shaft.Rotors)
            {
                if (r.Side.IsVertical || !shaft.TailHubs.Contains(r.At) || hubFn(r.At) is not { Shape.Radius: > 0 } hub) continue;
                var t = new HeliTail { LeverArm = Math.Sqrt(Math.Pow(r.At.X - midX, 2) + Math.Pow(r.At.Z - midZ, 2)) }; SyncTailSpec(t, hub, w * r.Hand); if (t.SpecVersion >= 0) tails.Add((t, hub, w * r.Hand, hub.Shape.Area * Math.Pow(w * r.Hand * hub.Shape.Radius, 2) * TailArm(t)));
            }
            double turned = tails.Sum(t => t.Turns);
            (double Power, bool Holds) Tail(double yaw)
            {
                double power = 0; bool holds = true;
                foreach (var (t, hub, spin, share) in tails)
                {
                    double push = Math.Abs(yaw) / TailArm(t) * share / turned, pitch = TailPitchFor(t, hub, spin, 0, 0, rho, push); var (gives, takes) = TailBlades(hub, spin, 0, 0, rho, pitch);
                    power += Math.Abs(takes * spin); holds &= gives > push * .92;
                }
                return (power, holds);
            }
            double gearLoss = Math.Max(0.84, 1.0 - 0.015 * shaft.Gears);
            double pAvail = shaft.Paces.Sum(p => p * Math.Min(EngineTorque, EnginePower / Math.Max(1.0, w * p))) * w * gearLoss;
            foreach (var r in shaft.Rotors)
            {
                if ((r.Side.IsVertical ? shaft.SwashHubs : shaft.TailHubs).Contains(r.At) || hubFn(r.At)?.Shape is not { Radius: > 0 } s) continue;
                var (push, torque) = s.At(w * r.Hand, 0, 0, rho);
                pAvail -= Math.Abs(torque * w * r.Hand);
                if (r.Side.IsVertical) yield return (r.At, Up(r.Side) * push / G);
            }
            pAvail = Math.Max(0, pAvail);
            (double Thrust, double Power) All(double pitch)
            {
                double t = 0, p = 0, yaw = 0;
                foreach (var (_, s, hand, up) in list) { var (push, torque) = s.At(w * hand, 0, 0, rho, pitch); t += up * push; p += Math.Abs(torque * w * hand); yaw += torque * up; }
                var (tail, holds) = Tail(yaw); return (t, holds ? p + tail : double.MaxValue / 4);
            }
            double best = 0, most = 0, last = 0;
            var was = All(0);
            for (double pitch = 0.02; pitch <= MaxCollectiveRad + 1e-9; pitch += 0.02)
            {
                var now = All(pitch);
                double part = now.Power <= pAvail ? 1 : was.Power >= pAvail ? 0 : (pAvail - was.Power) / (now.Power - was.Power);
                double thrust = was.Thrust + (now.Thrust - was.Thrust) * part;
                if (thrust > most) (most, best) = (thrust, last + (pitch - last) * part);
                if (part < 1) break;
                was = now; last = pitch;
            }
            foreach (var (at, s, hand, up) in list) yield return (at, up * Math.Max(0, s.At(w * hand, 0, 0, rho, best).Thrust) / G);
        }

        /// <summary>Diagnostic summary of helicopter layout &amp; torque balance for Pre-Flight Overview.</summary>
        public static (HeliLayout Layout, double NetTorqueImbalance, int SwashCount, int TailCount) InspectHeliLayout(Shafts drive, BlockFacing bow)
        {
            var swash = new List<(BlockPos At, double Hand)>();
            int tails = 0;
            for (int si = 0; si < drive.All.Count; si++)
            {
                var sh = drive.All[si];
                for (int ri = 0; ri < sh.Rotors.Count; ri++)
                {
                    var r = sh.Rotors[ri];
                    if (sh.SwashHubs.Contains(r.At) && r.Side.IsVertical) swash.Add((r.At, r.Hand));
                    else if (sh.TailHubs.Contains(r.At)) tails++;
                }
            }
            if (swash.Count == 0) return (HeliLayout.None, 0, 0, tails);
            HeliLayout layout;
            if (swash.Count == 1) layout = HeliLayout.SingleRotor;
            else if (swash.Count == 2)
            {
                var bn = bow.Normali;
                double df = Math.Abs((swash[0].At.X - swash[1].At.X) * bn.X + (swash[0].At.Z - swash[1].At.Z) * bn.Z);
                double dx = swash[0].At.X - swash[1].At.X, dz = swash[0].At.Z - swash[1].At.Z;
                double dh = Math.Sqrt(dx * dx + dz * dz);
                layout = dh < 1.5 ? HeliLayout.Coaxial : df >= 3.5 ? HeliLayout.TandemChinook : HeliLayout.MultiRotor;
            }
            else layout = HeliLayout.MultiRotor;

            double signSum = 0;
            for (int i = 0; i < swash.Count; i++) signSum += Math.Sign(swash[i].Hand);
            double imbalance = tails > 0 ? 0.0 : Math.Abs(signSum) / swash.Count;
            return (layout, imbalance, swash.Count, tails);
        }

        /// <summary>
        /// Runs ship-level helicopter flight controls (attitude assist, collective, altitude/voyage holds, landing shutoff,
        /// and skid ground friction/shock damping) ONCE per tick across all swashplate shafts so multi-shaft helicopters
        /// never double-integrate or overwrite sibling shaft telemetry.
        /// </summary>
        void BeginHeliTick(double dt, IBlockAccessor ba)
        {
            heliAccumPower = 0; heliAccumA0 = 0; heliAccumA1 = 0; heliAccumB1 = 0;
            heliAccumWash = 0; heliAccumRpmSum = 0; heliAccumTorqueMax = 0; heliAccumValveMax = 0;
            heliAccumGyro = new Vec3d(); heliAccumVrs = false;
            heliActiveShafts = 0; heliActiveSwash = 0;

            double rho = Math.Max(0.15, Body.AirDensity);
            var bowN = Bow.Normali;
            heliFwdW = Body.DirectionToWorld(new Vec3d(bowN.X, 0, bowN.Z));
            heliRightW = Body.DirectionToWorld(new Vec3d(-bowN.Z, 0, bowN.X));
            heliUpW = Body.DirectionToWorld(new Vec3d(0, 1, 0));
            heliOmegaW = Body.AngularVelocity;

            // Body angular rates (right-handed: p = roll right, q = pitch nose-up, r = yaw port)
            heliPRate = heliOmegaW.X * heliFwdW.X + heliOmegaW.Y * heliFwdW.Y + heliOmegaW.Z * heliFwdW.Z;
            heliQRate = heliOmegaW.X * heliRightW.X + heliOmegaW.Y * heliRightW.Y + heliOmegaW.Z * heliRightW.Z;
            heliRRate = heliOmegaW.X * heliUpW.X + heliOmegaW.Y * heliUpW.Y + heliOmegaW.Z * heliUpW.Z;
            double pitchRad = Math.Asin(GameMath.Clamp(heliFwdW.Y, -1.0, 1.0));     // + = nose up
            double rollRad = Math.Asin(GameMath.Clamp(-heliRightW.Y, -1.0, 1.0));   // + = right wing down

            var iDiag = Body.Inertia;
            double minHullI = Math.Max(50.0, Math.Min(iDiag.X, Math.Min(iDiag.Y, iDiag.Z)));
            heliMaxGyroPerRotor = 0.40 * minHullI * Math.Max(0.1, heliOmegaW.Length()) / Math.Max(dt, 0.02);

            // Sync all swashhub specs and where they sit across ALL helicopter shafts
            int totalActive = 0;
            double minFore = double.MaxValue, maxFore = double.MinValue;
            for (int i = 0; i < heliSwash.Count; i++)
            {
                var hr = heliSwash[i];
                var m = Hub(hr.At);
                SyncRotorSpec(hr, m.Hub);
                if (hr.Radius <= 0) continue;
                totalActive++;
                if (hr.ForeOffset < minFore) minFore = hr.ForeOffset;
                if (hr.ForeOffset > maxFore) maxFore = hr.ForeOffset;
            }
            if (totalActive > 0)
            {
                heliMidFore = 0.5 * (minFore + maxFore);
                heliHalfForeSpan = Math.Max(1.0, 0.5 * (maxFore - minFore));
            }
            else { heliMidFore = 0; heliHalfForeSpan = 1.0; }

            // Check whether ANY swashplate shaft has a live engine
            bool anyLiveEngine = false;
            for (int si = 0; si < Drive.All.Count; si++)
            {
                var sh = Drive.All[si];
                if (!sh.HasSwash) continue;
                for (int ei = 0; ei < sh.Engines.Count; ei++)
                {
                    var ep = sh.Engines[ei];
                    if (!EngineCut && !disabledEngines.Contains((ep.X, ep.Y, ep.Z))) { anyLiveEngine = true; break; }
                }
                if (anyLiveEngine) break;
            }
            bool powerOff = !anyLiveEngine;

            if (!Flying && !powerOff && (Climb > 0 || Trim > 0 || !double.IsNaN(ManualCollectiveOverride) && ManualCollectiveOverride > 0.05 || Trip.Running || Trip.ActiveBerth))
                SetFlying(true);

            // Compute ship-level cyclic & pedal commands (honoring Assist, Manual, Steersman holds, Voyage, and Berth)
            double cmdPitch = CyclicPitch;
            double cmdRoll = CyclicRoll;
            double cmdPedal = Pedal;

            if (Trip.ActiveBerth)
            {
                cmdPitch = 0; cmdRoll = 0; cmdPedal = 0;
                heliAltHold = Body.Position.Y - Keel;
            }
            else if (Trip.Running || Man.On != Holds.None)
            {
                if (Trip.Running || (Man.On & (Holds.Speed | Holds.Place)) != 0)
                    cmdPitch = GameMath.Clamp(Throttle, -0.85, 0.85);
                if (Trip.Running || (Man.On & Holds.Place) != 0)
                    cmdRoll = GameMath.Clamp(AutoRoll, -0.75, 0.75);
                else if ((Man.On & Holds.Speed) != 0 && Math.Abs(CyclicRoll) < 0.05)
                    cmdRoll = GameMath.Clamp(AutoRoll, -0.55, 0.55);
                if (Trip.Running || (Man.On & (Holds.Heading | Holds.Place)) != 0)
                    cmdPedal = GameMath.Clamp(Steer, -1.0, 1.0);
            }
            else AutoRoll = 0;

            // A propeller on the shaft of a rotor turns as fast as the rotor needs, whatever the ship is to do. So its blades are turned in their roots, and the stick that lowers the nose also sets how hard it pushes.
            double stick = Trip.ActiveBerth || !Flying ? 0 : GameMath.Clamp(cmdPitch + (HeliManual && !Trip.Running && Man.On == Holds.None ? TrimPitch : 0), -1, 1);
            heliBite += GameMath.Clamp(Math.Sign(stick) * Math.Max(0, Math.Abs(stick) - 0.15) / 0.85 - heliBite, -1.2 * dt, 1.2 * dt);

            if (HeliManual && !Trip.ActiveBerth && !Trip.Running && Man.On == Holds.None)
            {
                heliEffPitchCmd = GameMath.Clamp(cmdPitch + TrimPitch, -1.0, 1.0);
                heliEffRollCmd = GameMath.Clamp(cmdRoll + TrimRoll, -1.0, 1.0);
            }
            else
            {
                // Bell/Hiller stabilizer-bar attitude assist: hold commanded pitch/roll attitude cleanly (16.5 deg cruise pitch balances speed vs disc inflow), damp rates, and trim out CoM/sling offsets.
                double wantPitch = -cmdPitch * (16.5 * GameMath.DEG2RAD);
                double wantRoll = cmdRoll * (14.0 * GameMath.DEG2RAD);
                // The tail rotor does not only hold the nose, it also pushes the whole ship sideways. As a pilot would, she leans a little against that. At a berth the lines hold her, and she has to lie level.
                if (Flying && !Body.OnGround && !Trip.ActiveBerth)
                {
                    double push = 0;
                    for (int i = 0; i < heliTails.Count; i++) push += heliTails[i].LastThrust;
                    wantRoll -= GameMath.Clamp(Math.Atan2(push, Mass * G), -0.2, 0.2);
                }
                double pErr = wantPitch - pitchRad;
                double rErr = wantRoll - rollRad;
                if (Flying && !Body.OnGround)
                {
                    heliPitchTrimInt = GameMath.Clamp(heliPitchTrimInt - pErr * dt * 0.65, -0.70, 0.70);
                    heliRollTrimInt = GameMath.Clamp(heliRollTrimInt + rErr * dt * 0.40, -0.40, 0.40);
                }
                else { heliPitchTrimInt *= Math.Max(0, 1.0 - 2.0 * dt); heliRollTrimInt *= Math.Max(0, 1.0 - 2.0 * dt); }
                heliEffPitchCmd = GameMath.Clamp(cmdPitch * 0.15 - pErr * 3.4 + heliQRate * 1.65 + heliPitchTrimInt, -1.0, 1.0);
                heliEffRollCmd = GameMath.Clamp(cmdRoll * 0.12 + rErr * 2.2 - heliPRate * 1.25 + heliRollTrimInt, -1.0, 1.0);
            }

            // Yaw rate damping in Stabilized Assist (or autopilot) when pedals are centered
            double yawRateDamp = ((!HeliManual || Trip.Running || Man.On != Holds.None) && Math.Abs(cmdPedal) < 0.05 && Flying) ? GameMath.Clamp(-heliRRate * 1.4, -0.6, 0.6) : 0.0;
            heliEffPedal = GameMath.Clamp(cmdPedal + yawRateDamp, -1.0, 1.0);

            // Collective pitch scheduling (runs once per tick across full combined disc area)
            bool onGround = Body.OnGround || Body.SubmergedBlocks > 2;
            var airV = Body.LinearVelocity - Body.Wind;
            double along = airV.X * heliUpW.X + airV.Y * heliUpW.Y + airV.Z * heliUpW.Z, past = Math.Sqrt(Math.Max(0.0, airV.LengthSq() - along * along)), axialIn = Math.Max(0.0, along);
            double stop = double.IsNaN(ManualCollectiveOverride) && (Flying || powerOff) ? CollectiveStop(powerOff ? along : 0.75 * axialIn, past, rho) : MaxCollectiveRad;
            if (!double.IsNaN(ManualCollectiveOverride))
            {
                HeliCollective = GameMath.Clamp(ManualCollectiveOverride, MinCollectiveRad, MaxCollectiveRad);
            }
            else if (powerOff)
            {
                double targetCol = Climb < 0 ? 0.005 : Climb > 0 ? stop : 0.04;
                HeliCollective += GameMath.Clamp(targetCol - HeliCollective, -1.35 * dt, 1.35 * dt);
            }
            else if (!Flying)
            {
                HeliCollective = Math.Max(0.0, HeliCollective - 0.15 * dt);
                heliAltHold = double.NaN;
            }
            else if (HeliManual && !Trip.ActiveBerth && !Trip.Running)
            {
                HeliCollective = GameMath.Clamp(HeliCollective + (Climb != 0 ? Climb * 0.14 : Math.Abs(Trim) > 0.01 ? Trim * 0.06 : 0) * dt, MinCollectiveRad, stop);
                // Clean ground engine shutoff in Full Manual mode when holding collective down on the ground
                landing = (Climb < 0 || Trim < 0) && onGround && HeliCollective <= 0.02 ? landing + dt : 0;
                if (landing > 0.6) { SetFlying(false); Trim = 0; heliAltHold = double.NaN; }
            }
            else if (totalActive > 0)
            {
                double y = Body.Position.Y - Keel;
                double vy = Body.LinearVelocity.Y;
                double rise = Climb != 0 ? 0 : Trim;
                double wantVy;
                if (Trip.ActiveBerth)
                {
                    wantVy = vy;          // the lines raise and lower her, and the rotor only carries her weight
                }
                else if (Trip.Running && !double.IsNaN(hold))
                {
                    heliAltHold = hold;
                    wantVy = GameMath.Clamp((hold - y) * 0.85, -2.5, 3.0);
                }
                else if (Climb != 0)
                {
                    heliAltHold = double.NaN;
                    wantVy = Climb > 0 ? 3.5 : -2.2;
                }
                else if (Math.Abs(rise) > 0.01)
                {
                    heliAltHold = double.NaN;
                    wantVy = rise;
                }
                else
                {
                    if (double.IsNaN(heliAltHold)) heliAltHold = y + vy * 0.6;
                    wantVy = GameMath.Clamp((heliAltHold - y) * 0.85, -2.0, 2.0);
                }
                double cosTilt = Math.Max(0.70, heliUpW.Y);
                double baseCol = CollectiveFor(Mass * G / cosTilt, 0.75 * axialIn, past, rho, stop);
                // At the stop there is nothing more to learn: what it added there it would only have to unlearn afterwards.
                if (!Body.OnGround) { if (wantVy < vy || HeliCollective < stop - 0.004) heliColTrimInt = GameMath.Clamp(heliColTrimInt + (wantVy - vy) * dt * 0.06, -0.06, 0.16); }
                else heliColTrimInt *= Math.Max(0, 1.0 - 2.0 * dt);
                double colCmd = GameMath.Clamp(baseCol + heliColTrimInt + Math.Max((wantVy - vy) * 0.085, onGround ? -1 : -Unload), MinCollectiveRad, stop);
                HeliCollective += GameMath.Clamp(colCmd - HeliCollective, -0.65 * dt, 0.65 * dt);

                landing = (Climb < 0 || rise < 0) && onGround ? landing + dt : 0;
                if (landing > 0.6) { SetFlying(false); Trim = 0; heliAltHold = double.NaN; }
            }

            // Iron-shod landing skids: higher ground sliding friction, vertical touchdown shock absorption, and level settling on skids.
            if (HasSkids && Body.OnGround && !Body.IsAnchored && dt > 1e-4)
            {
                var v = Body.LinearVelocity;
                double vh = Math.Sqrt(v.X * v.X + v.Z * v.Z);
                if (vh > 0.02)
                {
                    double maxBrake = Mass * vh / Math.Max(dt, 0.02) * 0.65;
                    double skidBrake = Math.Min(maxBrake, Mass * (3.2 * vh + 2.5));
                    Body.AddForce(new Vec3d(-v.X / vh * skidBrake, 0, -v.Z / vh * skidBrake));
                }
                if (v.Y < -0.25)
                {
                    double cushion = Math.Min(Mass * G * 1.4, -v.Y * Mass * 3.5);
                    Body.AddForce(new Vec3d(0, cushion, 0));
                }
                if (heliUpW.Y > 0.85 && Climb <= 0)
                {
                    double levelK = Mass * 2.0;
                    Body.AddTorque(heliRightW * (-pitchRad * levelK - heliQRate * Mass * 0.8) + heliFwdW * (-rollRad * levelK - heliPRate * Mass * 0.8));
                }
            }

            if (Flying && !Body.IsAnchored) Body.Wake();
        }

        /// <summary>
        /// Steps one helicopter shaft (containing 1+ swashhubs and optional tailhubs) in O(1) time with zero allocations.
        /// Called from <see cref="Engines"/> whenever <c>shaft.HasSwash</c> is true. Says no when none of its swash hubs has blades: then it is a shaft like any other.
        /// </summary>
        bool StepHeliShaft(Shafts.Shaft shaft, double dt, IBlockAccessor ba, List<(Vec3d At, Vec3d Aft, double Speed)> wash)
        {
            shafts.TryGetValue(shaft.Key, out var st);
            double w = st.Speed;
            double angle = st.Angle;
            double rho = Math.Max(0.15, Body.AirDensity);
            var fwdW = heliFwdW;
            var rightW = heliRightW;
            var upW = heliUpW;
            var omegaW = heliOmegaW;
            double pRate = heliPRate, qRate = heliQRate;

            // Count live engines on this shaft & determine nominal shaft angular speed.
            int liveEngines = 0;
            double clampedEngTorque = 0;
            double targetShaftOmega = 0;
            int activeSwashCount = 0;
            for (int i = 0; i < heliSwash.Count; i++)
            {
                var hr = heliSwash[i];
                if (hr.ShaftKey != shaft.Key || hr.Radius <= 0) continue;
                activeSwashCount++;
                targetShaftOmega += hr.NominalOmega / Math.Max(0.05, Math.Abs(hr.Hand));
            }
            if (activeSwashCount == 0)
            {
                for (int i = 0; i < heliTails.Count; i++) if (heliTails[i].ShaftKey == shaft.Key) heliTails[i].LastThrust = heliTails[i].LastPitch = 0;
                return false;
            }
            targetShaftOmega = GameMath.Clamp(targetShaftOmega / activeSwashCount, 8.0, Fastest * 0.92);

            for (int ei = 0; ei < shaft.Engines.Count; ei++)
            {
                var ep = shaft.Engines[ei];
                if (EngineCut || disabledEngines.Contains((ep.X, ep.Y, ep.Z))) continue;
                liveEngines++;
                double pace = shaft.Paces[ei];
                clampedEngTorque += pace * Math.Min(EngineTorque, EnginePower / Math.Max(1.0, Math.Abs(w) * pace));
            }
            bool powerOff = liveEngines == 0;
            bool freewheeling = powerOff && shaft.HasClutch;

            double load = 0;
            double swung = 0;
            double mainReactionTorqueY = 0;
            double effPitchCmd = heliEffPitchCmd;
            double effRollCmd = heliEffRollCmd;
            double effPedal = heliEffPedal;

            // Step every swashplate lifting rotor on this shaft in O(1)
            for (int i = 0; i < heliSwash.Count; i++)
            {
                var hr = heliSwash[i];
                if (hr.ShaftKey != shaft.Key || hr.Radius <= 0) continue;
                var m = Hub(hr.At);
                if (m.Hub?.Shape is not { Radius: > 0 } shape) continue;

                double wr = w * hr.Hand;
                int spinSign = wr >= 0 ? 1 : -1;
                double absW = Math.Abs(wr);
                double R = hr.Radius;
                double A = hr.Area;
                double vTip = absW * R;
                swung += hr.Inertia * hr.Hand * hr.Hand;

                var hubW = Body.LocalToWorld(Middle(hr.At));
                var aheadW = hr.Side == BlockFacing.UP ? upW : upW * -1.0;
                double upSign = hr.Side == BlockFacing.UP ? 1.0 : -1.0;

                // Archetype-specific automatic control mixing
                double colI = HeliCollective, stop = double.IsNaN(ManualCollectiveOverride) && hr.BestPitch > 0 ? hr.BestPitch : MaxCollectiveRad;
                double cycP = effPitchCmd;
                double cycR = effRollCmd;
                if (HelicopterLayout == HeliLayout.TandemChinook)
                {
                    // Center fore/aft normalization around the midpoint of the two swashhubs so extreme aft cargo never flips signs.
                    double foreNorm = GameMath.Clamp((hr.ForeOffset - heliMidFore) / heliHalfForeSpan, -1.0, 1.0); // +1 fore, -1 aft
                    colI = GameMath.Clamp(colI - foreNorm * cycP * 0.048, MinCollectiveRad, stop);
                    cycR = GameMath.Clamp(cycR - foreNorm * effPedal * 0.65, -1.0, 1.0);
                }
                else if (HelicopterLayout == HeliLayout.Coaxial)
                {
                    // Yaw (A/D): differential collective torque (-effPedal * spinSign * upSign gives +port yaw on +effPedal regardless of hub up/down orientation).
                    colI = GameMath.Clamp(colI - effPedal * spinSign * upSign * 0.042, MinCollectiveRad, stop);
                }
                else if (HelicopterLayout == HeliLayout.MultiRotor && heliSwash.Count >= 3)
                {
                    colI = GameMath.Clamp(colI - Math.Sign(hr.ForeOffset) * cycP * 0.03 + Math.Sign(hr.SideOffset) * cycR * 0.03, MinCollectiveRad, stop);
                }
                hr.Collective = colI;

                // Hub air-relative velocity in ship body frame
                var uW = Body.VelocityAt(hubW) - Body.Wind;
                double uFwd = uW.X * fwdW.X + uW.Y * fwdW.Y + uW.Z * fwdW.Z;
                double uRight = uW.X * rightW.X + uW.Y * rightW.Y + uW.Z * rightW.Z;
                double uUp = uW.X * aheadW.X + uW.Y * aheadW.Y + uW.Z * aheadW.Z;
                double vHoriz = Math.Sqrt(uFwd * uFwd + uRight * uRight);
                double mu = vTip > 4.0 ? vHoriz / vTip : 0.0;
                hr.LastMu = mu;

                // 1. Tip-Path-Plane (a1, b1) flapping with true 90-degree gyroscopic phase lag
                double theta1c, theta1s;
                if (rawSwashTestActive)
                {
                    theta1c = rawTheta1c;
                    theta1s = rawTheta1s;
                }
                else
                {
                    theta1s = -cycP * MaxCyclicRad;
                    theta1c = -spinSign * cycR * MaxCyclicRad;
                }
                CyclicToFlap(theta1c, theta1s, spinSign, out double a1Cyc, out double b1Cyc);

                // Forward/lateral dissymmetry of lift (blowback) -> advancing side lifts more, precessing 90 deg to flap back opposing airspeed.
                double blowGain = 0.90 * (Math.Max(0.02, colI) + 0.12);
                double a1Blow = vHoriz > 0.2 ? -blowGain * mu * (uFwd / vHoriz) : 0.0;
                double b1Blow = vHoriz > 0.2 ? -blowGain * mu * (uRight / vHoriz) : 0.0;

                // Aerodynamic Lock-number angular-rate flapping lag (damps fuselage pitch/roll smoothly)
                double rateK = absW > 1.5 ? Math.Min(0.35, 16.0 / (hr.LockNumber * absW)) : 0.0;
                double a1Rate = rateK * qRate;
                double b1Rate = -rateK * pRate;

                double a1Eq = a1Cyc + a1Blow + a1Rate;
                double b1Eq = b1Cyc + b1Blow + b1Rate;

                double eqMag = Math.Sqrt(a1Eq * a1Eq + b1Eq * b1Eq);
                if (eqMag > MaxDiscTiltRad * 1.15 && absW > 3.0)
                    Shakes = Math.Max(Shakes, (eqMag - MaxDiscTiltRad) * 18000.0);

                // Unconditionally stable implicit first-order flapping update (tau_f = 16 / (gamma * |w|))
                double tauF = absW > 1.5 ? GameMath.Clamp(16.0 / (hr.LockNumber * absW), 0.04, 0.25) : 0.25;
                double flapAlpha = dt / (tauF + dt);
                hr.A1 += (GameMath.Clamp(a1Eq, -MaxDiscTiltRad, MaxDiscTiltRad) - hr.A1) * flapAlpha;
                hr.B1 += (GameMath.Clamp(b1Eq, -MaxDiscTiltRad, MaxDiscTiltRad) - hr.B1) * flapAlpha;

                // 2. Thrust and torque from the blade sections, ETL, IGE, VRS & autorotation
                double thrust = 0, torque = 0;
                hr.LastVrs = 0; hr.LastEtl = 1.0; hr.LastStall = 0;
                if (vTip >= 2.0)
                {
                    // Every section of every blade, turned in its root by the collective. A flat board lifts less than a curved blade, a blunt one drags more, and a blade that is set too steep stalls.
                    double hover = shape.At(wr, 0, 0, rho, colI).Thrust;
                    double vh = Math.Max(0.25, Math.Sqrt(Math.Max(0.0, hover) / (2.0 * rho * A)));

                    // Vortex Ring State (VRS / Settling with Power): steep vertical descent into own downwash recirculates toroidal vortex through the disc
                    double vrs = 0.0;
                    if (colI > 0.035 && vh > 1.2 && uUp < -1.5 && uUp > -6.5 && vHoriz < 3.5)
                    {
                        double uRatio = -uUp / Math.Max(1.5, vh);
                        double vertBell = 1.0 - Math.Min(1.0, Math.Pow((uRatio - 0.85) / 0.65, 2.0));
                        double horizFade = 1.0 - GameMath.Clamp((vHoriz - 0.8) / 2.7, 0.0, 1.0);
                        double colScale = GameMath.Clamp((colI - 0.035) / 0.07, 0.0, 1.0);
                        vrs = GameMath.Clamp(vertBell * horizFade * colScale, 0.0, 1.0);
                    }
                    hr.LastVrs = vrs;
                    if (vrs > 0.25) heliAccumVrs = true;

                    (thrust, torque) = shape.At(wr, uUp * (1.0 - 0.90 * vrs), vHoriz, rho, colI);
                    hr.LastEtl = hover > 1.0 ? GameMath.Clamp(shape.At(wr, 0, vHoriz, rho, colI).Thrust / hover, 1.0, 1.30) : 1.0;
                    if (vrs > 0) { torque *= 1.0 + 0.20 * vrs; thrust *= (1.0 - 0.38 * vrs); }

                    // Retreating-blade stall above mu = 0.38 (establishes real physical V_NE above normal cruise with buffet & retreating-side roll tendency)
                    double stall = GameMath.Clamp((mu - 0.38) / 0.15, 0.0, 1.0);
                    hr.LastStall = stall;
                    if (stall > 0) thrust *= (1.0 - 0.20 * stall);
                    double ct = thrust / (rho * A * vTip * vTip);

                    if (stall > 0 && thrust > 0)
                    {
                        Shakes = Math.Max(Shakes, stall * 1600.0);
                        Body.AddTorque(fwdW * (-spinSign * stall * 0.005 * thrust * R));
                    }

                    // Cheeseman-Bennett Ground Effect (IGE) when AGL < 2*R
                    if (aheadW.Y > 0.7 && thrust > 0 && m.Below < 2.0 * R)
                    {
                        double near = R / (4.0 * Math.Max(R * 0.5, m.Below));
                        thrust /= Math.Max(0.70, 1.0 - near * near);
                    }

                    double a0Eq = GameMath.Clamp(hr.LockNumber * Math.Max(0.0, ct) / (hr.Solidity * 2.2), 0.0, 11.0 * GameMath.DEG2RAD);
                    hr.A0 += (a0Eq - hr.A0) * flapAlpha;

                    var pushW = aheadW + fwdW * Math.Sin(hr.A1) + rightW * Math.Sin(hr.B1);
                    pushW.Normalize();
                    if (Math.Abs(thrust) > 1.0)
                    {
                        Body.AddForce(pushW * thrust, hubW);
                        Raised += thrust * pushW.Y / G;
                        double stream = uUp * Math.Abs(uUp) + 2.0 * Math.Max(0.0, thrust) / (rho * A);
                        double washSpd = Math.Sign(stream) * Math.Sqrt(Math.Abs(stream)) - uUp;
                        wash.Add((hubW, pushW * -1.0, washSpd));
                        if (m.Below < 12.0 && thrust > 100.0)
                            heliAccumWash = Math.Max(heliAccumWash, GameMath.Clamp((1.0 - m.Below / 12.0) * (washSpd / 12.0), 0.0, 1.0));
                    }

                    double kBeta = 0.005 * hr.Inertia * absW * absW;
                    Body.AddTorque(rightW * (-kBeta * hr.A1) + fwdW * (kBeta * hr.B1));

                    Body.AddTorque(aheadW * -torque);
                    mainReactionTorqueY += -torque * upSign;
                    load += torque * hr.Hand;

                    // 3. Real Rigid-Body Gyroscopic Precession Torque transmitted through articulated hinge: tau_gyro = -(Omega x (GyroCoupling * L))
                    var L = aheadW * (hr.Inertia * wr * GyroCoupling);
                    var gyro = new Vec3d(
                        -(omegaW.Y * L.Z - omegaW.Z * L.Y),
                        -(omegaW.Z * L.X - omegaW.X * L.Z),
                        -(omegaW.X * L.Y - omegaW.Y * L.X));
                    double gMag = gyro.Length();
                    if (gMag > heliMaxGyroPerRotor && gMag > 1e-6) gyro *= heliMaxGyroPerRotor / gMag;
                    if (gMag > 1e-3)
                    {
                        Body.AddTorque(gyro);
                        heliAccumGyro = heliAccumGyro + gyro;
                    }

                    double pulls = shape.Off * wr * wr;
                    Shakes = Math.Max(Shakes, pulls);
                    if (absW > 1.0)
                    {
                        if (m.Hub.Ring > 0 && m.Room < m.Hub.Reach - 0.3) { Lost.Add((m.Hub, m.Hub.Splinter(), hubW, null)); m.Room = 99; m.Next = rotorClock + 0.5; }
                        else if (m.Room < shape.Radius - 0.3) { foreach (int arm in m.Hub.Pieces.Select(p => p.Arm).Distinct().ToList()) { var gone = m.Hub.Cut(arm, m.Room); if (gone.Count > 0) Lost.Add((m.Hub, gone, hubW, null)); } m.Next = 0; }
                    }
                }
                else
                {
                    hr.A0 *= Math.Max(0, 1.0 - 4.0 * dt);
                    hr.A1 *= Math.Max(0, 1.0 - 4.0 * dt);
                    hr.B1 *= Math.Max(0, 1.0 - 4.0 * dt);
                }
                hr.LastThrust = thrust;
                hr.LastTorque = torque;
                heliAccumA0 += hr.A0; heliAccumA1 += hr.A1; heliAccumB1 += hr.B1;
                heliActiveSwash++;
            }

            // Propellers and plain hubs that share the shaft push and take their power too. The propellers give way first when the engines cannot keep the rotor at its speed.
            double bite = heliBite * GameMath.Clamp((Math.Abs(w) / targetShaftOmega - 0.90) / 0.07, 0, 1);
            foreach (var (at, side, hand) in shaft.Propellers)
            {
                double before = load; Propel(at, side, hand, w, ba, wash, ref load, ref swung, side == Bow ? bite : side == Bow.Opposite ? -bite : 1);
                if (side.IsVertical && hand != 0) mainReactionTorqueY -= (load - before) / hand * Up(side);
            }
            foreach (var r in shaft.Rotors)
            {
                if ((r.Side.IsVertical ? shaft.SwashHubs : shaft.TailHubs).Contains(r.At)) continue;
                double before = load; Turn(r.At, r.Side, r.Hand, w, angle, dt, ba, wash, ref load, ref swung);
                if (r.Side.IsVertical && r.Hand != 0) mainReactionTorqueY -= (load - before) / r.Hand * Up(r.Side);          // the tail has to hold against these as well
            }

            // How hard each tail rotor could turn the ship. They share the work by that.
            double canTurn = 0;
            for (int ti = 0; ti < heliTails.Count; ti++)
                if (heliTails[ti] is var t && t.ShaftKey == shaft.Key && Hub(t.At).Hub?.Shape is { Radius: > 0 } own) canTurn += own.Area * Math.Pow(w * t.Hand * own.Radius, 2) * TailArm(t);

            // The tail rotors. The pedals only turn their blades, and what these push comes out of the same sums as for the main rotor: how they were carved, how fast they turn, and the air that comes past them.
            // Stick and lever are coupled to the pedals, so that in calm air the nose stays where it is when the lever is moved. In a side wind and at speed the tail pushes more or less at the same pitch, and that takes another foot.
            // The governor feels the air past the ship and sets it by itself. By hand, the pilot does.
            bool helped = !HeliManual || Trip.Running || Trip.ActiveBerth || Man.On != Holds.None, atStop = false, free = true;
            var past = helped ? Body.LinearVelocity - Body.Wind : new Vec3d();
            for (int ti = 0; ti < heliTails.Count; ti++)
            {
                var tail = heliTails[ti];
                if (tail.ShaftKey != shaft.Key) continue;
                var m = Hub(tail.At);
                if (m.Hub?.Shape is not { Radius: > 0 } ts) { tail.LastThrust = 0; tail.LastPitch = 0; tail.SpecVersion = -1; continue; }
                double wrT = w * tail.Hand;
                double vTipT = Math.Abs(wrT) * ts.Radius;
                swung += Math.Max(8.0, ts.Inertia) * tail.Hand * tail.Hand;
                var tailW = Body.LocalToWorld(Middle(tail.At));
                if (vTipT < 2.0) { tail.LastThrust = 0; continue; }

                SyncTailSpec(tail, m.Hub, wrT);
                // Preserve sign of tail lever arm even when mounted close to CoM (never invert sign!).
                double arm = tail.LeverArm >= 0 ? TailArm(tail) : -TailArm(tail);
                double fFeedForward = mainReactionTorqueY / arm * (ts.Area * vTipT * vTipT * TailArm(tail) / Math.Max(1e-6, canTurn));
                var axisW = Body.DirectionToWorld(new Vec3d(tail.Side.Normali.X, 0, tail.Side.Normali.Z));
                double pastThrough = past.Dot(axisW), pastAcross = Math.Sqrt(Math.Max(0, past.LengthSq() - pastThrough * pastThrough)), want = fFeedForward * tail.ToRight;
                double still = Math.Abs(tail.ToRight) < .5 ? 0 : TailPitchFor(tail, m.Hub, wrT, pastThrough, pastAcross, rho, want);
                if (Math.Abs(tail.ToRight) > .5)
                {
                    double can = Math.Abs(TailBlades(m.Hub, wrT, pastThrough, pastAcross, rho, want > 0 ? tail.Most : -tail.Least).Push), share = Math.Abs(want) / Math.Max(1, can);
                    atStop |= share > .92; free &= share < .85;
                }
                double pitch = GameMath.Clamp(still + Math.Sign(-arm) * effPedal * tail.ToRight * PedalTurns * tail.Most, -tail.Least, tail.Most);
                var air = Body.VelocityAt(tailW) - Body.Wind; double through = air.Dot(axisW), across = Math.Sqrt(Math.Max(0, air.LengthSq() - through * through));
                var (tailPush, tailTorque) = TailBlades(m.Hub, wrT, through, across, rho, pitch);
                Body.AddForce(axisW * tailPush, tailW); Body.AddTorque(axisW * -tailTorque);
                load += tailTorque * tail.Hand;
                tail.LastThrust = tailPush * tail.ToRight;
                tail.LastPitch = pitch * GameMath.RAD2DEG;

                if (m.Room < ts.Radius - 0.3)
                {
                    foreach (int armIdx in m.Hub.Pieces.Select(p => p.Arm).Distinct().ToList())
                    {
                        var gone = m.Hub.Cut(armIdx, m.Room);
                        if (gone.Count > 0) Lost.Add((m.Hub, gone, tailW, null));
                    }
                    m.Next = 0;
                }
            }

            // A tail that has nothing left would let her spin. The governor then takes no more from the rotor than the tail can hold against. By hand nobody keeps the pilot from it.
            if (canTurn > 0) TailAtStop = atStop;
            if (canTurn <= 0) { } else if (atStop) heliTailStop = Math.Max(.02, Math.Min(heliTailStop, HeliCollective) - .06 * dt); else if (free) heliTailStop = Math.Min(MaxCollectiveRad, heliTailStop + .03 * dt);

            // 4. Per-Shaft RPM Governor + Freewheel Overrunning Clutch + Shaft Integration
            heliGovInts.TryGetValue(shaft.Key, out double govInt);
            double valve = 0.0;
            double enginesTorque = 0.0;
            if (!powerOff && (Flying || Climb > 0 || Trim > 0 || !double.IsNaN(ManualCollectiveOverride)))
            {
                double rpmErr = targetShaftOmega - w;
                govInt = GameMath.Clamp(govInt + rpmErr * dt * 0.8, 0.0, 1.0);
                double needValve = (Math.Max(0, load) + 18.0 + 6.0 * shaft.Gears) / Math.Max(1.0, clampedEngTorque);
                valve = GameMath.Clamp(needValve + rpmErr * 0.35 + govInt * 0.15, 0.0, 1.0);
                enginesTorque = valve * clampedEngTorque;
            }
            else if (!powerOff)
            {
                govInt = Math.Max(0.0, govInt - dt);
                valve = 0.0;
            }
            heliGovInts[shaft.Key] = govInt;

            double rub;
            if (freewheeling) rub = 0.35 + 0.10 * shaft.Gears;
            else if (powerOff) rub = 60.0 + 6.0 * shaft.Gears;
            else
            {
                int deadUnclutched = 0;
                for (int ei = 0; ei < shaft.Engines.Count; ei++)
                {
                    var ep = shaft.Engines[ei];
                    if (disabledEngines.Contains((ep.X, ep.Y, ep.Z)) && (ei >= shaft.EngineClutched.Count || !shaft.EngineClutched[ei]))
                        deadUnclutched++;
                }
                rub = (valve == 0 ? (shaft.HasClutch ? 2.0 : 60.0) : 8.0) + 50.0 * deadUnclutched + 2.5 * shaft.Gears;
            }

            double inertia = (freewheeling ? 0.0 : Flywheel * Math.Max(1, liveEngines)) + Math.Max(2.0, swung);
            w += (enginesTorque - load) / inertia * dt;
            double slow = rub / inertia * dt;
            w = Math.Abs(w) <= slow ? 0.0 : w - Math.Sign(w) * slow;
            w = GameMath.Clamp(w, -Fastest, Fastest);
            angle += w * dt;
            if (w == 0 && Math.Abs(angle) > 6000) angle %= GameMath.TWOPI;

            shafts[shaft.Key] = (w, angle);
            Body.SetSignal(shaft.Key, angle);

            heliActiveShafts++;
            heliAccumRpmSum += targetShaftOmega > 0.1 ? Math.Abs(w) / targetShaftOmega : 0.0;
            double shaftTorqueFrac = clampedEngTorque > 1.0 ? GameMath.Clamp(load / clampedEngTorque, 0.0, 1.5) : 0.0;
            if (shaftTorqueFrac > heliAccumTorqueMax) heliAccumTorqueMax = shaftTorqueFrac;
            if (valve > heliAccumValveMax) heliAccumValveMax = valve;
            heliAccumPower += Math.Max(0.0, enginesTorque * Math.Abs(w));
            return true;
        }

        /// <summary>Publishes aggregated multi-shaft helicopter telemetry and zero-extra-packet client animation signals ONCE per tick.</summary>
        void EndHeliTick(double dt)
        {
            HeliRpmFrac = heliActiveShafts > 0 ? heliAccumRpmSum / heliActiveShafts : 0.0;
            HeliTorqueFrac = heliAccumTorqueMax;
            HeliPowerWatts = heliAccumPower;
            TotalHeliThermalJoules += (HeliPowerWatts / SteamThermalEff) * dt;
            HeliVrsWarning = heliAccumVrs;
            LastGyroTorque = heliAccumGyro;
            Raise = heliAccumValveMax;

            if (heliActiveSwash > 0)
            {
                heliSignalA0 = heliAccumA0 / heliActiveSwash;
                heliSignalA1 = heliAccumA1 / heliActiveSwash;
                heliSignalB1 = heliAccumB1 / heliActiveSwash;
            }
            else { heliSignalA0 = heliSignalA1 = heliSignalB1 = 0; }
            heliWashLevel = heliAccumWash;

            Body.SetSignal("heli_a0", heliSignalA0);
            Body.SetSignal("heli_a1", heliSignalA1);
            Body.SetSignal("heli_b1", heliSignalB1);
            Body.SetSignal("heli_rpm", HeliRpmFrac);
            Body.SetSignal("heli_col", HeliCollective);
            Body.SetSignal("heli_wash", heliWashLevel);
        }

        // ------------------------------------------------------------ Belly Heavy-Lift Sling Hook

        /// <summary>
        /// Attaches or releases the belly sling hook using Atlas Core's native <see cref="IRope"/> (works standalone without RopeWerks).
        /// Refuses capstan-anchored/berthed ships, roped balloons, and land-claimed targets; re-hooks immediately if a previous sling snapped.
        /// </summary>
        public bool ToggleSling(out string reason, IServerPlayer by = null)
        {
            reason = "sling-none";
            if (!HasSling || atlas == null) return false;

            if (SlingRopeId != Guid.Empty)
            {
                var existing = atlas.GetRope(SlingRopeId);
                SlingRopeId = Guid.Empty;
                Body.SetTag(SlingTag, null);
                if (existing != null)
                {
                    atlas.RemoveRope(existing.Id);
                    reason = "sling-released";
                    return true;
                }
                // Rope was previously broken/removed: fall through to hook a target directly below on this click.
            }

            var hookCell = slingCells[0];
            var hookLocal = new Vec3d(hookCell.X + 0.5, hookCell.Y + 0.05, hookCell.Z + 0.5);
            var hookWorld = Body.LocalToWorld(hookLocal);

            ISubGridBody best = null;
            double bestD2 = double.MaxValue;
            Vec3d bestLocal = null;
            BlockPos bestCell = null;
            bool claimBlocked = false;
            foreach (var other in atlas.GetAllBodies())
            {
                if (other.Id == Body.Id || other.IsAnchored || balloons.Contains(other)) continue;
                // Never snatch capstan-anchored ships, berthed vessels, or any ship's roped balloons.
                if (other.Tags.ContainsKey(AnchorTag) || other.Tags.ContainsKey(BalloonTag) || other.Tags.ContainsKey(BerthTag)) continue;
                var d = other.Position - hookWorld;
                double h2 = d.X * d.X + d.Z * d.Z;
                if (h2 > 5.0 * 5.0 || d.Y > 0.5 || d.Y < -18.0) continue;
                if (by != null && api != null && !api.World.Claims.TryAccess(by, other.Position.AsBlockPos, EnumBlockAccessFlags.Use))
                {
                    claimBlocked = true;
                    continue;
                }
                double score = h2 + Math.Abs(d.Y) * 0.25;
                if (score < bestD2)
                {
                    bestD2 = score;
                    best = other;
                    // Attach to top-center of target body for stable pendulum suspension
                    var top = other.GetBlockPositions().OrderByDescending(p => p.Y).ThenBy(p => (p.X + 0.5 - other.LocalCenterOfMass.X) * (p.X + 0.5 - other.LocalCenterOfMass.X) + (p.Z + 0.5 - other.LocalCenterOfMass.Z) * (p.Z + 0.5 - other.LocalCenterOfMass.Z)).FirstOrDefault();
                    bestCell = top ?? new BlockPos(0, 0, 0, 0);
                    bestLocal = new Vec3d(bestCell.X + 0.5, bestCell.Y + 0.95, bestCell.Z + 0.5);
                }
            }
            if (best == null) { reason = claimBlocked ? "" : "sling-notarget"; return false; }

            var endWorld = best.LocalToWorld(bestLocal);
            double dist = Math.Clamp(hookWorld.DistanceTo(endWorld), 2.5, 16.0);
            double slingLen = Math.Max(dist + 0.4, 4.0);
            var spec = new RopeSpec
            {
                Kind = "sling",
                Texture = "game:block/metal/sheet/iron1",
                Thickness = 0.08,
                KgPerBlock = 1.2,
                Breaks = 300000.0, // ~30 t heavy-lift braided iron cargo sling (absorbs dynamic liftoff shock cleanly)
                Stretch = 0.06,
                Chain = false,
                Grip = RopeGrip.None,
                Straight = false
            };
            var rope = atlas.AddRope(spec, RopeEnd.ToBody(Body.Id, hookLocal, hookCell), RopeEnd.ToBody(best.Id, bestLocal, bestCell), slingLen, slingLen);
            if (rope == null) { reason = "sling-notarget"; return false; }
            SlingRopeId = rope.Id;
            Body.SetTag(SlingTag, rope.Id.ToString("N"));
            best.Wake();
            Body.Wake();
            reason = "sling-attached";
            return true;
        }
    }
}
