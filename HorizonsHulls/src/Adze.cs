using System;
using System.Collections.Generic;
using System.Text;
using AtlasCore.Api;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace HorizonsHulls
{
    /// <summary>
    /// The boat builder's tool. Every stroke takes a chip as thick as a sixteenth of a block off the side one looks at: a log becomes a board, a trough or the slope of a bow.
    /// What is left is the game's own chiselled block. So it can be carried off, set down elsewhere and finished with the chisel, and it weighs and floats as what it is.
    /// </summary>
    public sealed class ItemAdze : Item
    {
        const string Mode = "toolMode", Done = "horizonshulls-strokes"; SkillItem[] cuts;
        /// <summary>What each of them is working on. The side sinks with every stroke and the eye slips over it, onto whatever lies behind: the blade stays with the block until one looks at other wood.</summary>
        readonly System.Collections.Concurrent.ConcurrentDictionary<long, BlockSelection> at = new();

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api); if (api is not ICoreClientAPI capi) return;
            cuts = ObjectCacheUtil.GetOrCreate(api, "horizonshulls-adze-cuts", () => Array.ConvertAll(Enum.GetValues<Cut>(), c => new SkillItem { Code = new AssetLocation("horizonshulls:" + c.ToString().ToLowerInvariant()), Name = Lang.Get("horizonshulls:adze-" + c.ToString().ToLowerInvariant()) }.WithIcon(capi, (g, x, y, w, h, ink) => Draw(g, x, y, w, h, ink, c))));
        }
        public override void OnUnloaded(ICoreAPI api) { if (cuts != null) foreach (var c in cuts) c?.Dispose(); cuts = null; api.ObjectCache.Remove("horizonshulls-adze-cuts"); base.OnUnloaded(api); }

        public override SkillItem[] GetToolModes(ItemSlot slot, IClientPlayer forPlayer, BlockSelection sel) => cuts;
        public override int GetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel) => slot.Itemstack.Attributes.GetInt(Mode);
        public override void SetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel, int to) => slot.Itemstack.Attributes.SetInt(Mode, GameMath.Clamp(to, 0, (int)Cut.Hollow));

        double Pace => Attributes["strokeSeconds"].AsDouble(.4);

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent by, BlockSelection sel, EntitySelection entity, bool first, ref EnumHandHandling handling)
        {
            if (sel == null || (by as EntityPlayer)?.Player is not { } player || !Woodwork.Takes(api, sel.Position, player)) { base.OnHeldInteractStart(slot, by, sel, entity, first, ref handling); return; }
            if (Begin(by, player, sel)) handling = EnumHandHandling.PreventDefault;
        }
        public bool Begin(EntityAgent by, IPlayer player, BlockSelection sel) { if (!api.World.Claims.TryAccess(player, sel.Position, EnumBlockAccessFlags.BuildOrBreak)) return false; by.Attributes.SetInt(Done, 0); at[by.EntityId] = sel.Clone(); return true; }

        public override bool OnHeldInteractStep(float seconds, ItemSlot slot, EntityAgent by, BlockSelection sel, EntitySelection entity)
        {
            if (!slot.Empty && (by as EntityPlayer)?.Player is { } player) Work(seconds, slot, by, player, sel); return !slot.Empty;
        }

        /// <summary>So many seconds the button has been held now: strikes as often as that makes due. It goes wherever one looks in the meantime.</summary>
        public void Work(float seconds, ItemSlot slot, EntityAgent by, IPlayer player, BlockSelection sel)
        {
            int due = (int)(seconds / Pace); if (due <= by.Attributes.GetInt(Done)) return; by.Attributes.SetInt(Done, due);
            if (api.Side == EnumAppSide.Client || !at.TryGetValue(by.EntityId, out var last)) return; if (sel != null && Woodwork.Takes(api, sel.Position, player)) at[by.EntityId] = sel.Clone(); else sel = last;
            if (!Woodwork.Takes(api, sel.Position, player) || !api.World.Claims.TryAccess(player, sel.Position, EnumBlockAccessFlags.BuildOrBreak)) return;
            int chips = Woodwork.Stroke(api.World, sel, (Cut)GetToolMode(slot, player, sel), player); if (chips == 0) return;
            var spot = sel.Position.ToVec3d().Add(sel.HitPosition); if (api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) && raw is IAtlasPhysicsApi atlas && atlas.TryFindAboard(sel.Position, out var ship, out var cell)) spot = ship.LocalToWorld(new Vec3d(cell.X, cell.Y, cell.Z).Add(sel.HitPosition));
            api.World.PlaySoundAt(new AssetLocation("game:sounds/player/knap" + (api.World.Rand.Next(2) + 1)), spot.X, spot.Y, spot.Z, null, true, 14, .8f);
            if (Woodwork.WoodOf(api.World, sel.Position) is { } wood) api.World.SpawnCubeParticles(spot, new ItemStack(wood), .2f, 5, .5f);
            // A chip is a small thing. Six of them blunt it as much as felling a log blunts an axe.
            if (player.WorldData.CurrentGameMode != EnumGameMode.Creative && api.World.Rand.Next(6) == 0) DamageItem(api.World, by, slot);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot slot) => new[]
        {
            new WorldInteraction { ActionLangCode = "horizonshulls:adze-help-" + ((Cut)slot.Itemstack.Attributes.GetInt(Mode)).ToString().ToLowerInvariant(), MouseButton = EnumMouseButton.Right },
            new WorldInteraction { ActionLangCode = "horizonshulls:adze-help-mode", HotKeyCode = "toolmodeselect", MouseButton = EnumMouseButton.None }
        }.Append(base.GetHeldInteractionHelp(slot));

        /// <summary>A block seen from the front, and what the cut leaves of it.</summary>
        static void Draw(Context g, int x, int y, float w, float h, double[] ink, Cut cut)
        {
            double a = x + w * .2, b = x + w * .8, top = y + h * .22, low = y + h * .78, t = h * .11; g.SetSourceRGBA(ink[0], ink[1], ink[2], ink[3] * .35); g.LineWidth = 1.5; g.Rectangle(a, top, b - a, low - top); g.Stroke();
            g.SetSourceRGBA(ink); g.NewPath();
            if (cut == Cut.Board) g.Rectangle(a, low - t, b - a, t);
            else if (cut == Cut.Slope) { g.MoveTo(a, low); g.LineTo(b, low); g.LineTo(b, top); g.ClosePath(); }
            else { g.MoveTo(a, top); g.LineTo(a + t, top); g.LineTo(a + t, low - t); g.LineTo(b - t, low - t); g.LineTo(b - t, top); g.LineTo(b, top); g.LineTo(b, low); g.LineTo(a, low); g.ClosePath(); }
            g.Fill();
        }
    }

    /// <summary>What a stroke of the adze takes away. Board: the whole side. Slope: from the nearest edge, deepest there. Hollow: the middle, and the walls stay.</summary>
    public enum Cut { Board, Slope, Hollow }

    /// <summary>Wood worked down bit by bit. A stroke goes by what is there and remembers nothing, so anybody can go on with it, with the chisel in between or not.</summary>
    public static class Woodwork
    {
        const int N = 16;
        /// <summary>A trough keeps walls and a floor this thick, in sixteenths. Thinner takes a board cut from outside.</summary>
        public const int Wall = 2;

        public static bool Takes(ICoreAPI api, BlockPos pos, IPlayer by)
        {
            var b = api.World.BlockAccessor.GetBlock(pos); if (b is BlockMicroBlock) return b is BlockChisel && WoodOf(api.World, pos) != null;
            return b.BlockMaterial == EnumBlockMaterial.Wood && ItemChisel.IsChiselingAllowedFor(api, pos, b, by);
        }

        /// <summary>The wood a block is made of, whether whole or worked. Nothing when it is something else, or has something else in it.</summary>
        public static Block WoodOf(IWorldAccessor world, BlockPos pos)
        {
            var b = world.BlockAccessor.GetBlock(pos); if (b is not BlockMicroBlock) return b.BlockMaterial == EnumBlockMaterial.Wood && (b.DrawType == EnumDrawType.Cube || b.Shape?.Base?.Path == "block/basic/cube") ? b : null;
            if (world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityMicroBlock { BlockIds: { Length: > 0 } ids }) return null; foreach (int id in ids) if (world.GetBlock(id)?.BlockMaterial != EnumBlockMaterial.Wood) return null; return world.GetBlock(ids[0]);
        }

        /// <summary>One stroke. Says how many bits came off: none when this cut has nothing left to take.</summary>
        public static int Stroke(IWorldAccessor world, BlockSelection sel, Cut cut, IPlayer by)
        {
            var ba = world.BlockAccessor; var pos = sel.Position; var wood = WoodOf(world, pos); if (wood == null) return 0; var be = ba.GetBlockEntity(pos) as BlockEntityChisel; bool fresh = be == null; var voxels = new BoolArray16x16x16(); byte[,,] made = new byte[N, N, N];
            if (fresh) { for (int x = 0; x < N; x++) for (int y = 0; y < N; y++) for (int z = 0; z < N; z++) voxels[x, y, z] = true; } else be.BeginEdit(out voxels, out made);
            var off = Chips(voxels, sel.Face, sel.HitPosition, cut, f => Goes(world, pos, f, wood)); if (off.Count == 0) return 0;
            if (fresh) { ba.SetBlock(world.GetBlock(new AssetLocation("game:chiseledblock")).Id, pos); be = ba.GetBlockEntity(pos) as BlockEntityChisel; if (be == null) return 0; be.WasPlaced(wood, ""); be.BeginEdit(out voxels, out made); }
            foreach (var (x, y, z) in off) voxels[x, y, z] = false; be.EndEdit(voxels, made); if (be.VoxelCuboids.Count == 0) { ba.SetBlock(0, pos); return off.Count; }
            be.RegenSelectionBoxes(world, by); be.MarkDirty(true); ba.GetChunkAtBlockPos(pos)?.MarkModified(); ba.TriggerNeighbourBlockUpdate(pos); return off.Count;
        }

        /// <summary>The trough runs on into the next block when that is the same wood, or has been worked as well.</summary>
        static bool Goes(IWorldAccessor world, BlockPos pos, BlockFacing to, Block wood)
        {
            var next = pos.AddCopy(to); var b = world.BlockAccessor.GetBlock(next); return b is BlockMicroBlock ? WoodOf(world, next) != null : b.Id == wood.Id || b.FirstCodePart() == wood.FirstCodePart() && b.Variant?["wood"] == wood.Variant?["wood"] && b.BlockMaterial == EnumBlockMaterial.Wood;
        }

        /// <summary>Which bits the next stroke takes. Hit is where on the side it lands, in the block's own space.</summary>
        public static List<(int X, int Y, int Z)> Chips(BoolArray16x16x16 there, BlockFacing face, Vec3d hit, Cut cut, System.Func<BlockFacing, bool> goes)
        {
            // Depth counts from the side that is worked, a and b lie in it: a along x, or z on the sides that look east and west; b upwards, or along z on top and bottom.
            bool flat = face.Axis == EnumAxis.Y; int top = face.Normali.X + face.Normali.Y + face.Normali.Z > 0 ? N - 1 : 0, way = top > 0 ? -1 : 1;
            (int, int, int) At(int depth, int a, int b) { int d = top + way * depth; return face.Axis switch { EnumAxis.X => (d, b, a), EnumAxis.Y => (a, d, b), _ => (a, b, d) }; }
            bool Is(int depth, int a, int b) { var (x, y, z) = At(depth, a, b); return there[x, y, z]; }
            BlockFacing low = face.Axis == EnumAxis.X ? BlockFacing.NORTH : BlockFacing.WEST, high = low.Opposite, under = flat ? BlockFacing.NORTH : BlockFacing.DOWN, over = under.Opposite; double ha = face.Axis == EnumAxis.X ? hit.Z : hit.X, hb = flat ? hit.Z : hit.Y;
            int edge = 0; if (cut == Cut.Slope) { var far = new[] { ha, 1 - ha, hb, 1 - hb }; for (int i = 1; i < 4; i++) if (far[i] < far[edge]) edge = i; }
            int a0 = 0, a1 = N, b0 = 0, b1 = N, deepest = N - 1; if (cut == Cut.Hollow) { a0 = goes(low) ? 0 : Wall; a1 = goes(high) ? N : N - Wall; b0 = goes(under) ? 0 : Wall; b1 = goes(over) ? N : N - Wall; deepest = N - Wall; }
            var off = new List<(int, int, int)>();
            for (int k = 1; k <= (cut == Cut.Slope ? 2 * N : deepest) && off.Count == 0; k++)
                for (int a = a0; a < a1; a++) for (int b = b0; b < b1; b++)
                {
                    double depth = k; if (cut == Cut.Slope) { int s = edge switch { 0 => a, 1 => N - 1 - a, 2 => b, _ => N - 1 - b }; depth = Math.Min(k, N) * (1 - (s + .5) / N) + Math.Max(0, k - N); }
                    for (int d = 0; d < N && d + .5 < depth; d++) if (Is(d, a, b)) off.Add(At(d, a, b));
                }
            return off;
        }
    }
}
