using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>Builds a hollow balloon cloth sphere centred at (cx, cy, cz) with radius r and an open bottom mouth.</summary>
        List<BlockPos> MakeSphereBalloon(BlockPos origin, int cx, int cy, int cz, double r, string colour = "plain")
        {
            var ba = sapi.World.BlockAccessor;
            int clothId = h.Id("horizonshulls:balloon-" + colour);
            bool In(int x, int y, int z)
            {
                double dx = x - cx, dy = y - cy, dz = z - cz;
                return dx * dx + dy * dy + dz * dz < r * r;
            }
            int ri = (int)Math.Ceiling(r) + 1;
            var placed = new List<BlockPos>();
            for (int x = cx - ri; x <= cx + ri; x++)
                for (int y = cy - ri; y <= cy + ri; y++)
                    for (int z = cz - ri; z <= cz + ri; z++)
                    {
                        if (!In(x, y, z)) continue;
                        if (In(x + 1, y, z) && In(x - 1, y, z) && In(x, y + 1, z) && In(x, y - 1, z) && In(x, y, z + 1) && In(x, y, z - 1)) continue;
                        // Open 3x3 mouth at the bottom pole so it is a hot-air bag
                        if (y < cy - r * .72 && Math.Abs(x - cx) <= 1 && Math.Abs(z - cz) <= 1) continue;
                        var p = origin.AddCopy(x, y, z);
                        ba.SetBlock(clothId, p);
                        ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                        placed.Add(p);
                    }
            return placed;
        }

        void ClearRegion(BlockPos origin, int x0, int x1, int y0, int y1, int z0, int z1)
        {
            var ba = sapi.World.BlockAccessor;
            var p = new BlockPos(0);
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    for (int z = z0; z <= z1; z++)
                    {
                        p.Set(origin.X + x, origin.Y + y, origin.Z + z);
                        if (p.Y <= 0 || p.Y >= ba.MapSizeY) continue;
                        if (ba.GetBlock(p).Id != 0) ba.SetBlock(0, p);
                    }
        }

        /// <summary>#19: per-balloon burner heat, 4-corner-balloon leveling under off-center crate, 100-block ropes, pulleys & belts with 2:1 ratio and in-flight break.</summary>
        IEnumerable<double> MultiBalloonsAndBelts()
        {
            Clear(); Room(); Calm(); Blow(_ => new Vec3d());
            var ba = sapi.World.BlockAccessor;
            var o = new BlockPos(h.O.X + 45, h.Surface + 1, h.O.Z, 0);

            // ---- 1. Each burner heats ONLY its own balloon (2 balloons, 1 burner removed -> unheated bag stays cold) ----
            ClearRegion(o, -26, 26, 0, 30, -16, 16);
            void Set(int x, int y, int z, string code) { var p = o.AddCopy(x, y, z); ba.SetBlock(h.Id(code), p); ba.SetBlock(0, p, BlockLayersAccess.Fluid); }
            for (int x = -11; x <= 11; x++) Set(x, 0, 0, "horizonshulls:plywood-kapok");
            Set(0, 1, 0, "horizonshulls:helm-east"); Set(2, 1, 0, "horizonshulls:capstan");
            Set(-10, 1, 0, "horizonshulls:burner"); // ONLY aft burner; fore balloon at +10 has NO burner!
            MakeSphereBalloon(o, -10, 15, 0, 9.6, "red");
            MakeSphereBalloon(o, 10, 15, 0, 9.6, "blue");
            for (int y = 1; y <= 7; y++) { Set(-7, y, 0, "horizonshulls:rigging"); Set(7, y, 0, "horizonshulls:rigging"); }
            bool ok2 = yard.CastOff(null, o.AddCopy(2, 1, 0), out var s2);
            if (s2 != null) { s2.RaiseAnchor(); s2.Climb = 1; Run(40); s2.Climb = 0; }
            var aftBag = s2?.Bags.OrderBy(b => b.LocalCentre.X).FirstOrDefault();
            var foreBag = s2?.Bags.OrderByDescending(b => b.LocalCentre.X).FirstOrDefault();
            double outC = s2?.Body.OutsideCelsius ?? 15;
            Check("each burner heats only the balloon above it (unburned bag stays cold)",
                ok2 && s2 != null && s2.Bags.Count == 2 && aftBag != null && foreBag != null && aftBag.Celsius > outC + 25 && foreBag.Celsius < outC + 2,
                $"bags={s2?.Bags.Count}, flying={s2?.Flying}, heavy={s2?.TooHeavy}, mass={s2?.Mass:0}, aft={aftBag?.Celsius:0.0}C, fore={foreBag?.Celsius:0.0}C, out={outC:0.0}C");
            Clear(); yield return .05;

            // ---- 2. Four corner balloons fly level with an off-center heavy crate on starboard (+Z) ----
            // Launch from flat solid land (x = 95..117, well clear of the pool and cliff) so the tall 4-balloon rig sits level before takeoff.
            var oLand = new BlockPos(h.O.X + 106, h.Surface + 1, h.O.Z, 0);
            ClearRegion(oLand, -24, 24, 0, 34, -24, 24);
            void SetL(int x, int y, int z, string code) { var p = oLand.AddCopy(x, y, z); ba.SetBlock(h.Id(code), p); ba.SetBlock(0, p, BlockLayersAccess.Fluid); }
            // Light H-frame kapok deck connecting all 4 corners (x = -11,+11; z = -10,+10)
            for (int x = -11; x <= 11; x++) SetL(x, 0, 0, "horizonshulls:plywood-kapok");
            for (int z = -10; z <= 10; z++)
            {
                SetL(-11, 0, z, "horizonshulls:plywood-kapok");
                SetL(11, 0, z, "horizonshulls:plywood-kapok");
                SetL(0, 0, z, "horizonshulls:plywood-kapok");
            }
            SetL(0, 1, 0, "horizonshulls:helm-east"); SetL(2, 1, 0, "horizonshulls:capstan");
            foreach (var (bx, bz) in new[] { (-11, -10), (-11, 10), (11, -10), (11, 10) })
            {
                SetL(bx, 1, bz, "horizonshulls:burner");
                MakeSphereBalloon(oLand, bx, 15, bz, 9.2, bz > 0 ? "red" : "blue");
                for (int y = 1; y <= 7; y++) SetL(bx, y, bz + (bz > 0 ? -1 : 1), "horizonshulls:rigging");
            }
            // Heavy asymmetric ballast block on starboard (+Z = +7): ~377 kg oak slab creating strong starboard roll moment
            SetL(0, 1, 7, "game:plankslab-oak-down-free");
            bool ok4 = yard.CastOff(null, oLand.AddCopy(2, 1, 0), out var s4);
            double maxTilt = 99, avgTilt = 99, stbdAvgC = 0, portAvgC = 0, height4 = 0;
            if (ok4 && s4 != null)
            {
                s4.RaiseAnchor();
                Up(s4, 10);
                Run(35, () => Keep(s4));
                var tilts = new List<double>();
                Run(15, () => { Keep(s4); tilts.Add(Tilt(s4.Body)); });
                maxTilt = tilts.Max(); avgTilt = tilts.Average();
                height4 = s4.Height(ba);
                var stbd = s4.Bags.Where(b => b.LocalCentre.Z > 0).ToList();
                var port = s4.Bags.Where(b => b.LocalCentre.Z < 0).ToList();
                stbdAvgC = stbd.Average(b => b.Celsius); portAvgC = port.Average(b => b.Celsius);
                Log($"  4-bag diag: WeightAt=({s4.Body.WeightAt.X:0.00},{s4.Body.WeightAt.Y:0.00},{s4.Body.WeightAt.Z:0.00}) CoM=({s4.Body.LocalCenterOfMass.X:0.00},{s4.Body.LocalCenterOfMass.Y:0.00},{s4.Body.LocalCenterOfMass.Z:0.00}) pitch={Pitch(s4):0.0} bags=[{string.Join(", ", s4.Bags.Select(b => $"({b.LocalCentre.X:0.0},{b.LocalCentre.Z:0.0})={b.Celsius:0.0}C/{b.LiftKg:0}kg"))}]");

                // Moderate #6 check: remove 1 burner in flight while its bag is still warm -> remaining 3 heated bags must NOT double-count unheated lift and overshoot altitude!
                var dropBurner = s4.Body.GetBlockPositions().FirstOrDefault(p => s4.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner" && p.Z < 0 && p.X < 0);
                double yBeforeDrop = s4.Body.Position.Y, maxClimbAfterDrop = 0;
                if (dropBurner != null)
                {
                    s4.Body.SetBlock(dropBurner.X, dropBurner.Y, dropBurner.Z, "game:air");
                    Run(20, () => { Keep(s4); maxClimbAfterDrop = Math.Max(maxClimbAfterDrop, s4.Body.Position.Y - yBeforeDrop); });
                }
                double cooledC = s4.Bags.OrderBy(b => b.LocalCentre.X + b.LocalCentre.Z).First().Celsius;
                Check("removing one burner while its bag is warm does not overshoot altitude",
                    dropBurner != null && s4.Flying && maxClimbAfterDrop < 2.5 && cooledC < stbdAvgC - 5,
                    $"overshoot={maxClimbAfterDrop:0.00} b, cooled={cooledC:0.0}C vs stbd={stbdAvgC:0.0}C");
            }
            Check("a ship with a small balloon at each corner flies level with a heavy crate on one side",
                ok4 && s4 != null && s4.Bags.Count == 4 && s4.Flying && height4 > 4 && avgTilt < 4.0 && maxTilt < 6.0 && stbdAvgC > portAvgC + 3,
                $"bags={s4?.Bags.Count}, flying={s4?.Flying}, heavy={s4?.TooHeavy}, mass={s4?.Mass:0}, lift={s4?.MostLift:0}, h={height4:0.0} b, avgTilt={avgTilt:0.00} deg, maxTilt={maxTilt:0.00} deg, stbd={stbdAvgC:0.0}C vs port={portAvgC:0.0}C");
            Clear(); yield return .05;

            // ---- 3. RopeWerks ItemCoil.Longest >= 100 blocks (supports 70+ block balloon ropes in survival) ----
            var coilItem = sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) as ItemCoil;
            var joinRecipe = sapi.World.GridRecipes.FirstOrDefault(r => r.Name?.Path == "join" && r.Output?.ResolvedItemStack?.Collectible == coilItem);
            bool coilOk = ItemCoil.Longest >= 100 && coilItem != null && joinRecipe != null;
            double joinedLen = 0;
            if (coilOk)
            {
                var inv = new DummyInventory(sapi, 4);
                inv[0].Itemstack = coilItem.Roll(50);
                inv[1].Itemstack = coilItem.Roll(35);
                var outSlot = new DummySlot(coilItem.Roll(10));
                coilItem.OnCreatedByCrafting(new[] { inv[0], inv[1] }, outSlot, joinRecipe);
                joinedLen = outSlot.Itemstack == null ? 0 : ItemCoil.LengthOf(outSlot.Itemstack);
                coilOk = Math.Abs(joinedLen - 85.0) < 0.2;
            }
            Check("coils can be joined beyond 60 blocks (up to 100 blocks)", coilOk, $"Longest={ItemCoil.Longest}, 50+35={joinedLen:0.0}");

            // ---- 4. Pulleys & leather belts: gear ratios (2:1 / 0.5:1), validation refusals, in-flight break & rotated LayUp ----
            ClearRegion(o, -26, 26, 0, 34, -18, 18);
            // Build twin-propeller airship driven via Large->Small (2:1) pulleys across open 3-block gaps on port and starboard!
            for (int x = -8; x <= 8; x++) for (int z = -2; z <= 2; z++) Set(x, 0, z, "horizonshulls:plywood-kapok");
            for (int z = -5; z <= 5; z++) Set(-5, 0, z, "horizonshulls:plywood-kapok");
            Set(0, 1, 0, "horizonshulls:burner"); Set(1, 1, 0, "horizonshulls:burner"); Set(-1, 1, 0, "horizonshulls:burner");
            Set(3, 1, 0, "horizonshulls:helm-east"); Set(6, 1, 0, "horizonshulls:capstan");
            // Engine at (-4,1,0) facing east -> shaft exits west into (-5,1,0) Large pulley (axis X)
            // Driven small pulleys at (-5,1,-4) and (-5,1,+4) (open 3-block air gap at z=-3,-2,-1 and z=+1,+2,+3!) -> propellers at (-6,1,-4) and (-6,1,+4)!
            Set(-4, 1, 0, "horizonshulls:engine-east");
            Set(-5, 1, 0, "horizonshulls:pulley-large-east");
            Set(-5, 1, -4, "horizonshulls:pulley-small-east"); Set(-6, 1, -4, "horizonshulls:propeller-east");
            Set(-5, 1, 4, "horizonshulls:pulley-small-east"); Set(-6, 1, 4, "horizonshulls:propeller-east");
            // Clear the belt gaps explicitly at (-5,1,-3..-1) and (-5,1,1..3)
            foreach (int gz in new[] { -3, -2, -1, 1, 2, 3 }) ba.SetBlock(0, o.AddCopy(-5, 1, gz));
            // Also test small->large step-down ratio (0.5x) and full refusal/cleanup/transform rules on a separate dry bench
            Set(10, 1, 0, "horizonshulls:pulley-small-east");
            Set(10, 1, 4, "horizonshulls:pulley-large-east");
            Set(10, 1, 2, "game:planks-oak-ud"); // blocker for refusal check
            bool blockedRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, 4), out var whyBlock) && whyBlock == "belt-blocked";
            ba.SetBlock(0, o.AddCopy(10, 1, 2));
            Set(11, 1, 4, "horizonshulls:pulley-large-east"); // off-plane
            bool planeRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(11, 1, 4), out var whyPlane) && whyPlane == "belt-plane";
            Set(10, 1, -3, "horizonshulls:pulley-large-north"); // wrong axis
            bool axisRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, -3), out var whyAxis) && whyAxis == "belt-axis";
            Set(10, 1, 18, "horizonshulls:pulley-large-east"); // span > 16 blocks
            bool spanRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, 18), out var whySpan) && whySpan == "belt-span";
            bool sameRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, 0), out var whySame) && whySame == "belt-same";
            bool dimRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), new BlockPos(o.X + 10, o.Y + 1, o.Z + 4, 1), out _);
            bool benchLinked = BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, 4), out _);
            bool alreadyRefused = !BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, 4), out var whyAlready) && whyAlready == "belt-already";
            // Programmatic SetBlock(0) must clear partner's link cleanly WITHOUT dropping a free belt entity on the ground!
            int beltDropsBefore = sapi.World.GetEntitiesAround(o.AddCopy(10, 1, 0).ToVec3d(), 8, 8, e => e is EntityItem ei && ei.Itemstack?.Collectible?.Code?.Path == "belt").Length;
            ba.SetBlock(0, o.AddCopy(10, 1, 0));
            int partnerLinksAfterRemove = (ba.GetBlockEntity(o.AddCopy(10, 1, 4)) as BlockEntityPulley)?.LinkCount ?? -1;
            int beltDropsAfter = sapi.World.GetEntitiesAround(o.AddCopy(10, 1, 0).ToVec3d(), 8, 8, e => e is EntityItem ei && ei.Itemstack?.Collectible?.Code?.Path == "belt").Length;
            bool cleanRemove = partnerLinksAfterRemove == 0 && beltDropsAfter == beltDropsBefore;
            // Survival unlink (dropBelts: true) drops exactly 1 belt and clears partner; unloaded-chunk partner drops 0 (no cross-chunk dup)
            Set(10, 1, 0, "horizonshulls:pulley-small-east");
            bool relinkOk = BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(10, 1, 0), o.AddCopy(10, 1, 4), out _);
            int dropSurv = BlockEntityPulley.BreakLinksInWorld(sapi.World, o.AddCopy(10, 1, 0), dropBelts: true);
            var droppedBelts = sapi.World.GetEntitiesAround(o.AddCopy(10, 1, 0).ToVec3d(), 8, 8, e => e is EntityItem ei && ei.Itemstack?.Collectible?.Code?.Path == "belt");
            int beltDropsAfterSurv = droppedBelts.Length;
            foreach (var e in droppedBelts) e.Die(EnumDespawnReason.Removed);
            bool survivalDropOk = relinkOk && dropSurv == 1 && beltDropsAfterSurv == beltDropsBefore + 1 && ((ba.GetBlockEntity(o.AddCopy(10, 1, 4)) as BlockEntityPulley)?.LinkCount ?? -1) == 0;
            // OnTransformed flipAxis + 90-deg rotation check
            var txTree = new Vintagestory.API.Datastructures.TreeAttribute();
            BlockEntityPulley.WriteLinks(txTree, new[] { new Vec3i(0, 0, 4) });
            new BlockEntityPulley().OnTransformed(sapi.World, txTree, 90, null, null, EnumAxis.Z);
            var txOut = new List<Vec3i>(); BlockEntityPulley.ReadLinks(txTree, txOut);
            bool transformFlipOk = txOut.Count == 1 && txOut[0].X == 4 && txOut[0].Y == 0 && txOut[0].Z == 0;
            // Clean up refusal bench blocks
            foreach (var q in new[] { (10, 1, 0), (10, 1, 4), (11, 1, 4), (10, 1, -3), (10, 1, 18) }) ba.SetBlock(0, o.AddCopy(q.Item1, q.Item2, q.Item3));

            bool linkPort = BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(-5, 1, 0), o.AddCopy(-5, 1, -4), out var whyL1);
            bool linkStbd = BlockEntityPulley.LinkInWorld(sapi.World, o.AddCopy(-5, 1, 0), o.AddCopy(-5, 1, 4), out var whyL2);

            // Overhead balloon so this twin-prop belt ship flies comfortably!
            MakeSphereBalloon(o, 0, 18, 0, 12.2, "plain");
            for (int y = 1; y <= 7; y++) { Set(-3, y, -2, "horizonshulls:rigging"); Set(-3, y, 2, "horizonshulls:rigging"); Set(3, y, -2, "horizonshulls:rigging"); Set(3, y, 2, "horizonshulls:rigging"); }

            bool okBelt = yard.CastOff(null, o.AddCopy(6, 1, 0), out var sb);
            double ratioP = 0, ratioS = 0, symYaw = 99, asymYaw = 0; int propsBefore = 0, propsAfter = 0; bool layUpKeptBelt = false;
            if (okBelt && sb != null)
            {
                sb.RaiseAnchor();
                Run(.2);
                propsBefore = sb.Drive.All.Sum(sh => sh.Propellers.Count);
                if (sb.Drive.All.Count > 0 && sb.Drive.All[0].Propellers.Count == 2)
                {
                    ratioP = Math.Abs(sb.Drive.All[0].Propellers[0].Hand);
                    ratioS = Math.Abs(sb.Drive.All[0].Propellers[1].Hand);
                }
                Warm(sb, .98);
                sb.Climb = 1; Run(10, () => Keep(sb)); sb.Climb = 0; Run(12, () => Keep(sb));
                // Symmetric full steam -> flies straight
                sb.SetSteam(1); Run(12, () => Keep(sb));
                double hSym0 = Heading(sb); Run(8, () => Keep(sb)); symYaw = Math.Abs(Diff(Heading(sb), hSym0));
                // Break the PORT belt in flight! Downstream port propeller stops -> starboard thrust yaws/turns ship strongly!
                var portPulleyCell = sb.Body.GetBlockPositions().FirstOrDefault(p => sb.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:pulley-small-east" && p.Z < 0);
                if (portPulleyCell != null) BlockEntityPulley.BreakLinksAboard(sb.Body, portPulleyCell, sapi.World, null);
                Run(.2, () => Keep(sb));
                propsAfter = sb.Drive.All.Sum(sh => sh.Propellers.Count);
                double hAsym0 = Heading(sb); Run(14, () => Keep(sb)); asymYaw = Math.Abs(Diff(Heading(sb), hAsym0));
                // Test 90-deg rotated LayUp preserves the remaining starboard belt link!
                sb.SetSteam(0);
                sb.Body.SetPose(new Vec3d(o.X + 4, h.Surface + 1.0 + sb.Keel, o.Z), new AtlasQuatD(0, Math.Sin(Math.PI / 4), 0, Math.Cos(Math.PI / 4)));
                sb.Body.LinearVelocity = new Vec3d(); sb.Body.AngularVelocity = new Vec3d();
                sb.Climb = -1; for (int k = 0; k < 25 && sb.Flying; k++) Run(1); sb.Climb = 0;
                sb.Body.LinearVelocity = new Vec3d(); sb.Body.AngularVelocity = new Vec3d();
                bool laid = yard.LayUp(null, sb);
                int sb2Props = -1; double sb2Hand = 0;
                if (laid)
                {
                    BlockPos capFound = null;
                    ba.WalkBlocks(o.AddCopy(-18, -2, -18), o.AddCopy(22, 6, 18), (blk, x, y, z) => { if (blk.Code?.ToString() == "horizonshulls:capstan") capFound = new BlockPos(x, y, z, 0); });
                    if (capFound != null && yard.CastOff(null, capFound, out var sb2) && sb2 != null)
                    {
                        Run(.2);
                        sb2Props = sb2.Drive.All.Sum(sh => sh.Propellers.Count);
                        sb2Hand = sb2Props > 0 ? Math.Abs(sb2.Drive.All[0].Propellers[0].Hand) : 0;
                        layUpKeptBelt = sb2Props == 1 && Math.Abs(sb2Hand - 2.0) < 0.01;
                    }
                }
                Log($"  pulley layUp: laid={laid}, sb2Props={sb2Props}, sb2Hand={sb2Hand:0.00}");
            }
            Check("pulleys refuse invalid spans (blocked, off-plane, wrong axis, too long, duplicate, self, wrong dim), clean up without free drops on SetBlock(0), refund on survival unlink, and transform with flip+rotation",
                blockedRefused && planeRefused && axisRefused && spanRefused && sameRefused && dimRefused && benchLinked && alreadyRefused && cleanRemove && survivalDropOk && transformFlipOk && linkPort && linkStbd,
                $"blocked={blockedRefused}, plane={planeRefused}, axis={axisRefused}, span={spanRefused}, same={sameRefused}, dim={dimRefused}, already={alreadyRefused}, cleanRemove={cleanRemove}(partner={partnerLinksAfterRemove},drops={beltDropsBefore}->{beltDropsAfter}), survDrop={survivalDropOk}, flipRot={transformFlipOk}, link={linkPort}/{linkStbd} ({whyL1}/{whyL2})");
            Check("large pulley driving small pulley across a gap turns 2x faster, breaking a belt in flight stops its propeller and turns the ship, and rotated LayUp keeps the belt",
                propsBefore == 2 && Math.Abs(ratioP - 2.0) < 0.01 && Math.Abs(ratioS - 2.0) < 0.01 && symYaw < 4.0 && propsAfter == 1 && asymYaw > 12.0 && layUpKeptBelt,
                $"props={propsBefore}->{propsAfter}, ratios={ratioP:0.00}/{ratioS:0.00}, symYaw={symYaw:0.0} deg, asymYaw={asymYaw:0.0} deg, layUpRot={layUpKeptBelt}");

            // Also verify small->large step-down ratio (0.5x speed, 2x torque) in Shafts.Find directly
            var stepDownCells = new[] { new BlockPos(0, 0, 0, 0), new BlockPos(-1, 0, 0, 0), new BlockPos(-1, 0, 4, 0), new BlockPos(-2, 0, 4, 0) };
            string StepCode(int x, int y, int z) => (x, y, z) switch
            {
                (0, 0, 0) => "horizonshulls:engine-east",
                (-1, 0, 0) => "horizonshulls:pulley-small-east",
                (-1, 0, 4) => "horizonshulls:pulley-large-east",
                (-2, 0, 4) => "horizonshulls:propeller-east",
                _ => null
            };
            IEnumerable<BlockPos> StepBelts(int x, int y, int z) => (x, y, z) == (-1, 0, 0) ? new[] { new BlockPos(-1, 0, 4, 0) } : Array.Empty<BlockPos>();
            var sdDrive = Shafts.Find(stepDownCells, StepCode, StepBelts);
            double sdHand = sdDrive.All.FirstOrDefault()?.Propellers.FirstOrDefault().Hand ?? 0;
            Check("small pulley driving large pulley halves speed (0.5x) and doubles torque",
                Math.Abs(Math.Abs(sdHand) - 0.5) < 0.01,
                $"hand={sdHand:0.00}");

            Clear(); Blow(_ => new Vec3d()); yield return .05;
        }

        /// <summary>Flat rafts on still water, from forty kilograms on a square block down to seven. Nothing pushes them, so they have to lie there.</summary>
        IEnumerable<double> LightRafts()
        {
            Clear(); Room(); Calm(); Blow(_ => new Vec3d()); yield return .2;
            foreach (int heavy in new[] { 40, 29, 13, 6 })
            {
                var b = atlas.CreateBody("raft", At(45, 0).ToVec3d().Add(0, 1, 0)); int n = 0;
                for (int x = 0; x < 15; x++) for (int z = 0; z < 3; z++, n++) b.SetBlock(x, 0, z, (n + 1) * heavy / 45 > n * heavy / 45 ? "horizonshulls:planking-oak" : "horizonshulls:plywood-kapok");
                double y0 = b.Position.Y, high = 0, quick = 0, leans = 0, t = 0; Run(20, () => { t += .05; high = Math.Max(high, b.Position.Y - y0); leans = Math.Max(leans, Tilt(b)); if (t > 10) quick = Math.Max(quick, Math.Abs(b.LinearVelocity.Y)); });
                Check($"a raft of {b.Mass / 45:0} kg on a square block lies still on still water", high < .3 && quick < .1 && leans < 5, $"{b.Mass:0} kg on 45 square blocks: {high:0.00} blocks up at most, after ten seconds it still moves {quick:0.00} a second, leaned {leans:0} degrees");
                Clear(); yield return .1;
            }
        }

        /// <summary>#19 before-restart: big balloon 70 blocks up + two small balloons 25 blocks up carry one hull and sway in a gust.</summary>
        IEnumerable<double> BeforeMultiBalloonRestart()
        {
            Clear(); Room(); Calm(); Blow(_ => new Vec3d());
            var ba = sapi.World.BlockAccessor;
            var o = new BlockPos(h.O.X + 45, h.Surface + 1, h.O.Z, 0);
            ClearRegion(o, -26, 26, 0, 100, -18, 18);
            void Set(int x, int y, int z, string code) { var p = o.AddCopy(x, y, z); ba.SetBlock(h.Id(code), p); ba.SetBlock(0, p, BlockLayersAccess.Fluid); }
            // Of planks, 39 kg on a square block. A raft of plywood weighs seven, and the water throws anything under thirty-five into the air: that is another check, LightRafts.
            for (int x = -7; x <= 7; x++) for (int z = -1; z <= 1; z++) Set(x, 0, z, "horizonshulls:planking-larch");
            Set(0, 1, 0, "horizonshulls:burner"); Set(-7, 1, 0, "horizonshulls:burner"); Set(7, 1, 0, "horizonshulls:burner");
            Set(3, 1, 0, "horizonshulls:helm-east"); Set(5, 1, 0, "horizonshulls:capstan");

            // Big balloon 70 blocks up (center y = 81, bottom y = 70, r = 12.0) + two small balloons 25 blocks up (fore x=+12, aft x=-12, center y = 34, bottom y = 26, r = 8.5)
            var bigBlocks = MakeSphereBalloon(o, 0, 81, 0, 12.0, "red");
            var aftBlocks = MakeSphereBalloon(o, -12, 34, 0, 8.5, "blue");
            var foreBlocks = MakeSphereBalloon(o, 12, 34, 0, 8.5, "green");

            var flax = new RopeSpec { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = 4 * 9810, KgPerBlock = .35, Thickness = .07, Stretch = .08, Straight = false };
            void TieToBalloon(List<BlockPos> bagBlocks, int hx, int hz, int tx, int tz)
            {
                var low = o.AddCopy(hx, 0, hz);
                var top = bagBlocks.OrderBy(p => p.Y * 2 + Math.Abs(p.X - (o.X + tx)) + Math.Abs(p.Z - (o.Z + tz))).First();
                var a = low.ToVec3d().Add(.5, 1.03, .5); var b = top.ToVec3d().Add(.5, -.03, .5);
                double len = a.DistanceTo(b);
                atlas.AddRope(flax, RopeEnd.ToWorld(a, low), RopeEnd.ToWorld(b, top), len, len, new[] { a, b });
            }
            // 4 long ropes (>65 blocks!) to big balloon 70 up
            foreach (var (hx, hz, tx, tz) in new[] { (-3, -1, -3, -3), (-3, 1, -3, 3), (3, -1, 3, -3), (3, 1, 3, 3) }) TieToBalloon(bigBlocks, hx, hz, tx, tz);
            // 4 ropes (~25 blocks) to each small balloon 25 up
            foreach (var (hx, hz, tx, tz) in new[] { (-7, -1, -14, -2), (-7, 1, -14, 2), (-5, -1, -10, -2), (-5, 1, -10, 2) }) TieToBalloon(aftBlocks, hx, hz, tx, tz);
            foreach (var (hx, hz, tx, tz) in new[] { (7, -1, 14, -2), (7, 1, 14, 2), (5, -1, 10, -2), (5, 1, 10, 2) }) TieToBalloon(foreBlocks, hx, hz, tx, tz);

            int ropesBefore = atlas.Ropes.Count;
            double maxRopeLen = atlas.Ropes.Max(r => r.Length);
            bool ok = yard.CastOff(null, o.AddCopy(5, 1, 0), out var s);
            Check("big balloon 70 up and two small ones 25 up launch together on long ropes",
                ok && s != null && s.Balloons.Count == 3 && ropesBefore == 12 && maxRopeLen > 65,
                $"ok={ok}, balloons={s?.Balloons.Count}, ropes={ropesBefore}, maxLen={maxRopeLen:0.0}");
            if (!ok || s == null) yield break;

            // Space in the same moment: the balloons must be warm all the same, or they fall on the hull and turn her over
            s.RaiseAnchor();
            s.Climb = 1;
            var bigBag = s.Balloons.OrderByDescending(b => b.Position.Y).First();
            double leans = 0, over = double.MaxValue, sagged = 0, began = bigBag.Position.Y - s.Body.Position.Y;
            void Rises() { leans = Math.Max(leans, Tilt(s.Body)); over = Math.Min(over, s.Balloons.Count == 0 ? -99 : s.Balloons.Min(b => b.Position.Y - s.Body.Position.Y)); sagged = Math.Max(sagged, began - (bigBag.Position.Y - s.Body.Position.Y)); }
            double took = 0; for (; took < 300 && !(s.Flying && s.Height(ba) >= 14.0); took += .5) Run(0.5, Rises);
            Check("whoever climbs in the moment of casting off has warm balloons: they stay up, and the hull stays upright", s.Flying && leans < 25 && over > 15 && sagged < 10,
                $"14 blocks up after {took:0} s, leaned {leans:0} degrees at most, the lowest balloon was never less than {over:0.0} above her, the big one came down {sagged:0.0}");
            s.Climb = 0;
            // at rest at the altitude she is to hold, before the wind comes
            double calm = 0; for (double t = 0; t < 180 && calm < 5; t += .5) { Run(.5); calm = Math.Abs(s.Body.Position.Y - s.Keel - s.HeldHeight) < 1.5 ? calm + .5 : 0; }
            Check("let go of the key, she comes to rest at her altitude", calm >= 5, $"to hold {s.HeldHeight - h.Surface - 1:0.0} over the water, is at {s.Body.Position.Y - s.Keel - h.Surface - 1:0.0}");
            double hCalm = s.Height(ba);
            double relZ0 = bigBag.Position.Z - s.Body.Position.Z;
            // Apply crosswind gust and reversal (stays inside loaded harbour so no artificial body-only teleport) and verify sway without snapping any ropes
            Blow(_ => new Vec3d(0, 0, 5.0));
            double maxSway = 0;
            Run(11, () => { maxSway = Math.Max(maxSway, Math.Abs((bigBag.Position.Z - s.Body.Position.Z) - relZ0)); });
            Blow(_ => new Vec3d(0, 0, -5.0));
            Run(11, () => { maxSway = Math.Max(maxSway, Math.Abs((bigBag.Position.Z - s.Body.Position.Z) - relZ0)); });
            Blow(_ => new Vec3d());
            Run(10);
            double told = s.HeldHeight, off = s.Body.Position.Y - s.Keel - told;          // the air below her also changes with the ground: what counts is the altitude that she is to hold
            s.Body.SetTag("hullsrobot.told", told.ToString("0.###", CultureInfo.InvariantCulture));
            Check("three balloons on long ropes hold their altitude through a gust and its reversal", Math.Abs(off) < 4,
                $"to hold {told - h.Surface - 1:0.0} over the water, is {off:+0.0;-0.0} off it; {hCalm:0.0} of air below her before the gust, {s.Height(ba):0.0} after");
            Check("all three balloons carry one hull and sway in a gust without snapping",
                s.Flying && hCalm > 5 && s.Balloons.Count == 3 && atlas.Ropes.Count == 12 && maxSway > 0.4 && maxSway < 30,
                $"flying={s.Flying}, heavy={s.TooHeavy}, mass={s.Mass:0}, lift={s.MostLift:0}, h={hCalm:0.0} b, balloons={s.Balloons.Count}, ropes={atlas.Ropes.Count}, bigSway={maxSway:0.00} b");
            yield return .5;
        }

        /// <summary>#19 after-restart: verifies the 3-balloon 70-block-rope rig survived save/load intact and stays aloft.</summary>
        IEnumerable<double> AfterMultiBalloonRestart()
        {
            Calm(); Blow(_ => new Vec3d());
            yield return .5;
            var body = atlas.GetAllBodies().FirstOrDefault(b => b.Tags.ContainsKey(Ship.BowTag));
            var s = body == null ? null : yard.Get(body.Id);
            if (s != null) Run(12);          // not moved back into the harbour on the way: that leaves the ropes behind, and they tear
            double hAfter = s == null ? 0 : s.Height(sapi.World.BlockAccessor);
            if (s != null)
            {
                bool wrote = s.Body.Tags.TryGetValue("hullsrobot.told", out var text) & double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double told); double off = s.Body.Position.Y - s.Keel - told;
                Check("three balloons on long ropes come back from a restart at the altitude they were to hold", wrote && Math.Abs(s.HeldHeight - told) < .1 && Math.Abs(off) < 4,
                    $"{(wrote ? "" : "NOT FOUND, the altitude from before the restart: ")}told {told - h.Surface - 1:0.0} over the water before, {s.HeldHeight - h.Surface - 1:0.0} after, is {off:+0.0;-0.0} off it");
            }
            double maxLen = atlas.Ropes.Count == 0 ? 0 : atlas.Ropes.Max(r => r.Length);
            Check("three balloons on 70-block and 25-block ropes survive server restart intact",
                s != null && s.Flying && s.Balloons.Count == 3 && atlas.Ropes.Count == 12 && maxLen > 65 && hAfter > 4,
                $"flying={s?.Flying}, balloons={s?.Balloons.Count}, ropes={atlas.Ropes.Count}, maxLen={maxLen:0.0}, h={hAfter:0.0} b");
            Clear(); yield return .05;
        }
    }
}
