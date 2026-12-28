using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using AtlasCore.Physics;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// End-to-end automated verification for vs-atlas-core#52:
    /// hinged control surfaces (Glauert plain-flap deflection), wing-to-wing mutual downwash &amp; biplane interference,
    /// anisotropic rolling landing gear + brakes, full fixed-wing flight cycle (dry-land launch, runway takeoff, climb,
    /// banked turn, landing, braking, rotated LayUp persistence), stall recovery &amp; flaps, ashore/aboard role cycling &amp;
    /// claims &amp; Rests(), keeled-boat &amp; fixed-wing Alarm/Voyage boundaries, 20-plane &lt; 0.5 ms/tick budget, and full server-restart persistence.
    /// </summary>
    public sealed partial class Robot
    {
        void SetWingRole(BlockPos at, WingRole role)
        {
            var ba = sapi.World.BlockAccessor;
            if (ba.GetBlock(at) is not BlockWingRoot root) return;
            var be = ba.GetBlockEntity(at) as WingRootEntity;
            if (be == null)
            {
                ba.SpawnBlockEntity(root.EntityClass, at);
                be = ba.GetBlockEntity(at) as WingRootEntity;
            }
            be?.SetRole(role, root.Out.IsVertical);
        }

        void SetWingRoleAboard(ISubGridBody b, int x, int y, int z, WingRole role)
        {
            string code = b.GetBlockCode(x, y, z);
            bool vertical = code != null && (code.EndsWith("-up") || code.EndsWith("-down"));
            var tree = new TreeAttribute();
            tree.SetInt("wingRole", (int)WingRootEntity.Sanitize(role, vertical));
            b.SetBlockEntityData(x, y, z, tree.ToBytes());
            if (atlas.LivePos(b.Id, x, y, z) is { } live && sapi.World.BlockAccessor.GetBlockEntity(live) is WingRootEntity be)
                be.SetRole(role, vertical);
        }

        BlockPos BuildPlaneAshoreAt(int originX, int runY, int originZ, WingRole mainRole = WingRole.Aileron, bool withAlarm = false)
        {
            var ba = sapi.World.BlockAccessor;
            int y0 = runY + 1; // y0 = wheels standing directly on runway (runY), y0+1 = fuselage floor
            void Put(int x, int y, int z, string code) => ba.SetBlock(h.Id(code), new BlockPos(originX + x, y0 + y, originZ + z, 0));

            // 3 landing gear wheels (nose + 2 main wheels on short transverse undercarriage beam)
            Put(4, 0, 0, "horizonshulls:landinggear-east");
            Put(-2, 0, -2, "horizonshulls:landinggear-east");
            Put(-2, 0, 2, "horizonshulls:landinggear-east");
            Put(-2, 1, -2, "horizonshulls:plywood-kapok");
            Put(-2, 1, -1, "horizonshulls:plywood-kapok");
            Put(-2, 1, 1, "horizonshulls:plywood-kapok");
            Put(-2, 1, 2, "horizonshulls:plywood-kapok");

            // Slender fuselage beam from tail (-8) to nose (+5)
            for (int x = -8; x <= 5; x++) Put(x, 1, 0, "horizonshulls:plywood-kapok");
            Put(0, 2, 0, "horizonshulls:capstan");
            Put(1, 2, 0, "horizonshulls:helm-east");
            if (withAlarm) Put(-1, 2, 0, "horizonshulls:alarmbell-east");

            // Steam engine in the nose driving a propeller cleanly (puts CoM forward near wing quarter-chord!)
            Put(4, 2, 0, "horizonshulls:engine-east");
            Put(3, 2, 0, "horizonshulls:propeller-east");

            // Main wings at x = 1 (span 9 each side, cambered NACA 2412, 4 deg incidence)
            var wR = new BlockPos(originX + 1, y0 + 1, originZ + 1, 0);
            var wL = new BlockPos(originX + 1, y0 + 1, originZ - 1, 0);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-right"), wR);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-left"), wL);
            Foil(wR, 32, .04, .12, 4, 9);
            Foil(wL, 32, .04, .12, 4, 9);
            SetWingRole(wR, mainRole);
            SetWingRole(wL, mainRole);

            // Horizontal tailplane at x = -8 (span 3 each side, -2 deg incidence for natural pitch stability, Elevator role)
            var tR = new BlockPos(originX - 8, y0 + 1, originZ + 1, 0);
            var tL = new BlockPos(originX - 8, y0 + 1, originZ - 1, 0);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-right"), tR);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-left"), tL);
            Foil(tR, 16, 0, .12, -2, 3);
            Foil(tL, 16, 0, .12, -2, 3);
            SetWingRole(tR, WingRole.Elevator);
            SetWingRole(tL, WingRole.Elevator);

            // Vertical tail fin at x = -8, y = +2 (span 3 up, Rudder role)
            var fin = new BlockPos(originX - 8, y0 + 2, originZ, 0);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-up"), fin);
            Foil(fin, 16, 0, .12, 0, 3);
            SetWingRole(fin, WingRole.Rudder);

            return new BlockPos(originX, y0 + 2, originZ, 0); // capstan pos
        }

        IEnumerable<double> WingsFlightTests()
        {
            Clear();
            Blow(_ => new Vec3d());
            yield return .2;
            var ba = sapi.World.BlockAccessor;

            // Load a clean flat runway area well clear of the harbor and terrain hills (72 blocks wide for full 21-block wingspan clearance on landing & rotated LayUp).
            int runX0 = h.O.X - 20, runX1 = h.O.X + 260;
            int runZ0 = h.O.Z + 100, runZ1 = h.O.Z + 172;
            int runMidZ = (runZ0 + runZ1) / 2;
            int runY = h.Surface + 2;
            for (int cx = (runX0 >> 5) - 1; cx <= (runX1 >> 5) + 1; cx++)
                for (int cz = (runZ0 >> 5) - 1; cz <= (runZ1 >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            for (int wait = 0; wait < 50; wait++)
            {
                bool loaded = true;
                for (int cx = runX0 >> 5; cx <= runX1 >> 5 && loaded; cx++)
                    for (int cz = runZ0 >> 5; cz <= runZ1 >> 5 && loaded; cz++)
                        if (ba.GetChunk(cx, runY >> 5, cz) == null) loaded = false;
                if (loaded) break;
                yield return .1;
            }

            int runwayId = h.Id("game:gravel-granite"); // natural landscape surface so TryScanBuild stops cleanly at the runway
            void BuildRunway()
            {
                for (int x = runX0; x <= runX1; x++)
                    for (int z = runZ0; z <= runZ1; z++)
                    {
                        ba.SetBlock(runwayId, new BlockPos(x, runY, z, 0));
                        ba.SetBlock(0, new BlockPos(x, runY, z, 0), BlockLayersAccess.Fluid);
                        for (int y = runY + 1; y <= runY + 14; y++)
                        {
                            var p = new BlockPos(x, y, z, 0);
                            if (ba.GetBlock(p).Id != 0) ba.SetBlock(0, p);
                            if (ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                        }
                    }
            }
            BuildRunway();
            yield return .2;

            // ------------------------------------------------------------ Check 1: Control surface deflection & mutual wing interference
            {
                var rootAt = new BlockPos(runX0 + 10, runY + 4, runMidZ, 0);
                ba.SetBlock(h.Id("horizonshulls:wingroot-east-right"), rootAt);
                Foil(rootAt, 32, .04, .12, 2, 8);
                var shape = Seen(rootAt);
                var (lift0, drag0) = shape.Level(15, 1.225, 0, 0);
                var (liftPos, dragPos) = shape.Level(15, 1.225, 0, 15 * GameMath.DEG2RAD);
                var (liftNeg, dragNeg) = shape.Level(15, 1.225, 0, -15 * GameMath.DEG2RAD);
                double qArea = 0.5 * 1.225 * 15 * 15 * Math.Max(0.1, shape.Area);
                double dClPos = (liftPos - lift0) / qArea;
                double dClNeg = (liftNeg - lift0) / qArea;
                double tau28 = WingShape.FlapEffectiveness(0.28);
                double tau28Exact = (Math.Acos(1.0 - 2.0 * 0.28) + 2.0 * Math.Sqrt(0.28 * 0.72)) / Math.PI;
                double tauNaN = WingShape.FlapEffectiveness(double.NaN);
                double tau100 = WingShape.FlapEffectiveness(1.0);

                // Clean up temporary measured wing blocks
                foreach (var (c, _) in ((BlockWingRoot)ba.GetBlock(rootAt)).Pieces(ba, rootAt, atlas))
                    ba.SetBlock(0, rootAt.AddCopy(c.X, c.Y, c.Z));
                ba.SetBlock(0, rootAt);

                // Mutual interference checks:
                // (a) Main wing -> low aft tailplane vs high T-tail vs opposite side tailplane + NaN MeanCl guard
                var nodesTail = new WingShape.WingNode[]
                {
                    new(0, 0, 4, 1, 0, 0, 0, 1, 0, 0, 0, 1, 8, 16, 0.8),      // right main wing (z=0..8)
                    new(-8, 0, 2, 1, 0, 0, 0, 1, 0, 0, 0, 1, 3, 3, 0.0),      // right low tailplane (aft, same height)
                    new(-8, 4, 2, 1, 0, 0, 0, 1, 0, 0, 0, 1, 3, 3, 0.0),      // right high T-tail (+4 up)
                    new(-8, 0, -2, 1, 0, 0, 0, 1, 0, 0, 0, -1, 3, 3, 0.0),    // left tailplane (no span overlap with right wing)
                    new(0, 0, -4, 1, 0, 0, 0, 1, 0, 0, 0, -1, 8, 16, 0.8),    // left coplanar main wing (must NOT interfere with right half)
                    new(0, 0, 4, 1, 0, 0, 0, 1, 0, 0, 0, 1, 8, 16, double.NaN) // NaN guard must not poison downstream wash
                };
                var washTail = new double[nodesTail.Length];
                WingShape.ComputeMutualWash(nodesTail, washTail);
                double lowTailWash = washTail[1], highTailWash = washTail[2], coplanarWash = washTail[0];
                bool washFinite = washTail.All(double.IsFinite);

                // (b) Biplane stacked interference (close gap dy=2 vs wide gap dy=6)
                var bioClose = new WingShape.WingNode[]
                {
                    new(0, 0, 4, 1, 0, 0, 0, 1, 0, 0, 0, 1, 8, 16, 0.8),
                    new(0, 2, 4, 1, 0, 0, 0, 1, 0, 0, 0, 1, 8, 16, 0.8)
                };
                var bioWide = new WingShape.WingNode[]
                {
                    new(0, 0, 4, 1, 0, 0, 0, 1, 0, 0, 0, 1, 8, 16, 0.8),
                    new(0, 6, 4, 1, 0, 0, 0, 1, 0, 0, 0, 1, 8, 16, 0.8)
                };
                var wClose = new double[2]; var wWide = new double[2];
                WingShape.ComputeMutualWash(bioClose, wClose);
                WingShape.ComputeMutualWash(bioWide, wWide);

                bool ok1 = dClPos > 0.65 && dClNeg < -0.65 && dragPos > drag0
                    && Math.Abs(tau28 - tau28Exact) < 1e-12 && double.IsFinite(tauNaN) && Math.Abs(tau100 - 1.0) < 1e-6
                    && washFinite && lowTailWash > 0.03 && lowTailWash > highTailWash * 2.0 && Math.Abs(coplanarWash) < 1e-9
                    && wClose[0] > 0.01 && wClose[0] > wWide[0] * 1.3;
                Check("Glauert trailing-edge control deflection and wing-to-wing mutual downwash/biplane interference match aerodynamic theory",
                    ok1,
                    $"dCL(+15)={dClPos:0.00} dCL(-15)={dClNeg:0.00} drag({drag0 / 9.81:0}->{dragPos / 9.81:0}kg) tau28={tau28:0.000000}, lowTail={lowTailWash:0.000}rad > tTail={highTailWash:0.000}rad coplanar={coplanarWash:0.000}, biplane(dy2={wClose[0]:0.000} > dy6={wWide[0]:0.000})");
            }

            // ------------------------------------------------------------ Check 2: Anisotropic rolling landing gear vs wooden skid & wheel brakes (Spec Req #2: ~1,500 kg @ 2.0 kN -> > 10 b/s)
            {
                ISubGridBody MakeSled(string name, double x, double z, bool wheeled)
                {
                    var b = atlas.CreateBody(name, new Vec3d(x, runY + 3.0, z));
                    // 30 oak planking blocks + 4 feet => ~1,520 kg wheeled / ~1,586 kg skid
                    for (int lx = -2; lx <= 2; lx++)
                        for (int lz = -1; lz <= 1; lz++)
                        {
                            b.SetBlock(lx, 1, lz, "horizonshulls:planking-oak");
                            b.SetBlock(lx, 2, lz, "horizonshulls:planking-oak");
                        }
                    string footCode = wheeled ? "horizonshulls:landinggear-east" : "horizonshulls:planking-oak";
                    foreach (var (fx, fz) in new[] { (-2, -1), (-2, 1), (2, -1), (2, 1) })
                        b.SetBlock(fx, 0, fz, footCode);
                    return b;
                }

                var wheelCart = MakeSled("wng_wheeled", runX0 + 16, runMidZ - 6, wheeled: true);
                var skidCart = MakeSled("wng_skid", runX0 + 16, runMidZ + 6, wheeled: false);
                Run(1.5); // settle onto runway

                double wMass = wheelCart.Mass, sMass = skidCart.Mass;
                double wx0 = wheelCart.Position.X, wz0 = wheelCart.Position.Z;
                double sx0 = skidCart.Position.X;
                // Push BOTH ~1,500 kg carts with a continuous 2.0 kN forward + 1.2 kN crosswind force on every 0.025 s substep for 12 s
                // (strictly below 0.5*mg ~ 7.5 kN skid static friction, well above 0.03*mg ~ 450 N wheel rolling friction)
                var physSys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
                var stepTick = physSys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
                for (int i = 0; i < 480; i++)
                {
                    wheelCart.AddForce(new Vec3d(2000, 0, 1200));
                    skidCart.AddForce(new Vec3d(2000, 0, 1200));
                    stepTick.Invoke(physSys, new object[] { 0.025f });
                }
                double wheelVx = wheelCart.LinearVelocity.X;
                double wheelDx = wheelCart.Position.X - wx0;
                double wheelDz = Math.Abs(wheelCart.Position.Z - wz0);
                double skidVx = Math.Abs(skidCart.LinearVelocity.X);
                double skidDx = Math.Abs(skidCart.Position.X - sx0);

                // Engage wheel brakes and verify wheeled cart stops cleanly
                wheelCart.SetSignal("brake", 1);
                Run(4.0);
                double brakedVx = Math.Abs(wheelCart.LinearVelocity.X);

                Check("landing gear (~1,500 kg @ 2 kN) rolls past 10 b/s, holds lateral crosswind grip, and stops under brakes while non-wheeled skid stays stationary",
                    wMass >= 1350 && wheelVx > 10.0 && wheelDx > 50.0 && wheelDz < wheelDx * 0.15 && brakedVx < 0.8 && skidVx < 0.3 && skidDx < 0.5,
                    $"wheeled({wMass:0}kg): vx={wheelVx:0.0}b/s dx={wheelDx:0.0}b latDrift={wheelDz:0.00}b brakedVx={brakedVx:0.00}, skid({sMass:0}kg): vx={skidVx:0.00}b/s dx={skidDx:0.00}b");
                Clear();
            }

            // ------------------------------------------------------------ Check 3: Full Fixed-Wing Flight Cycle (Takeoff -> Climb -> Banked Turn -> Land -> Brake -> Rotated LayUp turns=1)
            {
                var cap = BuildPlaneAshoreAt(runX0 + 16, runY, runMidZ, WingRole.Aileron);
                yield return .3;
                var ready = yard.Ready(cap);
                bool cast = yard.CastOff(null, cap, out var plane);
                bool launchedClean = ready == null && cast && plane != null && !plane.Balloon && !plane.HasRotors && plane.WingCraft && plane.CanFly;

                double peakAlt = 0, takeoffSpeed = 0, maxBank = 0, turnDeg = 0, touchSpeed = 99, landTilt = 99;
                bool tookOff = false, turned = false, landed = false, laidUp = false, rolesKept = false, gearKept = false, rotKept = false;
                string flightDiag = "";

                if (launchedClean)
                {
                    var b = plane.Body;
                    plane.RaiseAnchor();
                    yield return .2;
                    Run(0.5);
                    double startY = b.Position.Y;

                    // Phase 1: Runway acceleration past Vr (19 b/s) & steady best-rate climb-out (~6.5 deg pitch)
                    plane.SetSteam(1.0);
                    double rollT = 0;
                    while (rollT < 28.0 && b.Position.Y - startY < 18.0)
                    {
                        double pDeg = Pitch(plane);
                        if (plane.Speed > 19.0 && pDeg < 6.5) plane.Climb = 1;
                        else if (pDeg > 9.0) plane.Climb = -1;
                        else plane.Climb = 0;
                        Run(0.1);
                        rollT += 0.1;
                        double alt = b.Position.Y - startY;
                        if (alt > peakAlt) peakAlt = alt;
                        if (!tookOff && plane.Flying && alt > 2.0) { tookOff = true; takeoffSpeed = plane.Speed; }
                        if (b.Position.X > runX1 - 30) Place(b, new Vec3d(runX0 + 40, b.Position.Y, b.Position.Z));
                    }
                    plane.Climb = 0;

                    // Phase 2: Coordinated banked turn from level cruise using Ailerons + Fin Rudder
                    b.SetPose(new Vec3d(runX0 + 120, Math.Max(b.Position.Y, runY + 55), runMidZ), new AtlasQuatD(0, 0, 0, 1));
                    b.LinearVelocity = new Vec3d(22.0, 0, 0);
                    plane.SetSteam(1.0);
                    Run(0.3);
                    double head0 = Heading(plane);
                    double cumTurn = 0, prevHead = head0;
                    for (int i = 0; i < 100 && Math.Abs(cumTurn) < 70.0; i++)
                    {
                        double bankDeg = Math.Asin(GameMath.Clamp(Up(b, 0, 0, 1), -1, 1)) * 57.2958;
                        if (Math.Abs(bankDeg) > maxBank) maxBank = Math.Abs(bankDeg);
                        plane.SetRudder(bankDeg < 22.0 ? 0.55 : bankDeg > 34.0 ? -0.15 : 0.15);
                        double pDeg = Pitch(plane);
                        plane.Climb = pDeg < 1 ? 1 : pDeg > 14 ? -1 : 0;
                        Run(0.1);
                        double curH = Heading(plane);
                        cumTurn += Diff(curH, prevHead);
                        prevHead = curH;
                    }
                    turnDeg = Math.Abs(cumTurn);
                    turned = maxBank > 10.0 && maxBank < 60.0 && turnDeg > 40.0;
                    plane.SetRudder(0);
                    plane.Climb = 0;

                    // Phase 3: Controlled landing approach onto the flat gravel runway, touchdown, wheel braking & rotated LayUp (turns=1, east -> south)
                    var qLevel = new AtlasQuatD(0, 0, 0, 1);
                    b.SetPose(new Vec3d(runX0 + 30, runY + 8.0, runMidZ), qLevel);
                    b.LinearVelocity = new Vec3d(16.0, -1.2, 0);
                    plane.SetSteam(0.0);
                    double landT = 0;
                    while (landT < 20.0)
                    {
                        double agl = b.Position.Y - (runY + 2.5);
                        if (!b.OnGround)
                        {
                            double pDeg = Pitch(plane);
                            plane.Climb = (agl < 3.0 && pDeg < 4.0) ? 1 : (pDeg > 10.0 ? -1 : 0);
                        }
                        else
                        {
                            plane.Climb = 0;
                            plane.SetSteam(-0.35); // engage wheel brakes on touchdown
                        }
                        Run(0.1);
                        landT += 0.1;
                        if (b.Position.X > runX1 - 25 && !b.OnGround) Place(b, new Vec3d(runX0 + 35, b.Position.Y, runMidZ));
                        double hspdNow = Math.Sqrt(b.LinearVelocity.X * b.LinearVelocity.X + b.LinearVelocity.Z * b.LinearVelocity.Z);
                        if (b.OnGround && hspdNow < 0.4 && !plane.Flying) break;
                    }
                    plane.SetSteam(0.0);
                    plane.Climb = 0;
                    Run(0.5);
                    touchSpeed = Math.Abs(plane.Speed);
                    landTilt = Tilt(b);
                    landed = b.OnGround && !plane.Flying && touchSpeed < 1.0 && landTilt < 12.0;

                    // Yaw the stopped plane 90 deg CW (east -> south, turns == 1) on the runway before LayUp to verify rotated BlockLandingGear & BlockWingRoot + WingRootEntity preservation
                    double s45 = Math.Sqrt(0.5);
                    b.SetPose(new Vec3d(runX0 + 120, b.Position.Y, runMidZ), new AtlasQuatD(0, -s45, 0, s45));
                    b.LinearVelocity = new Vec3d();
                    b.AngularVelocity = new Vec3d();
                    Run(0.2);

                    var pilot = Person("wingpilot", 990154);
                    var layCenter = b.Position.AsBlockPos;
                    laidUp = yard.LayUp(pilot.Player, plane);
                    string layMsg = pilot.Told.LastOrDefault() ?? "";
                    yield return .3;
                    int foundElev = 0, foundAil = 0, foundRud = 0, foundGear = 0, foundGearSouth = 0, foundRootSouth = 0;
                    if (laidUp)
                    {
                        ba.WalkBlocks(layCenter.AddCopy(-18, -6, -18), layCenter.AddCopy(18, 10, 18), (blk, x, y, z) =>
                        {
                            if (blk is BlockLandingGear lg) { foundGear++; if (lg.Side == BlockFacing.SOUTH) foundGearSouth++; }
                            if (blk is BlockWingRoot wr)
                            {
                                if (wr.Ahead == BlockFacing.SOUTH) foundRootSouth++;
                                var role = (ba.GetBlockEntity(new BlockPos(x, y, z, 0)) as WingRootEntity)?.Role ?? WingRole.Fixed;
                                if (role == WingRole.Elevator) foundElev++;
                                else if (role == WingRole.Aileron) foundAil++;
                                else if (role == WingRole.Rudder) foundRud++;
                            }
                        });
                    }
                    rolesKept = foundElev == 2 && foundAil == 2 && foundRud == 1;
                    gearKept = foundGear == 3;
                    rotKept = foundGearSouth == 3 && foundRootSouth == 5;
                    flightDiag = $"mass={b.Mass:0}kg, tookOff={tookOff}(v={takeoffSpeed:0.0}, peakAlt={peakAlt:0.0}b), turn=(bank={maxBank:0.0}deg, dH={turnDeg:0.0}deg), landed={landed}(v={touchSpeed:0.00}, tilt={landTilt:0.0}deg), laidUp={laidUp}[{layMsg}](elev={foundElev}/2, ail={foundAil}/2, rud={foundRud}/1, gearS={foundGearSouth}/3, rootS={foundRootSouth}/5)";
                }
                else
                {
                    flightDiag = $"launch failed: ready={ready?[0]} cast={cast}";
                }

                Check("fixed-wing airplane (0 balloon, 0 lift rotors) launches from runway, takes off, climbs, banks into turn, lands, brakes, and lays up rotated (turns=1) keeping roles & gear",
                    launchedClean && tookOff && peakAlt > 12.0 && turned && landed && laidUp && rolesKept && gearKept && rotKept,
                    $"{flightDiag}");

                Clear();
                BuildRunway();
                yield return .2;
            }

            // ------------------------------------------------------------ Check 4: Aerodynamic Stall Recovery & Flaps Boost Low-Speed Lift/Drag
            {
                var cap = BuildPlaneAshoreAt(runX0 + 16, runY, runMidZ, WingRole.Flap);
                yield return .3;
                bool cast = yard.CastOff(null, cap, out var plane);
                bool ok4 = false;
                string d4 = "";
                if (cast && plane != null)
                {
                    var b = plane.Body;
                    plane.RaiseAnchor();
                    yield return .2;

                    double MeasureFlap(double flapVal, out double dragN)
                    {
                        b.SetPose(new Vec3d(runX0 + 100, runY + 80, runMidZ), new AtlasQuatD(0, 0, 0, 1));
                        b.LinearVelocity = new Vec3d(13.0, 0, 0);
                        plane.SetSteam(0);
                        plane.Climb = 0;
                        plane.SetFlaps(flapVal);
                        for (int i = 0; i < 20; i++)
                        {
                            b.SetPose(new Vec3d(runX0 + 100, runY + 80, runMidZ), new AtlasQuatD(0, 0, 0, 1));
                            b.LinearVelocity = new Vec3d(13.0, 0, 0);
                            Run(0.05);
                        }
                        dragN = plane.Drag;
                        return plane.Winged;
                    }
                    double lift0 = MeasureFlap(0.0, out double drag0);
                    double lift100 = MeasureFlap(1.0, out double drag100);

                    plane.SetFlaps(0.0);
                    b.SetPose(new Vec3d(runX0 + 80, runY + 110, runMidZ), new AtlasQuatD(0, 0, 0, 1));
                    b.LinearVelocity = new Vec3d(14.0, 0, 0);
                    plane.Climb = 1;
                    double maxPitch = -90, minPitchAfter = 90, speedAfter = 0;
                    for (int i = 0; i < 40; i++) { Run(0.1); double p = Pitch(plane); if (p > maxPitch) maxPitch = p; }
                    plane.Climb = 0;
                    for (int i = 0; i < 60; i++)
                    {
                        Run(0.1);
                        double p = Pitch(plane);
                        if (p < minPitchAfter) minPitchAfter = p;
                        speedAfter = b.LinearVelocity.Length();
                    }
                    bool finite = double.IsFinite(b.Position.X) && double.IsFinite(b.Position.Y) && double.IsFinite(b.LinearVelocity.Length());
                    ok4 = lift100 > lift0 * 1.30 && drag100 > drag0 && maxPitch > 12.0 && minPitchAfter < maxPitch - 8.0 && speedAfter > 10.0 && finite;
                    d4 = $"flaps(0%={lift0:0}kg/{drag0:0}N -> 100%={lift100:0}kg/{drag100:0}N), stall(maxPitch={maxPitch:0.0}deg -> recovMin={minPitchAfter:0.0}deg, v={speedAfter:0.0}b/s, finite={finite})";
                }
                Check("flaps significantly boost low-speed wing lift & landing drag, and nose-high slow flight stalls & recovers naturally without divergence",
                    ok4, $"{d4}");
                Clear();
                BuildRunway();
                yield return .2;
            }

            // ------------------------------------------------------------ Check 5: Ashore/Aboard role cycling, block-placement passthrough, land-claim protection, Sneak+RMB flaps & Rests()
            {
                var who = Person("wingtester", 990152);
                var stranger = Person("wingstranger", 990153);
                var pHoriz = new BlockPos(runX0 + 12, runY + 3, runMidZ - 2, 0);
                var pVert = new BlockPos(runX0 + 12, runY + 3, runMidZ + 2, 0);
                ba.SetBlock(h.Id("horizonshulls:wingroot-east-right"), pHoriz);
                ba.SetBlock(h.Id("horizonshulls:wingroot-east-up"), pVert);
                yield return .1;

                var bH = ba.GetBlock(pHoriz);
                var bV = ba.GetBlock(pVert);
                // Holding a placeable block ashore must return false so players can attach wing blocks cleanly
                who.Slot.Itemstack = new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:planking-oak")));
                bool blockHoldPassthrough = !bH.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = pHoriz, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) })
                    && ((ba.GetBlockEntity(pHoriz) as WingRootEntity)?.Role ?? WingRole.Fixed) == WingRole.Fixed;
                who.Slot.Itemstack = null;

                var rolesH = new List<WingRole>();
                for (int i = 0; i < 5; i++)
                {
                    bH.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = pHoriz, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) });
                    rolesH.Add((ba.GetBlockEntity(pHoriz) as WingRootEntity)?.Role ?? WingRole.Fixed);
                }
                bV.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = pVert, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) });
                var vRole1 = (ba.GetBlockEntity(pVert) as WingRootEntity)?.Role ?? WingRole.Fixed;
                bV.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = pVert, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) });
                var vRole2 = (ba.GetBlockEntity(pVert) as WingRootEntity)?.Role ?? WingRole.Fixed;

                // Negative test: foreign land claim must reject role cycling
                var claim = new LandClaim
                {
                    OwnedByPlayerUid = who.Player.PlayerUID,
                    OwnedByEntityId = who.Body.EntityId,
                    LastKnownOwnerName = "wingtester",
                    Description = "wng-test-claim",
                    Areas = new List<Cuboidi> { new(pHoriz.X - 2, pHoriz.Y - 2, pHoriz.Z - 2, pHoriz.X + 3, pHoriz.Y + 3, pHoriz.Z + 3) }
                };
                sapi.World.Claims.Add(claim);
                var beforeStranger = (ba.GetBlockEntity(pHoriz) as WingRootEntity)?.Role ?? WingRole.Fixed;
                bool strangerOk = bH.OnBlockInteractStart(sapi.World, stranger.Player, new BlockSelection { Position = pHoriz, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) });
                var afterStranger = (ba.GetBlockEntity(pHoriz) as WingRootEntity)?.Role ?? WingRole.Fixed;
                sapi.World.Claims.Remove(claim);

                // Negative test: ShipYard.Rests() guard must block WingRoot interaction & help
                bool restsBlocked = false;
                bool hadOff = sapi.ObjectCache.TryGetValue("villagers.off", out var prevOff);
                try
                {
                    sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                    var sel = new BlockSelection { Position = pHoriz, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) };
                    bool interactWhileResting = bH.OnBlockInteractStart(sapi.World, who.Player, sel);
                    var helpWhileResting = bH.GetPlacedBlockInteractionHelp(sapi.World, sel, who.Player);
                    restsBlocked = !interactWhileResting && helpWhileResting.Length == 0;
                }
                finally
                {
                    if (hadOff) sapi.ObjectCache["villagers.off"] = prevOff;
                    else sapi.ObjectCache.Remove("villagers.off");
                }

                ba.SetBlock(0, pHoriz);
                ba.SetBlock(0, pVert);

                // Aboard role cycling & Sneak+RMB flap stepping
                var cap5 = BuildPlaneAshoreAt(runX0 + 20, runY, runMidZ, WingRole.Fixed);
                yield return .3;
                bool cast5 = yard.CastOff(null, cap5, out var plane5);
                bool aboardCycleOk = false, aboardFlapOk = false;
                string aboardDiag = "";
                if (cast5 && plane5 != null)
                {
                    yield return .3;
                    var wingCell = plane5.Body.GetBlockPositions().First(p => plane5.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:wingroot-east-right" && p.X >= 0);
                    var wPos = plane5.Body.LocalToWorld(new Vec3d(wingCell.X + 0.5, wingCell.Y + 0.5, wingCell.Z + 0.5));
                    who.Body.Pos.SetPos(wPos.X, wPos.Y + 1, wPos.Z);
                    // Cycle aboard: Fixed -> Aileron -> Elevator -> Flap
                    yard.Use(who.Player, plane5, wingCell, false);
                    var r1 = WingRootEntity.RoleOf(plane5.Body.GetBlockEntityData(wingCell.X, wingCell.Y, wingCell.Z), false);
                    yard.Use(who.Player, plane5, wingCell, false);
                    var r2 = WingRootEntity.RoleOf(plane5.Body.GetBlockEntityData(wingCell.X, wingCell.Y, wingCell.Z), false);
                    yard.Use(who.Player, plane5, wingCell, false);
                    var r3 = WingRootEntity.RoleOf(plane5.Body.GetBlockEntityData(wingCell.X, wingCell.Y, wingCell.Z), false);
                    Run(0.05);
                    aboardCycleOk = r1 == WingRole.Aileron && r2 == WingRole.Elevator && r3 == WingRole.Flap && plane5.HasFlaps;
                    // Sneak+RMB on Flap root steps 0 -> 0.5 -> 1.0 -> 0.0
                    yard.Use(who.Player, plane5, wingCell, true);
                    double f1 = plane5.Flaps;
                    yard.Use(who.Player, plane5, wingCell, true);
                    double f2 = plane5.Flaps;
                    yard.Use(who.Player, plane5, wingCell, true);
                    double f3 = plane5.Flaps;
                    aboardFlapOk = Math.Abs(f1 - 0.5) < 1e-6 && Math.Abs(f2 - 1.0) < 1e-6 && Math.Abs(f3) < 1e-6;
                    aboardDiag = $"aboard=[{r1},{r2},{r3}], flaps=[{f1:0.0}->{f2:0.0}->{f3:0.0}]";
                }
                Clear();
                BuildRunway();
                yield return .2;

                bool seqOk = rolesH.SequenceEqual(new[] { WingRole.Aileron, WingRole.Elevator, WingRole.Flap, WingRole.Elevon, WingRole.Fixed })
                    && vRole1 == WingRole.Rudder && vRole2 == WingRole.Fixed;
                bool claimBlocked = !strangerOk && beforeStranger == afterStranger;
                Check("WingRoot role cycling (ashore + aboard + Sneak flaps), block-place passthrough, land-claim protection & Rests() guard all work",
                    seqOk && blockHoldPassthrough && claimBlocked && restsBlocked && aboardCycleOk && aboardFlapOk,
                    $"horiz=[{string.Join(",", rolesH)}], vert={vRole1}->{vRole2}, blockPass={blockHoldPassthrough}, claimBlocked={claimBlocked}, restsBlocked={restsBlocked}, {aboardDiag}");
            }

            // ------------------------------------------------------------ Check 6: Keeled-boat & fixed-wing AlarmBell / Voyage boundaries (Finding 3 regressions)
            {
                // (a) Keeled motorboat on dry land must NOT bypass dry-land launch check
                int kX = runX0 + 30, kY = runY + 1, kZ = runMidZ;
                for (int dx = -2; dx <= 2; dx++) ba.SetBlock(h.Id("horizonshulls:planking-oak"), new BlockPos(kX + dx, kY + 1, kZ, 0));
                ba.SetBlock(h.Id("horizonshulls:capstan"), new BlockPos(kX, kY + 2, kZ, 0));
                ba.SetBlock(h.Id("horizonshulls:helm-east"), new BlockPos(kX + 1, kY + 2, kZ, 0));
                ba.SetBlock(h.Id("horizonshulls:engine-east"), new BlockPos(kX + 2, kY + 2, kZ, 0));
                ba.SetBlock(h.Id("horizonshulls:propeller-east"), new BlockPos(kX + 3, kY + 2, kZ, 0));
                ba.SetBlock(h.Id("horizonshulls:wingroot-east-down"), new BlockPos(kX, kY, kZ, 0));
                yield return .1;
                var dryKeelReady = yard.Ready(new BlockPos(kX, kY + 2, kZ, 0));
                bool dryKeelRefused = dryKeelReady != null && dryKeelReady[0] == "not-in-water";
                BuildRunway(); // clean up dry keeled boat

                // (b) Keeled boat as body must have WingCount == 1, HasWings == false, CanFly == false, Voyage => "cannot-fly"
                var kb = atlas.CreateBody("wng_keeled_boat", new Vec3d(h.O.X + 20, h.Surface + 1, h.O.Z));
                kb.IsAnchored = true;
                for (int dx = -3; dx <= 3; dx++) kb.SetBlock(dx, 0, 0, "horizonshulls:planking-oak");
                kb.SetBlock(0, 1, 0, "horizonshulls:capstan");
                kb.SetBlock(1, 1, 0, "horizonshulls:helm-east");
                kb.SetBlock(2, 1, 0, "horizonshulls:engine-east");
                kb.SetBlock(3, 1, 0, "horizonshulls:propeller-east");
                kb.SetBlock(-3, 0, 0, "horizonshulls:rudder-east");
                kb.SetTag(Ship.BowTag, "east");
                yield return .3;
                Aboard(kb, 0, -1, 0, "horizonshulls:wingroot-east-down", 16, 0, .12, 0, 3);
                var keelShip = yard.Get(kb.Id);
                keelShip.Work(0.05, sapi);
                var keelVoy = keelShip.Trip.StartVoyage(new Vec3d(h.O.X + 80, h.Surface + 30, h.O.Z), 0, null, null);
                bool keelBoatOk = keelShip.WingCount == 1 && !keelShip.HasWings && !keelShip.CanFly
                    && keelVoy.Length >= 2 && keelVoy[0] == "error" && keelVoy[1] == "cannot-fly";
                Clear();

                // (c) Flying fixed-wing plane with AlarmBell must NOT fire AlarmCause.Lift, and Voyage must return "cannot-fly" (not "too-heavy")
                var capAlarm = BuildPlaneAshoreAt(runX0 + 16, runY, runMidZ, WingRole.Aileron, withAlarm: true);
                yield return .3;
                bool castAlarm = yard.CastOff(null, capAlarm, out var alarmPlane);
                bool planeAlarmOk = false, planeVoyOk = false;
                string alarmDiag = "";
                if (castAlarm && alarmPlane != null)
                {
                    var b = alarmPlane.Body;
                    alarmPlane.RaiseAnchor();
                    yield return .2;
                    b.SetPose(new Vec3d(runX0 + 80, runY + 95, runMidZ), new AtlasQuatD(0, 0, 0, 1));
                    b.LinearVelocity = new Vec3d(20.0, 0, 0);
                    alarmPlane.SetSteam(0.8);
                    Run(0.3); // transitions Flying == true high above ground
                    double tSec = 100.0;
                    AlarmCause worstCause = AlarmCause.None;
                    AlarmLevel worstLevel = AlarmLevel.None;
                    for (int i = 0; i < 12; i++)
                    {
                        b.SetPose(new Vec3d(runX0 + 80, runY + 95, runMidZ), new AtlasQuatD(0, 0, 0, 1));
                        b.LinearVelocity = new Vec3d(20.0, 0, 0);
                        Run(0.25);
                        tSec += 0.25;
                        yard.StepAlarms(0.25, tSec, emitSound: false);
                        if (alarmPlane.Alarm.Level > worstLevel) { worstLevel = alarmPlane.Alarm.Level; worstCause = alarmPlane.Alarm.Cause; }
                    }
                    var planeVoy = alarmPlane.Trip.StartVoyage(new Vec3d(runX0 + 140, runY + 95, runMidZ), 0, null, null);
                    planeAlarmOk = alarmPlane.Flying && alarmPlane.HasAlarm && worstCause != AlarmCause.Lift && worstLevel == AlarmLevel.None;
                    planeVoyOk = planeVoy.Length >= 2 && planeVoy[0] == "error" && planeVoy[1] == "cannot-fly";
                    alarmDiag = $"flying={alarmPlane.Flying}, hasBell={alarmPlane.HasAlarm}, worstAlarm={worstLevel}/{worstCause}, planeVoy={planeVoy[0]}/{planeVoy[1]}";
                }
                Clear();
                BuildRunway();
                yield return .2;

                Check("keeled boats stay non-flying surface ships and flying fixed-wing planes avoid false Lift alarms and return cannot-fly on Voyage",
                    dryKeelRefused && keelBoatOk && planeAlarmOk && planeVoyOk,
                    $"dryKeel={dryKeelReady?[0]}, keelBoat=(wings={keelShip.WingCount}, hasWings={keelShip.HasWings}, canFly={keelShip.CanFly}, voy={keelVoy[1]}), {alarmDiag}");
            }

            // ------------------------------------------------------------ Check 7: Performance gate (#52: 20 active winged planes < 0.5 ms/tick)
            {
                var bodies = new List<ISubGridBody>(20);
                for (int i = 0; i < 20; i++)
                {
                    int col = i % 5, row = i / 5;
                    var b = atlas.CreateBody($"wng_perf_{i}", new Vec3d(runX0 + 30 + col * 35, runY + 60 + row * 12, runZ0 + 16));
                    b.IsAnchored = true;
                    for (int x = -8; x <= 4; x++) b.SetBlock(x, 0, 0, "horizonshulls:plywood-kapok");
                    b.SetBlock(0, 1, 0, "horizonshulls:capstan");
                    b.SetTag(Ship.BowTag, "east");
                    bodies.Add(b);
                }
                yield return .5;
                var fleet = new List<Ship>(20);
                foreach (var b in bodies)
                {
                    Aboard(b, 0, 0, 1, "horizonshulls:wingroot-east-right", 32, .04, .12, 4, 8);
                    Aboard(b, 0, 0, -1, "horizonshulls:wingroot-east-left", 32, .04, .12, 4, 8);
                    Aboard(b, -8, 0, 1, "horizonshulls:wingroot-east-right", 16, 0, .12, -2, 3);
                    Aboard(b, -8, 0, -1, "horizonshulls:wingroot-east-left", 16, 0, .12, -2, 3);
                    Aboard(b, -8, 1, 0, "horizonshulls:wingroot-east-up", 16, 0, .12, 0, 3);
                    SetWingRoleAboard(b, 0, 0, 1, WingRole.Aileron);
                    SetWingRoleAboard(b, 0, 0, -1, WingRole.Aileron);
                    SetWingRoleAboard(b, -8, 0, 1, WingRole.Elevator);
                    SetWingRoleAboard(b, -8, 0, -1, WingRole.Elevator);
                    SetWingRoleAboard(b, -8, 1, 0, WingRole.Rudder);
                    fleet.Add(yard.Get(b.Id));
                }
                yield return .3;
                foreach (var s in fleet)
                {
                    s.Body.IsAnchored = false;
                    s.Body.LinearVelocity = new Vec3d(18, 0, 0);
                    s.Climb = 1;
                    s.SetRudder(0.4);
                    s.Work(0.025, sapi);
                }
                int totalWings = fleet.Sum(s => s.WingCount);
                var glideFn = typeof(Ship).GetMethod("Glide", BindingFlags.NonPublic | BindingFlags.Instance);
                var glideDel = (Action<Ship, double, IBlockAccessor>)Delegate.CreateDelegate(typeof(Action<Ship, double, IBlockAccessor>), glideFn);
                for (int w = 0; w < 60; w++)
                    foreach (var s in fleet) { s.Body.Wake(); glideDel(s, 0.025, ba); }
                yield return .1;

                var samples = new List<double>(80);
                for (int tick = 0; tick < 80; tick++)
                {
                    double t0 = Toil.Now;
                    for (int sub = 0; sub < 2; sub++)
                        foreach (var s in fleet)
                        {
                            s.Body.Wake();
                            glideDel(s, 0.025, ba);
                        }
                    samples.Add(Toil.Now - t0);
                }
                samples.Sort();
                double medMs = samples[samples.Count / 2];
                double p90Ms = samples[(int)(samples.Count * 0.90)];
                double trimMean = samples.Take(samples.Count - 4).Average();

                Check("20 active 5-wing planes (100 wings + mutual wash + control deflections) stay strictly < 0.5 ms/tick",
                    totalWings == 100 && trimMean < 0.50 && medMs < 0.50 && p90Ms < 0.50,
                    $"wings={totalWings}, trimMean={trimMean:0.000}ms/tick, med={medMs:0.000}ms/tick, p90={p90Ms:0.000}ms, max={samples[^1]:0.000}ms");
                Clear();
            }

            Blow(null);
            yield return .1;
        }

        // ------------------------------------------------------------ Server-restart persistence verification (wngr / wngrb)

        IEnumerable<double> BeforeWingsRestart()
        {
            Clear();
            Blow(_ => new Vec3d());
            yield return .2;
            var ba = sapi.World.BlockAccessor;
            int runX0 = h.O.X - 20, runMidZ = h.O.Z + 136, runY = h.Surface + 2;
            for (int cx = (runX0 >> 5) - 1; cx <= ((runX0 + 48) >> 5) + 1; cx++)
                for (int cz = ((runMidZ - 16) >> 5) - 1; cz <= ((runMidZ + 16) >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            for (int wait = 0; wait < 50; wait++)
            {
                bool loaded = true;
                for (int cx = runX0 >> 5; cx <= (runX0 + 48) >> 5 && loaded; cx++)
                    for (int cz = (runMidZ - 16) >> 5; cz <= (runMidZ + 16) >> 5 && loaded; cz++)
                        if (ba.GetChunk(cx, runY >> 5, cz) == null) loaded = false;
                if (loaded) break;
                yield return .1;
            }

            int runwayId = h.Id("game:gravel-granite");
            for (int x = runX0; x <= runX0 + 40; x++)
                for (int z = runMidZ - 14; z <= runMidZ + 14; z++)
                {
                    ba.SetBlock(runwayId, new BlockPos(x, runY, z, 0));
                    for (int y = runY + 1; y <= runY + 12; y++)
                    {
                        var p = new BlockPos(x, y, z, 0);
                        if (ba.GetBlock(p).Id != 0) ba.SetBlock(0, p);
                    }
                }
            yield return .1;

            // 1) Ashore WingRootEntity blocks (horizontal Elevator & Elevon + vertical Rudder -> tests chunk-load FromTreeAttributes/Initialize!)
            var pElev = new BlockPos(runX0 + 2, runY + 2, runMidZ - 10, 0);
            var pElevon = new BlockPos(runX0 + 2, runY + 2, runMidZ - 8, 0);
            var pRud = new BlockPos(runX0 + 2, runY + 2, runMidZ - 6, 0);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-right"), pElev);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-left"), pElevon);
            ba.SetBlock(h.Id("horizonshulls:wingroot-east-up"), pRud);
            SetWingRole(pElev, WingRole.Elevator);
            SetWingRole(pElevon, WingRole.Elevon);
            SetWingRole(pRud, WingRole.Rudder);

            // 2) Launched fixed-wing plane with Flaps=50%, 2 Flap + 2 Elevator + 1 vertical Rudder
            var cap = BuildPlaneAshoreAt(runX0 + 18, runY, runMidZ, WingRole.Flap);
            yield return .3;
            bool cast = yard.CastOff(null, cap, out var plane);
            if (cast && plane != null)
            {
                plane.SetFlaps(0.5);
                Run(2.5); // flush Remember(dt) -> SetTag
            }
            yield return .3;

            bool okBefore = cast && plane != null && plane.WingCount == 5 && plane.HasFlaps && Math.Abs(plane.Flaps - 0.5) < 0.01
                && (ba.GetBlockEntity(pElev) as WingRootEntity)?.Role == WingRole.Elevator
                && (ba.GetBlockEntity(pElevon) as WingRootEntity)?.Role == WingRole.Elevon
                && (ba.GetBlockEntity(pRud) as WingRootEntity)?.Role == WingRole.Rudder;
            Check("before restart: ashore WingRootEntity roles (including vertical Rudder) and aboard plane + 50% flaps are ready",
                okBefore,
                $"cast={cast}, wings={plane?.WingCount}, flaps={plane?.Flaps:0.00}, ashore=[{(ba.GetBlockEntity(pElev) as WingRootEntity)?.Role},{(ba.GetBlockEntity(pElevon) as WingRootEntity)?.Role},{(ba.GetBlockEntity(pRud) as WingRootEntity)?.Role}]");
        }

        IEnumerable<double> AfterWingsRestart()
        {
            yield return .6;
            var ba = sapi.World.BlockAccessor;
            int runX0 = h.O.X - 20, runMidZ = h.O.Z + 136, runY = h.Surface + 2;
            for (int cx = (runX0 >> 5) - 1; cx <= ((runX0 + 48) >> 5) + 1; cx++)
                for (int cz = ((runMidZ - 16) >> 5) - 1; cz <= ((runMidZ + 16) >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            for (int wait = 0; wait < 50; wait++)
            {
                bool loaded = true;
                for (int cx = runX0 >> 5; cx <= (runX0 + 48) >> 5 && loaded; cx++)
                    for (int cz = (runMidZ - 16) >> 5; cz <= (runMidZ + 16) >> 5 && loaded; cz++)
                        if (ba.GetChunk(cx, runY >> 5, cz) == null) loaded = false;
                if (loaded) break;
                yield return .1;
            }
            yield return .3;
            Run(0.5);

            var pElev = new BlockPos(runX0 + 2, runY + 2, runMidZ - 10, 0);
            var pElevon = new BlockPos(runX0 + 2, runY + 2, runMidZ - 8, 0);
            var pRud = new BlockPos(runX0 + 2, runY + 2, runMidZ - 6, 0);
            var rElev = (ba.GetBlockEntity(pElev) as WingRootEntity)?.Role ?? WingRole.Fixed;
            var rElevon = (ba.GetBlockEntity(pElevon) as WingRootEntity)?.Role ?? WingRole.Fixed;
            var rRud = (ba.GetBlockEntity(pRud) as WingRootEntity)?.Role ?? WingRole.Fixed;
            bool ashoreOk = rElev == WingRole.Elevator && rElevon == WingRole.Elevon && rRud == WingRole.Rudder;

            var body = atlas.GetAllBodies().FirstOrDefault(b => b.Tags.ContainsKey(Ship.BowTag));
            var plane = body != null ? yard.Get(body.Id) : null;
            plane?.Work(0.05, sapi);
            int aboardFlap = 0, aboardElev = 0, aboardRud = 0;
            if (body != null)
            {
                foreach (var cell in body.GetBlockPositions())
                {
                    string code = body.GetBlockCode(cell.X, cell.Y, cell.Z);
                    if (code == null || !code.StartsWith("horizonshulls:wingroot-")) continue;
                    bool vert = code.EndsWith("-up") || code.EndsWith("-down");
                    var livePos = atlas.LivePos(body.Id, cell.X, cell.Y, cell.Z);
                    var role = livePos != null && ba.GetBlockEntity(livePos) is WingRootEntity lbe
                        ? WingRootEntity.Sanitize(lbe.Role, vert)
                        : WingRootEntity.RoleOf(body.GetBlockEntityData(cell.X, cell.Y, cell.Z), vert);
                    if (role == WingRole.Flap) aboardFlap++;
                    else if (role == WingRole.Elevator) aboardElev++;
                    else if (role == WingRole.Rudder) aboardRud++;
                }
            }
            bool aboardOk = plane != null && plane.WingCount == 5 && plane.HasWings && plane.HasFlaps
                && Math.Abs(plane.Flaps - 0.5) < 0.01 && aboardFlap == 2 && aboardElev == 2 && aboardRud == 1;

            Check("after server restart: ashore horizontal + vertical Rudder WingRootEntity roles and aboard plane wing roles + 50% flaps persist cleanly",
                ashoreOk && aboardOk,
                $"ashore=[elev={rElev}, elevon={rElevon}, rud={rRud}], aboard=(wings={plane?.WingCount}/5, hasWings={plane?.HasWings}, flaps={plane?.Flaps:0.00}, roles={aboardFlap}F/{aboardElev}E/{aboardRud}R)");
        }
    }
}
