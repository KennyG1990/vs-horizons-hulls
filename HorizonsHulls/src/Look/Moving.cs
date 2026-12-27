using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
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

        // The same blocks give the same shafts, so work them out once per drawing.
        static (IGridView For, Shafts Found) last;
        public static Shafts Drive(IGridView g)
        {
            if (ReferenceEquals(last.For, g)) return last.Found;
            var found = Shafts.Find(g.Body.GetBlockPositions(), g.Body.GetBlockCode);
            last = (g, found);
            return found;
        }
        public static System.Func<ISubGridBody, double> Angle(IGridView g, int x, int y, int z, BlockFacing about)
        {
            var on = Drive(g).At(x, y, z, about, out double spin); string key = on?.Key; var game = new Live(g.Body, x, y, z, about);
            return b => game.Turns(out double angle) ? angle : key == null ? 0 : spin * b.GetSignal(key);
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
        internal static Skin.Cell Kind(Block b) => b == null || b.Id == 0 ? Skin.Cell.Open : b is BlockPlanking ? Skin.Cell.Same : b.SideSolid.All && b.SideOpaque.All ? Skin.Cell.Wall : Skin.Cell.Open;
        TextureAtlasPosition tex;
        MeshData Mesh(Skin.Around around, bool inWorld = false)
        {
            tex ??= Cloth.Texture(api as ICoreClientAPI, this, "all");
            return Skin.Mesh(around, tex, true, false, inWorld);
        }
        public void OnGridMesh(IGridView g, int x, int y, int z, ref MeshData mesh) => mesh = Mesh((a, b, c) => Kind(g.GetBlock(x + a, y + b, z + c)));
        public override void OnJsonTesselation(ref MeshData mesh, ref int[] light, BlockPos pos, Block[] near, int at) => mesh = Mesh((a, b, c) => Kind(near[at + (b * 34 + c) * 34 + a]), true);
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
        public bool WholeBody => true;
        /// <summary>Of every bag: its cells, and the block that draws it. Every block of cloth asks, and there are thousands of them, so it is worked out only once.</summary>
        sealed record Sewn(HashSet<(int, int, int)> Cells, (int, int, int) First);
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IGasBag, Sewn> sewn = new();
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            foreach (var bag in g.Body.Bags)
            {
                var (cells, first) = sewn.GetValue(bag, b => { var all = new HashSet<(int, int, int)>(b.Space); return new(all, b.Space.Where(c => g.GetBlock(c.X, c.Y, c.Z) is BlockBalloonCloth).Min()); });
                if (!cells.Contains((x, y, z))) continue;
                return first == (x, y, z) ? Bag.Make(capi, g, bag, Cloth.Texture(capi, this, "rope"), b => (b as BlockBalloonCloth)?.Tex) : Array.Empty<GridPart>();
            }
            return Array.Empty<GridPart>();
        }
    }

    static class Cloth
    {
        /// <summary>Where a block's texture lies in the atlas. The game hands "all" out to the six sides while loading and then forgets the name.</summary>
        public static TextureAtlasPosition Texture(ICoreClientAPI capi, Block b, string name) =>
            capi.BlockTextureAtlas.Positions[(b.Textures.TryGetValue(name == "all" ? "north" : name, out var t) && t.Baked != null ? t : b.Textures[name]).Baked.TextureSubId];
    }
}
