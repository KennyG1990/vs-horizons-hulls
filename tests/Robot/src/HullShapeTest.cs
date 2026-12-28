using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Physics;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>
    /// Automated verification for selectable hull-wide bottom shaping (Curved, Straight V-hull, Flat barge):
    /// geometry curvature &amp; size scaling, L-notches &amp; deck safety, hollow boat buoyancy &amp; dryness,
    /// hydrodynamic water drag reduction for Curved &amp; V-hull vs Flat barge, tool-mode placement, drops, and Ctrl+click reshape.
    /// </summary>
    public sealed partial class Robot
    {
        IEnumerable<double> HullShapeTests()
        {
            Clear(); Calm();
            try
            {
                // 1. Direct HullShape geometry checks on an L-notched 7x15x3 hull (matching the project’s reference hull) across all 3 profiles.
                List<(int X, int Y, int Z, HullProfile P)> BuildLNotched(HullProfile prof, bool hollow)
                {
                    var list = new List<(int, int, int, HullProfile)>();
                    for (int x = 0; x < 15; x++)
                        for (int z = 0; z < 7; z++)
                        {
                            // L-shaped notch on the starboard bow corner (x >= 10, z >= 5).
                            if (x >= 10 && z >= 5) continue;
                            for (int y = 0; y < 3; y++)
                            {
                                bool outer = x == 0 || x == 14 || z == 0 || z == 6 || (x == 9 && z >= 5) || (z == 4 && x >= 10);
                                if (hollow && y > 0 && !outer) continue;
                                list.Add((x, y, z, prof));
                            }
                        }
                    return list;
                }

                var sCurved = HullShape.Build(BuildLNotched(HullProfile.Curved, false));
                var sVee = HullShape.Build(BuildLNotched(HullProfile.Vee, false));
                var sFlat = HullShape.Build(BuildLNotched(HullProfile.Flat, false));
                var sHollow = HullShape.Build(BuildLNotched(HullProfile.Curved, true));

                // Measure bottom heights from outer side (z=0) inward to keel (z=3) at midship (x=5).
                float cEdge = sCurved.BottomAt(5, 0), cMid = sCurved.BottomAt(5, 1), cKeel = sCurved.BottomAt(5, 3);
                float vEdge = sVee.BottomAt(5, 0), vMid = sVee.BottomAt(5, 1), vKeel = sVee.BottomAt(5, 3);
                float fEdge = sFlat.BottomAt(5, 0), fMid = sFlat.BottomAt(5, 1), fKeel = sFlat.BottomAt(5, 3);

                bool geomOk = sCurved != null && sVee != null && sFlat != null
                    && cEdge > 1.5f && cKeel < 0.05f && cEdge > cMid && cMid > cKeel
                    && vEdge > 1.7f && vKeel < 0.05f && vEdge > vMid && vMid > vKeel
                    && fEdge <= 0.26f && fMid < 0.01f && fKeel < 0.01f
                    // Curved bilge stays fuller (lower y) than straight V at intermediate station (s ~ 0.33 -> u ~ 0.67).
                    && cMid < vMid;
                Check("curved, V-hull, and flat barge produce distinct multi-block hull bottom profiles", geomOk,
                    $"curved (edge/mid/keel)={cEdge:0.00}/{cMid:0.00}/{cKeel:0.00}, vee={vEdge:0.00}/{vMid:0.00}/{vKeel:0.00}, flat={fEdge:0.00}/{fMid:0.00}/{fKeel:0.00}");

                // L-notch concavity & deck safety: every vertex is finite, strictly <= minTop - 0.20 (flat walkable deck preserved),
                // and hollow interior floor never breaks through y=0.80.
                bool notchOk = float.IsFinite(sCurved.BottomAt(10, 5)) && sCurved.BottomAt(10, 5) > 1.5f;
                bool hollowSafe = true;
                for (int x = 1; x <= 8; x++)
                    for (int z = 1; z <= 5; z++)
                        if (sHollow.BottomAt(x, z) > 0.805f) hollowSafe = false;
                bool solidDeckSafe = true;
                for (int x = 0; x <= 15; x++)
                    for (int z = 0; z <= 7; z++)
                    {
                        float b = sCurved.BottomAt(x, z);
                        if (float.IsFinite(b) && b > 2.805f) solidDeckSafe = false;
                    }
                Check("L-notch is continuous and walkable top deck / hollow hold floor never break through",
                    notchOk && hollowSafe && solidDeckSafe,
                    $"notchCorner={sCurved.BottomAt(10, 5):0.00}, hollowFloorSafe={hollowSafe}, solidDeckSafe={solidDeckSafe}");

                // 2. Live physics comparison: identical-footprint 7x13x3 hollow boats in Flat, Curved, and V-hull modes.
                // Verify all 3 launch, float dry & upright, obey Archimedes, Flat displaces more bottom hull volume,
                // and Curved + V-hull slice through water with lower drag (higher speed / longer coast) than Flat barge!
                Ship BuildShapedBoat(int ox, int oz, string plankCode)
                {
                    var ba = sapi.World.BlockAccessor;
                    var o = At(ox, oz);
                    int pId = h.Id(plankCode);
                    // Clear 19x11x8 region in the harbour water first.
                    for (int x = -9; x <= 9; x++)
                        for (int z = -5; z <= 5; z++)
                            for (int y = -2; y <= 6; y++)
                                ba.SetBlock(0, o.AddCopy(x, y, z));
                    // Build 13-long x 7-wide x 3-high hollow boat (y = -1..1 relative to surface, rim at +1).
                    for (int x = -6; x <= 6; x++)
                        for (int z = -3; z <= 3; z++)
                        {
                            // Taper bow/stern tips slightly (omit 4 extreme corners).
                            if (Math.Abs(x) == 6 && Math.Abs(z) == 3) continue;
                            bool outer = Math.Abs(x) == 6 || Math.Abs(z) == 3 || (Math.Abs(x) == 5 && Math.Abs(z) == 3);
                            ba.SetBlock(pId, o.AddCopy(x, -1, z));
                            if (outer)
                            {
                                ba.SetBlock(pId, o.AddCopy(x, 0, z));
                                ba.SetBlock(pId, o.AddCopy(x, 1, z));
                            }
                            else if (Math.Abs(x) <= 5 && Math.Abs(z) <= 2)
                            {
                                // Fill lower bilge deck at y=0 so the boat has a 2-block deep sculpted bottom below a dry 1-block freeboard hold.
                                ba.SetBlock(pId, o.AddCopy(x, 0, z));
                            }
                        }
                    ba.SetBlock(h.Id("horizonshulls:helm-east"), o.AddCopy(2, 1, 0));
                    ba.SetBlock(h.Id("horizonshulls:capstan"), o.AddCopy(-2, 1, 0));
                    ba.SetBlock(h.Id("horizonshulls:rudder-east"), o.AddCopy(-7, 0, 0));
                    // Add identical ballast (3 cobblestone blocks symmetrically centered along the keel z=0, clear of capstan at -2 and helm at +2).
                    for (int x = -1; x <= 1; x++) ba.SetBlock(h.Id("game:cobblestone-granite"), o.AddCopy(x, 1, 0));
                    yard.CastOff(null, o.AddCopy(-2, 1, 0), out var ship);
                    ship?.RaiseAnchor();
                    return ship;
                }

                double MeasureCoast(string plankCode, out bool floated, out bool dry, out bool archimedes, out double hullVol, out double dragSpeed)
                {
                    Clear(); Calm();
                    var s = BuildShapedBoat(24, 0, plankCode);
                    if (s == null) { floated = dry = archimedes = false; hullVol = dragSpeed = 0; return 0; }
                    Run(8);
                    var b = (SubGridBody)s.Body;
                    var hs = b.Map.Hull;
                    hullVol = 0;
                    foreach (var cellPos in b.GetBlockPositions())
                    {
                        if (hs != null && hs.HasColumn(cellPos.X, cellPos.Z))
                        {
                            hs.CellVolume(cellPos.X, cellPos.Y, cellPos.Z, out double cf, out _, out _);
                            hullVol += cf;
                        }
                        else hullVol += 1.0;
                    }
                    double pushed = b.SubmergedBlocks * 1000.0;
                    floated = b.SubmergedBlocks > 0 && Tilt(b) < 5.0;
                    dry = b.Map.Basins.All(bs => bs.Water < 0.05);
                    archimedes = Math.Abs(pushed - b.Mass) < b.Mass * 0.03;

                    // Give identical forward speed impulse (5 m/s along +X) and measure speed & distance after 6 s of pure water drag!
                    double x0 = b.Position.X;
                    b.LinearVelocity = new Vec3d(5.0, 0, 0);
                    b.AngularVelocity = new Vec3d();
                    b.Wake();
                    Run(6.0);
                    double dist = b.Position.X - x0;
                    dragSpeed = b.LinearVelocity.X;
                    Clear();
                    return dist;
                }

                double distFlat = MeasureCoast("horizonshulls:planking-flat-oak", out bool fFloat, out bool fDry, out bool fArch, out double vFlat, out double spFlat);
                yield return .05;
                double distCurved = MeasureCoast("horizonshulls:planking-oak", out bool cFloat, out bool cDry, out bool cArch, out double vCurved, out double spCurved);
                yield return .05;
                double distVee = MeasureCoast("horizonshulls:planking-vee-oak", out bool vFloat, out bool vDry, out bool vArch, out double vVee, out double spVee);
                yield return .05;

                Check("flat, curved, and V-hull boats all float dry, upright, and obey Archimedes",
                    fFloat && cFloat && vFloat && fDry && cDry && vDry && fArch && cArch && vArch,
                    $"flat(fl={fFloat},dry={fDry},arch={fArch},vol={vFlat:0.0}), curved(fl={cFloat},dry={cDry},arch={cArch},vol={vCurved:0.0}), vee(fl={vFloat},dry={vDry},arch={vArch},vol={vVee:0.0})");
                Check("flat barge has larger hull volume while curved and V-hull slice through water with lower drag",
                    vFlat > vCurved + 5.0 && vFlat > vVee + 5.0 && distCurved > distFlat + 0.4 && distVee > distFlat + 0.4,
                    $"volume flat/curved/vee={vFlat:0.0}/{vCurved:0.0}/{vVee:0.0}, 6s coast flat={distFlat:0.00}m ({spFlat:0.00}m/s), curved={distCurved:0.00}m ({spCurved:0.00}m/s), vee={distVee:0.00}m ({spVee:0.00}m/s)");

                // 3. Placement mode, drops, pick-block, and Ctrl+right-click hull reshape (with claim enforcement).
                SolidPad();
                var ba2 = sapi.World.BlockAccessor;
                var plank = (BlockPlanking)sapi.World.GetBlock(new AssetLocation("horizonshulls:planking-oak"));
                var who = Person("shipwright", 991234);
                string fail = "";
                var stackVee = new ItemStack(plank);
                stackVee.Attributes.SetInt(BlockPlanking.ModeAttr, 1);
                var p0 = yardSite.AddCopy(0, 0, 0);
                var p1 = yardSite.AddCopy(1, 0, 0);
                bool putVee = plank.TryPlaceBlock(sapi.World, who.Player, stackVee, new BlockSelection { Position = p0, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref fail);
                bool putVee2 = plank.TryPlaceBlock(sapi.World, who.Player, stackVee, new BlockSelection { Position = p1, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref fail);
                var placed0 = ba2.GetBlock(p0) as BlockPlanking;
                var drops = placed0?.GetDrops(sapi.World, p0, who.Player);
                var picked = placed0?.OnPickBlock(sapi.World, p0);
                bool placeDropOk = putVee && putVee2 && placed0?.Code.Path == "planking-vee-oak"
                    && drops is { Length: 1 } && drops[0].Block.Code.Path == "planking-oak"
                    && picked?.Block.Code.Path == "planking-oak" && picked.Attributes.GetInt(BlockPlanking.ModeAttr) == 1;
                Check("tool mode places V-hull planking, drops base planking, and pick-block preserves mode", placeDropOk,
                    $"placed={placed0?.Code}, drop={drops?[0]?.Block?.Code}, pickMode={picked?.Attributes.GetInt(BlockPlanking.ModeAttr)}");

                // Ctrl+right-click with empty hand cycles both connected blocks from Vee -> Flat.
                who.Slot.Itemstack = null;
                who.Body.Controls.CtrlKey = true;
                long tClick = sapi.World.ElapsedMilliseconds;
                placed0.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = p0, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
                bool reshapedFlat = ba2.GetBlock(p0).Code.Path == "planking-flat-oak" && ba2.GetBlock(p1).Code.Path == "planking-flat-oak";
                // Immediate second click inside 500 ms cooldown is rate-limited (stays Flat).
                (ba2.GetBlock(p0) as BlockPlanking)?.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = p0, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
                bool cooldownHeld = ba2.GetBlock(p0).Code.Path == "planking-flat-oak";
                while (sapi.World.ElapsedMilliseconds - tClick < 550) yield return 0.05;
                // After cooldown, claiming p1 blocks reshaping from outside.
                var claim = new LandClaim
                {
                    OwnedByPlayerUid = "other-owner",
                    LastKnownOwnerName = "Other",
                    ProtectionLevel = 1,
                    Areas = { new Cuboidi(p1.X, p1.Y, p1.Z, p1.X + 1, p1.Y + 1, p1.Z + 1) }
                };
                sapi.World.Claims.Add(claim);
                (ba2.GetBlock(p0) as BlockPlanking)?.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = p0, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
                bool claimBlocked = ba2.GetBlock(p0).Code.Path == "planking-flat-oak" && ba2.GetBlock(p1).Code.Path == "planking-flat-oak";
                sapi.World.Claims.Remove(claim);
                // Once the claim is removed, Flat -> Curved succeeds.
                (ba2.GetBlock(p0) as BlockPlanking)?.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = p0, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
                bool reshapedBack = ba2.GetBlock(p0).Code.Path == "planking-oak" && ba2.GetBlock(p1).Code.Path == "planking-oak";
                who.Body.Controls.CtrlKey = false;
                Check("Ctrl+right-click reshapes connected hull, enforces cooldown, and respects land claims", reshapedFlat && cooldownHeld && claimBlocked && reshapedBack,
                    $"reshapedFlat={reshapedFlat}, cooldown={cooldownHeld}, claimBlocked={claimBlocked}, reshapedBack={reshapedBack} ({ba2.GetBlock(p0).Code}/{ba2.GetBlock(p1).Code})");

                // 4. Review regression tests covering all 12 findings (#3, #4, #6, #8, #9, #10, #11, #12, #15, #16):
                // 4a. Stepped keel & overhanging upper deck: corners never dip below colMinY; Skin.MeshHull vertices stay >= 0.
                var steppedCells = new List<(int, int, int, HullProfile)>();
                for (int x = 0; x < 9; x++)
                    for (int z = 0; z < 5; z++)
                        for (int y = 0; y < 3; y++)
                            steppedCells.Add((x, y, z, HullProfile.Vee));
                // Raised stern overhang at x = 9..10, y = 2 only (colMinY = 2 touching main hull colMinY = 0).
                for (int x = 9; x <= 10; x++)
                    for (int z = 0; z < 5; z++)
                        steppedCells.Add((x, 2, z, HullProfile.Vee));
                var sStepped = HullShape.Build(steppedCells);
                bool noHangingSkirts = true;
                var dummyTex = new TextureAtlasPosition { x1 = 0, y1 = 0, x2 = 1, y2 = 1, atlasTextureId = 1 };
                for (int x = 9; x <= 10; x++)
                    for (int z = 0; z < 5; z++)
                    {
                        if (!sStepped.ColumnCorners(x, z, out float cb00, out float cb10, out float cb01, out float cb11)
                            || cb00 < 2f - 1e-4f || cb10 < 2f - 1e-4f || cb01 < 2f - 1e-4f || cb11 < 2f - 1e-4f)
                            noHangingSkirts = false;
                        var mesh = Skin.MeshHull((dx, dy, dz) => sStepped.HasColumn(x + dx, z + dz) && (x + dx < 9 ? (2 + dy is >= 0 and <= 2) : (2 + dy == 2)) ? Skin.Cell.Same : Skin.Cell.Open, dummyTex, sStepped, x, 2, z, false);
                        for (int v = 0; v < mesh.VerticesCount; v++)
                            if (mesh.xyz[v * 3 + 1] < -0.001f || !float.IsFinite(mesh.xyz[v * 3])) noHangingSkirts = false;
                    }
                Check("stepped keel & raised overhang produce zero hanging skirts below block floor", noHangingSkirts,
                    $"overhang(9,2) corners ok={noHangingSkirts}");

                // 4b. Diagonally touching components never overwrite each other; interior enclosed floor hole never creates EDT crater.
                var diagCells = new List<(int, int, int, HullProfile)>();
                for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) for (int y = 0; y < 3; y++) diagCells.Add((x, y, z, HullProfile.Curved));
                // Second component touching diagonally at vertex (5, 5), elevated at y = 10..12.
                for (int x = 5; x < 9; x++) for (int z = 5; z < 9; z++) for (int y = 10; y < 13; y++) diagCells.Add((x, y, z, HullProfile.Flat));
                var sDiag = HullShape.Build(diagCells);
                bool diagSafe = sDiag.ColumnCorners(4, 4, out _, out _, out _, out float dLow11) && dLow11 <= 2.81f
                    && sDiag.ColumnCorners(5, 5, out float dHi00, out _, out _, out _) && dHi00 >= 10f - 1e-4f;

                // Hull with a single non-planking ballast hole right in the middle of the floor (x=4, z=3).
                var holeCells = new List<(int, int, int, HullProfile)>();
                for (int x = 0; x < 9; x++)
                    for (int z = 0; z < 7; z++)
                    {
                        if (x == 4 && z == 3) continue; // interior embedded cobblestone block
                        for (int y = 0; y < 3; y++) holeCells.Add((x, y, z, HullProfile.Vee));
                    }
                var sHole = HullShape.Build(holeCells);
                // Adjacent floor column (3, 3) next to the enclosed hole must stay near the keel (y ~ 0), NOT spike upward like an outer rim!
                bool holeNoCrater = sHole.ColumnCorners(3, 3, out _, out float h10, out _, out float h11) && h10 < 0.25f && h11 < 0.25f;
                Check("diagonal components stay isolated and enclosed interior floor holes cause zero EDT crater", diagSafe && holeNoCrater,
                    $"diagSafe={diagSafe}, holeAdjCorners={h10:0.00}/{h11:0.00}");

                // 4c. CellVolume [0, 1] vertical bounds invariant across every cell of Curved, Vee, and Flat hulls.
                bool volBoundsOk = true;
                foreach (var sh in new[] { sCurved, sVee, sFlat, sHollow })
                    for (int x = sh.MinX; x < sh.MinX + sh.SizeX; x++)
                        for (int z = sh.MinZ; z < sh.MinZ + sh.SizeZ; z++)
                            if (sh.HasColumn(x, z))
                                for (int y = 0; y < 3; y++)
                                {
                                    sh.CellVolume(x, y, z, out double vf, out double vm, out double vh);
                                    if (vf > 0 && (vm - vh < -1e-5 || vm + vh > 1.0 + 1e-5 || vh < 0.004)) volBoundsOk = false;
                                }
                Check("CellVolume keeps [midY - halfY, midY + halfY] strictly inside [0, 1] for all cells", volBoundsOk, $"ok={volBoundsOk}");

                // 4d. HullMap non-planking keel panels preserved, <4-col secondary planking component keeps bottom panel,
                //     and SubGridBody.TryGetCell / SnapshotCells preserve Hull profile.
                {
                    Clear(); Calm();
                    var b = (SubGridBody)atlas.CreateBody("keel-check", At(30, 0).ToVec3d().Add(0, 6, 0));
                    for (int x = 0; x < 7; x++) for (int z = 0; z < 5; z++) for (int y = 0; y < 3; y++) b.SetBlock(x, y, z, "horizonshulls:planking-vee-oak");
                    // Non-planking oak log keel at y = -1 beneath the outer edge (where planking above is carved away) AND beneath center.
                    b.SetBlock(3, -1, 0, "game:log-placed-oak-ud");
                    b.SetBlock(3, -1, 2, "game:log-placed-oak-ud");
                    // Small 2-block disconnected planking fin at x = 10..11 (< 4 columns).
                    b.SetBlock(10, 0, 2, "horizonshulls:planking-vee-oak");
                    b.SetBlock(11, 0, 2, "horizonshulls:planking-vee-oak");
                    var map = b.Map;
                    bool keelEdgeHasPanels = map.Panels.Any(p => p.Y < -0.05 && Math.Abs(p.X - 3.5) < 0.6 && Math.Abs(p.Z - 0.5) < 0.6);
                    bool finHasBottom = map.Panels.Any(p => p.Ny < -0.9 && Math.Abs(p.X - 10.5) < 0.6 && Math.Abs(p.Z - 2.5) < 0.6);
                    bool tryGetHasHull = b.TryGetCell(3, 0, 2, out var cellCopy) && cellCopy.Hull == HullProfile.Vee;
                    bool snapHasHull = b.SnapshotCells().Any(c => c.X == 3 && c.Y == 0 && c.Z == 2 && c.Hull == HullProfile.Vee);
                    Check("HullMap keeps non-planking keel & small-component panels and snapshots preserve Hull profile",
                        keelEdgeHasPanels && finHasBottom && tryGetHasHull && snapHasHull,
                        $"keelPanels={keelEdgeHasPanels}, finBottom={finHasBottom}, tryGet={tryGetHasHull}, snap={snapHasHull}");
                    atlas.RemoveBody(b.Id);
                }

                // 4e. Hydrostatics.Settle vs live floating draught & trim parity on 3-high Curved and V-hull boats (ovw parity with rise > 0).
                bool settleOk = true;
                string settleMsg = "";
                foreach (var (label, code) in new[] { ("curved", "horizonshulls:planking-oak"), ("vee", "horizonshulls:planking-vee-oak") })
                {
                    Clear(); Calm();
                    var s = BuildShapedBoat(24, 0, code);
                    Run(14);
                    var b = (SubGridBody)s.Body;
                    var est = Hydrostatics.Settle(b);
                    double liveLine = b.WorldToLocal(new Vec3d(b.Position.X, h.Surface + 7 / 8.0, b.Position.Z)).Y;
                    double dErr = Math.Abs(est.Line - liveLine);
                    double tilt = Tilt(b);
                    if (dErr >= 0.12 || tilt >= 2.0 || !est.Floats || !est.Stands) settleOk = false;
                    settleMsg += $"{label}(est={est.Line:0.00}/live={liveLine:0.00}/tilt={tilt:0.0}) ";
                    Clear();
                }
                Check("Hydrostatics.Settle matches live floating draught & trim on 3-high Curved and V-hull boats", settleOk, $"{settleMsg.Trim()}");

                // 4f. Skin.MeshHull Cell.Wall non-flush preservation, uniform 2-high mixed fallback, plywood/sheet variants & placed block names.
                {
                    // Mixed 2-high hull (Curved + Flat): UseHullMesh must be uniform across both columns (zero seam crack).
                    var mixed2 = new List<(int, int, int, HullProfile)>();
                    for (int x = 0; x < 4; x++) for (int z = 0; z < 4; z++) for (int y = 0; y < 2; y++)
                        mixed2.Add((x, y, z, x < 2 ? HullProfile.Curved : HullProfile.Flat));
                    var sMix2 = HullShape.Build(mixed2);
                    bool uniformComp = sMix2.UseHullMesh(0, 0) == sMix2.UseHullMesh(3, 3);
                    // On an L-notch concave corner (x=9, z=4 -> corner (10,5) offset by -0.25), placing a Wall above must NOT cull the UP face!
                    var mNotchWall = Skin.MeshHull((dx, dy, dz) => dy == 1 && dx == 0 && dz == 0 ? Skin.Cell.Wall : (dx == 0 && dy == 0 && dz == 0 ? Skin.Cell.Same : Skin.Cell.Open), dummyTex, sCurved, 9, 2, 4, false);
                    bool upPreserved = mNotchWall.XyzFaces != null && mNotchWall.XyzFaces.Take(mNotchWall.XyzFacesCount).Any(f => f == BlockFacing.UP.Index + 1);
                    // Plywood & sheet mode resolution + GetPlacedBlockName preserves wood/metal species name.
                    var ply = (BlockPlanking)sapi.World.GetBlock(new AssetLocation("horizonshulls:plywood-pine"));
                    var sht = (BlockPlanking)sapi.World.GetBlock(new AssetLocation("horizonshulls:sheet-iron"));
                    var plyVee = ply.VariantForMode(sapi.World, 1);
                    var shtFlat = sht.VariantForMode(sapi.World, 2);
                    string plyName = plyVee.GetPlacedBlockName(sapi.World, p0);
                    string shtName = shtFlat.GetPlacedBlockName(sapi.World, p0);
                    bool namesOk = plyVee.Code.Path == "plywood-vee-pine" && shtFlat.Code.Path == "sheet-flat-iron"
                        && plyName.Contains("Pine", StringComparison.OrdinalIgnoreCase) && shtName.Contains("Iron", StringComparison.OrdinalIgnoreCase);
                    // Kin & Craft Rests() guard suppresses OnBlockInteractStart.
                    sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                    who.Body.Controls.CtrlKey = true;
                    bool blockedWhenResting = !(ba2.GetBlock(p0) as BlockPlanking).OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = p0, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
                    who.Body.Controls.CtrlKey = false;
                    sapi.ObjectCache.Remove("villagers.off");
                    Check("mixed-hull uniformity, Cell.Wall fillet face, plywood/sheet names, and Rests() guard hold",
                        uniformComp && upPreserved && namesOk && blockedWhenResting,
                        $"uniform={uniformComp}, wallUp={upPreserved}, ply='{plyName}', sht='{shtName}', restsBlocked={blockedWhenResting}");
                }
            }
            finally
            {
                Clear();
            }
            yield return .1;
        }
    }
}
