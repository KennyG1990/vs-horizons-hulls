using System;
using System.Collections.Generic;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    public enum AlarmLevel { None = 0, Notice = 1, Caution = 2, Danger = 3 }

    public enum AlarmCause
    {
        None = 0,
        Traffic = 1,
        Terrain = 2,
        SinkRate = 3,
        Lift = 4,
        HoldFail = 5,
        AnchorDrag = 6,
        RotorShake = 7,
        Damage = 8,
        NoticeHold = 9,
        Air = 10,
        Crush = 11,
        Flood = 12
    }

    /// <summary>
    /// Crew Alerting System (CAS) &amp; TCAS/GPWS for ships equipped with a <c>horizonshulls:alarmbell-*</c> block (#18).
    /// Evaluates traffic CPA, forward terrain/cliffs/trees, excessive sink rate, lift exhaustion, and system faults
    /// at ~6.7 Hz (WatchHelms 150 ms cadence) with minimal allocations (&lt; 0.1 ms/tick for 20 ships).
    /// </summary>
    public sealed class ShipAlarm
    {
        public const double SilenceDurationSec = 30.0;
        const double TrafficCautionTime = 20.0, TrafficCautionGap = 30.0;
        const double TrafficDangerTime = 8.0, TrafficDangerGap = 10.0;
        const double TerrainCautionTime = 15.0, TerrainDangerTime = 6.0;
        const double SinkCautionTime = 10.0, SinkDangerTime = 4.0;

        delegate void ConsiderAlert(AlarmLevel lvl, AlarmCause cause, double urgency, double tEvent, string key, params object[] args);

        readonly Ship ship;
        readonly HashSet<Guid> tetheredBuf = new();
        readonly BlockPos probe = new(0);

        public AlarmLevel Level { get; private set; }
        public AlarmCause Cause { get; private set; }
        public double Urgency { get; private set; }
        public double TimeToEvent { get; private set; } = double.PositiveInfinity;
        public string MessageKey { get; private set; } = "";
        public object[] MessageArgs { get; private set; } = Array.Empty<object>();
        public bool Silenced { get; private set; }

        /// <summary>Total bell sounds triggered (monotonically increasing; useful for automated tests).</summary>
        public int RingCount { get; private set; }
        public string LastSound { get; private set; } = "";

        double silenceUntil = -1, silencedLevel, heavyFor, damageUntil = -1, noticeUntil = -1, nextRingAt = -1;
        AlarmCause silencedCause;
        AlarmLevel prevLevel;
        int prevProps = -1, prevWings = -1;
        Holds prevHolds;
        bool initialized;

        public ShipAlarm(Ship ship) => this.ship = ship;

        /// <summary>Silences the currently ringing alarm for 30 seconds. A higher level or new Danger cause breaks silence immediately.</summary>
        public bool Silence(double nowSec)
        {
            if (Level == AlarmLevel.None) return false;
            silenceUntil = nowSec + SilenceDurationSec;
            silencedLevel = (int)Level;
            silencedCause = Cause;
            Silenced = true;
            return true;
        }

        /// <summary>Notifies the alarm that a blade, wing, or structural drive component just broke off (called before Lost/Broken lists are drained).</summary>
        public void NotifyDamage(double nowSec) => damageUntil = Math.Max(damageUntil, nowSec + 6.0);

        /// <summary>Notifies the alarm that an automated hold or voyage dropped unexpectedly (triggers a single-stroke Notice).</summary>
        public void NotifyHoldDropped(double nowSec) => noticeUntil = Math.Max(noticeUntil, nowSec + 3.0);

        /// <summary>Formats the active alarm message in the requested language, or empty string when quiet.</summary>
        public string Format(string language = "en")
        {
            if (Level == AlarmLevel.None || string.IsNullOrEmpty(MessageKey)) return "";
            var resolved = MessageArgs;
            if (Cause == AlarmCause.Traffic && MessageArgs.Length == 3)
            {
                resolved = new object[]
                {
                    Lang.GetL(language, "horizonshulls:" + MessageArgs[0]),
                    MessageArgs[1],
                    Lang.GetL(language, "horizonshulls:" + MessageArgs[2])
                };
            }
            return Lang.GetL(language, "horizonshulls:" + MessageKey, resolved);
        }

        /// <summary>
        /// Computes the ship's true horizontal clearance radius and world vertical span [minY, maxY],
        /// covering both the main hull/envelope and any roped overhead balloons.
        /// </summary>
        public static void WorldEnvelope(Ship s, out double radius, out double minY, out double maxY)
        {
            var p = s.Body.Position;
            minY = p.Y - s.Keel;
            maxY = minY + s.TopRelKeel;
            radius = Math.Max(2.0, s.HullHalfSpan);
            var bals = s.Balloons;
            for (int i = 0; i < bals.Count; i++)
            {
                var b = bals[i];
                double br = Math.Max(2.0, b.BoundingRadius);
                double dx = b.Position.X - p.X, dz = b.Position.Z - p.Z;
                double hReach = Math.Sqrt(dx * dx + dz * dz) + br * 0.75;
                if (hReach > radius) radius = hReach;
                double bLo = b.Position.Y - br * 0.75;
                double bHi = b.Position.Y + br * 0.75;
                if (bLo < minY) minY = bLo;
                if (bHi > maxY) maxY = bHi;
            }
        }

        /// <summary>
        /// Evaluates all hazards and drives spatial bell audio when active and unsilenced.
        /// </summary>
        public void Evaluate(
            double dt,
            double nowSec,
            IReadOnlyList<Ship> allShips,
            IReadOnlyCollection<IRope> ropes,
            IBlockAccessor ba,
            Action<string, Vec3d, float, float, float> playSound)
        {
            if (!ship.HasAlarm)
            {
                Reset();
                return;
            }

            // Track sudden propulsion/wing loss and unexpected hold release while underway.
            int curProps = ship.PropulsionCount;
            int curWings = ship.WingCount;
            bool underway = !ship.Anchored && !ship.Berthed && (ship.Flying || ship.Body.LinearVelocity.LengthSq() > 0.25);
            if (!initialized)
            {
                initialized = true;
                prevProps = curProps;
                prevWings = curWings;
                prevHolds = ship.Man.On;
            }
            else
            {
                if (underway && (curProps < prevProps || curWings < prevWings || ship.Lost.Count > 0 || ship.Broken.Count > 0))
                    damageUntil = Math.Max(damageUntil, nowSec + 6.0);
                if (underway && !ship.HasSteersman && prevHolds != Holds.None && ship.Man.On == Holds.None)
                    noticeUntil = Math.Max(noticeUntil, nowSec + 3.0);
                prevProps = curProps;
                prevWings = curWings;
                prevHolds = ship.Man.On;
            }

            AlarmLevel bestLevel = AlarmLevel.None;
            AlarmCause bestCause = AlarmCause.None;
            double bestUrgency = 0;
            double bestTime = double.PositiveInfinity;
            string bestKey = "";
            object[] bestArgs = Array.Empty<object>();

            void Consider(AlarmLevel lvl, AlarmCause cause, double urgency, double tEvent, string key, params object[] args)
            {
                if (lvl == AlarmLevel.None) return;
                if (lvl > bestLevel || (lvl == bestLevel && urgency > bestUrgency))
                {
                    bestLevel = lvl;
                    bestCause = cause;
                    bestUrgency = Math.Clamp(urgency, 0.0, 1.0);
                    bestTime = tEvent;
                    bestKey = key;
                    bestArgs = args ?? Array.Empty<object>();
                }
            }

            var v = ship.Body.LinearVelocity;
            double horizSpeed = Math.Sqrt(v.X * v.X + v.Z * v.Z);
            bool airborne = ship.Flying || (!ship.Body.OnGround && ship.Body.SubmergedBlocks == 0);
            bool quietTraffic = ship.Anchored || ship.Berthed || (!airborne && horizSpeed < 0.5 && ship.Body.OnGround);

            // 1. Traffic (TCAS — 3D Closest Point of Approach against all other ships)
            if (!quietTraffic && allShips.Count > 1)
                CheckTraffic(allShips, ropes, Consider);

            // 2. Terrain ahead (GPWS — cliffs, hills, trees, canopies along 3D flight path)
            if (airborne && !ship.Anchored && !ship.Berthed && horizSpeed >= 1.5)
                CheckTerrain(ba, horizSpeed, Consider);

            // 3. Sink rate near ground (GPWS — ignores normal gentle landings <= 1.2 b/s)
            if (airborne && !ship.Anchored && !ship.Berthed && v.Y < -1.3)
                CheckSinkRate(ba, v.Y, Consider);

            // 4. Too heavy / lift running out
            if (ship.Flying && !ship.Anchored && !ship.Berthed)
                CheckLift(dt, v.Y, Consider);
            else
                heavyFor = 0;

            // 4b. Submarine cabin oxygen & hull crush pressure
            if (ship.HasBallast || ship.CabinAir < 0.99 || ship.HullStrain >= 0.75)
            {
                if (ship.HullStrain >= 0.92)
                    Consider(AlarmLevel.Danger, AlarmCause.Crush, 0.98, 0, "alarm-crush-danger");
                else if (ship.HullStrain >= 0.75)
                    Consider(AlarmLevel.Caution, AlarmCause.Crush, 0.78, 0, "alarm-crush-caution");
                if (ship.CabinAir <= 0.10)
                    Consider(AlarmLevel.Danger, AlarmCause.Air, 0.95, 0, "alarm-air-danger");
                else if (ship.CabinAir <= 0.25)
                    Consider(AlarmLevel.Caution, AlarmCause.Air, 0.70, 0, "alarm-air-caution");
            }

            // 4c. Hull breach & bilge flooding alerts (#8)
            double worstFlood = ship.WorstFloodShare;
            if (worstFlood >= 0.45)
                Consider(AlarmLevel.Danger, AlarmCause.Flood, 0.96, 0, "alarm-flood-danger");
            else if (ship.TotalLeakArea > 0 || worstFlood >= 0.15)
                Consider(AlarmLevel.Caution, AlarmCause.Flood, 0.82, 0, "alarm-flood-caution");

            // 5. System cautions & notices (anchor drag, failing hold, rotor shake, low rotor RPM / VRS, damage, hold dropped)
            if (ship.IsHelicopter && ship.Flying && !ship.Anchored && !ship.Berthed)
            {
                if (ship.HeliVrsWarning)
                    Consider(AlarmLevel.Danger, AlarmCause.SinkRate, 0.92, 0, "alarm-heli-vrs");
                else if (ship.HeliRpmFrac > 0.05 && ship.HeliRpmFrac < 0.85)
                    Consider(AlarmLevel.Caution, AlarmCause.Lift, 0.84, 0, "alarm-heli-rpm");
                else if (ship.TailAtStop)
                    Consider(AlarmLevel.Caution, AlarmCause.Lift, 0.83, 0, "alarm-heli-tail");
            }
            if (ship.AnchorDragging)
                Consider(AlarmLevel.Caution, AlarmCause.AnchorDrag, 0.7, 0, "alarm-anchor-caution");
            if (ship.Shakes > HubEntity.Bolts * 0.85)
                Consider(AlarmLevel.Caution, AlarmCause.RotorShake, 0.85, 0, "alarm-shake-caution");
            if (nowSec < damageUntil)
                Consider(AlarmLevel.Caution, AlarmCause.Damage, 0.75, 0, "alarm-damage-caution");
            if (!ship.Anchored && !ship.Berthed && ship.Man.Failing != Holds.None)
                Consider(AlarmLevel.Caution, AlarmCause.HoldFail, 0.5, 0, "alarm-hold-caution");
            if (nowSec < noticeUntil)
                Consider(AlarmLevel.Notice, AlarmCause.NoticeHold, 0.2, 0, "alarm-notice-hold");

            Level = bestLevel;
            Cause = bestCause;
            Urgency = bestUrgency;
            TimeToEvent = bestTime;
            MessageKey = bestKey;
            MessageArgs = bestArgs;

            // Update silence state: clears automatically when quiet, after 30 s, on level escalation, or on a new Danger cause.
            if (Level == AlarmLevel.None)
            {
                Silenced = false;
                silenceUntil = -1;
                prevLevel = AlarmLevel.None;
                return;
            }
            if (Silenced)
            {
                bool escalated = (int)Level > silencedLevel || (Level == AlarmLevel.Danger && Cause != silencedCause);
                if (nowSec >= silenceUntil || escalated)
                {
                    Silenced = false;
                    silenceUntil = -1;
                }
            }

            // Drive spatial bell audio from the alarm bell's world position so everyone aboard hears it.
            if (!Silenced)
            {
                if (Level == AlarmLevel.Notice)
                {
                    if (prevLevel == AlarmLevel.None)
                        Ring(playSound, "effect/receptionbell", 1.0f, 0.65f, nowSec, double.PositiveInfinity);
                }
                else if (Level == AlarmLevel.Caution)
                {
                    if (prevLevel < AlarmLevel.Caution || nowSec >= nextRingAt)
                        Ring(playSound, "effect/deepbell", 1.15f, 0.75f, nowSec, 2.0);
                }
                else if (Level == AlarmLevel.Danger)
                {
                    double interval = 1.0 - 0.75 * Urgency; // 1.0 s down to 0.25 s as impact nears
                    float pitch = (float)(1.0 + 0.35 * Urgency);
                    if (prevLevel < AlarmLevel.Danger || nowSec >= nextRingAt)
                        Ring(playSound, "creature/bell/alarm", pitch, 0.9f, nowSec, interval);
                }
            }
            prevLevel = Level;
        }

        void Ring(Action<string, Vec3d, float, float, float> playSound, string sound, float pitch, float volume, double nowSec, double nextInterval)
        {
            RingCount++;
            LastSound = sound;
            nextRingAt = double.IsInfinity(nextInterval) ? double.PositiveInfinity : nowSec + nextInterval;
            float range = Math.Max(44f, (float)(ship.Body.BoundingRadius + 24.0));
            playSound?.Invoke(sound, ship.AlarmWorldPos, pitch, range, volume);
        }

        void Reset()
        {
            Level = AlarmLevel.None;
            Cause = AlarmCause.None;
            Urgency = 0;
            TimeToEvent = double.PositiveInfinity;
            MessageKey = "";
            MessageArgs = Array.Empty<object>();
            Silenced = false;
            silenceUntil = -1;
            prevLevel = AlarmLevel.None;
            heavyFor = 0;
        }

        void CheckTraffic(IReadOnlyList<Ship> allShips, IReadOnlyCollection<IRope> ropes, ConsiderAlert consider)
        {
            tetheredBuf.Clear();
            if (ropes != null && ropes.Count > 0)
            {
                Guid selfId = ship.Body.Id;
                foreach (var r in ropes)
                {
                    if (r.A.Tie == RopeTie.Body && r.B.Tie == RopeTie.Body)
                    {
                        if (r.A.BodyId == selfId) tetheredBuf.Add(r.B.BodyId);
                        else if (r.B.BodyId == selfId) tetheredBuf.Add(r.A.BodyId);
                    }
                }
            }

            var p1 = ship.Body.Position;
            var v1 = ship.Body.LinearVelocity;
            WorldEnvelope(ship, out double r1, out double y1Lo0, out double y1Hi0);
            var fwd = ship.Forward;
            double fx = fwd.X, fz = fwd.Z;
            double fLen = Math.Sqrt(fx * fx + fz * fz);
            if (fLen > 1e-4) { fx /= fLen; fz /= fLen; } else { fx = 1; fz = 0; }
            double sx = -fz, sz = fx; // starboard unit vector

            for (int i = 0; i < allShips.Count; i++)
            {
                var other = allShips[i];
                if (ReferenceEquals(other, ship) || other.Body.Id == ship.Body.Id) continue;
                if (tetheredBuf.Contains(other.Body.Id)) continue;

                var p2 = other.Body.Position;
                var v2 = other.Body.LinearVelocity;
                double dpx = p2.X - p1.X, dpy = p2.Y - p1.Y, dpz = p2.Z - p1.Z;
                double distSq = dpx * dpx + dpy * dpy + dpz * dpz;
                if (distSq > 450 * 450) continue; // > 450 b out cannot collide within 20 s at airship speeds

                double dvx = v2.X - v1.X, dvy = v2.Y - v1.Y, dvz = v2.Z - v1.Z;
                double dv2 = dvx * dvx + dvy * dvy + dvz * dvz;
                if (dv2 < 0.0025) continue; // < 0.05 b/s relative velocity (moving together on parallel course)

                double dot = dpx * dvx + dpy * dvy + dpz * dvz;
                if (dot >= 0) continue; // moving apart or abeam — never converging

                WorldEnvelope(other, out double r2, out double y2Lo0, out double y2Hi0);
                double sumR = r1 + r2;

                double GapAt(double t)
                {
                    double cx = dpx + dvx * t, cz = dpz + dvz * t;
                    double gapH = Math.Max(0.0, Math.Sqrt(cx * cx + cz * cz) - sumR);
                    double aLo = y1Lo0 + v1.Y * t, aHi = y1Hi0 + v1.Y * t;
                    double bLo = y2Lo0 + v2.Y * t, bHi = y2Hi0 + v2.Y * t;
                    double gapV = Math.Max(0.0, Math.Max(aLo - bHi, bLo - aHi));
                    return Math.Sqrt(gapH * gapH + gapV * gapV);
                }

                double dist = Math.Sqrt(distSq);
                double closing = -dot / Math.Max(0.1, dist);
                double gapNow = GapAt(0);
                // Ignore gentle side-by-side formation sway (< 0.20 b/s) unless hulls are already within Danger clearance (<= 10 b).
                if (closing < 0.20 && gapNow > TrafficDangerGap) continue;

                // Convexity of |dp + dv*t|^2: exact minimum gap over [0, T] occurs at t = min(tStar, T).
                double tStar = -dot / dv2;
                double tDanger = Math.Min(tStar, TrafficDangerTime);
                double gapDanger = GapAt(tDanger);
                double tCaution = Math.Min(tStar, TrafficCautionTime);
                double gapCaution = GapAt(tCaution);

                AlarmLevel lvl = AlarmLevel.None;
                double urg = 0;
                double tEvent = tCaution;
                if (gapDanger <= TrafficDangerGap)
                {
                    lvl = AlarmLevel.Danger;
                    tEvent = tDanger;
                    urg = Math.Clamp(1.0 - tDanger / TrafficDangerTime, 0.05, 1.0);
                }
                else if (gapCaution <= TrafficCautionGap)
                {
                    lvl = AlarmLevel.Caution;
                    tEvent = tCaution;
                    urg = Math.Clamp(1.0 - tCaution / TrafficCautionTime, 0.05, 1.0);
                }
                if (lvl == AlarmLevel.None) continue;

                // Relative direction & clear evasion cue (never tells a surface boat to climb or descend).
                double ahead = dpx * fx + dpz * fz;
                double right = dpx * sx + dpz * sz;
                string dirKey = ahead > Math.Abs(right) * 2.0 ? "alarm-dir-ahead"
                    : ahead < -Math.Abs(right) * 1.5 ? "alarm-dir-astern"
                    : ahead >= -3.0 ? (right >= 0 ? "alarm-dir-ahead-right" : "alarm-dir-ahead-left")
                    : (right >= 0 ? "alarm-dir-right" : "alarm-dir-left");

                string evadeKey;
                if (ship.CanFly)
                {
                    evadeKey = dpy > 4.0 ? "alarm-evade-descend"
                        : right < -2.0 ? "alarm-evade-right-climb"
                        : right > 2.0 ? "alarm-evade-left-climb"
                        : "alarm-evade-climb";
                }
                else
                {
                    evadeKey = right < -2.0 ? "alarm-evade-right"
                        : right > 2.0 ? "alarm-evade-left"
                        : "alarm-evade-turn";
                }

                int dispDist = Math.Max(5, (int)(Math.Round(Math.Max(0.0, dist - sumR) / 5.0) * 5));
                string msgKey = lvl == AlarmLevel.Danger ? "alarm-traffic-danger" : "alarm-traffic-caution";
                consider(lvl, AlarmCause.Traffic, urg, tEvent, msgKey, dirKey, dispDist, evadeKey);
            }
        }

        void CheckTerrain(IBlockAccessor ba, double horizSpeed, ConsiderAlert consider)
        {
            if (ba == null) return;
            var p = ship.Body.Position;
            var v = ship.Body.LinearVelocity;
            double ux = v.X / horizSpeed, uz = v.Z / horizSpeed;
            double sx = -uz, sz = ux; // perpendicular across velocity
            WorldEnvelope(ship, out double envRadius, out double keelY, out double topY);
            double shipHeight = Math.Max(3.0, topY - keelY);
            double halfSpan = Math.Clamp(ship.HullHalfWidth, 1.5, 16.0);
            double nose = Math.Max(2.0, ship.HullHalfLength + 1.0);
            double frontReach = Math.Max(nose, envRadius);
            // Scale caution lead time for heavy low-turn-authority airships (up to 30 s) so full-speed turns clear cliffs; nimble craft keep 15 s.
            double cautionTime = ship.HasRudder && ship.TurnPower > 1e-5
                ? Math.Clamp(Math.Sqrt(Math.PI / ship.TurnPower) * 1.15, TerrainCautionTime, 30.0)
                : TerrainCautionTime;
            double maxDist = Math.Min(220.0 + frontReach, horizSpeed * cautionTime + frontReach);
            int underRainY = ba.GetRainMapHeightAt((int)Math.Floor(p.X), (int)Math.Floor(p.Z));
            bool gentleDescent = v.Y < 0 && v.Y >= -1.2;

            double bestT = double.PositiveInfinity;
            double bestDist = 0;

            for (int lane = -1; lane <= 1; lane++)
            {
                double offX = sx * (lane * halfSpan);
                double offZ = sz * (lane * halfSpan);
                for (double d = nose + 1.0; d <= maxDist; d += 1.0)
                {
                    double clearDist = Math.Max(0.0, d - frontReach);
                    double t = clearDist / horizSpeed;
                    if (t >= bestT) break;
                    int gx = (int)Math.Floor(p.X + offX + ux * d);
                    int gz = (int)Math.Floor(p.Z + offZ + uz * d);
                    int rainY = ba.GetRainMapHeightAt(gx, gz);
                    double predKeel = keelY + v.Y * t;
                    // Quick reject: column is entirely below our projected keel path (climbing over a low hill stays quiet!).
                    if (rainY + 1.0 < predKeel - 0.25) continue;
                    // During a gentle landing over flat ground (rainY <= underRainY + 1), don't false-alarm while still clear above flat ground.
                    if (gentleDescent && rainY <= underRainY + 1 && keelY > rainY + 0.8) continue;

                    int yLo = Math.Max(1, (int)Math.Floor(predKeel + 0.5));
                    int yHi = Math.Min(ba.MapSizeY - 1, (int)Math.Ceiling(predKeel + shipHeight));
                    if (!HasObstacleInSpan(ba, gx, gz, yLo, yHi, rainY)) continue;

                    bestT = t;
                    bestDist = Math.Max(5.0, clearDist);
                    break;
                }
            }

            if (bestT <= TerrainDangerTime)
            {
                int disp = Math.Max(5, (int)(Math.Round(bestDist / 5.0) * 5));
                consider(AlarmLevel.Danger, AlarmCause.Terrain, 1.0 - bestT / TerrainDangerTime, bestT, "alarm-terrain-danger", disp);
            }
            else if (bestT <= cautionTime)
            {
                int disp = Math.Max(5, (int)(Math.Round(bestDist / 5.0) * 5));
                consider(AlarmLevel.Caution, AlarmCause.Terrain, 1.0 - bestT / cautionTime, bestT, "alarm-terrain-caution", disp);
            }
        }

        bool HasObstacleInSpan(IBlockAccessor ba, int gx, int gz, int yLo, int yHi, int rainY)
        {
            // Case A: top of column lies within our vertical flight envelope (check rainY and rainY-1 for snow/grass-capped cliffs & tree canopies).
            if (rainY <= yHi)
            {
                if (IsObstacleBlock(ba, gx, rainY, gz, checkSurfaceFluid: true)) return true;
                if (rainY - 1 >= yLo && IsObstacleBlock(ba, gx, rainY - 1, gz, checkSurfaceFluid: false)) return true;
                return false;
            }
            // Case B: rainY rises above our top (tall mountain, cliff, bridge, or tall tree): probe across [yLo, yHi] so skybridges above yHi stay clear while cliffs/trunks/canopies inside [yLo, yHi] trigger.
            for (int y = yLo; y <= yHi; y += 3)
                if (IsObstacleBlock(ba, gx, y, gz, checkSurfaceFluid: false)) return true;
            return IsObstacleBlock(ba, gx, yHi, gz, checkSurfaceFluid: false);
        }

        bool IsObstacleBlock(IBlockAccessor ba, int gx, int gy, int gz, bool checkSurfaceFluid)
        {
            if (gy <= 0 || gy >= ba.MapSizeY) return false;
            probe.Set(gx, gy, gz);
            if (ba.GetChunkAtBlockPos(probe) == null) return false;
            var blk = ba.GetBlock(probe, BlockLayersAccess.MostSolid);
            if (blk == null || blk.Id == 0 || blk.IsLiquid()) return false;
            bool isObstacle = blk.CollisionBoxes is { Length: > 0 } || blk.BlockMaterial == EnumBlockMaterial.Leaves;
            if (!isObstacle) return false;
            if (checkSurfaceFluid)
            {
                var fluid = ba.GetBlock(probe, BlockLayersAccess.Fluid);
                if (fluid != null && fluid.Id != 0 && fluid.IsLiquid()) return false;
            }
            return true;
        }

        void CheckSinkRate(IBlockAccessor ba, double vy, ConsiderAlert consider)
        {
            double agl = ship.Clearance(ba);
            if (agl <= 1.2 && vy > -1.8) return; // gentle touchdown
            double ttg = agl / Math.Max(0.1, -vy);
            if (ttg <= SinkDangerTime && vy < -2.0)
            {
                consider(AlarmLevel.Danger, AlarmCause.SinkRate, 1.0 - ttg / SinkDangerTime, ttg, "alarm-sink-danger", Math.Max(1, (int)Math.Round(ttg)));
            }
            else if (ttg <= SinkCautionTime && vy < -1.3)
            {
                consider(AlarmLevel.Caution, AlarmCause.SinkRate, 1.0 - ttg / SinkCautionTime, ttg, "alarm-sink-caution", Math.Max(1, (int)Math.Round(ttg)));
            }
        }

        void CheckLift(double dt, double vy, ConsiderAlert consider)
        {
            if (!ship.Balloon && !ship.HasRotors) { heavyFor = 0; return; }
            bool overweight = ship.TooHeavy || (ship.MostLift + ship.MostRaised) < ship.Mass * 0.995;
            if (overweight) heavyFor += dt; else heavyFor = 0;
            bool fullEffort = ship.Balloon ? ship.Flame > 0.90 : ship.Raise > 0.90;
            if (overweight && vy < -0.5 && fullEffort)
                consider(AlarmLevel.Danger, AlarmCause.Lift, 0.9, 0, ship.Balloon ? "alarm-lift-danger" : "alarm-lift-danger-rotors");
            else if (heavyFor >= 1.5)
                consider(AlarmLevel.Caution, AlarmCause.Lift, 0.6, 0, "alarm-lift-caution");
        }
    }
}
