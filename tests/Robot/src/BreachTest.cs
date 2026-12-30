using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using HorizonsHulls.Overview;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// Builds a 2-compartment surface hull (bow hold + stern hold separated by a solid watertight amidships bulkhead)
        /// made of the given hull block code (e.g. pine planking, copper sheet, or steel sheet), optionally with a bilge pump,
        /// dedicated PumpsOnly steam engine, and alarm bell.
        /// </summary>
        Ship BuildCompartmentHull(int atX, int atZ, string hullCode, bool withPump = false, bool withEngine = false, bool withBell = false, int halfL = 6, int halfW = 2, int wallH = 2, bool withKeelBallast = true, bool withBulkhead = true)
        {
            var ba = sapi.World.BlockAccessor;
            int hull = h.Id(hullCode);
            var o = At(atX, atZ);
            // Clear water/air footprint cleanly
            for (int x = -halfL - 2; x <= halfL + 2; x++)
                for (int y = -1; y <= wallH + 4; y++)
                    for (int z = -halfW - 2; z <= halfW + 2; z++)
                        ba.SetBlock(0, o.AddCopy(x, y, z));

            for (int x = -halfL; x <= halfL; x++)
                for (int z = -halfW; z <= halfW; z++)
                {
                    bool edge = Math.Abs(x) == halfL || Math.Abs(z) == halfW;
                    bool bulkhead = withBulkhead && x == 0; // solid watertight divider splitting bow (+X) and stern (-X) holds
                    ba.SetBlock(hull, o.AddCopy(x, 0, z));
                    if (edge || bulkhead)
                        for (int y = 1; y <= wallH; y++)
                            ba.SetBlock(hull, o.AddCopy(x, y, z));
                }

            // Modest built stone-brick keel ballast (not landscape rock!) resting inside the hull so reef-test boats sit at realistic ~0.35 m sailing draught while keeping 100% pure hullCode exterior shell.
            if (withKeelBallast && halfL >= 4)
            {
                int brick = h.Id("game:stonebricks-granite");
                ba.SetBlock(brick, o.AddCopy(-1, 1, 0));
                ba.SetBlock(brick, o.AddCopy(1, 1, 0));
                ba.SetBlock(brick, o.AddCopy(-2, 1, 0));
                ba.SetBlock(brick, o.AddCopy(2, 1, 0));
            }

            var capPos = o.AddCopy(0, wallH + 1, 0);
            if (!withBulkhead) ba.SetBlock(hull, o.AddCopy(0, wallH, 0)); // deck bridge beam for capstan/helm when single open hold
            ba.SetBlock(h.Id("horizonshulls:capstan"), capPos);
            ba.SetBlock(h.Id("horizonshulls:helm-east"), o.AddCopy(-1, wallH + 1, 0));
            if (!withBulkhead) ba.SetBlock(hull, o.AddCopy(-1, wallH, 0));
            if (withPump)
            {
                ba.SetBlock(h.Id("horizonshulls:ballastpump-east"), o.AddCopy(0, wallH + 1, 1));
                if (withEngine)
                {
                    ba.SetBlock(h.Id("game:woodenaxle-we"), o.AddCopy(-1, wallH + 1, 1));
                    ba.SetBlock(h.Id("horizonshulls:engine-west"), o.AddCopy(-2, wallH + 1, 1));
                }
            }
            if (withBell)
                ba.SetBlock(h.Id("horizonshulls:alarmbell-east"), o.AddCopy(0, wallH + 1, -1));

            bool ok = yard.CastOff(null, capPos, out var s);
            if (!ok || s == null) return null;
            s.RaiseAnchor();
            return s;
        }

        /// <summary>Builds a solid underwater granite reef wall at X = reefX across Z = [z0..z1] from seabed to Surface+2.</summary>
        void BuildGraniteReef(int reefX, int z0, int z1, string blockCode = "game:rock-granite")
        {
            var ba = sapi.World.BlockAccessor;
            int id = h.Id(blockCode);
            for (int z = z0; z <= z1; z++)
                for (int y = -5; y <= 2; y++)
                    ba.SetBlock(id, new BlockPos(h.O.X + reefX, h.Surface + y, h.O.Z + z, 0));
        }

        void ClearReef(int reefX, int z0, int z1)
        {
            var ba = sapi.World.BlockAccessor;
            int water = h.Id("game:water-still-7");
            for (int z = z0; z <= z1; z++)
                for (int y = -5; y <= 2; y++)
                {
                    var p = new BlockPos(h.O.X + reefX, h.Surface + y, h.O.Z + z, 0);
                    ba.SetBlock(0, p);
                    if (y <= 0) ba.SetBlock(water, p, BlockLayersAccess.Fluid);
                }
        }

        /// <summary>Drives a floating hull smoothly eastward into a reef at exact velocity until contact/breach settles.</summary>
        void RamReef(Ship s, double speed, int steps = 80)
        {
            var b = s.Body;
            for (int i = 0; i < steps; i++)
            {
                if (s.ActiveLeakCount > 0) break;
                b.LinearVelocity = new Vec3d(speed, b.LinearVelocity.Y, 0);
                Run(0.05);
            }
            b.LinearVelocity = new Vec3d();
            b.AngularVelocity = new Vec3d();
        }

        /// <summary>
        /// #8 Verification: Tonnage displacement &amp; overloaded raft vs cargo hull, localized reef breaches &amp; watertight bulkheads,
        /// Copper/Steel sheathing toughness, dual-role hand &amp; axle bilge pumping, Hull Pitch Patch repair kit, AlarmCause.Flood,
        /// saltwater woodworm wear vs copper sheathing, and Layer-0 leak clamping/cap bounds.
        /// </summary>
        IEnumerable<double> BreachTests()
        {
            Clear(); Room(); Calm();
            yield return .3;
            var ba = sapi.World.BlockAccessor;

            // 1. Tonnage displacement & overloaded small raft/skiff vs larger cargo barge.
            {
                // Small 5x3 open skiff (wallH=1, 15 m^2 waterplane) vs 13x7 cargo barge (wallH=2, 91 m^2 waterplane).
                var skiff = BuildCompartmentHull(26, -12, "horizonshulls:planking-oak", halfL: 2, halfW: 1, wallH: 1, withKeelBallast: false);
                var barge = BuildCompartmentHull(26, 8, "horizonshulls:planking-oak", halfL: 6, halfW: 3, wallH: 2, withKeelBallast: false);
                yield return .3;
                Run(4.0);
                double skiffEmptyMass = skiff.Body.Mass;
                double skiffFreeboard0 = (skiff.Body.Position.Y - skiff.Keel + 2.0) - skiff.Body.WaterSurfaceY;
                double bargeFreeboard0 = (barge.Body.Position.Y - barge.Keel + 3.0) - barge.Body.WaterSurfaceY;
                var skiffBal0 = new Balance(skiff.Body, skiff.Bow, new HorizonsHulls.Overview.Tackle(), flying: false);
                var bargeBal0 = new Balance(barge.Body, barge.Bow, new HorizonsHulls.Overview.Tackle(), flying: false);

                // Phase A: Load identical 8 full iron-ingot chests (~7.05 t) onto BOTH skiff and barge -> verify predictable Archimedes draught sinkage (>2.5x sharper on skiff).
                int chestId = h.Id("game:chest-east");
                void LoadHeavyChests(Ship ship, (int X, int Y, int Z)[] spots)
                {
                    var b = ship.Body;
                    foreach (var (lx, ly, lz) in spots)
                    {
                        var live = atlas.LivePos(b.Id, lx, ly, lz);
                        if (live == null) continue;
                        ba.SetBlock(chestId, live);
                        var inv = Hold(ba, live);
                        if (inv == null) continue;
                        for (int slot = 0; slot < Math.Min(16, inv.Count); slot++)
                        {
                            inv[slot].Itemstack = Stack("game:ingot-iron", 16);
                            inv[slot].MarkDirty();
                        }
                    }
                }
                var skiffCap = skiff.Body.GetBlockPositions().First(p => skiff.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                var bargeCap = barge.Body.GetBlockPositions().First(p => barge.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                LoadHeavyChests(skiff, new[]
                {
                    (skiffCap.X - 1, skiffCap.Y - 1, skiffCap.Z), (skiffCap.X + 1, skiffCap.Y - 1, skiffCap.Z),
                    (skiffCap.X - 2, skiffCap.Y, skiffCap.Z - 1), (skiffCap.X - 2, skiffCap.Y, skiffCap.Z), (skiffCap.X - 2, skiffCap.Y, skiffCap.Z + 1),
                    (skiffCap.X + 2, skiffCap.Y, skiffCap.Z - 1), (skiffCap.X + 2, skiffCap.Y, skiffCap.Z), (skiffCap.X + 2, skiffCap.Y, skiffCap.Z + 1)
                });
                LoadHeavyChests(barge, new[]
                {
                    (bargeCap.X - 2, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X - 2, bargeCap.Y - 2, bargeCap.Z + 1),
                    (bargeCap.X - 4, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X - 4, bargeCap.Y - 2, bargeCap.Z + 1),
                    (bargeCap.X + 2, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X + 2, bargeCap.Y - 2, bargeCap.Z + 1),
                    (bargeCap.X + 4, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X + 4, bargeCap.Y - 2, bargeCap.Z + 1)
                });
                yield return .15;
                Run(6.0);

                double skiffFbMid = (skiff.Body.Position.Y - skiff.Keel + 2.0) - skiff.Body.WaterSurfaceY;
                double bargeFbMid = (barge.Body.Position.Y - barge.Keel + 3.0) - barge.Body.WaterSurfaceY;
                double skiffDropMid = skiffFreeboard0 - skiffFbMid;
                double bargeDropMid = bargeFreeboard0 - bargeFbMid;

                // Phase B: Push BOTH vessels to ~30 t total payload (+9 heavy stone-brick blocks = +23.4 t) -> small skiff swamps/founders while large cargo barge stays afloat & dry!
                void AddStoneBlocks(Ship ship, (int X, int Y, int Z)[] spots)
                {
                    foreach (var (lx, ly, lz) in spots)
                        ship.Body.SetBlock(lx, ly, lz, "game:stonebricks-granite");
                }
                AddStoneBlocks(skiff, new[]
                {
                    (skiffCap.X - 1, skiffCap.Y, skiffCap.Z - 1), (skiffCap.X - 1, skiffCap.Y, skiffCap.Z + 1), (skiffCap.X, skiffCap.Y, skiffCap.Z - 1),
                    (skiffCap.X, skiffCap.Y, skiffCap.Z + 1), (skiffCap.X + 1, skiffCap.Y, skiffCap.Z - 1), (skiffCap.X + 1, skiffCap.Y, skiffCap.Z + 1),
                    (skiffCap.X - 1, skiffCap.Y + 1, skiffCap.Z), (skiffCap.X, skiffCap.Y + 1, skiffCap.Z), (skiffCap.X + 1, skiffCap.Y + 1, skiffCap.Z)
                });
                AddStoneBlocks(barge, new[]
                {
                    (bargeCap.X - 3, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X - 3, bargeCap.Y - 2, bargeCap.Z), (bargeCap.X - 3, bargeCap.Y - 2, bargeCap.Z + 1),
                    (bargeCap.X - 1, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X - 1, bargeCap.Y - 2, bargeCap.Z), (bargeCap.X - 1, bargeCap.Y - 2, bargeCap.Z + 1),
                    (bargeCap.X + 1, bargeCap.Y - 2, bargeCap.Z - 1), (bargeCap.X + 1, bargeCap.Y - 2, bargeCap.Z), (bargeCap.X + 1, bargeCap.Y - 2, bargeCap.Z + 1)
                });
                Run(8.0);

                double skiffFreeboard1 = (skiff.Body.Position.Y - skiff.Keel + 2.0) - skiff.Body.WaterSurfaceY;
                double bargeFreeboard1 = (barge.Body.Position.Y - barge.Keel + 3.0) - barge.Body.WaterSurfaceY;
                double skiffFlood = skiff.BilgeWater;
                double bargeFlood = barge.BilgeWater;
                bool skiffSwamped = skiffFreeboard1 < 0.25 || skiffFlood > 0.3;
                bool bargeStayedDry = bargeFreeboard1 > 1.2 && bargeFlood < 0.05;
                Check("tonnage displacement sinks freeboard predictably: overloaded small skiff swamps while cargo barge stays dry",
                    skiffBal0.WaterRoom < bargeBal0.WaterRoom && skiffDropMid > bargeDropMid * 2.5 && skiffSwamped && bargeStayedDry,
                    $"skiff(room={skiffBal0.WaterRoom:0}kg, midDrop={skiffDropMid:0.00} vs {bargeDropMid:0.00}, endFb={skiffFreeboard1:0.00}, flood={skiffFlood:0.00}m3) vs barge(room={bargeBal0.WaterRoom:0}kg, endFb={bargeFreeboard1:0.00}, flood={bargeFlood:0.00}m3)");
                Clear();
                yield return .1;
            }

            // 2. Reef breach localization & watertight bulkhead isolation + gentle contact & sandbar negative checks.
            BuildGraniteReef(44, -18, 2, "game:rock-granite"); // Granite reef in Z = [-18..2]
            BuildGraniteReef(44, 6, 18, "game:sand-granite");  // Separate sandbar lane in Z = [6..18] (no granite overlap!)
            yield return .15;
            {
                // 2a. Negative: gentle 1.2 b/s stone reef bump and 4.5 b/s soft sandbar grounding open 0 leaks.
                var gentle = BuildCompartmentHull(30, -8, "horizonshulls:planking-pine");
                Run(2.5);
                RamReef(gentle, 1.2, steps: 90);
                Run(2.0);
                int gentleLeaks = gentle.ActiveLeakCount;
                Clear();
                yield return .1;

                var sandBoat = BuildCompartmentHull(30, 12, "horizonshulls:planking-pine");
                Run(2.5);
                RamReef(sandBoat, 4.5, steps: 80);
                Run(2.0);
                int sandLeaks = sandBoat.ActiveLeakCount;
                Clear();
                yield return .1;

                // 2b. Positive: hard 4.2 b/s granite reef strike breaches bow compartment ONLY while watertight stern stays 100% dry & ship is NOT deleted!
                var boat = BuildCompartmentHull(30, -8, "horizonshulls:planking-pine");
                Run(2.5);
                RamReef(boat, 4.2, steps: 80);
                Run(5.0);
                bool alive = atlas.GetBody(boat.Body.Id) != null;
                var bowCav = boat.Body.Cavities.FirstOrDefault(c => !c.IsTank && c.LocalCentre.X > 0.5);
                var sternCav = boat.Body.Cavities.FirstOrDefault(c => !c.IsTank && c.LocalCentre.X < -0.5);
                bool bowBreached = bowCav != null && bowCav.LeakArea > 0.01 && bowCav.Water > 0.25;
                bool sternDry = sternCav != null && sternCav.LeakArea == 0 && sternCav.Water < 0.01;
                Check("reef strike localizes breach to struck bow compartment (not deleting ship) while bulkhead keeps stern dry; gentle & sandbar hits stay intact",
                    gentleLeaks == 0 && sandLeaks == 0 && alive && bowBreached && sternDry,
                    $"gentleLeaks={gentleLeaks}, sandLeaks={sandLeaks}, alive={alive}, bow=(area={bowCav?.LeakArea:0.000}, water={bowCav?.Water:0.00}m3), stern=(area={sternCav?.LeakArea:0.000}, water={sternCav?.Water:0.00}m3)");
                Clear();
                yield return .1;
            }

            // 3. Copper & Steel sheathing resistance vs softwood pine at calibrated impact speeds.
            {
                var copper = BuildCompartmentHull(30, -8, "horizonshulls:sheet-copper");
                Run(2.5);
                RamReef(copper, 3.6, steps: 80); // Above pine's ~2.6 b/s, below copper's ~4.2 b/s -> survives intact!
                Run(1.5);
                int copperAt36 = copper.ActiveLeakCount;
                // Reset back and slam copper at 5.8 b/s -> breaches cleanly!
                Place(copper.Body, new Vec3d(h.O.X + 34.0, copper.Body.Position.Y, h.O.Z - 8.0));
                Run(0.5);
                RamReef(copper, 5.8, steps: 60);
                Run(1.5);
                int copperAt58 = copper.ActiveLeakCount;
                Clear();
                yield return .1;

                var steel = BuildCompartmentHull(30, -8, "horizonshulls:sheet-steel");
                Run(2.5);
                RamReef(steel, 5.5, steps: 60); // Above copper & iron, below steel's ~6.5 b/s -> survives intact!
                Run(1.5);
                int steelAt55 = steel.ActiveLeakCount;
                Check("copper & steel sheathing raise reef breach threshold cleanly over pine planking",
                    copperAt36 == 0 && copperAt58 > 0 && steelAt55 == 0,
                    $"copper@3.6={copperAt36}, copper@5.8={copperAt58}, steel@5.5={steelAt55}");
                Clear();
                yield return .1;
            }

            // 4. Dual-role Bilge Pump (hand + powered axle, ZERO ballast tanks) + Pitch Patch sealing + AlarmCause.Flood + negative intact patch check.
            {
                var boat = BuildCompartmentHull(30, -8, "horizonshulls:planking-pine", withPump: true, withEngine: false, withBell: true);
                Run(2.5);
                RamReef(boat, 4.5, steps: 80);
                Run(10.0);
                // Pull off the reef so we can observe clean pumping & patching
                Place(boat.Body, new Vec3d(h.O.X + 24.0, boat.Body.Position.Y, h.O.Z - 8.0));
                Run(1.0);
                double nowSec = sapi.World.ElapsedMilliseconds / 1000.0;
                yard.StepAlarms(0.15, nowSec, emitSound: false);
                var breachAlarmLevel = boat.Alarm.Level;
                var breachAlarmCause = boat.Alarm.Cause;

                // Verify Danger/Flood escalation when a compartment reaches >= 45% flooded, then restore exact breach floodwater before hand-pump test.
                var floodedBow = boat.Body.Cavities.First(c => !c.IsTank && c.LeakArea > 0);
                double savedBowWater = floodedBow.Water;
                floodedBow.Water = floodedBow.Volume * 0.55;
                yard.StepAlarms(0.15, nowSec + 0.5, emitSound: false);
                bool dangerEscalated = boat.Alarm.Level == AlarmLevel.Danger && boat.Alarm.Cause == AlarmCause.Flood;
                floodedBow.Water = savedBowWater;

                // Hand-pump bilge with ZERO ballast tanks!
                bool hasNoBallast = !boat.HasBallast && boat.HasPump;
                double bilgeBeforeHand = boat.BilgeWater;
                double handMoved = boat.HandPump(floodIn: false);
                double bilgeAfterHand = boat.BilgeWater;

                // Test survival patch sealing via UsePitchPatchAboard with a dummy inventory slot (stack size 3 -> 2 on breach, 2 -> 2 on intact).
                var dummySlot = new DummyInventory(sapi, 1)[0];
                var patchItem = sapi.World.GetItem(new AssetLocation("horizonshulls:pitchpatch"));
                dummySlot.Itemstack = new ItemStack(patchItem, 3);
                var capCell = boat.Body.GetBlockPositions().First(p => boat.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                bool patchedOk = boat.TryPatchHull(capCell, out int leaksLeft, out bool wearOnly);
                if (patchedOk) dummySlot.TakeOut(1);
                int stackAfterPatch = dummySlot.StackSize;
                // Negative check: patching again on intact clean hull returns false and does NOT consume patch!
                bool intactRefused = !boat.TryPatchHull(capCell, out _, out _);

                // Drain remaining bilge by hand cranks and confirm inflow stays at 0.00!
                for (int k = 0; k < 20 && boat.BilgeWater > 0.01; k++) boat.HandPump(floodIn: false);
                Run(6.0);
                double bilgeFinal = boat.BilgeWater;
                yard.StepAlarms(0.15, nowSec + 10.0, emitSound: false);
                var finalAlarmCause = boat.Alarm.Cause;

                // Also verify axle-powered auto-bilge pumping on a PumpsOnly surface boat!
                Clear();
                yield return .1;
                var steamBoat = BuildCompartmentHull(24, -8, "horizonshulls:planking-pine", withPump: true, withEngine: true, withBell: false);
                Run(2.5);
                var cav = steamBoat.Body.Cavities.First(c => !c.IsTank);
                cav.Water = Math.Min(cav.Volume * 0.6, 5.0);
                double bilgeStartAxle = steamBoat.BilgeWater;
                Run(8.0);
                double bilgeEndAxle = steamBoat.BilgeWater;

                Check("bilge pump (hand & axle, 0 ballast tanks), pitch patch sealing, intact refusal, and AlarmCause.Flood all work end-to-end",
                    hasNoBallast && breachAlarmCause == AlarmCause.Flood && breachAlarmLevel >= AlarmLevel.Caution && dangerEscalated
                    && bilgeBeforeHand > 0.4 && handMoved < -400 && bilgeAfterHand < bilgeBeforeHand - 0.4
                    && patchItem != null && patchedOk && !wearOnly && leaksLeft == 0 && stackAfterPatch == 2 && intactRefused
                    && boat.TotalLeakArea == 0 && bilgeFinal < 0.05 && finalAlarmCause != AlarmCause.Flood
                    && bilgeStartAxle > 2.0 && bilgeEndAxle < 0.1,
                    $"noBal={hasNoBallast}, alarm={breachAlarmLevel}/{breachAlarmCause}(danger={dangerEscalated})->{finalAlarmCause}, hand={bilgeBeforeHand:0.00}->{bilgeAfterHand:0.00}m3 ({handMoved:0}kg), patch=(ok={patchedOk}, left={leaksLeft}, stack={stackAfterPatch}, intactRef={intactRefused}), finalBilge={bilgeFinal:0.00}m3, axle={bilgeStartAxle:0.00}->{bilgeEndAxle:0.00}m3");
                Clear();
                yield return .1;
            }

            // 4b. Laying her up is no repair: wear and holes are there again when she is cast off, wherever she was turned to, until the plank is broken and put in anew. Turned round and with two capstans, whichever is used.
            {
                var old = BuildCompartmentHull(24, -10, "horizonshulls:planking-pine"); Run(1.5); old.AdvanceMarineWear(10800.0);
                var plank = old.Body.GetBlockPositions().First(p => old.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:planking-pine" && old.Body.Cavities.Any(c => !c.IsTank && c.Borders(p.X, p.Y, p.Z) && c.Floor - 1 == p.Y));
                var hole = new Vec3d(plank.X + .5, plank.Y + .05, plank.Z + .5); old.Body.Cavities.First(c => !c.IsTank && c.Borders(plank.X, plank.Y, plank.Z)).AddLeak(hole, .031);
                double wear0 = old.HullWear, area0 = old.TotalLeakArea; var where = old.Body.LocalToWorld(hole); Run(2);
                BlockPos Winch(Vec3d near) { BlockPos best = null; ba.WalkBlocks(near.AsBlockPos.AddCopy(-12, -4, -12), near.AsBlockPos.AddCopy(12, 6, 12), (b, x, y, z) => { if (b.Code?.Path == "capstan") best = new BlockPos(x, y, z, 0); }); return best; }
                bool laid = yard.LayUp(null, old); yield return .1; var winch = Winch(where); bool again = winch != null && yard.CastOff(null, winch, out old); yield return .1; Run(1.5);
                double wear1 = again ? old.HullWear : -1, area1 = again ? old.TotalLeakArea : -1; double moved = again && old.Body.Cavities.SelectMany(c => c.Leaks).Any() ? old.Body.LocalToWorld(old.Body.Cavities.SelectMany(c => c.Leaks).First().LocalPos).DistanceTo(where) : 99;
                Check("laid up and cast off again she still has her wear and her hole", laid && again && Math.Abs(wear1 - wear0) < .01 && wear0 > .4 && Math.Abs(area1 - area0) < 1e-4 && area0 > .03 && moved < 3, $"wear {wear0:0.00} then {wear1:0.00}, holes {area0:0.000} then {area1:0.000} m2, {moved:0.0} blocks from where it was");
                laid = again && yard.LayUp(null, old); yield return .1; winch = Winch(where);
                if (laid && winch != null && ba.GetBlockEntity(winch) is CapstanEntity keeps)
                {
                    var holes = Holes(keeps); int before = holes.Count;
                    if (before > 0) foreach (var side in new[] { BlockFacing.UP, BlockFacing.NORTH, BlockFacing.SOUTH, BlockFacing.EAST, BlockFacing.WEST, BlockFacing.DOWN }) BlockBroken(new Vec3d(winch.X + holes[0].X, winch.Y + holes[0].Y, winch.Z + holes[0].Z).AsBlockPos.AddCopy(side));
                    Check("breaking the blocks around the plank does not mend it", before == 1 && Holes(keeps).Count == 1, $"{before} holes, then {Holes(keeps).Count}");
                    if (holes.Count > 0) BlockBroken(new Vec3d(winch.X + holes[0].X, winch.Y + holes[0].Y, winch.Z + holes[0].Z).AsBlockPos);
                    again = yard.CastOff(null, winch, out old); yield return .1; Run(1.5);
                    Check("a plank broken and put in anew has no hole any more, the wear stays", again && old.TotalLeakArea == 0 && Math.Abs(old.HullWear - wear0) < .01, $"holes {old?.TotalLeakArea:0.000} m2, wear {old?.HullWear:0.00}");
                }
                else Check("a plank broken and put in anew has no hole any more, the wear stays", false, $"the capstan kept nothing");

                // Two capstans: cast off with one, laid up a quarter turn round, cast off with the other, and back.
                List<BlockPos> Winches(Vec3d near) { var all = new List<BlockPos>(); ba.WalkBlocks(near.AsBlockPos.AddCopy(-14, -4, -14), near.AsBlockPos.AddCopy(14, 7, 14), (b, x, y, z) => { if (b.Code?.Path == "capstan") all.Add(new BlockPos(x, y, z, 0)); }); return all.OrderBy(p => p.Y).ToList(); }
                Clear(); yield return .1; var two = BuildCompartmentHull(24, -10, "horizonshulls:planking-pine"); Run(1.5);
                var first = two.Body.GetBlockPositions().First(p => two.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan"); two.Body.SetBlock(first.X, first.Y + 1, first.Z, "horizonshulls:capstan"); Run(.5);
                var strake = two.Body.GetBlockPositions().Where(p => two.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:planking-pine" && two.Body.Cavities.Any(c => !c.IsTank && c.Borders(p.X, p.Y, p.Z) && c.Floor - 1 == p.Y)).OrderByDescending(p => (p.X - first.X) * 3 + p.Z - first.Z).First();
                var gash = new Vec3d(strake.X + .5, strake.Y + .05, strake.Z + .5); two.Body.Cavities.First(c => !c.IsTank && c.Borders(strake.X, strake.Y, strake.Z)).AddLeak(gash, .031); double most = 0; string story = "";
                for (int round = 0; round < 3 && two != null; round++)
                {
                    var was = two.Body.Cavities.SelectMany(c => c.Leaks).ToList(); if (was.Count != 1) { story += $" {was.Count} holes before round {round + 1}"; most = 99; break; }
                    two.Body.SetPose(two.Body.Position, new AtlasQuatD(0, Math.Sin(Math.PI / 4), 0, Math.Cos(Math.PI / 4))); Run(.2); var here = two.Body.LocalToWorld(was[0].LocalPos);
                    if (!yard.LayUp(null, two)) { story += " not laid up"; most = 99; break; } yield return .1;
                    var both = Winches(here); if (both.Count != 2 || !yard.CastOff(null, both[round % 2], out two)) { story += $" {both.Count} capstans, not cast off"; most = 99; break; } yield return .1; Run(.2);
                    var now = two.Body.Cavities.SelectMany(c => c.Leaks).ToList(); double off = now.Count == 1 ? two.Body.LocalToWorld(now[0].LocalPos).DistanceTo(here) : 99; most = Math.Max(most, off); story += $" {off:0.0}";
                }
                Check("with two capstans, and turned round, the one hole stays in its plank", most < 1.2, $"blocks from where it was, round by round:{story}");
                Clear(); yield return .1;
                void BlockBroken(BlockPos at)
                {
                    // Tells every mod what the game tells them when a player has broken a block.
                    const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; bool told = false;
                    foreach (var f in sapi.World.GetType().GetFields(all))
                        if (!told && f.FieldType.Name.EndsWith("ServerEventManager") && f.GetValue(sapi.World) is { } events && events.GetType().GetMethod("TriggerDidBreakBlock", all) is { } tell) { tell.Invoke(events, new object[] { null, 0, new BlockSelection { Position = at } }); told = true; }
                    if (!told) Log($"no way found to tell of a broken block");
                }
                static List<Vec3d> Holes(CapstanEntity c) { var t = new Vintagestory.API.Datastructures.TreeAttribute(); c.ToTreeAttributes(t); return (t.GetString("holes") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(q => q.Split(',').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(n => new Vec3d(n[0], n[1], n[2])).ToList(); }
            }

            // 5. Saltwater woodworm wear vs copper sheathing immunity + patch wear reset.
            {
                var pine = BuildCompartmentHull(24, -10, "horizonshulls:planking-pine");
                var cop = BuildCompartmentHull(24, 6, "horizonshulls:sheet-copper");
                Run(1.5);
                pine.AdvanceMarineWear(10800.0); // 3 hours of active sailing
                cop.AdvanceMarineWear(10800.0);
                double pineWear = pine.HullWear;
                double copWear = cop.HullWear;
                double pineShare = pine.UnsheathedShare;
                double copShare = cop.UnsheathedShare;
                var capCell = pine.Body.GetBlockPositions().First(p => pine.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                bool wearPatched = pine.TryPatchHull(capCell, out _, out bool wearOnly);
                double pineAfterPatch = pine.HullWear;
                Check("unsheathed pine accumulates saltwater wear while copper sheathing stays immune, and pitch patch restores hull soundness",
                    pineShare > 0.9 && copShare < 0.05 && pineWear > 0.45 && copWear == 0.0 && wearPatched && wearOnly && pineAfterPatch < 0.05,
                    $"pine(share={pineShare:0.00}, wear={pineWear:0.00}->{pineAfterPatch:0.00}, wearOnly={wearOnly}), copper(share={copShare:0.00}, wear={copWear:0.00})");

                // 6. Layer-0 dynamic leak negative & bounds check (NaN/negative/null rejection, clamp to 0.25 m^2, cap at 16 leaks).
                var testCav = pine.Body.Cavities.First(c => !c.IsTank);
                testCav.ClearLeaks();
                bool rejNull = !testCav.AddLeak(null, 0.05);
                bool rejNan = !testCav.AddLeak(new Vec3d(double.NaN, 1, 0), 0.05) && !testCav.AddLeak(new Vec3d(1, 1, 0), double.NaN);
                bool rejNeg = !testCav.AddLeak(new Vec3d(1, 1, 0), -0.1) && !testCav.AddLeak(new Vec3d(1, 1, 0), 0);
                bool clampOk = testCav.AddLeak(new Vec3d(1, 1, 0), 5.0) && Math.Abs(testCav.LeakArea - 0.25) < 1e-6;
                testCav.ClearLeaks();
                int added = 0;
                for (int i = 0; i < 24; i++)
                    if (testCav.AddLeak(new Vec3d(i * 1.0, 1.0, 0), 0.02)) added++;
                bool capOk = added == 16 && testCav.Leaks.Count == 16;
                testCav.ClearLeaks();
                Check("Layer-0 dynamic leak API rejects invalid inputs, clamps max area to 0.25 m^2, and caps leaks at 16 per cavity",
                    rejNull && rejNan && rejNeg && clampOk && capOk,
                    $"rejNull={rejNull}, rejNan={rejNan}, rejNeg={rejNeg}, clampOk={clampOk}, capAdded={added}/16");
                Clear();
                yield return .1;
            }

            // 7. No 20 Hz SetTag / AtlasCellsPacket broadcast storm while sailing unsheathed wood, and strict no-op SetTag deduplication.
            {
                var boat = BuildCompartmentHull(20, -8, "horizonshulls:planking-pine");
                Run(2.5); // settle past Ship.Remember()'s 2.0 s initial state-tag write
                var rawBody = (AtlasCore.Physics.SubGridBody)boat.Body;
                long vStart = rawBody.Version;
                double wearStart = boat.HullWear;
                // Sail steadily at 2.2 b/s for 1.5 s (60 physics substeps, advancing wear by ~0.00007 < 0.01 flush threshold).
                for (int i = 0; i < 30; i++)
                {
                    boat.Body.LinearVelocity = new Vec3d(2.2, boat.Body.LinearVelocity.Y, 0);
                    Run(0.05);
                }
                long vAfterSail = rawBody.Version;
                double wearAfterSail = boat.HullWear;
                boat.Body.SetTag("brch.noop", "v1");
                long vSet1 = rawBody.Version;
                boat.Body.SetTag("brch.noop", "v1");
                long vSet2 = rawBody.Version;
                boat.Body.SetTag("brch.noop", null);
                long vClear1 = rawBody.Version;
                boat.Body.SetTag("brch.noop", null);
                long vClear2 = rawBody.Version;
                Check("sailing unsheathed wood does not spam SetTag/Version ticks, and identical SetTag calls are strict no-ops",
                    wearAfterSail > wearStart && vAfterSail == vStart
                    && vSet1 == vStart + 1 && vSet2 == vSet1 && vClear1 == vSet1 + 1 && vClear2 == vClear1,
                    $"wear={wearStart:0.00000}->{wearAfterSail:0.00000}, ver={vStart}->{vAfterSail}, noopSet={vSet1}/{vSet2}, noopClear={vClear1}/{vClear2}");
                Clear();
                yield return .1;
            }

            // 8. Bulkhead split of a >=13-block breached hold preserves floodwater and re-homes the breach to ONLY the bow half (no wipe, no duplication).
            {
                var big = BuildCompartmentHull(28, -8, "horizonshulls:planking-pine", halfL: 7, halfW: 2, wallH: 2, withKeelBallast: true, withBulkhead: false);
                Run(2.5);
                RamReef(big, 4.4, steps: 90);
                Run(6.0);
                Place(big.Body, new Vec3d(h.O.X + 20.0, big.Body.Position.Y, h.O.Z - 8.0));
                big.Body.LinearVelocity = new Vec3d();
                big.Body.AngularVelocity = new Vec3d();
                Run(0.5);
                int cavBefore = big.Body.Cavities.Count(c => !c.IsTank);
                int leaksBefore = big.ActiveLeakCount;
                double waterBefore = big.BilgeWater;
                var cap = big.Body.GetBlockPositions().First(p => big.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                // Insert a solid watertight amidships bulkhead splitting the 13-block hold at x = cap.X.
                for (int y = cap.Y - 2; y <= cap.Y - 1; y++)
                    for (int z = cap.Z - 1; z <= cap.Z + 1; z++)
                        big.Body.SetBlock(cap.X, y, z, "horizonshulls:planking-pine");
                Run(0.3);
                var bowCav = big.Body.Cavities.FirstOrDefault(c => !c.IsTank && c.LocalCentre.X > cap.X + 0.5);
                var sternCav = big.Body.Cavities.FirstOrDefault(c => !c.IsTank && c.LocalCentre.X < cap.X - 0.5);
                double waterAfter = (bowCav?.Water ?? 0) + (sternCav?.Water ?? 0);
                Check("splitting a 13-block breached hold with a bulkhead re-homes the breach strictly to the bow half and preserves floodwater",
                    cavBefore == 1 && leaksBefore == 1 && waterBefore > 0.35
                    && bowCav != null && sternCav != null
                    && bowCav.Leaks.Count == 1 && sternCav.Leaks.Count == 0
                    && waterAfter >= waterBefore * 0.85,
                    $"before=(cavs={cavBefore}, leaks={leaksBefore}, water={waterBefore:0.00}m3), after=(bowLeaks={bowCav?.Leaks.Count}, sternLeaks={sternCav?.Leaks.Count}, water={waterAfter:0.00}m3)");
                Clear();
                yield return .1;
            }

            // 9. Tapered steel-sheathed bow non-bypass (port & starboard) + interior metal/ironwood non-spoofing.
            {
                ClearReef(44, -18, 18);
                // 9a. Build a tapered pine hull whose outer bow tip (x=+6, z=-1..+1) and outer shoulder strakes (x=+5, z=±2) are steel-sheathed over inner pine backing (x=+5, z=±1).
                Ship BuildTaperedBow(bool steelOuter)
                {
                    int pine = h.Id("horizonshulls:planking-pine");
                    int outer = h.Id(steelOuter ? "horizonshulls:sheet-steel" : "horizonshulls:planking-pine");
                    var o = At(30, -8);
                    for (int x = -8; x <= 8; x++)
                        for (int y = -1; y <= 6; y++)
                            for (int z = -4; z <= 4; z++)
                                ba.SetBlock(0, o.AddCopy(x, y, z));
                    for (int x = -6; x <= 5; x++)
                        for (int z = -2; z <= 2; z++)
                        {
                            bool edge = x == -6 || x == 0 || Math.Abs(z) == 2;
                            bool innerBow = x == 5 && Math.Abs(z) <= 1;
                            int mat = (x == 5 && Math.Abs(z) == 2) ? outer : pine;
                            ba.SetBlock(mat, o.AddCopy(x, 0, z));
                            if (edge || innerBow)
                                for (int y = 1; y <= 2; y++)
                                    ba.SetBlock(mat, o.AddCopy(x, y, z));
                        }
                    // Protruding tapered bow stem at x = +6, z = -1..+1 (leaving (6, y, ±2) open air!).
                    for (int z = -1; z <= 1; z++)
                        for (int y = 0; y <= 2; y++)
                            ba.SetBlock(outer, o.AddCopy(6, y, z));
                    int brick = h.Id("game:stonebricks-granite");
                    ba.SetBlock(brick, o.AddCopy(-1, 1, 0));
                    ba.SetBlock(brick, o.AddCopy(1, 1, 0));
                    ba.SetBlock(pine, o.AddCopy(-1, 2, 0));
                    ba.SetBlock(h.Id("horizonshulls:capstan"), o.AddCopy(0, 3, 0));
                    ba.SetBlock(h.Id("horizonshulls:helm-east"), o.AddCopy(-1, 3, 0));
                    yard.CastOff(null, o.AddCopy(0, 3, 0), out var s);
                    s?.RaiseAnchor();
                    return s;
                }

                // Starboard granite reef pinnacle aligned ONLY with starboard shoulder strake (Z = -6 -> local z = +2).
                BuildGraniteReef(44, -6, -6, "game:rock-granite");
                yield return .1;
                var stbdSteel = BuildTaperedBow(steelOuter: true);
                Run(2.0);
                RamReef(stbdSteel, 5.2, steps: 70);
                Run(1.0);
                int stbdSteelLeaks = stbdSteel.ActiveLeakCount;
                Clear();
                yield return .1;

                // Positive control: identical unarmored pine tapered shoulder hitting the exact same starboard pinnacle at 5.2 b/s MUST breach!
                var stbdPine = BuildTaperedBow(steelOuter: false);
                Run(2.0);
                RamReef(stbdPine, 5.2, steps: 70);
                Run(1.0);
                int stbdPineLeaks = stbdPine.ActiveLeakCount;
                Clear();
                ClearReef(44, -6, -6);
                yield return .1;

                // Port granite reef pinnacle aligned ONLY with port shoulder strake (Z = -10 -> local z = -2).
                BuildGraniteReef(44, -10, -10, "game:rock-granite");
                yield return .1;
                var portSteel = BuildTaperedBow(steelOuter: true);
                Run(2.0);
                RamReef(portSteel, 5.2, steps: 70);
                Run(1.0);
                int portSteelLeaks = portSteel.ActiveLeakCount;
                Clear();
                ClearReef(44, -10, -10);
                yield return .1;

                // 9b. Interior metal blocks/fixtures never spoof exterior hull sheathing, and substring names like ironwood stay softwood.
                var spoof = BuildCompartmentHull(24, -8, "horizonshulls:planking-pine", halfL: 4, halfW: 2, wallH: 2, withKeelBallast: false);
                Run(1.0);
                var sCap = spoof.Body.GetBlockPositions().First(p => spoof.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                spoof.Body.SetBlock(sCap.X + 1, sCap.Y - 2, sCap.Z, "game:metalblock-new-plain-iron");
                spoof.Body.SetBlock(sCap.X - 1, sCap.Y - 2, sCap.Z, "game:metalblock-new-plain-copper");
                spoof.Body.SetBlock(sCap.X + 2, sCap.Y - 2, sCap.Z, "game:lantern-large-up");
                Run(0.3);
                double shareWithInterior = spoof.UnsheathedShare;
                double ironwoodSpeed = Ship.MaterialBreachSpeed("game:planks-ironwood");
                double lanternSpeed = Ship.MaterialBreachSpeed("game:lantern-up-copper-lined-gold");
                double copperSheetSpeed = Ship.MaterialBreachSpeed("horizonshulls:sheet-copper");
                double steelSheetSpeed = Ship.MaterialBreachSpeed("horizonshulls:sheet-steel");

                Check("tapered steel bow sheathing is never bypassed on port/starboard impacts, and interior fixtures/ironwood cannot spoof sheathing",
                    stbdSteelLeaks == 0 && portSteelLeaks == 0 && stbdPineLeaks > 0
                    && shareWithInterior > 0.99
                    && Math.Abs(ironwoodSpeed - 2.6) < 1e-6 && Math.Abs(lanternSpeed - 2.6) < 1e-6
                    && Math.Abs(copperSheetSpeed - 4.2) < 1e-6 && Math.Abs(steelSheetSpeed - 6.5) < 1e-6,
                    $"stbdSteel={stbdSteelLeaks}, portSteel={portSteelLeaks}, stbdPine={stbdPineLeaks}, share={shareWithInterior:0.000}, speeds=(ironwood={ironwoodSpeed}, lantern={lanternSpeed}, copper={copperSheetSpeed}, steel={steelSheetSpeed})");
                Clear();
                yield return .1;
            }

            // 10. Direct ShipYard.UsePitchPatchAboard & ItemPitchPatch guards (Rests, PickingRange, wrong item, Survival consumption, intact non-consumption, Creative non-consumption) + zero ghost AlarmCause.Damage after fast breach repair.
            {
                BuildGraniteReef(44, -14, -2, "game:rock-granite");
                yield return .1;
                var boat = BuildCompartmentHull(30, -8, "horizonshulls:planking-pine", withPump: true, withEngine: false, withBell: true);
                Run(2.5);
                RamReef(boat, 4.4, steps: 80);
                Run(3.0);
                Place(boat.Body, new Vec3d(h.O.X + 20.0, boat.Body.Position.Y, h.O.Z - 8.0));
                boat.Body.LinearVelocity = new Vec3d();
                boat.Body.AngularVelocity = new Vec3d();
                Run(0.5);

                var capCell = boat.Body.GetBlockPositions().First(p => boat.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan");
                var capWorld = boat.Body.LocalToWorld(new Vec3d(capCell.X + 0.5, capCell.Y + 0.5, capCell.Z + 0.5));
                var patchItem = sapi.World.GetItem(new AssetLocation("horizonshulls:pitchpatch"));

                var surv = Person("patch-surv", 99011);
                surv.Slot.Itemstack = new ItemStack(patchItem, 3);
                surv.Body.Pos.SetPos(capWorld.X, capWorld.Y, capWorld.Z);

                // 10a. ShipYard.Rests() active -> refused, stack untouched, held interaction help suppressed.
                bool restsRefused;
                int helpWhenResting;
                sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                try
                {
                    restsRefused = !yard.UsePitchPatchAboard(surv.Player, boat.Body.Id, capCell, surv.Slot);
                    helpWhenResting = patchItem.GetHeldInteractionHelp(surv.Slot)?.Length ?? 0;
                }
                finally { sapi.ObjectCache.Remove("villagers.off"); }
                int helpNormal = patchItem.GetHeldInteractionHelp(surv.Slot)?.Length ?? 0;

                // 10b. Out of PickingRange (50 blocks away) -> refused, stack untouched.
                surv.Body.Pos.SetPos(capWorld.X + 50.0, capWorld.Y, capWorld.Z);
                bool farRefused = !yard.UsePitchPatchAboard(surv.Player, boat.Body.Id, capCell, surv.Slot);

                // 10c. Wrong held item (stick) -> refused, stack untouched.
                surv.Body.Pos.SetPos(capWorld.X, capWorld.Y, capWorld.Z);
                surv.Bar[1].Itemstack = Stack("game:stick", 5);
                bool wrongItemRefused = !yard.UsePitchPatchAboard(surv.Player, boat.Body.Id, capCell, surv.Bar[1]);

                // 10d. Survival in-range patch -> seals breach, consumes 1 patch (3 -> 2), second call on intact hull refused (2 -> 2).
                bool survPatched = yard.UsePitchPatchAboard(surv.Player, boat.Body.Id, capCell, surv.Slot);
                int survStackAfter = surv.Slot.StackSize;
                bool intactRefused = !yard.UsePitchPatchAboard(surv.Player, boat.Body.Id, capCell, surv.Slot);
                int survStackIntact = surv.Slot.StackSize;

                // Drain bilge immediately after fast patch and confirm ZERO ghost AlarmCause.Damage!
                for (int k = 0; k < 20 && boat.BilgeWater > 0.01; k++) boat.HandPump(floodIn: false);
                Run(0.3);
                double nowSec = sapi.World.ElapsedMilliseconds / 1000.0;
                yard.StepAlarms(0.15, nowSec, emitSound: false);
                var alarmAfterFastPatch = boat.Alarm.Cause;

                // 10e. Creative mode player -> seals a fresh breach WITHOUT consuming the patch stack (1 -> 1).
                var bowCav = boat.Body.Cavities.First(c => !c.IsTank && c.LocalCentre.X > 0.5);
                bowCav.AddLeak(new Vec3d(bowCav.LocalCentre.X, bowCav.Floor + 0.1, bowCav.LocalCentre.Z), 0.04);
                var creat = new Somebody { Body = new EntityPlayer { EntityId = 99012, World = sapi.World }, Bar = new InventoryGeneric(4, "hotbar-patch-creat", sapi) };
                var cBag = Pretend.Of<IPlayerInventoryManager>(("get_ActiveHotbarSlot", _ => creat.Bar[0]), ("get_OffhandHotbarSlot", _ => creat.Bar[1]));
                var cWorld = Pretend.Of<IWorldPlayerData>(("get_CurrentGameMode", _ => EnumGameMode.Creative), ("get_PickingRange", _ => 4.5f));
                var cRole = Pretend.Of<IPlayerRole>(("get_PrivilegeLevel", _ => 0));
                creat.Player = new Guest(creat, "patch-creat", cBag, cWorld, cRole);
                creat.Slot.Itemstack = new ItemStack(patchItem, 1);
                creat.Body.Pos.SetPos(capWorld.X, capWorld.Y, capWorld.Z);
                bool creatPatched = yard.UsePitchPatchAboard(creat.Player, boat.Body.Id, capCell, creat.Slot);
                int creatStackAfter = creat.Slot.StackSize;

                Check("UsePitchPatchAboard enforces Rests/range/item guards, consumes in Survival, preserves Creative stack, and leaves no ghost Damage alarm",
                    restsRefused && helpNormal > helpWhenResting && farRefused && wrongItemRefused
                    && survPatched && survStackAfter == 2 && intactRefused && survStackIntact == 2
                    && alarmAfterFastPatch == AlarmCause.None
                    && creatPatched && boat.ActiveLeakCount == 0 && creatStackAfter == 1,
                    $"rests={restsRefused}(help={helpWhenResting}->{helpNormal}), far={farRefused}, wrong={wrongItemRefused}, surv=(ok={survPatched}, stk={survStackAfter}, intactRef={intactRefused}, stk2={survStackIntact}), alarm={alarmAfterFastPatch}, creat=(ok={creatPatched}, leaks={boat.ActiveLeakCount}, stk={creatStackAfter})");
                Clear();
                ClearReef(44, -14, -2);
                yield return .1;
            }

            ClearReef(44, -18, 18);
            Blow(null); Clear(); yield return .1;
        }

        /// <summary>#8 Restart persistence (before): breach hull on reef, flood compartment, set hull wear, and save to disk.</summary>
        IEnumerable<double> BeforeBreachRestart()
        {
            Clear(); Room(); Calm();
            yield return .3;
            BuildGraniteReef(44, -14, 14, "game:rock-granite");
            yield return .15;
            var boat = BuildCompartmentHull(30, 0, "horizonshulls:planking-pine", withPump: true, withEngine: false, withBell: true);
            Run(2.5);
            RamReef(boat, 4.4, steps: 80);
            Run(6.0);
            Place(boat.Body, new Vec3d(h.O.X + 24.0, boat.Body.Position.Y, h.O.Z));
            boat.Body.LinearVelocity = new Vec3d();
            boat.Body.AngularVelocity = new Vec3d();
            boat.AdvanceMarineWear(8640.0); // 0.40 wear
            Run(1.0);
            ClearReef(44, -14, 14);
            string saved = FormattableString.Invariant($"{boat.Body.Id:N};{boat.ActiveLeakCount};{boat.TotalLeakArea:R};{boat.BilgeWater:R};{boat.HullWear:R}");
            sapi.WorldManager.SaveGame.StoreData("hulls.brchr", System.Text.Encoding.UTF8.GetBytes(saved));
            Log($"BEFORE BREACH RESTART leaks={boat.ActiveLeakCount} area={boat.TotalLeakArea:0.000} bilge={boat.BilgeWater:0.00}m3 wear={boat.HullWear:0.00}");
            yield return .2;
        }

        /// <summary>#8 Restart persistence (after): verify breach, floodwater, and wear survive restart + HullMap rebuild, then patch &amp; pump dry.</summary>
        IEnumerable<double> AfterBreachRestart()
        {
            Calm();
            yield return 1.0;
            byte[] raw = sapi.WorldManager.SaveGame.GetData("hulls.brchr");
            if (raw == null) { Check("breach restart state present", false, $"missing hulls.brchr"); yield break; }
            var p = System.Text.Encoding.UTF8.GetString(raw).Split(';');
            var id = Guid.Parse(p[0]);
            int expectLeaks = int.Parse(p[1], CultureInfo.InvariantCulture);
            double expectArea = double.Parse(p[2], CultureInfo.InvariantCulture);
            double expectBilge = double.Parse(p[3], CultureInfo.InvariantCulture);
            double expectWear = double.Parse(p[4], CultureInfo.InvariantCulture);

            var b = atlas.GetBody(id);
            var s = b == null ? null : yard.Get(b.Id);
            if (s == null) { Check("breached ship restored after restart", false, $"missing body {id:N}"); yield break; }

            int leaksAfter = s.ActiveLeakCount;
            double areaAfter = s.TotalLeakArea;
            double bilgeAfter = s.BilgeWater;
            double wearAfter = s.HullWear;

            // Verify HullMap.Inherit preserves dynamic leaks across a live block edit!
            var capCell = b.GetBlockPositions().First(q => b.GetBlockCode(q.X, q.Y, q.Z) == "horizonshulls:capstan");
            b.SetBlock(capCell.X, capCell.Y + 1, capCell.Z, "game:planks-oak-ud");
            Run(0.2);
            int leaksAfterEdit = s.ActiveLeakCount;
            double areaAfterEdit = s.TotalLeakArea;
            b.SetBlock(capCell.X, capCell.Y + 1, capCell.Z, "game:air");
            Run(0.2);

            Check("active hull breach, floodwater, and marine wear survive server restart and live HullMap rebuild",
                expectLeaks > 0 && leaksAfter == expectLeaks && Math.Abs(areaAfter - expectArea) < 1e-4
                && bilgeAfter >= expectBilge * 0.85 && Math.Abs(wearAfter - expectWear) < 0.02
                && leaksAfterEdit == expectLeaks && Math.Abs(areaAfterEdit - expectArea) < 1e-4,
                $"leaks={leaksAfter}/{expectLeaks} (postEdit={leaksAfterEdit}), area={areaAfter:0.000}/{expectArea:0.000}, bilge={bilgeAfter:0.00}/{expectBilge:0.00}m3, wear={wearAfter:0.00}/{expectWear:0.00}");

            // Now patch the breach & pump the bilge dry after restart -> vessel recovers cleanly!
            bool patched = s.TryPatchHull(capCell, out int left, out _);
            for (int k = 0; k < 25 && s.BilgeWater > 0.01; k++) s.HandPump(floodIn: false);
            Run(5.0);
            Check("post-restart pitch patch and bilge pumping seal breach and restore dry buoyancy",
                patched && left == 0 && s.TotalLeakArea == 0 && s.BilgeWater < 0.05 && s.HullWear < 0.05,
                $"patched={patched}, left={left}, leakArea={s.TotalLeakArea:0.000}, bilge={s.BilgeWater:0.00}m3, wear={s.HullWear:0.00}");

            Clear(); yield return .1;
        }
    }
}
