using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent.Mechanics;

namespace HorizonsHulls
{
    /// <summary>Everything aboard that turns, swings or slides.</summary>
    static class Moving
    {
        public static MeshData Shape(ICoreClientAPI capi, Block block, string path, float ry = 0, string only = null, float rx = 0, float rz = 0)
        {
            var s = Vintagestory.API.Common.Shape.TryGet(capi, path);
            if (s == null) return null;
            capi.Tesselator.TesselateShape(block, s, out var mesh, new Vec3f(rx, ry, rz), null, only == null ? null : new[] { only + "/*" });
            return mesh;
        }
        public static string Own(string name) => "horizonshulls:shapes/block/" + name + ".json";
        public static float Facing(Block b) => b.Variant["side"] switch { "east" => 270, "south" => 180, "west" => 90, _ => 0 };
        public static BlockFacing Side(Block b) => BlockFacing.FromCode(b.Variant["side"]) ?? BlockFacing.NORTH;

        /// <summary>A part of a block at x, y, z that turns about a line through a point of the block.</summary>
        public static GridPart Turning(MeshData mesh, int x, int y, int z, Vec3f through, Vec3f axis, System.Func<ISubGridBody, double> angle)
        {
            float px = x + through.X, py = y + through.Y, pz = z + through.Z; var a = new[] { axis.X, axis.Y, axis.Z };
            return new GridPart
            {
                Mesh = mesh?.Translate(x, y, z),
                Update = (p, body, dt) =>
                {
                    Mat4f.Identity(p.Matrix);
                    Mat4f.Translate(p.Matrix, p.Matrix, px, py, pz);
                    Mat4f.Rotate(p.Matrix, p.Matrix, (float)(angle(body) % (Math.PI * 2)), a);
                    Mat4f.Translate(p.Matrix, p.Matrix, -px, -py, -pz);
                }
            };
        }
        public static readonly Vec3f Centre = new(.5f, .5f, .5f), Up = new(0, 1, 0);
        public static Vec3f Dir(BlockFacing f) => new(f.Normali.X, f.Normali.Y, f.Normali.Z);

        // The same blocks, belt links, and revgear configs give the same shafts, so work them out once per snapshot.
        static (IGridView For, long BlocksVer, long BeltVer, long RevVer, long RevBeVer, Shafts Found) last;
        public static Shafts Drive(IGridView g)
        {
            long bv = g.Body?.BlocksVersion ?? 0;
            long pv = BlockEntityPulley.ClientVersion;
            long rv = (long)Math.Round(g.Body?.GetSignal("revgear_ver") ?? 0);
            long rbe = BlockEntityRevGear.ClientVersion;
            if (ReferenceEquals(last.For, g) && last.BlocksVer == bv && last.BeltVer == pv && last.RevVer == rv && last.RevBeVer == rbe) return last.Found;
            IEnumerable<BlockPos> Belts(int x, int y, int z)
            {
                var links = BlockEntityPulley.LiveLinks(Live.Capi, g.Body, x, y, z);
                for (int i = 0; i < links.Count; i++) yield return new BlockPos(x + links[i].X, y + links[i].Y, z + links[i].Z, 0);
            }
            byte[] LiveData(int x, int y, int z) => BlockEntityRevGear.LiveData(Live.Capi, g.Body, x, y, z);
            var found = Shafts.Find(g.Body.GetBlockPositions(), g.Body.GetBlockCode, Belts, LiveData);
            last = (g, bv, pv, rv, rbe, found);
            return found;
        }
        public static System.Func<ISubGridBody, double> Angle(IGridView g, int x, int y, int z, BlockFacing about)
        {
            long seenBv = g.Body?.BlocksVersion ?? 0, seenPv = BlockEntityPulley.ClientVersion, seenRv = (long)Math.Round(g.Body?.GetSignal("revgear_ver") ?? 0), seenRbe = BlockEntityRevGear.ClientVersion;
            var on = Drive(g).At(x, y, z, about, out double spin); string key = on?.Key; var game = new Live(g.Body, x, y, z, about);
            return b =>
            {
                if (game.Turns(out double angle)) return angle;
                long bv = b.BlocksVersion, pv = BlockEntityPulley.ClientVersion, rv = (long)Math.Round(b.GetSignal("revgear_ver")), rbe = BlockEntityRevGear.ClientVersion;
                if (bv != seenBv || pv != seenPv || rv != seenRv || rbe != seenRbe)
                {
                    seenBv = bv; seenPv = pv; seenRv = rv; seenRbe = rbe;
                    key = Drive(g).At(x, y, z, about, out spin)?.Key;
                }
                return key == null ? 0 : spin * b.GetSignal(key);
            };
        }
    }

    /// <summary>An axle or a gear aboard that belongs to the game's own machinery, because a windmill turns it and not the ship's engine: then it stands as the game says.</summary>
    sealed class Live
    {
        readonly ISubGridBody body; readonly int x, y, z; readonly BlockFacing about; BEBehaviorMPBase part; long looked;
        public Live(ISubGridBody body, int x, int y, int z, BlockFacing about) => (this.body, this.x, this.y, this.z, this.about) = (body, x, y, z, about);
        public static ICoreClientAPI Capi; public static IAtlasPhysicsApi Atlas;
        public BEBehaviorMPBase Part
        {
            get
            {
                if (Capi == null || Atlas == null || body == null) return null; long now = Capi.ElapsedMilliseconds;
                if (now > looked) { looked = now + 500; part = Atlas.LivePos(body.Id, x, y, z) is { } pos ? Capi.World.BlockAccessor.GetBlockEntity(pos)?.GetBehavior<BEBehaviorMPBase>() : null; }
                return part;
            }
        }
        /// <summary>How far it has turned about the way it looks. Gears that join two shafts keep a sign for each of the two.</summary>
        public bool Turns(out double angle)
        {
            angle = 0; if (Part is not { Network: not null, AxisSign: { } s } p) return false; var n = about.Normali;
            for (int i = 0; i + 2 < s.Length; i += 3) { int sign = s[i] * n.X + s[i + 1] * n.Y + s[i + 2] * n.Z; if (sign != 0) { angle = sign * p.AngleRad; break; } }
            return true;
        }
    }

    /// <summary>The game's windmill on a ship, with as many sails as are on it.</summary>
    sealed class SailsLook : IGridParts
    {
        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var block = g.GetBlock(x, y, z); var side = Moving.Side(block); var live = new Live(g.Body, x, y, z, side); float ry = block.Shape.rotateY; string sailed = block.Attributes["sailedShapes"]["wildcardPath"].AsString(); int most = block.Attributes["sailedShapes"]["maxLength"].AsInt();
            for (int n = 0; n <= most; n++)
            {
                int sails = n; var part = Moving.Turning(Moving.Shape(capi, block, n == 0 ? "game:shapes/" + block.Shape.Base.Path + ".json" : "game:shapes/" + sailed.Replace("{length}", n.ToString()) + ".json", ry), x, y, z, Moving.Centre, Moving.Dir(side), _ => live.Turns(out double a) ? a : 0);
                var turn = part.Update; part.Update = (p, body, dt) => { p.Hidden = ((live.Part as BEBehaviorWindmillRotor)?.SailLength ?? 0) != sails; if (!p.Hidden) turn(p, body, dt); };
                yield return part;
            }
        }
    }

    /// <summary>The game's own wooden axles, turning.</summary>
    sealed class AxleLook : IGridParts
    {
        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var block = g.GetBlock(x, y, z); string way = block.Variant["rotation"];
            var along = way == "ud" ? BlockFacing.UP : way == "ns" ? BlockFacing.SOUTH : BlockFacing.EAST;
            var mesh = Moving.Shape(capi, block, "game:shapes/block/wood/mechanics/axle.json", way == "ns" ? 90 : 0, null, 0, way == "ud" ? 90 : 0);
            yield return Moving.Turning(mesh, x, y, z, Moving.Centre, Moving.Dir(along), Moving.Angle(g, x, y, z, along));
            if (way != "ud" && g.GetBlock(x, y - 1, z).SideSolid[BlockFacing.UP.Index])
                yield return new GridPart { Mesh = Moving.Shape(capi, block, "game:shapes/block/wood/mechanics/axle-stand-west.json", way == "ns" ? 90 : 0)?.Translate(x, y, z) };
        }
    }

    /// <summary>The game's own angled gears: a peg wheel on one shaft, a cage wheel on the other.</summary>
    sealed class GearLook : IGridParts
    {
        public bool ReplacesBlock => true;
        static readonly Dictionary<string, Vec3f> peg = new() { ["north"] = new(0, 0, 0), ["east"] = new(0, 270, 0), ["south"] = new(0, 180, 0), ["west"] = new(0, 90, 0), ["up"] = new(90, 0, 0), ["down"] = new(270, 0, 0) };
        static readonly Dictionary<string, Vec3f> cage = new() { ["east"] = new(0, 0, 0), ["north"] = new(0, 90, 0), ["west"] = new(0, 180, 0), ["south"] = new(0, 270, 0), ["up"] = new(0, 0, 90), ["down"] = new(0, 0, 270) };
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var block = g.GetBlock(x, y, z); var ends = Shafts.Ends(block.Code.ToString());
            bool straight = ends.Length == 2 && ends[0] == ends[1].Opposite;
            for (int i = 0; i < ends.Length; i++)
            {
                bool pegs = i == ends.Length - 1; var r = (pegs ? peg : cage)[ends[i].Code];
                var mesh = Moving.Shape(capi, block, "game:shapes/block/wood/mechanics/angledgearbox-" + (pegs ? "peg" : "cage") + ".json", r.Y, null, r.X, r.Z);
                yield return Moving.Turning(mesh, x, y, z, Moving.Centre, Moving.Dir(ends[i]), Moving.Angle(g, x, y, z, ends[i]));
                if (straight) yield break;
            }
        }
    }

    /// <summary>Lets the game's own axles and gears be placed against a block of ours, by the game's own rules.</summary>
    public abstract class BlockOnShaft : Block, IMechanicalPowerBlock
    {
        public MechanicalNetwork GetNetwork(IWorldAccessor world, BlockPos pos) => null;
        public bool HasMechPowerConnectorAt(IWorldAccessor world, BlockPos pos, BlockFacing face, BlockMPBase forBlock) => Array.IndexOf(Shafts.Ends(Code.ToString()), face) >= 0;
        public void DidConnectAt(IWorldAccessor world, BlockPos pos, BlockFacing face) { }
    }

    public class BlockPropeller : BlockOnShaft, IGridParts
    {
        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var side = Moving.Side(this); Moving.Drive(g).At(x, y, z, side, out double hand);
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own(hand < 0 ? "propeller-left" : "propeller"), Moving.Facing(this)), x, y, z, Moving.Centre, Moving.Dir(side), Moving.Angle(g, x, y, z, side));
        }
    }

    public class BlockEngine : BlockOnShaft, IGridParts
    {
        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            float ry = Moving.Facing(this); var aft = Moving.Side(this).Opposite; var angle = Moving.Angle(g, x, y, z, aft);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("engine"), ry, "base")?.Translate(x, y, z) };
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("engine"), ry, "turn"), x, y, z, Moving.Centre, Moving.Dir(aft), angle);
            // The crank pin goes round, the piston only up and down, and the rod between them leans.
            const float R = 4 / 16f, L = 9 / 16f;
            var axis = Moving.Dir(aft); var port = new Vec3f(-axis.Z, 0, axis.X);      // where the pin goes first
            GridPart Slide(string name, bool rod) => new()
            {
                Mesh = Moving.Shape(capi, this, Moving.Own("engine"), ry, name)?.Translate(x, y, z),
                Update = (p, body, dt) =>
                {
                    double t = angle(body); float side = R * (float)Math.Sin(t), up = R * (float)Math.Cos(t), high = up + (float)Math.Sqrt(L * L - side * side);
                    Mat4f.Identity(p.Matrix);
                    if (!rod) { Mat4f.Translate(p.Matrix, p.Matrix, 0, high - (R + L), 0); return; }
                    float px = x + .5f, py = y + .5f, pz = z + .5f;
                    Mat4f.Translate(p.Matrix, p.Matrix, px + port.X * side, py + up, pz + port.Z * side);
                    Mat4f.Rotate(p.Matrix, p.Matrix, -(float)Math.Asin(side / L), new[] { axis.X, axis.Y, axis.Z });
                    Mat4f.Translate(p.Matrix, p.Matrix, -px, -(py + R), -pz);
                }
            };
            yield return Slide("rod", true);
            yield return Slide("piston", false);
        }
    }

    public class BlockRudder : Block, IGridParts
    {
        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            float ry = Moving.Facing(this); var ahead = Moving.Dir(Moving.Side(this));
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("rudder"), ry, "base")?.Translate(x, y, z) };
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("rudder"), ry, "turn"), x, y, z, new Vec3f(.5f + ahead.X * .42f, .5f, .5f + ahead.Z * .42f), Moving.Up, b => -b.GetSignal("rudder"));
        }
    }

    public class BlockBurner : Block, IGridParts
    {
        public override void OnBlockPlaced(IWorldAccessor world, BlockPos blockPos, ItemStack byItemStack = null)
        {
            base.OnBlockPlaced(world, blockPos, byItemStack);
            if (world?.Side == EnumAppSide.Client) BlockMouth.MarkNearbyDirty(world.BlockAccessor, blockPos.UpCopy());
        }

        public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
        {
            base.OnBlockRemoved(world, pos);
            if (world?.Side == EnumAppSide.Client) BlockMouth.MarkNearbyDirty(world.BlockAccessor, pos.UpCopy());
        }

        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            float t = x * 1.7f + z;
            yield return new GridPart
            {
                Mesh = Moving.Shape(capi, this, Moving.Own("flame"))?.Translate(x, y, z), Glow = 255, Light = new Vec3f(), LightAt = new Vec3d(x + .5, y + 1.6, z + .5),
                Update = (p, body, dt) =>
                {
                    float f = (float)body.GetSignal("flame"); t += dt;
                    p.Hidden = f < .02f;
                    float flicker = 1 + .12f * GameMath.Sin(t * 31) + .08f * GameMath.Sin(t * 47 + 1), high = (.25f + .95f * f) * flicker, wide = (.6f + .5f * f) * (2 - flicker);
                    Mat4f.Identity(p.Matrix);
                    Mat4f.Translate(p.Matrix, p.Matrix, x + .5f, y + .64f, z + .5f);
                    Mat4f.RotateY(p.Matrix, p.Matrix, (int)(t * 14) * 1.1f);
                    Mat4f.Scale(p.Matrix, p.Matrix, new[] { wide, high, wide });
                    Mat4f.Translate(p.Matrix, p.Matrix, -(x + .5f), -(y + .64f), -(z + .5f));
                    float glow = f < .02f ? 0 : (.35f + .65f * f) * flicker * 14 / 255f * 16; p.Light.Set(glow, glow * .62f, glow * .25f);
                }
            };
        }
    }

    public class BlockSail : BlockShipPart, IGridParts
    {
        public bool ReplacesBlock => true;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("sail-" + Variant["state"]), Moving.Facing(this)), x, y, z, Moving.Centre, Moving.Up, b => b.GetSignal("brace"));
        }
    }

    public class BlockRigging : Block { }

    public class BlockPlanking : Block, IGridMeshed
    {
        public const string ModeAttr = "hullMode";
        static readonly string[] ModeKeys = { "curved", "vee", "flat" };
        internal static Skin.Cell Kind(Block b) => b == null || b.Id == 0 ? Skin.Cell.Open : b is BlockPlanking ? Skin.Cell.Same : b.SideSolid.All && b.SideOpaque.All ? Skin.Cell.Wall : Skin.Cell.Open;

        TextureAtlasPosition tex;
        SkillItem[] modes;
        static readonly Dictionary<string, long> reshapeCooldown = new();

        public HullProfile Profile => HullShape.ProfileOf(this);
        public int ProfileMode => Profile switch { HullProfile.Vee => 1, HullProfile.Flat => 2, _ => 0 };

        public Block VariantForMode(IWorldAccessor world, int mode)
        {
            string family = FirstCodePart(0);
            string suffix = Variant.TryGetValue("wood", out var w) ? w : Variant.TryGetValue("metal", out var m) ? m : LastCodePart();
            string path = mode == 1 ? $"{family}-vee-{suffix}" : mode == 2 ? $"{family}-flat-{suffix}" : $"{family}-{suffix}";
            return world.GetBlock(new AssetLocation(Code.Domain, path)) ?? this;
        }

        public override string GetPlacedBlockName(IWorldAccessor world, BlockPos pos)
        {
            if (ProfileMode == 0) return base.GetPlacedBlockName(world, pos);
            var baseBlk = VariantForMode(world, 0);
            if (ReferenceEquals(baseBlk, this)) return base.GetPlacedBlockName(world, pos);
            return $"{baseBlk.GetPlacedBlockName(world, pos)} ({Lang.Get("horizonshulls:hull-mode-short-" + ModeKeys[ProfileMode])})";
        }

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api);
            if (api is not ICoreClientAPI capi) return;
            modes = ObjectCacheUtil.GetOrCreate(api, "horizonshulls-hull-modes", () => ModeKeys.Select((k, i) =>
                new SkillItem { Code = new AssetLocation("horizonshulls:hull-" + k), Name = Lang.Get("horizonshulls:hull-mode-" + k) }.WithIcon(capi, (cr, x, y, wide, high, rgba) =>
                {
                    // Cross-section of the hull bottom: flat walkable deck on top, selected bottom shape underneath.
                    cr.SetSourceRGBA(rgba[0], rgba[1], rgba[2], rgba[3]);
                    cr.LineWidth = wide * .08;
                    double l = x + wide * .12, r = x + wide * .88, t = y + high * .24, b = y + high * .82, mid = x + wide * .5;
                    cr.MoveTo(l, t); cr.LineTo(r, t);
                    if (i == 0)
                    {
                        // Curved hull: rounded turn of the bilge sweeping smoothly into the keel.
                        cr.LineTo(r, t + high * .12);
                        cr.CurveTo(r, b - high * .02, mid + wide * .14, b, mid, b);
                        cr.CurveTo(mid - wide * .14, b, l, b - high * .02, l, t + high * .12);
                    }
                    else if (i == 1)
                    {
                        // Straight V-hull: crisp inverted-roof chine straight down to the keel.
                        cr.LineTo(r, t + high * .10);
                        cr.LineTo(mid, b);
                        cr.LineTo(l, t + high * .10);
                    }
                    else
                    {
                        // Flat barge: broad flat bottom with subtle bevelled corners.
                        cr.LineTo(r, b - high * .10);
                        cr.LineTo(r - wide * .10, b);
                        cr.LineTo(l + wide * .10, b);
                        cr.LineTo(l, b - high * .10);
                    }
                    cr.ClosePath();
                    cr.Stroke();
                })).ToArray());
        }

        public override void OnUnloaded(ICoreAPI api)
        {
            base.OnUnloaded(api);
            if (modes != null && api?.ObjectCache != null && api.ObjectCache.TryGetValue("horizonshulls-hull-modes", out var cached) && ReferenceEquals(cached, modes))
            {
                api.ObjectCache.Remove("horizonshulls-hull-modes");
                foreach (var m in modes) m?.Dispose();
            }
            modes = null;
            reshapeCooldown.Clear();
        }

        public override SkillItem[] GetToolModes(ItemSlot slot, IClientPlayer forPlayer, BlockSelection sel) => ShipYard.Rests(api) ? null : modes;
        public override int GetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel) => slot?.Itemstack?.Attributes?.GetInt(ModeAttr, 0) ?? 0;
        public override void SetToolMode(ItemSlot slot, IPlayer by, BlockSelection sel, int to) => slot?.Itemstack?.Attributes.SetInt(ModeAttr, GameMath.Clamp(to, 0, 2));

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            int mode = stack?.Attributes?.GetInt(ModeAttr, 0) ?? 0;
            var placed = VariantForMode(world, mode);
            world.BlockAccessor.SetBlock(placed.Id, sel.Position, stack);
            return true;
        }

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float dropQuantityMultiplier = 1f) =>
            new[] { new ItemStack(VariantForMode(world, 0)) };

        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos)
        {
            var stack = new ItemStack(VariantForMode(world, 0));
            if (ProfileMode != 0) stack.Attributes.SetInt(ModeAttr, ProfileMode);
            return stack;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (ShipYard.Rests(world.Api) || by?.Entity?.Controls.CtrlKey != true || sel?.Position == null) return false;
            var held = by.InventoryManager?.ActiveHotbarSlot?.Itemstack;
            int targetMode = held?.Block is BlockPlanking
                ? (held.Attributes?.GetInt(ModeAttr, 0) ?? 0)
                : (ProfileMode + 1) % 3;
            if (world.Side == EnumAppSide.Server)
            {
                string uid = by.PlayerUID ?? "";
                long now = world.ElapsedMilliseconds;
                if (reshapeCooldown.TryGetValue(uid, out long last) && now >= last && now - last < 500) return true;
                if (reshapeCooldown.Count > 128) reshapeCooldown.Clear();
                var found = CollectConnected(world.BlockAccessor, sel.Position, 4096, 48);
                if (found.Count == 0) return false;
                if (by != null && found.Any(c => !world.Claims.TryAccess(by, c.Pos, EnumBlockAccessFlags.BuildOrBreak))) return false;
                reshapeCooldown[uid] = now;
                bool changed = false;
                foreach (var (p, blk) in found)
                {
                    var next = blk.VariantForMode(world, targetMode);
                    if (next.Id != blk.Id) { world.BlockAccessor.ExchangeBlock(next.Id, p); changed = true; }
                }
                if (changed) world.PlaySoundAt(new AssetLocation("game:sounds/block/planks"), sel.Position.X + .5, sel.Position.Y + .5, sel.Position.Z + .5, null, true, 16);
                if (by is IServerPlayer sp && sp.ConnectionState == EnumClientState.Playing)
                {
                    string lang = sp.LanguageCode ?? "en";
                    string modeText = Lang.GetL(lang, "horizonshulls:hull-mode-" + ModeKeys[targetMode]);
                    sp.SendMessage(GlobalConstants.InfoLogChatGroup, Lang.GetL(lang, changed ? "horizonshulls:hull-reshaped" : "horizonshulls:hull-already", modeText), EnumChatType.Notification);
                }
            }
            return true;
        }

        public override void OnBlockPlaced(IWorldAccessor world, BlockPos blockPos, ItemStack byItemStack = null)
        {
            base.OnBlockPlaced(world, blockPos, byItemStack);
            if (world.Side == EnumAppSide.Client) HullSkins.MarkChanged(blockPos);
        }

        public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
        {
            base.OnBlockRemoved(world, pos);
            if (world.Side == EnumAppSide.Client) HullSkins.MarkChanged(pos);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot) => ShipYard.Rests(api) ? base.GetHeldInteractionHelp(inSlot) : new[]
        {
            new WorldInteraction { ActionLangCode = "horizonshulls:hull-help-mode", HotKeyCode = "toolmodeselect", MouseButton = EnumMouseButton.None },
            new WorldInteraction { ActionLangCode = "horizonshulls:hull-help-reshape", HotKeyCode = "ctrl", MouseButton = EnumMouseButton.Right }
        }.Append(base.GetHeldInteractionHelp(inSlot));

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by) => ShipYard.Rests(world.Api) ? Array.Empty<WorldInteraction>() : new[]
        {
            new WorldInteraction { ActionLangCode = "horizonshulls:hull-help-reshape", HotKeyCode = "ctrl", MouseButton = EnumMouseButton.Right }
        };

        internal static List<(BlockPos Pos, BlockPlanking Block)> CollectConnected(IBlockAccessor ba, BlockPos seed, int cap, int maxRadius)
        {
            var outList = new List<(BlockPos, BlockPlanking)>();
            if (ba == null || seed == null) return outList;
            var seen = new HashSet<BlockPos>();
            var q = new Queue<BlockPos>();
            void TrySeed(BlockPos p)
            {
                if (!seen.Add(p)) return;
                if (ba.GetBlock(p, BlockLayersAccess.Solid) is BlockPlanking) q.Enqueue(p);
            }
            TrySeed(seed.Copy());
            // When called after removal, seed is air — start from all edge- and face-adjacent hull neighbors (matching BFS traversal).
            if (q.Count == 0)
                foreach (var d in Balloons.Beside) TrySeed(seed.AddCopy(d.X, d.Y, d.Z));
            var probe = new BlockPos(0);
            while (q.Count > 0 && outList.Count < cap)
            {
                var p = q.Dequeue();
                if (ba.GetBlock(p, BlockLayersAccess.Solid) is not BlockPlanking bp) continue;
                outList.Add((p, bp));
                foreach (var d in Balloons.Beside)
                {
                    int nx = p.X + d.X, ny = p.Y + d.Y, nz = p.Z + d.Z;
                    if (Math.Abs(nx - seed.X) > maxRadius || Math.Abs(ny - seed.Y) > maxRadius || Math.Abs(nz - seed.Z) > maxRadius) continue;
                    probe.Set(nx, ny, nz); probe.dimension = seed.dimension;
                    if (seen.Contains(probe)) continue;
                    if (ba.GetBlock(probe, BlockLayersAccess.Solid) is not BlockPlanking) continue;
                    var np = new BlockPos(nx, ny, nz, seed.dimension);
                    if (seen.Add(np)) q.Enqueue(np);
                }
            }
            return outList;
        }

        TextureAtlasPosition Tex => tex ??= Cloth.Texture(api as ICoreClientAPI, this, "all");

        public void OnGridMesh(IGridView g, int x, int y, int z, ref MeshData mesh)
        {
            Skin.Cell Around(int a, int b, int c) => Kind(g.GetBlock(x + a, y + b, z + c));
            HullShape shape = null;
            if (g.Body is SubGridBody sb) { sb.TryGetMap(out var curMap); shape = curMap?.Hull; }
            mesh = shape != null && shape.UseHullMesh(x, z)
                ? Skin.MeshHull(Around, Tex, shape, x, y, z, false)
                : Skin.Mesh(Around, Tex, true, false, false);
        }

        public override void OnJsonTesselation(ref MeshData mesh, ref int[] light, BlockPos pos, Block[] near, int at)
        {
            Skin.Cell Around(int a, int b, int c) => Kind(near[at + (b * 34 + c) * 34 + a]);
            var shape = HullSkins.Lookup(pos);
            mesh = shape != null && shape.UseHullMesh(pos.X, pos.Z)
                ? Skin.MeshHull(Around, Tex, shape, pos.X, pos.Y, pos.Z, true)
                : Skin.Mesh(Around, Tex, true, false, true);
        }
    }

    /// <summary>
    /// Client-side main-thread manager for unlaunched hull bottom shapes (mirroring <see cref="Balloons"/>):
    /// <see cref="BlockPlanking.OnJsonTesselation"/> runs on chunk tesselator worker threads and only reads a
    /// thread-safe <see cref="ConcurrentDictionary{TKey,TValue}"/>; all <see cref="IBlockAccessor"/> scans,
    /// server-replicated <c>ExchangeBlock</c> updates, <c>LayUp</c> placements, and cross-chunk loads are
    /// resolved safely on the client main thread and trigger targeted chunk redraws.
    /// </summary>
    public sealed class HullSkins : ModSystem
    {
        sealed class Tracked
        {
            public List<(BlockPos Pos, int Id)> Cells;
            public HashSet<(int X, int Y, int Z, int Dim)> Keys;
            public ulong Hash;
            public HullShape Shape;
        }

        static readonly ConcurrentDictionary<(int X, int Y, int Z, int Dim), HullShape> cache = new();
        static readonly ConcurrentQueue<BlockPos> pending = new();
        static readonly ConcurrentDictionary<(int X, int Y, int Z, int Dim), byte> pendingSet = new();
        static readonly ConcurrentQueue<BlockPos> changed = new();

        readonly List<Tracked> hulls = new();
        ICoreClientAPI capi;
        long listener;
        int ticks;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            if (ShipYard.Rests(api)) return;
            capi = api;
            api.Event.BlockChanged += OnBlockChanged;
            api.Event.LeaveWorld += ClearAll;
            listener = api.Event.RegisterGameTickListener(_ => Tick(), 100);
        }

        static (int, int, int, int) KeyOf(BlockPos p) => (p.X, p.Y, p.Z, p.dimension);

        /// <summary>Thread-safe lookup called from chunk tesselator worker threads. Never touches BlockAccessor.</summary>
        public static HullShape Lookup(BlockPos pos)
        {
            if (pos == null || pos.dimension != 0) return null;
            var key = KeyOf(pos);
            if (cache.TryGetValue(key, out var shape)) return shape;
            if (pendingSet.TryAdd(key, 0)) pending.Enqueue(pos.Copy());
            return null;
        }

        /// <summary>Notifies the main-thread tracker that planking at or adjacent to <paramref name="pos"/> changed.</summary>
        public static void MarkChanged(BlockPos pos)
        {
            if (pos != null && pos.dimension == 0) changed.Enqueue(pos.Copy());
        }

        void OnBlockChanged(BlockPos pos, Block oldBlock)
        {
            if (pos == null || pos.dimension != 0 || capi?.World?.BlockAccessor == null) return;
            var cur = capi.World.BlockAccessor.GetBlock(pos, BlockLayersAccess.Solid);
            if (oldBlock is BlockPlanking || cur is BlockPlanking) changed.Enqueue(pos.Copy());
        }

        void Tick()
        {
            var ba = capi?.World?.BlockAccessor;
            if (ba == null) return;

            var seeds = new List<BlockPos>();
            while (changed.TryDequeue(out var cp)) seeds.Add(cp);
            while (pending.TryDequeue(out var pp)) { pendingSet.TryRemove(KeyOf(pp), out _); seeds.Add(pp); }

            var dirtyChunks = new Dictionary<(int, int, int, int), BlockPos>();
            void MarkDirty(BlockPos p) => dirtyChunks.TryAdd((p.X >> 5, p.Y >> 5, p.Z >> 5, p.dimension), p);

            // Periodically verify tracked hulls against server-replicated ExchangeBlock / LayUp updates and newly loaded neighboring chunks.
            if (++ticks % 5 == 0 && hulls.Count > 0)
            {
                var probe = new BlockPos(0);
                for (int i = hulls.Count - 1; i >= 0; i--)
                {
                    var h = hulls[i];
                    bool stale = false;
                    foreach (var (p, id) in h.Cells)
                    {
                        var blk = ba.GetBlock(p, BlockLayersAccess.Solid);
                        if (blk == null || blk.Id != id) { stale = true; break; }
                        // Check if a newly loaded neighbor chunk added adjacent planking across a chunk boundary.
                        if ((p.X & 31) is 0 or 31 || (p.Z & 31) is 0 or 31 || (p.Y & 31) is 0 or 31)
                        {
                            foreach (var d in Balloons.Beside)
                            {
                                var nk = (p.X + d.X, p.Y + d.Y, p.Z + d.Z, p.dimension);
                                if (h.Keys.Contains(nk)) continue;
                                probe.Set(nk.Item1, nk.Item2, nk.Item3); probe.dimension = nk.Item4;
                                if (ba.GetBlock(probe, BlockLayersAccess.Solid) is BlockPlanking) { stale = true; break; }
                            }
                            if (stale) break;
                        }
                    }
                    if (stale)
                    {
                        seeds.Add(h.Cells[0].Pos.Copy());
                        foreach (var (p, _) in h.Cells) { cache.TryRemove(KeyOf(p), out _); MarkDirty(p); }
                        hulls.RemoveAt(i);
                    }
                }
            }

            if (seeds.Count == 0 && dirtyChunks.Count == 0) return;

            var visited = new HashSet<(int, int, int, int)>();

            foreach (var seed in seeds)
            {
                var sk = KeyOf(seed);
                if (visited.Contains(sk)) continue;

                // Remove any existing tracked hull containing this seed (or its immediate neighbors if broken).
                for (int i = hulls.Count - 1; i >= 0; i--)
                {
                    var old = hulls[i];
                    bool hit = old.Keys.Contains(sk);
                    if (!hit)
                    {
                        foreach (var d in Balloons.Beside)
                            if (old.Keys.Contains((seed.X + d.X, seed.Y + d.Y, seed.Z + d.Z, seed.dimension))) { hit = true; break; }
                    }
                    if (!hit) continue;
                    foreach (var (p, _) in old.Cells) { cache.TryRemove(KeyOf(p), out _); MarkDirty(p); }
                    hulls.RemoveAt(i);
                }

                // A removal may have split one hull into multiple disconnected parts: seed each surviving neighbor.
                var subSeeds = new List<BlockPos>();
                if (ba.GetBlock(seed, BlockLayersAccess.Solid) is BlockPlanking) subSeeds.Add(seed);
                else
                {
                    cache.TryRemove(sk, out _);
                    foreach (var d in Balloons.Beside)
                    {
                        var np = seed.AddCopy(d.X, d.Y, d.Z);
                        if (ba.GetBlock(np, BlockLayersAccess.Solid) is BlockPlanking) subSeeds.Add(np);
                    }
                }

                foreach (var sub in subSeeds)
                {
                    if (visited.Contains(KeyOf(sub))) continue;
                    var found = BlockPlanking.CollectConnected(ba, sub, 4096, 48);
                    if (found.Count == 0) continue;

                    var cellList = new List<(BlockPos Pos, int Id)>(found.Count);
                    var keySet = new HashSet<(int, int, int, int)>(found.Count);
                    var shapeInput = found.Count >= 4 ? new List<(int X, int Y, int Z, HullProfile Profile)>(found.Count) : null;
                    foreach (var (p, blk) in found)
                    {
                        var k = KeyOf(p);
                        visited.Add(k);
                        keySet.Add(k);
                        cellList.Add((p, blk.Id));
                        shapeInput?.Add((p.X, p.Y, p.Z, blk.Profile));
                    }

                    HullShape shape = shapeInput != null ? HullShape.Build(shapeInput) : null;
                    ulong newHash = shape?.FootprintHash ?? 0UL;
                    bool anyChanged = false;
                    foreach (var (p, _) in cellList)
                    {
                        var k = KeyOf(p);
                        bool hadPrev = cache.TryGetValue(k, out var prev);
                        ulong prevHash = prev?.FootprintHash ?? 0UL;
                        if (!hadPrev || (prev == null) != (shape == null) || prevHash != newHash) anyChanged = true;
                        cache[k] = shape;
                    }
                    hulls.Add(new Tracked { Cells = cellList, Keys = keySet, Hash = newHash, Shape = shape });
                    if (anyChanged) foreach (var (p, _) in cellList) MarkDirty(p);
                }
            }

            if (cache.Count > 32768) { cache.Clear(); hulls.Clear(); }
            foreach (var p in dirtyChunks.Values) ba.MarkBlockDirty(p);
        }

        void ClearAll()
        {
            cache.Clear();
            pendingSet.Clear();
            while (pending.TryDequeue(out _)) { }
            while (changed.TryDequeue(out _)) { }
            hulls.Clear();
        }

        public override void Dispose()
        {
            if (capi != null)
            {
                capi.Event.BlockChanged -= OnBlockChanged;
                capi.Event.LeaveWorld -= ClearAll;
                if (listener != 0) capi.Event.UnregisterGameTickListener(listener);
            }
            ClearAll();
            base.Dispose();
        }
    }

    public class BlockBalloonCloth : Block, IGridMeshed, IGridParts
    {
        TextureAtlasPosition tex;
        TextureAtlasPosition Tex => tex ??= Cloth.Texture(api as ICoreClientAPI, this, "all");
        /// <summary>Cloth that does not close a bag yet hangs there as plain blocks. As soon as it can hold hot air, the whole bag is drawn as one (see Balloons).</summary>
        public override void OnJsonTesselation(ref MeshData mesh, ref int[] light, BlockPos pos, Block[] near, int at)
        {
            if (Balloons.Seen(pos)) { mesh = Skin.Empty(1); return; }
            mesh = Skin.Mesh((a, b, c) => near[at + (b * 34 + c) * 34 + a] is BlockBalloonCloth ? Skin.Cell.Same : Skin.Cell.Open, Tex, false, true);
        }

        /// <summary>Aboard, one block of each bag draws the whole bag, and the others nothing.</summary>
        public void OnGridMesh(IGridView g, int x, int y, int z, ref MeshData mesh) => mesh = null;
        public bool ReplacesBlock => true;
        public bool WholeBody => true;
        /// <summary>O(1) lookup of the single representative cloth block per bag for a body snapshot so thousands of cloth cells do not re-scan every bag.</summary>
        sealed class BagFirsts { public long Version; public Dictionary<(int, int, int), IGasBag> First; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ISubGridBody, BagFirsts> bagIndex = new();
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            if (g.Body is SubGridBody sb && !sb.TryGetMap(out _)) return Array.Empty<GridPart>();
            var entry = bagIndex.GetOrCreateValue(g.Body);
            long ver = g.Body.BlocksVersion;
            if (entry.First == null || entry.Version != ver)
            {
                var map = new Dictionary<(int, int, int), IGasBag>();
                foreach (var bag in g.Body.Bags)
                {
                    (int, int, int)? min = null;
                    foreach (var c in bag.Space)
                    {
                        if (g.GetBlock(c.X, c.Y, c.Z) is not BlockBalloonCloth) continue;
                        if (min == null || c.CompareTo(min.Value) < 0) min = c;
                    }
                    if (min != null) map[min.Value] = bag;
                }
                entry.First = map;
                entry.Version = ver;
            }
            return entry.First.TryGetValue((x, y, z), out var ownBag)
                ? Bag.Make(capi, g, ownBag, Cloth.Texture(capi, this, "rope"), b => (b as BlockBalloonCloth)?.Tex)
                : Array.Empty<GridPart>();
        }
    }

    static class Cloth
    {
        /// <summary>Where a block's texture lies in the atlas. The game hands "all" out to the six sides while loading and then forgets the name.</summary>
        public static TextureAtlasPosition Texture(ICoreClientAPI capi, Block b, string name) =>
            capi.BlockTextureAtlas.Positions[(b.Textures.TryGetValue(name == "all" ? "north" : name, out var t) && t.Baked != null ? t : b.Textures[name]).Baked.TextureSubId];
    }
}
