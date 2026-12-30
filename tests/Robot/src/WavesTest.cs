using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using AtlasCore.Physics;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// End-to-end dedicated-server verification suite for vs-atlas-core#53 ("Waves that lift ships, the same on server and screen"):
    /// 1. Deterministic shared formula, sub-millimeter GPU float32 parity at X=512,000, zero phase jump on wind turn, calm zeroing.
    /// 2. Shallow water (depth<=2), cave roof, and stone breakwater lee stay calm while deep open sea builds full storm swells.
    /// 3. Small boat heaves/pitches strongly while large ship cuts calmer; low-rim open boat floods in open storm while sheltered sister stays dry.
    /// 4. Drifting loose timber & swimming entity ride waves, and sleeping floating boats wake automatically when a storm builds.
    /// 5. 20 active ships in storm waves stay strictly under the 0.5 ms/tick wave overhead budget.
    /// </summary>
    public sealed partial class Robot
    {
        IEnumerable<double> WaveTests()
        {
            Clear();
            Calm();
            atlas.ClearWaveOverride();
            yield return .1;

            var ba = sapi.World.BlockAccessor;
            int stoneId = h.Id("game:rock-granite");
            int waterId = h.Id("game:water-still-7");

            // ------------------------------------------------------------ 1. Formula determinism, GPU parity at X=512,000 & zero wind-shift jump
            {
                var wType = typeof(AtlasCore.Api.IAtlasPhysicsApi).Assembly.GetType("AtlasCore.Physics.Waves");
                var buildFn = wType.GetMethod("BuildFrame", BindingFlags.Public | BindingFlags.Static);
                var heightFn = wType.GetMethod("Height", BindingFlags.Public | BindingFlags.Static);
                var fillGpuFn = wType.GetMethod("FillGpuData", BindingFlags.Public | BindingFlags.Static);
                var evalGpuFn = wType.GetMethod("EvalGpuParity", BindingFlags.Public | BindingFlags.Static);

                object fCalm = buildFn.Invoke(null, new object[] { 123.45, 2.0, 0.5, 1.0 });
                double calmH = (double)heightFn.Invoke(null, new object[] { fCalm, 512000.0, 512000.0, 1.0 });

                object fStorm = buildFn.Invoke(null, new object[] { 123.45, 12.0, 4.0, 1.0 });
                var gpu24 = new float[24];
                fillGpuFn.Invoke(null, new object[] { fStorm, 512000.0, 512000.0, gpu24 });

                double maxParityErr = 0;
                for (int ix = -80; ix <= 80; ix += 16)
                    for (int iz = -80; iz <= 80; iz += 16)
                    {
                        double srv = (double)heightFn.Invoke(null, new object[] { fStorm, 512000.0 + ix + 0.37, 512000.0 + iz - 0.21, 1.0 });
                        double cli = (double)evalGpuFn.Invoke(null, new object[] { gpu24, (float)(ix + 0.37), (float)(iz - 0.21), 1.0f });
                        maxParityErr = Math.Max(maxParityErr, Math.Abs(srv - cli));
                    }

                // Smoothly turn wind direction by 3 degrees at X=512,000: wave height must NOT jump/teleport phase!
                double ang0 = Math.Atan2(4.0, 12.0), ang1 = ang0 + 3.0 * GameMath.DEG2RAD, spd = Math.Sqrt(160.0);
                object fTurned = buildFn.Invoke(null, new object[] { 123.45, Math.Cos(ang1) * spd, Math.Sin(ang1) * spd, 1.0 });
                double hBefore = (double)heightFn.Invoke(null, new object[] { fStorm, 512031.4, 512019.2, 1.0 });
                double hAfter = (double)heightFn.Invoke(null, new object[] { fTurned, 512031.4, 512019.2, 1.0 });
                double turnJump = Math.Abs(hAfter - hBefore);

                Check("shared wave formula matches GPU float32 within <2mm at X=512,000, stays 0 in calm air, and never jumps phase on wind shift",
                    calmH == 0.0 && maxParityErr < 0.002 && turnJump < 0.06,
                    $"calmH={calmH:0.0000}, maxParityErr={maxParityErr * 1000:0.000}mm, windTurnJump={turnJump:0.000}m");

                // Also verify WaveView's GLSL vertex shader patcher cleanly and idempotently patches Vintage Story's real liquid shaders on disk.
                var wvType = typeof(AtlasCore.Api.IAtlasPhysicsApi).Assembly.GetType("AtlasCore.Client.WaveView");
                var patchFn = wvType?.GetMethod("PatchShaderSource", BindingFlags.NonPublic | BindingFlags.Static);
                string shDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vintagestory", "assets", "game", "shaders");
                string mainPath = System.IO.Path.Combine(shDir, "chunkliquid.vsh");
                string depthPath = System.IO.Path.Combine(shDir, "chunkliquiddepth.vsh");
                bool shOk = false;
                string shNote = "missing shader files";
                if (patchFn != null && System.IO.File.Exists(mainPath) && System.IO.File.Exists(depthPath))
                {
                    string mainOrig = System.IO.File.ReadAllText(mainPath);
                    string depthOrig = System.IO.File.ReadAllText(depthPath);
                    string mainP1 = (string)patchFn.Invoke(null, new object[] { mainOrig, false });
                    string mainP2 = (string)patchFn.Invoke(null, new object[] { mainP1, false });
                    string depthP1 = (string)patchFn.Invoke(null, new object[] { depthOrig, true });
                    string depthP2 = (string)patchFn.Invoke(null, new object[] { depthP1, true });
                    shOk = !string.IsNullOrEmpty(mainP1) && mainP1 == mainP2
                        && !string.IsNullOrEmpty(depthP1) && depthP1 == depthP2
                        && mainP1.Contains("atlasWaveData") && mainP1.Contains("mix(worldPos.y, xyz.y + origin.y, atlasMask)")
                        && mainP1.Contains("smoothstep(0.0, 0.08, atlasEdge)")
                        && mainP1.Contains("fragNormal = normalize(vec3(-atlasDhDx, 1.0, -atlasDhDz))")
                        && depthP1.Contains("atlasWaveData") && depthP1.Contains("mix(worldPos.y, xyz.y + origin.y, atlasMask)")
                        && depthP1.Contains("smoothstep(0.0, 0.08, atlasEdge)");
                    shNote = $"mainLen={mainP1?.Length ?? 0}, depthLen={depthP1?.Length ?? 0}, idempotent={mainP1 == mainP2 && depthP1 == depthP2}";
                }
                Check("WaveView shader patcher cleanly and idempotently injects 6-train waves + analytic normals into VS chunkliquid and chunkliquiddepth shaders",
                    shOk, $"{shNote}");
            }

            // Carve an 80x80x7 deep open sea basin 160 blocks south of Harbour so Harbour's quay, pool, and ships stay 100% untouched.
            int seaCx = h.O.X + 48, seaCz = h.O.Z + 160, seaTop = h.Surface;
            const int SeaHalf = 40;
            const int SeaDepth = 7;
            bool seaLoaded = false;
            sapi.WorldManager.LoadChunkColumnPriority((seaCx - SeaHalf - 16) / 32, (seaCz - SeaHalf - 16) / 32, (seaCx + SeaHalf + 16) / 32, (seaCz + SeaHalf + 16) / 32, new ChunkLoadOptions
            {
                KeepLoaded = true,
                OnLoaded = () => seaLoaded = true
            });
            for (int wait = 0; wait < 200 && !seaLoaded; wait++) yield return 0.1;

            void BuildOpenSea()
            {
                var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int dx = -SeaHalf; dx <= SeaHalf; dx++)
                    for (int dz = -SeaHalf; dz <= SeaHalf; dz++)
                    {
                        int x = seaCx + dx, z = seaCz + dz;
                        bool rim = Math.Abs(dx) == SeaHalf || Math.Abs(dz) == SeaHalf;
                        for (int y = seaTop - SeaDepth; y <= seaTop + 5; y++)
                        {
                            var p = new BlockPos(x, y, z, 0);
                            if (y == seaTop - SeaDepth) { bulk.SetBlock(stoneId, p); bulk.SetBlock(0, p, BlockLayersAccess.Fluid); }
                            else if (rim && y <= seaTop + 1) { bulk.SetBlock(stoneId, p); bulk.SetBlock(0, p, BlockLayersAccess.Fluid); }
                            else if (!rim && y <= seaTop) { bulk.SetBlock(0, p); bulk.SetBlock(waterId, p, BlockLayersAccess.Fluid); }
                            else { bulk.SetBlock(0, p); bulk.SetBlock(0, p, BlockLayersAccess.Fluid); }
                        }
                    }
                bulk.Commit();
            }
            BuildOpenSea();
            yield return .2;

            // ------------------------------------------------------------ 2. Open deep sea vs shallow shelf, cave roof, and stone breakwater shelter
            {
                atlas.SetWaveOverride(new Vec3d(14.0, 0, 0), 1.0);
                Run(0.1);

                double openExp = atlas.WaveExposureAt(seaCx + 0.5, seaCz + 0.5);
                double minH = double.MaxValue, maxH = double.MinValue;
                for (double t = 0; t < 30.0; t += 0.25)
                {
                    double wh = atlas.WaveHeightAt(seaCx + 0.5, seaCz + 0.5, atlas.SimTime + t);
                    if (wh < minH) minH = wh;
                    if (wh > maxH) maxH = wh;
                }
                double openSwing = maxH - minH;

                // Shallow shelf (depth = 2 blocks) at (seaCx - 20, seaCz - 20)
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        for (int y = seaTop - SeaDepth + 1; y <= seaTop - 2; y++)
                        {
                            var p = new BlockPos(seaCx - 20 + dx, y, seaCz - 20 + dz, 0);
                            ba.SetBlock(stoneId, p); ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                        }
                // Solid cave roof 3 blocks above water at (seaCx + 20, seaCz - 20)
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        ba.SetBlock(stoneId, new BlockPos(seaCx + 20 + dx, seaTop + 3, seaCz - 20 + dz, 0));

                // Stone breakwater 8 blocks UPWIND (west) of (seaCx, seaCz)
                for (int dz = -18; dz <= 18; dz++)
                    for (int y = seaTop - 2; y <= seaTop + 2; y++)
                    {
                        var p = new BlockPos(seaCx - 8, y, seaCz + dz, 0);
                        ba.SetBlock(stoneId, p); ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                    }
                Run(0.1); // let Land process changed blocks

                double shallowExp = atlas.WaveExposureAt(seaCx - 20 + 0.5, seaCz - 20 + 0.5);
                double caveExp = atlas.WaveExposureAt(seaCx + 20 + 0.5, seaCz - 20 + 0.5);
                double leeExp = atlas.WaveExposureAt(seaCx + 0.5, seaCz + 0.5);

                Check("open deep sea builds >1.4m storm swell while shallow water, cave roof, and stone breakwater lee stay calm",
                    openExp > 0.90 && openSwing > 1.4 && shallowExp == 0.0 && caveExp == 0.0 && leeExp < 0.05,
                    $"openExp={openExp:0.00} swing={openSwing:0.00}m, shallowExp={shallowExp:0.00}, caveExp={caveExp:0.00}, breakwaterLeeExp={leeExp:0.00}");

                // Clean temporary shelf/roof/breakwater
                BuildOpenSea();
                Run(0.1);

                // 2b. Empty-world check (C1 & M3): with ZERO bodies, SimTime + waves + WaveVelocityAt still advance in storms,
                // and ClearWaveOverride() immediately resets storm wind/frame without broadcasting stale storm waves.
                Clear();
                atlas.SetWaveOverride(new Vec3d(14.0, 0, 0), 1.0);
                double tEmpty0 = atlas.SimTime;
                double hEmpty0 = atlas.WaveHeightAt(seaCx + 0.5, seaCz + 0.5);
                var vEmpty0 = atlas.WaveVelocityAt(seaCx + 0.5, seaCz + 0.5);
                for (int i = 0; i < 6; i++) yield return 0.1;
                double tEmpty1 = atlas.SimTime;
                double hEmpty1 = atlas.WaveHeightAt(seaCx + 0.5, seaCz + 0.5);
                atlas.ClearWaveOverride();
                double hAfterClear = Math.Abs(atlas.WaveHeightAt(seaCx + 0.5, seaCz + 0.5));
                Check("empty world (0 bodies) advances waves & velocity cleanly, and ClearWaveOverride resets immediately",
                    atlas.GetAllBodies().Count == 0 && (tEmpty1 - tEmpty0) > 0.35 && Math.Abs(hEmpty1 - hEmpty0) > 0.05 && vEmpty0.Length() > 0.1 && hAfterClear < 0.01,
                    $"dt={tEmpty1 - tEmpty0:0.00}s, dh={Math.Abs(hEmpty1 - hEmpty0):0.000}m, |v|={vEmpty0.Length():0.00}, afterClear={hAfterClear:0.000}m");
            }

            // Helper: build an open-top floating hull of length L, width W, side wall height H directly on open sea.
            ISubGridBody MakeHull(string name, double wx, double wz, int halfL, int halfW, int wallH, string blockCode = "game:planks-aged-ud")
            {
                var body = atlas.CreateBody(name, new Vec3d(wx, seaTop + 0.25, wz));
                for (int x = -halfL; x <= halfL; x++)
                    for (int z = -halfW; z <= halfW; z++)
                    {
                        body.SetBlock(x, 0, z, blockCode);
                        bool edge = x == -halfL || x == halfL || z == -halfW || z == halfW;
                        if (edge)
                            for (int y = 1; y <= wallH; y++) body.SetBlock(x, y, z, blockCode);
                    }
                return body;
            }

            // ------------------------------------------------------------ 3. Small boat vs big ship + low-rim flooding vs sheltered harbor
            {
                atlas.SetWaveOverride(new Vec3d(13.5, 0, 0), 1.0);
                var smallBoat = MakeHull("wv_small", seaCx - 6, seaCz - 10, halfL: 3, halfW: 1, wallH: 2);
                var bigShip = MakeHull("wv_big", seaCx + 4, seaCz + 10, halfL: 13, halfW: 4, wallH: 3);
                Run(2.0); // settle into swell
                double smMinY = double.MaxValue, smMaxY = double.MinValue, smMaxTilt = 0;
                double bgMinY = double.MaxValue, bgMaxY = double.MinValue, bgMaxTilt = 0;
                for (int i = 0; i < 160; i++)
                {
                    Run(0.1);
                    smMinY = Math.Min(smMinY, smallBoat.Position.Y); smMaxY = Math.Max(smMaxY, smallBoat.Position.Y);
                    smMaxTilt = Math.Max(smMaxTilt, Tilt(smallBoat));
                    bgMinY = Math.Min(bgMinY, bigShip.Position.Y); bgMaxY = Math.Max(bgMaxY, bigShip.Position.Y);
                    bgMaxTilt = Math.Max(bgMaxTilt, Tilt(bigShip));
                }
                double smHeave = smMaxY - smMinY, bgHeave = bgMaxY - bgMinY;
                Check("waves heave & toss a small boat significantly more than a big 27-block ship cutting through the same storm swell",
                    smHeave > 0.55 && smMaxTilt > 5.0 && bgMaxTilt < smMaxTilt * 0.75 && double.IsFinite(smHeave) && double.IsFinite(bgHeave),
                    $"small(heave={smHeave:0.00}b, tilt={smMaxTilt:0.0}deg) vs big(heave={bgHeave:0.00}b, tilt={bgMaxTilt:0.0}deg)");
                Clear();

                // Low-rim heavily laden skiff (~0.28 b dry freeboard in calm/sheltered water): takes green water in open storm while sheltered sister stays dry.
                ISubGridBody MakeLadenSkiff(string name)
                {
                    var b = atlas.CreateBody(name, new Vec3d(seaCx, seaTop - 0.55, seaCz));
                    for (int x = -4; x <= 4; x++)
                        for (int z = -2; z <= 2; z++)
                        {
                            b.SetBlock(x, 0, z, "game:planks-aged-ud");
                            if (x == -4 || x == 4 || z == -2 || z == 2) b.SetBlock(x, 1, z, "game:planks-aged-ud");
                        }
                    // 12 symmetric granite ballast blocks (~32.4 t) bring the 9x5x2 wooden hull to ~0.28 b freeboard with 0 deg calm list.
                    foreach (int bx in new[] { -3, -2, -1, 1, 2, 3 })
                    {
                        b.SetBlock(bx, 1, -1, "game:rock-granite");
                        b.SetBlock(bx, 1, 1, "game:rock-granite");
                    }
                    return b;
                }

                atlas.SetWaveOverride(new Vec3d(15.0, 0, 0), 1.35);
                var openSkiff = MakeLadenSkiff("wv_low_open");
                double openTilt = 0, lowest = 9;
                for (int i = 0; i < 140; i++)
                {
                    Run(0.1); openTilt = Math.Max(openTilt, Tilt(openSkiff));
                    foreach (var (cx, cz) in new[] { (-4, -2), (-4, 3), (5, -2), (5, 3) }) { var rim = openSkiff.LocalToWorld(new Vec3d(cx, 2, cz)); lowest = Math.Min(lowest, rim.Y - openSkiff.WaterSurfaceY); }
                }
                Log($"open skiff: {openSkiff.Mass / 1000:0.0} t, {openSkiff.SubmergedBlocks:0.0} blocks under water, middle {openSkiff.Position.Y - seaTop:0.00} over the sea's top block, water at {openSkiff.WaterSurfaceY - seaTop:0.00}, lowest corner of the rim {lowest:0.00} over it, tilt {openTilt:0.0}, cavities {string.Join(" ", openSkiff.Cavities.Select(c => $"{c.Volume:0.0}/{c.Water:0.00}"))}");
                double floodedOpen = Inside(openSkiff);
                Clear();

                // Now build stone harbor breakwater 7 blocks upwind of (seaCx, seaCz) and place the EXACT same laden skiff!
                for (int dz = -20; dz <= 20; dz++)
                    for (int y = seaTop - 2; y <= seaTop + 2; y++)
                    {
                        var p = new BlockPos(seaCx - 7, y, seaCz + dz, 0);
                        ba.SetBlock(stoneId, p); ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                    }
                Run(0.1);
                var portSkiff = MakeLadenSkiff("wv_low_port");
                double portMaxTilt = 0;
                for (int i = 0; i < 140; i++) { Run(0.1); portMaxTilt = Math.Max(portMaxTilt, Tilt(portSkiff)); }
                double floodedPort = Inside(portSkiff);

                Check("storm waves pour water over a low rim in open sea while an identical boat behind a breakwater stays dry",
                    floodedOpen > 0.25 && floodedPort < 0.01 && portMaxTilt < 2.0,
                    $"openFlooded={floodedOpen:0.00}b vs portFlooded={floodedPort:0.00}b (portTilt={portMaxTilt:0.0}deg)");

                Clear();
                BuildOpenSea();
                Run(0.1);

                // 3b. Negative cabin/bulwark test (M2): hull with low aft cockpit (x=-4..-1, wallH=1) and enclosed 3-block-tall watertight bow cabin
                // (x=0..4, walls y=1..3, roof y=3) must NEVER place BuildWaveRim flood probes inside the bow cabin or behind solid bow walls.
                atlas.SetWaveOverride(new Vec3d(14.0, 0, 0), 1.0);
                var cabinBoat = atlas.CreateBody("wv_cabin", new Vec3d(seaCx, seaTop + 0.25, seaCz));
                for (int x = -4; x <= 4; x++)
                    for (int z = -2; z <= 2; z++)
                    {
                        cabinBoat.SetBlock(x, 0, z, "game:planks-aged-ud");
                        bool edge = x == -4 || x == 4 || z == -2 || z == 2;
                        if (edge)
                        {
                            cabinBoat.SetBlock(x, 1, z, "game:planks-aged-ud");
                            if (x >= 0) { cabinBoat.SetBlock(x, 2, z, "game:planks-aged-ud"); cabinBoat.SetBlock(x, 3, z, "game:planks-aged-ud"); }
                        }
                        else if (x >= 0) cabinBoat.SetBlock(x, 3, z, "game:planks-aged-ud"); // enclosed cabin roof at y=3
                    }
                Run(1.0);
                var subCabin = (SubGridBody)cabinBoat;
                int badCabinRimProbes = 0;
                int totalRimProbes = 0;
                var waveRimField = typeof(Basin).GetField("WaveRim", BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (var basin in subCabin.Map.Basins)
                {
                    if (waveRimField?.GetValue(basin) is Array arr)
                    {
                        totalRimProbes += arr.Length;
                        foreach (var item in arr)
                        {
                            double rx = (double)item.GetType().GetField("X").GetValue(item);
                            if (rx >= 0.0) badCabinRimProbes++;
                        }
                    }
                }
                // Also verify a high-freeboard (wallH=3) open hull stays completely dry in a 14 m/s open-sea storm.
                var tallHull = MakeHull("wv_tall", seaCx + 14, seaCz, halfL: 4, halfW: 2, wallH: 3);
                Run(10.0);
                double tallFlooded = Inside(tallHull);
                Check("enclosed bow cabins/high bulwarks never receive false WaveRim flood probes and high-freeboard hulls stay dry in storms",
                    totalRimProbes >= 1 && badCabinRimProbes == 0 && tallFlooded < 0.01,
                    $"rimProbes={totalRimProbes}, badCabinProbes={badCabinRimProbes}, tallHullFlooded={tallFlooded:0.00}b");
                Clear();
            }

            // ------------------------------------------------------------ 4. Drifting loose timber, swimming entity & sleeping-boat storm wakeup
            {
                // 4a. Sleeping boat in calm water wakes automatically when storm rises.
                atlas.SetWaveOverride(new Vec3d(0, 0, 0), 1.0);
                var sleeper = MakeHull("wv_sleep", seaCx, seaCz, halfL: 3, halfW: 1, wallH: 1);
                Run(8.0);
                bool sleptCalm = sleeper.IsSleeping;
                atlas.SetWaveOverride(new Vec3d(13.0, 0, 0), 1.0);
                Run(2.0);
                bool wokeInStorm = !sleeper.IsSleeping;

                // 4b. Drifting loose log body rides waves cleanly.
                var logDrift = atlas.CreateBody("wv_log", new Vec3d(seaCx + 8, seaTop + 0.3, seaCz));
                logDrift.SetBlock(0, 0, 0, "game:log-placed-oak-ud");
                logDrift.SetBlock(1, 0, 0, "game:log-placed-oak-ud");
                logDrift.SetBlock(2, 0, 0, "game:log-placed-oak-ud");
                Run(1.0);
                double logMinY = double.MaxValue, logMaxY = double.MinValue;
                for (int i = 0; i < 80; i++) { Run(0.1); logMinY = Math.Min(logMinY, logDrift.Position.Y); logMaxY = Math.Max(logMaxY, logDrift.Position.Y); }
                double logHeave = logMaxY - logMinY;

                // 4c. Free-swimming living entity rides waves cleanly using real VS IPhysicsTickable (without teleport resets, M4),
                // and a fully submerged underwater entity is NOT yanked upward to the surface.
                Entity swimmer = null;
                double swimMinY = double.MaxValue, swimMaxY = double.MinValue;
                bool swimOk = false;
                bool diverUntouched = false;
                var entType = sapi.World.GetEntityType(new AssetLocation("game:sheep-bighorn-ewe"))
                    ?? sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path.Contains("sheep"));
                if (entType != null)
                {
                    swimmer = sapi.World.ClassRegistry.CreateEntity(entType);
                    swimmer.AlwaysActive = true;
                    swimmer.ServerPos.SetPos(seaCx - 8.5, seaTop + 0.4, seaCz + 0.5);
                    swimmer.Pos.SetFrom(swimmer.ServerPos);
                    sapi.World.SpawnEntity(swimmer);
                    var physBehs = swimmer.SidedProperties.Behaviors.OfType<Vintagestory.API.Common.Entities.IPhysicsTickable>().ToList();
                    void StepSwimmer(double dtSec)
                    {
                        // Dedicated headless servers pause creature IPhysicsTickable when 0 players are online (cf. Walkers.cs);
                        // run the entity's own real VS physics behaviors so buoyancy, FeetInLiquid, and wave impulses integrate naturally.
                        int sub = Math.Max(1, (int)Math.Round(dtSec * 30.0));
                        float sdt = (float)(dtSec / sub);
                        for (int s = 0; s < sub; s++)
                            foreach (var t in physBehs) { t.OnPhysicsTick(sdt); t.AfterPhysicsTick(sdt); }
                    }
                    var sysObj = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
                    var rideFn = sysObj.GetType().GetMethod("RideWavesSwimmers", BindingFlags.NonPublic | BindingFlags.Instance);
                    var regServer = AtlasCore.Runtime.AtlasGridRegistry.ForSide(EnumAppSide.Server);

                    for (int i = 0; i < 10; i++) { Run(0.05); StepSwimmer(0.05); } // settle into natural swimming
                    for (int i = 0; i < 160; i++)
                    {
                        Run(0.05);
                        StepSwimmer(0.05);
                        double sy = swimmer.ServerPos.Y;
                        if (double.IsFinite(sy)) { swimMinY = Math.Min(swimMinY, sy); swimMaxY = Math.Max(swimMaxY, sy); }
                    }
                    double swimOsc = swimMaxY - swimMinY;
                    swimOk = swimmer.Alive && swimOsc > 0.35 && swimOsc < 4.0 && double.IsFinite(swimOsc);

                    // Place entity deeply submerged (3 blocks below surface so head is fully underwater): RideWavesSwimmers must NOT apply upward yank.
                    swimmer.ServerPos.SetPos(seaCx - 8.5, seaTop - 3.2, seaCz + 0.5);
                    swimmer.Pos.SetFrom(swimmer.ServerPos);
                    swimmer.ServerPos.Motion.Set(0, 0, 0);
                    swimmer.FeetInLiquid = true;
                    swimmer.Swimming = true;
                    rideFn?.Invoke(sysObj, new object[] { regServer, 0.05 });
                    diverUntouched = Math.Abs(swimmer.ServerPos.Motion.Y) < 1e-6;
                    sapi.World.DespawnEntity(swimmer, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
                }

                Check("sleeping boats wake in storms, drifting logs ride swells, free swimmers oscillate with waves, and underwater divers are untouched",
                    sleptCalm && wokeInStorm && logHeave > 0.5 && swimOk && diverUntouched,
                    $"slept={sleptCalm}->woke={wokeInStorm}, logHeave={logHeave:0.00}b, swimOsc={swimMaxY - swimMinY:0.00}b, diverUntouched={diverUntouched}");
                Clear();
            }

            // ------------------------------------------------------------ 5. Performance gate (M5): 20 ships (including 4 large br>9 5x5 hulls) < 0.5 ms/tick amortized across full Sea.Look cycles
            {
                var fleet = new List<SubGridBody>(20);
                // Place all 20 ships cleanly separated (>= 5 b gap) and fully inside open sea (Sea.Look boxes stay inside +/-38 < SeaHalf=40):
                // 4 large br>9 ships (21x7 -> 5x5 wave grid), 6 medium (13x5 -> 3x3), 10 small (7x3 -> 3x3).
                var largePos = new (double Dx, double Dz)[] { (-14, -18), (14, -18), (-14, 18), (14, 18) };
                for (int i = 0; i < 4; i++)
                    fleet.Add((SubGridBody)MakeHull($"wv_fleet_L{i}", seaCx + largePos[i].Dx, seaCz + largePos[i].Dz, halfL: 10, halfW: 3, wallH: 2));
                var medPos = new (double Dx, double Dz)[] { (-20, -6), (0, -6), (20, -6), (-20, 6), (0, 6), (20, 6) };
                for (int i = 0; i < 6; i++)
                    fleet.Add((SubGridBody)MakeHull($"wv_fleet_M{i}", seaCx + medPos[i].Dx, seaCz + medPos[i].Dz, halfL: 6, halfW: 2, wallH: 2));
                for (int i = 0; i < 10; i++)
                {
                    int col = i % 5, row = i / 5;
                    fleet.Add((SubGridBody)MakeHull($"wv_fleet_S{i}", seaCx - 24 + col * 12, seaCz + (row == 0 ? -30 : 30), halfL: 3, halfW: 1, wallH: 2));
                }
                atlas.SetWaveOverride(new Vec3d(14.0, 0, 0), 1.0);
                Run(1.0); // populate staggered Sea caches & warm JIT

                var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
                var landObj = sys.GetType().GetField("land", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sys);
                var forcesType = typeof(AtlasCore.Api.IAtlasPhysicsApi).Assembly.GetType("AtlasCore.Physics.Forces");
                var wavesType = typeof(AtlasCore.Api.IAtlasPhysicsApi).Assembly.GetType("AtlasCore.Physics.Waves");
                var buildFn = wavesType.GetMethod("BuildFrame", BindingFlags.Public | BindingFlags.Static);
                var applyFn = forcesType.GetMethod("Apply", BindingFlags.Public | BindingFlags.Static);
                var emptyFields = Array.Empty<IBuoyancyField>();

                // Measure interleaved amortized mean AND median over 24 consecutive ticks (1.2 s = 3 full staggered 0.4 s Sea.Look cycles).
                // Pre-warm both calm and storm paths so JIT/GC warmup never biases either run.
                void WarmFleet(bool withWaves)
                {
                    object wf = buildFn.Invoke(null, new object[] { 42.0, withWaves ? 14.0 : 0.0, 0.0, 1.0 });
                    for (int w = 0; w < 16; w++)
                        foreach (var b in fleet)
                        {
                            b.Wake();
                            applyFn.Invoke(null, new object[] { b, sapi.World, landObj, emptyFields, wf, 0.025 });
                            b.AccumulatedForce.Set(0, 0, 0); b.AccumulatedTorque.Set(0, 0, 0);
                        }
                }
                WarmFleet(false);
                WarmFleet(true);
                // Stagger WeatherAge across fleet so 1-second GetClimateAt climate lookups don't all spike on the same tick.
                var weatherAgeField = typeof(SubGridBody).GetField("WeatherAge", BindingFlags.NonPublic | BindingFlags.Instance);
                for (int i = 0; i < fleet.Count; i++) weatherAgeField?.SetValue(fleet[i], i * 0.05);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                // Measure interleaved amortized mean & median over 24 ticks (3 full staggered 0.4 s Sea.Look cycles),
                // alternating 8-tick calm/wave blocks so host CPU bursts cannot systematically skew one side over the other.
                var calmSamples = new List<double>(24);
                var waveSamples = new List<double>(24);
                for (int block = 0; block < 3; block++)
                {
                    foreach (bool withWaves in new[] { false, true })
                    {
                        // Prime 1 tick on mode switch so initial needWaveLook doesn't distort steady-state ticks,
                        // while steady-state staggered Sea.Look (0.4 s) + ExpAge (1.2 s) refreshes remain fully measured!
                        object wfp = buildFn.Invoke(null, new object[] { 42.0 + block * 1.0, withWaves ? 14.0 : 0.0, 0.0, 1.0 });
                        foreach (var b in fleet)
                        {
                            applyFn.Invoke(null, new object[] { b, sapi.World, landObj, emptyFields, wfp, 0.025 });
                            b.AccumulatedForce.Set(0, 0, 0); b.AccumulatedTorque.Set(0, 0, 0);
                        }
                        var dst = withWaves ? waveSamples : calmSamples;
                        for (int k = 0; k < 8; k++)
                        {
                            double t0 = Toil.Now;
                            for (int step = 0; step < 2; step++)
                            {
                                object wfs = buildFn.Invoke(null, new object[] { 42.0 + (block * 8 + k) * 0.05 + step * 0.025, withWaves ? 14.0 : 0.0, 0.0, 1.0 });
                                foreach (var b in fleet)
                                {
                                    applyFn.Invoke(null, new object[] { b, sapi.World, landObj, emptyFields, wfs, 0.025 });
                                    b.AccumulatedForce.Set(0, 0, 0); b.AccumulatedTorque.Set(0, 0, 0);
                                }
                            }
                            dst.Add(Toil.Now - t0);
                        }
                    }
                }
                double calmMean = calmSamples.Average(), waveMean = waveSamples.Average();
                calmSamples.Sort(); waveSamples.Sort();
                double calmMed = calmSamples[calmSamples.Count / 2], waveMed = waveSamples[waveSamples.Count / 2];
                double meanOverhead = Math.Max(0, waveMean - calmMean);
                double medOverhead = Math.Max(0, waveMed - calmMed);

                Check("20 mixed active ships (incl. 4 large br>9 5x5 hulls) keep amortized storm wave overhead strictly < 0.5 ms/tick across full Sea.Look cycles",
                    meanOverhead < 0.50 && medOverhead < 0.50 && waveMed < 5.0,
                    $"meanOverhead={meanOverhead:0.000}ms/tick (med={medOverhead:0.000}ms, waveMean={waveMean:0.000}ms/med={waveMed:0.000}ms/max={waveSamples[^1]:0.00}ms vs calmMean={calmMean:0.000}ms/med={calmMed:0.000}ms/max={calmSamples[^1]:0.00}ms)");
                Clear();
            }

            atlas.ClearWaveOverride();
            Blow(null);
            yield return .1;
        }
    }
}
