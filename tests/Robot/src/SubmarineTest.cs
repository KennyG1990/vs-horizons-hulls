using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HeavyWorld;
using HorizonsHulls;
using HullsHarbour;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>
    /// End-to-end dedicated-server verification for vs-atlas-core#54 ("Diving: submarines with tanks, planes and air to breathe"):
    /// 1. Ballast tank &amp; pump: axle-driven vs hand pumping, claims &amp; Rests() guards, block-hold passthrough.
    /// 2. Full submarine dive cycle: dry-land refusal, water launch, diving >= 10 b, automatic HeldDepth lock/hold,
    ///    submerged Elevator diving planes, underwater rudder steering, surfacing, and 90-deg rotated LayUp persistence.
    /// 3. Dry interior underwater with glass &amp; leaded glass panes + closed watertight hatch (Swimming==false,
    ///    FeetInLiquid==false, EntityBehaviorBreathe.HasAir==true), and rapid cabin flooding when opening the hatch underwater.
    /// 4. Cabin air consumption by crew vs running steam engine, suffocation (HasAir->false) + AlarmCause.Air, and surface refill.
    /// 5. Material crush depth: pine/plain-glass safe at 12 m, creaks + AlarmCause.Crush near ~18-19 m without breaking yet,
    ///    breaches weakest block past 23 m flooding cabin; iron/quartz-glass stays dry &amp; intact at 32 m.
    /// 6. Performance gate: 20 active submerged submarines stay strictly &lt; 0.50 ms/tick.
    /// 7. Full dedicated-server restart persistence (subr / subrb).
    /// </summary>
    public sealed partial class Robot
    {
        const int SubPoolHalfX = 32;
        const int SubPoolHalfZ = 14;
        const int SubPoolDepth = 46;

        IEnumerable<double> BuildSubOcean(int cxWorld, int czWorld, int floorY)
        {
            var ba = sapi.World.BlockAccessor;
            int x0 = cxWorld - SubPoolHalfX - 2, x1 = cxWorld + SubPoolHalfX + 2;
            int z0 = czWorld - SubPoolHalfZ - 2, z1 = czWorld + SubPoolHalfZ + 2;
            for (int cx = (x0 >> 5) - 1; cx <= (x1 >> 5) + 1; cx++)
                for (int cz = (z0 >> 5) - 1; cz <= (z1 >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);

            for (int wait = 0; wait < 60; wait++)
            {
                bool loaded = true;
                for (int cx = x0 >> 5; cx <= x1 >> 5 && loaded; cx++)
                    for (int cz = z0 >> 5; cz <= z1 >> 5 && loaded; cz++)
                        if (ba.GetChunk(cx, floorY >> 5, cz) == null) loaded = false;
                if (loaded) break;
                yield return .1;
            }

            HeavyWorldSystem.Water?.ClearAll();
            var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            int rock = h.Id("game:rock-granite");
            int water = h.Id("game:water-still-7");
            int topWaterY = floorY + SubPoolDepth;
            Lakes.SuppressHooks = true;
            Slides.SuppressHooks = true;
            Buildings.SuppressHooks = true;
            try
            {
                for (int x = cxWorld - SubPoolHalfX - 1; x <= cxWorld + SubPoolHalfX + 1; x++)
                    for (int z = czWorld - SubPoolHalfZ - 1; z <= czWorld + SubPoolHalfZ + 1; z++)
                    {
                        bool rim = x == cxWorld - SubPoolHalfX - 1 || x == cxWorld + SubPoolHalfX + 1
                            || z == czWorld - SubPoolHalfZ - 1 || z == czWorld + SubPoolHalfZ + 1;
                        for (int y = floorY; y <= topWaterY + 8; y++)
                        {
                            var p = new BlockPos(x, y, z, 0);
                            if (y == floorY || (rim && y <= topWaterY + 1))
                            {
                                bulk.SetBlock(rock, p);
                                bulk.SetBlock(0, p, BlockLayersAccess.Fluid);
                            }
                            else if (y <= topWaterY)
                            {
                                bulk.SetBlock(0, p);
                                bulk.SetBlock(water, p, BlockLayersAccess.Fluid);
                            }
                            else
                            {
                                bulk.SetBlock(0, p);
                                bulk.SetBlock(0, p, BlockLayersAccess.Fluid);
                            }
                        }
                    }
                bulk.Commit();
            }
            finally
            {
                Lakes.SuppressHooks = false;
                Slides.SuppressHooks = false;
                Buildings.SuppressHooks = false;
            }
            yield return .1;
        }

        string FindLeadedGlassPane()
        {
            // -ns panes face North/South (running East-West along X), sealing our z = +-2 cabin side walls!
            var pane = sapi.World.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Code.Path.StartsWith("glasspane-leaded-") && b.Code.Path.EndsWith("-ns"))
                ?? sapi.World.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Code.Path.StartsWith("glasspane-leaded-"));
            return pane?.Code.ToString() ?? "game:glass-plain";
        }

        /// <summary>
        /// Builds a balanced, fore-aft symmetric, Archimedes-honest sealed submarine facing EAST:
        /// - Outer shell x = -6..+6 (13), y = 0..3 (4), z = -2..+2 (5) => ~242 m^3 submerged displacement (~242 t).
        /// - Symmetric iron + granite keel along y = 0 (~226 t empty mass -> floats level at waterline with +16 t reserve!).
        /// - Dry sealed cabin x = -2..+2, y = 1..2, z = -1..+1 (30 m^3) with helm, capstan, dedicated pump engine + ballastpump, optional alarmbell.
        /// - Symmetric forward ballast bay (x = +4..+5, 12 m^3) + aft ballast bay (x = -5..-4, 12 m^3)
        ///   plus 4 ballasttank blocks in the bulkheads => 28,000 kg variable seawater ballast (+28 t -> tips to -12 t negative buoyancy to dive!).
        /// - Stern propulsion outside aft wall driving propeller-east + rudder-east, plus optional symmetric bow &amp; stern Elevator diving planes.
        /// </summary>
        BlockPos BuildSubAshoreAt(
            int ox, int oy, int oz,
            string hullBlock = "horizonshulls:sheet-iron",
            string glassBlock = "game:glass-quartz",
            string extraSideGlass = null,
            bool withPumpEngine = true,
            bool withPropEngine = true,
            bool withPlanes = true,
            bool withAlarm = false,
            bool floodExterior = true)
        {
            var ba = sapi.World.BlockAccessor;
            int water = h.Id("game:water-still-7");
            void Set(int x, int y, int z, string code)
            {
                var p = new BlockPos(ox + x, oy + y, oz + z, 0);
                ba.SetBlock(code == null ? 0 : h.Id(code), p);
                ba.SetBlock(0, p, BlockLayersAccess.Fluid);
            }

            // Clear footprint completely first (no stray fluid inside hull)
            for (int x = -8; x <= 7; x++)
                for (int y = 0; y <= 5; y++)
                    for (int z = -6; z <= 6; z++)
                        Set(x, y, z, null);

            // Outer box shell x = -6..+6, y = 0..3, z = -2..+2
            for (int x = -6; x <= 6; x++)
                for (int y = 0; y <= 3; y++)
                    for (int z = -2; z <= 2; z++)
                    {
                        bool onFloor = y == 0;
                        bool onRoof = y == 3;
                        bool onWall = x == -6 || x == 6 || z == -2 || z == 2;
                        if (onFloor)
                        {
                            // Fore-aft symmetric heavy keel tuned to exact Archimedes buoyancy:
                            // 21 iron + 18 granite => +19 t surface buoyancy (28 t ballast -> -9 t dive!).
                            bool isIron = (z == 0 && Math.Abs(x) <= 5) || (Math.Abs(z) == 1 && Math.Abs(x) <= 2);
                            bool isStone = !isIron && Math.Abs(z) <= 1;
                            Set(x, y, z, isIron ? "game:metalblock-new-plain-iron" : isStone ? "game:stonebricks-granite" : hullBlock);
                        }
                        else if (onRoof || onWall)
                        {
                            Set(x, y, z, hullBlock);
                        }
                    }

            // Symmetric internal bulkheads at x = +-3 separating forward (x=+4..+5) and aft (x=-5..-4) ballast bays from dry cabin (x=-2..+2)
            for (int y = 1; y <= 2; y++)
                for (int z = -1; z <= 1; z++)
                {
                    Set(3, y, z, hullBlock);
                    Set(-3, y, z, hullBlock);
                }
            // Place 4 ballasttank blocks symmetrically in both bulkheads -> 4,000 + 12,000 + 12,000 = 28,000 kg ballast!
            Set(3, 1, -1, "horizonshulls:ballasttank");
            Set(3, 1, 1, "horizonshulls:ballasttank");
            Set(-3, 1, -1, "horizonshulls:ballasttank");
            Set(-3, 1, 1, "horizonshulls:ballasttank");

            // Watertight hatch in cabin roof at (0, 3, 0)
            Set(0, 3, 0, "horizonshulls:hatch-closed");

            // Viewports on cabin walls (y = 2)
            if (glassBlock != null)
            {
                Set(0, 2, -2, glassBlock);
                Set(1, 2, -2, glassBlock);
                Set(0, 2, 2, extraSideGlass ?? glassBlock);
                Set(1, 2, 2, extraSideGlass ?? glassBlock);
            }

            // Cabin equipment (x = -2..+2, y = 1..2, z = -1..+1):
            Set(2, 1, 0, "horizonshulls:helm-east");
            Set(1, 1, 0, "horizonshulls:capstan");
            if (withAlarm) Set(2, 2, -1, "horizonshulls:alarmbell-east");

            // Dedicated internal ballast pump (driven by internal pump engine via shaft when withPumpEngine == true)
            Set(-2, 1, 1, "horizonshulls:ballastpump-east");
            if (withPumpEngine)
            {
                Set(-1, 1, 1, "horizonshulls:engine-east"); // shaft exits WEST (-X) straight into ballastpump-east at (-2,1,1)!
            }

            // External stern propulsion (sealed off behind aft wall x = -6):
            if (withPropEngine)
            {
                Set(-7, 1, 0, "horizonshulls:engine-east");    // shaft exits WEST (-X) into propeller-east at (-8,1,0)
                Set(-8, 1, 0, "horizonshulls:propeller-east");
            }
            Set(-7, 0, 0, "horizonshulls:rudder-east");

            // Optional symmetric bow & stern horizontal oak Elevator diving planes (thick carved oak bears rho=1000 water loads easily)
            if (withPlanes)
            {
                foreach (int px in new[] { 5, -5 })
                {
                    var pR = new BlockPos(ox + px, oy + 1, oz + 3, 0);
                    var pL = new BlockPos(ox + px, oy + 1, oz - 3, 0);
                    ba.SetBlock(h.Id("horizonshulls:wingroot-east-right"), pR);
                    ba.SetBlock(h.Id("horizonshulls:wingroot-east-left"), pL);
                    Foil(pR, 32, 0, .25, 0, 3, "game:planks-oak-ud");
                    Foil(pL, 32, 0, .25, 0, 3, "game:planks-oak-ud");
                    SetWingRole(pR, WingRole.Elevator);
                    SetWingRole(pL, WingRole.Elevator);
                }
            }

            // Restore exterior water around the hull outside the outer shell (only when building inside ocean pool)
            if (floodExterior)
            {
                for (int x = -8; x <= 7; x++)
                    for (int y = 0; y <= 2; y++)
                        for (int z = -7; z <= 7; z++)
                        {
                            bool insideShell = x >= -6 && x <= 6 && y >= 0 && y <= 3 && z >= -2 && z <= 2;
                            if (insideShell) continue;
                            var p = new BlockPos(ox + x, oy + y, oz + z, 0);
                            if (ba.GetBlock(p).Id == 0) ba.SetBlock(water, p, BlockLayersAccess.Fluid);
                        }
            }

            return new BlockPos(ox + 1, oy + 1, oz, 0); // capstan pos
        }

        EntityAgent SpawnBreathingCrew(ISubGridBody body, Vec3d localPos)
        {
            var type = sapi.World.EntityTypes.FirstOrDefault(t =>
                t?.Code != null
                && (t.Code.Path.StartsWith("wolf") || t.Code.Path.StartsWith("sheep") || t.Code.Path.StartsWith("hare") || t.Code.Path.StartsWith("pig"))
                && t.Server?.BehaviorsAsJsonObj?.Any(jb => jb["code"]?.AsString() == "breathe") == true)
                ?? sapi.World.EntityTypes.FirstOrDefault(t => t?.Code != null && t.Server?.BehaviorsAsJsonObj?.Any(jb => jb["code"]?.AsString() == "breathe") == true);
            if (type == null) throw new Exception("No EntityAgent with breathe behavior found");
            var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type);
            var w = body.LocalToWorld(localPos);
            e.Pos.SetPos(w.X, w.Y + 0.05, w.Z);
            e.PositionBeforeFalling.Set(w.X, w.Y, w.Z);
            e.AlwaysActive = true;
            sapi.World.SpawnEntity(e);
            if (legs == 0) legs = sapi.Event.RegisterGameTickListener(Walk, 20);
            crew.Add(e);
            var tasks = e.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            if (tasks != null) { tasks.StopTasks(); foreach (var t in tasks.AllTasks.ToArray()) tasks.RemoveTask(t); }
            return e;
        }

        void TickEntityBreathe(EntityAgent e, ISubGridBody body, Vec3d localPos)
        {
            var w = body.LocalToWorld(localPos);
            e.ServerPos.SetPos(w.X, w.Y, w.Z);
            e.Pos.SetPos(w.X, w.Y, w.Z);
            foreach (var b in e.SidedProperties.Behaviors)
                if (b is IPhysicsTickable pt) { pt.OnPhysicsTick(1 / 30f); pt.AfterPhysicsTick(1 / 30f); }
            var breathe = e.GetBehavior<EntityBehaviorBreathe>();
            breathe?.Check();
        }

        IEnumerable<double> SubmarineTests()
        {
            Clear();
            Calm();
            yield return .2;
            var ba = sapi.World.BlockAccessor;

            int poolCx = h.O.X + 180;
            int poolCz = h.O.Z + 120;
            int floorY = h.Surface + 4;
            int topWaterY = floorY + SubPoolDepth; // water surface ~ topWaterY + 0.875
            foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;

            // ------------------------------------------------------------ Check 1: Tank & Pump (axle vs hand, claims, Rests(), block-hold)
            {
                var owner = Person("sub-owner-uid", 990541);
                var stranger = Person("sub-stranger-uid", 990542);
                var testPos = new BlockPos(h.O.X + 4, h.Surface + 2, h.O.Z - 30, 0);
                var hatchPos = testPos.AddCopy(0, 0, 2);
                ba.SetBlock(h.Id("horizonshulls:ballastpump-east"), testPos);
                ba.SetBlock(h.Id("horizonshulls:hatch-closed"), hatchPos);
                var pumpBlk = ba.GetBlock(testPos);
                var hatchBlk = ba.GetBlock(hatchPos);

                // Block-hold passthrough ashore returns false
                owner.Slot.Itemstack = new ItemStack(sapi.World.GetBlock(new AssetLocation("game:rock-granite")));
                bool pumpHoldFalse = !pumpBlk.OnBlockInteractStart(sapi.World, owner.Player, new BlockSelection { Position = testPos });
                bool hatchHoldFalse = !hatchBlk.OnBlockInteractStart(sapi.World, owner.Player, new BlockSelection { Position = hatchPos });
                owner.Slot.Itemstack = null;

                // Foreign land claim blocks both ashore
                var claim = new LandClaim
                {
                    Areas = new List<Cuboidi> { new Cuboidi(testPos.X - 3, testPos.Y - 2, testPos.Z - 3, testPos.X + 3, testPos.Y + 3, testPos.Z + 5) },
                    OwnedByPlayerUid = owner.Player.PlayerUID,
                    OwnedByEntityId = owner.Body.EntityId,
                    LastKnownOwnerName = owner.Player.PlayerName
                };
                sapi.World.Claims.Add(claim);
                bool strangerPumpBlocked = !pumpBlk.OnBlockInteractStart(sapi.World, stranger.Player, new BlockSelection { Position = testPos });
                bool strangerHatchBlocked = !hatchBlk.OnBlockInteractStart(sapi.World, stranger.Player, new BlockSelection { Position = hatchPos })
                    && ba.GetBlock(hatchPos).Code.Path == "hatch-closed";

                // Owner toggles hatch ashore
                bool ownerHatchToggled = hatchBlk.OnBlockInteractStart(sapi.World, owner.Player, new BlockSelection { Position = hatchPos })
                    && ba.GetBlock(hatchPos).Code.Path == "hatch-open";
                ba.GetBlock(hatchPos).OnBlockInteractStart(sapi.World, owner.Player, new BlockSelection { Position = hatchPos }); // back to closed
                bool ownerHatchClosedBack = ba.GetBlock(hatchPos).Code.Path == "hatch-closed";
                sapi.World.Claims.Remove(claim);

                // Rests() guard blocks interactions and hides help (Kin & Craft villagers.off ObjectCache)
                sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                bool restsBlocks = !pumpBlk.OnBlockInteractStart(sapi.World, owner.Player, new BlockSelection { Position = testPos })
                    && !hatchBlk.OnBlockInteractStart(sapi.World, owner.Player, new BlockSelection { Position = hatchPos })
                    && pumpBlk.GetPlacedBlockInteractionHelp(sapi.World, new BlockSelection { Position = testPos }, owner.Player).Length == 0
                    && hatchBlk.GetPlacedBlockInteractionHelp(sapi.World, new BlockSelection { Position = hatchPos }, owner.Player).Length == 0;
                sapi.ObjectCache.Remove("villagers.off");

                ba.SetBlock(0, testPos);
                ba.SetBlock(0, hatchPos);

                // Pumpless submarine (ballasttank without ballastpump) must have CanDive == false
                // No-engine submarine (ballasttank + ballastpump, NO engine) must have PoweredPumpRate == 0 while HandPump works cleanly!
                var capNoEng = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz, withPumpEngine: false, withPropEngine: false, withPlanes: false);
                yield return .2;
                bool castNoEng = yard.CastOff(null, capNoEng, out var subNoEng);
                subNoEng?.RaiseAnchor();
                Run(1.0);
                double noEngRateIn = subNoEng?.PoweredPumpRate(floodIn: true) ?? -1;
                double noEngRateOut = subNoEng?.PoweredPumpRate(floodIn: false) ?? -1;
                double handMovedIn = subNoEng != null ? subNoEng.HandPump(floodIn: true) : 0;
                double kgAfterHandIn = subNoEng?.BallastKg ?? 0;
                double handShould = Math.Min(600, 1200 / (1 + (subNoEng?.Depth ?? 0)));          // one stroke has so much work in it, so it lifts less out of deeper water
                double handMovedOut = subNoEng != null ? subNoEng.HandPump(floodIn: false) : 0;
                double kgAfterHandOut = subNoEng?.BallastKg ?? 0;
                // Removing the ballastpump must immediately set CanDive == false
                bool pumplessCantDive = false;
                if (subNoEng != null)
                {
                    var pumpCell = subNoEng.Body.GetBlockPositions().First(p => subNoEng.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:ballastpump-"));
                    subNoEng.Body.SetBlock(pumpCell.X, pumpCell.Y, pumpCell.Z, "game:air");
                    subNoEng.Work(0.05, sapi);
                    pumplessCantDive = !subNoEng.HasPump && !subNoEng.CanDive;
                }
                Clear();
                foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;

                // Powered axle pump rate on an engine-driven submarine must be > 3x faster than hand pumping
                var cap1 = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz, withPumpEngine: true, withPropEngine: false, withPlanes: false);
                yield return .2;
                bool cast1 = yard.CastOff(null, cap1, out var sub1);
                sub1?.RaiseAnchor();
                Run(1.0);
                double poweredRateOut = 0, poweredRateIn = 0, handRatePerSec = 600; double lifted = 0, drags = 0, deep = 0, slows = 999;
                if (sub1 != null)
                {
                    sub1.Climb = -1;
                    Run(2.5);
                    poweredRateIn = sub1.PoweredPumpRate(floodIn: true);
                    poweredRateOut = sub1.PoweredPumpRate(floodIn: false);
                    handRatePerSec = Math.Min(600.0, 1200.0 / (1.0 + sub1.Depth)); // one turn of the crank a second, against the same water

                    // Down to ten blocks and up again. What the pump lifts out of the depth is work, and the engine has to give it.
                    for (int i = 0; i < 60 && sub1.Depth < 9.5; i++) Run(1);
                    sub1.Climb = 0; Run(10); yield return .05; deep = sub1.Depth;
                    var turning = sub1.Drive.All.First(q => q.Pumps.Count > 0); sub1.Climb = 1;
                    for (int i = 0; i < 12; i++)
                    {
                        double had = sub1.BallastKg, head = sub1.Depth + 1; Run(1); double kg = had - sub1.BallastKg, kilowatts = kg * 9.81 * (head + sub1.Depth + 1) / 2 / .7 / 1000;
                        if (kilowatts > lifted) (lifted, drags, slows) = (kilowatts, kg, sub1.ShaftSpeedAt(turning.Pumps[0].At.X, turning.Pumps[0].At.Y, turning.Pumps[0].At.Z, turning.Pumps[0].Side));
                    }
                    sub1.Climb = 0;
                }
                Check("what a pump lifts out of the depth is no more than its engine gives", deep > 6 && lifted > 15 && lifted < 150, $"{drags:0} kg in the best second from {deep:0.0} blocks down: {lifted:0} kW with the losses, one engine gives 112 and its flywheel some more for a moment, the shaft turns {slows:0} radians a second");
                bool axleFaster = poweredRateOut > handRatePerSec * 3.0 && poweredRateIn > handRatePerSec * 3.0;
                bool handWorks = handMovedIn >= 500 && kgAfterHandIn >= 500 && Math.Abs(handMovedOut + handShould) < 40 && kgAfterHandOut < kgAfterHandIn - .8 * handShould;
                bool noEngZeroPowered = noEngRateIn == 0 && noEngRateOut == 0;

                Check("ballast tank & pump honor claims/Rests()/block-hold, require pump for CanDive, hand-pump works with 0 engine, and axle pump is >3x faster",
                    pumpHoldFalse && hatchHoldFalse && strangerPumpBlocked && strangerHatchBlocked && ownerHatchToggled && ownerHatchClosedBack
                    && restsBlocks && castNoEng && noEngZeroPowered && handWorks && pumplessCantDive && cast1 && axleFaster,
                    $"hold=({pumpHoldFalse},{hatchHoldFalse}), claim=({strangerPumpBlocked},{strangerHatchBlocked}), ownerHatch=({ownerHatchToggled},{ownerHatchClosedBack}), rests={restsBlocks}, noEngRate=({noEngRateIn:0},{noEngRateOut:0}), noPumpCanDive={!pumplessCantDive}, handIn={handMovedIn:0}kg, handOut={handMovedOut:0}kg of {handShould:0}, axleOut={poweredRateOut:0}kg/s, axleIn={poweredRateIn:0}kg/s");

                Clear();
                foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;
            }

            // ------------------------------------------------------------ Check 2: Dry-land refusal, dive >= 10 b, HeldDepth hold, submerged Elevator planes, underwater steering, surfacing & rotated LayUp
            {
                // 2a. Submarines with diving planes must NOT launch from dry land
                var dryCap = BuildSubAshoreAt(h.O.X + Harbour.PoolL + 16, h.Surface + 2, h.O.Z + 12, withPlanes: true, floodExterior: false);
                yield return .1;
                var dryRes = yard.Ready(dryCap);
                bool dryRefused = dryRes != null && dryRes.Length >= 1 && dryRes[0] == "not-in-water";
                // Clean up dry-land sub blocks
                for (int x = -8; x <= 7; x++)
                    for (int y = 0; y <= 5; y++)
                        for (int z = -7; z <= 7; z++)
                            ba.SetBlock(0, new BlockPos(h.O.X + Harbour.PoolL + 16 + x, h.Surface + 2 + y, h.O.Z + 12 + z, 0));

                // 2b. Water launch (let launch splash settle to equilibrium waterline)
                var cap2 = BuildSubAshoreAt(poolCx - 12, topWaterY - 2, poolCz, withPumpEngine: true, withPropEngine: true, withPlanes: true);
                yield return .2;
                bool cast2 = yard.CastOff(null, cap2, out var sub);
                sub?.RaiseAnchor();
                Run(10.0);

                bool flagsOk = sub != null && sub.CanDive && !sub.CanFly && !sub.HasWings && sub.HasBallast && sub.HasPump && sub.BallastCapacity >= 18000;
                double surfDepth0 = sub?.Depth ?? 99;

                // 2c. Dive >= 10 blocks deep via Climb = -1
                double dived = 0, letGo = 0, stops = 0, ranOn = 0;
                if (sub != null)
                {
                    sub.Climb = -1;
                    for (; dived < 40 && sub.Depth < 12.0; dived += .5) Run(0.5);
                    sub.Climb = 0; letGo = sub.Depth;
                    // Worked out for 240 t with one pump: she needs 12 to 15 seconds and 4 to 7 blocks until she lies still, and then she does not climb back.
                    for (; stops < 30 && Math.Abs(sub.Body.LinearVelocity.Y) > .08; stops += .5) { Run(.5); ranOn = Math.Max(ranOn, sub.Depth - letGo); }
                    Run(2);
                }
                double lockedDepth = sub?.HeldDepth ?? double.NaN;
                double maxDepthErr = 0, maxAbsVy = 0;
                if (sub != null && !double.IsNaN(lockedDepth))
                {
                    // Hold depth for 15 s
                    for (int i = 0; i < 30; i++)
                    {
                        Run(0.5);
                        maxDepthErr = Math.Max(maxDepthErr, Math.Abs(sub.Depth - lockedDepth));
                        maxAbsVy = Math.Max(maxAbsVy, Math.Abs(sub.Body.LinearVelocity.Y));
                    }
                }
                bool holdOk = !double.IsNaN(lockedDepth) && lockedDepth >= 10.0 && maxDepthErr < 1.0 && maxAbsVy < 0.30 && stops < 30 && ranOn < 8 && lockedDepth > letGo;

                // 2d. Submerged Elevator diving planes + underwater rudder steering while moving forward
                double letGoPlanes = 0, letGoVy = 0, planePitchUp = 0, planePitchDown = 0, yawTurned = 0;
                int planesLeft = 0;
                if (sub != null)
                {
                    // Place near west side of deep pool at depth ~14 m, drive forward with submerged iron Elevator planes
                    sub.SetHeldDepth(double.NaN);
                    sub.Body.SetPose(new Vec3d(poolCx - 16, topWaterY - 14, poolCz), new AtlasQuatD(0, 0, 0, 1));
                    sub.Body.AngularVelocity = new Vec3d();
                    sub.SetSteam(1.0);
                    sub.Climb = 1; // nose-up plane command
                    for (int i = 0; i < 20; i++)
                    {
                        sub.Body.LinearVelocity = new Vec3d(5.0, sub.Body.LinearVelocity.Y, 0);
                        Run(0.1);
                    }
                    planePitchUp = Pitch(sub);

                    sub.Body.SetPose(new Vec3d(poolCx - 16, topWaterY - 14, poolCz), new AtlasQuatD(0, 0, 0, 1));
                    sub.Body.AngularVelocity = new Vec3d();
                    sub.Climb = -1; // nose-down plane command
                    for (int i = 0; i < 20; i++)
                    {
                        sub.Body.LinearVelocity = new Vec3d(5.0, sub.Body.LinearVelocity.Y, 0);
                        Run(0.1);
                    }
                    planePitchDown = Pitch(sub);
                    planesLeft = sub.WingCount;
                    // The key is let go while she sinks at speed: the planes go up, against the way she moves. Above zero is up.
                    sub.Climb = 0; sub.Body.LinearVelocity = new Vec3d(5.0, -.8, 0); Run(.1); letGoPlanes = (double)typeof(Ship).GetField("subPlaneCmd", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(sub); letGoVy = sub.Body.LinearVelocity.Y;

                    // Underwater rudder steering
                    sub.Climb = 0;
                    sub.SetHeldDepth(14.0);
                    sub.Body.SetPose(new Vec3d(poolCx - 14, topWaterY - 14, poolCz), new AtlasQuatD(0, 0, 0, 1));
                    sub.Body.LinearVelocity = new Vec3d(4.0, 0, 0);
                    sub.Body.AngularVelocity = new Vec3d();
                    double h0 = Heading(sub);
                    sub.SetSteam(1.0);
                    sub.SetRudder(1.0);
                    Run(7.5);
                    yawTurned = Math.Abs(Diff(Heading(sub), h0));
                    sub.SetRudder(0);
                    sub.SetSteam(0);
                }
                bool planesOk = planesLeft == 4 && (planePitchUp - planePitchDown) > 2.5 && letGoVy < -.3 && letGoPlanes > .03;
                bool steerOk = yawTurned > 18.0;

                // 2e. Surface cleanly & test 90-deg rotated LayUp persistence
                double depthAfterSurface = 99;
                bool layUpOk = false;
                string layUpDiag = "";
                if (sub != null)
                {
                    sub.Body.SetPose(new Vec3d(poolCx, topWaterY - 12, poolCz), new AtlasQuatD(0, 0, 0, 1));
                    sub.Body.LinearVelocity = new Vec3d();
                    sub.Body.AngularVelocity = new Vec3d();
                    sub.Climb = 1;
                    for (int i = 0; i < 60 && sub.Depth > 3.2; i++) Run(0.5);
                    sub.Climb = 0;
                    Run(6.0);
                    depthAfterSurface = sub.Depth;

                    // Set known tank fill, stop, rotate 90 deg clockwise (east -> south), and LayUp
                    sub.AdjustBallast(-sub.BallastKg);
                    sub.AdjustBallast(5600); // ~800 kg across the 4 standalone tanks + ~4800 kg across the 2 bays
                    double expectedTotalKg = sub.BallastKg;
                    var q90 = new AtlasQuatD(0, Math.Sin(-Math.PI / 4), 0, Math.Cos(-Math.PI / 4)); // east -> south
                    sub.Body.SetPose(new Vec3d(poolCx, topWaterY - 0.5, poolCz), q90);
                    sub.Body.LinearVelocity = new Vec3d();
                    sub.Body.AngularVelocity = new Vec3d();
                    bool laid = yard.LayUp(null, sub);

                    int foundPumpSouth = 0, foundHatchClosed = 0, foundTanks = 0;
                    double recoveredTankKg = 0;
                    if (laid)
                    {
                        for (int x = poolCx - 12; x <= poolCx + 12; x++)
                            for (int y = topWaterY - 6; y <= topWaterY + 6; y++)
                                for (int z = poolCz - 12; z <= poolCz + 12; z++)
                                {
                                    var p = new BlockPos(x, y, z, 0);
                                    string code = ba.GetBlock(p).Code?.ToString() ?? "";
                                    if (code == "horizonshulls:ballastpump-south") foundPumpSouth++;
                                    else if (code == "horizonshulls:hatch-closed") foundHatchClosed++;
                                    else if (code == "horizonshulls:ballasttank")
                                    {
                                        foundTanks++;
                                        if (ba.GetBlockEntity(p) is BallastTankEntity bte) recoveredTankKg += bte.WaterKg;
                                    }
                                }
                    }
                    layUpOk = laid && foundPumpSouth == 1 && foundHatchClosed == 1 && foundTanks == 4 && recoveredTankKg > 500;
                    layUpDiag = $"laid={laid}, pumpS={foundPumpSouth}, hatch={foundHatchClosed}, tanks={foundTanks}, tankKg={recoveredTankKg:0}/{expectedTotalKg:0}";
                }

                Check("submarine refuses dry land, dives >=10b, holds HeldDepth +-1b for 15s, responds to diving planes & rudder, surfaces, and preserves parts on rotated LayUp",
                    dryRefused && cast2 && flagsOk && surfDepth0 < 4.0 && holdOk && planesOk && steerOk && depthAfterSurface < 3.6 && layUpOk,
                    $"dryRef={dryRefused}, flags={flagsOk}, surf0={surfDepth0:0.0}m, dived {dived:0.0} s, let go at {letGo:0.0}m with {sub?.Body.Mass / 1000:0}t, ran on {ranOn:0.0}m in {stops:0.0} s, hold={lockedDepth:0.0}m(err={maxDepthErr:0.00}m,vy={maxAbsVy:0.00}), planes=({planesLeft},up={planePitchUp:0.0}d,dn={planePitchDown:0.0}d, let go sinking at {-letGoVy:0.00} they stand at {letGoPlanes:0.000}), yaw={yawTurned:0.0}d, surfEnd={depthAfterSurface:0.0}m, {layUpDiag}");

                Clear();
                foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;
            }

            // ------------------------------------------------------------ Check 3: Dry interior underwater with glass & leaded glass panes + hatch flooding
            {
                string leadedPane = FindLeadedGlassPane();
                var cap3 = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz,
                    hullBlock: "horizonshulls:sheet-iron", glassBlock: "game:glass-plain", extraSideGlass: leadedPane,
                    withPumpEngine: true, withPropEngine: false, withPlanes: false);
                yield return .2;
                bool cast3 = yard.CastOff(null, cap3, out var sub3);
                sub3?.RaiseAnchor();
                Run(1.0);

                // Submerge cleanly to 12 m depth (below plain-glass 22 m crush depth!)
                bool dryInsideOk = false, crewDryBreatheOk = false, hatchFloodOk = false;
                string diag3 = "";
                if (sub3 != null)
                {
                    sub3.SetHeldDepth(12.0);
                    sub3.Body.SetPose(new Vec3d(poolCx, topWaterY - 12, poolCz), new AtlasQuatD(0, 0, 0, 1));
                    // Neutralize ballast for 12 m depth
                    double needKg = Math.Max(0, sub3.Body.SubmergedBlocks * 1000.0 - sub3.Body.Mass);
                    sub3.AdjustBallast(needKg - sub3.BallastKg);
                    Run(3.0);

                    var cabin = sub3.Body.Cavities.FirstOrDefault(c => c.Sealed && !c.IsTank);
                    double waterClosed = cabin?.Water ?? 99;
                    dryInsideOk = sub3.Depth >= 10.0 && cabin != null && waterClosed < 0.01;

                    // Spawn a real breathing VS entity inside the dry cabin and run physics + EntityBehaviorBreathe.Check()
                    var cabinLocal = cabin != null ? new Vec3d(cabin.LocalCentre.X, cabin.Floor + 0.1, cabin.LocalCentre.Z) : new Vec3d(0.5, 1.1, 0.5);
                    var crewMember = SpawnBreathingCrew(sub3.Body, cabinLocal);
                    for (int i = 0; i < 6; i++) TickEntityBreathe(crewMember, sub3.Body, cabinLocal);
                    var breathe = crewMember.GetBehavior<EntityBehaviorBreathe>();
                    crewDryBreatheOk = !crewMember.Swimming && !crewMember.FeetInLiquid && breathe != null && breathe.HasAir;
                    diag3 = $"pane={leadedPane}, depth={sub3.Depth:0.0}m, closedWater={waterClosed:0.00}, swim={crewMember.Swimming}, feetWet={crewMember.FeetInLiquid}, hasAir={breathe?.HasAir}";

                    // Despawn entity before flooding test
                    crewMember.Die(EnumDespawnReason.Removed);
                    crew.Remove(crewMember);

                    // Now open the watertight hatch underwater via a real aboard player -> cabin must rapidly flood!
                    var hatchCell = sub3.Body.GetBlockPositions().FirstOrDefault(p => sub3.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:hatch-closed");
                    if (hatchCell != null)
                    {
                        var liveHatch = atlas.LivePos(sub3.Body.Id, hatchCell.X, hatchCell.Y, hatchCell.Z);
                        var hatchOp = Person("hatch-operator", 990549);
                        var hw = sub3.Body.LocalToWorld(new Vec3d(hatchCell.X + 0.5, hatchCell.Y - 1.0, hatchCell.Z + 0.5));
                        hatchOp.Body.ServerPos.SetPos(hw.X, hw.Y, hw.Z);
                        hatchOp.Body.Pos.SetPos(hw.X, hw.Y, hw.Z);
                        yard.UseHatchAboard(hatchOp.Player, liveHatch);
                        string afterCode = sub3.Body.GetBlockCode(hatchCell.X, hatchCell.Y, hatchCell.Z);
                        Run(4.0);
                        double floodedWater = sub3.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Water);
                        double dryLeft = sub3.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Volume - c.Water);
                        hatchFloodOk = afterCode == "horizonshulls:hatch-open" && (floodedWater > 2.0 || dryLeft < 1.0);
                        diag3 += $", hatchAfter={afterCode}, floodedWater={floodedWater:0.0}m3, dryLeft={dryLeft:0.0}m3";
                    }
                }

                Check("sealed glass + leaded-pane + closed-hatch submarine stays dry & breathable underwater and floods when hatch opens",
                    cast3 && dryInsideOk && crewDryBreatheOk && hatchFloodOk, $"{diag3}");

                Clear();

                // 3b. Negative regression check: open surface boat floating beside an elevated waterfall (3 b higher) and a dry-land boat beside water must NEVER falsely flood!
                {
                    int wfX = h.O.X + 42, wfZ = h.O.Z + 8, wfY = h.Surface;
                    int rockId = h.Id("game:rock-granite"), waterId = h.Id("game:water-still-7");
                    // Build a small 3x3 raised water tank (3 blocks higher than harbor surface) right next to a floating boat
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dy = 1; dy <= 4; dy++)
                            {
                                var p = new BlockPos(wfX + dx, wfY + dy, wfZ + dz, 0);
                                bool wall = Math.Abs(dx) == 1 || Math.Abs(dz) == 1 || dy == 1;
                                ba.SetBlock(wall ? rockId : 0, p);
                                ba.SetBlock(!wall && dy <= 4 ? waterId : 0, p, BlockLayersAccess.Fluid);
                            }
                    var boatNearFall = Launch(42, 1, 5, out _);
                    Run(4.0);
                    double nearFallWater = boatNearFall != null ? Inside(boatNearFall.Body) : 99;
                    // Also place a dry boat hull on solid stone right beside the harbor water
                    var dryHull = atlas.CreateBody("sub_dry_beside_water", new Vec3d(h.O.X - 4, h.Surface + 1.5, h.O.Z));
                    for (int dx = -2; dx <= 2; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            dryHull.SetBlock(dx, 0, dz, "horizonshulls:planking-oak");
                            if (Math.Abs(dx) == 2 || Math.Abs(dz) == 1) dryHull.SetBlock(dx, 1, dz, "horizonshulls:planking-oak");
                        }
                    Run(4.0);
                    double dryHullWater = Inside(dryHull);
                    Check("open surface boat near elevated waterfall and dry-docked boat beside water never falsely flood",
                        boatNearFall != null && nearFallWater < 0.01 && dryHullWater < 0.01,
                        $"nearWaterfallWater={nearFallWater:0.00}m3, dryBesideWater={dryHullWater:0.00}m3");
                    Clear();
                    // Clean up raised tank
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dy = 1; dy <= 4; dy++)
                            {
                                var p = new BlockPos(wfX + dx, wfY + dy, wfZ + dz, 0);
                                ba.SetBlock(0, p);
                                ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                            }
                }

                foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;
            }

            // ------------------------------------------------------------ Check 4: Cabin air (crew vs lit firepit inside cabin), suffocation, AlarmCause.Air & surface refill
            {
                var cap4 = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz,
                    hullBlock: "horizonshulls:sheet-iron", glassBlock: "game:glass-quartz",
                    withPumpEngine: true, withPropEngine: true, withPlanes: false, withAlarm: true);
                yield return .2;
                bool cast4 = yard.CastOff(null, cap4, out var sub4);
                sub4?.RaiseAnchor();
                Run(1.0);

                bool peopleDrainOk = false, fireFasterOk = false, suffocateAndAlarmOk = false, refillOk = false;
                string diag4 = "";
                if (sub4 != null)
                {
                    sub4.Body.IsAnchored = true; // anchored underwater: pump engine stays 100% idle in Phase A, and verifies anchored submerged air drain
                    sub4.Body.SetPose(new Vec3d(poolCx, topWaterY - 12, poolCz), new AtlasQuatD(0, 0, 0, 1));
                    double needKg = Math.Max(0, sub4.Body.SubmergedBlocks * 1000.0 - sub4.Body.Mass);
                    sub4.AdjustBallast(needKg - sub4.BallastKg);
                    Run(1.0);

                    var cabin = sub4.Body.Cavities.First(c => c.Sealed && !c.IsTank);
                    var cabinLocal = new Vec3d(cabin.LocalCentre.X, cabin.Floor + 0.1, cabin.LocalCentre.Z);
                    var diver = SpawnBreathingCrew(sub4.Body, cabinLocal);
                    var breathe = diver.GetBehavior<EntityBehaviorBreathe>();

                    // Phase A: crew only (no fire, engine off) for 30 s submerged
                    double air0 = sub4.CabinAir;
                    for (int i = 0; i < 30; i++)
                    {
                        sub4.Body.SetPose(new Vec3d(poolCx, topWaterY - 12, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        sub4.Body.LinearVelocity = new Vec3d();
                        TickEntityBreathe(diver, sub4.Body, cabinLocal);
                        Run(1.0);
                    }
                    double airAfterCrew = sub4.CabinAir;
                    double dropCrew = air0 - airAfterCrew;
                    peopleDrainOk = dropCrew > 0.03;

                    // Phase B: place a REAL lit firepit inside the sealed cabin -> must drain > 2.5x faster!
                    int fpx = (int)Math.Floor(cabin.LocalCentre.X) - 1, fpy = cabin.Floor, fpz = (int)Math.Floor(cabin.LocalCentre.Z) - 1;
                    string firepitCode = sapi.World.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Code.Path == "firepit-lit")?.Code.ToString()
                        ?? sapi.World.Blocks.First(b => b?.Code?.Domain == "game" && b.Code.Path.StartsWith("firepit-")).Code.ToString();
                    sub4.Body.SetBlock(fpx, fpy, fpz, firepitCode);
                    sub4.Work(0.05, sapi); // rebuilds cabinFireBlocks cache on BlocksVersion change
                    bool pitBurning = false;
                    if (atlas.LivePos(sub4.Body.Id, fpx, fpy, fpz) is { } fpLive && ba.GetBlockEntity(fpLive) is BlockEntityFirepit befp)
                    {
                        befp.fuelBurnTime = 400f;
                        befp.maxFuelBurnTime = 400f;
                        befp.furnaceTemperature = 700f;
                        pitBurning = befp.IsBurning;
                    }
                    for (int i = 0; i < 30; i++)
                    {
                        sub4.Body.SetPose(new Vec3d(poolCx, topWaterY - 12, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        sub4.Body.LinearVelocity = new Vec3d();
                        TickEntityBreathe(diver, sub4.Body, cabinLocal);
                        Run(1.0);
                    }
                    double airAfterFire = sub4.CabinAir;
                    double dropFire = airAfterCrew - airAfterFire;
                    fireFasterOk = pitBurning && dropFire > dropCrew * 2.5;

                    // Phase C: keep burning until CabinAir reaches 0 -> HasAir must become false & AlarmCause.Air Danger fires!
                    double tSec = 300.0;
                    for (int i = 0; i < 160 && sub4.CabinAir > 0.005; i++)
                    {
                        sub4.Body.SetPose(new Vec3d(poolCx, topWaterY - 12, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        sub4.Body.LinearVelocity = new Vec3d();
                        TickEntityBreathe(diver, sub4.Body, cabinLocal);
                        Run(1.0);
                        tSec += 1.0;
                    }
                    TickEntityBreathe(diver, sub4.Body, cabinLocal);
                    yard.StepAlarms(0.25, tSec + 1.0, emitSound: false);
                    double endAir = sub4.CabinAir;
                    bool suffocated = breathe != null && !breathe.HasAir;
                    bool airAlarm = sub4.Alarm.Cause == AlarmCause.Air && sub4.Alarm.Level == AlarmLevel.Danger;
                    suffocateAndAlarmOk = endAir <= 0.01 && suffocated && airAlarm;

                    // Phase D: extinguish fire & surface the submarine -> CabinAir refills to >= 0.95 and HasAir becomes true again!
                    sub4.Body.SetBlock(fpx, fpy, fpz, "game:air");
                    sub4.Body.IsAnchored = false;
                    sub4.SetHeldDepth(double.NaN);
                    sub4.AdjustBallast(-sub4.BallastKg);
                    for (int i = 0; i < 12; i++)
                    {
                        sub4.Body.SetPose(new Vec3d(poolCx, topWaterY - 0.5, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        sub4.Body.LinearVelocity = new Vec3d();
                        Run(1.0);
                    }
                    TickEntityBreathe(diver, sub4.Body, cabinLocal);
                    refillOk = sub4.CabinAir >= 0.95 && breathe != null && breathe.HasAir;

                    diag4 = $"dropCrew={dropCrew:0.000}, pitBurn={pitBurning}, dropFire={dropFire:0.000}, endAir={endAir:0.00}, suffoc={suffocated}, alarm={sub4.Alarm.Level}/{sub4.Alarm.Cause}, refillAir={sub4.CabinAir:0.00}, refillHasAir={breathe?.HasAir}";
                    diver.Die(EnumDespawnReason.Removed);
                    crew.Remove(diver);
                }

                Check("cabin air drains with crew, drains >2.5x faster with lit cabin firepit, triggers suffocation & AlarmCause.Air at 0, and refills on surface",
                    cast4 && peopleDrainOk && fireFasterOk && suffocateAndAlarmOk && refillOk, $"{diag4}");

                Clear();
                foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;
            }

            // ------------------------------------------------------------ Check 5: Material crush depth (creaking warning -> weakest-block breach vs deep iron/quartz survival)
            {
                // 5a. Pine + plain glass submarine (weakest block ~18-22 m)
                var capWeak = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz,
                    hullBlock: "horizonshulls:planking-pine", glassBlock: "game:glass-plain",
                    withPumpEngine: false, withPropEngine: false, withPlanes: false, withAlarm: true);
                yield return .2;
                bool castWeak = yard.CastOff(null, capWeak, out var weakSub);
                weakSub?.RaiseAnchor();
                Run(0.5);

                bool weakSafeOk = false, weakCreakOk = false, weakBreachOk = false;
                string diagWeak = "";
                if (weakSub != null)
                {
                    int blocksBefore = weakSub.Body.BlockCount;
                    // Hold at 10 m -> well under crush depth
                    for (int i = 0; i < 4; i++)
                    {
                        weakSub.Body.SetPose(new Vec3d(poolCx, topWaterY - 10, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        weakSub.Body.LinearVelocity = new Vec3d();
                        Run(1.0);
                    }
                    double crushLim = weakSub.CrushDepth;
                    double safeStrain = weakSub.HullStrain;
                    double safeWater = weakSub.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Water);
                    weakSafeOk = double.IsFinite(crushLim) && crushLim <= 23.0 && safeStrain < 0.75 && safeWater < 0.01 && weakSub.Body.BlockCount == blocksBefore;

                    // Hold so weakest exterior wall sits cleanly in the [0.75..0.92) Caution creak zone -> creaks & AlarmCause.Crush Caution, ZERO breach yet!
                    double creakDepth = crushLim * 0.85 + 1.0;
                    bool sawCreak = false;
                    AlarmLevel creakLevel = AlarmLevel.None;
                    AlarmCause creakCause = AlarmCause.None;
                    double tSec = 500.0;
                    for (int i = 0; i < 8; i++)
                    {
                        weakSub.Body.SetPose(new Vec3d(poolCx, topWaterY - creakDepth, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        weakSub.Body.LinearVelocity = new Vec3d();
                        Run(0.5, () => { if (weakSub.HullCreaking != null) sawCreak = true; });
                        tSec += 0.5;
                        yard.StepAlarms(0.5, tSec, emitSound: false);
                        if (weakSub.Alarm.Cause == AlarmCause.Crush && weakSub.Alarm.Level > creakLevel)
                        {
                            creakLevel = weakSub.Alarm.Level;
                            creakCause = weakSub.Alarm.Cause;
                        }
                    }
                    double creakWater = weakSub.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Water);
                    double dryBeforeBreach = weakSub.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Volume - c.Water);
                    weakCreakOk = sawCreak && creakCause == AlarmCause.Crush && creakLevel == AlarmLevel.Caution
                        && weakSub.Body.BlockCount == blocksBefore && creakWater < 0.01 && dryBeforeBreach >= 20.0;

                    // Drop past crush depth (~1.25 * crushLim) -> weakest exterior wall breaks & cabin loses its dry air to the sea!
                    double breachDepth = crushLim * 1.25 + 3.0;
                    for (int i = 0; i < 12; i++)
                    {
                        weakSub.Body.SetPose(new Vec3d(poolCx, topWaterY - breachDepth, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        weakSub.Body.LinearVelocity = new Vec3d();
                        Run(0.5);
                        yield return .05; // lets ShipYard.Blades() tick and apply Breached cell removal!
                    }
                    double breachWater = weakSub.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Water);
                    double dryAfterBreach = weakSub.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Volume - c.Water);
                    weakBreachOk = weakSub.Body.BlockCount < blocksBefore && (breachWater > 2.0 || dryAfterBreach < 1.0);
                    diagWeak = $"weakLim={crushLim:0.0}m, safeStrain={safeStrain:0.00}, creak=({sawCreak},{creakLevel}/{creakCause},w={creakWater:0.00}), breach=(blocks {blocksBefore}->{weakSub.Body.BlockCount}, dry {dryBeforeBreach:0.0}->{dryAfterBreach:0.0}m3, w={breachWater:0.0}m3)";
                }

                Clear();
                foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;

                // 5b. Strong iron + quartz-glass submarine (45 m limit) stays dry & intact at 32 m!
                var capStrong = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz,
                    hullBlock: "horizonshulls:sheet-iron", glassBlock: "game:glass-quartz",
                    withPumpEngine: false, withPropEngine: false, withPlanes: false, withAlarm: true);
                yield return .2;
                bool castStrong = yard.CastOff(null, capStrong, out var strongSub);
                strongSub?.RaiseAnchor();
                Run(0.5);

                bool strongSafeOk = false;
                string diagStrong = "";
                if (strongSub != null)
                {
                    int blocksBefore = strongSub.Body.BlockCount;
                    for (int i = 0; i < 10; i++)
                    {
                        strongSub.Body.SetPose(new Vec3d(poolCx, topWaterY - 32, poolCz), new AtlasQuatD(0, 0, 0, 1));
                        strongSub.Body.LinearVelocity = new Vec3d();
                        Run(0.5);
                        yield return .05;
                    }
                    double strongWater = strongSub.Body.Cavities.Where(c => !c.IsTank).Sum(c => c.Water);
                    strongSafeOk = strongSub.CrushDepth >= 44.0 && strongSub.HullStrain < 0.78
                        && strongSub.Body.BlockCount == blocksBefore && strongWater < 0.01;
                    diagStrong = $"strongLim={strongSub.CrushDepth:0.0}m, strain@32m={strongSub.HullStrain:0.00}, blocks={strongSub.Body.BlockCount}/{blocksBefore}, w={strongWater:0.00}";
                }

                // 5c. Double-walled (2-block-thick) pine cabin must STILL have finite crush depth (~25 m, never Infinity) and breach progressively!
                bool doubleWallOk = false;
                string diagDouble = "";
                {
                    var db = atlas.CreateBody("sub_double_pine", new Vec3d(poolCx, topWaterY - 34, poolCz));
                    db.IsAnchored = true;
                    // 7x6x7 solid pine block with 3x2x3 sealed inner cabin -> 2-block-thick pine walls on all 6 sides!
                    for (int x = -3; x <= 3; x++)
                        for (int y = 0; y <= 5; y++)
                            for (int z = -3; z <= 3; z++)
                                if (Math.Abs(x) >= 2 || Math.Abs(z) >= 2 || y <= 1 || y >= 4)
                                    db.SetBlock(x, y, z, "horizonshulls:planking-pine");
                    db.SetBlock(0, 2, 0, "horizonshulls:capstan");
                    db.SetBlock(1, 2, 0, "horizonshulls:helm-east");
                    db.SetTag(Ship.BowTag, "east");
                    var dSub = yard.Get(db.Id);
                    int b0 = db.BlockCount;
                    Run(0.3);
                    double dLim = dSub.CrushDepth;
                    for (int i = 0; i < 14; i++)
                    {
                        Run(0.5);
                        yield return .05;
                    }
                    doubleWallOk = double.IsFinite(dLim) && dLim >= 22.0 && dLim <= 28.0 && db.BlockCount < b0;
                    diagDouble = $"doublePineLim={dLim:0.0}m, blocks={b0}->{db.BlockCount}";
                }

                Check("crush depth respects material strength: pine/plain-glass creaks then breaches, double-walled pine fails finitely, and iron/quartz stays intact at 32 m",
                    castWeak && weakSafeOk && weakCreakOk && weakBreachOk && castStrong && strongSafeOk && doubleWallOk,
                    $"{diagWeak}; {diagStrong}; {diagDouble}");

                Clear();
            }

            // ------------------------------------------------------------ Check 6: Performance gate (20 active submerged submarines < 0.50 ms/tick)
            {
                var fleet = new List<Ship>(20);
                for (int i = 0; i < 20; i++)
                {
                    int col = i % 5, row = i / 5;
                    var b = atlas.CreateBody($"sub_perf_{i}", new Vec3d(poolCx - 20 + col * 10, topWaterY - 10 - row * 4, poolCz - 8 + row * 4));
                    b.IsAnchored = false;
                    // Compact 5x4x3 sealed submarine hull with ballasttank, pump, helm, capstan
                    for (int x = -2; x <= 2; x++)
                        for (int y = 0; y <= 3; y++)
                            for (int z = -1; z <= 1; z++)
                                if (x == -2 || x == 2 || y == 0 || y == 3 || z == -1 || z == 1)
                                    b.SetBlock(x, y, z, "horizonshulls:sheet-iron");
                    b.SetBlock(0, 3, 0, "horizonshulls:hatch-closed");
                    b.SetBlock(1, 1, 0, "horizonshulls:helm-east");
                    b.SetBlock(0, 1, 0, "horizonshulls:capstan");
                    b.SetBlock(-1, 1, 0, "horizonshulls:ballastpump-east");
                    b.SetBlock(-2, 1, 0, "horizonshulls:ballasttank");
                    b.SetTag(Ship.BowTag, "east");
                    fleet.Add(yard.Get(b.Id));
                }
                yield return .3;
                foreach (var s in fleet)
                {
                    s.SetHeldDepth(12.0);
                    s.Work(0.025, sapi);
                }
                var stepFn = typeof(Ship).GetMethod("SubmarineStep", BindingFlags.NonPublic | BindingFlags.Instance);
                var stepDel = (Action<Ship, double, IBlockAccessor>)Delegate.CreateDelegate(typeof(Action<Ship, double, IBlockAccessor>), stepFn);

                for (int w = 0; w < 60; w++)
                    foreach (var s in fleet) { s.Body.Wake(); stepDel(s, 0.025, ba); }
                yield return .1;

                var samples = new List<double>(80);
                for (int tick = 0; tick < 80; tick++)
                {
                    double t0 = Toil.Now;
                    for (int sub = 0; sub < 2; sub++)
                        foreach (var s in fleet)
                        {
                            s.Body.Wake();
                            stepDel(s, 0.025, ba);
                        }
                    samples.Add(Toil.Now - t0);
                }
                samples.Sort();
                double medMs = samples[samples.Count / 2];
                double p90Ms = samples[(int)(samples.Count * 0.90)];
                double trimMean = samples.Take(samples.Count - 4).Average();

                Check("20 active submerged submarines stay strictly < 0.50 ms/tick",
                    fleet.Count == 20 && fleet.All(s => s.CanDive) && trimMean < 0.50 && medMs < 0.50 && p90Ms < 0.50,
                    $"subs={fleet.Count}, trimMean={trimMean:0.000}ms/tick, med={medMs:0.000}ms/tick, p90={p90Ms:0.000}ms, max={samples[^1]:0.000}ms");
                Clear();
            }

            Blow(null);
            yield return .1;
        }

        // ------------------------------------------------------------ Server-restart persistence verification (subr / subrb)

        IEnumerable<double> BeforeSubmarineRestart()
        {
            Clear();
            Calm();
            yield return .2;
            var ba = sapi.World.BlockAccessor;

            int poolCx = h.O.X + 180;
            int poolCz = h.O.Z + 120;
            int floorY = h.Surface + 4;
            int topWaterY = floorY + SubPoolDepth;
            foreach (var w in BuildSubOcean(poolCx, poolCz, floorY)) yield return w;

            // 1. Ashore BallastTankEntity with 640 kg + closed & open hatches
            var pTank = new BlockPos(h.O.X + 6, h.Surface + 2, h.O.Z - 26, 0);
            var pHatchC = pTank.AddCopy(2, 0, 0);
            var pHatchO = pTank.AddCopy(4, 0, 0);
            ba.SetBlock(h.Id("horizonshulls:ballasttank"), pTank);
            if (ba.GetBlockEntity(pTank) is BallastTankEntity bte) bte.SetWaterKg(640.0);
            ba.SetBlock(h.Id("horizonshulls:hatch-closed"), pHatchC);
            ba.SetBlock(h.Id("horizonshulls:hatch-open"), pHatchO);

                // 2. Active submerged submarine with saved HeldDepth, tank NBT, tank-bay water, and depleted CabinAir
            var cap = BuildSubAshoreAt(poolCx, topWaterY - 2, poolCz, withPumpEngine: true, withPropEngine: true, withPlanes: false);
            yield return .2;
            bool cast = yard.CastOff(null, cap, out var sub);
            if (cast && sub != null)
            {
                sub.RaiseAnchor();
                sub.Body.SetPose(new Vec3d(poolCx, topWaterY - 12.5, poolCz), new AtlasQuatD(0, 0, 0, 1));
                Run(0.3); // populates SubmergedBlocks & WaterSurfaceY
                double neutralKg = Math.Clamp(sub.Body.SubmergedBlocks * 1000.0 - sub.Body.Mass, 8000.0, sub.BallastCapacity * 0.9);
                sub.AdjustBallast(neutralKg - sub.BallastKg);
                sub.SetHeldDepth(12.5);
                var cabin = sub.Body.Cavities.FirstOrDefault(c => c.Sealed && !c.IsTank);
                if (cabin != null) cabin.Air = 0.42;
                sub.FlushTankNbt(force: true);
                Run(2.2); // ensures Remember() writes holdDepth to body tag & FlushTankNbt persists!
                // Re-pin cabin Air right before stop so exact value 0.42 is saved cleanly
                if (cabin != null) cabin.Air = 0.42;
            }
            yield return .5;
            Check("submarine restart setup saved ashore tank/hatches and active submerged submarine",
                cast && sub != null && sub.CanDive && Math.Abs(sub.HeldDepth - 12.5) < 0.1 && sub.BallastKg > 5000,
                $"cast={cast}, hold={sub?.HeldDepth:0.0}, ballast={sub?.BallastKg:0}kg, air={sub?.CabinAir:0.00}");
        }

        IEnumerable<double> AfterSubmarineRestart()
        {
            yield return .5;
            var ba = sapi.World.BlockAccessor;
            int poolCx = h.O.X + 180;
            int poolCz = h.O.Z + 120;
            int floorY = h.Surface + 4;
            for (int cx = ((poolCx - 36) >> 5) - 1; cx <= ((poolCx + 36) >> 5) + 1; cx++)
                for (int cz = ((poolCz - 20) >> 5) - 1; cz <= ((poolCz + 20) >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            for (int wait = 0; wait < 50; wait++)
            {
                if (ba.GetChunk(poolCx >> 5, floorY >> 5, poolCz >> 5) != null && atlas.GetAllBodies().Count > 0) break;
                yield return .1;
            }
            yield return .4;

            var pTank = new BlockPos(h.O.X + 6, h.Surface + 2, h.O.Z - 26, 0);
            var pHatchC = pTank.AddCopy(2, 0, 0);
            var pHatchO = pTank.AddCopy(4, 0, 0);
            double ashoreTankKg = (ba.GetBlockEntity(pTank) as BallastTankEntity)?.WaterKg ?? -1;
            string hc = ba.GetBlock(pHatchC).Code?.Path ?? "";
            string ho = ba.GetBlock(pHatchO).Code?.Path ?? "";
            bool ashoreOk = Math.Abs(ashoreTankKg - 640.0) < 1.0 && hc == "hatch-closed" && ho == "hatch-open";

            var body = atlas.GetAllBodies().FirstOrDefault(b => b.GetBlockPositions().Any(p => b.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:ballasttank"));
            var sub = body != null ? yard.Get(body.Id) : null;
            if (sub != null) sub.Work(0.05, sapi);
            var cabin = body?.Cavities.FirstOrDefault(c => c.Sealed && !c.IsTank);
            var tankBays = body?.Cavities.Where(c => c.IsTank).ToList() ?? new List<IHullCavity>();
            double bayWater = tankBays.Sum(c => c.Water);
            bool hasHatchClosed = body != null && body.GetBlockPositions().Any(p => body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:hatch-closed");
            bool aboardOk = sub != null && sub.CanDive && Math.Abs(sub.HeldDepth - 12.5) < 0.6
                && sub.BallastKg > 5000 && tankBays.Count > 0 && bayWater > 3.0
                && cabin != null && Math.Abs(cabin.Air - 0.42) < 0.12 && hasHatchClosed;

            Check("submarine restart preserves ashore tank/hatches and aboard HeldDepth, ballast bays, tank NBT & cabin air",
                ashoreOk && aboardOk,
                $"ashore=(tank={ashoreTankKg:0}kg, {hc}, {ho}), aboard=(canDive={sub?.CanDive}, hold={sub?.HeldDepth:0.0}, ballast={sub?.BallastKg:0}kg, bays={tankBays.Count}/{bayWater:0.0}m3, air={cabin?.Air:0.00}, hatch={hasHatchClosed})");
            Clear();
        }
    }
}
