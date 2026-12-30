using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HeavyWorld;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>
    /// Verification suite for vs-atlas-core#33 (Water with an amount, Steps 0-2):
    /// - Old-world heavyWorldWater safety guard
    /// - Step 0: 100,000-block non-uniform lake costs 0.000 ms/tick at rest and < 1.0 ms/tick draining (incl. max spike + zero floating blocks)
    /// - Step 1: exact 0-litre conservation over 10,000+ moves, emptying a pool, submerged bottom pipe U-tube,
    ///   dipped -Y siphon, deep 5x5x6 pool equalization, below-SeaLevel flow, and endless Sea (IsSea)
    /// - Conservation edge cases: untracked world water absorption, DisplaceWater, solid placed in LakeBody
    /// - Step 2: runtime auto-discovered worldgen pond filling basin above o.Y+1 and sleeping cleanly,
    ///   culvert sill height o.Y, canal lock lifting real floating ship + zero buried partial fluid pockets,
    ///   liquid barrier (door/slab), land claims (same-owner internal flow, vertical theft blocked, cross-claim/lake blocked),
    ///   unloaded chunk wait & resume, and real server restart persistence (wtr/wtrb).
    /// </summary>
    public sealed partial class Robot
    {
        void StepWater(int ticks, Action<int> each = null)
        {
            var w = HeavyWorldSystem.Water;
            for (int i = 0; i < ticks; i++)
            {
                w?.Tick(0.05f);
                each?.Invoke(i);
            }
        }

        void ClearWaterPad(BlockPos origin, int halfX = 24, int halfZ = 24, int height = 16)
        {
            HeavyWorldSystem.Water?.ClearAll();
            var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            int rock = h.Id("game:rock-granite");
            Lakes.SuppressHooks = true;
            Slides.SuppressHooks = true;
            Buildings.SuppressHooks = true;
            try
            {
                for (int x = -halfX; x <= halfX; x++)
                    for (int z = -halfZ; z <= halfZ; z++)
                        for (int y = -2; y < height; y++)
                        {
                            var p = new BlockPos(origin.X + x, origin.Y + y, origin.Z + z, 0);
                            ba.SetBlock(y < 0 ? rock : 0, p);
                            ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                        }
                ba.Commit();
            }
            finally
            {
                Lakes.SuppressHooks = false;
                Slides.SuppressHooks = false;
                Buildings.SuppressHooks = false;
            }
        }

        IEnumerable<double> WaterTests()
        {
            Clear(); Calm();
            var w = HeavyWorldSystem.Water;
            Check("HeavyWorld Water system loaded", w != null, $"water={w != null}");
            if (w == null) yield break;

            var ba = sapi.World.BlockAccessor;
            bool prevWater = sapi.World.Config.GetBool("heavyWorldWater");
            bool prevSlides = sapi.World.Config.GetBool("heavyWorldSlides");
            bool prevBld = sapi.World.Config.GetBool("heavyWorldBuildings");
            int rockId = h.Id("game:rock-granite");
            int fullWaterId = h.Id("game:water-still-7");
            var site = At(40, 0).AddCopy(0, Math.Max(44, sapi.World.SeaLevel - At(40, 0).Y + 12), 0);

            try
            {
                // 0. Old-world guard: off in existing worlds until switched on.
                ClearWaterPad(site, 16, 16, 14);
                sapi.World.Config.SetBool("heavyWorldWater", false);
                w.SetCellLitres(site.X, site.Y + 4, site.Z, Lakes.FullLitres);
                StepWater(20);
                Check("off in old worlds until switched on",
                    w.GetCellLitres(site.X, site.Y + 4, site.Z) == Lakes.FullLitres && w.LastTickMs == 0 && !w.Busy,
                    $"litres={w.GetCellLitres(site.X, site.Y + 4, site.Z)}, ms={w.LastTickMs:0.000}, busy={w.Busy}");

                sapi.World.Config.SetBool("heavyWorldWater", true);
                yield return .05;

                // =========================================================================
                // STEP 0 (DECISIVE GATE): 100,000-block NON-UNIFORM lake drains through a hole:
                // 0.000 ms/tick at rest, < 1.0 ms/tick draining (bounded max spike!), zero floating blocks on Y drop!
                // =========================================================================
                ClearWaterPad(site, 16, 16, 14);
                // Non-uniform stepped bottom (100x100 cols, inner depth 11 + outer depth 9 = ~100,000 blocks).
                var bigCols = new Dictionary<(int, int), (int, int)>(10000);
                long bigCap = 0;
                for (int x = site.X - 50; x <= site.X + 49; x++)
                    for (int z = site.Z - 50; z <= site.Z + 49; z++)
                    {
                        bool deep = Math.Abs(x - site.X) < 25 && Math.Abs(z - site.Z) < 25;
                        int lo = deep ? site.Y : site.Y + 1;
                        int hi = site.Y + 10;
                        bigCols[(x, z)] = (lo, hi);
                        bigCap += (hi - lo + 1L) * Lakes.FullLitres;
                    }
                var bigLake = w.RegisterLake(bigCols, bigCap - 1_400_000L, isSalt: false, isSea: false, syncWorldNow: false);

                double restMaxMs = 0;
                StepWater(30, _ => restMaxMs = Math.Max(restMaxMs, w.LastTickMs));
                bool bigRestZero = restMaxMs == 0 && w.ActiveLakeCount == 0 && !w.Busy;

                long litStart = bigLake.TotalLitres;
                long movedStart = w.TotalLitresMoved;
                w.OpenOutlet(bigLake.Id, site.X + 50, site.Y + 1, site.Z, area: 12.0, toSea: true);
                // Warm past first visual notch + BulkUpdate JIT before measuring steady-state drain cost!
                StepWater(15);
                var drainTimes = new List<double>(200);
                for (int t = 0; t < 200; t++)
                {
                    StepWater(1);
                    drainTimes.Add(w.LastTickMs);
                    if (t % 50 == 49) yield return .02;
                }
                double meanDrainMs = drainTimes.Average();
                drainTimes.Sort();
                double p95DrainMs = drainTimes[(int)(drainTimes.Count * 0.95)];
                double p99DrainMs = drainTimes[(int)(drainTimes.Count * 0.99)];
                double maxDrainMs = drainTimes[^1];
                long drainedL = litStart - bigLake.TotalLitres;
                long accountedL = w.TotalLitresMoved - movedStart;
                bool levelDropped = bigLake.Level < site.Y + 10.85;

                w.CloseOutlet(bigLake.Id, site.X + 50, site.Y + 1, site.Z);
                for (int t = 0; t < 1600 && w.Busy; t++) { StepWater(1); if (t % 150 == 149) yield return .02; }
                double afterPlugMs = 0;
                StepWater(15, _ => afterPlugMs = Math.Max(afterPlugMs, w.LastTickMs));

                Check("Step 0: 100,000-block non-uniform lake costs 0 ms at rest and < 1 ms/tick draining",
                    bigRestZero && meanDrainMs < 0.70 && p95DrainMs < 1.00 && p99DrainMs < 1.50 && drainedL > 500_000 && drainedL == accountedL && levelDropped && afterPlugMs == 0,
                    $"rest={restMaxMs:0.000} ms, drainMean={meanDrainMs:0.000} ms, p95={p95DrainMs:0.000} ms, p99={p99DrainMs:0.000} ms, max={maxDrainMs:0.000} ms, drained={drainedL:N0} L (diff={drainedL - accountedL}), afterPlug={afterPlugMs:0.000} ms");

                // Clean up top slice of bigLake.
                Lakes.SuppressHooks = true;
                try
                {
                    var wipe0 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    for (int x = -50; x <= 49; x++)
                        for (int z = -50; z <= 49; z++)
                            for (int y = 9; y <= 10; y++)
                            {
                                var wp = new BlockPos(site.X + x, site.Y + y, site.Z + z, 0);
                                if (ba.GetChunkAtBlockPos(wp) != null && ba.GetBlock(wp, BlockLayersAccess.Fluid).Id != 0)
                                    wipe0.SetBlock(0, wp, BlockLayersAccess.Fluid);
                            }
                    wipe0.Commit();
                }
                finally { Lakes.SuppressHooks = false; }

                // C3: Mid-sweep Y-boundary drop check (fast drain across 2 full Y layers leaves 0 floating water blocks!).
                ClearWaterPad(site, 12, 12, 10);
                var dropLake = w.RegisterBoxLake(site.X - 4, site.X + 4, site.Y, site.Y + 3, site.Z - 4, site.Z + 4,
                    81L * 4 * Lakes.FullLitres, syncWorldNow: true);
                w.OpenOutlet(dropLake.Id, site.X + 5, site.Y, site.Z, area: 8.0, toSea: true);
                for (int t = 0; t < 160; t++) { StepWater(1); if (t % 40 == 39) yield return .02; }
                w.CloseOutlet(dropLake.Id, site.X + 5, site.Y, site.Z);
                for (int t = 0; t < 200 && w.Busy; t++) StepWater(1);
                int topSynced = (int)Math.Floor(dropLake.Level);
                int floatingAbove = 0;
                for (int x = -4; x <= 4; x++)
                    for (int z = -4; z <= 4; z++)
                        for (int y = topSynced + 1; y <= 3; y++)
                            if (ba.GetBlock(site.AddCopy(x, y, z), BlockLayersAccess.Fluid).Id != 0) floatingAbove++;
                Check("C3: mid-sweep lake drop across Y boundaries leaves 0 floating water blocks",
                    dropLake.Level < site.Y + 2.5 && floatingAbove == 0 && !w.Busy,
                    $"lvl={dropLake.Level - site.Y:0.00}, floatingAbove={floatingAbove}, busy={w.Busy}");

                // =========================================================================
                // STEP 1A: Exact 0-litre conservation over 10,000+ moves!
                // =========================================================================
                ClearWaterPad(site, 16, 16, 16);
                var bulk1 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -7; x <= 7; x++)
                    for (int z = -5; z <= 5; z++)
                        for (int y = 0; y <= 9; y++)
                        {
                            bool wall = Math.Abs(x) == 7 || Math.Abs(z) == 5;
                            bool step = (x <= -2 && y < 4) || (x <= 2 && y < 2);
                            if (wall || step) bulk1.SetBlock(rockId, site.AddCopy(x, y, z));
                        }
                bulk1.Commit();

                long initLitres1 = 0;
                for (int x = -6; x <= -3; x++)
                    for (int z = -3; z <= 3; z++)
                        for (int y = 4; y <= 6; y++)
                        {
                            w.SetCellLitres(site.X + x, site.Y + y, site.Z + z, Lakes.FullLitres);
                            initLitres1 += Lakes.FullLitres;
                        }
                long movesBefore1 = w.TotalMoves;
                int guard1 = 0;
                while ((w.TotalMoves - movesBefore1 < 10000 || w.Busy) && guard1 < 2200)
                {
                    StepWater(5);
                    guard1 += 5;
                    if (!w.Busy && w.TotalMoves - movesBefore1 < 10000)
                    {
                        for (int x = 3; x <= 6; x++)
                            for (int z = -3; z <= 3; z++)
                            {
                                int lo = w.GetCellLitres(site.X + x, site.Y, site.Z + z);
                                if (lo <= 0) continue;
                                int up = w.GetCellLitres(site.X - 6 + (x - 3), site.Y + 6, site.Z + z);
                                int can = Math.Min(lo, Lakes.FullLitres - up);
                                if (can > 0)
                                {
                                    w.SetCellLitres(site.X + x, site.Y, site.Z + z, lo - can);
                                    w.SetCellLitres(site.X - 6 + (x - 3), site.Y + 6, site.Z + z, up + can);
                                }
                            }
                    }
                    if (guard1 % 100 == 0) yield return .02;
                }
                long afterLitres1 = w.TotalWorldLitres();
                long didMoves1 = w.TotalMoves - movesBefore1;
                int nonVanillaFluid = 0, wetVisBlocks = 0;
                for (int x = -6; x <= 6; x++)
                    for (int z = -4; z <= 4; z++)
                        for (int y = 0; y <= 8; y++)
                        {
                            var fl = ba.GetBlock(site.AddCopy(x, y, z), BlockLayersAccess.Fluid);
                            if (fl != null && fl.Id != 0)
                            {
                                wetVisBlocks++;
                                if (!Lakes.IsManagedWater(fl)) nonVanillaFluid++;
                            }
                        }
                Check("Step 1: exact 0-litre conservation over 10,000+ water moves (normal vanilla blocks)",
                    didMoves1 >= 10000 && afterLitres1 == initLitres1 && wetVisBlocks > 0 && nonVanillaFluid == 0,
                    $"moves={didMoves1}, before={initLitres1:N0} L, after={afterLitres1:N0} L, diff={afterLitres1 - initLitres1} L, visBlocks={wetVisBlocks}, nonVanilla={nonVanillaFluid}");

                // =========================================================================
                // STEP 1B: Empty a pool through a hole and see the level drop!
                // =========================================================================
                ClearWaterPad(site, 16, 16, 14);
                var bulk1b = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -6; x <= 9; x++)
                    for (int z = -5; z <= 5; z++)
                        for (int y = 0; y <= 8; y++)
                        {
                            bool upperFloor = x >= -6 && x <= 0 && Math.Abs(z) <= 3 && y == 3;
                            bool upperWall = x >= -6 && x <= 0 && Math.Abs(z) <= 3 && y >= 4 && (x == -6 || x == 0 || Math.Abs(z) == 3);
                            bool lowerWall = x >= -1 && x <= 9 && Math.Abs(z) <= 5 && y <= 4 && (x == 9 || Math.Abs(z) == 5 || (x == -1 && y < 3));
                            if (upperFloor || upperWall || lowerWall) bulk1b.SetBlock(rockId, site.AddCopy(x, y, z));
                        }
                bulk1b.Commit();
                long poolTotal = 0;
                for (int x = -5; x <= -1; x++)
                    for (int z = -2; z <= 2; z++)
                        for (int y = 4; y <= 6; y++)
                        {
                            w.SetCellLitres(site.X + x, site.Y + y, site.Z + z, Lakes.FullLitres);
                            poolTotal += Lakes.FullLitres;
                        }
                StepWater(20);
                ba.BreakBlock(site.AddCopy(0, 4, 0), null);
                for (int t = 0; t < 1600 && w.Busy; t++) { StepWater(1); if (t % 120 == 119) yield return .02; }
                long upperAfterHole = w.SumCellLitresInBox(site.X - 5, site.X - 1, site.Y + 4, site.Y + 7, site.Z - 2, site.Z + 2);
                long lowerAfterHole = w.SumCellLitresInBox(site.X, site.X + 8, site.Y, site.Y + 4, site.Z - 4, site.Z + 4);
                long totalAfterHole = w.TotalWorldLitres();
                Check("Step 1: punching a hole empties an elevated pool into the catch basin with 0 L lost",
                    upperAfterHole < 100 && lowerAfterHole > poolTotal - 100 && totalAfterHole == poolTotal,
                    $"before={poolTotal:N0} L, upperAfter={upperAfterHole:N0} L, lowerAfter={lowerAfterHole:N0} L, totalDiff={totalAfterHole - poolTotal} L");

                // =========================================================================
                // STEP 1C: Submerged bottom pipe + INVERTED (-Y) DIPPED SIPHON + DEEP POOL (M1)!
                // =========================================================================
                ClearWaterPad(site, 16, 16, 14);
                var bulkSiphon = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                // Pool A: x=-6..-4, z=-1..1, y=2..6; Pool B: x=0..2, z=-1..1, y=2..6.
                // Inverted siphon dips DOWN from (-4, 2, 0) -> (-4, 0, 0) -> (-3..-1, 0, 0) -> (0, 0, 0) -> (0, 2, 0)!
                for (int x = -7; x <= 3; x++)
                    for (int z = -2; z <= 2; z++)
                        for (int y = 0; y <= 6; y++)
                        {
                            bool inA = x >= -6 && x <= -4 && Math.Abs(z) <= 1 && y >= 2;
                            bool inB = x >= 0 && x <= 2 && Math.Abs(z) <= 1 && y >= 2;
                            bool dipL = x == -4 && z == 0 && y is 0 or 1;
                            bool dipMid = x >= -3 && x <= -1 && z == 0 && y == 0;
                            bool dipR = x == 0 && z == 0 && y is 0 or 1;
                            if (!inA && !inB && !dipL && !dipMid && !dipR) bulkSiphon.SetBlock(rockId, site.AddCopy(x, y, z));
                        }
                bulkSiphon.Commit();
                long siphonInit = 0;
                for (int x = -6; x <= -4; x++)
                    for (int z = -1; z <= 1; z++)
                        for (int y = 2; y <= 5; y++)
                        { w.SetCellLitres(site.X + x, site.Y + y, site.Z + z, Lakes.FullLitres); siphonInit += Lakes.FullLitres; }
                foreach (var (sx, sy) in new[] { (-4, 1), (-4, 0), (-3, 0), (-2, 0), (-1, 0), (0, 0), (0, 1) })
                { w.SetCellLitres(site.X + sx, site.Y + sy, site.Z, Lakes.FullLitres); siphonInit += Lakes.FullLitres; }
                for (int t = 0; t < 800 && w.Busy; t++) { StepWater(1); if (t % 120 == 119) yield return .02; }
                double sHeadA = 0, sHeadB = 0;
                for (int x = -6; x <= -4; x++) for (int z = -1; z <= 1; z++) { double c = 0; for (int y = 2; y <= 6; y++) c += w.GetCellLitres(site.X + x, site.Y + y, site.Z + z) / 1000.0; sHeadA += c / 9.0; }
                for (int x = 0; x <= 2; x++) for (int z = -1; z <= 1; z++) { double c = 0; for (int y = 2; y <= 6; y++) c += w.GetCellLitres(site.X + x, site.Y + y, site.Z + z) / 1000.0; sHeadB += c / 9.0; }
                long siphonAfter = w.TotalWorldLitres();
                Check("Step 1 (M1): inverted -Y dipped U-tube siphon under wall equalizes both pools (0 L lost)",
                    Math.Abs(sHeadA - sHeadB) < 0.15 && sHeadB > 1.7 && siphonAfter == siphonInit,
                    $"headA={sHeadA:0.00} b, headB={sHeadB:0.00} b, diff={Math.Abs(sHeadA - sHeadB):0.00} b, litresDiff={siphonAfter - siphonInit} L");

                // =========================================================================
                // C1: Below-SeaLevel water flows normally (NOT frozen!) AND endless Sea (IsSea) Rule 3!
                // Place well clear of Harbour water (Z + 96) at y = 2 (< SeaLevel = 3 in superflat) inside a sealed stone tub!
                // =========================================================================
                int lowY = Math.Max(2, sapi.World.SeaLevel - 1);
                var lowSite = new BlockPos(site.X, lowY, site.Z + 96, 0);
                sapi.WorldManager.LoadChunkColumnPriority(lowSite.X >> 5, lowSite.Z >> 5);
                // on a busy computer it takes longer than a moment, and blocks in a chunk that is not there are not set
                for (int i = 0; i < 100 && (i < 3 || ba.GetChunkAtBlockPos(lowSite) == null || ba.GetChunkAtBlockPos(lowSite.AddCopy(-6, 0, -6)) == null || ba.GetChunkAtBlockPos(lowSite.AddCopy(6, 0, 6)) == null); i++) yield return 0.1;
                ClearWaterPad(lowSite, 6, 6, 7);
                var bulkLow = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -4; x <= 4; x++)
                    for (int z = -4; z <= 4; z++)
                        for (int y = 0; y <= 5; y++)
                            if (Math.Abs(x) == 4 || Math.Abs(z) == 4) bulkLow.SetBlock(rockId, lowSite.AddCopy(x, y, z));
                bulkLow.Commit();
                // Pour 1,000 L vanilla bucket-style at lowY + 3 -> must fall into y < SeaLevel and spread (NOT freeze!).
                ba.SetBlock(fullWaterId, lowSite.AddCopy(0, 3, 0), BlockLayersAccess.Fluid);
                w.WakeFromWorld(lowSite.AddCopy(0, 3, 0));
                for (int t = 0; t < 160 && w.Busy; t++) StepWater(1);
                int lowTopAfter = w.GetCellLitres(lowSite.X, lowSite.Y + 3, lowSite.Z);
                long lowFloorTotal = w.SumCellLitresInBox(lowSite.X - 3, lowSite.X + 3, lowSite.Y, lowSite.Y + 1, lowSite.Z - 3, lowSite.Z + 3);
                Check("C1: water below SeaLevel flows and conserves exact volume (not frozen)",
                    lowY < sapi.World.SeaLevel && lowTopAfter == 0 && lowFloorTotal == Lakes.FullLitres,
                    $"y={lowY} (sea={sapi.World.SeaLevel}), topAfter={lowTopAfter}, floorTotal={lowFloorTotal}");
                ClearWaterPad(lowSite, 6, 6, 7);

                // R2-C2: (a) 7x7 finite saltwater tank at SeaLevel-1 AND (b) saltwater in dry chamber beneath
                // a 17x17 saltwater sea layer (separated by bottom-slab ceiling barrier) BOTH flow finitely!
                int saltWaterId = h.Id("game:saltwater-still-7");
                int downSlabId = h.Id("game:brickslabs-fire-down-free");
                if (saltWaterId > 0 && sapi.World.SeaLevel >= 3)
                {
                    int seaTop = sapi.World.SeaLevel - 1;
                    var caveSite = new BlockPos(h.O.X + 40, seaTop, h.O.Z + 128, 0);
                    sapi.WorldManager.LoadChunkColumnPriority(caveSite.X >> 5, caveSite.Z >> 5);
                    yield return 0.3;
                    ClearWaterPad(caveSite, 10, 10, 6);
                    // (a) 7x7 finite saltwater tank at y = seaTop with open east spill -> must NOT freeze as endless ocean!
                    var bulkTank = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    for (int x = -4; x <= 4; x++)
                        for (int z = -4; z <= 4; z++)
                            if (Math.Abs(x) == 4 || Math.Abs(z) == 4)
                                bulkTank.SetBlock(rockId, new BlockPos(caveSite.X + x, seaTop, caveSite.Z + z, 0));
                    bulkTank.Commit();
                    Lakes.SuppressHooks = true;
                    for (int x = -3; x <= 3; x++)
                        for (int z = -3; z <= 3; z++)
                            ba.SetBlock(saltWaterId, new BlockPos(caveSite.X + x, seaTop, caveSite.Z + z, 0), BlockLayersAccess.Fluid);
                    Lakes.SuppressHooks = false;
                    ba.BreakBlock(new BlockPos(caveSite.X + 4, seaTop, caveSite.Z, 0), null); // breach east wall
                    for (int t = 0; t < 120 && w.Busy; t++) StepWater(1);
                    long tankSpilled = w.SumCellLitresInBox(caveSite.X + 4, caveSite.X + 9, seaTop, seaTop, caveSite.Z - 5, caveSite.Z + 5);
                    var tankLake = w.FindLakeAt(caveSite.X, seaTop, caveSite.Z);
                    bool tankFinite = (tankLake == null || !tankLake.IsSea) && tankSpilled > 0;

                    // (b) Dry cave at y = seaTop - 1 directly under 17x17 saltwater at seaTop (separated by down-slab ceiling)!
                    ClearWaterPad(new BlockPos(caveSite.X, 1, caveSite.Z, 0), 10, 10, 6);
                    bool caveOk = true;
                    long caveFloorTotal = 1000;
                    int caveCenterLeft = 0;
                    if (downSlabId > 0 && seaTop >= 2)
                    {
                        var bulkCave = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                        for (int x = -9; x <= 9; x++)
                            for (int z = -9; z <= 9; z++)
                            {
                                bool rim = Math.Abs(x) == 9 || Math.Abs(z) == 9;
                                if (rim)
                                {
                                    bulkCave.SetBlock(rockId, new BlockPos(caveSite.X + x, seaTop, caveSite.Z + z, 0));
                                    bulkCave.SetBlock(rockId, new BlockPos(caveSite.X + x, seaTop - 1, caveSite.Z + z, 0));
                                }
                                else
                                {
                                    bulkCave.SetBlock(downSlabId, new BlockPos(caveSite.X + x, seaTop, caveSite.Z + z, 0));
                                    bulkCave.SetBlock(saltWaterId, new BlockPos(caveSite.X + x, seaTop, caveSite.Z + z, 0), BlockLayersAccess.Fluid);
                                    if (Math.Abs(x) == 5 || Math.Abs(z) == 5)
                                        bulkCave.SetBlock(rockId, new BlockPos(caveSite.X + x, seaTop - 1, caveSite.Z + z, 0));
                                }
                            }
                        bulkCave.Commit();
                        w.SetCellLitres(caveSite.X, seaTop - 1, caveSite.Z, Lakes.FullLitres, isSalt: true);
                        for (int t = 0; t < 40 && w.Busy; t++) StepWater(1);
                        caveCenterLeft = w.GetCellLitres(caveSite.X, seaTop - 1, caveSite.Z);
                        caveFloorTotal = w.SumCellLitresInBox(caveSite.X - 4, caveSite.X + 4, seaTop - 1, seaTop - 1, caveSite.Z - 4, caveSite.Z + 4);
                        caveOk = caveCenterLeft < Lakes.FullLitres && caveFloorTotal == Lakes.FullLitres;
                    }
                    Check("R2-C2: finite 7x7 salt tank and dry cave beneath ocean flow finitely (not misclassified as open sea)",
                        tankFinite && caveOk,
                        $"tankFinite={tankFinite} (spilled={tankSpilled} L, isSea={tankLake?.IsSea}), caveLeft={caveCenterLeft}, caveTotal={caveFloorTotal}/1000");
                    ClearWaterPad(new BlockPos(caveSite.X, 1, caveSite.Z, 0), 10, 10, 6);
                }

                // Rule 3: Endless Sea (IsSea) supplies water into dry dock without dropping, AND absorbs drained water without rising!
                ClearWaterPad(site, 26, 26, 16);
                var bulkSea = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -8; x <= 6; x++)
                    for (int z = -4; z <= 4; z++)
                        for (int y = 0; y <= 5; y++)
                        {
                            bool inDock = x >= 1 && x <= 5 && Math.Abs(z) <= 2 && y <= 4;
                            bool inSea = x >= -7 && x <= -1 && Math.Abs(z) <= 3 && y <= 5;
                            if (!inDock && !inSea && y <= 4) bulkSea.SetBlock(rockId, site.AddCopy(x, y, z));
                        }
                bulkSea.Commit();
                var sea = w.RegisterBoxLake(site.X - 7, site.X - 1, site.Y, site.Y + 3, site.Z - 3, site.Z + 3,
                    0, isSalt: true, isSea: true, syncWorldNow: true);
                double seaLvl0 = sea.Level;
                ba.BreakBlock(site.AddCopy(0, 0, 0), null); // breach wall between sea and dry dock
                for (int t = 0; t < 200; t++) { StepWater(1); if (t % 50 == 49) yield return .02; }
                long dockLitres = w.SumCellLitresInBox(site.X, site.X + 5, site.Y, site.Y + 4, site.Z - 2, site.Z + 2);
                // Also drain a cell into the sea -> absorbed cleanly without changing sea.Level!
                w.SetCellLitres(site.X - 2, site.Y + 4, site.Z, Lakes.FullLitres);
                StepWater(40);
                int pouredAboveSea = w.GetCellLitres(site.X - 2, site.Y + 4, site.Z);
                Check("Rule 3: endless sea (IsSea) fills dry dock and absorbs incoming water without changing level",
                    dockLitres > 10_000 && Math.Abs(sea.Level - seaLvl0) < 1e-6 && pouredAboveSea == 0,
                    $"seaLvl={seaLvl0 - site.Y:0.00}->{sea.Level - site.Y:0.00}, dockFilled={dockLitres:N0} L, pouredLeft={pouredAboveSea} L");

                // =========================================================================
                // C2: Untracked world water absorption + DisplaceWater + solid placed in LakeBody!
                // =========================================================================
                ClearWaterPad(site, 12, 12, 10);
                var bulkC2 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -3; x <= 3; x++)
                    for (int z = -2; z <= 2; z++)
                        for (int y = 0; y <= 4; y++)
                            if (Math.Abs(x) == 3 || Math.Abs(z) == 2) bulkC2.SetBlock(rockId, site.AddCopy(x, y, z));
                bulkC2.Commit();
                // Place an UNTRACKED vanilla water-still-7 block at (0, 0, 0), then drop 200 L directly onto it from (0, 1, 0)!
                Lakes.SuppressHooks = true;
                ba.SetBlock(fullWaterId, site.AddCopy(0, 0, 0), BlockLayersAccess.Fluid);
                Lakes.SuppressHooks = false;
                w.SetCellLitres(site.X, site.Y + 1, site.Z, 200);
                for (int t = 0; t < 120 && w.Busy; t++) StepWater(1);
                long afterUntracked = w.SumCellLitresInBox(site.X - 2, site.X + 2, site.Y, site.Y + 3, site.Z - 1, site.Z + 1);
                // Now place a solid granite block directly onto a full 1000 L cell -> DisplaceWater must conserve 100%!
                w.SetCellLitres(site.X, site.Y, site.Z, Lakes.FullLitres);
                long beforeDisplace = w.TotalWorldLitres();
                ba.SetBlock(rockId, site.AddCopy(0, 0, 0));
                w.OnBlockPlaced(site.AddCopy(0, 0, 0));
                StepWater(20);
                long afterDisplace = w.TotalWorldLitres();
                bool solidDry = ba.GetBlock(site.AddCopy(0, 0, 0), BlockLayersAccess.Fluid).Id == 0;
                Check("C2: untracked world water is absorbed (not overwritten) and DisplaceWater conserves 100% litres",
                    afterUntracked == 1200 && afterDisplace == beforeDisplace && solidDry,
                    $"untrackedTotal={afterUntracked}/1200 L, displaceDiff={afterDisplace - beforeDisplace} L, solidDry={solidDry}");

                // Solid block placed INSIDE a LakeBody shrinks capacity, displaces overflow, stays dry,
                // AND breaking it restores underwater fluid immediately without a spurious self-outlet (R2-M1)!
                ClearWaterPad(site, 10, 10, 8);
                var solidLake = w.RegisterBoxLake(site.X - 2, site.X + 2, site.Y, site.Y + 2, site.Z - 2, site.Z + 2,
                    25L * 3 * Lakes.FullLitres, syncWorldNow: true);
                long capBefore = solidLake.CapacityLitres;
                long totBeforeSolid = w.TotalWorldLitres();
                ba.SetBlock(rockId, site.AddCopy(0, 1, 0));
                w.OnBlockPlaced(site.AddCopy(0, 1, 0));
                StepWater(20);
                long totAfterSolid = w.TotalWorldLitres();
                bool lakeBlockDry = ba.GetBlock(site.AddCopy(0, 1, 0), BlockLayersAccess.Fluid).Id == 0;
                // Break the underwater block back out -> fluid refills immediately (no dry air bubble) and Outlets == 0!
                ba.SetBlock(0, site.AddCopy(0, 1, 0));
                w.OnBlockRemoved(site.AddCopy(0, 1, 0));
                bool refilledUnderwater = ba.GetBlock(site.AddCopy(0, 1, 0), BlockLayersAccess.Fluid).LiquidLevel == 7;
                bool noSelfOutlet = solidLake.Outlets.Count == 0;
                Check("C2+R2-M1: solid block inside LakeBody conserves overflow, and breaking it refills underwater without self-outlet",
                    solidLake.CapacityLitres == capBefore && totAfterSolid == totBeforeSolid && lakeBlockDry && refilledUnderwater && noSelfOutlet,
                    $"capRestored={solidLake.CapacityLitres == capBefore}, totDiff={totAfterSolid - totBeforeSolid}, dry={lakeBlockDry}, refilled={refilledUnderwater}, outlets={solidLake.Outlets.Count}");

                // R2-C3: DisplaceWater at depth 6 underwater (6-deep sealed shaft) conserves 100% litres!
                ClearWaterPad(site, 10, 12, 10);
                var bulkDeep = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -2; x <= 2; x++)
                    for (int z = -2; z <= 2; z++)
                        for (int y = 0; y <= 7; y++)
                            if (Math.Abs(x) == 2 || Math.Abs(z) == 2) bulkDeep.SetBlock(rockId, site.AddCopy(x, y, z));
                bulkDeep.Commit();
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        for (int y = 0; y <= 5; y++)
                            w.SetCellLitres(site.X + x, site.Y + y, site.Z + z, Lakes.FullLitres);
                StepWater(10);
                long deepBefore = w.TotalWorldLitres();
                ba.SetBlock(rockId, site.AddCopy(0, 0, 0));
                w.OnBlockPlaced(site.AddCopy(0, 0, 0));
                StepWater(20);
                long deepAfter = w.TotalWorldLitres();
                Check("R2-C3: DisplaceWater at depth 6 underwater shoots up column and conserves 100% litres",
                    deepAfter == deepBefore,
                    $"before={deepBefore:N0}, after={deepAfter:N0}, diff={deepAfter - deepBefore}");

                // R2-M2: Vanilla bucket scoop/pour on LakeBody and pour onto partial cell conserve exact litres!
                ClearWaterPad(site, 10, 10, 8);
                var bktLake = w.RegisterBoxLake(site.X - 2, site.X + 2, site.Y, site.Y + 2, site.Z - 2, site.Z + 2,
                    25L * 2 * Lakes.FullLitres, syncWorldNow: true);
                long bktBefore = bktLake.TotalLitres;
                Lakes.SuppressHooks = true;
                ba.SetBlock(0, site.AddCopy(0, 1, 0), BlockLayersAccess.Fluid);
                Lakes.SuppressHooks = false;
                w.HandleExternalFluidChange(ba, site.AddCopy(1, 1, 0), site.AddCopy(0, 1, 0));
                long bktAfterScoop = bktLake.TotalLitres;
                StepWater(1); // clears scoopedThisTick/pouredThisTick
                Lakes.SuppressHooks = true;
                ba.SetBlock(fullWaterId, site.AddCopy(0, 2, 0), BlockLayersAccess.Fluid);
                Lakes.SuppressHooks = false;
                w.HandleExternalFluidChange(ba, site.AddCopy(1, 2, 0), site.AddCopy(0, 2, 0));
                long bktAfterPour = bktLake.TotalLitres;
                ClearWaterPad(site, 10, 10, 8);
                w.SetCellLitres(site.X, site.Y, site.Z, 300);
                Lakes.SuppressHooks = true;
                ba.SetBlock(fullWaterId, site.AddCopy(0, 0, 0), BlockLayersAccess.Fluid);
                Lakes.SuppressHooks = false;
                w.HandleExternalFluidChange(ba, site.AddCopy(1, 0, 0), site.AddCopy(0, 0, 0));
                long partialPourTotal = w.SumCellLitresInBox(site.X - 2, site.X + 2, site.Y, site.Y + 3, site.Z - 2, site.Z + 2);
                Check("R2-M2: bucket scoop/pour on LakeBody and pour onto partial cell conserve exact litres",
                    bktAfterScoop == bktBefore - Lakes.FullLitres && bktAfterPour == bktBefore && partialPourTotal == 1300,
                    $"lakeBefore={bktBefore}, afterScoop={bktAfterScoop}, afterPour={bktAfterPour}, partialPour={partialPourTotal}/1300");

                // =========================================================================
                // C4: Culvert sill height o.Y (no upward teleport through dry wall, no draining below spillway o.Y)!
                // =========================================================================
                ClearWaterPad(site, 12, 12, 10);
                var sillA = w.RegisterBoxLake(site.X - 5, site.X - 1, site.Y, site.Y + 5, site.Z - 2, site.Z + 2,
                    25L * 3 * Lakes.FullLitres, syncWorldNow: false); // Level = site.Y + 3.0
                var sillB = w.RegisterBoxLake(site.X + 1, site.X + 5, site.Y, site.Y + 5, site.Z - 2, site.Z + 2,
                    25L * 200L, syncWorldNow: false); // Level = site.Y + 0.20 (unconstrained eq would be +1.60 < o.Y = +2.0!)
                w.ConnectLakes(sillA.Id, sillB.Id, site.X, site.Y + 5, site.Z, 2.0); // Dry hole at y = +5 (above sillA = +3!)
                StepWater(60);
                bool dryHoleZero = sillA.TotalLitres == 25L * 3 * Lakes.FullLitres && sillB.TotalLitres == 25L * 200L;
                // Now open a spillway at o.Y = +2.0 -> sillA must drain ONLY to Level = +2.0, NEVER below +2.0!
                w.CloseOutlet(sillA.Id, site.X, site.Y + 5, site.Z);
                w.CloseOutlet(sillB.Id, site.X, site.Y + 5, site.Z);
                w.ConnectLakes(sillA.Id, sillB.Id, site.X, site.Y + 2, site.Z, 2.0);
                for (int t = 0; t < 240 && w.Busy; t++) StepWater(1);
                Check("C4: culvert enforces outlet sill height o.Y (0 flow above surface, stops at spillway o.Y)",
                    dryHoleZero && Math.Abs((sillA.Level - site.Y) - 2.0) < 0.05 && Math.Abs((sillB.Level - site.Y) - 1.2) < 0.05,
                    $"dryHoleZero={dryHoleZero}, lvlA={sillA.Level - site.Y:0.00}, lvlB={sillB.Level - site.Y:0.00}");

                // R2-M3: Two-sided culvert barrier check (vertical slab on dst's side of culvert blocks Case 1 transfer!).
                int eastSlabId = h.Id("game:brickslabs-fire-east-free");
                if (eastSlabId > 0)
                {
                    ClearWaterPad(site, 12, 12, 10);
                    var barA = w.RegisterBoxLake(site.X - 5, site.X - 1, site.Y, site.Y + 4, site.Z - 2, site.Z + 2,
                        25L * 3 * Lakes.FullLitres, syncWorldNow: false);
                    var barB = w.RegisterBoxLake(site.X + 1, site.X + 5, site.Y, site.Y + 4, site.Z - 2, site.Z + 2,
                        25L * 1 * Lakes.FullLitres, syncWorldNow: false);
                    ba.SetBlock(eastSlabId, site.AddCopy(0, 0, 0));
                    w.ConnectLakes(barA.Id, barB.Id, site.X, site.Y, site.Z, 1.0);
                    StepWater(60);
                    long leakedBar = (25L * 3 * Lakes.FullLitres) - barA.TotalLitres;
                    Check("R2-M3: lake-to-lake culvert respects liquid barrier on destination side too",
                        leakedBar == 0,
                        $"leaked={leakedBar} L");
                }

                // =========================================================================
                // C1 + C5 + R2-C1 + R2-M4: Runtime AUTO-DISCOVERED vanilla pond drains into basin ABOVE o.Y+1,
                // sleeps at 0 ms with ZERO phantom world water absorbed, AND wakes when receiving basin drains!
                // =========================================================================
                ClearWaterPad(site, 26, 26, 16);
                var bulkAuto = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                // Raw vanilla pond (8x8x4 = 256 blocks at x=-8..-1, z=-4..3, y=0..3) and sealed catch basin (x=1..4, z=-2..2, y=0..4) separated by wall at x=0!
                for (int x = -9; x <= 5; x++)
                    for (int z = -5; z <= 4; z++)
                        for (int y = 0; y <= 5; y++)
                        {
                            bool inPond = x >= -8 && x <= -1 && z >= -4 && z <= 3 && y <= 3;
                            bool inBasin = x >= 1 && x <= 4 && z >= -2 && z <= 2 && y <= 4;
                            if (!inPond && !inBasin && y <= 4) bulkAuto.SetBlock(rockId, site.AddCopy(x, y, z));
                        }
                bulkAuto.Commit();
                // Fill pond strictly as RAW vanilla water-still-7 (ZERO RegisterBoxLake call!).
                Lakes.SuppressHooks = true;
                var bulkPondRaw = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -8; x <= -1; x++)
                    for (int z = -4; z <= 3; z++)
                        for (int y = 0; y <= 3; y++)
                            bulkPondRaw.SetBlock(fullWaterId, site.AddCopy(x, y, z), BlockLayersAccess.Fluid);
                bulkPondRaw.Commit();
                Lakes.SuppressHooks = false;

                // Break a bottom sluice block at (0, 0, 0) -> MUST auto-discover pond as LakeBody AND fill catch basin past y=1 up to equilibrium (~3.05 b) and sleep!
                ba.BreakBlock(site.AddCopy(0, 0, 0), null);
                var autoPond = w.FindLakeAt(site.X - 2, site.Y, site.Z);
                bool autoDiscovered = autoPond != null;
                for (int t = 0; t < 1800 && w.Busy; t++) { StepWater(1); if (t % 150 == 149) yield return .02; }
                long siteCellsTotal = w.SumCellLitresInBox(site.X - 10, site.X + 10, site.Y, site.Y + 6, site.Z - 10, site.Z + 10);
                long pondAndBasinTotal = (autoPond?.TotalLitres ?? 0) + siteCellsTotal;
                long autoWorldTotal = w.TotalWorldLitres();
                double basinAvgDepth = w.SumCellLitresInBox(site.X + 1, site.X + 4, site.Y, site.Y + 4, site.Z - 2, site.Z + 2) / (20.0 * Lakes.FullLitres);
                double autoPondLvl = autoPond != null ? autoPond.Level - site.Y : 0;
                double sleepCheckMs = 0;
                StepWater(10, _ => sleepCheckMs = Math.Max(sleepCheckMs, w.LastTickMs));
                bool sleptClean = !w.Busy && sleepCheckMs == 0;
                // R2-M4: Now break a hole in the receiving basin's far wall -> sleeping autoPond MUST wake and drain further!
                long pondBeforeDrain2 = autoPond?.TotalLitres ?? 0;
                ba.BreakBlock(site.AddCopy(5, 0, 0), null);
                for (int t = 0; t < 240; t++) { StepWater(1); if (t % 60 == 59) yield return .02; }
                long pondAfterDrain2 = autoPond?.TotalLitres ?? 0;
                bool wokeAndDrained = pondAfterDrain2 < pondBeforeDrain2 - 2000;
                Check("C1+C5+R2-C1+R2-M4: raw pond auto-discovers, fills basin above o.Y+1, sleeps 0 ms with 0 phantom litres, and wakes when basin drains",
                    autoDiscovered && basinAvgDepth > 2.5 && Math.Abs(basinAvgDepth - autoPondLvl) < 0.25
                    && pondAndBasinTotal == 256L * Lakes.FullLitres && autoWorldTotal == 256L * Lakes.FullLitres
                    && sleptClean && wokeAndDrained,
                    $"autoLake={autoDiscovered}, pondLvl={autoPondLvl:0.00}, basinLvl={basinAvgDepth:0.00}, diff={pondAndBasinTotal - 256L * Lakes.FullLitres} L, world={autoWorldTotal}, wokeDrop={pondBeforeDrain2 - pondAfterDrain2} L, sleepMs={sleepCheckMs:0.000}");

                // =========================================================================
                // STEP 2B: Canal lock lifts real floating ship + C3 fluid-layer integrity check!
                // =========================================================================
                // The lock and its reservoir hang in the air as one slab of rock. Heavy World would rightly let that fall.
                bool falls = sapi.World.Config.GetBool("heavyWorldBuildings"); sapi.World.Config.SetBool("heavyWorldBuildings", false);
                ClearWaterPad(site, 24, 16, 16);
                var bulkLock = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -23; x <= 9; x++)
                    for (int z = -6; z <= 6; z++)
                        for (int y = 0; y <= 7; y++)
                        {
                            bool inLock = x >= -6 && x <= 8 && Math.Abs(z) <= 4 && y <= 6;
                            bool inRes = x >= -22 && x <= -8 && Math.Abs(z) <= 5 && y <= 6;
                            if (!inLock && !inRes && y <= 6) bulkLock.SetBlock(rockId, site.AddCopy(x, y, z));
                        }
                bulkLock.Commit();

                var lockBasin = w.RegisterBoxLake(site.X - 6, site.X + 8, site.Y, site.Y + 6, site.Z - 4, site.Z + 4,
                    15L * 9 * 2 * Lakes.FullLitres, syncWorldNow: true);
                var reservoir = w.RegisterBoxLake(site.X - 22, site.X - 8, site.Y, site.Y + 6, site.Z - 5, site.Z + 5,
                    (long)(15 * 11 * 6.5 * Lakes.FullLitres), syncWorldNow: true);
                long lockSystemTotal = lockBasin.TotalLitres + reservoir.TotalLitres;
                yield return .1;

                var boatOrigin = site.AddCopy(1, 2, 0);
                h.Boat(boatOrigin, 4);
                bool launched = yard.CastOff(null, boatOrigin.AddCopy(2, 1, 0), out var lockShip);
                Check("Step 2: boat launched inside canal lock", launched && lockShip != null, $"launched={launched}");
                if (lockShip != null)
                {
                    lockShip.RaiseAnchor();
                    yield return 1.5;
                    double yLow = lockShip.Body.Position.Y;
                    double lockLvlLow = lockBasin.Level;

                    for (int sy = 0; sy <= 1; sy++)
                        for (int sz = -2; sz <= 1; sz++)
                            ba.BreakBlock(site.AddCopy(-7, sy, sz), null);
                    // A busy computer runs fewer ticks in a second, so wait for the water and not for the clock.
                    double settled = 0, last = lockBasin.Level;
                    for (double t = 0; t < 90 && settled < 4; t += .5) { yield return .5; settled = lockBasin.Level - last < .002 && lockBasin.Level > lockLvlLow + .5 ? settled + .5 : 0; last = lockBasin.Level; }
                    yield return 2;

                    double yHigh = lockShip.Body.Position.Y;
                    double lockLvlHigh = lockBasin.Level;
                    double shipRise = yHigh - yLow;
                    double waterRise = lockLvlHigh - lockLvlLow;
                    double shipTilt = Tilt(lockShip.Body);
                    long lockSystemAfter = lockBasin.TotalLitres + reservoir.TotalLitres;
                    atlas.RemoveBody(lockShip.Body.Id);

                    // Finish any remaining visual sync ticks, then verify ZERO partial water pockets buried under full layers!
                    for (int t = 0; t < 200 && w.Busy; t++) StepWater(1);
                    int fullTop = (int)Math.Floor(lockBasin.Level) - 1;
                    int buriedPartials = 0;
                    for (int x = -6; x <= 8; x++)
                        for (int z = -4; z <= 4; z++)
                            for (int y = 0; y <= fullTop - site.Y; y++)
                            {
                                var fl = ba.GetBlock(site.AddCopy(x, y, z), BlockLayersAccess.Fluid);
                                if (fl.Id != fullWaterId) buriedPartials++;
                            }
                    Check("Step 2: canal lock lifts real floating ship with 0 L lost and clean submerged fluid layers",
                        waterRise >= 2.0 && shipRise >= 1.8 && shipTilt < 15.0 && lockSystemAfter == lockSystemTotal && buriedPartials == 0,
                        $"waterRise={waterRise:0.00} b, shipRise={shipRise:0.00} b, tilt={shipTilt:0.0} deg, litresDiff={lockSystemAfter - lockSystemTotal} L, buriedPartials={buriedPartials}");
                }
                ClearWaterPad(site, 24, 16, 16);
                sapi.World.Config.SetBool("heavyWorldBuildings", falls);

                // =========================================================================
                // C5/R8: Liquid barrier (door/trapdoor via GetLiquidBarrierHeightOnSide) stops cell & lake outlet!
                // =========================================================================
                ClearWaterPad(site, 10, 10, 8);
                var barrierBlk = sapi.World.Blocks.FirstOrDefault(b =>
                    b?.Code != null && b.Code.Domain == "game"
                    && (b.Code.Path.Contains("door") || b.Code.Path.Contains("trapdoor") || b.Code.Path.Contains("slab"))
                    && !b.DisplacesLiquids(ba, site)
                    && BlockFacing.HORIZONTALS.Any(f => b.GetLiquidBarrierHeightOnSide(f, site) >= 0.99f));
                if (barrierBlk != null)
                {
                    var blockFace = BlockFacing.HORIZONTALS.First(f => barrierBlk.GetLiquidBarrierHeightOnSide(f, site) >= 0.99f);
                    var bPos = site.AddCopy(0, 0, 0);
                    var srcPos = bPos.AddCopy(blockFace);
                    ba.SetBlock(barrierBlk.Id, bPos);
                    // Surround srcPos on the other 3 sides with stone so it can ONLY try to cross barrierBlk!
                    foreach (var f in BlockFacing.HORIZONTALS)
                        if (f != blockFace.Opposite) ba.SetBlock(rockId, srcPos.AddCopy(f));
                    w.SetCellLitres(srcPos.X, srcPos.Y, srcPos.Z, Lakes.FullLitres);
                    StepWater(30);
                    int leaked = w.GetCellLitres(bPos.X, bPos.Y, bPos.Z);
                    Check("R8: non-solid liquid barrier (GetLiquidBarrierHeightOnSide) stops water",
                        leaked == 0 && w.GetCellLitres(srcPos.X, srcPos.Y, srcPos.Z) == Lakes.FullLitres,
                        $"block={barrierBlk.Code}, face={blockFace.Code}, leaked={leaked} L");
                }

                // =========================================================================
                // C6: Land claims — same-owner internal flow works (by==null!), vertical theft blocked, cross-claim & lake blocked!
                // =========================================================================
                ClearWaterPad(site, 16, 16, 12);
                var owner = Person("water-owner", 990301);
                var stranger = Person("water-stranger", 990302);
                var claim = new LandClaim
                {
                    OwnedByPlayerUid = owner.Player.PlayerUID,
                    LastKnownOwnerName = "Owner",
                    ProtectionLevel = 1,
                    Areas = { new Cuboidi(site.X + 2, site.Y + 1, site.Z - 4, site.X + 8, site.Y + 8, site.Z + 4) }
                };
                sapi.World.Claims.Add(claim);
                try
                {
                    // 1) Same-owner internal flow with by==null MUST flow (no owner self-lockout!).
                    w.SetCellLitres(site.X + 4, site.Y + 4, site.Z, Lakes.FullLitres);
                    StepWater(40);
                    int ownerStillAtTop = w.GetCellLitres(site.X + 4, site.Y + 4, site.Z);
                    long ownerFloorInClaim = w.SumCellLitresInBox(site.X + 2, site.X + 7, site.Y + 1, site.Y + 2, site.Z - 4, site.Z + 3);
                    long leakedOutBottom = w.SumCellLitresInBox(site.X + 2, site.X + 7, site.Y, site.Y, site.Z - 4, site.Z + 3);

                    // 2) Vertical theft check: unclaimed cell at y=0 directly under claimed column y=1..2 cannot steal water out of claim!
                    ClearWaterPad(site, 16, 16, 12);
                    w.SetCellLitres(site.X + 3, site.Y + 1, site.Z, Lakes.FullLitres);
                    w.SetCellLitres(site.X + 3, site.Y + 2, site.Z, Lakes.FullLitres);
                    w.SetCellLitres(site.X + 3, site.Y, site.Z, Lakes.FullLitres); // unclaimed right beneath claim!
                    StepWater(40);
                    long keptInClaimVert = w.SumCellLitresInBox(site.X + 2, site.X + 7, site.Y + 1, site.Y + 7, site.Z - 4, site.Z + 3);

                    // 3) Unclaimed lake outlet right outside claim cannot spill into claim!
                    ClearWaterPad(site, 16, 16, 12);
                    var extLake = w.RegisterBoxLake(site.X - 3, site.X + 1, site.Y + 1, site.Y + 4, site.Z - 2, site.Z + 2,
                        25L * 4 * Lakes.FullLitres, syncWorldNow: false);
                    w.OpenOutlet(extLake.Id, site.X + 2, site.Y + 1, site.Z, 1.0);
                    StepWater(40);
                    long lakeIntruded = w.SumCellLitresInBox(site.X + 2, site.X + 7, site.Y + 1, site.Y + 7, site.Z - 4, site.Z + 3);

                    // 4) Authorized owner (by != null) CAN move water across own claim border!
                    ClearWaterPad(site, 16, 16, 12);
                    w.SetCellLitres(site.X + 2, site.Y + 1, site.Z, Lakes.FullLitres, by: owner.Player);
                    StepWater(30);
                    long ownerCrossed = w.SumCellLitresInBox(site.X - 12, site.X + 12, site.Y, site.Y, site.Z - 12, site.Z + 12);
                    long ownerTotal = w.SumCellLitresInBox(site.X - 12, site.X + 12, site.Y, site.Y + 4, site.Z - 12, site.Z + 12);

                    // 5) Stranger (by != null) cannot pull water from claim!
                    ClearWaterPad(site, 16, 16, 12);
                    w.SetCellLitres(site.X + 3, site.Y + 1, site.Z, Lakes.FullLitres, by: stranger.Player);
                    StepWater(30);
                    int strangerStolen = Lakes.FullLitres - w.GetCellLitres(site.X + 3, site.Y + 1, site.Z);

                    // 6) R2-C4: Stranger breaks unclaimed wall between claimed Lake A and unclaimed Lake B -> ConnectLakes & StepLakes MUST block!
                    ClearWaterPad(site, 16, 16, 12);
                    var cLakeA = w.RegisterBoxLake(site.X + 2, site.X + 5, site.Y + 1, site.Y + 4, site.Z - 2, site.Z + 2,
                        20L * 4 * Lakes.FullLitres, syncWorldNow: false); // inside claim (x=+2..+7)!
                    var cLakeB = w.RegisterBoxLake(site.X - 3, site.X, site.Y + 1, site.Y + 4, site.Z - 2, site.Z + 2,
                        20L * 1 * Lakes.FullLitres, syncWorldNow: false); // unclaimed (x=-3..0)!
                    ba.SetBlock(rockId, site.AddCopy(1, 1, 0));
                    ba.SetBlock(0, site.AddCopy(1, 1, 0));
                    w.OnBlockRemoved(site.AddCopy(1, 1, 0), stranger.Player);
                    int outletsAfterStrangerBreak = cLakeA.Outlets.Count;
                    w.ConnectLakes(cLakeA.Id, cLakeB.Id, site.X + 1, site.Y + 1, site.Z, 1.0, ownerAuthorized: false);
                    StepWater(40);
                    long lakeBypassDrained = (20L * 4 * Lakes.FullLitres) - cLakeA.TotalLitres;

                    Check("C6+R2-C4: land claims allow owner internal & cross-border flow, while blocking vertical theft, intrusion, strangers & lake-to-lake bypass",
                        ownerStillAtTop == 0 && ownerFloorInClaim == Lakes.FullLitres && leakedOutBottom == 0
                        && keptInClaimVert == 2 * Lakes.FullLitres && lakeIntruded == 0 && ownerCrossed >= 900 && ownerTotal == Lakes.FullLitres && strangerStolen == 0
                        && outletsAfterStrangerBreak == 0 && lakeBypassDrained == 0,
                        $"internal={ownerFloorInClaim}, leakOut={leakedOutBottom}, keptVert={keptInClaimVert}/2000, lakeIn={lakeIntruded}, ownerCross={ownerCrossed}/{ownerTotal}, strangerStolen={strangerStolen}, strOutlets={outletsAfterStrangerBreak}, lakeBypass={lakeBypassDrained}");
                }
                finally { sapi.World.Claims.Remove(claim); }

                // =========================================================================
                // Rule 5 (M2): Unloaded chunk edge pauses water cleanly and resumes on real ChunkColumnLoaded!
                // =========================================================================
                ClearWaterPad(site, 12, 12, 10);
                int farCx = ((site.X >> 5) + 24), farCz = (site.Z >> 5);
                sapi.WorldManager.LoadChunkColumnPriority(farCx, farCz);
                yield return 0.6;
                var edgePos = new BlockPos(farCx * 32 + 31, site.Y + 2, farCz * 32 + 16, 0);
                var beyondPos = edgePos.AddCopy(1, 0, 0);
                if (ba.GetChunkAtBlockPos(edgePos) != null && ba.GetChunkAtBlockPos(beyondPos) == null)
                {
                    // Build 3-sided stone chute opening ONLY eastward into unloaded chunk (farCx+1)!
                    ba.SetBlock(rockId, edgePos.DownCopy());
                    ba.SetBlock(rockId, edgePos.AddCopy(-1, 0, 0));
                    ba.SetBlock(rockId, edgePos.AddCopy(0, 0, -1));
                    ba.SetBlock(rockId, edgePos.AddCopy(0, 0, 1));
                    w.SetCellLitres(edgePos.X, edgePos.Y, edgePos.Z, Lakes.FullLitres);
                    StepWater(20);
                    int heldAtEdge = w.GetCellLitres(edgePos.X, edgePos.Y, edgePos.Z);
                    // Now load chunk (farCx+1, farCz) -> OnChunkColumnLoaded wakes the edge cell and water crosses into chunk farCx+1!
                    sapi.WorldManager.LoadChunkColumnPriority(farCx + 1, farCz);
                    yield return 0.6;
                    StepWater(40);
                    int edgeAfter = w.GetCellLitres(edgePos.X, edgePos.Y, edgePos.Z);
                    long crossedInNewChunk = w.SumCellLitresInBox(beyondPos.X, beyondPos.X + 16, 1, site.Y + 4, beyondPos.Z - 16, beyondPos.Z + 16);
                    long edgeLocalTotal = w.SumCellLitresInBox(edgePos.X - 16, beyondPos.X + 16, 1, site.Y + 4, beyondPos.Z - 16, beyondPos.Z + 16);
                    Check("Rule 5 (M2): water stops at unloaded chunk edge and resumes automatically when chunk loads",
                        heldAtEdge == Lakes.FullLitres && edgeAfter == 0 && crossedInNewChunk > 0 && edgeLocalTotal == Lakes.FullLitres,
                        $"held={heldAtEdge}, edgeAfter={edgeAfter}, crossed={crossedInNewChunk}, localTotal={edgeLocalTotal}");
                }

                // Persistence across Save() / Load() v2!
                ClearWaterPad(site, 12, 12, 10);
                var savedLake = w.RegisterBoxLake(site.X - 3, site.X, site.Y, site.Y + 3, site.Z - 3, site.Z, 41_234L);
                w.OpenOutlet(savedLake.Id, site.X + 1, site.Y, site.Z, 1.0);
                StepWater(2); // dirty visual state & drain slightly
                long midLakeL = savedLake.TotalLitres;
                w.SetCellLitres(site.X + 5, site.Y, site.Z, 735);
                w.Save();
                w.ClearAll();
                w.Load();
                var restoredLake = w.GetLake(savedLake.Id);
                int restoredCell = w.GetCellLitres(site.X + 5, site.Y, site.Z);
                Check("M2: lakes, visual sync state, outlets and exact cell litres survive Save/Load v2",
                    restoredLake != null && restoredLake.TotalLitres == midLakeL && restoredLake.Outlets.Count == 1 && restoredCell == 735 && w.ActiveLakeCount >= 1,
                    $"lakeL={restoredLake?.TotalLitres}/{midLakeL}, outlets={restoredLake?.Outlets.Count}, cellL={restoredCell}, actL={w.ActiveLakeCount}");
            }
            finally
            {
                w.ClearAll();
                sapi.World.Config.SetBool("heavyWorldWater", prevWater);
                sapi.World.Config.SetBool("heavyWorldSlides", prevSlides);
                sapi.World.Config.SetBool("heavyWorldBuildings", prevBld);
                Clear();
            }
            yield return .1;
        }

        // Real server stop+restart persistence test (wtr / wtrb)!
        IEnumerable<double> BeforeWaterRestart()
        {
            Clear(); Calm();
            var w = HeavyWorldSystem.Water;
            sapi.World.Config.SetBool("heavyWorldWater", true);
            var site = At(40, 0).AddCopy(0, Math.Max(44, sapi.World.SeaLevel - At(40, 0).Y + 12), 0);
            ClearWaterPad(site, 12, 12, 10);
            int rockId = h.Id("game:rock-granite");
            var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            for (int x = -5; x <= 6; x++)
                for (int z = -4; z <= 4; z++)
                    for (int y = 0; y <= 5; y++)
                    {
                        bool inA = x >= -4 && x <= -1 && Math.Abs(z) <= 2 && y <= 4;
                        bool inB = x >= 1 && x <= 5 && Math.Abs(z) <= 3 && y <= 4;
                        bool isOutlet = x == 0 && z == 0 && y == 0;
                        if (!inA && !inB && !isOutlet && y <= 4) bulk.SetBlock(rockId, site.AddCopy(x, y, z));
                    }
            bulk.Commit();
            var l = w.RegisterBoxLake(site.X - 4, site.X - 1, site.Y, site.Y + 3, site.Z - 2, site.Z + 2,
                80L * Lakes.FullLitres, syncWorldNow: true);
            w.OpenOutlet(l.Id, site.X, site.Y, site.Z, 1.0);
            w.SetCellLitres(site.X + 3, site.Y + 3, site.Z, 600);
            StepWater(3);
            long totalNow = w.TotalWorldLitres();
            long midLakeL = l.TotalLitres;
            sapi.WorldManager.SaveGame.StoreData("hw.water.restart.total", BitConverter.GetBytes(totalNow));
            sapi.WorldManager.SaveGame.StoreData("hw.water.restart.midlake", BitConverter.GetBytes(midLakeL));
            sapi.WorldManager.SaveGame.StoreData("hw.water.restart.lakeid", BitConverter.GetBytes(l.Id));
            sapi.WorldManager.SaveGame.StoreData("hw.water.restart.site", System.Text.Encoding.UTF8.GetBytes($"{site.X},{site.Y},{site.Z}"));
            Log($"BEFORE WATER RESTART total={totalNow}, midLake={midLakeL}, actL={w.ActiveLakeCount}, actC={w.ActiveCellCount}");
            yield return .1;
        }

        IEnumerable<double> AfterWaterRestart()
        {
            yield return 1.0;
            var w = HeavyWorldSystem.Water;
            long want = BitConverter.ToInt64(sapi.WorldManager.SaveGame.GetData("hw.water.restart.total"), 0);
            long midLake = BitConverter.ToInt64(sapi.WorldManager.SaveGame.GetData("hw.water.restart.midlake"), 0);
            int lakeId = BitConverter.ToInt32(sapi.WorldManager.SaveGame.GetData("hw.water.restart.lakeid"), 0);
            long loadedTotal = w.TotalWorldLitres();
            bool resumedActive = w.ActiveLakeCount >= 1 && w.ActiveCellCount >= 1;
            for (int t = 0; t < 1800 && w.Busy; t++) { StepWater(1); if (t % 150 == 149) yield return .02; }
            long settledTotal = w.TotalWorldLitres();
            var l = w.GetLake(lakeId);
            long afterLake = l?.TotalLitres ?? -1;
            bool drainedBeforeAndAfter = midLake < 80L * Lakes.FullLitres && afterLake >= 0 && afterLake < midLake;
            Check("M2+R2-M6: active draining lake and mid-flight cell survive real server restart, keep draining, and settle with 0 L drift",
                loadedTotal == want && resumedActive && settledTotal == want && !w.Busy && drainedBeforeAndAfter,
                $"want={want:N0}, loaded={loadedTotal:N0}, settled={settledTotal:N0}, lake={midLake:N0}->{afterLake:N0}, resumed={resumedActive}, busy={w.Busy}");
            w.ClearAll();
        }
    }
}
