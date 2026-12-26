using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AtlasCore.Api;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace HorizonsHulls
{
    /// <summary>One corner of a piece of cloth: which block, in the world or aboard, and where on it.</summary>
    [ProtoContract] public sealed class CanvasCorner { [ProtoMember(1)] public int X; [ProtoMember(2)] public int Y; [ProtoMember(3)] public int Z; [ProtoMember(4)] public int Dimension; [ProtoMember(5)] public double HitX; [ProtoMember(6)] public double HitY; [ProtoMember(7)] public double HitZ; }
    [ProtoContract] public sealed class CanvasHang { [ProtoMember(1)] public List<CanvasCorner> Corners; [ProtoMember(2)] public int Loose; }
    [ProtoContract] public sealed class CanvasTake { [ProtoMember(1)] public string Id; }

    /// <summary>Sailcloth in the hand. Click three or four corners, and it hangs between them. One piece in the stack is one block by one.</summary>
    public sealed class ItemCanvas : Item
    {
        public const string Mode = "looseness";
        /// <summary>Drawn tight, hung as a sail, hung loosely, and with enough to spare to be thrown over something.</summary>
        public static readonly double[] Spare = { .015, .05, .2, .5 };
        SkillItem[] ways;

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api); if (api is not ICoreClientAPI capi) return;
            ways = ObjectCacheUtil.GetOrCreate(api, "horizonshulls-canvas-ways", () => new[] { "tight", "sail", "loose", "over" }.Select((w, i) => new SkillItem { Code = new AssetLocation("horizonshulls:canvas-" + w), Name = Lang.Get("horizonshulls:canvas-" + w) }.WithIcon(capi, (cr, x, y, wide, high, rgba) =>
            {
                // The line it would hang in, seen from the side.
                cr.SetSourceRGBA(rgba[0], rgba[1], rgba[2], rgba[3]); cr.LineWidth = wide * .08; double sag = high * new[] { .04, .18, .4, .62 }[i]; cr.MoveTo(x + wide * .1, y + high * .2); cr.CurveTo(x + wide * .3, y + high * .2 + sag, x + wide * .7, y + high * .2 + sag, x + wide * .9, y + high * .2); cr.Stroke();
            })).ToArray());
        }
        public override void OnUnloaded(ICoreAPI api) { base.OnUnloaded(api); if (ways != null) foreach (var w in ways) w.Dispose(); ways = null; }
        public override SkillItem[] GetToolModes(ItemSlot slot, IClientPlayer forPlayer, BlockSelection sel) => ways;
        public override int GetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel) => slot.Itemstack?.Attributes.GetInt(Mode, 1) ?? 1;
        public override void SetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel, int to) => slot.Itemstack.Attributes.SetInt(Mode, GameMath.Clamp(to, 0, 3));

        public ClothSpec Spec => new() { Kind = Code.ToString(), Texture = Attributes["clothTexture"].AsString("game:block/cloth/linen/normal1"), KgPerArea = .4, Breaks = 20000, Stretch = .08, Leaks = .03 };

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent by, BlockSelection sel, EntitySelection entity, bool first, ref EnumHandHandling handling)
        {
            if (!first) return; if (sel == null && !by.Controls.ShiftKey) { base.OnHeldInteractStart(slot, by, sel, entity, first, ref handling); return; }
            handling = EnumHandHandling.PreventDefault; if (api is ICoreClientAPI) api.ModLoader.GetModSystem<CanvasSystem>()?.Click(slot, sel, by.Controls.ShiftKey);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot slot) => new[] { new WorldInteraction { ActionLangCode = "horizonshulls:canvas-help-corner", MouseButton = EnumMouseButton.Right }, new WorldInteraction { ActionLangCode = "horizonshulls:canvas-help-done", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift" }, new WorldInteraction { ActionLangCode = "horizonshulls:canvas-help-way", HotKeyCode = "toolmodeselect", MouseButton = EnumMouseButton.None } }.Append(base.GetHeldInteractionHelp(slot));
    }

    /// <summary>Hangs sailcloth between corners and takes it down again.</summary>
    public sealed class CanvasSystem : ModSystem
    {
        const double Side = 16, Reach = 6; ICoreClientAPI capi; ICoreServerAPI sapi; IClientNetworkChannel net; readonly List<(CanvasCorner Corner, RopeEnd End)> chosen = new(); int slotWas = -1; ICloth aimed; double held, lost; bool down;
        /// <summary>For tests: a game that nobody sits at has no mouse to catch.</summary>
        public bool Forced;
        /// <summary>What there is to say about the cloth in the hand or in the crosshair, for the line above the hotbar.</summary>
        public string Hint { get; private set; } = "";
        IAtlasPhysicsApi Atlas => (capi ?? (ICoreAPI)sapi)?.ObjectCache.TryGetValue("atlasphysics.api", out var raw) == true ? raw as IAtlasPhysicsApi : null;
        static INetworkChannel Register(INetworkChannel c) => c.RegisterMessageType<CanvasHang>().RegisterMessageType<CanvasTake>();
        /// <summary>How much of it a piece of this size takes, in blocks by blocks.</summary>
        public static int Takes(double area) => Math.Max(1, (int)Math.Ceiling(area - .05));

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api; ((IServerNetworkChannel)Register(api.Network.RegisterChannel("horizonshulls.canvas"))).SetMessageHandler<CanvasHang>((by, m) => Hang(by, m)).SetMessageHandler<CanvasTake>((by, m) => TakeDown(by, m));
            api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => { if (Atlas is { } a) a.ClothCameOff += (c, _) => { if (Ours(c) != null && c.Corners.All(e => e.Tie == RopeTie.Loose)) Drop(c, null); }; });
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api; net = (IClientNetworkChannel)Register(api.Network.RegisterChannel("horizonshulls.canvas")); api.Event.RegisterGameTickListener(Look, 40);
            api.Event.MouseDown += e => { if (e.Button != EnumMouseButton.Right || !EmptyHand || aimed == null || !capi.Input.MouseGrabbed && !Forced) return; down = true; held = 0; e.Handled = true; }; api.Event.MouseUp += e => { if (e.Button == EnumMouseButton.Right) down = false; };
        }

        // ------------------------------------------------------------ choosing corners

        static RopeEnd EndAt(IAtlasPhysicsApi atlas, IWorldAccessor world, CanvasCorner c)
        {
            var pos = new BlockPos(c.X, c.Y, c.Z, c.Dimension); if (world.BlockAccessor.GetBlock(pos).Id == 0) return null; var hit = new Vec3d(GameMath.Clamp(c.HitX, -.05, 1.05), GameMath.Clamp(c.HitY, -.05, 1.05), GameMath.Clamp(c.HitZ, -.05, 1.05));
            return atlas.TryFindAboard(pos, out var body, out var cell) ? RopeEnd.ToBody(body.Id, new Vec3d(cell.X, cell.Y, cell.Z).Add(hit), cell) : RopeEnd.ToWorld(pos.ToVec3d().Add(hit), pos);
        }
        static Vec3d Where(IAtlasPhysicsApi atlas, RopeEnd e) => e.Tie == RopeTie.Body ? atlas.GetBody(e.BodyId)?.LocalToWorld(e.At) : e.At;

        void Say(string key, params object[] with) => capi.TriggerIngameError(this, "horizonshulls-" + key, Lang.Get("horizonshulls:" + key, with));

        public void Click(ItemSlot slot, BlockSelection sel, bool done)
        {
            if (slot.Itemstack?.Collectible is not ItemCanvas canvas || Atlas is not { } atlas) return;
            if (done && sel == null) { chosen.Clear(); return; }
            var c = new CanvasCorner { X = sel.Position.X, Y = sel.Position.Y, Z = sel.Position.Z, Dimension = sel.Position.dimension, HitX = sel.HitPosition.X, HitY = sel.HitPosition.Y, HitZ = sel.HitPosition.Z }; if (EndAt(atlas, capi.World, c) is not { } end || Where(atlas, end) is not { } at) return;
            foreach (var (_, e) in chosen) { double far = Where(atlas, e)?.DistanceTo(at) ?? 0; if (far < .4) { Say("canvas-close"); return; } if (far > Side * 1.42) { Say("canvas-far", Side); return; } }
            chosen.Add((c, end)); slotWas = capi.World.Player.InventoryManager.ActiveHotbarSlotNumber; capi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), at.X, at.Y, at.Z, null, true, 16, .6f);
            if (chosen.Count < 4 && !(done && chosen.Count == 3)) return;
            var piece = atlas.TryCloth(canvas.Spec, chosen.Select(q => q.End).ToList(), null, ItemCanvas.Spare[canvas.GetToolMode(slot, capi.World.Player, null)]); int need = piece == null ? 0 : Takes(piece.Area); atlas.TryCloth(null, null, null);
            if (piece == null || need > slot.StackSize && capi.World.Player.WorldData.CurrentGameMode != EnumGameMode.Creative) { Say("canvas-short", need, slot.StackSize); chosen.RemoveAt(chosen.Count - 1); return; }
            net.SendPacket(new CanvasHang { Corners = chosen.Select(q => q.Corner).ToList(), Loose = canvas.GetToolMode(slot, capi.World.Player, null) }); chosen.Clear();
        }

        bool EmptyHand => capi.World.Player?.InventoryManager.ActiveHotbarSlot?.Empty == true;

        void Look(float dt)
        {
            var me = capi.World.Player; if (me?.Entity == null || Atlas is not { } atlas) return; var slot = me.InventoryManager.ActiveHotbarSlot;
            if (chosen.Count > 0 && (slot?.Itemstack?.Collectible is not ItemCanvas || me.InventoryManager.ActiveHotbarSlotNumber != slotWas || chosen.Any(q => Where(atlas, q.End) is not { } w || w.DistanceTo(me.Entity.Pos.XYZ) > 40))) chosen.Clear();
            if (chosen.Count > 0 && slot.Itemstack.Collectible is ItemCanvas canvas)
            {
                // What is still missing is where the crosshair points. With one corner so far there is nothing to show yet but a line, and a line says enough with the third.
                var sel = me.CurrentBlockSelection; Vec3d last = sel != null && EndAt(atlas, capi.World, new CanvasCorner { X = sel.Position.X, Y = sel.Position.Y, Z = sel.Position.Z, Dimension = sel.Position.dimension, HitX = sel.HitPosition.X, HitY = sel.HitPosition.Y, HitZ = sel.HitPosition.Z }) is { } e ? Where(atlas, e) : null;
                if (last != null && chosen.Any(q => Where(atlas, q.End).DistanceTo(last) < .4)) last = null; var shown = atlas.TryCloth(canvas.Spec, chosen.Select(q => q.End).ToList(), last, ItemCanvas.Spare[canvas.GetToolMode(slot, me, null)]);
                Hint = shown == null ? Lang.Get("horizonshulls:canvas-corners", chosen.Count) : Lang.Get("horizonshulls:canvas-takes", chosen.Count, Takes(shown.Area), slot.StackSize);
            }
            else { Hint = ""; atlas.TryCloth(null, null, null); }
            // Cloth flutters out of the crosshair and back into it. So long as that takes no longer than a blink, it is still the one that is meant.
            var was = aimed; aimed = null; if (!EmptyHand) { down = false; return; } var eye = me.Entity.Pos.XYZ.Add(me.Entity.LocalEyePos); var look = me.Entity.Pos.GetViewVector().ToVec3d(); double near = Math.Min(4.5, me.CurrentBlockSelection?.HitPosition is { } hit && atlas.TryFindAboard(me.CurrentBlockSelection.Position, out _, out _) == false ? me.CurrentBlockSelection.Position.ToVec3d().Add(hit).DistanceTo(eye) : 4.5);
            foreach (var c in atlas.Cloths) if (Ours(c) != null && c.Nearest(eye, look, near, out double away)) (aimed, near) = (c, away);
            if (aimed != null) lost = 0; else if (was != null && (lost += dt) < .5 && atlas.GetCloth(was.Id) is { } still) aimed = still;
            if (aimed != null) Hint = Lang.Get("horizonshulls:canvas-aimed", (int)Math.Floor(Takes(aimed.Area) * aimed.Whole + .001)) + (aimed.Whole < 1 ? " " + Lang.Get("horizonshulls:canvas-torn") : "");
            if (!down || aimed == null) { held = 0; return; } if ((held += dt) < .35) return; down = false; net.SendPacket(new CanvasTake { Id = aimed.Id.ToString("N") });
        }

        // ------------------------------------------------------------ the server's side of it

        static string Ours(ICloth c) => c.Spec.Kind.StartsWith("horizonshulls:canvas-") ? c.Spec.Kind : null;
        void Tell(IServerPlayer p, string key, params object[] with) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, with));

        public ICloth Hang(IServerPlayer by, CanvasHang m)
        {
            var slot = by.InventoryManager.ActiveHotbarSlot; if (slot?.Itemstack?.Collectible is not ItemCanvas canvas || Atlas is not { } atlas || m.Corners?.Count is not (3 or 4) || m.Loose is < 0 or > 3) return null; var ends = new List<RopeEnd>(); var at = new List<Vec3d>(); var here = atlas.PosInWorld(by.Entity).XYZ;
            foreach (var c in m.Corners)
            {
                if (!double.IsFinite(c.HitX + c.HitY + c.HitZ) || EndAt(atlas, sapi.World, c) is not { } e || Where(atlas, e) is not { } w || w.DistanceTo(here) > 45) return null; if (e.Tie == RopeTie.World && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return null;
                if (at.Any(q => q.DistanceTo(w) is < .35f or > (float)(Side * 1.45))) return null; ends.Add(e); at.Add(w);
            }
            if (at[^1].DistanceTo(here) > Reach + 2) return null; var piece = atlas.AddCloth(canvas.Spec, ends, ItemCanvas.Spare[m.Loose]); if (piece == null) return null; int need = Takes(piece.Area); bool free = by.WorldData.CurrentGameMode == EnumGameMode.Creative;
            if (!free && slot.StackSize < need) { atlas.RemoveCloth(piece.Id); Tell(by, "canvas-short", need, slot.StackSize); return null; } if (!free) { slot.TakeOut(need); slot.MarkDirty(); } sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), at[^1].X, at[^1].Y, at[^1].Z, null, true, 24); return piece;
        }

        public void TakeDown(IServerPlayer by, CanvasTake m)
        {
            if (!Guid.TryParse(m.Id ?? "", out var id) || Atlas is not { } atlas || atlas.GetCloth(id) is not { } c || Ours(c) == null || by.InventoryManager.ActiveHotbarSlot?.Empty != true) return; var here = atlas.PosInWorld(by.Entity).XYZ; if (!c.Corners.Any(e => e.Tie != RopeTie.Loose && Where(atlas, e)?.DistanceTo(here) < 24)) return;
            foreach (var e in c.Corners) if (e.Tie == RopeTie.World && e.Cell != null && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return; Drop(c, by);
        }

        /// <summary>Taken down, or come loose from everything: what is left of it comes back as cloth. Holes are holes.</summary>
        void Drop(ICloth c, IServerPlayer by)
        {
            int n = (int)Math.Floor(Takes(c.Area) * c.Whole + .001); var at = c.Corners.Select(e => e.Tie == RopeTie.Loose ? null : Where(Atlas, e)).FirstOrDefault(p => p != null) ?? c.Corners[0].At; Atlas.RemoveCloth(c.Id); if (sapi.World.GetItem(new AssetLocation(c.Spec.Kind)) is not { } item || n < 1) return; if (by != null) at = Atlas.PosInWorld(by.Entity).XYZ.Add(0, .5, 0);
            for (; n > 0; n -= 64) { var stack = new ItemStack(item, Math.Min(64, n)); if (by == null || !by.InventoryManager.TryGiveItemstack(stack, true)) sapi.World.SpawnItemEntity(stack, at); }
        }
    }
}
