using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HorizonsHulls
{
    /// <summary>Stores a <see cref="BlockBallastTank"/>'s internal seawater ballast mass (0..1,000 kg) across CastOff, LayUp, and server restarts.</summary>
    public sealed class BallastTankEntity : BlockEntity
    {
        public const double MaxKg = 1000.0;
        public double WaterKg { get; private set; }

        public void SetWaterKg(double kg, bool sync = true)
        {
            double clamped = double.IsFinite(kg) ? Math.Clamp(kg, 0.0, MaxKg) : 0.0;
            if (Math.Abs(clamped - WaterKg) < 1e-4) return;
            WaterKg = clamped;
            if (sync) MarkDirty(true);
        }

        public static double WaterOf(byte[] nbt)
        {
            if (nbt == null || nbt.Length == 0) return 0;
            try
            {
                var tree = new TreeAttribute();
                tree.FromBytes(nbt);
                double v = tree.GetDouble("ballastKg", 0);
                return double.IsFinite(v) ? Math.Clamp(v, 0.0, MaxKg) : 0.0;
            }
            catch { return 0; }
        }

        public byte[] ExportNbt()
        {
            var tree = new TreeAttribute();
            ToTreeAttributes(tree);
            return tree.ToBytes();
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetDouble("ballastKg", WaterKg);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            double v = tree.GetDouble("ballastKg", 0);
            WaterKg = double.IsFinite(v) ? Math.Clamp(v, 0.0, MaxKg) : 0.0;
        }
    }

    /// <summary>
    /// Riveted seawater ballast tank. Holds up to 1,000 kg (1 m^3) internally and designates any adjacent sealed
    /// non-cabin hull compartment as a floodable ballast bay driven by the ship's ballast pump.
    /// </summary>
    public sealed class BlockBallastTank : Block
    {
        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            double kg = (world.BlockAccessor.GetBlockEntity(pos) as BallastTankEntity)?.WaterKg ?? 0;
            return Lang.Get("horizonshulls:ballast-info", kg.ToString("0"), BallastTankEntity.MaxKg.ToString("0")) + "\n" + base.GetPlacedBlockInfo(world, pos, by);
        }
    }

    /// <summary>
    /// Submarine ballast pump driven by the ship's wooden axles OR by hand (right-click pumps water out to surface;
    /// Sneak + right-click floods water in to dive).
    /// </summary>
    public sealed class BlockBallastPump : BlockOnShaft, IGridParts
    {
        public BlockFacing Side => BlockFacing.FromCode(Variant["side"]) ?? BlockFacing.NORTH;

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            var look = by?.Entity?.Pos.GetViewVector() ?? new Vec3f(0, 0, -1);
            BlockFacing best = BlockFacing.NORTH;
            double bestDot = double.NegativeInfinity;
            foreach (var h in BlockFacing.HORIZONTALS)
            {
                double d = h.Normali.X * look.X + h.Normali.Z * look.Z;
                if (d > bestDot) { bestDot = d; best = h; }
            }
            if (world.GetBlock(CodeWithVariant("side", best.Code)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }

        public override AssetLocation GetRotatedBlockCode(int angle) =>
            CodeWithVariant("side", BlockAlong.Swung(Side, GameMath.Mod(angle / 90, 4)).Code);

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) =>
            new[] { OnPickBlock(world, pos) };

        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
            new(world.GetBlock(CodeWithVariant("side", "north")) ?? this);

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api) || blockSel?.Position == null) return false;
            var atlas = world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas != null && atlas.TryFindAboard(blockSel.Position, out _, out _))
            {
                if (byPlayer is IServerPlayer sp) world.Api.ModLoader.GetModSystem<ShipYard>()?.UseBallastPumpAboard(sp, blockSel.Position, byPlayer.Entity?.Controls.Sneak == true);
                return true;
            }
            if (byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block != null) return false;
            if (world.Side != EnumAppSide.Server) return true;
            if (byPlayer != null && !world.Claims.TryAccess(byPlayer, blockSel.Position, EnumBlockAccessFlags.Use)) return false;
            if (byPlayer is IServerPlayer serverPlayer)
                serverPlayer.SendIngameError("horizonshulls-pump-ashore", Lang.GetL(serverPlayer.LanguageCode ?? "en", "horizonshulls:pump-ashore"));
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[]
            {
                new WorldInteraction { ActionLangCode = "horizonshulls:use-pump-out", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "horizonshulls:use-pump-in", MouseButton = EnumMouseButton.Right, HotKeyCode = "sneak" }
            };
        }

        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            float ry = Moving.Facing(this);
            var shaftAngle = Moving.Angle(g, x, y, z, Side);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("ballastpump"), ry, "base")?.Translate(x, y, z) };
            yield return Moving.Turning(
                Moving.Shape(capi, this, Moving.Own("ballastpump"), ry, "wheel"),
                x, y, z, Moving.Centre, Moving.Dir(Side),
                b => shaftAngle(b) + b.GetSignal("pump"));
        }
    }

    /// <summary>
    /// Watertight submarine hatch. When closed, carries <c>atlasWatertight: true</c> so the cabin stays dry underwater;
    /// right-click opens it to walk/climb through, vent fresh air on the surface, or flood if opened underwater.
    /// </summary>
    public sealed class BlockHatch : Block
    {
        public bool IsClosed => Variant["state"] == "closed";

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) =>
            new[] { OnPickBlock(world, pos) };

        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
            new(world.GetBlock(CodeWithVariant("state", "closed")) ?? this);

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api) || blockSel?.Position == null) return false;
            var atlas = world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas != null && atlas.TryFindAboard(blockSel.Position, out _, out _))
            {
                if (byPlayer is IServerPlayer sp) world.Api.ModLoader.GetModSystem<ShipYard>()?.UseHatchAboard(sp, blockSel.Position);
                return true;
            }
            if (byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block != null) return false;
            if (world.Side != EnumAppSide.Server) return true;
            if (byPlayer != null && !world.Claims.TryAccess(byPlayer, blockSel.Position, EnumBlockAccessFlags.Use)) return false;
            var next = world.GetBlock(CodeWithVariant("state", IsClosed ? "open" : "closed"));
            if (next == null) return false;
            world.BlockAccessor.ExchangeBlock(next.Id, blockSel.Position);
            world.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), blockSel.Position.X + 0.5, blockSel.Position.Y + 0.5, blockSel.Position.Z + 0.5, null, true, 16);
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[] { new WorldInteraction { ActionLangCode = "horizonshulls:use-hatch", MouseButton = EnumMouseButton.Right } };
        }
    }

    public sealed partial class Ship
    {
        sealed class TankSlot
        {
            public BlockPos At;
            public double WaterKg;
            public double SavedKg;
        }

        List<TankSlot> ballastTanks = new();
        List<(BlockPos At, BlockFacing Side)> ballastPumps = new();
        List<IHullCavity> tankCavities = new();
        List<IHullCavity> cabinCavities = new();
        List<(BlockPos At, int CabinIdx, byte Kind)> cabinFireBlocks = new();
        int[] cabinPeople = Array.Empty<int>();
        double[] cabinFireEquiv = Array.Empty<double>();
        double holdDepth = double.NaN;
        bool stopping;          // the key was let go and she still runs on: where she comes to rest is where she stays
        int subAsked;
        double subPlaneCmd;
        double pumpWheelAngle;
        double pumpDemand;
        double subScanTimer = 99;
        double crushAccum;
        double hullCreakAt;
        double subClock;
        double dryOutTimer;
        int subProbeTicks;

        public bool HasBallast => BallastCapacity > 0;
        public bool HasPump => ballastPumps.Count > 0;
        public bool CanDive => HasBallast && HasPump && !Balloon && !HasRotors;
        public bool Submerged { get; private set; }
        public double Depth => double.IsFinite(Body.WaterSurfaceY) ? Body.SubmersionDepth : 0.0;
        public double HeldDepth => CanDive && !double.IsNaN(holdDepth) ? holdDepth : double.NaN;
        public double BallastCapacity { get; private set; }
        public double BallastKg { get; private set; }
        public double BallastShare => BallastCapacity > 1.0 ? Math.Clamp(BallastKg / BallastCapacity, 0.0, 1.0) : 0.0;
        public double CabinAir { get; private set; } = 1.0;
        public double HullStrain { get; private set; }
        public double CrushDepth { get; private set; } = double.PositiveInfinity;
        /// <summary>World position of a hull wall creaking under deep water pressure.</summary>
        public Vec3d HullCreaking;
        /// <summary>Hull cells that gave way past crush depth (processed by ShipYard.Blades).</summary>
        public readonly List<(BlockPos Cell, Vec3d WorldPos, string BlockCode)> Breached = new();

        /// <summary>Sets target held depth explicitly (metres below surface), or NaN to release depth hold.</summary>
        public void SetHeldDepth(double depth)
        {
            if (!CanDive) return;
            holdDepth = double.IsFinite(depth) ? Math.Max(0.0, depth) : double.NaN; stopping = false;
            if (!double.IsNaN(holdDepth)) Submerged = true;
            Body.Wake();
        }

        void RefreshSubmarine(List<BlockPos> tankCells, List<(BlockPos At, BlockFacing Side)> pumpCells)
        {
            var prevByPos = new Dictionary<(int, int, int), double>(ballastTanks.Count);
            foreach (var t in ballastTanks) prevByPos[(t.At.X, t.At.Y, t.At.Z)] = t.WaterKg;

            ballastTanks = new List<TankSlot>(tankCells.Count);
            var ba = api?.World?.BlockAccessor;
            foreach (var at in tankCells)
            {
                double kg;
                if (prevByPos.TryGetValue((at.X, at.Y, at.Z), out double had)) kg = had;
                else
                {
                    var nbt = Body.GetBlockEntityData(at.X, at.Y, at.Z);
                    kg = nbt is { Length: > 0 } ? BallastTankEntity.WaterOf(nbt) : 0;
                    if (kg <= 0 && ba != null && atlas.LivePos(Body.Id, at.X, at.Y, at.Z) is { } live && ba.GetBlockEntity(live) is BallastTankEntity be)
                        kg = be.WaterKg;
                }
                ballastTanks.Add(new TankSlot { At = at, WaterKg = Math.Clamp(kg, 0, BallastTankEntity.MaxKg), SavedKg = kg });
            }
            ballastPumps = pumpCells;
            ClassifyCavities();
        }

        void ClassifyCavities()
        {
            tankCavities.Clear();
            cabinCavities.Clear();
            cabinFireBlocks.Clear();
            double cap = ballastTanks.Count * BallastTankEntity.MaxKg;
            var cavs = Body.Cavities;
            for (int i = 0; i < cavs.Count; i++)
            {
                var c = cavs[i];
                bool hasCrewStation = (helmCell != null && c.Contains(helmCell.X, helmCell.Y, helmCell.Z))
                    || (capstanAt != null && c.Contains(capstanAt.X, capstanAt.Y, capstanAt.Z))
                    || ballastPumps.Any(p => c.Contains(p.At.X, p.At.Y, p.At.Z));
                bool touchedByTank = ballastTanks.Count > 0 && ballastTanks.Any(t => c.Contains(t.At.X, t.At.Y, t.At.Z) || c.Borders(t.At.X, t.At.Y, t.At.Z));
                if (c.Sealed && !hasCrewStation && touchedByTank)
                {
                    c.IsTank = true;
                    tankCavities.Add(c);
                    cap += c.Volume * Air.Water;
                }
                else
                {
                    c.IsTank = false;
                    if (c.Sealed && c.Volume >= 1.0) cabinCavities.Add(c);
                }
            }
            if (cabinPeople.Length != cabinCavities.Count) cabinPeople = new int[cabinCavities.Count];
            if (cabinFireEquiv.Length != cabinCavities.Count) cabinFireEquiv = new double[cabinCavities.Count];

            // Pre-cache interior fire/torch blocks once on hull edit so 0.5 s scans allocate zero BlockPos lists.
            if (cabinCavities.Count > 0)
            {
                var positions = Body.GetBlockPositions();
                for (int i = 0; i < positions.Count; i++)
                {
                    var cell = positions[i];
                    string code = Body.GetBlockCode(cell.X, cell.Y, cell.Z);
                    if (code == null) continue;
                    byte kind = 0;
                    if (code.Contains("torch-") && code.Contains("-lit-")) kind = 1;
                    else if (code.Contains("firepit") || code.Contains("forge") || code.Contains("coalpile")) kind = 2;
                    if (kind == 0) continue;
                    for (int ci = 0; ci < cabinCavities.Count; ci++)
                        if (cabinCavities[ci].Contains(cell.X, cell.Y, cell.Z))
                        {
                            cabinFireBlocks.Add((cell, ci, kind));
                            break;
                        }
                }
            }

            BallastCapacity = cap;
            double total = 0;
            for (int i = 0; i < ballastTanks.Count; i++) total += ballastTanks[i].WaterKg;
            for (int i = 0; i < tankCavities.Count; i++) total += tankCavities[i].Water * Air.Water;
            BallastKg = total;
            subScanTimer = 99;
        }

        /// <summary>Writes current ballast water levels back to block entity NBT so LayUp and restarts preserve exact fill.</summary>
        public void FlushTankNbt(bool force = false)
        {
            var ba = api?.World?.BlockAccessor;
            for (int i = 0; i < ballastTanks.Count; i++)
            {
                var t = ballastTanks[i];
                if (!force && Math.Abs(t.WaterKg - t.SavedKg) < 25.0) continue;
                t.SavedKg = t.WaterKg;
                var live = atlas.LivePos(Body.Id, t.At.X, t.At.Y, t.At.Z);
                if (live != null && ba?.GetBlockEntity(live) is BallastTankEntity be)
                {
                    be.SetWaterKg(t.WaterKg, sync: true);
                    Body.SetBlockEntityData(t.At.X, t.At.Y, t.At.Z, be.ExportNbt());
                }
                else
                {
                    var tree = new TreeAttribute();
                    tree.SetDouble("ballastKg", t.WaterKg);
                    Body.SetBlockEntityData(t.At.X, t.At.Y, t.At.Z, tree.ToBytes());
                }
            }
        }

        /// <summary>Distributes a ballast water mass change (+kg = flood in / heavier, -kg = pump out / lighter) smoothly across tanks &amp; tank bays.</summary>
        public double AdjustBallast(double deltaKg)
        {
            if (BallastCapacity <= 0 || Math.Abs(deltaKg) < 1e-6 || !double.IsFinite(deltaKg)) return 0;
            double headroom = 0;
            if (deltaKg > 0)
            {
                for (int i = 0; i < ballastTanks.Count; i++) headroom += Math.Max(0, BallastTankEntity.MaxKg - ballastTanks[i].WaterKg);
                for (int i = 0; i < tankCavities.Count; i++) headroom += Math.Max(0, (tankCavities[i].Volume - tankCavities[i].Water) * Air.Water);
            }
            else
            {
                for (int i = 0; i < ballastTanks.Count; i++) headroom += ballastTanks[i].WaterKg;
                for (int i = 0; i < tankCavities.Count; i++) headroom += tankCavities[i].Water * Air.Water;
            }
            if (headroom < 1e-6) return 0;
            double share = Math.Min(1.0, Math.Abs(deltaKg) / headroom);
            double moved = 0;
            if (deltaKg > 0)
            {
                for (int i = 0; i < ballastTanks.Count; i++)
                {
                    double add = Math.Max(0, BallastTankEntity.MaxKg - ballastTanks[i].WaterKg) * share;
                    ballastTanks[i].WaterKg += add;
                    moved += add;
                }
                for (int i = 0; i < tankCavities.Count; i++)
                {
                    double addKg = Math.Max(0, (tankCavities[i].Volume - tankCavities[i].Water) * Air.Water) * share;
                    tankCavities[i].Water = Math.Min(tankCavities[i].Volume, tankCavities[i].Water + addKg / Air.Water);
                    moved += addKg;
                }
            }
            else
            {
                for (int i = 0; i < ballastTanks.Count; i++)
                {
                    double sub = ballastTanks[i].WaterKg * share;
                    ballastTanks[i].WaterKg -= sub;
                    moved -= sub;
                }
                for (int i = 0; i < tankCavities.Count; i++)
                {
                    double subKg = tankCavities[i].Water * Air.Water * share;
                    tankCavities[i].Water = Math.Max(0, tankCavities[i].Water - subKg / Air.Water);
                    moved -= subKg;
                }
            }
            double total = 0;
            for (int i = 0; i < ballastTanks.Count; i++) total += ballastTanks[i].WaterKg;
            for (int i = 0; i < tankCavities.Count; i++) total += tankCavities[i].Water * Air.Water;
            BallastKg = total;
            if (Math.Abs(moved) > 1e-3) Body.Wake();
            return moved;
        }

        /// <summary>Hand-cranking a ballast/bilge pump aboard: normal click pumps flooded bilge or ballast water OUT; Sneak+click floods ballast IN.</summary>
        public double HandPump(bool floodIn)
        {
            if (!floodIn && BilgeWater > 0.01)
            {
                double pumpedM3 = PumpBilge(0.60);
                if (pumpedM3 > 1e-4)
                {
                    pumpWheelAngle = (pumpWheelAngle + 1.8) % (GameMath.TWOPI * 100);
                    Body.SetSignal("pump", pumpWheelAngle);
                    return -pumpedM3 * Air.Water;
                }
            }
            if (!HasBallast) return 0;
            double depth = Depth;
            // An arm has so much work in it and no more: 600 kg against the first block of water, half of that against three.
            double strokeKg = floodIn ? 600.0 * (1.0 + Math.Sqrt(depth) * 0.15) : Math.Min(600.0, 1200.0 / (1.0 + depth));
            double moved = AdjustBallast(floodIn ? strokeKg : -strokeKg);
            if (Math.Abs(moved) > 1.0)
            {
                pumpWheelAngle = (pumpWheelAngle + (floodIn ? -1.8 : 1.8)) % (GameMath.TWOPI * 100);
                // Manual pumping overrides automatic depth hold so the crew stays in control.
                holdDepth = double.NaN;
                FlushTankNbt(force: true);
            }
            return moved;
        }

        // A pump with pistons and a governor on its stroke. At full stroke it moves so much with every turn, whatever the depth. What that takes from the shaft grows with the depth, and when it would be
        // more than a shaft of that speed can give, the governor shortens the stroke. So one steam engine lifts 800 kg a second out of ten blocks of depth and 270 out of thirty, and never stalls.
        const double PumpStroke = .03, PumpKeeps = .7, PumpPipes = 1, PumpTakes = EngineTorque / (93.0 * 93.0), ValveOpen = .18;          // cubic metres a radian, share of the work that reaches the water, blocks of depth lost in the pipes, what it may take from the shaft by its speed squared, square metres of open valve

        double pumpUse, pumpHead;          // how much of what the pumps could move they moved in the last moment, and against how much water

        /// <summary>What one pump moves at this speed, in kg a second, and what it takes from its shaft for it, in newton metres. Head is the water it works against, in blocks.</summary>
        internal static (double Kg, double Torque) Pumping(double speed, double head)
        {
            speed = Math.Abs(speed); double full = Air.Water * G * (Math.Max(0, head) + PumpPipes) * PumpStroke / PumpKeeps, stroke = Math.Min(1, PumpTakes * speed * speed / full);
            return (Air.Water * PumpStroke * stroke * speed, full * stroke);
        }

        /// <summary>What the pumps of a shaft take from it, seen from the shaft, whichever way it turns.</summary>
        double PumpLoad(Shafts.Shaft shaft, double speed)
        {
            if (pumpUse <= 0) return 0;
            double load = 0; foreach (var (_, _, hand) in shaft.Pumps) load += Pumping(speed * hand, pumpHead).Torque * Math.Abs(hand);
            return load * pumpUse * Math.Sign(speed);
        }

        /// <summary>The pumps have moved so much of what they could, against so much water: from the next moment on their shafts feel it.</summary>
        void PumpsWork(double moved, double could, double head)
        {
            if (could <= 0 || moved <= 0) return;
            pumpUse = Math.Max(pumpUse, Math.Min(1, moved / could)); pumpHead = Math.Max(pumpHead, head);
        }

        /// <summary>How quickly all pumps together can change her weight at this depth with the steam she has, in kg a second. For whoever has to begin in time.</summary>
        double PumpsAtBest(double depth)
        {
            double all = 0;
            foreach (var shaft in Drive.All)
            {
                if (shaft.Pumps.Count == 0 || shaft.Engines.Count == 0) continue;
                all += Math.Min(shaft.Pumps.Count, shaft.Engines.Count) * Pumping(93, depth).Kg;
            }
            return all;
        }

        /// <summary>Available axle-driven ballast pump rate in kg/s (for pumping out against depth or flooding in).</summary>
        public double PoweredPumpRate(bool floodIn) => PoweredPumpRate(floodIn, Depth);

        double PoweredPumpRate(bool floodIn, double depth)
        {
            double rate = 0;
            for (int i = 0; i < ballastPumps.Count; i++)
            {
                var (at, side) = ballastPumps[i];
                double rad = Math.Max(ShaftSpeedAt(at.X, at.Y, at.Z, side), ShaftSpeedAt(at.X, at.Y, at.Z, side.Opposite));
                if (rad > 0.25)
                {
                    // Inwards the sea does the work: it comes through the open valve by itself, and the pump only helps against the pipes.
                    rate += floodIn ? Pumping(rad, 0).Kg + Air.Water * ValveOpen * Math.Sqrt(2 * G * depth) : Pumping(rad, depth).Kg;
                }
            }
            return rate;
        }

        /// <summary>Directly probes world water above the body when Forces.Apply did not populate WaterSurfaceY (e.g. sleeping or anchored on seabed after restart).</summary>
        bool TryProbeWaterColumn(IBlockAccessor ba, out bool inWater, out double surfY)
        {
            inWater = false;
            surfY = double.NaN;
            int bx = (int)Math.Floor(Body.Position.X);
            int by = Math.Clamp((int)Math.Floor(Body.Position.Y), 0, ba.MapSizeY - 1);
            int bz = (int)Math.Floor(Body.Position.Z);
            if (ba.GetChunkAtBlockPos(bx, by, bz) == null) return false;
            var p = new BlockPos(bx, by, bz, 0);
            var fb = ba.GetBlock(p, BlockLayersAccess.Fluid);
            bool wet = fb != null && fb.Id != 0 && fb.IsLiquid();
            int startY = by;
            if (!wet && by + 1 < ba.MapSizeY)
            {
                p.Set(bx, by + 1, bz);
                var fu = ba.GetBlock(p, BlockLayersAccess.Fluid);
                if (fu != null && fu.Id != 0 && fu.IsLiquid()) { wet = true; startY = by + 1; }
            }
            if (!wet) return true; // chunk loaded and confirmed dry
            int maxScan = Math.Min(ba.MapSizeY - 1, startY + 192);
            int topY = startY;
            for (int sy = startY + 1; sy <= maxScan; sy++)
            {
                if ((sy & 31) == 0 && ba.GetChunkAtBlockPos(bx, sy, bz) == null) return false;
                p.Set(bx, sy, bz);
                var f = ba.GetBlock(p, BlockLayersAccess.Fluid);
                if (f != null && f.Id != 0 && f.IsLiquid()) topY = sy;
                else break;
            }
            p.Set(bx, topY, bz);
            var tf = ba.GetBlock(p, BlockLayersAccess.Fluid);
            inWater = true;
            surfY = topY + (tf != null && tf.LiquidLevel > 0 ? tf.LiquidLevel / 8.0 : 1.0);
            return true;
        }

        void SubmarineStep(double dt, IBlockAccessor ba)
        {
            subClock += dt;
            HullStrain = 0;
            CrushDepth = double.PositiveInfinity;
            subPlaneCmd = 0;
            pumpDemand = 0; pumpUse = pumpHead = 0;

            bool anySubFeatures = HasBallast || cabinCavities.Count > 0;
            if (!anySubFeatures)
            {
                Submerged = false;
                CabinAir = 1.0;
                return;
            }

            // Do not mutate depth hold, ballast, or cabin air while the submarine's world chunk is unloaded (e.g. during server restart load-in).
            if (ba == null || ba.GetChunkAtBlockPos((int)Math.Floor(Body.Position.X), Math.Clamp((int)Math.Floor(Body.Position.Y), 0, ba.MapSizeY - 1), (int)Math.Floor(Body.Position.Z)) == null)
                return;

            // Recompute BallastKg from live tanks + tank cavities and apply standalone tank water weight at each tank's exact local position.
            double tankOnlyKg = 0, bayKg = 0;
            for (int i = 0; i < ballastTanks.Count; i++)
            {
                double kg = ballastTanks[i].WaterKg;
                tankOnlyKg += kg;
                if (kg > 0.5 && !Body.IsSleeping)
                    Body.AddForce(new Vec3d(0, -kg * G, 0), Body.LocalToWorld(Middle(ballastTanks[i].At)));
            }
            for (int i = 0; i < tankCavities.Count; i++) bayKg += tankCavities[i].Water * Air.Water;
            BallastKg = tankOnlyKg + bayKg;

            double surfY = Body.WaterSurfaceY;
            bool inWater = double.IsFinite(surfY) && Body.SubmergedBlocks > 0.5;
            if (!inWater)
            {
                // Sleeping/anchored underwater subs skip Forces.Apply; probe world fluid directly and bail out if chunks above are still loading.
                if (!TryProbeWaterColumn(ba, out bool probedWet, out double probedSurf)) return;
                if (probedWet)
                {
                    inWater = true;
                    surfY = probedSurf;
                }
                else if (subProbeTicks < 3)
                {
                    subProbeTicks++;
                    return;
                }
            }
            if (inWater) { subProbeTicks = 3; dryOutTimer = 0; }
            else dryOutTimer += dt;
            double depth = inWater ? Math.Max(0.0, surfY - Body.Position.Y) : 0.0;
            double vy = Body.LinearVelocity.Y;

            // 1. Depth hold & ballast / diving-plane governor (only when CanDive & in water)
            if (CanDive && inWater && !Anchored && !Berthed)
            {
                double rise = Climb != 0 ? 0 : Trim;
                bool activeDiveCmd = Climb != 0 || Math.Abs(rise) > 0.01 || !double.IsNaN(holdDepth) || depth > 1.5;
                if (Climb < 0 || rise < -0.01) Submerged = true;

                if (activeDiveCmd && (Submerged || Climb < 0 || rise < -0.01))
                {
                    double wantVy, quickens = Math.Max(.01, PumpsAtBest(depth) * G / Math.Max(1, Body.Moves));          // how fast the pumps can change what she gains in speed
                    if (Climb != 0)
                    {
                        holdDepth = double.NaN;
                        subAsked = Climb;
                        wantVy = Climb > 0 ? 1.6 : -1.6;
                    }
                    else if (Math.Abs(rise) > 0.01)
                    {
                        holdDepth = double.NaN;
                        wantVy = rise;
                    }
                    else
                    {
                        if (double.IsNaN(holdDepth))
                        {
                            double est = Math.Max(0.0, depth - vy * 1.8);
                            if (est < 1.0 && subAsked > 0)
                            {
                                Submerged = false;
                                subAsked = 0;
                                holdDepth = double.NaN;
                                wantVy = 0;
                            }
                            else (holdDepth, stopping) = (Math.Max(1.0, est), true);
                        }
                        // A heavy boat with one pump needs a while until she weighs nothing again. She brakes as hard as her pumps can and stays where that ends, instead of climbing back to where somebody let go of the key.
                        if (stopping && !double.IsNaN(holdDepth)) { holdDepth = Math.Max(1.0, depth - vy * 1.8); if (Math.Abs(vy) < .1) stopping = false; }
                        wantVy = stopping || double.IsNaN(holdDepth) ? 0 : GameMath.Clamp((depth - holdDepth) * Math.Min(.25, Math.Sqrt(quickens)), -0.8, 0.8);          // no faster than the pumps can follow
                    }

                    if (Submerged)
                    {
                        // Exact Archimedes feedforward neutral-buoyancy controller (critically damped within single-pump slew rate):
                        // netBuoyKg > 0 => lighter than water (accelerates UP); < 0 => heavier than water (sinks DOWN).
                        double nonTankWaterKg = 0;
                        var cavs = Body.Cavities;
                        for (int i = 0; i < cavs.Count; i++) if (!cavs[i].IsTank) nonTankWaterKg += cavs[i].Water * Air.Water;
                        double totalWeightKg = Body.Mass + BallastKg + nonTankWaterKg;
                        double netBuoyKg = Body.SubmergedBlocks * Air.Water - totalWeightKg;
                        double now = netBuoyKg * G / Math.Max(1, Body.Moves), errVy = wantVy - vy - now * Math.Abs(now) / (2 * quickens);          // what she will still gain until the pumps have brought her back to even
                        double capLimit = Math.Max(2000.0, BallastCapacity * 0.28);
                        double heaviest = Math.Min(capLimit, Math.Max(500, 4 * Math.Max(PumpsAtBest(depth), PoweredPumpRate(false))));          // going down she takes in no more than her pumps lift out again in four seconds, or she cannot stop
                        double wantBuoyKg = GameMath.Clamp(errVy * Math.Max(450.0, Body.Mass * 0.055), vy > 0 && wantVy >= 0 ? -capLimit : -heaviest, capLimit);          // stopping on the way up she may take in more: she is not going down with it
                        double deltaBallastKg = netBuoyKg - wantBuoyKg; // >0 flood IN (heavier), <0 pump OUT (lighter)

                        if (Math.Abs(deltaBallastKg) > 15.0)
                        {
                            bool floodIn = deltaBallastKg > 0;
                            pumpDemand = Math.Clamp(deltaBallastKg / Math.Max(60.0, .5 * PumpsAtBest(depth)), -1.0, 1.0);          // full steam for more than the pumps can do in half a second
                            double maxRate = PoweredPumpRate(floodIn);
                            if (maxRate > 1.0)
                            {
                                double stepKg = Math.Sign(deltaBallastKg) * Math.Min(Math.Abs(deltaBallastKg), maxRate * dt);
                                double moved = AdjustBallast(stepKg); PumpsWork(Math.Abs(moved), maxRate * dt, floodIn ? 0 : depth);
                                if (Math.Abs(moved) > 0.1) pumpWheelAngle = (pumpWheelAngle + (moved > 0 ? -4.0 : 4.0) * dt) % (GameMath.TWOPI * 100);
                            }
                        }

                        // Submerged Elevator diving planes assist depth climb/dive & level hold when moving forward in water.
                        if (Math.Abs(Speed) > 0.5)
                        {
                            subPlaneCmd = double.IsNaN(holdDepth)
                                ? GameMath.Clamp(Climb * 0.34 + Trim * 0.14, -0.38, 0.38)
                                : GameMath.Clamp((stopping ? 0 : (depth - holdDepth) * 0.16) - vy * 0.14, -0.35, 0.35);          // while she stops the depth to hold runs ahead of her: then the planes go against the way she moves and nothing else
                        }
                    }
                    else if (BallastKg > 5.0)
                    {
                        // Surfaced after ascending: pump out remaining ballast to clean surface trim.
                        pumpDemand = -0.8;
                        double maxOut = PoweredPumpRate(floodIn: false);
                        if (maxOut > 1.0)
                        {
                            double moved = AdjustBallast(-Math.Min(BallastKg, maxOut * dt)); PumpsWork(Math.Abs(moved), maxOut * dt, depth);
                            if (Math.Abs(moved) > 0.1) pumpWheelAngle = (pumpWheelAngle + 4.0 * dt) % (GameMath.TWOPI * 100);
                        }
                    }
                }
                else if (Submerged && depth < 0.8 && BallastKg < 50.0)
                {
                    Submerged = false;
                    holdDepth = double.NaN;
                }
            }
            else if (!inWater && dryOutTimer >= 0.5)
            {
                Submerged = false;
                holdDepth = double.NaN;
            }

            // 2. Cabin air consumption (people & fires) + surface/open-hatch replenishment + hull crush depth checks
            if (cabinCavities.Count > 0)
            {
                if ((subScanTimer += dt) >= 0.5)
                {
                    subScanTimer = 0;
                    ScanCabinOccupantsAndFires(ba);
                }

                double minAir = 1.0;

                for (int i = 0; i < cabinCavities.Count; i++)
                {
                    var c = cabinCavities[i];
                    if (c.Water >= c.Volume * 0.85) continue;

                    double cabinTopY = Body.LocalToWorld(new Vec3d(c.LocalCentre.X, c.Ceiling, c.LocalCentre.Z)).Y;
                    bool cabinUnderWater = inWater && cabinTopY <= surfY + 0.10;

                    // Air depletion when sealed & submerged; rapid refill when surfaced or hatch opened above water.
                    if (c.Sealed && cabinUnderWater)
                    {
                        double occ = (i < cabinPeople.Length ? cabinPeople[i] : 0) + (i < cabinFireEquiv.Length ? cabinFireEquiv[i] : 0);
                        double drainVolPerSec = occ * (1.0 / 12.0);
                        if (drainVolPerSec > 0)
                            c.Air = Math.Clamp(c.Air - (drainVolPerSec / Math.Max(1.0, c.Volume)) * dt, 0.0, 1.0);
                    }
                    else if (inWater || dryOutTimer >= 0.5)
                    {
                        double refill = c.Sealed ? 0.20 : 0.65;
                        c.Air = Math.Min(1.0, c.Air + refill * dt);
                    }
                    if (c.Air < minAir) minAir = c.Air;

                    // Material crush depth check on the weakest enclosing hull block.
                    if (c.Sealed && inWater && double.IsFinite(c.CrushDepth))
                    {
                        if (c.CrushDepth < CrushDepth) CrushDepth = c.CrushDepth;
                        var wc = c.WeakestCell;
                        var weakW = Body.LocalToWorld(new Vec3d(wc.X + 0.5, wc.Y + 0.5, wc.Z + 0.5));
                        double weakDepth = Math.Max(0.0, surfY - weakW.Y);
                        double strain = weakDepth / Math.Max(1.0, c.CrushDepth);
                        if (strain > HullStrain) HullStrain = strain;
                        if (strain >= 0.75)
                        {
                            double interval = strain >= 0.95 ? 0.7 : 1.5;
                            if (subClock >= hullCreakAt)
                            {
                                hullCreakAt = subClock + interval;
                                HullCreaking = weakW;
                            }
                        }
                        if (strain >= 1.0)
                        {
                            crushAccum += dt * (1.0 + 3.0 * (strain - 1.0));
                            if (crushAccum >= 1.5)
                            {
                                crushAccum = 0;
                                string code = Body.GetBlockCode(wc.X, wc.Y, wc.Z) ?? "";
                                Breached.Add((new BlockPos(wc.X, wc.Y, wc.Z, 0), weakW, code));
                            }
                        }
                    }
                }
                if (HullStrain < 0.75) HullCreaking = null;
                if (HullStrain < 0.95) crushAccum = Math.Max(0, crushAccum - dt * 0.5);
                CabinAir = minAir;
            }
            else
            {
                CabinAir = 1.0;
                crushAccum = 0;
            }

            // Also refill any unsealed cavities (e.g., hatch just opened on the surface) back to fresh air.
            var allCavs = Body.Cavities;
            for (int i = 0; i < allCavs.Count; i++)
            {
                var c = allCavs[i];
                if (!c.Sealed && !c.IsTank && c.Air < 1.0 && (!inWater || Body.Position.Y >= surfY - 0.5))
                    c.Air = Math.Min(1.0, c.Air + 0.65 * dt);
            }

            Body.SetSignal("pump", pumpWheelAngle);
        }

        void ScanCabinOccupantsAndFires(IBlockAccessor ba)
        {
            int nc = cabinCavities.Count;
            if (cabinPeople.Length != nc) cabinPeople = new int[nc];
            if (cabinFireEquiv.Length != nc) cabinFireEquiv = new double[nc];
            Array.Clear(cabinPeople, 0, nc);
            Array.Clear(cabinFireEquiv, 0, nc);
            if (api == null || nc == 0) return;

            int CabinAt(int lx, int ly, int lz, bool allowBorder)
            {
                for (int i = 0; i < nc; i++)
                {
                    var c = cabinCavities[i];
                    if (c.Contains(lx, ly, lz) || (allowBorder && c.Borders(lx, ly, lz))) return i;
                }
                return -1;
            }

            // 1. Living crew (players, villagers, animals) inside each sealed cabin, deduplicated by exact EntityId.
            var seenIds = new HashSet<long>();
            void CheckEntity(Vintagestory.API.Common.Entities.Entity e)
            {
                if (e == null || !e.Alive || !seenIds.Add(e.EntityId)) return;
                var wpos = atlas.PosInWorld(e)?.XYZ ?? e.Pos.XYZ;
                double maxR = Body.BoundingRadius + 3;
                if (wpos.SquareDistanceTo(Body.Position) > maxR * maxR) return;
                var l = Body.WorldToLocal(wpos);
                int lx = (int)Math.Floor(l.X), ly = (int)Math.Floor(l.Y + 0.5), lz = (int)Math.Floor(l.Z);
                int ci = CabinAt(lx, ly, lz, false);
                if (ci < 0) ci = CabinAt(lx, ly - 1, lz, false);
                if (ci >= 0) cabinPeople[ci]++;
            }

            foreach (var p in api.World.AllOnlinePlayers) CheckEntity(p?.Entity);
            float r = (float)(Body.BoundingRadius + 3);
            var nearby = api.World.GetEntitiesAround(Body.Position, r, r, e => e is EntityAgent && e.Alive);
            if (nearby != null)
                for (int i = 0; i < nearby.Length; i++) CheckEntity(nearby[i]);

            // 2. Running steam engines (including PumpsOnly shafts) & active burners inside/bordering each cabin.
            foreach (var shaft in Drive.All)
            {
                double valve = shaft.Lifts ? Math.Abs(Raise) : shaft.PumpsOnly ? Math.Abs(pumpDemand) : Math.Abs(steam);
                if (valve <= 0.05) continue;
                for (int ei = 0; ei < shaft.Engines.Count; ei++)
                {
                    var ep = shaft.Engines[ei];
                    int ci = CabinAt(ep.X, ep.Y, ep.Z, true);
                    if (ci >= 0) cabinFireEquiv[ci] += 2.5 * valve;
                }
            }
            if (Flame > 0.05)
            {
                for (int bi = 0; bi < burners.Count; bi++)
                {
                    var bp = burners[bi];
                    int ci = CabinAt(bp.X, bp.Y, bp.Z, true);
                    if (ci >= 0) cabinFireEquiv[ci] += 3.0 * Flame;
                }
            }

            // 3. Pre-cached lit firepits, forges, coal piles & lit torches inside each cabin (0 GetBlockPositions allocations).
            if (ba != null && cabinFireBlocks.Count > 0)
            {
                for (int i = 0; i < cabinFireBlocks.Count; i++)
                {
                    var (cell, ci, kind) = cabinFireBlocks[i];
                    if (ci < 0 || ci >= nc) continue;
                    if (kind == 1) { cabinFireEquiv[ci] += 0.5; continue; }
                    if (atlas.LivePos(Body.Id, cell.X, cell.Y, cell.Z) is not { } live) continue;
                    var be = ba.GetBlockEntity(live);
                    if (be is BlockEntityFirepit { IsBurning: true } || be is BlockEntityForge { IsBurning: true } || be is BlockEntityCoalPile { IsBurning: true })
                        cabinFireEquiv[ci] += 2.5;
                }
            }
        }
    }
}
