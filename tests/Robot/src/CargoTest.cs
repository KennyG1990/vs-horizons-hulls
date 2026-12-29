using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using HorizonsHulls;
using HorizonsHulls.Overview;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Real container cargo weight in flight &amp; ashore, Overview accounting, cargo-shift hints, overload refusal, and save/restart parity (#27, #13).</summary>
    public sealed partial class Robot
    {
        void FillSlots(IInventory inv, string code, int slots, int perSlot = -1)
        {
            if (inv == null) return;
            var sample = Stack(code, 1);
            int max = perSlot > 0 ? perSlot : Math.Max(1, sample.Collectible.MaxStackSize);
            int n = Math.Min(slots, inv.Count);
            for (int i = 0; i < n; i++)
            {
                inv[i].Itemstack = Stack(code, max);
                inv[i].MarkDirty();
            }
        }

        void ClearInv(IInventory inv)
        {
            if (inv == null) return;
            for (int i = 0; i < inv.Count; i++)
            {
                if (inv[i].Empty) continue;
                inv[i].Itemstack = null;
                inv[i].MarkDirty();
            }
        }

        IEnumerable<double> CargoTests()
        {
            Clear(); Calm(); yield return .2;
            var ba = sapi.World.BlockAccessor;

            // ------------------------------------------------------------ 1. Material & container calibration + edge caps
            {
                var testPos = At(42, 16).UpCopy(2);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, testPos);
                var be = ba.GetBlockEntity(testPos) as BlockEntityGenericTypedContainer;
                double? emptyTotal = Weights.Of(be, out double emptyCargo);

                FillSlots(be?.Inventory, "game:rock-granite", 16);
                Weights.Of(be, out double graniteCargo);

                ClearInv(be?.Inventory);
                FillSlots(be?.Inventory, "game:ingot-iron", 16);
                Weights.Of(be, out double ironCargo);

                ClearInv(be?.Inventory);
                FillSlots(be?.Inventory, "game:planks-oak-ud", 16);
                Weights.Of(be, out double oakCargo);

                ClearInv(be?.Inventory);
                FillSlots(be?.Inventory, "game:grain-spelt", 16);
                Weights.Of(be, out double grainCargo);

                ClearInv(be?.Inventory);
                FillSlots(be?.Inventory, "game:cloth-plain", 16);
                Weights.Of(be, out double clothCargo);

                // Edge case: light block inside chest never heavier than standing outside
                var lanternBlk = sapi.World.GetBlock(new AssetLocation("game:lantern-large-up"));
                double lanternOutside = Weights.Of(lanternBlk, lanternBlk.CollisionBoxes);
                double lanternInside = Weights.StackCargoKg(new ItemStack(lanternBlk, 1));
                var torchBlk = sapi.World.GetBlock(new AssetLocation("game:torch-basic-lit-up"));
                double torchOutside = Weights.Of(torchBlk, torchBlk.CollisionBoxes);
                double torchInside = Weights.StackCargoKg(new ItemStack(torchBlk, 1));

                // Edge case: extreme liquid stack AND multi-slot summation cap cleanly at MaxContainerCargoKg
                var hugeWater = Stack("game:waterportion", 5_000_000);
                double cappedWater = Weights.StackCargoKg(hugeWater);
                ClearInv(be?.Inventory);
                FillSlots(be?.Inventory, "game:waterportion", 16, 30000); // 16 * 300 L = 4,800 kg raw -> capped at 2,500 kg
                double multiSlotCapped = Weights.ContainerCargoKg(be);

                // Flint tool & wooden hoop density checks (flint classifies as stone ~2600, not iron 7850; hoop as wood ~600)
                double flintRho = Matter.Density(Stack("game:axe-flint", 1).Collectible);
                double hoopRho = Matter.Density(Stack("horizonshulls:hoop", 1).Collectible);

                // Liquid barrel: 50 L of waterportion = 50 kg
                var barrelPos = testPos.AddCopy(2, 0, 0);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:barrel")).Id, barrelPos);
                var barrelBe = ba.GetBlockEntity(barrelPos) as BlockEntityBarrel;
                double barrelCargo = -1;
                if (barrelBe?.Inventory != null && barrelBe.Inventory.Count > 1)
                {
                    barrelBe.Inventory[1].Itemstack = Stack("game:waterportion", 5000);
                    barrelBe.Inventory[1].MarkDirty();
                    Weights.Of(barrelBe, out barrelCargo);
                }

                // IWeighs precedence: MouthEntity (implements IWeighs) keeps its own authoritative weight
                var mouthPos = testPos.AddCopy(4, 0, 0);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("horizonshulls:mouth")).Id, mouthPos);
                var mouthBe = ba.GetBlockEntity(mouthPos);
                var mouthWeighs = mouthBe as IWeighs;
                double? mouthKg = Weights.Of(mouthBe, out double mouthCargo);

                ba.SetBlock(0, testPos);
                ba.SetBlock(0, barrelPos);
                ba.SetBlock(0, mouthPos);

                bool scaleOk = emptyTotal is > 20 and < 60 && emptyCargo == 0
                    && graniteCargo is > 500 and < 580
                    && ironCargo is > 800 and < 950 && ironCargo > graniteCargo
                    && oakCargo is > 130 and < 180 && oakCargo < graniteCargo
                    && grainCargo is > 85 and < 120 && grainCargo < oakCargo
                    && clothCargo is > 45 and < 75 && clothCargo < grainCargo
                    && Math.Abs(barrelCargo - 50.0) < 0.5;
                Check("container cargo weights scale realistically by material & liquid litres", scaleOk,
                    $"empty={emptyTotal:0.0}({emptyCargo:0.0}) granite={graniteCargo:0.0} iron={ironCargo:0.0} oak={oakCargo:0.0} grain={grainCargo:0.0} cloth={clothCargo:0.0} barrel50L={barrelCargo:0.0} kg");

                bool capsOk = lanternInside <= lanternOutside + 0.01 && torchInside <= torchOutside + 0.01
                    && cappedWater == Weights.MaxContainerCargoKg && multiSlotCapped == Weights.MaxContainerCargoKg
                    && flintRho is > 2200 and < 3000 && hoopRho is > 400 and < 900
                    && mouthWeighs != null && mouthKg is { } mk && Math.Abs(mk - mouthWeighs.Kg) < 0.01 && mouthCargo == 0;
                Check("light blocks inside chests never exceed placed weight, single/multi-slot caps hold, flint/hoop classify cleanly, and IWeighs takes precedence", capsOk,
                    $"lantern={lanternInside:0.00}/{lanternOutside:0.00} torch={torchInside:0.00}/{torchOutside:0.00} caps={cappedWater:0.0}/{multiSlotCapped:0.0} flint={flintRho:0} hoop={hoopRho:0} mouth={mouthKg:0.0}/{mouthWeighs?.Kg:0.0}");
            }
            yield return .05;

            // ------------------------------------------------------------ 2. Ashore vs Launched parity + Boat trim + Cargo-shift hint
            {
                Clear();
                var c = At(50, -6);
                h.Boat(c, 5);
                var cap = c.AddCopy(3, 1, 0);
                // Place an off-center chest on the outer starboard deck before casting off
                var chestWorld = c.AddCopy(-1, 1, 2);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, chestWorld);
                var buildEmpty = Gather.Take(sapi, atlas, cap, out var whyEmpty);
                var rEmpty = buildEmpty != null ? Over.Report(buildEmpty) : null;

                var chestBe = ba.GetBlockEntity(chestWorld) as BlockEntityGenericTypedContainer;
                FillSlots(chestBe?.Inventory, "game:ingot-iron", 16);
                chestBe?.MarkDirty(true);
                var buildFull = Gather.Take(sapi, atlas, cap, out var whyFull);
                var rAshore = buildFull != null ? Over.Report(buildFull) : null;

                bool launched = yard.CastOff(null, cap, out var boat);
                boat?.RaiseAnchor();
                Run(25);
                var rLive = boat != null ? Over.Report(boat) : null;
                var liveRest = boat != null ? UpIn(boat.Body) : new Vec3d(0, 1, 0);
                double liveLean = Balance.Degrees(liveRest);
                double predErr = rLive != null ? Between(liveRest, rLive.Up) : 99;

                int cx = chestWorld.X - cap.X, cy = chestWorld.Y - cap.Y, cz = chestWorld.Z - cap.Z;
                double hoverCargo = rLive?.CargoAtCell(cx, cy, cz) ?? 0;
                int pktBytes = 0;
                if (rLive != null) { using var ms = new System.IO.MemoryStream(); ProtoBuf.Serializer.Serialize(ms, rLive); pktBytes = (int)ms.Length; }

                bool parityOk = launched && rEmpty != null && rAshore != null && rLive != null
                    && Math.Abs(rAshore.Empty - rEmpty.Empty) < 0.5
                    && (rAshore.Cargo - rEmpty.Cargo) is > 800 and < 950
                    && Math.Abs(rAshore.Weighs - (rAshore.Empty + rAshore.Cargo + rAshore.Load)) < 0.5
                    && Math.Abs(rAshore.Weighs - rLive.Weighs) < 0.5
                    && Math.Abs(rAshore.Cargo - rLive.Cargo) < 0.5
                    && Math.Abs(rAshore.Draught - rLive.Draught) < 0.05
                    && rLive.Draught > rEmpty.Draught + 0.05
                    && liveLean > 1.2 && predErr < 1.0
                    && hoverCargo is > 800 and < 950
                    && pktBytes < 1024;
                Check("loaded chest matches ashore & launched, tilts boat within 1 deg of Overview, and reports hover cargo under 1 KB", parityOk,
                    $"empty={rEmpty?.Empty:0.0}+{rEmpty?.Cargo:0.0} ashore={rAshore?.Empty:0.0}+{rAshore?.Cargo:0.0} live={rLive?.Empty:0.0}+{rLive?.Cargo:0.0} draught {rEmpty?.Draught:0.00}->{rLive?.Draught:0.00} lean={liveLean:0.00}deg predErr={predErr:0.00}deg hover={hoverCargo:0.0} pkt={pktBytes}B");

                // Cargo-shift balance hint on the leaning boat
                var places = Over.Places(Gather.Of(atlas, boat), new OverviewAsk { Piece = 100, Air = false });
                string hint = Art.MoveHint(places, boat.Bow, code => code.Split(':').Last());
                bool hintFound = places.MoveFrom is { Length: 3 } mf && places.MoveTo is { Length: 3 } mt
                    && mf[0] == cx && mf[1] == cy && mf[2] == cz
                    && places.MoveKg > 800 && places.MoveUp != null
                    && Balance.Degrees(places.MoveUp) < liveLean * 0.5
                    && !string.IsNullOrEmpty(hint);

                // Execute the suggested move on the live boat and verify it physically levels out!
                double afterMoveLean = 99;
                if (hintFound)
                {
                    var oldLive = atlas.LivePos(boat.Body.Id, places.MoveFrom[0], places.MoveFrom[1], places.MoveFrom[2]);
                    var newLive = atlas.LivePos(boat.Body.Id, places.MoveTo[0], places.MoveTo[1], places.MoveTo[2]);
                    ba.SetBlock(0, oldLive);
                    ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, newLive);
                    var movedBe = ba.GetBlockEntity(newLive) as BlockEntityGenericTypedContainer;
                    FillSlots(movedBe?.Inventory, "game:ingot-iron", 16);
                    movedBe?.MarkDirty(true);
                    yield return .15;
                    Run(35);
                    afterMoveLean = Balance.Degrees(UpIn(boat.Body));
                }
                Check("Overview suggests moving the heavy off-center chest and executing the move levels the boat", hintFound && afterMoveLean < 1.2,
                    $"from={(places.MoveFrom != null ? string.Join(",", places.MoveFrom) : "null")} to={(places.MoveTo != null ? string.Join(",", places.MoveTo) : "null")} pred={Balance.Degrees(places.MoveUp ?? new Vec3d(0, 1, 0)):0.00}deg actual={afterMoveLean:0.00}deg hint='{hint}'");
                Clear();
            }
            yield return .05;

            // ------------------------------------------------------------ 3. Live in-flight load/unload without HullMap rebuild + idle cost
            {
                Clear();
                var s = Flyer(66, h.Surface + 1, 0, 1.3, false);
                Up(s, 30);
                Run(20, () => Both(s));
                yield return .1;

                var b = s.Body;
                var own = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest"));
                var chestPos = atlas.LivePos(b.Id, own.X, own.Y, own.Z);
                var inv = Hold(ba, chestPos);
                ClearInv(inv);
                yield return .15;

                double mEmpty = b.Mass;
                double cEmpty = Paper.Cargo(b);
                long bvBefore = b.BlocksVersion;
                long mvBefore = Paper.MassVersion(b);

                // Load 16 stacks of iron ingots in flight WITHOUT placing or breaking any block!
                FillSlots(inv, "game:ingot-iron", 16);
                yield return .15;
                double mFull = b.Mass;
                double cFull = Paper.Cargo(b);
                long bvAfterLoad = b.BlocksVersion;
                long mvAfterLoad = Paper.MassVersion(b);
                var rLoaded = Over.Report(s);

                // Unload completely in flight -> must return cleanly to 0 kg cargo and empty mass!
                ClearInv(inv);
                yield return .15;
                double mUnloaded = b.Mass;
                double cUnloaded = Paper.Cargo(b);
                long bvAfterUnload = b.BlocksVersion;
                long mvAfterUnload = Paper.MassVersion(b);

                // Refill and measure idle tick cost with loaded chests untouched (zero dirty chunks)
                FillSlots(inv, "game:ingot-iron", 16);
                yield return .15;
                Run(2, () => Both(s));
                var sw = Stopwatch.StartNew();
                Run(5, () => Both(s)); // 100 physics ticks at 20 Hz
                double msPerTick = sw.Elapsed.TotalMilliseconds / 100.0;

                bool liveOk = Math.Abs(cEmpty) < 0.1
                    && cFull is > 800 and < 950
                    && Math.Abs((mFull - mEmpty) - cFull) < 0.5
                    && Math.Abs(rLoaded.Cargo - cFull) < 0.5
                    && bvAfterLoad == bvBefore && mvAfterLoad > mvBefore
                    && Math.Abs(cUnloaded) < 0.1 && Math.Abs(mUnloaded - mEmpty) < 0.5
                    && bvAfterUnload == bvBefore && mvAfterUnload > mvAfterLoad
                    && msPerTick < 1.5;
                Check("in-flight chest load/unload updates mass & Overview with zero HullMap rebuild and low idle cost", liveOk,
                    $"empty={mEmpty:0.0}({cEmpty:0.0}) full={mFull:0.0}(+{cFull:0.0}) unload={mUnloaded:0.0}({cUnloaded:0.0}) bv={bvBefore}/{bvAfterLoad}/{bvAfterUnload} mv={mvBefore}/{mvAfterLoad}/{mvAfterUnload} idle={msPerTick:0.000}ms/tick");

                // 3b. Airship ShiftCargo(air: true) with off-center loaded chest + unstable high-Y candidate guard
                var airFar = Out(s, -1, 1).First();
                var farLive = atlas.LivePos(b.Id, airFar.X, airFar.Y, airFar.Z);
                ClearInv(inv);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, farLive);
                yield return .15;
                FillSlots(Hold(ba, farLive), "game:ingot-iron", 16);
                yield return .15;
                var airBal = Gather.Of(atlas, s);
                double airLeanBefore = Balance.Degrees(airBal.Aloft);
                // Inject an unreachable/unstable high-Y candidate above Held.Y to regression-test the !Hangs guard!
                var highBad = new BlockPos(airFar.X, (int)Math.Ceiling(airBal.Held.Y) + 12, airFar.Z, 0);
                var airPlacesWithHigh = airBal.Frame.Places(b).Prepend(highBad).ToList();
                var airShift = airBal.ShiftCargo(true, airPlacesWithHigh);
                var airPlacesPkt = Over.Places(airBal, new OverviewAsk { Piece = 100, Air = true });
                double airAfterDeg = airShift is { } am ? Balance.Degrees(am.Up) : 99;
                bool airShiftOk = airLeanBefore > 1.2
                    && airShift is { } mvAir
                    && mvAir.From.Equals(airFar)
                    && !mvAir.To.Equals(highBad)
                    && airAfterDeg < airLeanBefore * 0.5
                    && airPlacesPkt.MoveFrom is { Length: 3 }
                    && !string.IsNullOrEmpty(Art.MoveHint(airPlacesPkt, s.Bow, code => code.Split(':').Last()));
                Check("airship ShiftCargo skips unstable high-Y cells and recommends moving the off-center loaded chest to level out", airShiftOk,
                    $"before={airLeanBefore:0.00}deg after={airAfterDeg:0.00}deg from={airShift?.From} to={airShift?.To} highBad={highBad}");
                Clear();
            }
            yield return .05;

            // ------------------------------------------------------------ 3c. Layer-0 Settle bottom-up barrel preservation & Axle MassVersion inertia update
            {
                Clear();
                // Place on dry land (PoolL + 6) so real ground supports the pillar even with HeavyWorld active.
                var pad = new BlockPos(h.O.X + HullsHarbour.Harbour.PoolL + 6, h.Surface + 1, h.O.Z + 6, 0);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:planks-oak-ud")).Id, pad);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:barrel")).Id, pad.UpCopy());
                if (ba.GetBlockEntity(pad.UpCopy()) is BlockEntityBarrel bBe && bBe.Inventory?.Count > 1)
                {
                    bBe.Inventory[1].Itemstack = Stack("game:waterportion", 5000);
                    bBe.Inventory[1].MarkDirty();
                    bBe.MarkDirty(true);
                }
                var loose = atlas.Assemble("barrel-settle", new[] { pad, pad.UpCopy() }, new Dictionary<string, string> { ["atlasLoose"] = "1" });
                if (loose != null) loose.IsAnchored = true;
                yield return .15;
                double mLoose = loose?.Mass ?? 0;
                var lPos = loose?.Position?.Clone();
                bool settled = loose != null && atlas.Settle(loose.Id);
                yield return .5;
                int wAfter = Count(Hold(ba, pad.UpCopy()), "game:waterportion");
                string settledCode = ba.GetBlock(pad.UpCopy()).Code?.ToString() ?? "null";
                bool barrelStillThere = ba.GetBlock(pad.UpCopy()).Code?.Path == "barrel" && wAfter == 5000;
                // Also verify SetDown places blocks bottom-up cleanly!
                var sdBody = atlas.Assemble("barrel-setdown", new[] { pad, pad.UpCopy() });
                if (sdBody != null) sdBody.IsAnchored = true;
                yield return .15;
                bool setDown = sdBody != null && atlas.SetDown(sdBody.Id);
                yield return .5;
                int wSetDown = Count(Hold(ba, pad.UpCopy()), "game:waterportion");
                string sdCode = ba.GetBlock(pad.UpCopy()).Code?.ToString() ?? "null";
                ba.SetBlock(0, pad.UpCopy());
                ba.SetBlock(0, pad);
                Check("Layer-0 Settle & SetDown place blocks bottom-up so UnstableFalling barrels survive with full contents",
                    settled && setDown && mLoose > 800 && barrelStillThere && sdCode == "game:barrel" && wSetDown == 5000,
                    $"settled={settled} setDown={setDown} mass={mLoose:0.0}kg pos={lPos} pad={pad} afterSettle={settledCode}({wAfter}) afterSetDown={sdCode}({wSetDown})");

                // Axle-hinged deck with chest: filling chest updates MassVersion without rebuilding HullMap and updates Axle inertia
                var hinge = atlas.CreateBody("axle-cargo", new Vec3d(pad.X + .5, pad.Y + 4.5, pad.Z + .5));
                hinge.SetBlock(0, 0, 0, "game:planks-oak-ud");
                hinge.SetBlock(2, 0, 0, "game:planks-oak-ud");
                hinge.SetBlock(2, 1, 0, "game:chest-east");
                yield return .15;
                var anchorB = new Vec3d(pad.X, pad.Y + 4.5, pad.Z + .5);
                bool joined = atlas.TryCreateJoint(new JointSpec
                {
                    Type = JointType.Axle, BodyAId = hinge.Id,
                    LocalAnchorA = new Vec3d(0, .5, .5), LocalAnchorB = anchorB,
                    LocalAxisA = new Vec3d(0, 0, 1), LocalAxisB = new Vec3d(0, 0, 1),
                    MinLimit = -1.5, MaxLimit = 1.5
                }, out _, out _);
                Run(1);
                double i0 = hinge.Inertia.Z;
                long hbv0 = hinge.BlocksVersion, hmv0 = Paper.MassVersion(hinge);
                FillSlots(Hold(ba, atlas.LivePos(hinge.Id, 2, 1, 0)), "game:ingot-iron", 16);
                yield return .15;
                Run(1);
                double i1 = hinge.Inertia.Z;
                double pinErr = hinge.LocalToWorld(new Vec3d(0, .5, .5)).DistanceTo(anchorB);
                Check("Axle-hinged body updates mass, inertia & hinge pin on chest fill via MassVersion without HullMap rebuild",
                    joined && i1 > i0 * 1.3 && pinErr < 0.02 && hinge.BlocksVersion == hbv0 && Paper.MassVersion(hinge) > hmv0,
                    $"joined={joined} inertiaZ {i0:0}->{i1:0} pinErr={pinErr:0.000} bv={hbv0}/{hinge.BlocksVersion} mv={hmv0}/{Paper.MassVersion(hinge)}");
                Clear();
            }
            yield return .05;

            // ------------------------------------------------------------ 4. Negative case: overloaded chests prevent airship takeoff until unloaded
            {
                Clear();
                var s = Flyer(66, h.Surface + 1, 0, 1.0, false);
                Run(10);
                yield return .1;
                var b = s.Body;
                var r0 = Over.Report(s);
                double spareKg = r0.Left(true);
                int needChests = Math.Clamp((int)Math.Ceiling((spareKg + 400) / 840.0), 1, 10);

                var deck = Frame.Of(b).Places(b).OrderBy(p => Math.Abs(p.X + .5 - b.LocalCenterOfMass.X) + Math.Abs(p.Z + .5 - b.LocalCenterOfMass.Z)).Take(needChests).ToList();
                var chestCells = new List<BlockPos>();
                int chestId = sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id;
                foreach (var cell in deck)
                {
                    var lp = atlas.LivePos(b.Id, cell.X, cell.Y, cell.Z);
                    ba.SetBlock(chestId, lp);
                    chestCells.Add(lp);
                }
                yield return .15;
                foreach (var lp in chestCells) FillSlots(Hold(ba, lp), "game:ingot-iron", 16);
                yield return .2;

                var rOver = Over.Report(s);
                double y0 = b.Position.Y;
                s.Climb = 1;
                Run(45, () => Keep(s));
                bool blockedTakeoff = s.TooHeavy && rOver.Left(true) < 0 && !s.Flying && b.Position.Y < y0 + 2.0;

                // Now unload the chests -> must recover and take off cleanly!
                foreach (var lp in chestCells) ClearInv(Hold(ba, lp));
                yield return .2;
                var rAfter = Over.Report(s);
                Warm(s, 0.99);
                s.Climb = 1;
                double climbed = 0;
                for (int i = 0; i < 60 && !s.Flying; i++) { Run(1, () => Keep(s)); climbed = b.Position.Y - y0; }
                Run(25, () => Keep(s));
                climbed = b.Position.Y - y0;
                s.Climb = 0;

                Check("overloading chests past max takeoff blocks airship takeoff until cargo is unloaded",
                    blockedTakeoff && !s.TooHeavy && rAfter.Left(true) > 0 && s.Flying && climbed > 5.0,
                    $"spare0={spareKg:0}kg chests={chestCells.Count} overLeft={rOver.Left(true):0}kg blocked={blockedTakeoff} afterLeft={rAfter.Left(true):0}kg flying={s.Flying} climb={climbed:0.0}b");
                Clear();
            }
            yield return .1;
        }

        // ------------------------------------------------------------ 5. Save/restart + LayUp persistence (cgor -> cgorb)

        IEnumerable<double> BeforeCargoRestart()
        {
            Clear(); Calm(); yield return .2;
            var ba = sapi.World.BlockAccessor;
            var s = Flyer(66, h.Surface + 1, 0, 1.3, false);
            Run(12);
            yield return .15;
            var b = s.Body;
            var chestCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest"));
            var chestPos = atlas.LivePos(b.Id, chestCell.X, chestCell.Y, chestCell.Z);
            var inv = Hold(ba, chestPos);
            ClearInv(inv);
            FillSlots(inv, "game:ingot-iron", 12);

            // Also place a 50 L water barrel on deck
            var spot = Frame.Of(b).Places(b).OrderBy(p => Math.Abs(p.X - chestCell.X) + Math.Abs(p.Z - chestCell.Z)).First();
            var barrelPos = atlas.LivePos(b.Id, spot.X, spot.Y, spot.Z);
            ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:barrel")).Id, barrelPos);
            yield return .15;
            if (ba.GetBlockEntity(barrelPos) is BlockEntityBarrel barrelBe && barrelBe.Inventory?.Count > 1)
            {
                barrelBe.Inventory[1].Itemstack = Stack("game:waterportion", 5000);
                barrelBe.Inventory[1].MarkDirty();
                barrelBe.MarkDirty(true);
            }
            yield return .2;

            var r = Over.Report(s);
            sapi.WorldManager.SaveGame.StoreData("hulls.cgo.mass", BitConverter.GetBytes(b.Mass));
            sapi.WorldManager.SaveGame.StoreData("hulls.cgo.cargo", BitConverter.GetBytes(Paper.Cargo(b)));
            sapi.WorldManager.SaveGame.StoreData("hulls.cgo.empty", BitConverter.GetBytes((double)r.Empty));
            Check("cgor prepared loaded chest (12 iron stacks) + 50 L barrel before restart",
                Paper.Cargo(b) > 650 && Math.Abs(r.Cargo - Paper.Cargo(b)) < 0.5,
                $"mass={b.Mass:0.0} empty={r.Empty:0.0} cargo={Paper.Cargo(b):0.0} kg");
            yield return .2;
        }

        IEnumerable<double> AfterCargoRestart()
        {
            Calm(); yield return 3;
            var ba = sapi.World.BlockAccessor;
            var b = atlas.GetAllBodies().FirstOrDefault();
            var s = b != null ? yard.Get(b.Id) : null;
            if (s == null) { Check("loaded ship survived restart", false, $"no ship found"); yield break; }

            double wantMass = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.cgo.mass"), 0);
            double wantCargo = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.cgo.cargo"), 0);
            double wantEmpty = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.cgo.empty"), 0);
            var r = Over.Report(s);

            var chestCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest"));
            int ironCount = Count(Hold(ba, atlas.LivePos(b.Id, chestCell.X, chestCell.Y, chestCell.Z)), "game:ingot-iron");
            var barrelCell = b.GetBlockPositions().FirstOrDefault(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:barrel"));
            int waterCount = barrelCell != null ? Count(Hold(ba, atlas.LivePos(b.Id, barrelCell.X, barrelCell.Y, barrelCell.Z)), "game:waterportion") : -1;

            bool restartOk = Math.Abs(b.Mass - wantMass) < 0.5
                && Math.Abs(Paper.Cargo(b) - wantCargo) < 0.5
                && Math.Abs(r.Empty - wantEmpty) < 0.5
                && ironCount == 12 * 16
                && waterCount == 5000;
            Check("container cargo weight & contents survive server restart identically", restartOk,
                $"mass={b.Mass:0.0}/{wantMass:0.0} cargo={Paper.Cargo(b):0.0}/{wantCargo:0.0} empty={r.Empty:0.0}/{wantEmpty:0.0} iron={ironCount}/192 water={waterCount}/5000");

            // LayUp back into world blocks and verify ashore Blueprint matches pre-LayUp weight!
            s.RaiseAnchor();
            Run(5);
            b.LinearVelocity = new Vec3d(); b.AngularVelocity = new Vec3d();
            var worldHint = b.LocalToWorld(new Vec3d(0.5, 0.5, 0.5));
            int blocksBefore = b.BlockCount;
            bool laidUp = yard.LayUp(null, s);
            yield return .5;
            BlockPos foundCap = null, foundBarrel = null;
            int minX = (int)worldHint.X - 24, maxX = (int)worldHint.X + 24, minZ = (int)worldHint.Z - 24, maxZ = (int)worldHint.Z + 24;
            ba.WalkBlocks(new BlockPos(minX, h.Surface - 4, minZ, 0), new BlockPos(maxX, h.Surface + 12, maxZ, 0), (blk, X, Y, Z) =>
            {
                if (blk.Code?.ToString() == "horizonshulls:capstan") foundCap = new BlockPos(X, Y, Z, 0);
                if (blk.Code?.Path?.Contains("barrel") == true) foundBarrel = new BlockPos(X, Y, Z, 0);
            });
            var buildAfter = foundCap != null ? Gather.Take(sapi, atlas, foundCap, out _) : null;
            var rAshore = buildAfter != null ? Over.Report(buildAfter) : null;
            int barrelWaterAfter = foundBarrel != null ? Count(Hold(ba, foundBarrel), "game:waterportion") : -1;
            bool layupOk = laidUp && rAshore != null
                && buildAfter.Blocks.Count == blocksBefore
                && barrelWaterAfter == 5000
                && Math.Abs(rAshore.Cargo - wantCargo) < 0.5
                && Math.Abs(rAshore.Weighs - wantMass) < 0.5;
            Check("LayUp restores loaded containers to world blocks and ashore Overview keeps exact cargo weight", layupOk,
                $"laidUp={laidUp} blocks={buildAfter?.Blocks.Count}/{blocksBefore} cap={foundCap} barrel={foundBarrel}(water={barrelWaterAfter}) ashoreWeighs={rAshore?.Weighs:0.0}/{wantMass:0.0} ashoreCargo={rAshore?.Cargo:0.0}/{wantCargo:0.0}");
            Clear();
            yield return .1;
        }
    }
}
