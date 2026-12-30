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
    public sealed partial class Voyage
    {
        public const double CaptureDist = 10.0;
        public const double CaptureVert = 4.5;
        public const double CaptureSpeed = 2.4;
        /// <summary>So far her crew throws a line at the end of a voyage, and so fast she may still be. The lines are far stronger than her engines, and they stop her.</summary>
        const double LineReach = 22.0, LineSpeed = 3.2;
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
        double stallTimer;
        double noProgressTimer;
        /// <summary>So long she has been moving about close to an open place without coming to rest on it.</summary>
        double about;
        /// <summary>How high her keel has been on this voyage while she could not get on, so that climbing counts as getting on.</summary>
        double highest = double.NegativeInfinity; bool anew;
        double bestDist = double.MaxValue;
        /// <summary>How far down she has come since she last got nearer. Every block of it counts as getting on: with few burners under a large balloon she needs minutes to come down to her place.</summary>
        double sunk = double.MaxValue;
        /// <summary>The place the helmsman chose. Nothing when another mod sent her.</summary>
        public Goal Goal { get; private set; }
        /// <summary>So close is close enough. At a beacon she need not stop over the very spot.</summary>
        double room;
        /// <summary>What to tell those aboard about the voyage that has just ended, and where it went.</summary>
        internal (string Key, Goal Goal)? News;
        /// <summary>How far it still is.</summary>
        public double Left => Running && TargetCenter != null ? FlatDist(ship.Body.Position, TargetCenter) : 0;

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
            // This may be where she was going. Any other voyage ends before she lies at a berth.
            if (Running && berthPos != null && berthPos.Equals(TargetBerth)) { State = VoyageState.Berthing; SaveVoyageTag(); }
            else if (State != VoyageState.Berthing || berthPos != null) CancelVoyage();
            ship.Man.Release(Holds.Heading | Holds.Speed | Holds.Place);
            if (ship.Anchored) ship.RaiseAnchor();
            ActiveBerth = true;
            Clamped = false;
            if (berthPos != null) refused.Remove(berthPos);
            LastError = null;
            BerthPos = berthPos?.Copy();
            BerthOrigin = originWorld.Clone();
            BerthHeading = Ship.Wrap(headingRad);
            BerthFlying = keepFlying ?? ship.Flying;
            if (BerthFlying && !ship.Flying) ship.EnsureFlying();
            berthCheckTimer = 0;
            ship.Steer = 0; ship.Throttle = 0; ship.Trim = 0; ship.Climb = 0;
            ship.CyclicPitch = 0; ship.CyclicRoll = 0; ship.Pedal = 0; ship.AutoRoll = 0;
            ship.Body.SetTag(KeepChunksTag, "1");          // she still moves, so the land has to be there until she is fast
            MakeFast();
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
            bool held = Clamped || settling;
            ActiveBerth = settling = false;
            Clamped = false;
            BerthPos = null;
            BerthOrigin = null;
            cooldown = Math.Max(cooldown, cooldownSec);
            // Always clear any voyage state/tag when undocking (prevents stale Berthing VoyageTag resurrection on restart).
            if (State != VoyageState.Idle)
            {
                State = VoyageState.Idle;
                TargetBerth = null;
                TargetOrigin = TargetCenter = null; Goal = null; room = 0;
                ship.Body.SetTag(Ship.VoyageTag, null);
            }
            ship.Body.SetTag(Ship.BerthTag, null);
            ship.Body.SetTag(KeepChunksTag, null);
            if (held)
            {
                ship.Body.LinearVelocity = new Vec3d();
                ship.Body.AngularVelocity = new Vec3d();
                ship.Body.IsAnchored = false;
                ReleaseRopedBalloons();
            }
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
            ForgetLand();
            Goal = null; room = 0;
            stallTimer = 0;
            noProgressTimer = 0;
            bestDist = sunk = double.MaxValue;
            ship.Body.SetTag(Ship.VoyageTag, null);
            ship.Body.SetTag(KeepChunksTag, null);
        }

        // ------------------------------------------------------------ GoThere command

        /// <summary>Starts an open-air voyage to an exact destination pose (and optional berth block). Returns status tuple [kind, codeOrState, message].</summary>
        public string[] StartVoyage(Vec3d destPos, double headingRad, BlockPos berthPos, BlockFacing berthOutward, Goal goal = null, double closeEnough = 0)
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
                State = VoyageState.Arrived; Goal = goal;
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
            Goal = goal; room = closeEnough; News = null;
            ship.Trim = 0; ship.Climb = 0;
            LastError = null;
            stallTimer = 0;
            noProgressTimer = 0;
            bestDist = sunk = double.MaxValue;
            about = 0;
            highest = double.NegativeInfinity; anew = false;
            ForgetLand();
            home = ship.Body.Position.Clone();
            ship.Man.BeginFlight();

            double dist = FlatDist(ship.Body.Position, center);
            double dy = Math.Abs((ship.Body.Position.Y - ship.Keel) - keelY);
            var n = WayOut(TargetBerth, center, head);
            if (TargetBerth != null && (n == null || CanCatch(ship.Body.Position, n)) && dist < CaptureDist && dy < CaptureVert && ship.Body.LinearVelocity.Length() < CaptureSpeed)
            {
                State = VoyageState.Berthing;
                EngageBerth(TargetBerth, TargetOrigin, TargetHeading, true);
                SaveVoyageTag();
                return new[] { "underway", "Berthing" };
            }
            if (TargetBerth == null && dist < Math.Max(4.0, room) && dy < 2.5 && ship.Body.LinearVelocity.Length() < 2.2)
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
            State = VoyageState.Arrived; Tell("voyage-arrived");
            ship.Body.SetTag(Ship.VoyageTag, null);
            ship.Body.SetTag(KeepChunksTag, null);
            ship.HoldHeight = room > 0 ? Math.Max(TargetKeelY, ship.Body.Position.Y - ship.Keel) : TargetKeelY;
            ship.Throttle = 0;
            ship.Steer = 0;
            if (ship.HasSteersman && TargetCenter != null)
            {
                ship.Man.Heading = null;
                ship.Man.Speed = null;
                if (room > 0) ship.Man.Hold(Holds.Place);          // close enough is where she is, not where she might still go
                else ship.Man.Place = new Vec3d(TargetCenter.X, 0, TargetCenter.Z);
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
            world = ba ?? world;
            if (refused.Count > 0 && !ActiveBerth && ship.Man.Place == null) refused.RemoveAll(q => FlatDist(ship.Body.Position, q.ToVec3d()) > CaptureDist + ship.Body.BoundingRadius + 4);
            if (!ActiveBerth) return;

            // Detect berths broken/removed offline or across server restarts.
            if (BerthPos != null && ba != null && (berthCheckTimer += dt) >= 1.0)
            {
                berthCheckTimer = 0;
                if (ba.GetChunkAtBlockPos(BerthPos) != null && ba.GetBlock(BerthPos) is not BlockBerth)
                {
                    LetGoAshore("voyage-no-berth", 2.0);
                    return;
                }
            }

            ship.Steer = 0; ship.Throttle = 0; ship.Trim = 0; ship.Climb = 0;
            ship.CyclicPitch = 0; ship.CyclicRoll = 0; ship.Pedal = 0; ship.AutoRoll = 0;
            if (BerthFlying && !ship.Flying) ship.EnsureFlying();

            var targetQ = UprightQuat(BerthHeading);
            var targetCom = ComForOrigin(BerthOrigin, targetQ);

            // The lines draw her in. Only when she lies there to within a hand is she made fast, exactly in her place.
            if (!Clamped && !settling && !DrawIn(dt, targetCom, targetQ)) return;
            ship.Body.IsAnchored = true;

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
                    State = VoyageState.Arrived; Tell("voyage-arrived");
                    ship.Body.SetTag(Ship.VoyageTag, null);
                }
                return;
            }

            // The last hand's breadth, towards exact BerthOrigin and upright BerthHeading (slerping pitch, roll, and yaw together).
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
                ship.Body.SetTag(KeepChunksTag, null);
                SaveBerthTag();
                if (State == VoyageState.Berthing)
                {
                    State = VoyageState.Arrived; Tell("voyage-arrived");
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
            bool canVoyage = ship.Balloon || ship.HasRotors, alone = Goal != null && !ship.HasSteersman;
            if (!canVoyage || alone || (!ship.IsHelicopter && (!ship.HasEngine || ship.MostThrust < 1 || !ship.HasRudder)))
            {
                string why = !canVoyage ? "cannot-fly" : alone ? "no-steersman" : (!ship.HasEngine || ship.MostThrust < 1) ? "no-engine" : "no-rudder";
                Tell("voyage-" + why); HandBack(); ship.Throttle = 0; ship.Steer = 0; LastError = why;
                return;
            }

            ship.EnsureFlying();
            var pos = ship.Body.Position;
            var vel = ship.Body.LinearVelocity;
            var wind = ship.Body.Wind;
            double keelY = pos.Y - ship.Keel;
            // She makes for the water or the air in front of a quay, not for the quay, so that she comes to it from outside.
            var n = WayOut(TargetBerth, TargetCenter, TargetHeading);
            // From far away she keeps well off, so that coming from behind she gets round it, and the lines can reach her when she is there.
            var aimAt = n == null ? TargetCenter : TargetCenter + n * (FlatDist(pos, TargetCenter) > 30 ? 15 : 6);
            double dx = aimAt.X - pos.X, dz = aimAt.Z - pos.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            double dy = TargetKeelY - keelY, near = FlatDist(pos, TargetCenter);
            double speed = Math.Sqrt(vel.X * vel.X + vel.Z * vel.Z);

            if (State == VoyageState.Takeoff)
            {
                // Climb clear of ground/water before accelerating into cruise (ships starting aloft at skyports already have clear >= 2.2).
                double clear = ship.Height(ba);
                LookAhead(dt, ba, pos, dx, dz, dist, keelY);
                double aim = Keel();
                ship.HoldHeight = clear < 2.5 ? Math.Min(under, Math.Max(aim, keelY + 3.0 - clear)) : aim;
                ship.Throttle = 0; ship.Steer = 0;
                if (keelY > highest + 1) { highest = keelY; noProgressTimer = 0; }
                else if ((noProgressTimer += dt) >= StallTimeoutSec * 2.0) { Stall(); return; }
                // Beside a quay she rises above it first, or she would catch on it when she turns. Only when something above keeps her down she tries all the same.
                if (clear >= 2.2 && (keelY >= stands || noProgressTimer > 15 && vel.Y < .02))
                {
                    State = dist <= ApproachDist ? VoyageState.Approach : VoyageState.Cruise;
                    if (State == VoyageState.Approach) ship.Man.ResetDrive();
                    stallTimer = noProgressTimer = Grace(dist, wind); bestDist = dist;
                    SaveVoyageTag();
                }
                return;
            }

            // Hold the altitude of the destination during Cruise and Approach, or more where the land in between is higher.
            LookAhead(dt, ba, pos, dx, dz, dist, keelY);
            ship.HoldHeight = Keel();

            double windSpeed = Math.Sqrt(wind.X * wind.X + wind.Z * wind.Z); about = dist >= 40 ? 0 : speed > .15 ? about + dt : about;
            // Arrival & final-approach berth check!
            if (TargetBerth != null)
            {
                // Check berth availability on final approach (well clear of any parked ship's hull/balloon) so arriving ships hold off cleanly instead of colliding.
                double checkRange = LineReach + ship.Body.BoundingRadius + 6.0;
                if (near < checkRange && ba.GetChunkAtBlockPos(TargetBerth) != null)
                {
                    bool exists = ba.GetBlock(TargetBerth) is BlockBerth;
                    bool busy = false;
                    if (checkBerth != null) (exists, busy) = checkBerth(TargetBerth);
                    if (!exists || busy)
                    {
                        LastError = !exists ? "no-berth" : "berth-busy"; Tell("voyage-" + LastError);
                        CancelVoyage(); StayHere(null);          // she may still be above a hill or a roof
                        return;
                    }
                }
                if (near < (n == null ? CaptureDist : LineReach) && (n == null || CanCatch(pos, n)) && Math.Abs(dy) < CaptureVert && speed < (n == null ? CaptureSpeed : LineSpeed))
                {
                    // Re-verify berth still exists and is unoccupied right before docking (never merge two ships or clamp to air!).
                    bool exists = ba.GetChunkAtBlockPos(TargetBerth) != null && ba.GetBlock(TargetBerth) is BlockBerth;
                    bool busy = false;
                    if (checkBerth != null) (exists, busy) = checkBerth(TargetBerth);
                    if (!exists || busy)
                    {
                        LastError = !exists ? "no-berth" : "berth-busy"; Tell("voyage-" + LastError);
                        CancelVoyage(); StayHere(null);          // she may still be above a hill or a roof
                        return;
                    }
                    State = VoyageState.Berthing;
                    EngageBerth(TargetBerth, TargetOrigin, TargetHeading, true);
                    SaveVoyageTag();
                    return;
                }
            }
            else if (dist < Math.Max(room, 4.5 + GameMath.Clamp(about / 15 - 2, 0, 8)) && (Math.Abs(dy) < 2.5 || room > 0 && dy < 0 && Math.Abs(vel.Y) < .15 && TargetKeelY < Keel() - 1) && speed < 2.2)          // near is good enough after a while, but not for a ship that something holds
            {
                CompleteOpenAirArrival();
                return;
            }

            // Stall/unreachable timeout (e.g. impassable headwind, wall, or vertical overhang).
            // Valid arrivals have already returned above, so any non-arriving voyage making no new best-distance progress
            // (including blocked within CaptureDist or orbiting an obstacle) must eventually trip "stalled" and clear atlas.keepChunks.
            double closing = dist > 1e-4 ? (vel.X * dx + vel.Z * dz) / dist : 0;
            if (ship.Man.Anew && !anew) { anew = true; stallTimer = noProgressTimer = 0; }          // she went round and round, and has stopped to try once more
            bool nearer = dist < bestDist - 1.5, down = keelY < sunk - 1 && keelY > Keel(); if (nearer || down) sunk = keelY;
            if (nearer || down || Gains(keelY))          // climbing over a mountain is getting on too
            {
                bestDist = Math.Min(bestDist, dist);
                stallTimer = Math.Min(0, stallTimer);
                noProgressTimer = Math.Min(0, noProgressTimer);
            }
            else
            {
                noProgressTimer += dt;
                if (dist <= 80.0 && closing > 0.25)
                    stallTimer = Math.Max(Math.Min(0, stallTimer), stallTimer - 0.5 * dt);
                else
                    stallTimer += dt;
                if (stallTimer >= StallTimeoutSec || noProgressTimer >= StallTimeoutSec * 2.0)
                {
                    Stall();
                    return;
                }
            }

            var prevState = State;
            // In still air the last 120 blocks to an open place are flown by a plan, see Foresight. At a quay the lines do the rest from far off.
            bool useStation = n == null && windSpeed < 0.8 && dist <= 120.0 && speed < 4;
            if (useStation) State = VoyageState.Approach;
            else if ((dist > 150.0 || (n != null || windSpeed > 1.2) && !ship.IsHelicopter) && State == VoyageState.Approach) State = VoyageState.Cruise;          // the wind may get up on the way in
            if (State != prevState)
            {
                // How she is steered changes, not how she is getting on: the wind may change it over and over.
                if (State == VoyageState.Approach)
                {
                    ship.Man.ResetDrive();
                    if (wait != null)
                    {
                        // Where she comes to a stand, not where she began to wait.
                        var v = ship.Body.LinearVelocity; double fast = Math.Sqrt(v.X * v.X + v.Z * v.Z), on = fast < .1 ? 0 : Math.Min(Stops(fast), Math.Max(0, Math.Min(tooHigh, sight) - 6)) / fast;
                        wait = pos.AddCopy(v.X * on, 0, v.Z * on);
                    }
                }
                stallTimer = Math.Min(0, stallTimer);
                SaveVoyageTag();
            }

            if (ship.IsHelicopter || State == VoyageState.Approach)
            {
                ship.Man.LoseCount();
                ship.Man.DriveTo(wait ?? aimAt, dt);
                return;
            }

            // Before land that is too high, or not known yet, she waits until she has climbed or it is.
            ship.Man.FlyTo(dx, dz, Within(Math.Min(tooHigh, sight)), dt, n != null);
        }

        void Tell(string key) { if (Goal != null) News = (key, Goal); }

        /// <summary>The helmsman has changed their mind. She stops and stays where she is.</summary>
        public void StopHere()
        {
            if (!Running) return;
            var quay = BerthPos ?? TargetBerth;
            HandBack(); StayHere(quay);
        }

        /// <summary>Somebody has taken the helm. She stays at the altitude she has now, not the one she was on her way to.</summary>
        internal void HandBack()
        {
            if (!Running) return;
            if (ActiveBerth) Undock();
            CancelVoyage();
            StayUp();
        }

        /// <summary>She is let go from the quay, or the quay is gone. When the lines were still drawing her in she stays where she is, or she would drift off with nobody at the helm.</summary>
        internal void LetGoAshore(string why, double cooldownSec = 12.0)
        {
            bool drawnIn = Running; var quay = BerthPos;
            if (drawnIn) Tell(why);
            Undock(cooldownSec);
            if (drawnIn) StayHere(quay);
        }

        /// <summary>She keeps the altitude she has. A helicopter that climbs or sinks gets a moment to stop that.</summary>
        void StayUp() => ship.HoldHeight = ship.Body.Position.Y - ship.Keel + (ship.IsHelicopter ? Math.Clamp(ship.Body.LinearVelocity.Y, -2, 3) * .6 : 0);

        /// <summary>The quay she was let go from does not take her again until she has been away.</summary>
        void StayHere(BlockPos quay)
        {
            if (quay != null && !refused.Contains(quay)) refused.Add(quay);
            StayUp();
            ship.Throttle = 0; ship.Steer = 0;
            if (ship.HasSteersman && ship.Flying) ship.Man.Hold(Holds.Place);
        }

        /// <summary>When she sets out close to the place, the wind first carries her away from it while she turns. For so long that is no sign that she does not get through.</summary>
        static double Grace(double dist, Vec3d wind) => dist < 100 && wind.X * wind.X + wind.Z * wind.Z > 1 ? -StallTimeoutSec : 0;

        /// <summary>Something keeps her from getting on. She stays where she is.</summary>
        void Stall()
        {
            Tell("voyage-stalled"); CancelVoyage(); StayHere(null);
            LastError = "stalled";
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
            MakeFast();
            if (Clamped) { ship.Body.IsAnchored = true; AnchorRopedBalloons(); }
            else ship.Body.SetTag(KeepChunksTag, "1");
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
                ((int)State).ToString(CultureInfo.InvariantCulture),
                room.ToString("0.##", CultureInfo.InvariantCulture),
                Goal == null ? "" : "=" + (Goal.Beacon == default ? "" : Goal.Beacon.ToString("N"))          // chosen at the helm. The name stays out: every client gets this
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
            room = p.Length >= 12 && double.TryParse(p[10], NumberStyles.Float, CultureInfo.InvariantCulture, out double r) && double.IsFinite(r) ? r : 0;
            Goal = p.Length >= 12 && p[11].StartsWith('=') ? new Goal { Berth = TargetBerth?.Copy(), Beacon = Guid.TryParse(p[11].AsSpan(1), out var beacon) ? beacon : default } : null;
            if (p.Length >= 10 && int.TryParse(p[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int st)
                && st is >= (int)VoyageState.Takeoff and <= (int)VoyageState.Berthing)
                State = ActiveBerth ? VoyageState.Berthing : (VoyageState)st;
            else
                State = ActiveBerth ? VoyageState.Berthing : VoyageState.Cruise;
            if (!ActiveBerth && Running) ship.Body.SetTag(KeepChunksTag, "1");
            stallTimer = 0;
            noProgressTimer = 0;
            bestDist = sunk = double.MaxValue;
        }

        static double FlatDist(Vec3d a, Vec3d b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }
}
