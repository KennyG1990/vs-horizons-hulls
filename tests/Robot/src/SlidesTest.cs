using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HeavyWorld;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>
    /// Comprehensive verification suite for vs-atlas-core#79 (Loose ground slides):
    /// - Old-world heavyWorldSlides guard
    /// - All 5 material repose slopes within 1 block over 10
    /// - Real grass-over-bare-soil and grown-tree root reinforcement
    /// - Retrogressive slumping from a single foot dig on already-settled steep sand & gravel banks
    /// - Cone formation and all exempt materials (packeddirt, farmland, stonepath, cob, rammed, rawclay, mudbrick)
    /// - Exact 0-block conservation over 10,000+ moves
    /// - CRITICAL-1 integration with heavyWorldBuildings=true: dirt hut stands, dune tunnel slides (no rigid sand bodies),
    ///   10-digger desert stays under 0.3 ms/tick, and crafted wooden house undermined by sliding sand collapses cleanly!
    /// - CRITICAL-4/5 protections: solid roof/wall barrier against Path 2b, living leaf preservation,
    ///   water-adjacent mud vs lava non-soak, and TryFalling non-BreakBlock wake!
    /// - Land claims with by==null AND by!=null (owner vs neighbor claim; stranger outside cannot pull claimed sand)
    /// - Sky-exposure rain soaking (roofed soil stays dry, exposed turns to mud) + Save/Load stamped & stale pruning
    /// - Per-cluster simultaneous slides (2 distant sites push own crates, middle bystander untouched),
    ///   entity bruising cooldown (survives instead of instant-kill), and overhead flying body untouched!
    /// </summary>
    public sealed partial class Robot
    {
        void StepSlides(int ticks, Action<int> each = null, bool withBuildings = false)
        {
            var g = HeavyWorldSystem.Ground;
            var st = HeavyWorldSystem.Structures;
            for (int i = 0; i < ticks; i++)
            {
                each?.Invoke(i);
                if (withBuildings) st?.Tick(0.05f);
                g?.Tick(0.05f);
            }
        }

        void ClearSlidePad(BlockPos origin, int halfX = 22, int halfZ = 22, int height = 28)
        {
            // Flush any leftover queued slides from a prior scenario via the official world-config toggle off/on.
            bool wasOn = sapi.World.Config.GetBool("heavyWorldSlides");
            if (wasOn)
            {
                sapi.World.Config.SetBool("heavyWorldSlides", false);
                HeavyWorldSystem.Ground?.Tick(0.05f);
                sapi.World.Config.SetBool("heavyWorldSlides", true);
            }
            var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            int rock = h.Id("game:rock-granite");
            var p = new BlockPos(0);
            for (int x = -halfX; x <= halfX; x++)
                for (int z = -halfZ; z <= halfZ; z++)
                    for (int y = -2; y < height; y++)
                    {
                        p.Set(origin.X + x, origin.Y + y, origin.Z + z);
                        ba.SetBlock(y < 0 ? rock : 0, p);
                        ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                    }
            ba.Commit();
            foreach (var e in sapi.World.LoadedEntities.Values.OfType<EntityItem>().ToList()) e.Die();
            foreach (var b in atlas.GetAllBodies().Where(Buildings.IsBuilding).ToList()) atlas.RemoveBody(b.Id);
        }

        int ColumnTop(BlockPos origin, int x, int z, int maxY, int targetId)
        {
            var ba = sapi.World.BlockAccessor;
            for (int y = maxY; y >= 0; y--)
                if (ba.GetBlock(origin.AddCopy(x, y, z), BlockLayersAccess.Solid).Id == targetId) return y;
            return -1;
        }

        int ColumnTopAny(BlockPos origin, int x, int z, int maxY, params int[] targetIds)
        {
            var ba = sapi.World.BlockAccessor;
            for (int y = maxY; y >= 0; y--)
            {
                int id = ba.GetBlock(origin.AddCopy(x, y, z), BlockLayersAccess.Solid).Id;
                if (Array.IndexOf(targetIds, id) >= 0) return y;
            }
            return -1;
        }

        IEnumerable<double> SlidesTests()
        {
            Clear(); Calm();
            var g = HeavyWorldSystem.Ground;
            var st = HeavyWorldSystem.Structures;
            Check("HeavyWorld Slides system loaded", g != null && st != null, $"ground={g != null}, structures={st != null}");
            if (g == null || st == null) yield break;

            var ba = sapi.World.BlockAccessor;
            bool prevSlides = sapi.World.Config.GetBool("heavyWorldSlides");
            bool prevBld = sapi.World.Config.GetBool("heavyWorldBuildings");
            var site = At(40, 0).AddCopy(0, 44, 0);

            try
            {
                // Keep heavyWorldBuildings ON by default across real-world scenarios (proves CRITICAL-1 fixed!).
                sapi.World.Config.SetBool("heavyWorldBuildings", true);

                // 0. World-config guard: disabled in old worlds until enabled.
                ClearSlidePad(site, 16, 16, 24);
                sapi.World.Config.SetBool("heavyWorldSlides", false);
                g.SetRainHours(0);
                int sandId = h.Id("game:sand-granite");
                int gravelId = h.Id("game:gravel-granite");
                int soilId = h.Id("game:soil-medium-none");
                int grassId = h.Id("game:soil-medium-normal");
                int rockId = h.Id("game:rock-granite");
                int plankId = h.Id("game:planks-oak-ud");

                for (int y = 0; y < 8; y++) ba.SetBlock(sandId, site.AddCopy(0, y, 0));
                g.Wake(site.AddCopy(0, 7, 0), 2);
                StepSlides(40);
                Check("off in old worlds until switched on",
                    ba.GetBlock(site.AddCopy(0, 7, 0)).Id == sandId && g.LastTickMs == 0 && !g.Busy,
                    $"topPresent={ba.GetBlock(site.AddCopy(0, 7, 0)).Id == sandId}, ms={g.LastTickMs:0.000}, busy={g.Busy}");

                sapi.World.Config.SetBool("heavyWorldSlides", true);
                yield return .05;

                // 1. All 5 material repose angles within 1.0 block over 10 blocks!
                var slopeTests = new (string Name, string Code, double RainH, int WallH, double ExpectedOver10)[]
                {
                    ("Dry sand (34 deg, 2/3)", "game:sand-granite", 0, 14, 20.0 / 3.0),
                    ("Gravel (38 deg, 4/5)", "game:gravel-granite", 0, 14, 40.0 / 5.0),
                    ("Bare soil (45 deg, 1/1)", "game:soil-medium-none", 0, 16, 10.0),
                    ("Grass & roots (60 deg, 9/5)", "game:soil-medium-normal", 0, 22, 17.32),
                    ("Soaked soil/mud (20 deg, 2/5)", "game:soil-medium-none", 72, 10, 10.0 / 3.0),
                };

                bool allSlopesOk = true;
                var slopeReport = new List<string>();
                foreach (var stSpec in slopeTests)
                {
                    ClearSlidePad(site, 24, 6, 26);
                    g.SetRainHours(stSpec.RainH);
                    int matId = h.Id(stSpec.Code);
                    var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    for (int x = -13; x <= 22; x++)
                        for (int y = 0; y <= stSpec.WallH + 2; y++)
                        {
                            bulk.SetBlock(rockId, site.AddCopy(x, y, -1));
                            bulk.SetBlock(rockId, site.AddCopy(x, y, 1));
                            if (x == -13) bulk.SetBlock(rockId, site.AddCopy(x, y, 0));
                        }
                    for (int x = -12; x <= 0; x++)
                        for (int y = 0; y < stSpec.WallH; y++)
                            bulk.SetBlock(matId, site.AddCopy(x, y, 0));
                    bulk.Commit();

                    for (int x = -12; x <= 0; x++)
                        for (int y = 0; y < stSpec.WallH; y++)
                            g.Wake(site.AddCopy(x, y, 0));

                    int settleTicks = 0;
                    while (g.Busy && settleTicks < 600)
                    {
                        StepSlides(1);
                        settleTicks++;
                    }

                    int toe = -12;
                    for (int x = 22; x >= -12; x--)
                        if (ColumnTop(site, x, 0, stSpec.WallH + 2, matId) >= 0) { toe = x; break; }
                    int span = Math.Min(10, toe - (-12));
                    int crestX = toe - span;
                    while (crestX > -12 && ColumnTop(site, crestX - 1, 0, stSpec.WallH + 2, matId) > ColumnTop(site, crestX, 0, stSpec.WallH + 2, matId))
                        crestX--;
                    int run = Math.Min(10, toe - crestX);
                    int hTop = ColumnTop(site, toe - run, 0, stSpec.WallH + 2, matId);
                    int hFoot = ColumnTop(site, toe, 0, stSpec.WallH + 2, matId);
                    double riseOver10 = run > 0 ? (double)(hTop - hFoot) / run * 10.0 : 0;
                    double err = Math.Abs(riseOver10 - stSpec.ExpectedOver10);
                    bool ok = run >= 4 && err <= 1.05;
                    allSlopesOk &= ok;
                    slopeReport.Add($"{stSpec.Name}: {riseOver10:0.0}/10 (want {stSpec.ExpectedOver10:0.0}, run={run}, ticks={settleTicks})");
                    yield return .02;
                }
                g.SetRainHours(0);
                Check("all 5 loose materials settle to their own repose slope within 1 block over 10",
                    allSlopesOk, $"{string.Join(" | ", slopeReport)}");

                // 1b. Grass-over-bare-soil and grown-tree root reinforcement hold steep banks (60 deg)!
                ClearSlidePad(site, 12, 6, 16);
                g.SetRainHours(0);
                // 3-high bank: 2 layers bare soil topped by 1 layer grass; check EffectiveMaterial & 60 deg hold vs 45 deg.
                for (int y = 0; y < 2; y++) ba.SetBlock(soilId, site.AddCopy(0, y, 0));
                ba.SetBlock(grassId, site.AddCopy(0, 2, 0));
                var matUnderGrass1 = g.EffectiveMaterial(ba, site.X, site.Y + 1, site.Z, ba.GetBlock(site.AddCopy(0, 1, 0)));
                var matUnderGrass2 = g.EffectiveMaterial(ba, site.X, site.Y, site.Z, ba.GetBlock(site.AddCopy(0, 0, 0)));
                // Also test grown tree log directly above bare soil (2 blocks deep).
                var grownLog = sapi.World.Blocks.FirstOrDefault(b => b != null && Tree.Grown(b));
                SlideMaterial matUnderTree = SlideMaterial.None;
                if (grownLog != null)
                {
                    ba.SetBlock(soilId, site.AddCopy(4, 0, 0));
                    ba.SetBlock(soilId, site.AddCopy(4, 1, 0));
                    ba.SetBlock(grownLog.Id, site.AddCopy(4, 2, 0));
                    matUnderTree = g.EffectiveMaterial(ba, site.X + 4, site.Y, site.Z, ba.GetBlock(site.AddCopy(4, 0, 0)));
                }
                // Grass-capped 3-high vertical bank: top is y=2, 1 block out is y=-1 -> drop=3 > MaxStep(2)? Wait: 2-high (y=0 soil, y=1 grass) holds vertical drop=2 <= Grass.MaxStep(2)!
                ba.SetBlock(0, site.AddCopy(0, 2, 0));
                ba.SetBlock(grassId, site.AddCopy(0, 1, 0));
                ba.SetBlock(soilId, site.AddCopy(0, 0, 0));
                g.Wake(site.AddCopy(0, 0, 0), 1);
                StepSlides(20);
                bool rootedHeld = ba.GetBlock(site.AddCopy(0, 1, 0)).Id == grassId && ba.GetBlock(site.AddCopy(0, 0, 0)).Id == soilId;
                Check("grass-over-bare-soil and grown-tree roots reinforce soil below to 60 deg",
                    matUnderGrass1 == SlideMaterial.Grass && matUnderGrass2 == SlideMaterial.Grass && matUnderTree == SlideMaterial.Grass && rootedHeld,
                    $"underGrass1={matUnderGrass1}, underGrass2={matUnderGrass2}, underTree={matUnderTree} ({grownLog?.Code}), rooted2HighHeld={rootedHeld}");

                // 1c. CRITICAL-3: Retrogressive slumping from a SINGLE foot dig on already-settled steep sand & gravel banks!
                ClearSlidePad(site, 16, 6, 16);
                // Side-walled 1D flume at z=0 with rock at z=±1 and back wall at x=-1.
                for (int x = -1; x <= 10; x++)
                    for (int y = 0; y < 8; y++)
                    {
                        ba.SetBlock(rockId, site.AddCopy(x, y, -1));
                        ba.SetBlock(rockId, site.AddCopy(x, y, 1));
                        if (x == -1) ba.SetBlock(rockId, site.AddCopy(x, y, 0));
                    }
                // Reviewer counterexample 1 — Sand (2/3): H = [4, 3, 2, 2] -> heights (y=0..h-1): x=0:4, x=1:3, x=2:2, x=3:2.
                int[] sandH = { 4, 3, 2, 2 };
                for (int x = 0; x < sandH.Length; x++)
                    for (int y = 0; y < sandH[x]; y++)
                        ba.SetBlock(sandId, site.AddCopy(x, y, 0));
                // Single foot dig at x=3, y=1 (top of column 3) -> leaves [4, 3, 2, 1], crest at (0, 3) MUST wake and slide!
                ba.BreakBlock(site.AddCopy(3, 1, 0), null);
                StepSlides(40);
                int sandCrestAfter = ColumnTop(site, 0, 0, 8, sandId) + 1;

                // Reviewer counterexample 2 — Gravel (4/5): H = [6, 5, 4, 3, 2, 2] -> single foot dig at (5, 1) MUST wake (0, 5)!
                ClearSlidePad(site, 16, 6, 16);
                for (int x = -1; x <= 12; x++)
                    for (int y = 0; y < 10; y++)
                    {
                        ba.SetBlock(rockId, site.AddCopy(x, y, -1));
                        ba.SetBlock(rockId, site.AddCopy(x, y, 1));
                        if (x == -1) ba.SetBlock(rockId, site.AddCopy(x, y, 0));
                    }
                int[] gravH = { 6, 5, 4, 3, 2, 2 };
                for (int x = 0; x < gravH.Length; x++)
                    for (int y = 0; y < gravH[x]; y++)
                        ba.SetBlock(gravelId, site.AddCopy(x, y, 0));
                ba.BreakBlock(site.AddCopy(5, 1, 0), null);
                StepSlides(60);
                int gravCrestAfter = ColumnTop(site, 0, 0, 10, gravelId) + 1;
                Check("single foot dig triggers retrogressive slump on steep sand (2/3) & gravel (4/5) banks",
                    sandCrestAfter < 4 && gravCrestAfter < 6,
                    $"sandCrest={sandCrestAfter}/4, gravelCrest={gravCrestAfter}/6");

                // 1d. Gravel tipped into one spot makes a round cone, AND all exempt materials stay vertical!
                ClearSlidePad(site, 16, 16, 24);
                for (int i = 0; i < 64; i++)
                {
                    int topY = ColumnTop(site, 0, 0, 20, gravelId) + 1;
                    ba.SetBlock(gravelId, site.AddCopy(0, topY, 0));
                    g.OnPlaced(site.AddCopy(0, topY, 0));
                    StepSlides(8);
                }
                while (g.Busy) StepSlides(1);
                int coneH = ColumnTop(site, 0, 0, 20, gravelId) + 1;
                int coneSpread = 0;
                for (int r = 1; r <= 10; r++)
                    if (ColumnTop(site, r, 0, 20, gravelId) >= 0) coneSpread = r;

                var exemptPrefixes = new[] { "packeddirt", "farmland-", "stonepath", "cob", "rammed", "rawclay-", "mudbrick" };
                var exemptChecked = new List<string>();
                bool allExemptStood = true;
                int exX = 8;
                foreach (var pref in exemptPrefixes)
                {
                    var blk = sapi.World.Blocks.FirstOrDefault(b => b != null && b.Id != 0 && b.Code?.Domain == "game" && b.Code.Path.StartsWith(pref, StringComparison.Ordinal) && (pref == "farmland-" || b.SideSolid.All));
                    if (blk == null) { exemptChecked.Add($"{pref}:MISSING"); allExemptStood = false; continue; }
                    bool unmanaged = !Slides.IsManaged(blk);
                    for (int y = 0; y < 5; y++) { ba.SetBlock(blk.Id, site.AddCopy(exX, y, 0)); g.OnPlaced(site.AddCopy(exX, y, 0)); g.Wake(site.AddCopy(exX, y, 0)); }
                    StepSlides(15);
                    bool stood = unmanaged && ba.GetBlock(site.AddCopy(exX, 4, 0), BlockLayersAccess.Solid).Id == blk.Id;
                    allExemptStood &= stood;
                    exemptChecked.Add($"{blk.Code.Path}:{stood}");
                    exX += 2;
                }
                Check("tipping gravel makes a cone and all 7 exempt earthen/crafted materials stay vertical",
                    coneH >= 3 && coneH <= 6 && coneSpread >= 2 && allExemptStood,
                    $"coneH={coneH}, spread={coneSpread} | {string.Join(", ", exemptChecked)}");

                // 2. Exact block conservation over 10,000+ block moves!
                ClearSlidePad(site, 24, 24, 26);
                var bulk2 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                int initialCount = 0;
                for (int x = -10; x <= 10; x++)
                    for (int z = -10; z <= 10; z++)
                        for (int y = 0; y < 12; y++)
                        {
                            bulk2.SetBlock((x + z) % 2 == 0 ? sandId : gravelId, site.AddCopy(x, y, z));
                            initialCount++;
                        }
                bulk2.Commit();
                long movesBefore = g.TotalMoved;
                for (int x = -10; x <= 10; x++)
                    for (int z = -10; z <= 10; z++)
                        for (int y = 0; y < 12; y++)
                            if (Math.Abs(x) >= 8 || Math.Abs(z) >= 8 || y >= 9)
                                g.Wake(site.AddCopy(x, y, z));
                int guardTicks = 0;
                while ((g.TotalMoved - movesBefore < 10000 || g.Busy) && guardTicks < 6000)
                {
                    StepSlides(5);
                    guardTicks += 5;
                    if (!g.Busy && g.TotalMoved - movesBefore < 10000)
                    {
                        var movedPool = new List<(int Id, BlockPos At)>();
                        for (int x = -22; x <= 22 && movedPool.Count < 80; x++)
                            for (int z = -22; z <= 22 && movedPool.Count < 80; z++)
                                for (int y = 0; y < 22 && movedPool.Count < 80; y++)
                                {
                                    var p = site.AddCopy(x, y, z);
                                    int id = ba.GetBlock(p, BlockLayersAccess.Solid).Id;
                                    if (id == sandId || id == gravelId)
                                    {
                                        if (ba.GetBlock(p.UpCopy(), BlockLayersAccess.Solid).Id == 0)
                                            movedPool.Add((id, p));
                                    }
                                }
                        Slides.SuppressHooks = true;
                        try
                        {
                            foreach (var (id, at) in movedPool)
                            {
                                ba.SetBlock(0, at);
                                int colTop = 0;
                                while (colTop < 24 && ba.GetBlock(site.AddCopy(0, colTop, 0)).Id != 0) colTop++;
                                if (colTop < 24)
                                {
                                    ba.SetBlock(id, site.AddCopy(0, colTop, 0));
                                    g.Wake(site.AddCopy(0, colTop, 0));
                                }
                                else ba.SetBlock(id, at);
                            }
                        }
                        finally { Slides.SuppressHooks = false; }
                    }
                    if (guardTicks % 200 == 0) yield return .02;
                }
                int afterCount = 0;
                for (int x = -24; x <= 24; x++)
                    for (int z = -24; z <= 24; z++)
                        for (int y = 0; y < 26; y++)
                        {
                            int id = ba.GetBlock(site.AddCopy(x, y, z), BlockLayersAccess.Solid).Id;
                            if (id == sandId || id == gravelId) afterCount++;
                        }
                long didMoves = g.TotalMoved - movesBefore;
                Check("exact 0-block conservation over 10,000+ slides",
                    didMoves >= 10000 && afterCount == initialCount,
                    $"moves={didMoves}, before={initialCount}, after={afterCount}, diff={afterCount - initialCount}");

                // 3. Digging a tunnel into a sand dune fills it up behind you WITH heavyWorldBuildings=true (0 rigid sand bodies)!
                ClearSlidePad(site, 14, 14, 18);
                var bulk3 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -6; x <= 6; x++)
                    for (int z = -6; z <= 6; z++)
                        for (int y = 0; y < 9; y++)
                            bulk3.SetBlock(sandId, site.AddCopy(x, y, z));
                bulk3.Commit();
                for (int x = -6; x <= -1; x++)
                {
                    ba.BreakBlock(site.AddCopy(x, 0, 0), null);
                    ba.BreakBlock(site.AddCopy(x, 1, 0), null);
                    StepSlides(6, withBuildings: true);
                }
                StepSlides(120, withBuildings: true);
                int filledTunnel = 0;
                for (int x = -5; x <= -1; x++)
                    if (ba.GetBlock(site.AddCopy(x, 0, 0), BlockLayersAccess.Solid).Id == sandId) filledTunnel++;
                int rigidSandBodies = atlas.GetAllBodies().Count(Buildings.IsBuilding);
                Check("digging a tunnel into a sand dune fills it up (with Buildings enabled, 0 rigid sand bodies)",
                    filledTunnel >= 4 && rigidSandBodies == 0,
                    $"filled={filledTunnel}/5, rigidSandBodies={rigidSandBodies}");

                // 3b. CRITICAL-1 integration: crafted wooden house built on a steep sand bank collapses via Buildings when sand slides out!
                ClearSlidePad(site, 16, 16, 20);
                var bulk3b = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                // 3x3 sand pillar/ledge at x=-1..1, z=-1..1, y=0..4; wooden 3x3 cabin roof/floor at y=5..6 on top!
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        for (int y = 0; y < 5; y++) bulk3b.SetBlock(sandId, site.AddCopy(x, y, z));
                        bulk3b.SetBlock(plankId, site.AddCopy(x, 5, z));
                        if (Math.Abs(x) == 1 || Math.Abs(z) == 1) bulk3b.SetBlock(plankId, site.AddCopy(x, 6, z));
                    }
                bulk3b.Commit();
                // Dig out the base of the sand mound and let slides undermine the cabin while Buildings ticks!
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        ba.BreakBlock(site.AddCopy(x, 0, z), null);
                int maxHouseBodies = 0;
                for (int t = 0; t < 160; t++)
                {
                    StepSlides(1, withBuildings: true);
                    maxHouseBodies = Math.Max(maxHouseBodies, atlas.GetAllBodies().Count(Buildings.IsBuilding));
                }
                int planksStillAtY5 = 0;
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        if (ba.GetBlock(site.AddCopy(x, 5, z), BlockLayersAccess.Solid).Id == plankId) planksStillAtY5++;
                Check("wooden house undermined by sliding sand collapses as a building",
                    maxHouseBodies >= 1 && planksStillAtY5 == 0,
                    $"houseBodies={maxHouseBodies}, planksRemainingAtY5={planksStillAtY5}/9");
                foreach (var b in atlas.GetAllBodies().Where(Buildings.IsBuilding).ToList()) atlas.RemoveBody(b.Id);

                // 4. Stamped dirt hut (5x5x3-high x 1 thick) survives a full week of rain WITH heavyWorldBuildings=true; 8-high dirt tower slumps!
                ClearSlidePad(site, 16, 16, 18);
                g.SetRainHours(0);
                var hutBlocks = new List<BlockPos>();
                for (int x = -2; x <= 2; x++)
                    for (int z = -2; z <= 2; z++)
                        for (int y = 0; y <= 2; y++)
                        {
                            bool wall = Math.Abs(x) == 2 || Math.Abs(z) == 2;
                            bool roof = y == 2;
                            bool door = x == 0 && z == 2 && y <= 1;
                            if ((wall || roof) && !door)
                            {
                                var p = site.AddCopy(x, y, z);
                                ba.SetBlock(soilId, p);
                                st.OnPlaced(p);
                                g.OnPlaced(p);
                                hutBlocks.Add(p);
                            }
                        }
                for (int y = 0; y < 8; y++)
                {
                    var p = site.AddCopy(8, y, 0);
                    ba.SetBlock(soilId, p);
                    st.OnPlaced(p);
                    g.OnPlaced(p);
                }
                g.SetRainHours(168);
                StepSlides(250, withBuildings: true);
                int hutIntact = hutBlocks.Count(p => ba.GetBlock(p, BlockLayersAccess.Solid).Id == soilId);
                int towerTop = ColumnTop(site, 8, 0, 12, soilId) + 1;
                int hutBodies = atlas.GetAllBodies().Count(Buildings.IsBuilding);
                g.SetRainHours(0);
                Check("3-high dirt hut stands through a week of rain (with Buildings ON) while 8-high tower slumps",
                    hutIntact == hutBlocks.Count && hutBodies == 0 && towerTop <= 5,
                    $"hutIntact={hutIntact}/{hutBlocks.Count}, hutBodies={hutBodies}, towerHeight={towerTop}/8");

                // 4b. CRITICAL-4A/4B/5 & MODERATE-2: solid roof barrier, leaf preservation, water vs lava soak, roofed rain protection, and TryFalling wake!
                ClearSlidePad(site, 16, 10, 20);
                // Solid stone roof barrier against Path 2b phase-through (exact reviewer counterexample).
                // Confine z = ±1 with stone walls; sand at (0,10), (1,9), (2,7); sealed stone room at x=3..4, roof at y=9, floor at y=6, walls at x=5.
                for (int x = -1; x <= 6; x++)
                    for (int y = 0; y <= 12; y++)
                    {
                        ba.SetBlock(rockId, site.AddCopy(x, y, -1));
                        ba.SetBlock(rockId, site.AddCopy(x, y, 1));
                        if (x == -1 || x == 5) ba.SetBlock(rockId, site.AddCopy(x, y, 0));
                    }
                for (int y = 0; y <= 10; y++) ba.SetBlock(y == 10 ? sandId : rockId, site.AddCopy(0, y, 0));
                for (int y = 0; y <= 9; y++) ba.SetBlock(rockId, site.AddCopy(1, y, 0));
                for (int y = 0; y <= 7; y++) ba.SetBlock(rockId, site.AddCopy(2, y, 0));
                for (int y = 0; y <= 6; y++) { ba.SetBlock(rockId, site.AddCopy(3, y, 0)); ba.SetBlock(rockId, site.AddCopy(4, y, 0)); }
                ba.SetBlock(rockId, site.AddCopy(3, 9, 0));
                ba.SetBlock(rockId, site.AddCopy(4, 9, 0));
                g.Wake(site.AddCopy(0, 10, 0));
                StepSlides(40);
                int sandInsideRoom = 0;
                for (int x = 3; x <= 4; x++)
                    for (int y = 7; y <= 8; y++)
                        if (ba.GetBlock(site.AddCopy(x, y, 0), BlockLayersAccess.Solid).Id == sandId) sandInsideRoom++;

                // Tree leaf preservation: leaves beside sliding sand must NOT be erased!
                var leafBlock = sapi.World.Blocks.FirstOrDefault(b => b != null && b.BlockMaterial == EnumBlockMaterial.Leaves && b.Code?.Path?.StartsWith("leaves-grown-") == true);
                bool leafPreserved = false;
                if (leafBlock != null)
                {
                    var leafPos = site.AddCopy(-6, 0, 5);
                    ba.SetBlock(leafBlock.Id, leafPos);
                    for (int y = 0; y < 6; y++) ba.SetBlock(sandId, site.AddCopy(-7, y, 5));
                    g.Wake(site.AddCopy(-7, 5, 5), 2);
                    StepSlides(60);
                    leafPreserved = ba.GetBlock(leafPos, BlockLayersAccess.Solid).Id == leafBlock.Id;
                }

                // Water-adjacent mud vs lava non-soak, plus roofed sky-exposure check!
                g.SetRainHours(0);
                int waterId = h.Id("game:water-still-7");
                int lavaId = h.Id("game:lava-still-7");
                var wetSoilPos = site.AddCopy(-10, 0, -5);
                ba.SetBlock(soilId, wetSoilPos);
                ba.SetBlock(waterId, site.AddCopy(-9, 0, -5), BlockLayersAccess.Fluid);
                var wetMat = g.EffectiveMaterial(ba, wetSoilPos.X, wetSoilPos.Y, wetSoilPos.Z, ba.GetBlock(wetSoilPos));

                var lavaSoilPos = site.AddCopy(-5, 0, -5);
                ba.SetBlock(soilId, lavaSoilPos);
                ba.SetBlock(lavaId, site.AddCopy(-4, 0, -5), BlockLayersAccess.Fluid);
                var lavaMat = g.EffectiveMaterial(ba, lavaSoilPos.X, lavaSoilPos.Y, lavaSoilPos.Z, ba.GetBlock(lavaSoilPos));

                // Roofed soil stays dry under RainHours=72, sky-exposed turns to mud!
                var roofSoilPos = site.AddCopy(10, 0, -5);
                var openSoilPos = site.AddCopy(14, 0, -5);
                ba.SetBlock(soilId, roofSoilPos);
                ba.SetBlock(rockId, site.AddCopy(10, 6, -5));
                ba.SetBlock(soilId, openSoilPos);
                g.SetRainHours(72);
                var roofMat = g.EffectiveMaterial(ba, roofSoilPos.X, roofSoilPos.Y, roofSoilPos.Z, ba.GetBlock(roofSoilPos));
                var openMat = g.EffectiveMaterial(ba, openSoilPos.X, openSoilPos.Y, openSoilPos.Z, ba.GetBlock(openSoilPos));
                g.SetRainHours(0);

                // CRITICAL-5: Non-BreakBlock removal (direct neighbour update simulating explosion/SetBlock -> TryFalling) wakes Slides & drops sand cleanly!
                var floatSandPos = site.AddCopy(12, 5, 5);
                ba.SetBlock(sandId, floatSandPos);
                var sandBlk = ba.GetBlock(floatSandPos);
                int fallCountBefore = sapi.World.LoadedEntities.Values.OfType<EntityBlockFalling>().Count();
                sandBlk.OnNeighbourBlockChange(sapi.World, floatSandPos, floatSandPos.DownCopy());
                StepSlides(20);
                int fallCountAfter = sapi.World.LoadedEntities.Values.OfType<EntityBlockFalling>().Count();
                bool droppedFromTryFalling = fallCountAfter == fallCountBefore
                    && ba.GetBlock(floatSandPos, BlockLayersAccess.Solid).Id == 0
                    && ba.GetBlock(site.AddCopy(12, 0, 5), BlockLayersAccess.Solid).Id == sandId;

                // CRITICAL-4B: Non-managed fragile cover (tallgrass) sitting on sliding sand gets neighbour update and does NOT float!
                var grassCover = sapi.World.Blocks.FirstOrDefault(b => b != null && b.Code?.Domain == "game" && b.Code.Path.StartsWith("tallgrass-short-free"));
                bool plantCleared = true;
                if (grassCover != null)
                {
                    var plantSand = site.AddCopy(12, 3, -5);
                    var plantPos = site.AddCopy(12, 4, -5);
                    ba.SetBlock(sandId, plantSand);
                    ba.SetBlock(grassCover.Id, plantPos);
                    g.Wake(plantSand);
                    StepSlides(20);
                    yield return .15;
                    plantCleared = ba.GetBlock(plantSand, BlockLayersAccess.Solid).Id == 0 && ba.GetBlock(plantPos, BlockLayersAccess.Solid).Id == 0;
                }

                Check("roof barrier, leaf preservation, plant drop, water-vs-lava soak, indoor rain shield, and TryFalling wake hold",
                    sandInsideRoom == 0 && leafPreserved && plantCleared && wetMat == SlideMaterial.Mud && lavaMat == SlideMaterial.Soil
                    && roofMat == SlideMaterial.Soil && openMat == SlideMaterial.Mud && droppedFromTryFalling,
                    $"inRoom={sandInsideRoom}, leaf={leafPreserved}, plantCleared={plantCleared}, wet={wetMat}, lava={lavaMat}, roof={roofMat}, open={openMat}, tryFall={droppedFromTryFalling}");

                // 5. World-generated steep hills sleep at 0.000 ms until disturbed!
                // (SuppressHooks mimics raw worldgen chunk placement, which does not fire player/neighbour update events.)
                ClearSlidePad(site, 14, 14, 18);
                Slides.SuppressHooks = true;
                Buildings.SuppressHooks = true;
                try
                {
                    var bulk5 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    for (int x = -4; x <= 0; x++)
                        for (int z = -4; z <= 4; z++)
                            for (int y = 0; y < 10; y++)
                                bulk5.SetBlock(sandId, site.AddCopy(x, y, z));
                    bulk5.Commit();
                }
                finally { Slides.SuppressHooks = false; Buildings.SuppressHooks = false; }
                long beforeRest = g.TotalMoved;
                double restMs = 0;
                StepSlides(30, _ => restMs = Math.Max(restMs, g.LastTickMs));
                bool sleptAtZero = g.TotalMoved == beforeRest && restMs == 0 && !g.Busy;
                ba.BreakBlock(site.AddCopy(0, 0, 0), null);
                StepSlides(40);
                bool wokeOnDig = g.TotalMoved > beforeRest;
                Check("world-generated hills rest at 0 ms until somebody digs",
                    sleptAtZero && wokeOnDig,
                    $"slept={sleptAtZero}, restMs={restMs:0.000}, movesAfterDig={g.TotalMoved - beforeRest}");

                // 6. Land claims hold: by==null AND by!=null (owner digs inside own claim & stops at neighbor's; stranger outside cannot pull claimed sand out)!
                ClearSlidePad(site, 18, 14, 18);
                var owner = Person("dune-owner", 990101);
                var stranger = Person("dune-stranger", 990102);
                var ownerClaim = new LandClaim
                {
                    OwnedByPlayerUid = owner.Player.PlayerUID,
                    LastKnownOwnerName = "Owner",
                    ProtectionLevel = 1,
                    Areas = { new Cuboidi(site.X - 8, site.Y - 2, site.Z - 6, site.X + 2, site.Y + 14, site.Z + 6) }
                };
                var neighborClaim = new LandClaim
                {
                    OwnedByPlayerUid = "neighbor-uid",
                    LastKnownOwnerName = "Neighbor",
                    ProtectionLevel = 1,
                    Areas = { new Cuboidi(site.X + 2, site.Y - 2, site.Z - 6, site.X + 12, site.Y + 14, site.Z + 6) }
                };
                sapi.World.Claims.Add(ownerClaim);
                sapi.World.Claims.Add(neighborClaim);
                try
                {
                    // 6a. Owner digs inside own claim: sand slides freely inside ownerClaim (x=-5..1) and stops at neighborClaim (x>=2)!
                    var bulk6a = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    for (int x = -5; x <= 1; x++)
                        for (int z = -2; z <= 2; z++)
                            for (int y = 0; y < 8; y++)
                                bulk6a.SetBlock(sandId, site.AddCopy(x, y, z));
                    bulk6a.Commit();
                    long mOwnerBefore = g.TotalMoved;
                    ba.SetBlock(0, site.AddCopy(-2, 0, 0));
                    g.OnRemoved(site.AddCopy(-2, 0, 0), sandId, owner.Player);
                    for (int z = -2; z <= 2; z++) for (int y = 0; y < 8; y++) g.Wake(site.AddCopy(1, y, z), 0, owner.Player);
                    StepSlides(120);
                    long ownerMoved = g.TotalMoved - mOwnerBefore;
                    int intrudedNeighbor = 0;
                    for (int x = 2; x <= 10; x++)
                        for (int z = -5; z <= 5; z++)
                            for (int y = 0; y < 12; y++)
                                if (ba.GetBlock(site.AddCopy(x, y, z), BlockLayersAccess.Solid).Id == sandId) intrudedNeighbor++;

                    // 6b. Stranger digs right outside ownerClaim (x = -9): CANNOT pull claimed sand out of ownerClaim!
                    ClearSlidePad(site, 18, 14, 18);
                    var bulk6b = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    int claimedSandBefore = 0;
                    for (int x = -8; x <= -4; x++)
                        for (int z = -2; z <= 2; z++)
                            for (int y = 0; y < 8; y++)
                            {
                                bulk6b.SetBlock(sandId, site.AddCopy(x, y, z));
                                claimedSandBefore++;
                            }
                    bulk6b.Commit();
                    g.OnRemoved(site.AddCopy(-9, 0, 0), sandId, stranger.Player);
                    for (int z = -2; z <= 2; z++) for (int y = 0; y < 8; y++) g.Wake(site.AddCopy(-8, y, z), 0, stranger.Player);
                    StepSlides(80);
                    int claimedSandAfter = 0;
                    for (int x = -8; x <= -4; x++)
                        for (int z = -2; z <= 2; z++)
                            for (int y = 0; y < 8; y++)
                                if (ba.GetBlock(site.AddCopy(x, y, z), BlockLayersAccess.Solid).Id == sandId) claimedSandAfter++;

                    Check("land claims hold for owner, neighbor, and stranger digging outside",
                        ownerMoved > 5 && intrudedNeighbor == 0 && claimedSandAfter == claimedSandBefore,
                        $"ownerMoved={ownerMoved}, intrudedNeighbor={intrudedNeighbor}, claimedKept={claimedSandAfter}/{claimedSandBefore}");
                }
                finally
                {
                    sapi.World.Claims.Remove(ownerClaim);
                    sapi.World.Claims.Remove(neighborClaim);
                }

                // 7. MODERATE-1: Two spatially separated slides push own crates independently, bystander in middle untouched,
                //    entity bruising has cooldown (survives!), overhead flying body untouched, and vanilla EntityBlockFalling suppressed!
                ClearSlidePad(site, 42, 12, 26);
                Slides.SuppressHooks = true;
                Buildings.SuppressHooks = true;
                try
                {
                    var bulk7 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                    foreach (int cx in new[] { -32, 32 })
                        for (int x = cx - 4; x <= cx; x++)
                            for (int z = -2; z <= 2; z++)
                                for (int y = 0; y < 10; y++)
                                    bulk7.SetBlock(sandId, site.AddCopy(x, y, z));
                    bulk7.Commit();
                }
                finally { Slides.SuppressHooks = false; Buildings.SuppressHooks = false; }

                var crateL = atlas.CreateBody("slide-crate-L", new Vec3d(site.X - 32 + 2.5, site.Y + 0.5, site.Z + 0.5));
                crateL.SetBlock(0, 0, 0, "game:planks-oak-ud");
                var crateR = atlas.CreateBody("slide-crate-R", new Vec3d(site.X + 32 + 2.5, site.Y + 0.5, site.Z + 0.5));
                crateR.SetBlock(0, 0, 0, "game:planks-oak-ud");
                var skyShip = atlas.CreateBody("slide-overhead-ship", new Vec3d(site.X - 32 + 1.5, site.Y + 22.0, site.Z + 0.5));
                skyShip.SetBlock(0, 0, 0, "game:planks-oak-ud");

                var wolfType = sapi.World.EntityTypes.First(t => t.Code.Path.StartsWith("wolf-"));
                var wolfHit = sapi.World.ClassRegistry.CreateEntity(wolfType);
                wolfHit.ServerPos.SetPos(site.X - 32 + 1.5, site.Y + 0.1, site.Z + 0.5);
                wolfHit.Pos.SetFrom(wolfHit.ServerPos);
                sapi.World.SpawnEntity(wolfHit);
                float hitHpStart = wolfHit.GetBehavior<EntityBehaviorHealth>()?.Health ?? 10f;

                var wolfMid = sapi.World.ClassRegistry.CreateEntity(wolfType);
                wolfMid.ServerPos.SetPos(site.X + 0.5, site.Y + 0.1, site.Z + 0.5);
                wolfMid.Pos.SetFrom(wolfMid.ServerPos);
                sapi.World.SpawnEntity(wolfMid);
                float midHpStart = wolfMid.GetBehavior<EntityBehaviorHealth>()?.Health ?? 10f;

                int fallingBefore = sapi.World.LoadedEntities.Values.OfType<EntityBlockFalling>().Count();
                double maxCrateL = 0, maxCrateR = 0, maxSkyV = 0, maxWolfMotion = 0;
                int maxVanillaFalling = 0;
                foreach (int cx in new[] { -32, 32 })
                {
                    ba.BreakBlock(site.AddCopy(cx, 0, 0), null);
                    for (int z = -2; z <= 2; z++) for (int y = 0; y < 10; y++) g.Wake(site.AddCopy(cx, y, z));
                }
                for (int i = 0; i < 60; i++)
                {
                    StepSlides(1);
                    maxCrateL = Math.Max(maxCrateL, crateL.LinearVelocity.Length());
                    maxCrateR = Math.Max(maxCrateR, crateR.LinearVelocity.Length());
                    maxSkyV = Math.Max(maxSkyV, skyShip.LinearVelocity.Length());
                    maxWolfMotion = Math.Max(maxWolfMotion, wolfHit.ServerPos.Motion.Length());
                    maxVanillaFalling = Math.Max(maxVanillaFalling, sapi.World.LoadedEntities.Values.OfType<EntityBlockFalling>().Count() - fallingBefore);
                }
                float hitHpEnd = wolfHit.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0f;
                float midHpEnd = wolfMid.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0f;
                bool wolfHitAlive = wolfHit.Alive;
                wolfHit.Die(EnumDespawnReason.Removed);
                wolfMid.Die(EnumDespawnReason.Removed);
                atlas.RemoveBody(crateL.Id);
                atlas.RemoveBody(crateR.Id);
                atlas.RemoveBody(skyShip.Id);
                Check("per-cluster slides push both distant crates, spare middle & overhead ship, respect damage cooldown, suppress vanilla falling",
                    maxCrateL > 0.05 && maxCrateR > 0.05 && maxSkyV < 1e-6 && maxWolfMotion > 0.02
                    && wolfHitAlive && hitHpEnd < hitHpStart && midHpEnd == midHpStart && maxVanillaFalling == 0,
                    $"crateL={maxCrateL:0.00}, crateR={maxCrateR:0.00}, skyV={maxSkyV:0.000}, wolfV={maxWolfMotion:0.000}, wolfHP={hitHpEnd:0.0}/{hitHpStart:0.0}, midHP={midHpEnd:0.0}/{midHpStart:0.0}, vanilla={maxVanillaFalling}");

                // 7b. Persistence of BOTH stamped dirt blocks AND RainHours across Save()/Load(), plus stale stamped pruning!
                ClearSlidePad(site, 10, 10, 10);
                var liveStamp = site.AddCopy(0, 0, 0);
                var staleStamp = site.AddCopy(2, 0, 0);
                ba.SetBlock(soilId, liveStamp);
                ba.SetBlock(rockId, staleStamp); // replaced with rock -> must be pruned on Save!
                g.SetRainHours(48);
                g.MarkStamped(liveStamp);
                g.MarkStamped(staleStamp);
                g.Save();
                // Wipe in-memory state via RainHours=0 and reload from SaveGame to prove BOTH survive persistence!
                g.SetRainHours(0);
                g.Load();
                bool liveKept = g.IsStampedBlock(liveStamp.X, liveStamp.Y, liveStamp.Z);
                bool stalePruned = !g.IsStampedBlock(staleStamp.X, staleStamp.Y, staleStamp.Z);
                Check("stamped huts & rain soak survive Save/Load and stale stamped entries are pruned",
                    Math.Abs(g.RainHours - 48) < 0.01 && g.IsSoaked && liveKept && stalePruned,
                    $"rainHours={g.RainHours:0.0}, soaked={g.IsSoaked}, liveStamped={liveKept}, stalePruned={stalePruned}, count={g.StampedCount}");
                g.SetRainHours(0);

                // 8. Performance: 10 people digging simultaneously in a desert WITH heavyWorldBuildings=true cost < 0.30 ms/tick!
                ClearSlidePad(site, 24, 24, 16);
                var bulk8 = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -20; x <= 20; x++)
                    for (int z = -20; z <= 20; z++)
                        for (int y = 0; y < 8; y++)
                            bulk8.SetBlock(sandId, site.AddCopy(x, y, z));
                bulk8.Commit();
                var diggers = new (int X, int Z)[]
                {
                    (-16, -12), (-8, -12), (0, -12), (8, -12), (16, -12),
                    (-16,  12), (-8,  12), (0,  12), (8,  12), (16,  12)
                };
                ba.BreakBlock(site.AddCopy(-16, 0, -12), null);
                StepSlides(5, withBuildings: true);
                var tickTimes = new List<double>(100);
                double maxBldMs = 0;
                long perfMovesBefore = g.TotalMoved;
                for (int t = 0; t < 100; t++)
                {
                    if (t % 5 == 0)
                    {
                        int step = t / 5;
                        foreach (var (dx, dz) in diggers)
                        {
                            int bx = dx + (step % 4) - 1;
                            int bz = dz + (step / 4) - 1;
                            ba.BreakBlock(site.AddCopy(bx, 0, bz), null);
                        }
                    }
                    StepSlides(1, withBuildings: true);
                    tickTimes.Add(g.LastTickMs);
                    maxBldMs = Math.Max(maxBldMs, st.LastSearchMs);
                    if (t % 25 == 24) yield return .02;
                }
                double meanMs = tickTimes.Average();
                tickTimes.Sort();
                double p95Ms = tickTimes[(int)(tickTimes.Count * 0.95)];
                long perfMoved = g.TotalMoved - perfMovesBefore;
                int perfBldBodies = atlas.GetAllBodies().Count(Buildings.IsBuilding);
                Check("10 people digging in a desert cost < 0.30 ms/tick (with Buildings ON, 0 rigid sand bodies)",
                    meanMs < 0.30 && perfMoved > 50 && perfBldBodies == 0,
                    $"mean={meanMs:0.000} ms/tick, p95={p95Ms:0.000} ms/tick, bldMax={maxBldMs:0.000} ms, moved={perfMoved}, queued={g.QueueCount}, bldBodies={perfBldBodies}");
            }
            finally
            {
                g.SetRainHours(0);
                sapi.World.Config.SetBool("heavyWorldSlides", prevSlides);
                sapi.World.Config.SetBool("heavyWorldBuildings", prevBld);
                Clear();
            }
            yield return .1;
        }
    }
}
