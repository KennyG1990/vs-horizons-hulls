using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// The balloon as it looks both ashore and aloft: the blocks of cloth drawn as one bag in its woven rope net.
    /// Players attach their own real ropes from the hull/collar directly to the bag — no procedural shrouds spawn on cast-off.
    /// </summary>
    public static class Bag
    {
        public static IEnumerable<GridPart> Make(ICoreClientAPI capi, IGridView grid, IGasBag bag, TextureAtlasPosition rope, System.Func<Block, TextureAtlasPosition> cloth)
        {
            var space = new HashSet<(int X, int Y, int Z)>(bag.Space); var tex = new Dictionary<(int, int, int), TextureAtlasPosition>();
            foreach (var c in space) if (cloth(grid.GetBlock(c.X, c.Y, c.Z)) is { } t) tex[c] = t;
            yield return null;
            Envelope e = null;
            foreach (var step in Envelope.Build(space, c => tex.ContainsKey(c)))
            {
                if (step == null) yield return null;
                else e = step;
            }
            if (e == null) yield break;

            var skin = Skin.Empty(e.Quads.Count); var p = new Vec3f[4]; var n = new Vec3f[4];
            int builtQ = 0;
            foreach (var q in e.Quads)
            {
                (p[0], p[1], p[2], p[3]) = (e.At[q.A], e.At[q.B], e.At[q.C], e.At[q.D]); (n[0], n[1], n[2], n[3]) = (e.Normals[q.A], e.Normals[q.B], e.Normals[q.C], e.Normals[q.D]);
                float u0 = q.Quarter is 1 or 2 ? .5f : 0, v0 = q.Quarter >= 2 ? .5f : 0; Skin.Quad(skin, p, n, tex[q.Cell], u0, v0, u0 + .5f, v0 + .5f);
                if (++builtQ % 2500 == 0) yield return null;
            }
            float loY = e.Low.Y;
            Vec3f middle = (e.Low + e.High) * .5f;
            void Swell(GridPart part, ISubGridBody body, float dt)
            {
                float full = (float)body.GetSignal("fill"), wide = .965f + .035f * full, high = .93f + .07f * full;
                Mat4f.Identity(part.Matrix);
                Mat4f.Translate(part.Matrix, part.Matrix, middle.X, loY, middle.Z);
                Mat4f.Scale(part.Matrix, part.Matrix, new[] { wide, high, wide });
                Mat4f.Translate(part.Matrix, part.Matrix, -middle.X, -loY, -middle.Z);
            }
            yield return new GridPart { Mesh = skin, TwoSided = true, OpenAir = true, Update = Swell };
            var netLines = e.Net();
            yield return null;
            var net = Skin.Empty(400);
            int netI = 0;
            foreach (var l in netLines)
            {
                Skin.Cord(net, l.At, rope, l.Thick);
                if (++netI % 8 == 0) yield return null;
            }
            yield return new GridPart { Mesh = net, OpenAir = true, Update = Swell };
        }
    }
}
