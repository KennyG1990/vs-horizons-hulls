using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>
    /// Mooring berth / skyport post: placed on the edge of a quay or skyport platform with its brass clamp arm facing outward.
    /// Draws slow approaching ships flush alongside the landing and holds them dead still in calm air or gales (#36, #25).
    /// </summary>
    public sealed class BlockBerth : Block
    {
        public BlockFacing Outward => BlockFacing.FromCode(Variant["side"] ?? "north") ?? BlockFacing.NORTH;

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api)) return false;
            if (byPlayer is IServerPlayer sp && blockSel?.Position != null)
                world.Api.ModLoader.GetModSystem<ShipYard>()?.UseBerth(sp, blockSel.Position, Outward);
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[] { new WorldInteraction { ActionLangCode = "horizonshulls:use-berth", MouseButton = EnumMouseButton.Right } };
        }
    }

    /// <summary>Server-side watch on a mooring berth block: gently draws in slow approaching ships and cleans up if the berth is broken.</summary>
    public sealed class BlockEntityBerth : BlockEntity
    {
        public BlockFacing Outward => (Block as BlockBerth)?.Outward ?? BlockFacing.NORTH;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (api.Side == EnumAppSide.Server && !ShipYard.Rests(api))
                RegisterGameTickListener(Watch, 250);
        }

        void Watch(float dt)
        {
            Api?.ModLoader?.GetModSystem<ShipYard>()?.WatchBerth(Pos, Outward);
        }

        public override void OnBlockRemoved()
        {
            if (Api?.Side == EnumAppSide.Server)
                Api.ModLoader?.GetModSystem<ShipYard>()?.OnBerthRemoved(Pos);
            base.OnBlockRemoved();
        }
    }
}
