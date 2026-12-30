using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using HeavyWorld;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>
    /// Tests for Heavy World building collapse (#55), rider weight on free ships (#67),
    /// and laying up a ship with villagers and animals aboard (#37).
    /// </summary>
    public sealed partial class Robot
    {
        BlockPos yardSite;

        /// <summary>A solid earth test pad (rock + 1 block of soil below Y=0) high above the harbour.</summary>
        void SolidPad(int half = 28, int height = 36, int depth = 5)
        {
            Blow(_ => new Vec3d());
            yardSite ??= At(40, 0).AddCopy(0, 44, 0);
            var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            int soil = h.Id("game:soil-medium-none"), rock = h.Id("game:rock-granite");
            var p = new BlockPos(0);
            for (int x = -half; x <= half; x++)
                for (int z = -half; z <= half; z++)
                    for (int y = -depth; y < height; y++)
                    {
                        p.Set(yardSite.X + x, yardSite.Y + y, yardSite.Z + z);
                        ba.SetBlock(y == -1 ? soil : y < -1 ? rock : 0, p);
                    }
            ba.Commit();
            foreach (var e in sapi.World.LoadedEntities.Values.OfType<EntityItem>().ToList()) e.Die();
        }

        List<ISubGridBody> FallenBuildings => atlas.GetAllBodies().Where(Buildings.IsBuilding).ToList();

        void StepWorld(double sec, Action each = null)
        {
            int n = Math.Max(1, (int)Math.Round(sec * 20));
            for (int i = 0; i < n; i++)
            {
                HeavyWorldSystem.Structures?.Tick(0.05f);
                if (i % 2 == 0) HeavyWorldSystem.Woods?.Tick(0.1f);
                Run(0.05);
                each?.Invoke();
            }
        }

        void Put(int x, int y, int z, string code) =>
            sapi.World.BlockAccessor.SetBlock(code == null ? 0 : h.Id(code), yardSite.AddCopy(x, y, z));

        void Break(int x, int y, int z) =>
            sapi.World.BlockAccessor.BreakBlock(yardSite.AddCopy(x, y, z), null);

        // ------------------------------------------------------------ #55: core mechanics (steps 1, 2, 3, claims, NBT, settle)

        IEnumerable<double> BuildingsBasics()
        {
            Clear();
            bool prev = sapi.World.Config.GetBool("heavyWorldBuildings");
            try
            {
                // 0. World-config guard: disabled in old worlds until enabled.
                SolidPad();
                sapi.World.Config.SetBool("heavyWorldBuildings", false);
                for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) Put(x, 2, z, "game:planks-oak-ud");
                Put(0, 0, 0, "game:log-placed-oak-ud"); Put(0, 1, 0, "game:log-placed-oak-ud");
                Break(0, 0, 0); StepWorld(1.5);
                Check("off in old worlds until switched on", FallenBuildings.Count == 0 && sapi.World.BlockAccessor.GetBlock(yardSite.AddCopy(0, 2, 0)).Id != 0, $"{FallenBuildings.Count} fallen bodies");

                sapi.World.Config.SetBool("heavyWorldBuildings", true);
                yield return .05;

                // 1. Roof on 4 corner posts: stands until last post goes, then falls as one piece.
                SolidPad();
                int[] cx = { -2, 2 }, cz = { -2, 2 };
                foreach (int x in cx) foreach (int z in cz) for (int y = 0; y < 3; y++) Put(x, y, z, "game:log-placed-oak-ud");
                for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) Put(x, 3, z, "game:planks-oak-ud");
                for (int x = -2; x <= 2; x++) { Put(x, 4, -2, "game:slantedroofing-oak-south-free"); Put(x, 4, 2, "game:slantedroofing-oak-north-free"); }
                // Knock out 3 posts: must still stand.
                Break(-2, 0, -2); Break(2, 0, -2); Break(-2, 0, 2);
                StepWorld(1.0);
                bool stood3 = FallenBuildings.Count == 0;
                // Knock out last post: must fall as one piece and come to rest.
                Break(2, 0, 2);
                StepWorld(4.0);
                var roof = FallenBuildings;
                Check("a roof falls when its last post goes, and not before", stood3 && roof.Count == 1 && roof[0].BlockCount >= 30 && roof[0].Position.Y < yardSite.Y + 2.8,
                    $"stood with 1 post={stood3}, pieces={roof.Count}, blocks={(roof.Count > 0 ? roof[0].BlockCount : 0)}, y={(roof.Count > 0 ? roof[0].Position.Y - yardSite.Y : -1):0.00}, sleep={(roof.Count > 0 && roof[0].IsSleeping)}");
                Clear(); yield return .05;

                // 2. Bridge supported at both ends: stands while both hold, snaps and falls when one end is cut.
                SolidPad();
                for (int y = 0; y < 4; y++) { Put(0, y, 0, "game:cobblestone-granite"); Put(15, y, 0, "game:cobblestone-granite"); }
                for (int x = 1; x <= 14; x++) Put(x, 3, 0, "game:planks-oak-ud");
                // Touch a non-supporting decoration near the bridge to verify it stands with both ends.
                Put(7, 4, 0, "game:planks-oak-ud"); Break(7, 4, 0); StepWorld(1.0);
                bool bridgeStood = FallenBuildings.Count == 0;
                // Cut the far end: 14-block oak cantilever exceeds oak bending limit (~10 blocks) -> snaps!
                Break(15, 3, 0); StepWorld(4.0);
                var bridge = FallenBuildings;
                Check("a bridge stands on both banks and snaps when one end is cut", bridgeStood && bridge.Count >= 1 && bridge.Sum(b => b.BlockCount) >= 10,
                    $"stood={bridgeStood}, pieces={bridge.Count}, fallen blocks={bridge.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;

                // 3. Balcony: 2-wide x 4-long brick balcony on a stone wall with 2 corner posts; stands until last post goes.
                SolidPad();
                for (int z = -1; z <= 2; z++) for (int y = 0; y < 5; y++) Put(0, y, z, "game:cobblestone-granite");
                for (int x = 1; x <= 4; x++) for (int z = 0; z <= 1; z++) Put(x, 3, z, "game:claybricks-good-fire");
                for (int y = 0; y < 3; y++) { Put(4, y, 0, "game:log-placed-oak-ud"); Put(4, y, 1, "game:log-placed-oak-ud"); }
                Break(4, 2, 0); StepWorld(1.0);
                bool balcStood = FallenBuildings.Count == 0;
                Break(4, 2, 1); StepWorld(4.0);
                var balc = FallenBuildings;
                Check("a balcony falls when its last post goes, and not before", balcStood && balc.Count >= 1 && balc.Sum(b => b.BlockCount) >= 7,
                    $"stood on 1 post={balcStood}, pieces={balc.Count}, fallen={balc.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;

                // 4. Material bending strengths: oak beam reaches 6 blocks, brick shelf snaps at 4 blocks.
                SolidPad();
                for (int y = 0; y < 5; y++) { Put(-6, y, 0, "game:cobblestone-granite"); Put(6, y, 0, "game:cobblestone-granite"); }
                // Build oak beam 6 blocks out (placed one by one via OnPlaced).
                for (int x = 1; x <= 6; x++) { Put(-6 + x, 3, 0, "game:planks-oak-ud"); HeavyWorldSystem.Structures.OnPlaced(yardSite.AddCopy(-6 + x, 3, 0), null); StepWorld(.25); }
                bool oakHeld = FallenBuildings.Count == 0 && sapi.World.BlockAccessor.GetBlock(yardSite.AddCopy(0, 3, 0)).Id != 0;
                // Build brick shelf 4 blocks out: snaps!
                for (int x = 1; x <= 4; x++) { Put(6 + x, 3, 0, "game:claybricks-good-fire"); HeavyWorldSystem.Structures.OnPlaced(yardSite.AddCopy(6 + x, 3, 0), null); StepWorld(.25); }
                StepWorld(2.5);
                bool brickSnapped = FallenBuildings.Count >= 1 && sapi.World.BlockAccessor.GetBlock(yardSite.AddCopy(10, 3, 0)).Id == 0;
                Check("oak beam reaches far while brick shelf snaps", oakHeld && brickSnapped, $"oak 6-block held={oakHeld}, brick 4-block snapped={brickSnapped}, fallen={FallenBuildings.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;

                // 5. Mine without props: 9x9 rock cavern ceiling held by center wooden prop; caves in when prop is knocked out.
                SolidPad();
                // Build grounded 13x13x6 solid granite hillside, carve a 9x9x3 mine room inside (-4..4, Y=0..2), ceiling at Y=3.
                var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                int gran = h.Id("game:rock-granite");
                for (int x = -6; x <= 6; x++) for (int z = -6; z <= 6; z++) for (int y = 0; y <= 3; y++)
                {
                    bool room = Math.Abs(x) <= 4 && Math.Abs(z) <= 4 && y <= 2;
                    bulk.SetBlock(room ? 0 : gran, yardSite.AddCopy(x, y, z));
                }
                bulk.Commit();
                // Place center wooden prop at (0, 0..2, 0).
                for (int y = 0; y <= 2; y++) Put(0, y, 0, "game:log-placed-oak-ud");
                // Touch a non-prop wall decoration: ceiling stands while prop is there.
                Put(1, 0, 0, "game:planks-oak-ud"); Break(1, 0, 0); StepWorld(1.0);
                bool mineHeld = FallenBuildings.Count == 0;
                // Knock out the last prop: ceiling rock exceeds granite span -> caves in!
                Break(0, 2, 0); StepWorld(4.0);
                var cavein = FallenBuildings;
                Check("a mine ceiling holds with its prop and caves in when the prop goes", mineHeld && cavein.Count >= 1 && cavein.Sum(b => b.BlockCount) >= 5,
                    $"held with prop={mineHeld}, cavein pieces={cavein.Count}, blocks={cavein.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;

                // 6. Chests, barrels and doors come down whole with their contents intact, and survive settling out of sight!
                SolidPad();
                for (int y = 0; y < 3; y++) Put(0, y, 0, "game:log-placed-oak-ud");
                for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) Put(x, 3, z, "game:planks-oak-ud");
                var chestPos = yardSite.AddCopy(-1, 4, 0);
                var barrelPos = yardSite.AddCopy(1, 4, 0);
                var doorPos = yardSite.AddCopy(0, 4, 1);
                sapi.World.BlockAccessor.SetBlock(h.Id("game:chest-east"), chestPos);
                if (sapi.World.BlockAccessor.GetBlockEntity(chestPos) is BlockEntityGenericTypedContainer chestBe)
                {
                    chestBe.Inventory[0].Itemstack = Stack("game:ingot-copper", 12);
                    chestBe.MarkDirty(true);
                }
                sapi.World.BlockAccessor.SetBlock(h.Id("game:barrel"), barrelPos);
                sapi.World.BlockAccessor.SetBlock(h.Id("game:door-solid-oak"), doorPos);
                Break(0, 0, 0); StepWorld(4.0);
                var fallen = FallenBuildings;
                int ingotsAboard = 0; bool hasBarrel = false, hasDoor = false;
                if (fallen.Count == 1)
                {
                    var fb = fallen[0];
                    foreach (var c in fb.GetBlockPositions())
                    {
                        string code = fb.GetBlockCode(c.X, c.Y, c.Z);
                        if (code.StartsWith("game:barrel")) hasBarrel = true;
                        if (code.StartsWith("game:door-")) hasDoor = true;
                        if (code.StartsWith("game:chest") && atlas.LivePos(fb.Id, c.X, c.Y, c.Z) is { } lp && sapi.World.BlockAccessor.GetBlockEntity(lp) is BlockEntityContainer bc)
                            ingotsAboard += Count(bc.Inventory, "game:ingot-copper");
                    }
                }
                Check("chests, barrels and doors come down whole with what they hold", fallen.Count == 1 && ingotsAboard == 12 && hasBarrel && hasDoor,
                    $"pieces={fallen.Count}, ingots={ingotsAboard}/12, barrel={hasBarrel}, door={hasDoor}");

                // Wait for resting building piece to settle back into world blocks out of sight, and verify chest contents still survive!
                for (int i = 0; i < 30 && FallenBuildings.Count > 0; i++) StepWorld(1.0);
                int ingotsSettled = 0;
                sapi.World.BlockAccessor.WalkBlocks(yardSite.AddCopy(-6, 0, -6), yardSite.AddCopy(6, 6, 6), (b, x, y, z) =>
                {
                    if (b.Code.Path.StartsWith("chest") && sapi.World.BlockAccessor.GetBlockEntity(new BlockPos(x, y, z, 0)) is BlockEntityContainer bc)
                        ingotsSettled += Count(bc.Inventory, "game:ingot-copper");
                });
                Check("at rest out of sight it turns back into blocks with chest contents intact", FallenBuildings.Count == 0 && ingotsSettled == 12,
                    $"remaining bodies={FallenBuildings.Count}, settled ingots={ingotsSettled}/12");
                Clear(); yield return .05;

                // 7. Land claims hold: nobody can bring down a claimed house from outside it.
                SolidPad();
                for (int y = 0; y < 3; y++) Put(0, y, 0, "game:log-placed-oak-ud");
                for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) Put(x, 3, z, "game:planks-oak-ud");
                var claim = new LandClaim
                {
                    OwnedByPlayerUid = "claim-owner",
                    LastKnownOwnerName = "Owner",
                    ProtectionLevel = 1,
                    Areas = { new Cuboidi(yardSite.X - 2, yardSite.Y + 2, yardSite.Z - 2, yardSite.X + 2, yardSite.Y + 5, yardSite.Z + 2) }
                };
                sapi.World.Claims.Add(claim);
                // Break the post OUTSIDE the claim (at Y=0): claimed roof above must NOT fall!
                Break(0, 0, 0); StepWorld(2.0);
                bool claimHeld = FallenBuildings.Count == 0 && sapi.World.BlockAccessor.GetBlock(yardSite.AddCopy(0, 3, 0)).Id != 0;
                sapi.World.Claims.Remove(claim);
                Check("land claims hold against outside breaks", claimHeld, $"fallen={FallenBuildings.Count}, roof intact={sapi.World.BlockAccessor.GetBlock(yardSite.AddCopy(0, 3, 0)).Id != 0}");
                Clear(); yield return .05;

                // 8. Step 3 Impact: falling tree smashes through a thatched roof, and stays on a stone roof!
                int thatchBroken = 0, stoneBroken = 0;
                double thatchLow = 999, stoneLow = 999;
                foreach (bool isStone in new[] { false, true })
                {
                    SolidPad();
                    // Build a 7x9 roof at Y=3, X=5..11 supported on side walls (Z=-4, +4) so a tall pine felled toward +X slams right across the roof!
                    for (int y = 0; y < 3; y++) { Put(5, y, -4, "game:cobblestone-granite"); Put(11, y, -4, "game:cobblestone-granite"); Put(5, y, 4, "game:cobblestone-granite"); Put(11, y, 4, "game:cobblestone-granite"); }
                    string roofCode = isStone ? "game:cobblestone-granite" : "game:slantedroofing-thatch-north-free";
                    int beforeRoof = 0;
                    for (int x = 5; x <= 11; x++) for (int z = -4; z <= 4; z++) { Put(x, 3, z, roofCode); beforeRoof++; }
                    // Grow a tall Scots pine (14+ blocks tall) at X=0, Z=0 and fell it toward +X (squarely across the roof!).
                    sapi.World.TreeGenerators[new AssetLocation("game", "scotspine")].GrowTree(sapi.World.BlockAccessor, yardSite.DownCopy(), new TreeGenParams { size = 1.2f, skipForestFloor = true }, new NormalRandom(5));
                    var cut = yardSite.Copy();
                    if (!Tree.Grown(sapi.World.BlockAccessor.GetBlock(cut)))
                    {
                        sapi.World.BlockAccessor.WalkBlocks(yardSite.AddCopy(-2, 0, -2), yardSite.AddCopy(2, 2, 2), (b, x, y, z) => { if (Tree.Grown(b) && cut.Equals(yardSite)) cut = new BlockPos(x, y, z, 0); });
                    }
                    Strike(cut, cut.ToVec3d().Add(-2, 0, .5));
                    StepWorld(8.0);
                    int afterRoof = 0;
                    for (int x = 5; x <= 11; x++) for (int z = -4; z <= 4; z++) if (sapi.World.BlockAccessor.GetBlock(yardSite.AddCopy(x, 3, z)).Code.Path == roofCode.Split(':')[1]) afterRoof++;
                    double lowWood = 999;
                    foreach (var t in Trees)
                    {
                        var dir = t.DirectionToWorld(new Vec3d(0, 1, 0));
                        Log($"tree onto {(isStone ? "stone" : "thatch")}: dir=({dir.X:0.00},{dir.Y:0.00},{dir.Z:0.00}), pos=({t.Position.X - yardSite.X:0.0},{t.Position.Y - yardSite.Y:0.0},{t.Position.Z - yardSite.Z:0.0})");
                        foreach (var c in WoodOf(t))
                        {
                            var w = t.LocalToWorld(new Vec3d(c.X + .5, c.Y + .5, c.Z + .5));
                            if (w.X >= yardSite.X + 5 && w.X <= yardSite.X + 11 && Math.Abs(w.Z - yardSite.Z) <= 4) lowWood = Math.Min(lowWood, w.Y - yardSite.Y);
                        }
                    }
                    if (isStone) { stoneBroken = beforeRoof - afterRoof; stoneLow = lowWood; }
                    else { thatchBroken = beforeRoof - afterRoof; thatchLow = lowWood; }
                    Clear(); yield return .05;
                }
                Check("a falling tree smashes through a thatched roof and stays on a stone roof", thatchBroken >= 3 && thatchLow < 3.6 && stoneBroken == 0 && stoneLow >= 3.5,
                    $"thatch broken={thatchBroken} (wood down to y={thatchLow:0.0}), stone broken={stoneBroken} (wood at y={stoneLow:0.0})");

                // 9. Counterexample regression (review CRITICAL-1): breaking a keystone between a huge anchored wall and a small unsupported wing
                // must NEVER drop the wing even when the anchored side exhausts a single tick's search budget.
                SolidPad();
                var hugeBulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                int cob = h.Id("game:cobblestone-granite");
                // Grounded wall on -X (600 blocks) joined through keystone at (0, 3, 0) to an unsupported 6-block wing on +X.
                for (int x = -15; x <= -1; x++) for (int y = 0; y < 8; y++) for (int z = -2; z <= 2; z++) hugeBulk.SetBlock(cob, yardSite.AddCopy(x, y, z));
                hugeBulk.SetBlock(cob, yardSite.AddCopy(0, 3, 0));
                for (int x = 1; x <= 6; x++) hugeBulk.SetBlock(h.Id("game:planks-oak-ud"), yardSite.AddCopy(x, 3, 0));
                hugeBulk.Commit();
                Break(0, 3, 0); StepWorld(3.0);
                Check("multi-neighbor break never drops an unsupported neighbor behind a large anchored wall",
                    FallenBuildings.Count == 1 && FallenBuildings[0].BlockCount == 6,
                    $"pieces={FallenBuildings.Count}, blocks={FallenBuildings.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;

                // 10. Counterexample regression (review CRITICAL-3): a house standing on 2 blocks of natural soil/rock over a shallow 3x3 cellar stays standing.
                SolidPad();
                var celBulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) for (int y = -5; y <= -3; y++) celBulk.SetBlock(0, yardSite.AddCopy(x, y, z));
                for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++)
                {
                    bool wall = Math.Abs(x) == 2 || Math.Abs(z) == 2;
                    if (wall) for (int y = 0; y < 3; y++) celBulk.SetBlock(h.Id("game:planks-oak-ud"), yardSite.AddCopy(x, y, z));
                    celBulk.SetBlock(h.Id("game:planks-oak-ud"), yardSite.AddCopy(x, 3, z));
                }
                celBulk.Commit();
                Put(0, 0, 0, "game:planks-oak-ud"); Break(0, 0, 0); StepWorld(1.5);
                Check("a house over a shallow 2-block-roof cellar stays standing", FallenBuildings.Count == 0,
                    $"fallen pieces={FallenBuildings.Count}");
                Clear(); yield return .05;

                // 11. Counterexample regression (review MODERATE-5): heavy load hanging BELOW a brick cantilever snaps the beam.
                SolidPad();
                for (int y = 0; y < 6; y++) Put(0, y, 0, "game:cobblestone-granite");
                Put(1, 5, 0, "game:claybricks-good-fire");
                Put(2, 5, 0, "game:claybricks-good-fire");
                // Hang 4 heavy granite blocks downward below the outer tip (dy = -1..-4).
                for (int dy = 1; dy <= 4; dy++) Put(2, 5 - dy, 0, "game:cobblestone-granite");
                HeavyWorldSystem.Structures.OnPlaced(yardSite.AddCopy(2, 1, 0), null);
                StepWorld(3.0);
                Check("heavy load hanging below a brick beam snaps the cantilever",
                    FallenBuildings.Count >= 1 && FallenBuildings.Sum(b => b.BlockCount) >= 5,
                    $"pieces={FallenBuildings.Count}, fallen={FallenBuildings.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;

                // 12. Counterexample regression (review Round 2 CRITICAL): pitched roof overhang next to a grounded wall
                // must still run CheckCantilever and snap when the supporting corner post below it is broken.
                SolidPad();
                for (int y = 0; y <= 3; y++) Put(1, y, 0, "game:cobblestone-granite");
                for (int y = 0; y <= 3; y++) Put(0, y, 0, "game:log-placed-oak-ud");
                Put(0, 4, 0, "game:slantedroofing-thatch-west-free");
                for (int x = -1; x >= -5; x--) Put(x, 4, 0, "game:claybricks-good-fire");
                Break(0, 3, 0); StepWorld(3.0);
                Check("pitched overhang next to a grounded wall still snaps when its post is broken",
                    FallenBuildings.Count >= 1 && FallenBuildings.Sum(b => b.BlockCount) >= 5,
                    $"pieces={FallenBuildings.Count}, fallen={FallenBuildings.Sum(b => b.BlockCount)}");
                Clear(); yield return .05;
            }
            finally
            {
                sapi.World.Config.SetBool("heavyWorldBuildings", prev);
                Clear();
            }
            yield return .1;
        }

        // ------------------------------------------------------------ #55: 50 real game houses & ruins

        IEnumerable<double> BuildingsHouses()
        {
            Clear();
            bool prev = sapi.World.Config.GetBool("heavyWorldBuildings");
            sapi.World.Config.SetBool("heavyWorldBuildings", true);
            try
            {
                var assets = new List<IAsset>();
                foreach (var dir in new[] { "schematics/surface/housemedium", "schematics/surface/housesmall", "schematics/trader" })
                    assets.AddRange(sapi.Assets.GetManyInCategory("worldgen", dir, null, true).Where(a => a.Name.EndsWith(".json")));
                // Deduplicate and take 50 diverse houses (trader huts + medium + small).
                var picked = assets.GroupBy(a => a.Location.Path).Select(g => g.First())
                    .OrderBy(a => a.Location.Path.Contains("housemedium") ? 0 : a.Location.Path.Contains("housesmall") ? 1 : 2)
                    .ThenBy(a => a.Location.Path).Take(50).ToList();

                int tested = 0, clean = 0;
                var failed = new List<string>();
                foreach (var asset in picked)
                {
                    string err = null;
                    var sch = BlockSchematic.LoadFromString(asset.ToText(), ref err);
                    if (sch == null || !string.IsNullOrEmpty(err)) continue;
                    int half = Math.Max(14, Math.Max(sch.SizeX, sch.SizeZ) / 2 + 4);
                    // Subterranean ruins with meta-underground sit sunk into the earth just as worldgen places them.
                    int sink = 0;
                    int underId = sch.BlockCodes.FirstOrDefault(kv => kv.Value.Path == "meta-underground").Key;
                    if (underId != 0)
                        for (int idx = 0; idx < sch.Indices.Count; idx++)
                            if (sch.BlockIds[idx] == underId) sink = Math.Max(sink, (int)((sch.Indices[idx] >> 20) & 0x3ff) + 1);
                    SolidPad(half, Math.Max(24, sch.SizeY + 8), Math.Max(5, sink + 4));
                    var origin = yardSite.AddCopy(-sch.SizeX / 2, -sink, -sch.SizeZ / 2);
                    sch.Init(sapi.World.BlockAccessor);
                    Buildings.SuppressHooks = true;
                    try { sch.Place(sapi.World.BlockAccessor, sapi.World, origin, true); }
                    finally { Buildings.SuppressHooks = false; }

                    // Simulate people living in the house: place & break a chest/crate/torch inside and on the floor.
                    var ba = sapi.World.BlockAccessor;
                    BlockPos floorSpot = null;
                    for (int y = 0; y < sch.SizeY && floorSpot == null; y++)
                        for (int x = 1; x < sch.SizeX - 1 && floorSpot == null; x++)
                            for (int z = 1; z < sch.SizeZ - 1 && floorSpot == null; z++)
                            {
                                var p = origin.AddCopy(x, y, z);
                                if (ba.GetBlock(p).Id == 0 && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) floorSpot = p;
                            }
                    if (floorSpot != null)
                    {
                        ba.SetBlock(h.Id("game:chest-east"), floorSpot);
                        HeavyWorldSystem.Structures.OnPlaced(floorSpot, null);
                        StepWorld(.3);
                        ba.BreakBlock(floorSpot, null);
                        StepWorld(.6);
                    }
                    tested++;
                    int lost = FallenBuildings.Sum(b => b.BlockCount);
                    if (lost == 0) clean++;
                    else
                    {
                        var codes = FallenBuildings.SelectMany(fb => fb.GetBlockPositions().Select(c => fb.GetBlockCode(c.X, c.Y, c.Z))).Take(5);
                        failed.Add($"{asset.Name}:{lost}({string.Join(",", codes)})");
                    }
                    Clear();
                    if (tested % 5 == 0) yield return .02;
                }
                Check("50 ordinary houses from game ruins and villages lose none of their blocks while people live in them",
                    tested >= 50 && clean == tested, $"{clean} of {tested} clean{(failed.Count > 0 ? "; lost: " + string.Join(", ", failed.Take(6)) : "")}");
            }
            finally
            {
                sapi.World.Config.SetBool("heavyWorldBuildings", prev);
                Clear();
            }
            yield return .1;
        }

        // ------------------------------------------------------------ #55: 15,000-block castle collapse <= 50 ms/tick

        IEnumerable<double> BuildingsCastle()
        {
            Clear();
            bool prev = sapi.World.Config.GetBool("heavyWorldBuildings");
            sapi.World.Config.SetBool("heavyWorldBuildings", true);
            try
            {
                SolidPad(26, 40);
                // Build a 32x32 hollow stone castle with 10 floors & inner keep (>= 15,000 blocks!) standing on a single central pillar at Y=0..1.
                var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                int stone = h.Id("game:cobblestone-granite");
                int placed = 0;
                for (int y = 2; y <= 30; y++)
                    for (int x = -16; x <= 15; x++)
                        for (int z = -16; z <= 15; z++)
                        {
                            bool wall = x <= -15 || x >= 14 || z <= -15 || z >= 14;
                            bool floor = (y - 2) % 3 == 0;
                            bool keep = Math.Abs(x) <= 6 && Math.Abs(z) <= 6 && (Math.Abs(x) == 6 || Math.Abs(z) == 6);
                            if (wall || floor || keep) { bulk.SetBlock(stone, yardSite.AddCopy(x, y, z)); placed++; }
                        }
                // One foundation post holding it up at (0, 0..1, 0).
                bulk.SetBlock(stone, yardSite.AddCopy(0, 0, 0));
                bulk.SetBlock(stone, yardSite.AddCopy(0, 1, 0));
                bulk.Commit();
                yield return .1;

                // Warm up JIT once on a tiny 4-block drop so we measure real server tick cost.
                Put(20, 0, 0, "game:log-placed-oak-ud"); Put(20, 1, 0, "game:planks-oak-ud"); Break(20, 0, 0); StepWorld(.5); Clear(); yield return .05;

                // Now knock out the foundation post and time EVERY tick of the 15,000-block collapse!
                Break(0, 0, 0);
                double maxTickMs = 0, maxSearchMs = 0, maxAsmMs = 0, maxPhysMs = 0;
                string worstDetail = "";
                int maxPiece = 0, totalPieces = 0, ticks = 0;
                var seenIds = new HashSet<Guid>();
                var sw = new Stopwatch();
                for (int i = 0; i < 200; i++)
                {
                    sw.Restart();
                    HeavyWorldSystem.Structures.Tick(0.05f);
                    double searchMs = HeavyWorldSystem.Structures.LastSearchMs;
                    double asmMs = HeavyWorldSystem.Structures.LastAssembleMs;
                    double tPhys = sw.Elapsed.TotalMilliseconds;
                    Run(0.05);
                    sw.Stop();
                    double tickMs = sw.Elapsed.TotalMilliseconds;
                    double physMs = tickMs - tPhys;
                    if (tickMs > maxTickMs)
                    {
                        maxTickMs = tickMs;
                        worstDetail = FormattableString.Invariant($"tick#{i} (search={searchMs:0.0} asm={asmMs:0.0} phys={physMs:0.0}, bodies={FallenBuildings.Count})");
                    }
                    if (searchMs > 3.0) Log($"slow search tick#{i}: {searchMs:0.00} ms");
                    maxSearchMs = Math.Max(maxSearchMs, searchMs);
                    maxAsmMs = Math.Max(maxAsmMs, asmMs);
                    maxPhysMs = Math.Max(maxPhysMs, physMs);
                    ticks++;
                    foreach (var b in FallenBuildings)
                    {
                        if (seenIds.Add(b.Id)) { totalPieces++; maxPiece = Math.Max(maxPiece, b.BlockCount); }
                    }
                    if (!HeavyWorldSystem.Structures.Busy && totalPieces > 0 && i > 40) break;
                    if (i % 4 == 0) yield return .02;
                }
                int collapsedBlocks = FallenBuildings.Sum(b => b.BlockCount);
                Check("a 15,000-block castle collapses in capped pieces with no tick over 50 ms",
                    placed >= 15000 && collapsedBlocks >= 15000 && maxPiece <= 3000 && maxTickMs < 50.0,
                    $"built={placed}, collapsed={collapsedBlocks} in {totalPieces} pieces (max piece {maxPiece}), worst tick {maxTickMs:0.0} ms [{worstDetail}], max search {maxSearchMs:0.00} ms, max asm {maxAsmMs:0.0} ms, max phys {maxPhysMs:0.0} ms over {ticks} ticks");
            }
            finally
            {
                sapi.World.Config.SetBool("heavyWorldBuildings", prev);
                Clear();
            }
            yield return .1;
        }

        // ------------------------------------------------------------ #67 (rider weight) & #37 (LayUp moves villagers/animals)

        IEnumerable<double> RiderWeightAndLayUp()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2;

            // --- #67: People & animals aboard a free ship weigh on physics, overview, helm, and burner ---
            var s = Flyer(66, h.Surface + 1, 0, 1.3, false);
            var b = s.Body;
            Up(s, 22); Run(30, () => Both(s)); yield return .05;
            var baseReport = Over.Report(s);
            double baseMass = s.Mass, basePitch = Pitch(s), baseAlt = s.Height(sapi.World.BlockAccessor);
            Log($"rider test base: mass {baseMass:0} kg, spare lift {baseReport.Left(true):0} kg, alt {baseAlt:0.0}, pitch {basePitch:0.00}°");

            // Spawn 5 villagers near the bow of the flying airship (5 x 80 kg = 400 kg).
            var bowCells = HorizonsHulls.Overview.Frame.Of(b).Places(b).OrderByDescending(p => p.X * s.Bow.Normali.X + p.Z * s.Bow.Normali.Z).Take(5).ToList();
            var crew = new List<EntityAgent>();
            foreach (var c in bowCells)
            {
                var w = b.LocalToWorld(new Vec3d(c.X + .5, c.Y + .05, c.Z + .5));
                var (who, _) = Standing("villager", w);
                crew.Add(who);
            }
            yield return .2;
            // Give the burner time to warm the bag up for +400 kg of passengers and return to held altitude.
            Run(75, () =>
            {
                Both(s);
                for (int i = 0; i < crew.Count; i++)
                {
                    var w = b.LocalToWorld(new Vec3d(bowCells[i].X + .5, bowCells[i].Y + .05, bowCells[i].Z + .5));
                    crew[i].Pos.SetPos(w.X, w.Y, w.Z);
                    crew[i].ServerPos.SetPos(w.X, w.Y, w.Z);
                }
            });
            var loadedReport = Over.Report(s);
            double loadedMass = s.Mass, bowPitch = Pitch(s), loadedAlt = s.Height(sapi.World.BlockAccessor);
            double addedHelm = loadedMass - baseMass, addedOver = loadedReport.Load - baseReport.Load;
            Check("people aboard weigh on the helm and ship overview",
                Math.Abs(addedHelm - 400) < 25 && Math.Abs(addedOver - 400) < 25,
                $"5 villagers: helm +{addedHelm:0} kg, overview +{addedOver:0} kg (expected ~400 kg)");
            Check("five people at the bow pitch the nose down",
                bowPitch < basePitch - .4,
                $"pitch before {basePitch:0.00}°, with 5 at bow {bowPitch:0.00}°");

            // Jump 1 person off, then the rest: burner makes up for the weight change and hovers right back to altitude!
            crew[0].Die(EnumDespawnReason.Removed); crew.RemoveAt(0);
            Run(45, () =>
            {
                Both(s);
                for (int i = 0; i < crew.Count; i++)
                {
                    var w = b.LocalToWorld(new Vec3d(bowCells[i + 1].X + .5, bowCells[i + 1].Y + .05, bowCells[i + 1].Z + .5));
                    crew[i].Pos.SetPos(w.X, w.Y, w.Z);
                    crew[i].ServerPos.SetPos(w.X, w.Y, w.Z);
                }
            });
            double fourAlt = s.Height(sapi.World.BlockAccessor);
            foreach (var who in crew) who.Die(EnumDespawnReason.Removed);
            crew.Clear();
            Run(60, () => Both(s));
            double afterAlt = s.Height(sapi.World.BlockAccessor);
            Check("a ship hovers on when people board and jump off, the burner makes up for it",
                s.Flying && Math.Abs(loadedAlt - baseAlt) < 2.5 && Math.Abs(fourAlt - baseAlt) < 2.0 && Math.Abs(afterAlt - baseAlt) < 2.0,
                $"base {baseAlt:0.0}, with 5 {loadedAlt:0.0}, with 4 {fourAlt:0.0}, empty again {afterAlt:0.0}");
            Clear(); yield return .1;

            // --- #37: LayUp moves villagers and animals aboard, even after turning 90 degrees ---
            // Amidships she has a roof on two posts, so somebody can also stand below.
            h.Boat(At(50, -6), 7); void Plank(int y, int z) => sapi.World.BlockAccessor.SetBlock(h.Id("horizonshulls:planking-oak"), At(50, -6).AddCopy(1, y, z)); Plank(2, -2); Plank(2, 2); for (int z = -2; z <= 2; z++) Plank(3, z);
            yard.CastOff(null, At(50, -6).AddCopy(5, 1, 0), out var boat); boat?.RaiseAnchor();
            Run(5);
            // Turn the boat ~90 degrees so LayUp must rotate and shift blocks!
            double t = 0;
            while (Math.Abs(Diff(90, Heading(boat))) > 8 && t < 30) { boat.Body.AngularVelocity = new Vec3d(0, .15, 0); Run(.05); t += .05; }
            boat.Body.AngularVelocity = new Vec3d(); boat.Body.LinearVelocity = new Vec3d(); Run(1);
            var deck = HorizonsHulls.Overview.Frame.Of(boat.Body).Places(boat.Body).OrderBy(p => p.X).ToList();
            var spot1 = deck[0]; var spot2 = deck[deck.Count - 1];
            var (villager, _) = Standing("villager", boat.Body.LocalToWorld(new Vec3d(spot1.X + .5, spot1.Y + .05, spot1.Z + .5)));
            var (wolf, _) = Standing("wolf", boat.Body.LocalToWorld(new Vec3d(spot2.X + .5, spot2.Y + .05, spot2.Z + .5)));
            var winch = boat.Body.GetBlockPositions().First(p => boat.Body.GetBlockCode(p.X, p.Y, p.Z).EndsWith("capstan")); var spot3 = winch.AddCopy(-4, 0, 0);
            var (sheltered, _) = Standing("villager", boat.Body.LocalToWorld(new Vec3d(spot3.X + .5, spot3.Y + .05, spot3.Z + .5)));
            (EntityAgent Who, BlockPos Spot)[] those = { (villager, spot1), (wolf, spot2), (sheltered, spot3) };
            yield return .2;
            // Pin them aboard for one carry tick so AtlasCore tracks them as aboard.
            Run(.2, () =>
            {
                foreach (var (who, spot) in those) { var w = boat.Body.LocalToWorld(new Vec3d(spot.X + .5, spot.Y + .05, spot.Z + .5)); who.Pos.SetPos(w.X, w.Y, w.Z); who.ServerPos.SetPos(w.X, w.Y, w.Z); }
            });
            bool laidUp = yard.LayUp(null, boat);
            yield return .2;
            var ba = sapi.World.BlockAccessor;
            bool SafeOnDeck(EntityAgent e)
            {
                var feet = new BlockPos((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y), (int)Math.Floor(e.Pos.Z), 0);
                var inside = ba.GetBlock(feet, BlockLayersAccess.Solid);
                var under = ba.GetBlock(feet.DownCopy(), BlockLayersAccess.Solid);
                bool clear = inside.Id == 0 || inside.CollisionBoxes is not { Length: > 0 };
                bool supported = under.Id != 0 && under.Code.Domain == "horizonshulls";
                return clear && supported;
            }
            bool vOk = SafeOnDeck(villager), wOk = SafeOnDeck(wolf);
            Check("laying up a rotated ship moves villagers and animals onto the deck cleanly",
                laidUp && vOk && wOk,
                $"laidUp={laidUp}, villager on deck={vOk} at ({villager.Pos.X:0.0},{villager.Pos.Y:0.0},{villager.Pos.Z:0.0}), wolf on deck={wOk} at ({wolf.Pos.X:0.0},{wolf.Pos.Y:0.0},{wolf.Pos.Z:0.0})");
            // Seen from the capstan everybody is as far off and as high as before, and whoever stood below still has the roof overhead.
            BlockPos ashore = null; ba.WalkBlocks(At(50, -6).AddCopy(-14, -4, -14), At(50, -6).AddCopy(14, 6, 14), (q, x, y, z) => { if (q.Code?.Path == "capstan") ashore = new BlockPos(x, y, z, 0); });
            double Moved(EntityAgent who, BlockPos spot) { if (ashore == null) return 99; double was = Math.Sqrt(Math.Pow(spot.X - winch.X, 2) + Math.Pow(spot.Z - winch.Z, 2)), now = Math.Sqrt(Math.Pow(who.Pos.X - ashore.X - .5, 2) + Math.Pow(who.Pos.Z - ashore.Z - .5, 2)); return Math.Max(Math.Abs(now - was), Math.Abs(who.Pos.Y - ashore.Y - (spot.Y - winch.Y))); }
            double most = those.Max(c => Moved(c.Who, c.Spot)); var roof = ba.GetBlock(new BlockPos((int)Math.Floor(sheltered.Pos.X), (int)Math.Floor(sheltered.Pos.Y + .01) + 2, (int)Math.Floor(sheltered.Pos.Z), 0));
            Check("everybody stands where they stood when she is laid up, also below a roof", laidUp && most < .4 && roof.Code.Path.StartsWith("planking"), $"moved {most:0.00} blocks at most, {roof.Code} over the one below");
            foreach (var (who, _) in those) who.Die(EnumDespawnReason.Removed);
            Clear(); yield return .1;

            // --- Review CRITICAL-4 & MODERATE-12 regressions: sleeping ship wakes on off-center rider, and LayUp ignores swimmer under keel ---
            var boat2 = Launch(50, -6, 7, out _);
            Calm(); Run(12);
            boat2.Body.LinearVelocity = new Vec3d(); boat2.Body.AngularVelocity = new Vec3d();
            var sbProp = boat2.Body.GetType().GetProperty("IsSleeping");
            sbProp?.SetValue(boat2.Body, true);
            bool wasSleeping = boat2.Body.IsSleeping;
            var bowSpot = HorizonsHulls.Overview.Frame.Of(boat2.Body).Places(boat2.Body).OrderByDescending(p => p.X).First();
            var (walker, _) = Standing("villager", boat2.Body.LocalToWorld(new Vec3d(bowSpot.X + .5, bowSpot.Y + .05, bowSpot.Z + .5)));
            Run(1.0, () =>
            {
                var w = boat2.Body.LocalToWorld(new Vec3d(bowSpot.X + .5, bowSpot.Y + .05, bowSpot.Z + .5));
                walker.Pos.SetPos(w.X, w.Y, w.Z); walker.ServerPos.SetPos(w.X, w.Y, w.Z);
            });
            bool wokeOnBoard = wasSleeping && !boat2.Body.IsSleeping;
            Check("a sleeping ship wakes when a rider steps aboard", wokeOnBoard,
                $"wasSleeping={wasSleeping}, after boarding IsSleeping={boat2.Body.IsSleeping}");
            walker.Die(EnumDespawnReason.Removed);

            // Spawn a wolf swimming in the water right under the keel — LayUp must NOT teleport the swimmer into the hull.
            var underKeel = new Vec3d(boat2.Body.Position.X, h.Surface - 2.2, boat2.Body.Position.Z);
            var (swimmer, _) = Standing("wolf", underKeel);
            swimmer.Swimming = true;
            double swimYBefore = swimmer.Pos.Y;
            boat2.Body.LinearVelocity = new Vec3d(); boat2.Body.AngularVelocity = new Vec3d();
            bool laid2 = yard.LayUp(null, boat2);
            bool swimmerLeftAlone = Math.Abs(swimmer.Pos.Y - swimYBefore) < 0.8;
            Check("laying up a ship does not grab swimmers under the keel", laid2 && swimmerLeftAlone,
                $"laidUp={laid2}, swimmer y before={swimYBefore:0.00}, after={swimmer.Pos.Y:0.00}");
            swimmer.Die(EnumDespawnReason.Removed);
            Clear(); yield return .1;
        }
    }
}
