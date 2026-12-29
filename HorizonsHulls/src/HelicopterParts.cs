using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>Output routing and rotation sign for <see cref="BlockRevGear"/>.</summary>
    public enum RevGearMode
    {
        Reverse = 0,
        Straight = 1,
        TurnLeft = 2,
        TurnLeftRev = 3,
        TurnRight = 4,
        TurnRightRev = 5,
        TurnUp = 6,
        TurnUpRev = 7,
        TurnDown = 8,
        TurnDownRev = 9
    }

    /// <summary>
    /// Directional &amp; reversing helicopter gearbox. Right-click cycles output direction (Reverse CW&lt;-&gt;CCW, Straight,
    /// or 90-degree bevel turns with selectable spin sign); Shift + right-click cycles gear ratio (1:3..3:1).
    /// </summary>
    public sealed class BlockRevGear : BlockAlong, IGridParts
    {
        public static readonly double[] Ratios = { 1.0 / 3.0, 0.5, 1.0, 2.0, 3.0 };
        public static readonly string[] RatioLabels = { "1:3", "1:2", "1:1", "2:1", "3:1" };

        public static double RatioOf(int idx) => Ratios[GameMath.Clamp(idx, 0, Ratios.Length - 1)];
        public static string RatioLabel(int idx) => RatioLabels[GameMath.Clamp(idx, 0, RatioLabels.Length - 1)];
        public static bool IsReversed(RevGearMode mode) => mode is RevGearMode.Reverse or RevGearMode.TurnLeftRev or RevGearMode.TurnRightRev or RevGearMode.TurnUpRev or RevGearMode.TurnDownRev;

        public static BlockFacing OutputFace(BlockFacing side, RevGearMode mode)
        {
            if (mode is RevGearMode.Reverse or RevGearMode.Straight) return side;
            if (side.IsVertical)
            {
                return mode switch
                {
                    RevGearMode.TurnLeft or RevGearMode.TurnLeftRev => BlockFacing.WEST,
                    RevGearMode.TurnRight or RevGearMode.TurnRightRev => BlockFacing.EAST,
                    RevGearMode.TurnUp or RevGearMode.TurnUpRev => BlockFacing.NORTH,
                    _ => BlockFacing.SOUTH
                };
            }
            return mode switch
            {
                RevGearMode.TurnLeft or RevGearMode.TurnLeftRev => side.GetCCW(),
                RevGearMode.TurnRight or RevGearMode.TurnRightRev => side.GetCW(),
                RevGearMode.TurnUp or RevGearMode.TurnUpRev => BlockFacing.UP,
                _ => BlockFacing.DOWN
            };
        }

        public static BlockFacing[] ActivePorts(BlockFacing side, RevGearMode mode)
        {
            var outF = OutputFace(side, mode);
            var inF = side.Opposite;
            return outF == inF ? new[] { inF, side } : new[] { inF, outF };
        }

        public static string ModeName(RevGearMode mode) => Lang.Get("horizonshulls:revgear-mode-" + mode.ToString().ToLowerInvariant());

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (ShipYard.Rests(world.Api) || sel?.Position == null) return false;
            var atlas = world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas != null && atlas.TryFindAboard(sel.Position, out _, out _)) return true;
            // Allow placing shafts, clutches, hubs, etc. directly onto a placed revgear face when holding a block.
            if (by?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block != null) return false;
            if (!world.Claims.TryAccess(by, sel.Position, EnumBlockAccessFlags.Use)) return false;
            if (world.BlockAccessor.GetBlockEntity(sel.Position) is not BlockEntityRevGear be) return false;
            if (by is IServerPlayer sp)
            {
                bool shift = sp.Entity?.Controls?.ShiftKey == true;
                if (shift) be.CycleRatio(sp);
                else be.CycleMode(sp);
            }
            return true;
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var be = world.BlockAccessor.GetBlockEntity(pos) as BlockEntityRevGear;
            var mode = be?.Mode ?? RevGearMode.Reverse;
            int rIdx = be?.RatioIndex ?? 2;
            var outF = OutputFace(Side, mode);
            var hit = Hooked(world, pos, ActivePorts(Side, mode));
            return Lang.Get("horizonshulls:revgear-info", ModeName(mode), FaceText(Side.Opposite), FaceText(outF), RatioLabel(rIdx))
                + "\n" + (hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", FacesText(hit)) : Lang.Get("horizonshulls:shaft-none"));
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by) =>
            ShipYard.Rests(world.Api)
                ? Array.Empty<WorldInteraction>()
                : new[]
                {
                    new WorldInteraction { ActionLangCode = "horizonshulls:use-revgear-mode", MouseButton = EnumMouseButton.Right },
                    new WorldInteraction { ActionLangCode = "horizonshulls:use-revgear-ratio", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift" }
                };

        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var (rx, ry) = Turned(Side);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("revgear"), ry, "base", rx)?.Translate(x, y, z) };
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("revgear"), ry, "fast", rx), x, y, z, Moving.Centre, Moving.Dir(Side.Opposite), Moving.Angle(g, x, y, z, Side.Opposite));
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("revgear"), ry, "slow", rx), x, y, z, Moving.Centre, Moving.Dir(Side), Moving.Angle(g, x, y, z, Side));
        }
    }

    public sealed class BlockEntityRevGear : BlockEntity, IRotatable
    {
        static long clientVersion;
        /// <summary>Monotonic counter incremented whenever any client reversing-gearbox BlockEntity receives changed config.</summary>
        public static long ClientVersion => Interlocked.Read(ref clientVersion);

        public RevGearMode Mode { get; private set; } = RevGearMode.Reverse;
        public int RatioIndex { get; private set; } = 2; // 1:1

        /// <summary>Client-side live gearbox config: prefers the live berth BlockEntity so aboard mode/ratio edits refresh rotor spin immediately.</summary>
        public static byte[] LiveData(ICoreClientAPI capi, ISubGridBody body, int x, int y, int z)
            => LiveDataFrom(capi?.World, Live.Atlas, body, x, y, z);

        /// <summary>Reads the live berth BlockEntityRevGear config when available, falling back to cached sub-grid NBT bytes.</summary>
        public static byte[] LiveDataFrom(IWorldAccessor world, IAtlasPhysicsApi atlas, ISubGridBody body, int x, int y, int z)
        {
            if (world != null && atlas != null && body != null && atlas.LivePos(body.Id, x, y, z) is { } livePos &&
                world.BlockAccessor.GetBlockEntity(livePos) is BlockEntityRevGear be)
            {
                return WriteConfig(be.Mode, be.RatioIndex);
            }
            return body?.GetBlockEntityData(x, y, z);
        }

        public static void ReadConfig(byte[] data, out RevGearMode mode, out int ratioIndex)
        {
            mode = RevGearMode.Reverse;
            ratioIndex = 2;
            if (data == null || data.Length == 0) return;
            try
            {
                var tree = new TreeAttribute();
                tree.FromBytes(data);
                mode = (RevGearMode)GameMath.Mod(tree.GetInt("revMode", (int)RevGearMode.Reverse), 10);
                ratioIndex = GameMath.Clamp(tree.GetInt("revRatio", 2), 0, BlockRevGear.Ratios.Length - 1);
            }
            catch { }
        }

        public static byte[] WriteConfig(RevGearMode mode, int ratioIndex)
        {
            var tree = new TreeAttribute();
            tree.SetInt("revMode", (int)mode);
            tree.SetInt("revRatio", GameMath.Clamp(ratioIndex, 0, BlockRevGear.Ratios.Length - 1));
            return tree.ToBytes();
        }

        public byte[] ExportNbt()
        {
            var tree = new TreeAttribute();
            ToTreeAttributes(tree);
            return tree.ToBytes();
        }

        public void SetConfig(RevGearMode mode, int ratioIndex)
        {
            Mode = (RevGearMode)GameMath.Mod((int)mode, 10);
            RatioIndex = GameMath.Clamp(ratioIndex, 0, BlockRevGear.Ratios.Length - 1);
            MarkDirty(true);
        }

        public void CycleMode(IServerPlayer by)
        {
            SetConfig((RevGearMode)(((int)Mode + 1) % 10), RatioIndex);
            Announce(by);
        }

        public void CycleRatio(IServerPlayer by)
        {
            SetConfig(Mode, (RatioIndex + 1) % BlockRevGear.Ratios.Length);
            Announce(by);
        }

        void Announce(IServerPlayer by)
        {
            var side = (Block as BlockAlong)?.Side ?? BlockFacing.NORTH;
            var outF = BlockRevGear.OutputFace(side, Mode);
            Api?.World.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), Pos.X + .5, Pos.Y + .5, Pos.Z + .5, null, true, 18);
            by?.SendIngameError("horizonshulls-revgear", Lang.GetL(by.LanguageCode ?? "en", "horizonshulls:revgear-set", BlockRevGear.ModeName(Mode), BlockAlong.FaceText(outF), BlockRevGear.RatioLabel(RatioIndex)));
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetInt("revMode", (int)Mode);
            tree.SetInt("revRatio", RatioIndex);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            var prevMode = Mode;
            int prevRatio = RatioIndex;
            Mode = (RevGearMode)GameMath.Mod(tree.GetInt("revMode", (int)RevGearMode.Reverse), 10);
            RatioIndex = GameMath.Clamp(tree.GetInt("revRatio", 2), 0, BlockRevGear.Ratios.Length - 1);
            if ((Mode != prevMode || RatioIndex != prevRatio) && (worldForResolving?.Side == EnumAppSide.Client || Api is ICoreClientAPI))
                Interlocked.Increment(ref clientVersion);
        }

        public void OnTransformed(IWorldAccessor world, ITreeAttribute tree, int degrees, Dictionary<int, AssetLocation> blocks, Dictionary<int, AssetLocation> items, EnumAxis? flip)
        {
            int turns = GameMath.Mod(degrees / 90, 4);
            if (turns == 0) return;
            var side = (Block as BlockAlong)?.Side ?? BlockFacing.NORTH;
            if (!side.IsVertical) return; // Horizontal revgear bevels are relative to Side, which rotates with the block code.
            var mode = (RevGearMode)GameMath.Mod(tree.GetInt("revMode", (int)RevGearMode.Reverse), 10);
            if (mode is RevGearMode.Reverse or RevGearMode.Straight) return;
            bool rev = BlockRevGear.IsReversed(mode);
            var outF = BlockRevGear.OutputFace(side, mode);
            var swung = BlockAlong.Swung(outF, turns);
            RevGearMode mapped = swung.Index switch
            {
                0 => rev ? RevGearMode.TurnUpRev : RevGearMode.TurnUp,       // NORTH
                1 => rev ? RevGearMode.TurnRightRev : RevGearMode.TurnRight, // EAST
                2 => rev ? RevGearMode.TurnDownRev : RevGearMode.TurnDown,   // SOUTH
                _ => rev ? RevGearMode.TurnLeftRev : RevGearMode.TurnLeft    // WEST
            };
            tree.SetInt("revMode", (int)mapped);
        }
    }

    /// <summary>Base class for axis-aligned shaft couplings (ns / we / ud): heavy drive shaft and freewheel overrunning clutch.</summary>
    public class BlockAxisPart : BlockOnShaft, IGridParts
    {
        public string AxisCode => Variant["axis"] ?? "ns";
        public BlockFacing PrimaryFace => AxisCode == "ud" ? BlockFacing.UP : AxisCode == "ns" ? BlockFacing.SOUTH : BlockFacing.EAST;

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            string axis = sel.Face.Axis switch
            {
                EnumAxis.Y => "ud",
                EnumAxis.X => "we",
                _ => "ns"
            };
            if (world.GetBlock(CodeWithVariant("axis", axis)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) => new[] { OnPickBlock(world, pos) };
        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariant("axis", "ns")) ?? this);

        public override AssetLocation GetRotatedBlockCode(int angle)
        {
            int turns = GameMath.Mod(angle / 90, 4);
            if (AxisCode == "ud" || turns % 2 == 0) return Code;
            return CodeWithVariant("axis", AxisCode == "ns" ? "we" : "ns");
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var f = PrimaryFace;
            var hit = BlockAlong.Hooked(world, pos, new[] { f, f.Opposite });
            string key = FirstCodePart() == "clutch" ? "horizonshulls:clutch-info" : "horizonshulls:driveshaft-info";
            return Lang.Get(key, BlockAlong.FaceText(f), BlockAlong.FaceText(f.Opposite))
                + "\n" + (hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", BlockAlong.FacesText(hit)) : Lang.Get("horizonshulls:shaft-none"));
        }

        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            string own = Moving.Own(FirstCodePart());
            float rx = AxisCode == "ud" ? 90 : 0;
            float ry = AxisCode == "we" ? 90 : 0;
            var f = PrimaryFace;
            yield return new GridPart { Mesh = Moving.Shape(capi, this, own, ry, "base", rx)?.Translate(x, y, z) };
            yield return Moving.Turning(Moving.Shape(capi, this, own, ry, "turn", rx), x, y, z, Moving.Centre, Moving.Dir(f), Moving.Angle(g, x, y, z, f));
        }
    }

    /// <summary>Freewheel overrunning clutch enabling autorotation and twin-engine redundancy.</summary>
    public sealed class BlockClutch : BlockAxisPart { }

    /// <summary>Heavy iron-banded helicopter drive shaft for sync tunnels and slim tail booms.</summary>
    public sealed class BlockDriveShaft : BlockAxisPart { }

    /// <summary>Compact 90-degree end-of-boom tail rotor gearbox with built-in 2:1 step-up on lateral outputs.</summary>
    public sealed class BlockTailBox : BlockAlong, IGridParts
    {
        public const double StepUp = 2.0;

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            var f = sel.Face.IsHorizontal
                ? (by?.Entity?.Controls.ShiftKey == true ? sel.Face.Opposite : sel.Face)
                : BlockFacing.HorizontalFromAngle(by?.Entity?.Pos.Yaw ?? 0);
            if (world.GetBlock(CodeWithVariant("side", f.Code)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var ports = new[] { Side, Side.Opposite, Side.GetCW(), Side.GetCCW() };
            var hit = Hooked(world, pos, ports);
            return Lang.Get("horizonshulls:tailbox-info", FaceText(Side.Opposite), FaceText(Side.GetCW()), FaceText(Side.GetCCW()))
                + "\n" + (hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", FacesText(hit)) : Lang.Get("horizonshulls:shaft-none"));
        }

        bool IGridParts.ReplacesBlock => true;
        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var (_, ry) = Turned(Side);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("tailbox"), ry, "base")?.Translate(x, y, z) };
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("tailbox"), ry, "along"), x, y, z, Moving.Centre, Moving.Dir(Side), Moving.Angle(g, x, y, z, Side));
            var lat = Side.GetCW();
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own("tailbox"), ry, "side"), x, y, z, Moving.Centre, Moving.Dir(lat), Moving.Angle(g, x, y, z, lat));
        }
    }

    /// <summary>
    /// Collective + 2-axis cyclic swashplate helicopter rotor hub. Uses <see cref="HubEntity"/> for adze-carved blade fitting,
    /// balance, stress, and meshing, while adding client-side animated swashplate ring and TPP disc tilt from Body signals.
    /// </summary>
    public sealed class BlockSwashHub : BlockHub
    {
        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            var f = by?.Entity?.Controls.ShiftKey == true ? BlockFacing.DOWN : BlockFacing.UP;
            if (world.GetBlock(CodeWithVariant("side", f.Code)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }

        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariant("side", "up")) ?? this);

        protected override IEnumerable<GridPart> BuildHubParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var (rx, ry) = Turned(Side);
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("swashhub"), ry, "base", rx)?.Translate(x, y, z) };

            // Orient TPP pitch (a1) and roll (b1) tilt axes strictly in the ship's local Bow / Starboard frame (works for all 4 Bow headings).
            var bowFace = g.Body.Tags.TryGetValue(Ship.BowTag, out var bowCode) ? BlockFacing.FromCode(bowCode) ?? BlockFacing.EAST : BlockFacing.EAST;
            var bn = bowFace.Normali;
            var pitchAxis = new[] { (float)bn.Z, 0f, (float)-bn.X }; // -right: +a1 tilts +Y disc toward +bow
            var rollAxis = new[] { (float)bn.X, 0f, (float)bn.Z };   // +fwd:   +b1 tilts +Y disc toward +starboard
            float upDir = Side == BlockFacing.DOWN ? -1f : 1f;

            // Animated tilting/sliding swashplate ring driven by existing Body signals (0 extra network packets).
            var swashMesh = Moving.Shape(capi, this, Moving.Own("swashhub"), ry, "swash", rx)?.Translate(x, y, z);
            if (swashMesh != null)
            {
                float px = x + 0.5f, py = y + 0.5f, pz = z + 0.5f;
                yield return new GridPart
                {
                    Mesh = swashMesh,
                    Update = (p, body, dt) =>
                    {
                        float col = (float)GameMath.Clamp(body.GetSignal("heli_col"), -0.05, 0.42);
                        float a1 = (float)GameMath.Clamp(body.GetSignal("heli_a1"), -0.32, 0.32);
                        float b1 = (float)GameMath.Clamp(body.GetSignal("heli_b1"), -0.32, 0.32);
                        Mat4f.Identity(p.Matrix);
                        Mat4f.Translate(p.Matrix, p.Matrix, px, py + upDir * (col - 0.1f) * 0.40f, pz);
                        Mat4f.Rotate(p.Matrix, p.Matrix, a1 * upDir, pitchAxis);
                        Mat4f.Rotate(p.Matrix, p.Matrix, b1 * upDir, rollAxis);
                        Mat4f.Translate(p.Matrix, p.Matrix, -px, -py, -pz);
                    }
                };
            }

            // Spinning rotor mast + adze-carved blades tilted with TPP (a1, b1) and lifted visibly by coning (a0).
            int seen = -1;
            long looked = 0;
            var angleFn = Moving.Angle(g, x, y, z, Side);
            float cx = x + 0.5f, cy = y + 0.5f, cz = z + 0.5f;
            var spinAxis = Moving.Dir(Side);
            var axSpin = new[] { spinAxis.X, spinAxis.Y, spinAxis.Z };
            var turning = new GridPart
            {
                TwoSided = true,
                Update = (p, body, dt) =>
                {
                    float a0 = (float)GameMath.Clamp(body.GetSignal("heli_a0"), 0.0, 0.25);
                    float a1 = (float)GameMath.Clamp(body.GetSignal("heli_a1"), -0.32, 0.32);
                    float b1 = (float)GameMath.Clamp(body.GetSignal("heli_b1"), -0.32, 0.32);
                    Mat4f.Identity(p.Matrix);
                    Mat4f.Translate(p.Matrix, p.Matrix, cx, cy + upDir * a0 * 0.18f, cz);
                    Mat4f.Rotate(p.Matrix, p.Matrix, a1 * upDir, pitchAxis);
                    Mat4f.Rotate(p.Matrix, p.Matrix, b1 * upDir, rollAxis);
                    Mat4f.Rotate(p.Matrix, p.Matrix, (float)(angleFn(body) % (Math.PI * 2)), axSpin);
                    Mat4f.Translate(p.Matrix, p.Matrix, -cx, -cy, -cz);
                }
            };
            turning.Renew = () =>
            {
                if (seen >= 0 && capi.ElapsedMilliseconds < looked) return null;
                looked = capi.ElapsedMilliseconds + 250;
                var hub = Live.Atlas?.LivePos(g.Body.Id, x, y, z) is { } pos ? capi.World.BlockAccessor.GetBlockEntity(pos) as HubEntity : null;
                int now = hub?.Version ?? 0;
                if (now == seen) return null;
                seen = now;
                var mesh = Moving.Shape(capi, this, Moving.Own("swashhub"), ry, "turn", rx);
                if (mesh == null) return null;
                mesh = mesh.Clone();
                if (hub?.Mesh(capi) is { } blades) mesh.AddMeshData(blades);
                return mesh.Translate(x, y, z);
            };
            yield return turning;

            int ringed = -1;
            long asked = 0;
            var still = new GridPart { TwoSided = true };
            still.Renew = () =>
            {
                if (ringed >= 0 && capi.ElapsedMilliseconds < asked) return null;
                asked = capi.ElapsedMilliseconds + 250;
                var hub = Live.Atlas?.LivePos(g.Body.Id, x, y, z) is { } pos ? capi.World.BlockAccessor.GetBlockEntity(pos) as HubEntity : null;
                int now = hub?.Version ?? 0;
                if (now == ringed) return null;
                ringed = now;
                return (hub?.RingMesh(capi) ?? Skin.Empty(1)).Clone().Translate(x, y, z);
            };
            yield return still;
        }
    }

    /// <summary>Compact horizontal variable-pitch anti-torque tail rotor hub (uses <see cref="HubEntity"/>).</summary>
    public sealed class BlockTailHub : BlockHub
    {
        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            var f = sel.Face.IsHorizontal
                ? (by?.Entity?.Controls.ShiftKey == true ? sel.Face.Opposite : sel.Face)
                : BlockFacing.HorizontalFromAngle(by?.Entity?.Pos.Yaw ?? 0);
            if (world.GetBlock(CodeWithVariant("side", f.Code)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }
    }

    /// <summary>Forgiving iron-shod helicopter landing skid with smooth touchdown friction.</summary>
    public sealed class BlockSkid : Block
    {
        public string AxisCode => Variant["axis"] ?? "ns";

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            var look = BlockFacing.HorizontalFromAngle(by?.Entity?.Pos.Yaw ?? 0);
            string axis = look.Axis == EnumAxis.X ? "we" : "ns";
            if (world.GetBlock(CodeWithVariant("axis", axis)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) => new[] { OnPickBlock(world, pos) };
        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariant("axis", "ns")) ?? this);

        public override AssetLocation GetRotatedBlockCode(int angle)
        {
            int turns = GameMath.Mod(angle / 90, 4);
            return turns % 2 == 0 ? Code : CodeWithVariant("axis", AxisCode == "ns" ? "we" : "ns");
        }
    }

    /// <summary>Belly heavy-lift cargo sling hook mounted under helicopters or airships (standalone via Atlas Core IRope).</summary>
    public sealed class BlockSlingHook : Block
    {
        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (ShipYard.Rests(world.Api) || sel?.Position == null) return false;
            var atlas = world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas != null && atlas.TryFindAboard(sel.Position, out _, out _)) return true;
            if (by is IServerPlayer sp)
                sp.SendIngameError("horizonshulls-sling-ashore", Lang.GetL(sp.LanguageCode ?? "en", "horizonshulls:sling-ashore"));
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by) =>
            ShipYard.Rests(world.Api)
                ? Array.Empty<WorldInteraction>()
                : new[] { new WorldInteraction { ActionLangCode = "horizonshulls:use-slinghook", MouseButton = EnumMouseButton.Right } };
    }
}
