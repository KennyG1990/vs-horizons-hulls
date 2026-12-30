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
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace HorizonsHulls
{
    /// <summary>A part of a shaft that can lie or stand any way: it looks the way it was put on. Held with Shift it looks back at what it was put on.</summary>
    public class BlockAlong : BlockOnShaft
    {
        public BlockFacing Side => BlockFacing.FromCode(Variant["side"]) ?? BlockFacing.UP;
        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false; var f = by?.Entity?.Controls.ShiftKey == true ? sel.Face.Opposite : sel.Face;
            if (world.GetBlock(CodeWithVariant("side", f.Code)) is not { } b) { failure = "__ignore__"; return false; } world.BlockAccessor.SetBlock(b.Id, sel.Position, stack); return true;
        }
        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) => new[] { OnPickBlock(world, pos) };
        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariant("side", "north")) ?? this);
        /// <summary>The same after quarter turns clockwise, seen from above.</summary>
        internal static BlockFacing Swung(BlockFacing f, int turns) => f.IsVertical ? f : BlockFacing.HORIZONTALS[GameMath.Mod(f.Index + turns, 4)];
        public override AssetLocation GetRotatedBlockCode(int angle) => CodeWithVariant("side", Swung(Side, GameMath.Mod(angle / 90, 4)).Code);
        /// <summary>From looking north to looking this way, in degrees about x, y and z.</summary>
        internal static (float X, float Y) Turned(BlockFacing f) => f.Index switch { 1 => (0, 270), 2 => (0, 180), 3 => (0, 90), 4 => (90, 0), 5 => (270, 0), _ => (0, 0) };
        /// <summary>Which neighbouring sides carry a shaft that meets this block's ports.</summary>
        internal static List<BlockFacing> Hooked(IWorldAccessor world, BlockPos pos, IEnumerable<BlockFacing> ports)
        {
            var ba = world.BlockAccessor; var hit = new List<BlockFacing>();
            foreach (var f in ports) if (ba.GetBlock(pos.AddCopy(f)) is { Id: not 0 } b && Array.IndexOf(Shafts.Ends(b.Code?.ToString()), f.Opposite) >= 0) hit.Add(f);
            return hit;
        }
        internal static string FaceText(BlockFacing f) => Lang.Get("horizonshulls:facing-" + f.Code);
        internal static string FacesText(IEnumerable<BlockFacing> faces) => string.Join(", ", faces.Select(FaceText));
    }

    /// <summary>A gear box: the shaft on the side it looks to goes round three times slower than the one behind it, and three times as strong. A second one behind it makes nine.</summary>
    public sealed class BlockGearbox : BlockAlong, IGridParts
    {
        public const int Ratio = 3;
        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var hit = Hooked(world, pos, new[] { Side, Side.Opposite });
            return Lang.Get("horizonshulls:gearbox-info", FaceText(Side), FaceText(Side.Opposite))
                + "\n" + (hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", FacesText(hit)) : Lang.Get("horizonshulls:shaft-none"));
        }
        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var (rx, ry) = Turned(Side); yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("gearbox"), ry, "base", rx)?.Translate(x, y, z) };
            foreach (var (part, f) in new[] { ("slow", Side), ("fast", Side.Opposite) }) yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("gearbox"), ry, part, rx), x, y, z, Moving.Centre, Moving.Dir(f), Moving.Angle(g, x, y, z, f));
        }
    }

    /// <summary>Where shafts meet: whatever comes in from one side goes out on the other five.</summary>
    public sealed class BlockCrossGear : BlockOnShaft, IGridParts
    {
        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var hit = BlockAlong.Hooked(world, pos, BlockFacing.ALLFACES);
            return Lang.Get("horizonshulls:crossgear-info")
                + "\n" + (hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", BlockAlong.FacesText(hit)) : Lang.Get("horizonshulls:shaft-none"));
        }
        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("crossgear"), 0, "base")?.Translate(x, y, z) };
            foreach (var (part, f) in new[] { ("alongz", BlockFacing.SOUTH), ("alongx", BlockFacing.EAST), ("alongy", BlockFacing.UP) }) yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("crossgear"), 0, part), x, y, z, Moving.Centre, Moving.Dir(f), Moving.Angle(g, x, y, z, f));
        }
    }

    /// <summary>
    /// A nacelle, and the stub wing that carries it. A shaft runs through the wing into the nacelle, which passes it on up, down and ahead, three times slower. They look ahead, whichever side of the ship they are on.
    /// </summary>
    public sealed class BlockNacelle : BlockAlong, IGridParts
    {
        bool Wing => Code.Path.StartsWith("stubwing");
        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            // Put onto another one it looks the same way. Put onto the side of a ship it stands out from it, and looks as far as it can to where the player looks.
            var on = world.BlockAccessor.GetBlock(sel.Position.AddCopy(sel.Face.Opposite)) as BlockNacelle; var look = by?.Entity?.Pos.GetViewVector() ?? new Vec3f(0, 0, -1); double Along(BlockFacing f) => f.Normali.X * look.X + f.Normali.Z * look.Z;
            var f = on?.Side ?? BlockFacing.HORIZONTALS.Where(h => sel.Face.IsVertical || h.Axis != sel.Face.Axis).OrderByDescending(Along).First();
            if (world.GetBlock(CodeWithVariant("side", f.Code)) is not { } b) { failure = "__ignore__"; return false; } world.BlockAccessor.SetBlock(b.Id, sel.Position, stack); return true;
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var a = Side.GetCW();
            var ports = Wing ? new[] { a, a.Opposite } : new[] { a, a.Opposite, BlockFacing.UP, BlockFacing.DOWN, Side };
            var hit = Hooked(world, pos, ports);
            string head = Wing
                ? Lang.Get("horizonshulls:stubwing-info", FaceText(Side), FaceText(a), FaceText(a.Opposite))
                : Lang.Get("horizonshulls:nacelle-info", FaceText(Side), FaceText(a), FaceText(a.Opposite));
            return head + "\n" + (hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", FacesText(hit)) : Lang.Get("horizonshulls:shaft-none"));
        }

        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            string own = Moving.Own(Wing ? "stubwing" : "nacelle"); var (_, ry) = Turned(Side); yield return new GridPart { Mesh = Moving.Shape(capi, this, own, ry, "base")?.Translate(x, y, z) };
            foreach (var (part, f) in Wing ? new[] { ("along", Side.GetCW()) } : new[] { ("along", Side.GetCW()), ("up", BlockFacing.UP), ("down", BlockFacing.DOWN), ("ahead", Side) }) yield return Moving.Turning(Moving.Shape(capi, this, own, ry, part), x, y, z, Moving.Centre, Moving.Dir(f), Moving.Angle(g, x, y, z, f));
        }
    }

    /// <summary>
    /// A hub for blades of any shape. Whoever wants a rotor, a propeller or a mill of their own builds the blades onto it out of blocks, as they like them, and clicks it: it takes them up and from then on turns with them.
    /// </summary>
    public class BlockHub : BlockAlong, IGridParts
    {
        static HubEntity At(IWorldAccessor world, BlockPos pos) => world.BlockAccessor.GetBlockEntity(pos) as HubEntity;

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (ShipYard.Rests(world.Api)) return false;
            if (At(world, sel.Position) is not { } hub || !world.Claims.TryAccess(by, sel.Position, EnumBlockAccessFlags.BuildOrBreak)) return false;
            if (by is IServerPlayer sp)
            {
                var held = sp.InventoryManager.ActiveHotbarSlot; bool shift = sp.Entity.Controls.ShiftKey;
                if (hub.Pieces.Count == 0 && hub.Ring == 0) hub.Fit(sp); else if (shift && hub.Ring > 0) hub.Unring(sp); else if (shift) hub.TakeOff(sp); else if (hub.Ring == 0 && held?.Itemstack?.Collectible.Code.Path == "hoop") hub.Enclose(sp, held); else hub.Tighten(sp);
            }
            return true;
        }

        /// <summary>What it is for is said as long as there is nothing on it. After that it says what it has.</summary>
        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            if (At(world, pos) is not { } hub) return base.GetPlacedBlockInfo(world, pos, by);
            var text = new StringBuilder();
            if (hub.Pieces.Count > 0) { hub.GetBlockInfo(by, text); return text.ToString(); }
            var hit = Hooked(world, pos, new[] { Side, Side.Opposite });
            text.AppendLine(Lang.Get("horizonshulls:hub-dir", FaceText(Side), FaceText(Side.Opposite)));
            text.AppendLine(hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", FacesText(hit)) : Lang.Get("horizonshulls:hub-no-shaft", FaceText(Side.Opposite)));
            text.AppendLine(Lang.Get("horizonshulls:hub-empty"));
            return text.ToString();
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by) => ShipYard.Rests(world.Api) || At(world, sel.Position) is not { } hub ? Array.Empty<WorldInteraction>()
            : hub.Pieces.Count == 0 ? new[] { new WorldInteraction { ActionLangCode = "horizonshulls:hub-help-fit", MouseButton = EnumMouseButton.Right } }
            : new[] { new WorldInteraction { ActionLangCode = "horizonshulls:hub-help-tighten", MouseButton = EnumMouseButton.Right }, new WorldInteraction { ActionLangCode = hub.Ring > 0 ? "horizonshulls:hub-help-unring" : "horizonshulls:hub-help-off", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift" } }
                .Concat(hub.Ring > 0 || world.GetItem(new AssetLocation("horizonshulls:hoop")) is not { } hoop ? Array.Empty<WorldInteraction>() : new[] { new WorldInteraction { ActionLangCode = "horizonshulls:hub-help-ring", MouseButton = EnumMouseButton.Right, Itemstacks = new[] { new ItemStack(hoop, hub.Hoops) } } }).ToArray();

        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z) => BuildHubParts(capi, g, x, y, z);

        protected virtual IEnumerable<GridPart> BuildHubParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            // The blades come with the block entity, a moment after the block itself, and they can change at any time.
            var (rx, ry) = Turned(Side); int seen = -1; long looked = 0; var turning = Moving.Turning(null, x, y, z, Moving.Centre, Moving.Dir(Side), Moving.Angle(g, x, y, z, Side)); turning.TwoSided = true;
            turning.Renew = () =>
            {
                if (seen >= 0 && capi.ElapsedMilliseconds < looked) return null; looked = capi.ElapsedMilliseconds + 250; var hub = Live.Atlas?.LivePos(g.Body.Id, x, y, z) is { } pos ? At(capi.World, pos) : null; int now = hub?.Version ?? 0; if (now == seen) return null; seen = now;
                var mesh = Moving.Shape(capi, this, Moving.Own("hub"), ry, null, rx); if (mesh == null) return null; mesh = mesh.Clone(); if (hub?.Mesh(capi) is { } blades) mesh.AddMeshData(blades); return mesh.Translate(x, y, z);
            };
            yield return turning;
            // The ring round the blades stands still.
            int ringed = -1; long asked = 0; var still = new GridPart { TwoSided = true };
            still.Renew = () =>
            {
                if (ringed >= 0 && capi.ElapsedMilliseconds < asked) return null; asked = capi.ElapsedMilliseconds + 250; var hub = Live.Atlas?.LivePos(g.Body.Id, x, y, z) is { } pos ? At(capi.World, pos) : null; int now = hub?.Version ?? 0; if (now == ringed) return null; ringed = now; return (hub?.RingMesh(capi) ?? Skin.Empty(1)).Clone().Translate(x, y, z);
            };
            yield return still;
        }
    }

    public sealed class HubEntity : BlockEntity, IWeighs, IRotatable
    {
        /// <summary>How far a blade may reach from the hub, how wide it may be to each side of its middle and how deep, in blocks.</summary>
        public const int Longest = 12, Wide = 2, Deep = 1;
        const double Own = 25;                    // kilograms of iron and wood
        /// <summary>A pull to one side that goes round. With more than this the bolts work loose, in newtons. With three times as much a blade is gone at once.</summary>
        public const double Bolts = 3000;

        public sealed class Piece { public int Arm; public Vec3i At; public string Code; public byte[] Data; public int[] Boxes; public double Kg, Strength; }
        public List<Piece> Pieces { get; private set; } = new();
        /// <summary>Counts up whenever the blades change.</summary>
        public int Version { get; private set; }
        /// <summary>How loose the bolts are, from 0 to 1.</summary>
        public double Loose { get; private set; }
        public double Kg => Own + Pieces.Sum(p => p.Kg) + (Ring > 0 ? RingHoops * HoopKg : 0);
        public BlockFacing Side => (Block as BlockAlong)?.Side ?? BlockFacing.UP;

        // ------------------------------------------------------------ the ring

        /// <summary>What one piece of the ring weighs, bent ash and cloth, two blocks of it.</summary>
        public const double HoopKg = 4;
        /// <summary>How wide the ring round the blades is, from its middle to its inside, in blocks. Nothing: there is none. And of how many pieces it is made.</summary>
        public double Ring { get; private set; } public int RingHoops { get; private set; }
        const double Gap = .12, Thick = .3;
        /// <summary>How many pieces a ring round these blades takes.</summary>
        public int Hoops => Shape is { Radius: > 0 } s ? (int)Math.Ceiling(GameMath.TWOPI * (s.Radius + Gap) / 2) : 0;
        /// <summary>How far whatever stands or turns there reaches.</summary>
        public double Reach => Math.Max(Shape?.Radius ?? 0, Ring > 0 ? Ring + Thick : 0);
        /// <summary>The ring stands close round the tips, and so it helps. When the blades have become shorter, it is only in the way.</summary>
        bool Close(IEnumerable<BladeShape> blades) => Ring > 0 && blades.Any() && blades.Max(b => b.Tip) > Ring - Gap - .3;

        public bool Enclose(IServerPlayer by, ItemSlot from)
        {
            int need = Hoops; if (need == 0) { Tell(by, "hub-none"); return false; } double wide = Shape.Radius + Gap; bool free = by?.WorldData.CurrentGameMode == EnumGameMode.Creative; if (from != null && !free && from.StackSize < need) { Tell(by, "hub-hoops", need, from.StackSize); return false; }
            var n = Side.Normali; if (Atlas is { } atlas && atlas.RoomToTurn(Pos, new Vec3d(.5, .5, .5), new Vec3d(n.X, n.Y, n.Z), wide + Thick) < wide + Thick - .3) { Tell(by, "hub-ring-room"); return false; }
            if (from != null && !free) { from.TakeOut(need); from.MarkDirty(); } Ring = wide; RingHoops = need; Changed(); Sound("effect/latch"); return true;
        }

        public bool Unring(IServerPlayer by)
        {
            if (Ring == 0) return false; var back = new ItemStack(Api.World.GetItem(new AssetLocation("horizonshulls:hoop")), RingHoops); (Ring, RingHoops) = (0, 0); if (by == null || by.WorldData.CurrentGameMode != EnumGameMode.Creative) if (by == null || !by.InventoryManager.TryGiveItemstack(back)) Api.World.SpawnItemEntity(back, by?.Entity.Pos.XYZ ?? Pos.ToVec3d().Add(.5, .5, .5)); Changed(); Sound("effect/latch"); return true;
        }

        /// <summary>It struck something, and that is the end of it. Says where its splinters fly, seen from the hub.</summary>
        public List<Piece> Splinter()
        {
            var arms = Arms(Side); var bits = Enumerable.Range(0, 6).Select(i => { double a = i * Math.PI / 3, c = Math.Cos(a) * Ring, s = Math.Sin(a) * Ring; return new Piece { Code = "horizonshulls:plywood-oak", At = new Vec3i((int)Math.Round(arms[0].X * c + arms[1].X * s), (int)Math.Round(arms[0].Y * c + arms[1].Y * s), (int)Math.Round(arms[0].Z * c + arms[1].Z * s)) }; }).ToList(); (Ring, RingHoops) = (0, 0); Changed(); Sound("block/planks"); return bits;
        }

        RotorShape shape, behind; int shaped = -1; MeshData mesh; int meshed = -1;
        /// <summary>What the blades do in the air. Worked out once for each set of blades.</summary>
        public RotorShape Shape { get { if (shaped != Version) { shaped = Version; shape = Work(Side); behind = null; } return shape; } }
        /// <summary>The same blades seen from behind the hub: what they do when they are turned in their roots so far that they push the other way.</summary>
        public RotorShape Behind { get { _ = Shape; return behind ??= Work(Side.Opposite); } }

        /// <summary>The four ways a blade can stand out, each a quarter turn further, thumb of the right hand towards the push.</summary>
        public static Vec3i[] Arms(BlockFacing push)
        {
            var a = push.Normali; var first = push.IsVertical ? new Vec3i(1, 0, 0) : new Vec3i(0, 1, 0); var all = new Vec3i[4]; all[0] = first; for (int i = 1; i < 4; i++) { var b = all[i - 1]; all[i] = new Vec3i(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); } return all;
        }

        RotorShape Work(BlockFacing to)
        {
            var push = to.Normali; var arms = Arms(Side); var blades = new List<BladeShape>();
            foreach (var g in Pieces.GroupBy(p => p.Arm).OrderBy(g => g.Key))
            {
                var made = new List<BladeShape.Piece>(); foreach (var p in g)
                {
                    var boxes = new int[p.Boxes.Length / 6][]; double v = 0; for (int i = 0; i < boxes.Length; i++) { boxes[i] = p.Boxes[(i * 6)..(i * 6 + 6)]; var b = boxes[i]; v += (b[3] - b[0]) * (b[4] - b[1]) * (b[5] - b[2]) / 4096.0; }
                    var block = Api?.World.GetBlock(new AssetLocation(p.Code)); made.Add(new(p.At.X, p.At.Y, p.At.Z, boxes, p.Kg / Math.Max(1e-6, v), p.Strength > 0 ? p.Strength : block is BlockMicroBlock || block == null ? 60e6 : Matter.Strength(block)));
                }
                var a = arms[g.Key]; blades.Add(BladeShape.Measure(made, (push.X, push.Y, push.Z), (a.X, a.Y, a.Z), g.Key));
            }
            return new RotorShape(blades, Close(blades));
        }

        void Tell(IServerPlayer p, string key, params object[] args) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, args));
        IAtlasPhysicsApi Atlas => Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
        void Sound(string name) { var at = Atlas is { } atlas && atlas.TryFindAboard(Pos, out var body, out var c) ? body.LocalToWorld(new Vec3d(c.X + .5, c.Y + .5, c.Z + .5)) : Pos.ToVec3d().Add(.5, .5, .5); Api.World.PlaySoundAt(new AssetLocation("game:sounds/" + name), at.X, at.Y, at.Z, null, true, 24); }
        void Changed() { Version++; MarkDirty(true); }

        // ------------------------------------------------------------ on and off

        /// <summary>Takes up the blades that are built onto it.</summary>
        public bool Fit(IServerPlayer by)
        {
            var ba = Api.World.BlockAccessor; var arms = Arms(Side); var push = Side.Normali; var found = new List<(int Arm, Vec3i At, BlockPos Pos)>(); bool Solid(BlockPos p, out Block b) { b = ba.GetBlock(p); return b.Id != 0 && b.GetCollisionBoxes(ba, p) is { Length: > 0 }; }
            for (int k = 0; k < 4; k++)
            {
                var a = arms[k]; var t = arms[(k + 1) % 4]; var seen = new HashSet<(int, int, int)>(); var todo = new Queue<(int R, int T, int A)>(); todo.Enqueue((1, 0, 0));
                while (todo.TryDequeue(out var c))
                {
                    if (!seen.Add(c)) continue; var at = new Vec3i(a.X * c.R + t.X * c.T + push.X * c.A, a.Y * c.R + t.Y * c.T + push.Y * c.A, a.Z * c.R + t.Z * c.T + push.Z * c.A); var pos = Pos.AddCopy(at.X, at.Y, at.Z); if (!Solid(pos, out var b) || Atlas?.IsLandscape(b) == true) continue;
                    // Out-of-plane neighbors belonging to drivetrain or ship hardware (including vanilla woodenaxle / angledgears) are fuselage structure, never blade wood.
                    if (c.A != 0 && (b is BlockOnShaft || b is BlockShipPart || b is BlockSkid || b is BlockSlingHook || Shafts.Ends(b.Code?.ToString()).Length > 0)) continue;
                    // Next to the hub a blade is one block wide, or it would run into the ones beside it.
                    if (c.R < 1 || c.R > Longest) { Tell(by, "hub-long", Longest); return false; }
                    if (Math.Abs(c.T) > Math.Min(Wide, c.R - 1) || Math.Abs(c.A) > Deep) { Tell(by, "hub-touches", b.GetPlacedBlockName(Api.World, pos)); return false; }
                    if (b is BlockHub || ba.GetBlockEntity(pos) is not (null or BlockEntityMicroBlock)) { Tell(by, "hub-touches", b.GetPlacedBlockName(Api.World, pos)); return false; }
                    found.Add((k, at, pos)); foreach (var (dr, dt, da) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) }) if (!(c.R + dr == 0 && c.T + dt == 0 && c.A + da == 0)) todo.Enqueue((c.R + dr, c.T + dt, c.A + da));
                }
            }
            if (found.Count == 0) { Tell(by, "hub-none"); return false; }
            Pieces = found.Select(f =>
            {
                var b = ba.GetBlock(f.Pos); var boxes = b.GetCollisionBoxes(ba, f.Pos); var be = ba.GetBlockEntity(f.Pos); byte[] data = null; if (be != null) { var tree = new TreeAttribute(); be.ToTreeAttributes(tree); data = tree.ToBytes(); }
                static int Cell(float v) => Math.Clamp((int)Math.Round(v * 16), 0, 16);
                return new Piece { Arm = f.Arm, At = f.At, Code = b.Code.ToString(), Data = data, Boxes = boxes.SelectMany(q => new[] { Cell(q.X1), Cell(q.Y1), Cell(q.Z1), Cell(q.X2), Cell(q.Y2), Cell(q.Z2) }).ToArray(), Kg = Weights.Of(be) ?? Weights.Of(b, boxes), Strength = Weights.Strength(be) ?? Matter.Strength(b) };
            }).ToList();
            foreach (var f in found) ba.SetBlock(0, f.Pos); Loose = 0; Changed(); Sound("effect/latch"); return true;
        }

        /// <summary>Puts the blades back where they were built, as blocks.</summary>
        public bool TakeOff(IServerPlayer by, bool force = false)
        {
            var ba = Api.World.BlockAccessor; if (!force) foreach (var p in Pieces) { var pos = Pos.AddCopy(p.At.X, p.At.Y, p.At.Z); if (ba.GetBlock(pos) is { Replaceable: < 6000 } b) { Tell(by, "hub-room", b.GetPlacedBlockName(Api.World, pos)); return false; } }
            foreach (var p in Pieces)
            {
                var pos = Pos.AddCopy(p.At.X, p.At.Y, p.At.Z); if (ba.GetBlock(pos).Replaceable < 6000 || Api.World.GetBlock(new AssetLocation(p.Code)) is not { } b) continue; ba.SetBlock(b.Id, pos); if (p.Data == null || ba.GetBlockEntity(pos) is not { } be) continue;
                var tree = new TreeAttribute(); tree.FromBytes(p.Data); tree.SetInt("posx", pos.X); tree.SetInt("posy", pos.InternalY); tree.SetInt("posz", pos.Z); be.FromTreeAttributes(tree, Api.World); be.MarkDirty(true);
            }
            Pieces = new(); Loose = 0; Changed(); Sound("effect/latch"); return true;
        }

        public void Tighten(IServerPlayer by) { Loose = 0; MarkDirty(); Sound("effect/latch"); }

        // ------------------------------------------------------------ what turning does to it

        /// <summary>The most turns a minute at which the bolts hold. Nothing: they always do.</summary>
        public double ShakesApartAt => Shape is { Off: > .01 } s ? Math.Sqrt(Bolts / s.Off) * 60 / GameMath.TWOPI : 0;

        /// <summary>One moment of turning. Says which blade leaves, or nothing when all stay.</summary>
        /// <param name="w">Radians a second.</param>
        public int? Strain(double w, double push, double dt)
        {
            if (Shape is not { Radius: > 0 } s) return null; double pulls = s.Off * w * w, was = Loose; if (pulls > Bolts) Loose = Math.Min(1, Loose + (pulls / Bolts - 1) * dt / 8);
            foreach (var b in s.Blades) if (b.Load(push / s.Blades.Count, w) >= 1) return b.Arm;
            if (Loose >= 1 || pulls > 3 * Bolts) return s.Blades.OrderByDescending(b => b.Moment).First().Arm;
            if ((int)(was * 10) != (int)(Loose * 10)) { MarkDirty(); Sound("block/creak/woodcreak_long1"); } return null;
        }

        /// <summary>A blade struck something this far from the hub: what reaches further is gone.</summary>
        public List<Piece> Cut(int arm, double room)
        {
            var a = Arms(Side)[arm]; bool Gone(Piece p) => p.Arm == arm && p.At.X * a.X + p.At.Y * a.Y + p.At.Z * a.Z + .5 > room; var gone = Pieces.Where(Gone).ToList(); if (gone.Count == 0) return gone; Pieces = Pieces.Where(p => !Gone(p)).ToList(); Changed(); Sound("block/planks"); return gone;
        }

        /// <summary>A blade comes off. What it was made of goes to whoever asked.</summary>
        public List<Piece> Lose(int arm) { var gone = Pieces.Where(p => p.Arm == arm).ToList(); Pieces = Pieces.Where(p => p.Arm != arm).ToList(); Changed(); Sound("block/planks"); return gone; }

        // ------------------------------------------------------------ looks, words, keeping

        readonly object drawing = new();
        /// <summary>The blades as they are drawn. Asked for by the game's own drawing of the land and by ours, each on its own thread: whoever comes second waits.</summary>
        internal MeshData Mesh(ICoreClientAPI capi)
        {
            lock (drawing) { if (meshed != Version) { int now = Version; mesh = Drawn(capi); meshed = now; } return mesh; }
        }
        MeshData Drawn(ICoreClientAPI capi)
        {
            MeshData mesh = null;
            foreach (var p in Pieces)
            {
                var block = capi.World.GetBlock(new AssetLocation(p.Code)); MeshData m = null; if (block == null) continue;
                if (p.Data != null) { var tree = new TreeAttribute(); tree.FromBytes(p.Data); m = BlockEntityMicroBlock.CreateMesh(capi, new List<uint>(BlockEntityMicroBlock.GetVoxelCuboids(tree)), BlockEntityMicroBlock.MaterialIdsFromAttributes(tree, capi.World), null, Pos); } else m = capi.TesselatorManager.GetDefaultBlockMesh(block);
                if (m == null) continue; m = m.Clone().Translate(p.At.X, p.At.Y, p.At.Z); if (mesh == null) mesh = m; else mesh.AddMeshData(m);
            }
            return mesh;
        }

        MeshData ringMesh; int ringMeshed = -1;
        /// <summary>The ring with its four stays, about the block of the hub. The stays run behind the blades.</summary>
        internal MeshData RingMesh(ICoreClientAPI capi)
        {
            lock (drawing) { if (ringMeshed != Version) { int now = Version; ringMesh = Hooped(capi); ringMeshed = now; } return ringMesh; }
        }
        public override void Initialize(ICoreAPI api) { base.Initialize(api); if (api is ICoreClientAPI capi) Staves(capi); }
        /// <summary>Drawn once, when the first hub appears: only then is it sure to happen on the game's own thread.</summary>
        (MeshData Stave, MeshData Stay) Staves(ICoreClientAPI capi) => ObjectCacheUtil.GetOrCreate(capi, "horizonshulls-ring", () => (Moving.Shape(capi, Block, Moving.Own("ring"), 0, "stave"), Moving.Shape(capi, Block, Moving.Own("ring"), 0, "stay")));
        MeshData Hooped(ICoreClientAPI capi)
        {
            MeshData ringMesh = null; if (Ring <= 0) return null; var (rx, ry) = BlockAlong.Turned(Side); int n = Math.Max(12, (int)Math.Ceiling(GameMath.TWOPI * Ring)); float wide = (float)(2 * Ring * Math.Tan(Math.PI / n)); const float d = GameMath.DEG2RAD; var middle = new Vec3f(.5f, .5f, .5f);
            // One stave a block wide, its inside at the middle of the block, set side by side round the hub as it looks north, and turned with it.
            var (stave, stay) = Staves(capi); if (stave == null || stay == null) return null;
            void Add(MeshData m) { if (ringMesh == null) ringMesh = m; else ringMesh.AddMeshData(m); }
            for (int i = 0; i < n; i++) Add(stave.Clone().Scale(middle, wide * 1.01f, 1, 1).Translate(0, (float)Ring, 0).Rotate(middle, 0, 0, i * GameMath.TWOPI / n));
            for (int i = 0; i < 4; i++) Add(stay.Clone().Scale(new Vec3f(.5f, .5f, .5f), 1, (float)Ring, 1).Rotate(middle, 0, 0, (i + .5f) * GameMath.PIHALF));
            return ringMesh.Rotate(middle, rx * d, ry * d, 0);
        }

        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator) { if (Api is ICoreClientAPI capi) { if (Mesh(capi) is { } m) mesher.AddMeshData(m); if (RingMesh(capi) is { } r) mesher.AddMeshData(r); } return false; }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            string L(string key, params object[] a) => Lang.Get("horizonshulls:" + key, a); if (Pieces.Count == 0) { dsc.AppendLine(L("hub-empty")); return; }
            var s = Shape; dsc.AppendLine(L("hub-blades", s.Blades.Count, (s.Radius * 2).ToString("0.0"), Kg.ToString("0")));
            foreach (var b in s.Blades) { var mid = b.Slices.OrderBy(q => Math.Abs(q.R - b.Tip * .7)).FirstOrDefault(); if (mid.Fore == null) continue; var use = mid.Fore.Pitch >= 0 ? mid.Fore : mid.Back; dsc.AppendLine(L("hub-blade", b.Arm + 1, b.Kg.ToString("0.0"), use.Chord.ToString("0.00"), (use.Thick * 100).ToString("0"), (use.Curve * 100).ToString("0"), (use.Pitch * GameMath.RAD2DEG + 1e-9).ToString("0"))); }
            if (s.Blades.Select(b => b.Slices.Count == 0 ? 0 : Math.Sign(b.Slices.Average(q => q.Fore.Pitch) + .02)).Distinct().Count() > 1) dsc.AppendLine(L("hub-opposed"));
            if (Ring > 0) dsc.AppendLine(L(s.Ringed ? "hub-ring" : "hub-ring-wide", (Ring * 2).ToString("0.0"), (RingHoops * HoopKg).ToString("0")));
            double most = ShakesApartAt; dsc.AppendLine(most > 0 && most < 2000 ? L("hub-off", s.Off.ToString("0.0"), most.ToString("0")) : L("hub-even")); if (Loose > .05) dsc.AppendLine(L("hub-loose", (Loose * 100).ToString("0")));
        }

        public override void OnBlockBroken(IPlayer by = null) { if (Api?.Side == EnumAppSide.Server) { if (Ring > 0) Unring(null); if (Pieces.Count > 0) TakeOff(null, true); } base.OnBlockBroken(by); }

        public override void ToTreeAttributes(ITreeAttribute t)
        {
            base.ToTreeAttributes(t); t.SetInt("blades", Pieces.Count); t.SetInt("version", Version); t.SetDouble("loose", Loose); t.SetDouble("ring", Ring); t.SetInt("hoops", RingHoops);
            for (int i = 0; i < Pieces.Count; i++) { var p = Pieces[i]; var q = new TreeAttribute(); q.SetInt("arm", p.Arm); q["at"] = new IntArrayAttribute(new[] { p.At.X, p.At.Y, p.At.Z }); q.SetString("code", p.Code); if (p.Data != null) q.SetBytes("data", p.Data); q["boxes"] = new IntArrayAttribute(p.Boxes); q.SetDouble("kg", p.Kg); q.SetDouble("strength", p.Strength); t["blade" + i] = q; }
        }

        public override void FromTreeAttributes(ITreeAttribute t, IWorldAccessor world)
        {
            base.FromTreeAttributes(t, world); int was = Version; Version = t.GetInt("version"); Loose = t.GetDouble("loose"); Ring = t.GetDouble("ring"); RingHoops = t.GetInt("hoops"); if (Version == was && Pieces.Count == t.GetInt("blades")) return; if (Version == was) shaped = meshed = -1;
            var all = new List<Piece>(); for (int i = 0; i < t.GetInt("blades"); i++) if (t["blade" + i] is ITreeAttribute q && (q["at"] as IntArrayAttribute)?.value is { Length: 3 } a) all.Add(new Piece { Arm = q.GetInt("arm"), At = new Vec3i(a[0], a[1], a[2]), Code = q.GetString("code"), Data = q.GetBytes("data"), Boxes = (q["boxes"] as IntArrayAttribute)?.value ?? Array.Empty<int>(), Kg = q.GetDouble("kg"), Strength = q.GetDouble("strength") });
            Pieces = all; if (Api is ICoreClientAPI) MarkDirty(true);
        }

        /// <summary>The ship was set down on another heading: the blades turn along, block by block.</summary>
        public void OnTransformed(IWorldAccessor world, ITreeAttribute t, int degrees, Dictionary<int, AssetLocation> blocks, Dictionary<int, AssetLocation> items, EnumAxis? flip)
        {
            int turns = GameMath.Mod(degrees / 90, 4); if (turns == 0) return; var now = Side; var was = BlockAlong.Swung(now, -turns); var from = Arms(was); var to = Arms(now); Vec3i Swing(int x, int y, int z) { for (int k = 0; k < turns; k++) (x, z) = (-z, x); return new Vec3i(x, y, z); }
            for (int i = 0; i < t.GetInt("blades"); i++)
            {
                if (t["blade" + i] is not ITreeAttribute q || (q["at"] as IntArrayAttribute)?.value is not { Length: 3 } a) continue; var at = Swing(a[0], a[1], a[2]); q["at"] = new IntArrayAttribute(new[] { at.X, at.Y, at.Z }); var arm = from[GameMath.Mod(q.GetInt("arm"), 4)]; arm = Swing(arm.X, arm.Y, arm.Z); q.SetInt("arm", Math.Max(0, Array.FindIndex(to, v => v.Equals(arm))));
                var b = (q["boxes"] as IntArrayAttribute)?.value ?? Array.Empty<int>(); for (int k = 0; k < turns; k++) for (int j = 0; j + 5 < b.Length; j += 6) (b[j], b[j + 2], b[j + 3], b[j + 5]) = (16 - b[j + 5], b[j], 16 - b[j + 2], b[j + 3]); q["boxes"] = new IntArrayAttribute(b);
                var code = new AssetLocation(q.GetString("code")); var block = world.GetBlock(code); if (block == null) continue; q.SetString("code", (Shafts.Turned(code, turns) ?? block.GetRotatedBlockCode(turns * 90) ?? code).ToString()); if (q.GetBytes("data") is not { } data || block.EntityClass == null || world.ClassRegistry.CreateBlockEntity(block.EntityClass) is not IRotatable be) continue;
                var tree = new TreeAttribute(); tree.FromBytes(data); be.OnTransformed(world, tree, degrees, blocks, items, flip); q.SetBytes("data", tree.ToBytes());
            }
            t.SetInt("version", t.GetInt("version") + 1);
        }
    }
}
