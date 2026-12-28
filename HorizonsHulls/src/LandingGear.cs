using System.Collections.Generic;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// Wooden-strut spoked landing wheel for fixed-wing aircraft and carts.
    /// Carries <c>atlasRoll: true</c> so Atlas Core applies low rolling resistance along its wheel axis,
    /// strong lateral tire grip across it, and wheel braking when the brake signal is raised.
    /// </summary>
    public sealed class BlockLandingGear : Block, IGridParts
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

        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            float ry = Moving.Facing(this);
            // Right-hand rotation around Side.GetCCW() with positive wheelspin moves tire top forward along Side.
            var axle = Side.GetCCW();
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("landinggear"), ry, "base")?.Translate(x, y, z) };
            yield return Moving.Turning(
                Moving.Shape(capi, this, Moving.Own("landinggear"), ry, "wheel"),
                x, y, z, new Vec3f(.5f, 5.5f / 16f, .5f), Moving.Dir(axle),
                b => b.GetSignal("wheelspin"));
        }
    }
}
