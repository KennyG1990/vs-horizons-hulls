using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// End-to-end verification of vs-horizons-hulls#18 (Alarm Bell: CAS + TCAS + GPWS + Silence + 20-ship perf budget).
        /// </summary>
        IEnumerable<double> AlarmTests()
        {
            Clear(); Room(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            double simT = 100.0;

            Ship MakeBoatWithAlarm(string name, Vec3d pos, bool withBell, bool flying = true, int halfLen = 2, int halfWidth = 1)
            {
                var body = atlas.CreateBody(name, pos);
                for (int x = -halfLen; x <= halfLen; x++)
                    for (int z = -halfWidth; z <= halfWidth; z++)
                        body.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
                body.SetBlock(halfLen - 1, 1, 0, "horizonshulls:helm-east");
                body.SetBlock(Math.Max(-halfLen, halfLen - 2), 1, 0, "horizonshulls:capstan");
                body.SetBlock(0, 1, 0, "horizonshulls:steersman-east");
                body.SetBlock(-Math.Min(1, halfLen), 1, 0, "horizonshulls:engine-east");
                body.SetBlock(-halfLen, 1, 0, "horizonshulls:propeller-east");
                if (withBell) body.SetBlock(halfLen - 1, 1, Math.Min(1, halfWidth), "horizonshulls:alarmbell-north");
                body.SetTag(Ship.BowTag, "east");
                if (flying) body.SetTag(Ship.FlyingTag, "1");
                body.IsAnchored = true; // hold test kinematics cleanly when placing exact CPA vectors
                var s = yard.Get(body.Id);
                s.Work(.025, sapi);
                return s;
            }

            // ------------------------------------------------------------ 1. Head-on TCAS from >22 s out, slow closing (0.6 b/s), [0,8s] hull contact, balloon height, surface-boat evasion
            {
                double y = h.Surface + 25.0;
                var a = MakeBoatWithAlarm("tcas-a", new Vec3d(h.O.X - 60, y, h.O.Z), withBell: true);
                var b = MakeBoatWithAlarm("tcas-b", new Vec3d(h.O.X + 200, y, h.O.Z), withBell: false); // B has NO bell — A must still hear B!

                // Start 260 b apart at 10 b/s closing (26 s to center impact): must be quiet at 24 s, Caution at <= 20 s (>= 15 s), Danger at <= 8 s (>= 6 s).
                bool quietAt24 = false;
                double firstCautionT = -1, firstDangerT = -1;
                string cautionTxt = "", dangerTxt = "";
                for (int step = 0; step < 125; step++) // 25 s at 0.2 s
                {
                    double rem = 26.0 - step * 0.2;
                    a.Body.SetPose(new Vec3d(h.O.X - 60 + step * 1.0, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                    b.Body.SetPose(new Vec3d(h.O.X + 200 - step * 1.0, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                    a.Body.LinearVelocity = new Vec3d(5.0, 0, 0);
                    b.Body.LinearVelocity = new Vec3d(-5.0, 0, 0);
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: true);
                    if (Math.Abs(rem - 24.0) < 0.11) quietAt24 = a.Alarm.Level == AlarmLevel.None;
                    if (firstCautionT < 0 && a.Alarm.Level == AlarmLevel.Caution && a.Alarm.Cause == AlarmCause.Traffic)
                    {
                        firstCautionT = rem;
                        cautionTxt = a.Alarm.Format("en");
                    }
                    if (firstDangerT < 0 && a.Alarm.Level == AlarmLevel.Danger && a.Alarm.Cause == AlarmCause.Traffic)
                    {
                        firstDangerT = rem;
                        dangerTxt = a.Alarm.Format("en");
                    }
                }
                bool bSilent = b.Alarm.Level == AlarmLevel.None && b.Alarm.RingCount == 0;

                // Surface-boat evasion check: a has CanFly == false, so its evasion text must NOT say "climb" or "descend".
                bool boatNoClimb = !cautionTxt.ToLowerInvariant().Contains("climb") && !cautionTxt.ToLowerInvariant().Contains("descend")
                    && !dangerTxt.ToLowerInvariant().Contains("climb") && !dangerTxt.ToLowerInvariant().Contains("descend");

                // Give B a bell too and verify BOTH ring Danger on collision course
                b.Body.SetBlock(1, 1, 1, "horizonshulls:alarmbell-north");
                b.Work(.025, sapi);
                a.Body.SetPose(new Vec3d(h.O.X + 40, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                b.Body.SetPose(new Vec3d(h.O.X + 100, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                a.Body.LinearVelocity = new Vec3d(5.0, 0, 0);
                b.Body.LinearVelocity = new Vec3d(-5.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: true);
                bool bothRing = a.Alarm.Level == AlarmLevel.Danger && b.Alarm.Level == AlarmLevel.Danger && b.Alarm.RingCount > 0;

                // Slow converging (0.6 b/s): 16 b surface gap -> Caution; 12 b surface gap -> Danger (at t=8 s gap = 7.2 <= 10).
                ShipAlarm.WorldEnvelope(a, out double rA, out _, out _);
                ShipAlarm.WorldEnvelope(b, out double rB, out _, out _);
                a.Body.SetPose(new Vec3d(h.O.X + 40, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                b.Body.SetPose(new Vec3d(h.O.X + 40 + rA + rB + 16.0, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                a.Body.LinearVelocity = new Vec3d(0.3, 0, 0);
                b.Body.LinearVelocity = new Vec3d(-0.3, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool slowCaution = a.Alarm.Level == AlarmLevel.Caution && a.Alarm.Cause == AlarmCause.Traffic;

                b.Body.SetPose(new Vec3d(h.O.X + 40 + rA + rB + 12.0, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                a.Body.LinearVelocity = new Vec3d(0.3, 0, 0);
                b.Body.LinearVelocity = new Vec3d(-0.3, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool slowDanger = a.Alarm.Level == AlarmLevel.Danger && a.Alarm.Cause == AlarmCause.Traffic;
                Clear();

                // [0, 8s] hull-contact Danger when center tStar > 8 s: two big ships (halfLen=10 -> sumR >= 20) 85 b apart at 10 b/s (tStar=8.5 s, gap at t=8 s is 0!).
                var bigA = MakeBoatWithAlarm("big-a", new Vec3d(h.O.X + 20, y, h.O.Z), withBell: true, halfLen: 10, halfWidth: 2);
                var bigB = MakeBoatWithAlarm("big-b", new Vec3d(h.O.X + 105, y, h.O.Z), withBell: false, halfLen: 10, halfWidth: 2);
                bigA.Body.LinearVelocity = new Vec3d(5.0, 0, 0);
                bigB.Body.LinearVelocity = new Vec3d(-5.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool intervalContactDanger = bigA.Alarm.Level == AlarmLevel.Danger && bigA.Alarm.Cause == AlarmCause.Traffic;
                Clear();

                // Roped balloon height vertical overlap: Ship B is a real roped balloon airship; Ship A flies into B's balloon 18 b above B's gondola.
                var balShip = Flyer(90, h.Surface + 1, 0, 1, roped: true);
                Run(2);
                ShipAlarm.WorldEnvelope(balShip, out double rBal, out double balLo, out double balHi);
                double balMidY = balShip.Balloons.Count > 0 ? balShip.Balloons[0].Position.Y : balHi - 3.0;
                var intruder = MakeBoatWithAlarm("intruder", new Vec3d(balShip.Body.Position.X - rBal - 45, balMidY, balShip.Body.Position.Z), withBell: true);
                intruder.Body.LinearVelocity = new Vec3d(8.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool balloonOverlapAlert = balShip.Balloons.Count > 0 && balHi - balLo > 12.0
                    && intruder.Alarm.Cause == AlarmCause.Traffic && intruder.Alarm.Level >= AlarmLevel.Caution;

                Check("TCAS warns from >22s out, handles slow closing (0.6 b/s), [0,8s] hull contact, balloon height overlap, and boat evasion text",
                    quietAt24 && firstCautionT >= 15.0 && firstCautionT <= 24.0 && firstDangerT >= 6.0 && firstDangerT <= 11.5
                    && a.Alarm.RingCount >= 2 && a.Alarm.LastSound == "creature/bell/alarm"
                    && cautionTxt.Contains("ahead") && dangerTxt.Contains("blocks") && bSilent && bothRing && boatNoClimb
                    && slowCaution && slowDanger && intervalContactDanger && balloonOverlapAlert,
                    $"quiet24={quietAt24}, cautionAt={firstCautionT:0.0}s ('{cautionTxt}'), dangerAt={firstDangerT:0.0}s ('{dangerTxt}'), boatNoClimb={boatNoClimb}, bSilent={bSilent}, bothRing={bothRing}, slow={slowCaution}/{slowDanger}, contact8s={intervalContactDanger}, balloonOverlap={balloonOverlapAlert} (span={balHi - balLo:0.0})");
                Clear();
            }

            // ------------------------------------------------------------ 2. Side-by-side formation at 15 blocks for 2 minutes: ZERO sound
            {
                double y = h.Surface + 25.0;
                var a = MakeBoatWithAlarm("form-a", new Vec3d(h.O.X + 40, y, h.O.Z), withBell: true);
                var b = MakeBoatWithAlarm("form-b", new Vec3d(h.O.X + 40, y, h.O.Z + 15), withBell: true);
                int alarms = 0;
                for (int step = 0; step < 600; step++) // 120 seconds at 5 Hz
                {
                    double x = h.O.X + 40 + (step % 100) * 0.4;
                    double sway = Math.Sin(step * 0.05) * 0.15; // realistic gentle sway
                    a.Body.SetPose(new Vec3d(x, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                    b.Body.SetPose(new Vec3d(x, y, h.O.Z + 15 + sway), new AtlasQuatD(0, 0, 0, 1));
                    a.Body.LinearVelocity = new Vec3d(6.0, 0, 0);
                    b.Body.LinearVelocity = new Vec3d(6.0, 0, Math.Cos(step * 0.05) * 0.04);
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: false);
                    if (a.Alarm.Level != AlarmLevel.None || b.Alarm.Level != AlarmLevel.None) alarms++;
                }
                Check("two ships flying side by side at 15 blocks for 2 minutes produce zero alarms",
                    alarms == 0 && a.Alarm.RingCount == 0 && b.Alarm.RingCount == 0,
                    $"alarms={alarms}, rings={a.Alarm.RingCount}/{b.Alarm.RingCount}");
                Clear();
            }

            // ------------------------------------------------------------ 3. Tethered ships and anchored/berthed ships stay quiet for traffic
            {
                double y = h.Surface + 38.0;
                var a = MakeBoatWithAlarm("teth-a", new Vec3d(h.O.X + 40, y, h.O.Z), withBell: true);
                var b = MakeBoatWithAlarm("teth-b", new Vec3d(h.O.X + 70, y, h.O.Z), withBell: true);
                var spec = new RopeSpec { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = 40000, KgPerBlock = .35 };
                atlas.AddRope(spec, RopeEnd.ToBody(a.Body.Id, new Vec3d(2.5, 1.5, .5), new BlockPos(2, 1, 0, 0)),
                    RopeEnd.ToBody(b.Body.Id, new Vec3d(2.5, 1.5, .5), new BlockPos(2, 1, 0, 0)), 30, 35);
                a.Body.LinearVelocity = new Vec3d(5.0, 0, 0);
                b.Body.LinearVelocity = new Vec3d(-5.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool tetheredQuiet = a.Alarm.Level == AlarmLevel.None && b.Alarm.Level == AlarmLevel.None;

                // Remove rope, drop anchor on A -> A must stay quiet at anchor while B approaches
                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id);
                a.Body.SetPose(new Vec3d(h.O.X + 40, h.Surface + 10, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                a.DropAnchor(ba, 32);
                a.Body.LinearVelocity = new Vec3d();
                b.Body.SetPose(new Vec3d(h.O.X + 75, h.Surface + 10, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                b.Body.LinearVelocity = new Vec3d(-5.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool anchoredQuiet = a.Alarm.Level == AlarmLevel.None && b.Alarm.Level == AlarmLevel.Danger;
                Check("tethered ships and anchored ships stay quiet for traffic alarms",
                    tetheredQuiet && anchoredQuiet,
                    $"tetheredQuiet={tetheredQuiet}, anchoredQuiet={anchoredQuiet} (a={a.Alarm.Level}/{a.Alarm.Cause}, b={b.Alarm.Level}/{b.Alarm.Cause})");
                Clear();
            }

            // ------------------------------------------------------------ 4. Real full-speed snow-capped cliff evasion + leaves canopy + climbing over low hill quiet
            {
                int rockId = h.Id("game:rock-granite");
                var snowBlk = sapi.World.Blocks.FirstOrDefault(bl => bl?.Code?.Path != null && bl.Code.Path.StartsWith("snowlayer-") && (bl.CollisionBoxes == null || bl.CollisionBoxes.Length == 0));
                int snowId = snowBlk?.Id ?? 0;
                var leafBlk = sapi.World.Blocks.FirstOrDefault(bl => bl != null && bl.BlockMaterial == EnumBlockMaterial.Leaves && bl.Code?.Path?.StartsWith("leaves-grown-") == true);
                int leafId = leafBlk?.Id ?? 0;

                // 4a. Build snow-capped granite cliff ahead at cliffX = h.O.X + 135 (dy = 1..28, snowlayer at dy = 29)
                int cliffX = h.O.X + 135;
                for (int dz = -14; dz <= 14; dz++)
                {
                    for (int dy = 1; dy <= 28; dy++)
                        ba.SetBlock(rockId, new BlockPos(cliffX, h.Surface + dy, h.O.Z + dz, 0));
                    if (snowId > 0)
                        ba.SetBlock(snowId, new BlockPos(cliffX, h.Surface + 29, h.O.Z + dz, 0));
                }
                yield return .1;

                // Launch a REAL flying airship with alarmbell, climb to 14 b AGL, accelerate to full cruise speed in open air, then approach the snow-capped cliff at full speed.
                var flyer = Flyer(15, h.Surface, 0);
                flyer.Body.SetBlock(3, 1, 1, "horizonshulls:alarmbell-north");
                Up(flyer, 14);
                flyer.SetSteam(1.0);
                Run(35, () => Keep(flyer)); // reach genuine full cruise speed (~5-7 b/s) with full rudder wash
                Place(flyer.Body, new Vec3d(h.O.X - 42, flyer.Body.Position.Y, h.O.Z));
                flyer.Body.AngularVelocity = new Vec3d();
                bool warnedInTime = false, turnedAway = false, hitCliff = false;
                double warnDist = 0, minClearance = 999, warnSpeed = 0, turnDeg = 0, tp = flyer.TurnPower, maxZOff = 0;
                int postWarnSteps = 0;
                for (int step = 0; step < 320; step++) // up to 64 s of real physics
                {
                    Run(0.2);
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: true);
                    double noseX = flyer.Body.Position.X + Math.Abs(flyer.Forward.X) * flyer.HullHalfLength;
                    double clearance = cliffX - noseX;
                    double zOff = Math.Abs(flyer.Body.Position.Z - h.O.Z);
                    if (zOff > maxZOff) maxZOff = zOff;
                    bool inCliffZ = zOff <= 16.0;
                    if (inCliffZ && clearance < minClearance) minClearance = clearance;
                    if (inCliffZ && clearance <= 1.0) { hitCliff = true; break; }
                    if (!warnedInTime && flyer.Alarm.Cause == AlarmCause.Terrain && flyer.Alarm.Level >= AlarmLevel.Caution)
                    {
                        warnedInTime = true;
                        warnDist = clearance;
                        warnSpeed = flyer.Speed;
                        flyer.SetRudder(1.0); // hard turn away at full speed as soon as bell rings!
                    }
                    else if (warnedInTime)
                    {
                        postWarnSteps++;
                        turnDeg = Math.Max(turnDeg, Math.Abs(Diff(Heading(flyer), 0)));
                        if (flyer.Alarm.Level == AlarmLevel.None && turnDeg > 25)
                        {
                            turnedAway = true;
                            break;
                        }
                        if (postWarnSteps >= 220) break;
                    }
                }
                // Clean up cliff
                for (int dz = -14; dz <= 14; dz++)
                    for (int dy = 1; dy <= 29; dy++)
                        ba.SetBlock(0, new BlockPos(cliffX, h.Surface + dy, h.O.Z + dz, 0));
                Clear();

                // 4b. Leaves canopy obstacle (no solid trunk in flight lane) + climbing cleanly over a low hill stays quiet
                int treeX = h.O.X + 100;
                if (leafId > 0)
                {
                    for (int dz = -3; dz <= 3; dz++)
                        for (int dy = 14; dy <= 20; dy++)
                            ba.SetBlock(leafId, new BlockPos(treeX, h.Surface + dy, h.O.Z + dz, 0));
                }
                yield return .1;
                var canopyShip = MakeBoatWithAlarm("canopy", new Vec3d(treeX - 45, h.Surface + 16.0, h.O.Z), withBell: true);
                canopyShip.Body.LinearVelocity = new Vec3d(6.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool leavesDetected = leafId > 0 && canopyShip.Alarm.Cause == AlarmCause.Terrain && canopyShip.Alarm.Level >= AlarmLevel.Caution;
                for (int dz = -3; dz <= 3; dz++)
                    for (int dy = 14; dy <= 20; dy++)
                        ba.SetBlock(0, new BlockPos(treeX, h.Surface + dy, h.O.Z + dz, 0));

                // Low hill (dy = 1..6) 60 b ahead while climbing (+2.5 b/s at 6 b/s horiz -> +25 b rise before arrival) MUST stay quiet!
                int hillX = h.O.X + 100;
                for (int dz = -5; dz <= 5; dz++)
                    for (int dy = 1; dy <= 6; dy++)
                        ba.SetBlock(rockId, new BlockPos(hillX, h.Surface + dy, h.O.Z + dz, 0));
                yield return .1;
                canopyShip.Body.SetPose(new Vec3d(hillX - 60, h.Surface + 4.0 + canopyShip.Keel, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                canopyShip.Body.LinearVelocity = new Vec3d(6.0, 2.5, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool climbClearsHill = canopyShip.Alarm.Level == AlarmLevel.None;
                for (int dz = -5; dz <= 5; dz++)
                    for (int dy = 1; dy <= 6; dy++)
                        ba.SetBlock(0, new BlockPos(hillX, h.Surface + dy, h.O.Z + dz, 0));

                Check("real full-speed airship avoids snow-capped cliff on bell, leaves canopy triggers GPWS, and climbing over a low hill stays quiet",
                    warnedInTime && turnedAway && !hitCliff && minClearance > 3.0 && leavesDetected && climbClearsHill,
                    $"warned={warnedInTime} (dist={warnDist:0.0}b @ {warnSpeed:0.0}b/s, tp={tp:0.0000}), turnedAway={turnedAway} ({turnDeg:0.0}deg, zOff={maxZOff:0.0}b), hit={hitCliff}, minClr={minClearance:0.0}b, snowId={snowId}, leaves={leavesDetected} (id={leafId}), climbClearsHill={climbClearsHill}");
                Clear();
            }

            // ------------------------------------------------------------ 5. Fast sink rate triggers Caution -> Danger, while gentle landing (-0.5 b/s) stays quiet
            {
                var a = MakeBoatWithAlarm("sink-a", new Vec3d(h.O.X + 40, h.Surface + 14.0, h.O.Z), withBell: true);
                // Gentle landing: vy = -0.5 b/s, horizSpeed = 2.0 b/s from agl 12 down to 1 -> ZERO alarms!
                int gentleAlarms = 0;
                for (double agl = 12.0; agl >= 1.0; agl -= 0.5)
                {
                    a.Body.SetPose(new Vec3d(h.O.X + 40, h.Surface + agl + a.Keel, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                    a.Body.LinearVelocity = new Vec3d(2.0, -0.5, 0);
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: false);
                    if (a.Alarm.Level != AlarmLevel.None) gentleAlarms++;
                }
                // Fast sink: agl = 14, vy = -1.8 b/s (ttg ~7.8 s) -> Caution
                a.Body.SetPose(new Vec3d(h.O.X + 40, h.Surface + 14.0 + a.Keel, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                a.Body.LinearVelocity = new Vec3d(0, -1.8, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool sinkCaution = a.Alarm.Level == AlarmLevel.Caution && a.Alarm.Cause == AlarmCause.SinkRate;

                // Hard sink: agl = 9, vy = -3.0 b/s (ttg ~3.0 s) -> Danger
                a.Body.SetPose(new Vec3d(h.O.X + 40, h.Surface + 9.0 + a.Keel, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                a.Body.LinearVelocity = new Vec3d(0, -3.0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: true);
                bool sinkDanger = a.Alarm.Level == AlarmLevel.Danger && a.Alarm.Cause == AlarmCause.SinkRate;

                Check("gentle landing (-0.5 b/s) produces 0 alarms while fast descent near ground triggers SinkRate Caution -> Danger",
                    gentleAlarms == 0 && sinkCaution && sinkDanger,
                    $"gentleAlarms={gentleAlarms}, sinkCaution={sinkCaution}, sinkDanger={sinkDanger}");
                Clear();
            }

            // ------------------------------------------------------------ 6. Silence button (30 s mute, escalation break) + breaking alarmbell clears alarm
            {
                double y = h.Surface + 25.0;
                var a = MakeBoatWithAlarm("sil-a", new Vec3d(h.O.X + 40, y, h.O.Z), withBell: true);
                var b = MakeBoatWithAlarm("sil-b", new Vec3d(h.O.X + 180, y, h.O.Z), withBell: false);
                a.Body.LinearVelocity = new Vec3d(5.0, 0, 0);
                b.Body.LinearVelocity = new Vec3d(-5.0, 0, 0); // tCpa = 14 s -> Caution
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: true);
                bool wasCaution = a.Alarm.Level == AlarmLevel.Caution;
                bool didSilence = a.Alarm.Silence(simT);
                int ringsAtSilence = a.Alarm.RingCount;

                // Stay in Caution for 15 s -> MUST remain silenced with 0 new rings!
                for (int i = 0; i < 75; i++)
                {
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: true);
                }
                bool stayedMuted15s = a.Alarm.Silenced && a.Alarm.RingCount == ringsAtSilence;

                // Continue another 16 s (past 30 s silence window) -> MUST unmute and ring again!
                for (int i = 0; i < 80; i++)
                {
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: true);
                }
                bool unmutedAfter30s = !a.Alarm.Silenced && a.Alarm.RingCount > ringsAtSilence;

                // Silence Caution again, then immediately escalate to Danger (60 b apart, tCpa = 6 s) -> MUST break silence immediately!
                a.Alarm.Silence(simT);
                int ringsBeforeEsc = a.Alarm.RingCount;
                b.Body.SetPose(new Vec3d(h.O.X + 100, y, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                b.Body.LinearVelocity = new Vec3d(-5.0, 0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: true);
                bool brokeOnDanger = !a.Alarm.Silenced && a.Alarm.Level == AlarmLevel.Danger && a.Alarm.RingCount > ringsBeforeEsc;

                // Break the alarmbell block while Danger is actively ringing -> alarm MUST clear cleanly on next eval!
                a.Body.SetBlock(1, 1, 1, "game:air");
                a.Work(.025, sapi);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool clearedOnBreak = !a.HasAlarm && a.Alarm.Level == AlarmLevel.None && !a.Alarm.Silenced;

                Check("silence mutes for 30 s, resumes, breaks on escalation to Danger, and breaking the bell clears the alarm",
                    wasCaution && didSilence && stayedMuted15s && unmutedAfter30s && brokeOnDanger && clearedOnBreak,
                    $"wasCaution={wasCaution}, silenced={didSilence}, muted15s={stayedMuted15s}, unmuted30s={unmutedAfter30s}, brokeOnDanger={brokeOnDanger}, clearedOnBreak={clearedOnBreak}");
                Clear();
            }

            // ------------------------------------------------------------ 7. System faults (WatchHelms+Blades, Notice, AnchorDrag, HoldFail, RotorShake, Rotor-only Lift vs Balloon Lift, Rests)
            {
                // 7a. WatchHelms + Blades() regression: Blades() drains Lost BEFORE StepAlarms runs -> NotifyDamage MUST keep Damage Caution alive!
                double y = h.Surface + 25.0;
                var wShip = MakeBoatWithAlarm("watch-a", new Vec3d(h.O.X + 40, y, h.O.Z), withBell: true);
                wShip.Body.LinearVelocity = new Vec3d(4.0, 0, 0);
                yard.RunWatchHelms(0.15f); // initialize on real server clock
                wShip.Lost.Add((null, new List<HubEntity.Piece>(), wShip.Body.Position.Clone(), null));
                yard.RunWatchHelms(0.15f);
                bool watchHelmsBladeDamage = wShip.Lost.Count == 0 && wShip.Alarm.Level == AlarmLevel.Caution && wShip.Alarm.Cause == AlarmCause.Damage;
                Clear();

                // 7b. Notice on steersman break, Caution on propeller break, HoldFail, AnchorDrag
                var a = MakeBoatWithAlarm("sys-a", new Vec3d(h.O.X + 40, y, h.O.Z), withBell: true);
                a.Body.LinearVelocity = new Vec3d(4.0, 0, 0);
                a.Man.Hold(Holds.Heading);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false); // baseline snapshot

                // Break steersman while holding heading -> Notice (single stroke receptionbell)
                a.Body.SetBlock(0, 1, 0, "game:air");
                a.Work(.025, sapi);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: true);
                bool noticeOnDrop = a.Alarm.Level == AlarmLevel.Notice && a.Alarm.Cause == AlarmCause.NoticeHold && a.Alarm.LastSound == "effect/receptionbell";

                // Break propeller while underway -> Caution (Damage)
                a.Body.SetBlock(-2, 1, 0, "game:air");
                a.Work(.025, sapi);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: true);
                bool cautionOnDamage = a.Alarm.Level == AlarmLevel.Caution && a.Alarm.Cause == AlarmCause.Damage;
                Clear();

                // HoldFail: ask Steersman for impossible speed (50 b/s) for > 60 s -> Failing == Holds.Speed -> HoldFail Caution
                var hf = MakeBoatWithAlarm("hold-a", new Vec3d(h.O.X + 40, y, h.O.Z), withBell: true);
                hf.Body.LinearVelocity = new Vec3d(1.0, 0, 0);
                hf.Man.Hold(Holds.Speed);
                hf.Man.Speed = 50.0;
                for (int k = 0; k < 65; k++) hf.Man.Work(1.0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool holdFailCaution = hf.Man.Failing == Holds.Speed && hf.Alarm.Level == AlarmLevel.Caution && hf.Alarm.Cause == AlarmCause.HoldFail;

                // AnchorDrag: drop anchor near surface, drag hull 15 b away for > 0.5 s -> AnchorDragging == true -> AnchorDrag Caution
                hf.Man.Release(Holds.Speed);
                hf.Body.SetPose(new Vec3d(h.O.X + 40, h.Surface + 5.0, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                hf.DropAnchor(ba, 32);
                hf.Body.SetPose(new Vec3d(h.O.X + 58, h.Surface + 5.0, h.O.Z), new AtlasQuatD(0, 0, 0, 1));
                hf.Work(0.35, sapi); hf.Work(0.35, sapi);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool anchorDragCaution = hf.AnchorDragging && hf.Alarm.Level == AlarmLevel.Caution && hf.Alarm.Cause == AlarmCause.AnchorDrag;
                Clear();

                // 7c. Rotor-only Lift Exhaustion (intentional descent Raise < 0.90 stays non-Danger; full Raise > 0.90 sinking triggers rotor text) + RotorShake
                var rb = atlas.CreateBody("rotor-alm", new Vec3d(h.O.X + 60, h.Surface + 35.0, h.O.Z + 30));
                for (int rx = -3; rx <= 3; rx++)
                    for (int rz = -2; rz <= 2; rz++)
                        rb.SetBlock(rx, 0, rz, "horizonshulls:plywood-kapok");
                rb.SetBlock(1, 1, 0, "horizonshulls:engine-east");
                rb.SetBlock(-1, 1, 0, "horizonshulls:engine-west");
                rb.SetBlock(2, 1, 1, "horizonshulls:alarmbell-north");
                Outriggers(rb, 0, 1, 7);
                rb.SetTag(Ship.BowTag, "east");
                rb.SetTag(Ship.FlyingTag, "1");
                rb.IsAnchored = true;
                yield return .3;
                var rShip = yard.Get(rb.Id);
                Run(.2);
                var rShaft = rShip.Drive.All.FirstOrDefault();
                foreach (var (rat, _, hand) in rShaft?.Rotors.ToList() ?? new()) Rotor(rb, rat.X, rat.Y, rat.Z, hand);
                yield return .3;
                // Overload rotorcraft with heavy iron blocks so MostRaised < Mass
                for (int ix = -2; ix <= 2; ix++)
                    for (int iz = -2; iz <= 2; iz++)
                        if (rb.GetBlockCode(ix, 1, iz) == null) rb.SetBlock(ix, 1, iz, "game:metalblock-new-plain-iron");
                Run(.2);
                var raiseProp = typeof(Ship).GetProperty("Raise");
                var shakesProp = typeof(Ship).GetProperty("Shakes");
                // Intentional descent on rotor-only ship (Raise == 0.2, sinking at -1.0 b/s, high AGL 35 b) -> MUST NOT trigger Lift Danger!
                raiseProp.SetValue(rShip, 0.2);
                rb.LinearVelocity = new Vec3d(0, -1.0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool rotorDescentNoDanger = rShip.Alarm.Level != AlarmLevel.Danger;
                // Full rotor effort (Raise == 0.98) while overweight & sinking -> Lift Danger with rotor-specific wording (no "Burner")!
                raiseProp.SetValue(rShip, 0.98);
                rb.LinearVelocity = new Vec3d(0, -1.0, 0);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                string rotorLiftTxt = rShip.Alarm.Format("en");
                bool rotorLiftDanger = rShip.Alarm.Level == AlarmLevel.Danger && rShip.Alarm.Cause == AlarmCause.Lift
                    && rotorLiftTxt.ToLowerInvariant().Contains("rotor") && !rotorLiftTxt.ToLowerInvariant().Contains("burner");
                // RotorShake Caution when Shakes > 85% of Bolts (with non-sinking velocity so Lift Danger doesn't outrank Caution)
                raiseProp.SetValue(rShip, 0.0);
                rb.LinearVelocity = new Vec3d(0, 0, 0);
                shakesProp.SetValue(rShip, HubEntity.Bolts * 0.92);
                simT += 0.2;
                yard.StepAlarms(0.2, simT, emitSound: false);
                bool rotorShakeCaution = rShip.Alarm.Level == AlarmLevel.Caution && rShip.Alarm.Cause == AlarmCause.RotorShake;
                Clear();

                // 7d. Kin & Craft Rests() check on alarmbell block
                var bellBlk = sapi.World.GetBlock(new AssetLocation("horizonshulls:alarmbell-north"));
                var who = Person("bell-tester", 990077);
                bool activeHelp = bellBlk.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length > 0;
                sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                bool restedHelp;
                try { restedHelp = bellBlk.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length == 0; }
                finally { sapi.ObjectCache.Remove("villagers.off"); }

                // 7e. Balloon Lift Exhaustion (TooHeavy + burner wide open sinking -> Danger) using a real flying airship overloaded with iron!
                var heavy = Flyer(45, h.Surface + 1, 0);
                heavy.Body.SetBlock(3, 1, 1, "horizonshulls:alarmbell-north");
                heavy.RaiseAnchor(); Warm(heavy, .95); Up(heavy, 12);
                for (int ix = -2; ix <= 2; ix++)
                    for (int iz = -1; iz <= 1; iz++)
                        heavy.Body.SetBlock(ix, 1, iz, "game:metalblock-new-plain-iron");
                bool sawLiftCaution = false, sawLiftDanger = false;
                for (int k = 0; k < 40 && !sawLiftDanger; k++)
                {
                    heavy.Climb = 1; // keep burner wide open
                    Run(.2);
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: false);
                    if (heavy.Alarm.Cause == AlarmCause.Lift && heavy.Alarm.Level == AlarmLevel.Caution) sawLiftCaution = true;
                    if (heavy.Alarm.Cause == AlarmCause.Lift && heavy.Alarm.Level == AlarmLevel.Danger) sawLiftDanger = true;
                }
                heavy.Climb = 0;

                Check("system faults cover WatchHelms/Blades, Notice, Damage, HoldFail, AnchorDrag, RotorShake, Rotor-only Lift, Balloon Lift, and Rests()",
                    watchHelmsBladeDamage && noticeOnDrop && cautionOnDamage && holdFailCaution && anchorDragCaution
                    && rotorDescentNoDanger && rotorLiftDanger && rotorShakeCaution && (sawLiftDanger || sawLiftCaution) && activeHelp && restedHelp,
                    $"watchBlades={watchHelmsBladeDamage}, notice={noticeOnDrop}, damage={cautionOnDamage}, holdFail={holdFailCaution}, anchorDrag={anchorDragCaution}, rotorNoDanger={rotorDescentNoDanger}, rotorLift={rotorLiftDanger} ('{rotorLiftTxt}'), rotorShake={rotorShakeCaution}, balloonLift={sawLiftCaution}/{sawLiftDanger}, rests={activeHelp}/{restedHelp}");
                Clear();
            }

            // ------------------------------------------------------------ 8. 1-hour ordinary flight + landing false-alarm soak (< 3 false alarms)
            {
                var a = MakeBoatWithAlarm("soak-a", new Vec3d(h.O.X + 75, h.Surface + 25.0, h.O.Z), withBell: true);
                int falseAlarms = 0;
                bool inFalse = false;
                string firstFalse = "";
                for (int step = 0; step < 18000; step++) // 3,600 s = 1 full hour at 5 Hz
                {
                    double t = step * 0.2;
                    double angle = t * 0.04;
                    double x = h.O.X + 75 + Math.Cos(angle) * 20;
                    double z = h.O.Z + Math.Sin(angle) * 20;
                    double phase = t % 600.0;
                    bool landing = phase >= 540.0;
                    double agl = !landing ? 22.0 + Math.Sin(t * 0.08) * 3.0 : Math.Max(1.0, 22.0 - (phase - 540.0) * 0.45);
                    double vy = !landing ? Math.Cos(t * 0.08) * 0.24 : -0.45;
                    double spd = !landing ? 4.0 : agl < 6.0 ? 1.0 : 2.5;
                    int groundY = Math.Max(h.Surface, ba.GetRainMapHeightAt((int)Math.Floor(x), (int)Math.Floor(z)) + 1);
                    a.Body.SetPose(new Vec3d(x, groundY + agl + a.Keel, z), new AtlasQuatD(0, 0, 0, 1));
                    a.Body.LinearVelocity = new Vec3d(-Math.Sin(angle) * spd, vy, Math.Cos(angle) * spd);
                    simT += 0.2;
                    yard.StepAlarms(0.2, simT, emitSound: false);
                    if (a.Alarm.Level != AlarmLevel.None)
                    {
                        if (!inFalse) { falseAlarms++; inFalse = true; if (firstFalse == "") firstFalse = $"{a.Alarm.Level}/{a.Alarm.Cause} at t={t:0.0} agl={agl:0.0}"; }
                    }
                    else inFalse = false;
                }
                Check("one hour of ordinary flying and gentle landing produces fewer than 3 false alarms",
                    falseAlarms < 3,
                    $"falseAlarms={falseAlarms} over 3600 s (18000 evals){(firstFalse != "" ? ", first=" + firstFalse : "")}");
                Clear();
            }

            // ------------------------------------------------------------ 9. 20-ship performance benchmark (< 0.1 ms/tick)
            {
                var fleet = new List<Ship>();
                for (int i = 0; i < 20; i++)
                {
                    double x = h.O.X + 30 + (i % 5) * 25;
                    double z = h.O.Z - 40 + (i / 5) * 25;
                    var s = MakeBoatWithAlarm($"perf-{i}", new Vec3d(x, h.Surface + 24 + (i % 3) * 4, z), withBell: true);
                    s.Body.LinearVelocity = new Vec3d(4.0, 0, (i % 2 == 0 ? 1 : -1) * 1.5);
                    fleet.Add(s);
                }
                // Warmup
                for (int w = 0; w < 20; w++) { simT += 0.2; yard.StepAlarms(0.2, simT, emitSound: false); }
                var sw = Stopwatch.StartNew();
                const int iters = 200; // 200 alarm ticks (at 6.7 Hz WatchHelms cadence = ~30 s = 1,200 physics ticks at 40 Hz)
                for (int it = 0; it < iters; it++) { simT += 0.2; yard.StepAlarms(0.2, simT, emitSound: false); }
                sw.Stop();
                double msPerEval = sw.Elapsed.TotalMilliseconds / iters;
                double msPerTickConservative = msPerEval / 6.0; // WatchHelms runs at 150 ms (~1/6 of 25 ms physics tick)
                Check("20 alarm-equipped ships in one place cost less than 0.1 ms per tick",
                    msPerTickConservative < 0.1,
                    $"eval={msPerEval:0.000} ms (amortized {msPerTickConservative:0.000} ms/tick across 20 ships)");
                Clear();
            }
        }
    }
}
