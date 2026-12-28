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
        public const int ChuteMode = 4;
        /// <summary>Drawn tight, hung as a sail, hung loosely, and with enough to spare to be thrown over something.</summary>
        public static readonly double[] Spare = { .015, .05, .2, .5 };
        SkillItem[] ways;

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api); if (api is not ICoreClientAPI capi) return;
            ways = ObjectCacheUtil.GetOrCreate(api, "horizonshulls-canvas-ways", () => new[] { "tight", "sail", "loose", "over", "chute" }.Select((w, i) => new SkillItem { Code = new AssetLocation("horizonshulls:canvas-" + w), Name = Lang.Get("horizonshulls:canvas-" + w) }.WithIcon(capi, (cr, x, y, wide, high, rgba) =>
            {
                cr.SetSourceRGBA(rgba[0], rgba[1], rgba[2], rgba[3]); cr.LineWidth = wide * .08;
                if (i == ChuteMode)
                {
                    // A canopy dome with four shroud lines meeting at a crate below.
                    double cx = x + wide * .5, top = y + high * .18, rim = y + high * .46, bot = y + high * .82;
                    cr.MoveTo(x + wide * .14, rim); cr.CurveTo(x + wide * .24, top, x + wide * .76, top, x + wide * .86, rim); cr.Stroke();
                    cr.LineWidth = wide * .05;
                    foreach (double sx in new[] { .16, .38, .62, .84 }) { cr.MoveTo(x + wide * sx, rim); cr.LineTo(cx, bot - high * .08); cr.Stroke(); }
                    cr.Rectangle(cx - wide * .1, bot - high * .08, wide * .2, high * .16); cr.Fill();
                    return;
                }
                // The line it would hang in, seen from the side.
                double sag = high * new[] { .04, .18, .4, .62 }[i]; cr.MoveTo(x + wide * .1, y + high * .2); cr.CurveTo(x + wide * .3, y + high * .2 + sag, x + wide * .7, y + high * .2 + sag, x + wide * .9, y + high * .2); cr.Stroke();
            })).ToArray());
        }
        public override void OnUnloaded(ICoreAPI api) { base.OnUnloaded(api); if (ways != null) foreach (var w in ways) w.Dispose(); ways = null; }
        public override SkillItem[] GetToolModes(ItemSlot slot, IClientPlayer forPlayer, BlockSelection sel) => ways;
        public override int GetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel) => GameMath.Clamp(slot.Itemstack?.Attributes.GetInt(Mode, 1) ?? 1, 0, ChuteMode);
        public override void SetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel, int to) => slot.Itemstack.Attributes.SetInt(Mode, GameMath.Clamp(to, 0, ChuteMode));

        public ClothSpec Spec => new() { Kind = Code.ToString(), Texture = Attributes["clothTexture"].AsString("game:block/cloth/linen/normal1"), KgPerArea = .4, Breaks = 20000, Stretch = .08, Leaks = .03 };

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent by, BlockSelection sel, EntitySelection entity, bool first, ref EnumHandHandling handling)
        {
            if (ShipYard.Rests(api)) return;
            if (!first) return; if (sel == null && !by.Controls.ShiftKey) { base.OnHeldInteractStart(slot, by, sel, entity, first, ref handling); return; }
            handling = EnumHandHandling.PreventDefault; if (api is ICoreClientAPI) api.ModLoader.GetModSystem<CanvasSystem>()?.Click(slot, sel, by.Controls.ShiftKey);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot slot)
        {
            if (ShipYard.Rests(api)) return base.GetHeldInteractionHelp(slot);
            bool chute = (slot?.Itemstack?.Attributes.GetInt(Mode, 1) ?? 1) == ChuteMode;
            return new[]
            {
                new WorldInteraction { ActionLangCode = chute ? "horizonshulls:canvas-help-chute-corner" : "horizonshulls:canvas-help-corner", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = chute ? "horizonshulls:canvas-help-chute-one" : "horizonshulls:canvas-help-done", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift" },
                new WorldInteraction { ActionLangCode = "horizonshulls:canvas-help-way", HotKeyCode = "toolmodeselect", MouseButton = EnumMouseButton.None }
            }.Append(base.GetHeldInteractionHelp(slot));
        }
    }

    /// <summary>Hangs sailcloth between corners and takes it down again.</summary>
    public sealed class CanvasSystem : ModSystem
    {
        const double Side = 16, Reach = 6; ICoreClientAPI capi; ICoreServerAPI sapi; IClientNetworkChannel net; readonly List<(CanvasCorner Corner, RopeEnd End)> chosen = new(); int slotWas = -1; ICloth aimed; double held, lost; bool down;
        IAtlasPhysicsApi subscribedAtlas;
        /// <summary>For tests: a game that nobody sits at has no mouse to catch.</summary>
        public bool Forced;
        /// <summary>What there is to say about the cloth in the hand or in the crosshair, for the line above the hotbar.</summary>
        public string Hint { get; private set; } = "";
        IAtlasPhysicsApi Atlas => (capi ?? (ICoreAPI)sapi)?.ObjectCache.TryGetValue("atlasphysics.api", out var raw) == true ? raw as IAtlasPhysicsApi : null;
        static INetworkChannel Register(INetworkChannel c) => c.RegisterMessageType<CanvasHang>().RegisterMessageType<CanvasTake>();
        /// <summary>How much of it a piece of this size takes, in blocks by blocks.</summary>
        public static int Takes(double area) => Math.Max(1, (int)Math.Ceiling(area - .05));

        public static RopeSpec ShroudSpec => new() { Kind = "horizonshulls:shroud", Texture = "game:block/cloth/reedrope", Thickness = .045, KgPerBlock = .12, Breaks = 15000, Stretch = .06, Grip = RopeGrip.None };
        static bool IsIntactShroudFor(IRope r, Guid clothId) =>
            (r.A.Tie == RopeTie.Cloth && r.A.ClothId == clothId && r.B.Tie != RopeTie.Loose) ||
            (r.B.Tie == RopeTie.Cloth && r.B.ClothId == clothId && r.A.Tie != RopeTie.Loose);
        static bool HasShrouds(IAtlasPhysicsApi a, Guid clothId) => a.Ropes.Any(r => IsIntactShroudFor(r, clothId));

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            var ch = (IServerNetworkChannel)Register(api.Network.RegisterChannel("horizonshulls.canvas"));
            if (ShipYard.Rests(api)) return;
            ch.SetMessageHandler<CanvasHang>((by, m) => Hang(by, m)).SetMessageHandler<CanvasTake>((by, m) => TakeDown(by, m));
            api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                if (Atlas is not { } a) return;
                subscribedAtlas = a;
                a.ClothCameOff += OnClothCameOff;
                a.RopeCameOff += OnRopeCameOff;
                a.RopeBroke += OnRopeBroke;
            });
        }

        void OnClothCameOff(ICloth c, int _)
        {
            if (subscribedAtlas is { } a && Ours(c) != null && c.Corners.All(e => e.Tie == RopeTie.Loose) && !HasShrouds(a, c.Id)) Drop(c, null);
        }

        void OnRopeCameOff(IRope r, bool _)
        {
            if (subscribedAtlas is not { } a || r == null) return;
            if (r.Spec.Kind == "horizonshulls:shroud" && (r.A.Tie == RopeTie.Loose || r.B.Tie == RopeTie.Loose))
            {
                Guid cid = r.A.Tie == RopeTie.Cloth ? r.A.ClothId : r.B.Tie == RopeTie.Cloth ? r.B.ClothId : Guid.Empty;
                if (cid == Guid.Empty && r.Note?.StartsWith("chute:") == true) Guid.TryParse(r.Note.Substring(6), out cid);
                a.RemoveRope(r.Id);
                if (cid != Guid.Empty && a.GetCloth(cid) is { } c && Ours(c) != null && c.Corners.All(e => e.Tie == RopeTie.Loose) && !HasShrouds(a, cid)) Drop(c, null);
                return;
            }
            Guid clothId = r.A.Tie == RopeTie.Cloth ? r.A.ClothId : r.B.Tie == RopeTie.Cloth ? r.B.ClothId : Guid.Empty;
            if (clothId != Guid.Empty && a.GetCloth(clothId) is { } cl && Ours(cl) != null && cl.Corners.All(e => e.Tie == RopeTie.Loose) && !HasShrouds(a, clothId)) Drop(cl, null);
        }

        void OnRopeBroke(IRope first, IRope second)
        {
            if (subscribedAtlas is not { } a) return;
            Guid cid = Guid.Empty;
            foreach (var seg in new[] { first, second })
            {
                if (seg == null) continue;
                if (seg.A.Tie == RopeTie.Cloth) cid = seg.A.ClothId;
                else if (seg.B.Tie == RopeTie.Cloth) cid = seg.B.ClothId;
                else if (cid == Guid.Empty && seg.Note?.StartsWith("chute:") == true) Guid.TryParse(seg.Note.Substring(6), out cid);
                if (seg.Spec.Kind == "horizonshulls:shroud") a.RemoveRope(seg.Id);
            }
            if (cid != Guid.Empty && a.GetCloth(cid) is { } c && Ours(c) != null && c.Corners.All(e => e.Tie == RopeTie.Loose) && !HasShrouds(a, cid)) Drop(c, null);
        }

        public override void Dispose()
        {
            if (subscribedAtlas != null)
            {
                subscribedAtlas.ClothCameOff -= OnClothCameOff;
                subscribedAtlas.RopeCameOff -= OnRopeCameOff;
                subscribedAtlas.RopeBroke -= OnRopeBroke;
                subscribedAtlas = null;
            }
            base.Dispose();
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api; net = (IClientNetworkChannel)Register(api.Network.RegisterChannel("horizonshulls.canvas"));
            if (ShipYard.Rests(api)) return;
            api.Event.RegisterGameTickListener(Look, 40);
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
            int mode = canvas.GetToolMode(slot, capi.World.Player, null);
            var c = new CanvasCorner { X = sel.Position.X, Y = sel.Position.Y, Z = sel.Position.Z, Dimension = sel.Position.dimension, HitX = sel.HitPosition.X, HitY = sel.HitPosition.Y, HitZ = sel.HitPosition.Z }; if (EndAt(atlas, capi.World, c) is not { } end || Where(atlas, end) is not { } at) return;
            if (mode == ItemCanvas.ChuteMode)
            {
                if (done && chosen.Count == 0)
                {
                    capi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), at.X, at.Y, at.Z, null, true, 16, .6f);
                    net.SendPacket(new CanvasHang { Corners = new List<CanvasCorner> { c }, Loose = mode });
                    return;
                }
                foreach (var (_, e) in chosen) { double far = Where(atlas, e)?.DistanceTo(at) ?? 0; if (far < .3) { Say("canvas-close"); return; } if (far > 12) { Say("canvas-far", 12); return; } }
                chosen.Add((c, end)); slotWas = capi.World.Player.InventoryManager.ActiveHotbarSlotNumber; capi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), at.X, at.Y, at.Z, null, true, 16, .6f);
                if (chosen.Count < 4) return;
                net.SendPacket(new CanvasHang { Corners = chosen.Select(q => q.Corner).ToList(), Loose = mode }); chosen.Clear();
                return;
            }
            foreach (var (_, e) in chosen) { double far = Where(atlas, e)?.DistanceTo(at) ?? 0; if (far < .4) { Say("canvas-close"); return; } if (far > Side * 1.42) { Say("canvas-far", Side); return; } }
            chosen.Add((c, end)); slotWas = capi.World.Player.InventoryManager.ActiveHotbarSlotNumber; capi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), at.X, at.Y, at.Z, null, true, 16, .6f);
            if (chosen.Count < 4 && !(done && chosen.Count == 3)) return;
            var piece = atlas.TryCloth(canvas.Spec, chosen.Select(q => q.End).ToList(), null, ItemCanvas.Spare[mode]); int need = piece == null ? 0 : Takes(piece.Area); atlas.TryCloth(null, null, null);
            int have = CountCanvas(capi.World.Player, canvas.Code);
            if (piece == null || need > have && capi.World.Player.WorldData.CurrentGameMode != EnumGameMode.Creative) { Say("canvas-short", need, have); chosen.RemoveAt(chosen.Count - 1); return; }
            net.SendPacket(new CanvasHang { Corners = chosen.Select(q => q.Corner).ToList(), Loose = mode }); chosen.Clear();
        }

        bool EmptyHand => capi.World.Player?.InventoryManager.ActiveHotbarSlot?.Empty == true;

        void Look(float dt)
        {
            var me = capi.World.Player; if (me?.Entity == null || Atlas is not { } atlas) return; var slot = me.InventoryManager.ActiveHotbarSlot;
            if (chosen.Count > 0 && (slot?.Itemstack?.Collectible is not ItemCanvas || me.InventoryManager.ActiveHotbarSlotNumber != slotWas || chosen.Any(q => Where(atlas, q.End) is not { } w || w.DistanceTo(me.Entity.Pos.XYZ) > 40))) chosen.Clear();
            if (slot?.Itemstack?.Collectible is ItemCanvas heldCanvas && heldCanvas.GetToolMode(slot, me, null) == ItemCanvas.ChuteMode)
            {
                atlas.TryCloth(null, null, null);
                Hint = chosen.Count == 0 ? Lang.Get("horizonshulls:canvas-chute-hint") : Lang.Get("horizonshulls:canvas-chute-corners", chosen.Count);
            }
            else if (chosen.Count > 0 && slot.Itemstack.Collectible is ItemCanvas canvas)
            {
                // What is still missing is where the crosshair points. With one corner so far there is nothing to show yet but a line, and a line says enough with the third.
                var sel = me.CurrentBlockSelection; Vec3d last = sel != null && EndAt(atlas, capi.World, new CanvasCorner { X = sel.Position.X, Y = sel.Position.Y, Z = sel.Position.Z, Dimension = sel.Position.dimension, HitX = sel.HitPosition.X, HitY = sel.HitPosition.Y, HitZ = sel.HitPosition.Z }) is { } e ? Where(atlas, e) : null;
                if (last != null && chosen.Any(q => Where(atlas, q.End).DistanceTo(last) < .4)) last = null; var shown = atlas.TryCloth(canvas.Spec, chosen.Select(q => q.End).ToList(), last, ItemCanvas.Spare[canvas.GetToolMode(slot, me, null)]);
                Hint = shown == null ? Lang.Get("horizonshulls:canvas-corners", chosen.Count) : Lang.Get("horizonshulls:canvas-takes", chosen.Count, Takes(shown.Area), CountCanvas(me, canvas.Code));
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

        static int CountCanvas(IPlayer by, AssetLocation code)
        {
            if (by?.InventoryManager == null || code == null) return 0;
            int n = 0;
            foreach (var invName in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
                if (by.InventoryManager.GetOwnInventory(invName) is { } inv)
                    foreach (var s in inv) if (s?.Itemstack?.Collectible?.Code?.Equals(code) == true) n += s.StackSize;
            return n;
        }

        static bool TakeCanvas(IServerPlayer by, AssetLocation code, ItemSlot activeSlot, int need)
        {
            if (CountCanvas(by, code) < need) return false;
            if (activeSlot?.Itemstack?.Collectible?.Code?.Equals(code) == true && need > 0)
            {
                int take = Math.Min(need, activeSlot.StackSize); activeSlot.TakeOut(take); activeSlot.MarkDirty(); need -= take;
            }
            foreach (var invName in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
                if (by.InventoryManager.GetOwnInventory(invName) is { } inv)
                    foreach (var s in inv)
                    {
                        if (need <= 0) return true;
                        if (s == activeSlot || s?.Itemstack?.Collectible?.Code?.Equals(code) != true) continue;
                        int take = Math.Min(need, s.StackSize); s.TakeOut(take); s.MarkDirty(); need -= take;
                    }
            return need <= 0;
        }

        static int CountRope(IServerPlayer by)
        {
            int n = 0;
            foreach (var invName in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
                if (by.InventoryManager.GetOwnInventory(invName) is { } inv)
                    foreach (var s in inv) if (s?.Itemstack?.Collectible?.Code?.Path == "rope" && s.Itemstack.Collectible.Code.Domain == "game") n += s.StackSize;
            return n;
        }

        static bool TakeRope(IServerPlayer by, int need)
        {
            if (CountRope(by) < need) return false;
            foreach (var invName in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
                if (by.InventoryManager.GetOwnInventory(invName) is { } inv)
                    foreach (var s in inv)
                    {
                        if (need <= 0) return true;
                        if (s?.Itemstack?.Collectible?.Code?.Path != "rope" || s.Itemstack.Collectible.Code.Domain != "game") continue;
                        int take = Math.Min(need, s.StackSize); s.TakeOut(take); s.MarkDirty(); need -= take;
                    }
            return need <= 0;
        }

        ICloth RigParachute(IServerPlayer by, ItemSlot slot, ItemCanvas canvas, IAtlasPhysicsApi atlas, CanvasHang m)
        {
            if (m.Corners?.Count is not (1 or 4)) return null;
            var here = atlas.PosInWorld(by.Entity).XYZ;
            var ends = new List<RopeEnd>(4); var at = new List<Vec3d>(4);
            if (m.Corners.Count == 1)
            {
                var c0 = m.Corners[0];
                if (!double.IsFinite(c0.HitX + c0.HitY + c0.HitZ)) return null;
                foreach (var (hx, hz) in new[] { (.1, .1), (.9, .1), (.9, .9), (.1, .9) })
                {
                    var cc = new CanvasCorner { X = c0.X, Y = c0.Y, Z = c0.Z, Dimension = c0.Dimension, HitX = hx, HitY = .98, HitZ = hz };
                    if (EndAt(atlas, sapi.World, cc) is not { } e || Where(atlas, e) is not { } w || w.DistanceTo(here) > Reach + 2) return null;
                    if (e.Tie == RopeTie.World && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return null;
                    ends.Add(e); at.Add(w);
                }
            }
            else
            {
                foreach (var c in m.Corners)
                {
                    if (!double.IsFinite(c.HitX + c.HitY + c.HitZ) || EndAt(atlas, sapi.World, c) is not { } e || Where(atlas, e) is not { } w || w.DistanceTo(here) > 45) return null;
                    if (e.Tie == RopeTie.World && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return null;
                    if (at.Any(q => q.DistanceTo(w) is < .25f or > 14f)) return null;
                    ends.Add(e); at.Add(w);
                }
                if (at[^1].DistanceTo(here) > Reach + 2) return null;
            }
            double minX = at.Min(p => p.X), maxX = at.Max(p => p.X), minZ = at.Min(p => p.Z), maxZ = at.Max(p => p.Z), maxY = at.Max(p => p.Y);
            double cx = (minX + maxX) * .5, cz = (minZ + maxZ) * .5, span = Math.Max(maxX - minX, maxZ - minZ);
            double width = GameMath.Clamp(Math.Max(4.0, Math.Ceiling(span * 2.0)), 4.0, 8.0);
            double shroudLen = Math.Max(4.8, width * 1.15);
            double half = width * .5, canopyY = maxY + Math.Min(2.4, shroudLen * .5);
            var cut = new[] { new Vec3d(cx - half, canopyY, cz - half), new Vec3d(cx + half, canopyY, cz - half), new Vec3d(cx + half, canopyY, cz + half), new Vec3d(cx - half, canopyY, cz + half) };
            // Pair each load anchor with the nearest distinct canopy corner so shrouds never cross.
            var usedC = new bool[4]; var pair = new int[4];
            for (int k = 0; k < 4; k++)
            {
                int best = -1; double bestD = double.MaxValue;
                for (int j = 0; j < 4; j++) { if (usedC[j]) continue; double d = at[k].DistanceTo(cut[j]); if (d < bestD) (best, bestD) = (j, d); }
                usedC[best] = true; pair[k] = best;
                if (bestD > shroudLen * .98) shroudLen = bestD * 1.15;
            }
            bool free = by.WorldData.CurrentGameMode == EnumGameMode.Creative;
            int needCloth = Takes(width * width * 1.04 * 1.04);
            int haveCloth = CountCanvas(by, canvas.Code);
            if (!free && haveCloth < needCloth) { Tell(by, "canvas-short", needCloth, haveCloth); return null; }
            if (!free && CountRope(by) < 4) { Tell(by, "canvas-need-rope", 4, CountRope(by)); return null; }
            var piece = atlas.AddCloth(canvas.Spec, new[] { RopeEnd.Loose(), RopeEnd.Loose(), RopeEnd.Loose(), RopeEnd.Loose() }, .04, cut);
            if (piece == null) return null;
            piece.Note = "chute";
            var madeRopes = new List<IRope>(4);
            string tag = "chute:" + piece.Id.ToString("N");
            for (int k = 0; k < 4; k++)
            {
                var r = atlas.AddRope(ShroudSpec, ends[k], RopeEnd.ToCloth(piece.Id, pair[k]), shroudLen, shroudLen, new[] { at[k], cut[pair[k]] });
                if (r == null) { foreach (var mr in madeRopes) atlas.RemoveRope(mr.Id); atlas.RemoveCloth(piece.Id); return null; }
                r.Note = tag; madeRopes.Add(r);
            }
            if (!free) { TakeCanvas(by, canvas.Code, slot, needCloth); TakeRope(by, 4); }
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), cx, canopyY, cz, null, true, 24);
            return piece;
        }

        public ICloth Hang(IServerPlayer by, CanvasHang m)
        {
            var slot = by.InventoryManager.ActiveHotbarSlot; if (slot?.Itemstack?.Collectible is not ItemCanvas canvas || Atlas is not { } atlas || m == null) return null;
            if (m.Loose == ItemCanvas.ChuteMode) return RigParachute(by, slot, canvas, atlas, m);
            if (m.Corners?.Count is not (3 or 4) || m.Loose is < 0 or > 3) return null; var ends = new List<RopeEnd>(); var at = new List<Vec3d>(); var here = atlas.PosInWorld(by.Entity).XYZ;
            foreach (var c in m.Corners)
            {
                if (!double.IsFinite(c.HitX + c.HitY + c.HitZ) || EndAt(atlas, sapi.World, c) is not { } e || Where(atlas, e) is not { } w || w.DistanceTo(here) > 45) return null; if (e.Tie == RopeTie.World && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return null;
                if (at.Any(q => q.DistanceTo(w) is < .35f or > (float)(Side * 1.45))) return null; ends.Add(e); at.Add(w);
            }
            if (at[^1].DistanceTo(here) > Reach + 2) return null; var piece = atlas.AddCloth(canvas.Spec, ends, ItemCanvas.Spare[m.Loose]); if (piece == null) return null; int need = Takes(piece.Area); bool free = by.WorldData.CurrentGameMode == EnumGameMode.Creative;
            int have = CountCanvas(by, canvas.Code);
            if (!free && have < need) { atlas.RemoveCloth(piece.Id); Tell(by, "canvas-short", need, have); return null; } if (!free) TakeCanvas(by, canvas.Code, slot, need); sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/cloth"), at[^1].X, at[^1].Y, at[^1].Z, null, true, 24); return piece;
        }

        public void TakeDown(IServerPlayer by, CanvasTake m)
        {
            if (!Guid.TryParse(m.Id ?? "", out var id) || Atlas is not { } atlas || atlas.GetCloth(id) is not { } c || Ours(c) == null || by.InventoryManager.ActiveHotbarSlot?.Empty != true) return;
            var here = atlas.PosInWorld(by.Entity).XYZ;
            bool inReach = c.Corners.Any(e => e.Tie != RopeTie.Loose && Where(atlas, e)?.DistanceTo(here) < 24) || Enumerable.Range(0, 4).Any(k => c.CornerAt(k).DistanceTo(here) < 24);
            if (!inReach) return;
            foreach (var e in c.Corners) if (e.Tie == RopeTie.World && e.Cell != null && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return;
            string tag = "chute:" + id.ToString("N");
            foreach (var r in atlas.Ropes)
            {
                bool related = r.Note == tag || (r.A.Tie == RopeTie.Cloth && r.A.ClothId == id) || (r.B.Tie == RopeTie.Cloth && r.B.ClothId == id);
                if (!related) continue;
                foreach (var e in new[] { r.A, r.B })
                    if (e.Tie == RopeTie.World && e.Cell != null && !sapi.World.Claims.TryAccess(by, e.Cell, EnumBlockAccessFlags.BuildOrBreak)) return;
            }
            Drop(c, by);
        }

        /// <summary>Taken down, or come loose from everything: what is left of it comes back as cloth. Holes are holes.</summary>
        void Drop(ICloth c, IServerPlayer by)
        {
            int n = (int)Math.Floor(Takes(c.Area) * c.Whole + .001);
            var at = c.Corners.Select(e => e.Tie == RopeTie.Loose ? null : Where(Atlas, e)).FirstOrDefault(p => p != null) ?? c.CornerAt(0);
            string tag = "chute:" + c.Id.ToString("N");
            int ownShrouds = 0;
            foreach (var r in Atlas.Ropes.ToArray())
            {
                bool intactOwn = r.Note == tag && IsIntactShroudFor(r, c.Id);
                bool clothStump = (r.A.Tie == RopeTie.Cloth && r.A.ClothId == c.Id) || (r.B.Tie == RopeTie.Cloth && r.B.ClothId == c.Id);
                if (intactOwn) { Atlas.RemoveRope(r.Id); ownShrouds++; }
                else if (clothStump && r.Spec.Kind == "horizonshulls:shroud") Atlas.RemoveRope(r.Id);
            }
            Atlas.RemoveCloth(c.Id);
            if (by != null) at = Atlas.PosInWorld(by.Entity).XYZ.Add(0, .5, 0);
            if (ownShrouds > 0 && (by == null || by.WorldData.CurrentGameMode != EnumGameMode.Creative) && sapi.World.GetItem(new AssetLocation("game:rope")) is { } ropeItem)
            {
                var rStack = new ItemStack(ropeItem, ownShrouds);
                if (by == null || !by.InventoryManager.TryGiveItemstack(rStack, true)) sapi.World.SpawnItemEntity(rStack, at);
            }
            if (sapi.World.GetItem(new AssetLocation(c.Spec.Kind)) is not { } item || n < 1) return;
            for (; n > 0; n -= 64) { var stack = new ItemStack(item, Math.Min(64, n)); if (by == null || !by.InventoryManager.TryGiveItemstack(stack, true)) sapi.World.SpawnItemEntity(stack, at); }
        }
    }
}
