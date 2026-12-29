using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    public enum VoyageState { Idle, Takeoff, Cruise, Approach, Berthing, Arrived }

    /// <summary>
    /// Exact berth clamping (smooth draw-in + zero-drift holding + zero-jolt release) and open-air "go there" autopilot for a <see cref="Ship"/> (#36).
    /// </summary>
    public sealed class Voyage
    {
        public const double CaptureDist = 10.0;
        public const double CaptureVert = 4.5;
        public const double CaptureSpeed = 2.4;
        const double DrawMoveSpeed = 1.6;       // blocks/s while drawing smoothly into the berth
        const double DrawTurnSpeed = 0.65;      // rad/s while squaring heading/level
        const double SnapPosEps = 0.015;
        const double SnapAngEps = 0.008;
        const double StallTimeoutSec = 150.0;
        const double ApproachDist = 18.0;
        const string KeepChunksTag = "atlas.keepChunks";

        readonly Ship ship;

        // ---- Berth clamp state ----
        public bool ActiveBerth { get; private set; }
        public bool Clamped { get; private set; }
        public BlockPos BerthPos { get; private set; }
        public Vec3d BerthOrigin { get; private set; }
        public double BerthHeading { get; private set; }
        public bool BerthFlying { get; private set; }
        readonly Dictionary<Guid, (Vec3d LocalPos, AtlasQuatD LocalRot)> ropedOffsets = new();
        double cooldown;
        double berthCheckTimer;

        // ---- Open-air voyage state ----
        public VoyageState State { get; private set; } = VoyageState.Idle;
        public BlockPos TargetBerth { get; private set; }
        public Vec3d TargetOrigin { get; private set; }
        public Vec3d TargetCenter { get; private set; }
        public double TargetHeading { get; private set; }
        public double TargetKeelY { get; private set; }
        public string LastError { get; private set; }
        double valve;
        double stallTimer;
        double noProgressTimer;
        double bestDist = double.MaxValue;

        public bool Running => State is VoyageState.Takeoff or VoyageState.Cruise or VoyageState.Approach or VoyageState.Berthing;
        public bool OnCooldown() => cooldown > 0;

        public Voyage(Ship ship) => this.ship = ship;

        // ------------------------------------------------------------ quaternion & geometry helpers

        static AtlasQuatD QuatNorm(AtlasQuatD q)
        {
            double n = Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            return n > 1e-12 ? new AtlasQuatD(q.X / n, q.Y / n, q.Z / n, q.W / n) : new AtlasQuatD(0, 0, 0, 1);
        }

        static AtlasQuatD QuatConj(AtlasQuatD q) => new(-q.X, -q.Y, -q.Z, q.W);

        static AtlasQuatD QuatMul(AtlasQuatD a, AtlasQuatD b) => new(
            a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
            a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
            a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        static Vec3d QuatRot(AtlasQuatD q, Vec3d v)
        {
            double tx = 2.0 * (q.Y * v.Z - q.Z * v.Y);
            double ty = 2.0 * (q.Z * v.X - q.X * v.Z);
            double tz = 2.0 * (q.X * v.Y - q.Y * v.X);
            return new Vec3d(
                v.X + q.W * tx + (q.Y * tz - q.Z * ty),
                v.Y + q.W * ty + (q.Z * tx - q.X * tz),
                v.Z + q.W * tz + (q.X * ty - q.Y * tx));
        }

        static double QuatAngle(AtlasQuatD a, AtlasQuatD b)
        {
            double dot = Math.Abs(a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W);
            return 2.0 * Math.Acos(Math.Min(1.0, dot));
        }

        static AtlasQuatD QuatSlerp(AtlasQuatD a, AtlasQuatD b, double t)
        {
            double dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
            if (dot < 0) { b = new AtlasQuatD(-b.X, -b.Y, -b.Z, -b.W); dot = -dot; }
            if (dot > 0.9999)
                return QuatNorm(new AtlasQuatD(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t, a.W + (b.W - a.W) * t));
            double theta = Math.Acos(Math.Min(1.0, dot));
            double s = Math.Sin(theta);
            double wa = Math.Sin((1.0 - t) * theta) / s;
            double wb = Math.Sin(t * theta) / s;
            return QuatNorm(new AtlasQuatD(a.X * wa + b.X * wb, a.Y * wa + b.Y * wb, a.Z * wa + b.Z * wb, a.W * wa + b.W * wb));
        }

        /// <summary>Upright quaternion that points this ship's bow along world bearing <paramref name="bearingRad"/> (radians towards port from east).</summary>
        public AtlasQuatD UprightQuat(double bearingRad)
        {
            double bowLocal = Math.Atan2(-ship.Bow.Normali.Z, ship.Bow.Normali.X);
            double yaw = Ship.Wrap(bearingRad - bowLocal);
            return new AtlasQuatD(0, Math.Sin(yaw * 0.5), 0, Math.Cos(yaw * 0.5));
        }

        static Vec3d RotateY(Vec3d v, double yaw)
        {
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            return new Vec3d(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
        }

        double YawForBearing(double bearingRad) => Ship.Wrap(bearingRad - Math.Atan2(-ship.Bow.Normali.Z, ship.Bow.Normali.X));

        /// <summary>World center-of-mass position corresponding to local (0,0,0) at <paramref name="originWorld"/> with upright <paramref name="bearingRad"/>.</summary>
        public Vec3d ComForOrigin(Vec3d originWorld, double bearingRad) =>
            originWorld + RotateY(ship.Body.LocalCenterOfMass, YawForBearing(bearingRad));

        /// <summary>World center-of-mass position corresponding to local (0,0,0) at <paramref name="originWorld"/> with arbitrary orientation <paramref name="rot"/>.</summary>
        Vec3d ComForOrigin(Vec3d originWorld, AtlasQuatD rot) =>
            originWorld + QuatRot(rot, ship.Body.LocalCenterOfMass);

        /// <summary>Local (0,0,0) world position corresponding to world center-of-mass <paramref name="comWorld"/> with upright <paramref name="bearingRad"/>.</summary>
        public Vec3d OriginForCom(Vec3d comWorld, double bearingRad) =>
            comWorld - RotateY(ship.Body.LocalCenterOfMass, YawForBearing(bearingRad));

        /// <summary>
        /// Computes exact berth alignment so the ship's deck floor stands flush with <paramref name="berthPos"/>.Y
        /// and its outermost non-cloth hull/cabin/wing block sits 0.05 blocks outside the berth face along <paramref name="outward"/>.
        /// </summary>
        public (Vec3d OriginWorld, Vec3d CenterWorld, double HeadingRad, double KeelY) PoseForBerth(BlockPos berthPos, BlockFacing outward, double? wantHeading = null)
        {
            double h1 = Math.Atan2(-outward.Normali.X, -outward.Normali.Z);
            double h2 = Ship.Wrap(h1 + Math.PI);
            double heading = wantHeading ?? (Math.Abs(Ship.Wrap(h1 - ship.Bearing)) <= Math.Abs(Ship.Wrap(h2 - ship.Bearing)) ? h1 : h2);
            double yaw = YawForBearing(heading);
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw);

            // Measure structural footprint (excluding overhead balloon cloth, mouths, and rigging so wide envelopes overhang cleanly
            // while upper cabins, decks, and stub wings stay clear of the skyport platform).
            var cells = ship.Body.GetBlockPositions();
            int deckY = ship.DeckY;
            double minProj = double.MaxValue, sumX = 0, sumZ = 0; int count = 0;
            double ox = outward.Normali.X, oz = outward.Normali.Z;
            for (int i = 0; i < cells.Count; i++)
            {
                var p = cells[i];
                string c = ship.Body.GetBlockCode(p.X, p.Y, p.Z);
                if (c != null && (c.Contains("balloon") || c.Contains("rigging") || c.StartsWith("horizonshulls:mouth"))) continue;
                for (int dx = 0; dx <= 1; dx++)
                    for (int dz = 0; dz <= 1; dz++)
                    {
                        double lx = p.X + dx, lz = p.Z + dz;
                        double rx = lx * cy + lz * sy;
                        double rz = -lx * sy + lz * cy;
                        double proj = rx * ox + rz * oz;
                        if (proj < minProj) minProj = proj;
                    }
                sumX += p.X + 0.5; sumZ += p.Z + 0.5; count++;
            }
            if (count == 0) { minProj = 0; sumX = ship.Body.LocalCenterOfMass.X; sumZ = ship.Body.LocalCenterOfMass.Z; count = 1; }
            double mx = sumX / count, mz = sumZ / count;
            double hullMidX = mx * cy + mz * sy, hullMidZ = -mx * sy + mz * cy;

            // Align nearest structural face to berthPos face + 0.05 blocks clearance; center lengthwise on berth; deck floor flush with berthPos.Y.
            double berthFaceX = berthPos.X + 0.5 + ox * 0.55;
            double berthFaceZ = berthPos.Z + 0.5 + oz * 0.55;
            double tx = -oz, tz = ox;
            double berthTan = (berthPos.X + 0.5) * tx + (berthPos.Z + 0.5) * tz;
            double hullMidTan = hullMidX * tx + hullMidZ * tz;
            double origOut = (berthFaceX * ox + berthFaceZ * oz) - minProj;
            double origTan = berthTan - hullMidTan;

            var origin = new Vec3d(origOut * ox + origTan * tx, berthPos.Y - deckY, origOut * oz + origTan * tz);
            var com = ComForOrigin(origin, heading);
            double keelY = origin.Y + ship.Low;
            return (origin, com, heading, keelY);
        }

        /// <summary>Computes exact upright pose placing the ship's horizontal CoM at (worldPos.X, worldPos.Z) and keel at worldPos.Y.</summary>
        public (Vec3d OriginWorld, Vec3d CenterWorld, double HeadingRad, double KeelY) PoseForPoint(Vec3d worldPos, double headingRad)
        {
            double comY = worldPos.Y + ship.Keel;
            var com = new Vec3d(worldPos.X, comY, worldPos.Z);
            var origin = OriginForCom(com, headingRad);
            return (origin, com, Ship.Wrap(headingRad), worldPos.Y);
        }

        // ------------------------------------------------------------ berthing & undocking

        public bool EngageBerth(BlockPos berthPos, Vec3d originWorld, double headingRad, bool? keepFlying = null)
        {
            if (originWorld == null || !double.IsFinite(originWorld.X) || !double.IsFinite(originWorld.Y) || !double.IsFinite(originWorld.Z) || !double.IsFinite(headingRad))
                return false;
            // Cancel any unrelated or stale voyage before clamping to a berth.
            if (State != VoyageState.Berthing || (berthPos != null && !berthPos.Equals(TargetBerth)))
                CancelVoyage();
            ship.Man.Release(Holds.Heading | Holds.Speed | Holds.Place);
            if (ship.Anchored) ship.RaiseAnchor();
            ActiveBerth = true;
            Clamped = false;
            BerthPos = berthPos?.Copy();
            BerthOrigin = originWorld.Clone();
            BerthHeading = Ship.Wrap(headingRad);
            BerthFlying = keepFlying ?? ship.Flying;
            if (BerthFlying && !ship.Flying) ship.EnsureFlying();
            berthCheckTimer = 0;
            ship.Steer = 0; ship.Throttle = 0; ship.Trim = 0; ship.Climb = 0;
            ship.CyclicPitch = 0; ship.CyclicRoll = 0; ship.Pedal = 0; ship.AutoRoll = 0;
            ship.Body.IsAnchored = true;
            ship.Body.SetTag(KeepChunksTag, null);
            ship.Body.LinearVelocity = new Vec3d();
            ship.Body.AngularVelocity = new Vec3d();
            AnchorRopedBalloons();
            SaveBerthTag();
            return true;
        }

        void AnchorRopedBalloons()
        {
            ropedOffsets.Clear();
            var hullInv = QuatConj(QuatNorm(ship.Body.Rotation));
            var hullOrig = ship.Body.LocalToWorld(new Vec3d());
            foreach (var b in ship.Balloons)
            {
                var relPos = QuatRot(hullInv, b.Position - hullOrig);
                var relRot = QuatNorm(QuatMul(hullInv, QuatNorm(b.Rotation)));
                ropedOffsets[b.Id] = (relPos, relRot);
                b.IsAnchored = true;
                b.LinearVelocity = new Vec3d();
                b.AngularVelocity = new Vec3d();
            }
        }

        void SyncRopedBalloons(Vec3d hullOrig, AtlasQuatD hullQ)
        {
            if (ship.Balloons.Count == 0) { if (ropedOffsets.Count > 0) ropedOffsets.Clear(); return; }
            var hullInv = QuatConj(hullQ);
            foreach (var b in ship.Balloons)
            {
                if (!ropedOffsets.TryGetValue(b.Id, out var off))
                {
                    off = (QuatRot(hullInv, b.Position - hullOrig), QuatNorm(QuatMul(hullInv, QuatNorm(b.Rotation))));
                    ropedOffsets[b.Id] = off;
                }
                b.IsAnchored = true;
                var wantPos = hullOrig + QuatRot(hullQ, off.LocalPos);
                var wantRot = QuatNorm(QuatMul(hullQ, off.LocalRot));
                if (b.Position.SquareDistanceTo(wantPos) > 1e-8 || QuatAngle(QuatNorm(b.Rotation), wantRot) > 1e-4)
                    b.SetPose(wantPos, wantRot);
            }
        }

        void ReleaseRopedBalloons()
        {
            foreach (var b in ship.Balloons)
            {
                b.IsAnchored = false;
                b.LinearVelocity = new Vec3d();
                b.AngularVelocity = new Vec3d();
                b.Wake();
            }
            ropedOffsets.Clear();
        }

        public bool Undock(double cooldownSec = 12.0)
        {
            if (!ActiveBerth) return false;
            ActiveBerth = false;
            Clamped = false;
            BerthPos = null;
            BerthOrigin = null;
            cooldown = Math.Max(cooldown, cooldownSec);
            // Always clear any voyage state/tag when undocking (prevents stale Berthing VoyageTag resurrection on restart).
            if (State != VoyageState.Idle)
            {
                State = VoyageState.Idle;
                TargetBerth = null;
                TargetOrigin = TargetCenter = null;
                ship.Body.SetTag(Ship.VoyageTag, null);
            }
            ship.Body.SetTag(Ship.BerthTag, null);
            ship.Body.SetTag(KeepChunksTag, null);
            ship.Body.LinearVelocity = new Vec3d();
            ship.Body.AngularVelocity = new Vec3d();
            ship.Body.IsAnchored = false;
            ReleaseRopedBalloons();
            ship.PrepareZeroJoltRelease();
            ship.Body.Wake();
            return true;
        }

        public void CancelVoyage()
        {
            if (!Running && State != VoyageState.Arrived)
            {
                if (ship.Body.Tags.ContainsKey(KeepChunksTag)) ship.Body.SetTag(KeepChunksTag, null);
                return;
            }
            State = VoyageState.Idle;
            TargetBerth = null;
            TargetOrigin = TargetCenter = null;
            stallTimer = 0;
            noProgressTimer = 0;
            bestDist = double.MaxValue;
            ship.Body.SetTag(Ship.VoyageTag, null);
            ship.Body.SetTag(KeepChunksTag, null);
        }

        // ------------------------------------------------------------ GoThere command

        /// <summary>Starts an open-air voyage to an exact destination pose (and optional berth block). Returns status tuple [kind, codeOrState, message].</summary>
        public string[] StartVoyage(Vec3d destPos, double headingRad, BlockPos berthPos, BlockFacing berthOutward)
        {
            if (destPos == null || !double.IsFinite(destPos.X) || !double.IsFinite(destPos.Y) || !double.IsFinite(destPos.Z)
                || (berthPos == null ? !double.IsFinite(headingRad) : double.IsInfinity(headingRad)))
                return new[] { "error", "bad-target", "Invalid destination coordinates or heading." };
            if (!ship.Balloon && !ship.HasRotors)
                return new[] { "error", "cannot-fly", "Ship cannot fly (open-air voyage requires balloon or lifting rotors)." };
            if (ship.MostLift + ship.MostRaised < ship.Mass * 1.01)
                return new[] { "error", "too-heavy", "Ship is too heavy to fly." };
            if (!ship.IsHelicopter && (!ship.HasEngine || ship.MostThrust < 1))
                return new[] { "error", "no-engine", "Ship has no working propulsion engine." };
            if (!ship.IsHelicopter && !ship.HasRudder)
                return new[] { "error", "no-rudder", "Ship has no rudder." };

            var (orig, center, head, keelY) = berthPos != null && berthOutward != null
                ? PoseForBerth(berthPos, berthOutward, double.IsNaN(headingRad) ? null : headingRad)
                : PoseForPoint(destPos, headingRad);

            // Already berthed at this exact destination?
            if (berthPos != null && ActiveBerth && Clamped && BerthOrigin.DistanceTo(orig) < 0.25 && Math.Abs(Ship.Wrap(BerthHeading - head)) < 0.05)
            {
                State = VoyageState.Arrived;
                TargetBerth = berthPos.Copy(); TargetOrigin = orig; TargetCenter = center; TargetHeading = head; TargetKeelY = keelY;
                return new[] { "arrived", "Berthed" };
            }

            // Release current berth or anchor cleanly before setting out.
            if (ActiveBerth) Undock(15.0);
            if (ship.Anchored) ship.RaiseAnchor();
            ship.Man.Release(Holds.Heading | Holds.Speed | Holds.Place);

            TargetBerth = berthPos?.Copy();
            TargetOrigin = orig;
            TargetCenter = center;
            TargetHeading = head;
            TargetKeelY = keelY;
            LastError = null;
            valve = 0;
            stallTimer = 0;
            noProgressTimer = 0;
            bestDist = double.MaxValue;
            ship.Man.ResetDrive();

            double dist = FlatDist(ship.Body.Position, center);
            double dy = Math.Abs((ship.Body.Position.Y - ship.Keel) - keelY);
            if (TargetBerth != null && dist < CaptureDist && dy < CaptureVert && ship.Body.LinearVelocity.Length() < CaptureSpeed)
            {
                State = VoyageState.Berthing;
                EngageBerth(TargetBerth, TargetOrigin, TargetHeading, true);
                SaveVoyageTag();
                return new[] { "underway", "Berthing" };
            }
            if (TargetBerth == null && dist < 4.0 && dy < 2.5 && ship.Body.LinearVelocity.Length() < 2.2)
            {
                CompleteOpenAirArrival();
                return new[] { "arrived", "Arrived" };
            }

            State = VoyageState.Takeoff;
            ship.EnsureFlying();
            ship.HoldHeight = Math.Max(keelY, ship.Body.Position.Y - ship.Keel);
            ship.Body.SetTag(KeepChunksTag, "1");
            SaveVoyageTag();
            return new[] { "underway", "Takeoff" };
        }

        void CompleteOpenAirArrival()
        {
            State = VoyageState.Arrived;
            ship.Body.SetTag(Ship.VoyageTag, null);
            ship.Body.SetTag(KeepChunksTag, null);
            ship.HoldHeight = TargetKeelY;
            ship.Throttle = 0;
            ship.Steer = 0;
            if (ship.HasSteersman && TargetCenter != null)
            {
                ship.Man.Heading = null;
                ship.Man.Speed = null;
                ship.Man.Place = new Vec3d(TargetCenter.X, 0, TargetCenter.Z);
            }
        }

        public string[] GetStatus()
        {
            var pos = ship.Body.Position;
            double dist = TargetCenter != null ? FlatDist(pos, TargetCenter) : 0;
            string kind = State == VoyageState.Arrived ? "arrived"
                : Running ? "underway"
                : ActiveBerth ? "berthed"
                : "idle";
            string detail = ActiveBerth ? (Clamped ? "Clamped" : "DrawingIn")
                : !string.IsNullOrEmpty(LastError) && State == VoyageState.Idle ? LastError
                : State.ToString();
            return new[]
            {
                kind, detail,
                pos.X.ToString("0.###", CultureInfo.InvariantCulture),
                (pos.Y - ship.Keel).ToString("0.###", CultureInfo.InvariantCulture),
                pos.Z.ToString("0.###", CultureInfo.InvariantCulture),
                ship.Bearing.ToString("0.###", CultureInfo.InvariantCulture),
                dist.ToString("0.##", CultureInfo.InvariantCulture)
            };
        }

        // ------------------------------------------------------------ per-tick execution

        public void StepBerth(double dt, IBlockAccessor ba = null)
        {
            if (cooldown > 0) cooldown = Math.Max(0, cooldown - dt);
            if (!ActiveBerth) return;

            // Detect berths broken/removed offline or across server restarts.
            if (BerthPos != null && ba != null && (berthCheckTimer += dt) >= 1.0)
            {
                berthCheckTimer = 0;
                if (ba.GetChunkAtBlockPos(BerthPos) != null && ba.GetBlock(BerthPos) is not BlockBerth)
                {
                    Undock(2.0);
                    return;
                }
            }

            ship.Body.IsAnchored = true;
            ship.Steer = 0; ship.Throttle = 0; ship.Trim = 0; ship.Climb = 0;
            ship.CyclicPitch = 0; ship.CyclicRoll = 0; ship.Pedal = 0; ship.AutoRoll = 0;
            if (BerthFlying && !ship.Flying) ship.EnsureFlying();

            var targetQ = UprightQuat(BerthHeading);
            var targetCom = ComForOrigin(BerthOrigin, targetQ);

            if (Clamped)
            {
                // Keep hull blocks locked to exact BerthOrigin even if cargo/block edits shift LocalCenterOfMass.
                var curOrigin = ship.Body.LocalToWorld(new Vec3d());
                var curQ = QuatNorm(ship.Body.Rotation);
                if (curOrigin.SquareDistanceTo(BerthOrigin) > 1e-8 || QuatAngle(curQ, targetQ) > 1e-4)
                    ship.Body.SetPose(targetCom, targetQ);
                SyncRopedBalloons(BerthOrigin, targetQ);
                if (State == VoyageState.Berthing)
                {
                    State = VoyageState.Arrived;
                    ship.Body.SetTag(Ship.VoyageTag, null);
                }
                return;
            }

            // Smooth draw-in towards exact BerthOrigin and upright BerthHeading (slerping pitch, roll, and yaw together).
            var curOrig = ship.Body.LocalToWorld(new Vec3d());
            var curRot = QuatNorm(ship.Body.Rotation);
            var diff = BerthOrigin - curOrig;
            double dist = diff.Length();
            double ang = QuatAngle(curRot, targetQ);

            if (dist <= SnapPosEps && ang <= SnapAngEps)
            {
                ship.Body.SetPose(targetCom, targetQ);
                SyncRopedBalloons(BerthOrigin, targetQ);
                Clamped = true;
                SaveBerthTag();
                if (State == VoyageState.Berthing)
                {
                    State = VoyageState.Arrived;
                    ship.Body.SetTag(Ship.VoyageTag, null);
                }
                return;
            }

            double moveStep = Math.Min(dist, Math.Max(0.15, Math.Min(DrawMoveSpeed, dist * 1.5)) * dt);
            var nextOrig = dist > 1e-6 ? curOrig + diff * (moveStep / dist) : BerthOrigin.Clone();
            double rotFrac = ang > 1e-6 ? Math.Min(1.0, (DrawTurnSpeed * dt) / ang) : 1.0;
            var nextQ = QuatSlerp(curRot, targetQ, rotFrac);
            ship.Body.SetPose(ComForOrigin(nextOrig, nextQ), nextQ);
            SyncRopedBalloons(nextOrig, nextQ);
        }

        public void StepVoyage(double dt, IBlockAccessor ba, System.Func<BlockPos, (bool Exists, bool Busy)> checkBerth = null)
        {
            if (!Running || ActiveBerth) return;
            bool canVoyage = ship.Balloon || ship.HasRotors;
            if (!canVoyage || (!ship.IsHelicopter && (!ship.HasEngine || ship.MostThrust < 1 || !ship.HasRudder)))
            {
                LastError = !canVoyage ? "cannot-fly" : (!ship.HasEngine || ship.MostThrust < 1) ? "no-engine" : "no-rudder";
                CancelVoyage();
                return;
            }

            ship.EnsureFlying();
            var pos = ship.Body.Position;
            var vel = ship.Body.LinearVelocity;
            var wind = ship.Body.Wind;
            double keelY = pos.Y - ship.Keel;
            double dx = TargetCenter.X - pos.X, dz = TargetCenter.Z - pos.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            double dy = TargetKeelY - keelY;
            double speed = Math.Sqrt(vel.X * vel.X + vel.Z * vel.Z);

            if (State == VoyageState.Takeoff)
            {
                // Climb clear of ground/water before accelerating into cruise (ships starting aloft at skyports already have clear >= 2.2).
                double clear = ship.Height(ba);
                ship.HoldHeight = clear < 2.5 ? Math.Max(TargetKeelY, keelY + 3.0 - clear) : TargetKeelY;
                ship.Throttle = 0; ship.Steer = 0;
                if (clear >= 2.2)
                {
                    State = dist <= ApproachDist ? VoyageState.Approach : VoyageState.Cruise;
                    if (State == VoyageState.Approach) ship.Man.ResetDrive();
                    stallTimer = 0; noProgressTimer = 0; bestDist = dist;
                    SaveVoyageTag();
                }
                return;
            }

            // Smoothly hold destination keel altitude during Cruise and Approach.
            ship.HoldHeight = TargetKeelY;

            // Arrival & final-approach berth check!
            if (TargetBerth != null)
            {
                // Check berth availability on final approach (well clear of any parked ship's hull/balloon) so arriving ships hold off cleanly instead of colliding.
                double checkRange = CaptureDist + ship.Body.BoundingRadius + 6.0;
                if (dist < checkRange && ba.GetChunkAtBlockPos(TargetBerth) != null)
                {
                    bool exists = ba.GetBlock(TargetBerth) is BlockBerth;
                    bool busy = false;
                    if (checkBerth != null) (exists, busy) = checkBerth(TargetBerth);
                    if (!exists || busy)
                    {
                        LastError = !exists ? "no-berth" : "berth-busy";
                        CancelVoyage();
                        ship.HoldHeight = TargetKeelY;
                        ship.Throttle = 0; ship.Steer = 0;
                        if (ship.HasSteersman) ship.Man.Hold(Holds.Place);
                        return;
                    }
                }
                if (dist < CaptureDist && Math.Abs(dy) < CaptureVert && speed < CaptureSpeed)
                {
                    // Re-verify berth still exists and is unoccupied right before docking (never merge two ships or clamp to air!).
                    bool exists = ba.GetChunkAtBlockPos(TargetBerth) != null && ba.GetBlock(TargetBerth) is BlockBerth;
                    bool busy = false;
                    if (checkBerth != null) (exists, busy) = checkBerth(TargetBerth);
                    if (!exists || busy)
                    {
                        LastError = !exists ? "no-berth" : "berth-busy";
                        CancelVoyage();
                        ship.HoldHeight = TargetKeelY;
                        ship.Throttle = 0; ship.Steer = 0;
                        if (ship.HasSteersman) ship.Man.Hold(Holds.Place);
                        return;
                    }
                    State = VoyageState.Berthing;
                    EngageBerth(TargetBerth, TargetOrigin, TargetHeading, true);
                    SaveVoyageTag();
                    return;
                }
            }
            else if (dist < 4.5 && Math.Abs(dy) < 2.5 && speed < 2.2)
            {
                CompleteOpenAirArrival();
                return;
            }

            // Stall/unreachable timeout (e.g. impassable headwind, wall, or vertical overhang).
            // Valid arrivals have already returned above, so any non-arriving voyage making no new best-distance progress
            // (including blocked within CaptureDist or orbiting an obstacle) must eventually trip "stalled" and clear atlas.keepChunks.
            double closing = dist > 1e-4 ? (vel.X * dx + vel.Z * dz) / dist : 0;
            if (dist < bestDist - 1.5)
            {
                bestDist = dist;
                stallTimer = 0;
                noProgressTimer = 0;
            }
            else
            {
                noProgressTimer += dt;
                if (dist <= 80.0 && closing > 0.25)
                    stallTimer = Math.Max(0, stallTimer - 0.5 * dt);
                else
                    stallTimer += dt;
                if (stallTimer >= StallTimeoutSec || noProgressTimer >= StallTimeoutSec * 2.0)
                {
                    LastError = "stalled";
                    CancelVoyage();
                    ship.Throttle = 0; ship.Steer = 0;
                    return;
                }
            }

            double windSpeed = Math.Sqrt(wind.X * wind.X + wind.Z * wind.Z);
            var prevState = State;
            // In calm/light air within 65 blocks (or any time close & slow), Steersman.DriveTo pivots on the spot and glides straight to exact arrival.
            bool useStation = (windSpeed < 0.8 && dist <= 65.0 && speed < 2.2) || (dist <= 16.0 && speed < 1.6);
            if (useStation) State = VoyageState.Approach;
            else if (dist > 80.0 && State == VoyageState.Approach) State = VoyageState.Cruise;
            if (State != prevState)
            {
                if (State == VoyageState.Approach) ship.Man.ResetDrive();
                stallTimer = 0; noProgressTimer = 0; bestDist = dist;
                SaveVoyageTag();
            }

            if (ship.IsHelicopter || State == VoyageState.Approach)
            {
                ship.Man.DriveTo(TargetCenter, dt);
                return;
            }

            // Proven 2D wind-corrected open-air Cruise & decelerating approach:
            // scale braking deceleration gently with windSpeed (0.055 in calm air avoids long-leg full-speed overshoot, 0.12 in crosswinds keeps brisk crabbing authority).
            double decel = GameMath.Clamp(0.055 + 0.025 * windSpeed, 0.055, 0.12);
            double maxGround = Math.Min(6.0, Math.Sqrt(2.0 * decel * Math.Max(0, dist - 2.5)) + 0.45);
            double ux = dist > 1e-4 ? dx / dist : Math.Cos(TargetHeading);
            double uz = dist > 1e-4 ? dz / dist : -Math.Sin(TargetHeading);
            double vGx = ux * maxGround, vGz = uz * maxGround;

            // Wind-corrected air velocity vector: vAir = vGround - wind.
            double vAx = vGx - wind.X, vAz = vGz - wind.Z;
            double wantAir = Math.Sqrt(vAx * vAx + vAz * vAz);
            double wantHead = wantAir > 0.15 ? Math.Atan2(-vAz, vAx) : Math.Atan2(-uz, ux);

            // PD rudder steering toward wantHead (with RudderFlow sign matching Steersman so reverse wash never steers backwards).
            // Center the rudder during forward-motion reverse braking so strong reverse slipstream does not slew the hull sideways.
            double along = vel.X * ux + vel.Z * uz;
            double off = Ship.Wrap(wantHead - ship.Bearing);
            double power = GameMath.Clamp(ship.TurnPower, 1e-4, 0.3);
            double wantRate = Math.Sign(off) * Math.Min(0.30, Math.Min(Math.Sqrt(1.1 * power * Math.Abs(off)), 2.0 * Math.Sqrt(power) * Math.Abs(off)));
            double rudderCmd = (Math.Abs(off) <= 0.55 && along > 0.3 && ship.RudderFlow < -0.5)
                ? 0
                : GameMath.Clamp((wantRate - ship.Turning) / (3.0 * power), -1, 1) * GameMath.Clamp(ship.RudderFlow / 0.3, -1, 1);
            ship.Steer += GameMath.Clamp(rudderCmd - ship.Steer, -1.5 * dt, 1.5 * dt);

            double most = ship.MostThrust;
            if (most < 1) { ship.Throttle = 0; return; }

            if (Math.Abs(off) > 0.55)
            {
                // Pivot tightly on the spot using alternating prop wash instead of surging wide off-course while misaligned.
                double bow = ship.Bearing, fx = Math.Cos(bow), fz = -Math.Sin(bow);
                double goes = vel.X * fx + vel.Z * fz;
                double wash = (goes > 0.25 ? -0.35 : 0.35);
                ship.Throttle += GameMath.Clamp(wash - ship.Throttle, -0.6 * dt, 0.6 * dt);
                valve = 0;
                return;
            }
            double targetAir = Math.Min(wantAir * Math.Max(0.25, Math.Cos(off)), 7.0);
            if (along > maxGround + 0.30)
                targetAir = Math.Min(targetAir, ship.Airspeed - (along - maxGround) * 2.2);

            double err = targetAir - ship.Airspeed;
            double force = valve * most + ship.Moves * err / 6.0;
            if (force > -0.5 * most && force < most || err * valve < 0)
                valve = GameMath.Clamp(valve + ship.Moves * err / 6.0 / most * 0.06 * dt, -0.5, 1.0);
            double want = GameMath.Clamp(force / most, -0.5, 0.9);
            want += GameMath.Clamp(2.0 * (want - ship.Thrust / most), -0.4, 0.4);
            ship.Throttle += GameMath.Clamp(GameMath.Clamp(want, -0.5, 0.9) - ship.Throttle, -0.5 * dt, 0.5 * dt);
        }

        // ------------------------------------------------------------ persistence

        void SaveBerthTag()
        {
            if (!ActiveBerth || BerthOrigin == null) { ship.Body.SetTag(Ship.BerthTag, null); return; }
            string s = string.Join(";", new[]
            {
                (BerthPos != null ? 1 : 0).ToString(CultureInfo.InvariantCulture),
                (BerthPos?.X ?? 0).ToString(CultureInfo.InvariantCulture),
                (BerthPos?.Y ?? 0).ToString(CultureInfo.InvariantCulture),
                (BerthPos?.Z ?? 0).ToString(CultureInfo.InvariantCulture),
                BerthOrigin.X.ToString("0.####", CultureInfo.InvariantCulture),
                BerthOrigin.Y.ToString("0.####", CultureInfo.InvariantCulture),
                BerthOrigin.Z.ToString("0.####", CultureInfo.InvariantCulture),
                BerthHeading.ToString("0.#####", CultureInfo.InvariantCulture),
                (BerthFlying ? 1 : 0).ToString(CultureInfo.InvariantCulture),
                (Clamped ? 1 : 0).ToString(CultureInfo.InvariantCulture)
            });
            ship.Body.SetTag(Ship.BerthTag, s);
        }

        public void RestoreBerthTag(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            var p = raw.Split(';');
            if (p.Length < 10) return;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hasPos)) return;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bx)
                || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int by)
                || !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bz)) return;
            if (!double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double ox)
                || !double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double oy)
                || !double.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double oz)
                || !double.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double hd)) return;
            if (!double.IsFinite(ox) || !double.IsFinite(oy) || !double.IsFinite(oz) || !double.IsFinite(hd)) return;
            BerthPos = hasPos != 0 ? new BlockPos(bx, by, bz, 0) : null;
            BerthOrigin = new Vec3d(ox, oy, oz);
            BerthHeading = Ship.Wrap(hd);
            BerthFlying = p[8] == "1";
            Clamped = p[9] == "1";
            ActiveBerth = true;
            ship.Body.IsAnchored = true;
            AnchorRopedBalloons();
        }

        void SaveVoyageTag()
        {
            if (!Running || TargetOrigin == null || TargetCenter == null) { ship.Body.SetTag(Ship.VoyageTag, null); return; }
            string s = string.Join(";", new[]
            {
                (TargetBerth != null ? 1 : 0).ToString(CultureInfo.InvariantCulture),
                (TargetBerth?.X ?? 0).ToString(CultureInfo.InvariantCulture),
                (TargetBerth?.Y ?? 0).ToString(CultureInfo.InvariantCulture),
                (TargetBerth?.Z ?? 0).ToString(CultureInfo.InvariantCulture),
                TargetOrigin.X.ToString("0.####", CultureInfo.InvariantCulture),
                TargetOrigin.Y.ToString("0.####", CultureInfo.InvariantCulture),
                TargetOrigin.Z.ToString("0.####", CultureInfo.InvariantCulture),
                TargetHeading.ToString("0.#####", CultureInfo.InvariantCulture),
                TargetKeelY.ToString("0.####", CultureInfo.InvariantCulture),
                ((int)State).ToString(CultureInfo.InvariantCulture)
            });
            ship.Body.SetTag(Ship.VoyageTag, s);
        }

        public void RestoreVoyageTag(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            var p = raw.Split(';');
            if (p.Length < 9) return;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hasPos)) return;
            if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bx)
                || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int by)
                || !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int bz)) return;
            if (!double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double ox)
                || !double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double oy)
                || !double.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double oz)
                || !double.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double hd)
                || !double.TryParse(p[8], NumberStyles.Float, CultureInfo.InvariantCulture, out double ky)) return;
            if (!double.IsFinite(ox) || !double.IsFinite(oy) || !double.IsFinite(oz) || !double.IsFinite(hd) || !double.IsFinite(ky)) return;
            TargetBerth = hasPos != 0 ? new BlockPos(bx, by, bz, 0) : null;
            TargetOrigin = new Vec3d(ox, oy, oz);
            TargetHeading = Ship.Wrap(hd);
            TargetCenter = ComForOrigin(TargetOrigin, TargetHeading);
            TargetKeelY = ky;
            if (p.Length >= 10 && int.TryParse(p[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int st)
                && st is >= (int)VoyageState.Takeoff and <= (int)VoyageState.Berthing)
                State = ActiveBerth ? VoyageState.Berthing : (VoyageState)st;
            else
                State = ActiveBerth ? VoyageState.Berthing : VoyageState.Cruise;
            if (!ActiveBerth && Running) ship.Body.SetTag(KeepChunksTag, "1");
            stallTimer = 0;
            noProgressTimer = 0;
            bestDist = double.MaxValue;
        }

        static double FlatDist(Vec3d a, Vec3d b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }
}
