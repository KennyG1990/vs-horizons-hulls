using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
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

        /// <summary>Placing turns the block to face the player first, so the owner is only known here.</summary>
        public override bool DoPlaceBlock(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ItemStack byItemStack)
        {
            if (!base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack)) return false;
            if (world.Side == EnumAppSide.Server && world.BlockAccessor.GetBlockEntity(blockSel.Position) is BlockEntityBerth be) be.BelongsTo(byPlayer);
            return true;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api)) return false;
            if (byPlayer is IServerPlayer sp && blockSel?.Position != null && world.Api.ModLoader.GetModSystem<ShipYard>() is { } yard)
            {
                if (sp.Entity?.Controls.ShiftKey == true) yard.OpenBerth(sp, blockSel.Position);
                else yard.UseBerth(sp, blockSel.Position, Outward);
            }
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[]
            {
                new WorldInteraction { ActionLangCode = "horizonshulls:use-berth", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "horizonshulls:name-berth", HotKeyCode = "shift", MouseButton = EnumMouseButton.Right }
            };
        }
    }

    /// <summary>Server-side watch on a mooring berth block: gently draws in slow approaching ships and cleans up if the berth is broken. Knows its name and who may send ships to it.</summary>
    public sealed class BlockEntityBerth : BlockEntity
    {
        public string BerthName { get; private set; } = "";
        public string OwnerUid { get; private set; } = "";
        public List<int> GroupUids { get; private set; } = new();
        public bool IsPublic { get; private set; }
        bool entered;

        public BlockFacing Outward => (Block as BlockBerth)?.Outward ?? BlockFacing.NORTH;
        ShipYard Yard => Api?.Side == EnumAppSide.Server ? Api.ModLoader?.GetModSystem<ShipYard>() : null;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (api.Side != EnumAppSide.Server || ShipYard.Rests(api)) return;
            RegisterGameTickListener(Watch, 250);
            Enter();
        }

        void Watch(float dt)
        {
            if (!entered) Enter();
            Yard?.WatchBerth(Pos, Outward);
        }

        /// <summary>Puts the berth on the list that ships are sent by.</summary>
        void Enter()
        {
            if (Pos.dimension != 0 || Yard?.Berths is not { } book) return;
            book.Put(Pos, Outward, BerthName, OwnerUid, GroupUids, IsPublic);
            entered = true;
        }

        public void BelongsTo(IPlayer by)
        {
            OwnerUid = by?.PlayerUID ?? "";
            GroupUids = BeaconRegistry.GroupsOf(by);
            Enter(); MarkDirty(true);
        }

        /// <summary>The owner may have joined or left a group since.</summary>
        internal void RefreshGroups(IServerPlayer by)
        {
            if (OwnerUid == "" || OwnerUid != by.PlayerUID) return;
            var now = BeaconRegistry.GroupsOf(by);
            if (now.SequenceEqual(GroupUids)) return;
            GroupUids = now;
            Enter(); MarkDirty(true);
        }

        public void Configure(string name, bool isPublic, IServerPlayer by)
        {
            BerthName = BeaconRegistry.CleanName(name, "");
            IsPublic = isPublic;
            if (by != null && OwnerUid == "") OwnerUid = by.PlayerUID;          // whoever first looks after an old berth has it
            if (by != null && OwnerUid == by.PlayerUID) GroupUids = BeaconRegistry.GroupsOf(by);
            Enter(); MarkDirty(true);
        }

        public override void OnBlockRemoved()
        {
            if (Pos.dimension == 0) Yard?.OnBerthRemoved(Pos);
            base.OnBlockRemoved();
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetString("berthName", BerthName);
            tree.SetString("ownerUid", OwnerUid);
            tree.SetString("groupUids", string.Join(",", GroupUids));
            tree.SetBool("isPublic", IsPublic);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            BerthName = BeaconRegistry.CleanName(tree.GetString("berthName", ""), "");
            OwnerUid = tree.GetString("ownerUid", "") ?? "";
            GroupUids = (tree.GetString("groupUids", "") ?? "").Split(',').Select(g => int.TryParse(g, out int id) ? id : 0).Where(id => id != 0).Distinct().ToList();
            IsPublic = tree.GetBool("isPublic");
            entered = false;
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            if (BerthName != "") dsc.AppendLine(Lang.Get("horizonshulls:berth-info-name", BerthName));
            dsc.AppendLine(Lang.Get("horizonshulls:beacon-info-privacy", Lang.Get("horizonshulls:beacon-ui-privacy-" + (IsPublic || OwnerUid == "" ? "public" : "private"))));
        }
    }
}
