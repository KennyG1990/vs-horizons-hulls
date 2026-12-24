using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>A beam that joins itself to the beams and solid blocks around it: masts, yards, struts and frames without choosing a direction.</summary>
    public class BlockTimber : Block, IGridMeshed
    {
        const float Lo = 5 / 16f, Hi = 11 / 16f;
        TextureAtlasPosition tex;

        static bool Holds(Block b, BlockFacing from) => b is BlockTimber || from == BlockFacing.UP && b?.Code?.Path.StartsWith("woodenaxle-") == true || b != null && b.Id != 0 && b.SideSolid[from.Opposite.Index];

        MeshData Mesh(System.Func<BlockFacing, Block> beside)
        {
            tex ??= Cloth.Texture(api as ICoreClientAPI, this, "all");
            var arm = BlockFacing.ALLFACES.Select(f => Holds(beside(f), f)).ToArray();
            // A beam that is held at one end only runs on to the far side of its block; a loose one stands upright.
            if (arm.Count(a => a) == 1) arm[BlockFacing.ALLFACES.First(f => arm[f.Index]).Opposite.Index] = true;
            if (!arm.Any(a => a)) arm[BlockFacing.UP.Index] = arm[BlockFacing.DOWN.Index] = true;
            var m = Skin.Empty(26);
            foreach (var axis in new[] { EnumAxis.X, EnumAxis.Y, EnumAxis.Z })
            {
                var on = BlockFacing.ALLFACES.First(f => f.Axis == axis && f.Normali.X + f.Normali.Y + f.Normali.Z > 0); bool far = arm[on.Index], near = arm[on.Opposite.Index];
                // A post under a shaft reaches up to it.
                float end = axis == EnumAxis.Y && far && beside(BlockFacing.UP) is { Code: { } c } && c.Path.StartsWith("woodenaxle-") && !c.Path.EndsWith("ud") ? 1.38f : 1;
                if (end > 1) Beam(m, axis, 1, end, beside, on);
                if (far && near) Beam(m, axis, 0, 1, beside, on);
                else if (far) Beam(m, axis, Lo, 1, beside, on);
                else if (near) Beam(m, axis, 0, Hi, beside, on);
            }
            return m;
        }

        void Beam(MeshData m, EnumAxis axis, float a, float b, System.Func<BlockFacing, Block> beside, BlockFacing on)
        {
            Vec3f At(float along, float s, float t) => axis == EnumAxis.X ? new Vec3f(along, s, t) : axis == EnumAxis.Y ? new Vec3f(t, along, s) : new Vec3f(s, t, along);
            (float S, float T)[] ring = { (Lo, Lo), (Hi, Lo), (Hi, Hi), (Lo, Hi) };
            for (int i = 0; i < 4; i++)
            {
                var (p, q) = (ring[i], ring[(i + 1) % 4]);
                var n = At(0, (p.S + q.S) / 2 - .5f, (p.T + q.T) / 2 - .5f);
                Skin.Quad(m, new[] { At(a, p.S, p.T), At(a, q.S, q.T), At(b, q.S, q.T), At(b, p.S, p.T) }, new[] { n, n, n, n }, tex, Lo, a >= 1 ? a - 1 : a, Hi, a >= 1 ? b - 1 : b);
            }
            var end = At(1, 0, 0);
            if (!(b == 1 && beside(on) is BlockTimber)) Skin.Quad(m, ring.Select(c => At(b, c.S, c.T)).ToArray(), new[] { end, end, end, end }, tex, Lo, Lo, Hi, Hi);
            if (!(a == 0 && beside(on.Opposite) is BlockTimber)) { var back = end * -1; Skin.Quad(m, ring.Reverse().Select(c => At(a, c.S, c.T)).ToArray(), new[] { back, back, back, back }, tex, Lo, Lo, Hi, Hi); }
        }

        public void OnGridMesh(IGridView g, int x, int y, int z, ref MeshData mesh) => mesh = Mesh(f => g.GetBlock(x + f.Normali.X, y + f.Normali.Y, z + f.Normali.Z));
        public override void OnJsonTesselation(ref MeshData mesh, ref int[] light, BlockPos pos, Block[] near, int at) =>
            mesh = Mesh(f => near[at + (f.Normali.Y * 34 + f.Normali.Z) * 34 + f.Normali.X]);
    }
}
