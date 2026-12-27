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
    /// The balloon as it looks aloft: the blocks of cloth drawn as one bag, swollen between the ropes that hold it, in a net from which the hull hangs.
    /// It follows whatever shape was built; each piece keeps the colour of its block. Where everything goes is worked out in <see cref="Envelope"/>.
    /// </summary>
    public static class Bag
    {
        /// <summary>How full the bag is in each of the pictures of the free ropes, which hang slack under a limp bag.</summary>
        static readonly float[] states = { 1, .66f, .33f, 0 };

        public static IEnumerable<GridPart> Make(ICoreClientAPI capi, IGridView grid, IGasBag bag, TextureAtlasPosition rope, System.Func<Block, TextureAtlasPosition> cloth)
        {
            var space = new HashSet<(int X, int Y, int Z)>(bag.Space); var tex = new Dictionary<(int, int, int), TextureAtlasPosition>();
            foreach (var c in space) if (cloth(grid.GetBlock(c.X, c.Y, c.Z)) is { } t) tex[c] = t;
            var e = Envelope.Of(space, c => tex.ContainsKey(c)); if (e == null) yield break;

            var skin = Skin.Empty(e.Quads.Count); var p = new Vec3f[4]; var n = new Vec3f[4];
            foreach (var q in e.Quads)
            {
                (p[0], p[1], p[2], p[3]) = (e.At[q.A], e.At[q.B], e.At[q.C], e.At[q.D]); (n[0], n[1], n[2], n[3]) = (e.Normals[q.A], e.Normals[q.B], e.Normals[q.C], e.Normals[q.D]);
                float u0 = q.Quarter is 1 or 2 ? .5f : 0, v0 = q.Quarter >= 2 ? .5f : 0; Skin.Quad(skin, p, n, tex[q.Cell], u0, v0, u0 + .5f, v0 + .5f);
            }
            // Where it ends in a hose above a mouth, the cloth goes on down to the ring that sits on the burner.
            foreach (var c in tex.Keys)
                if (!space.Contains((c.Item1, c.Item2 - 1, c.Item3)) && (grid.GetBlock(c.Item1, c.Item2 - 1, c.Item3) ?? capi.World.BlockAccessor.GetBlock(grid.Body.LocalToWorld(new Vec3d(c.Item1 + .5, c.Item2 - .5, c.Item3 + .5)).AsBlockPos)) is BlockMouth) Sleeve(skin, e, c, tex[c]);
            Vec3f lo = e.Low, middle = (e.Low + e.High) * .5f;
            void Swell(GridPart part, ISubGridBody body, float dt)
            {
                float full = (float)body.GetSignal("fill"), wide = .965f + .035f * full, high = .93f + .07f * full;
                Mat4f.Identity(part.Matrix);
                Mat4f.Translate(part.Matrix, part.Matrix, middle.X, lo.Y, middle.Z);
                Mat4f.Scale(part.Matrix, part.Matrix, new[] { wide, high, wide });
                Mat4f.Translate(part.Matrix, part.Matrix, -middle.X, -lo.Y, -middle.Z);
            }
            yield return new GridPart { Mesh = skin, TwoSided = true, OpenAir = true, Update = Swell };
            var net = Skin.Empty(400); foreach (var l in e.Net()) Skin.Cord(net, l.At, rope, l.Thick);
            yield return new GridPart { Mesh = net, OpenAir = true, Update = Swell };

            var rail = Rail(grid, space, e); var shrouds = e.Shrouds(rail, (r, near, side) => Wood(grid, e, rail[(near, side)], r, near, side)); if (shrouds.Count == 0) yield break;
            var iron = capi.BlockTextureAtlas.GetOrInsertTexture(new AssetLocation("game:block/metal/plate/iron"), out _, out var plate) && plate != null ? plate : rope; var ahead = e.Place(1, 0, 0);
            for (int i = 0; i < states.Length; i++)
            {
                int me = i; var lines = Skin.Empty(shrouds.Count * 90); foreach (var l in shrouds) { var way = e.Slack(l, states[i]).At; Tackle.Hook(lines, way, ahead, iron, rope, l.Thick); Skin.Cord(lines, way, rope, l.Thick); }
                yield return new GridPart { Mesh = lines, OpenAir = true, Hidden = i > 0, Update = (part, body, dt) => part.Hidden = me != (int)Math.Round((1 - GameMath.Clamp((float)body.GetSignal("fill") + .1f, 0, 1)) * (states.Length - 1)) };
            }
        }

        static void Sleeve(MeshData skin, Envelope e, (int X, int Y, int Z) end, TextureAtlasPosition cloth)
        {
            float mx = end.X + .5f, mz = end.Z + .5f, sum = 0; int count = 0; const int sides = 16;
            foreach (var a in e.At) { float dx = a.X - mx, dz = a.Z - mz; if (a.Y < end.Y + .7f || a.Y > end.Y + 1.3f || dx * dx + dz * dz > 1) continue; sum += MathF.Sqrt(dx * dx + dz * dz); count++; }
            float hose = count == 0 ? .4f : sum / count + .02f, rim = end.Y - 1 + (float)SewnBag.Rim; var rings = new[] { (.415f, rim), (.41f, rim + .3f), ((.41f + hose) / 2, rim + .75f), (hose + .02f, end.Y + .55f), (hose, end.Y + 1f) }; var p = new Vec3f[4]; var n = new Vec3f[4];
            Vec3f On(int k, int i) { float w = i * GameMath.TWOPI / sides; return new Vec3f(mx + MathF.Cos(w) * rings[k].Item1, rings[k].Item2, mz + MathF.Sin(w) * rings[k].Item1); } Vec3f Out(int i) { float w = i * GameMath.TWOPI / sides; return new Vec3f(MathF.Cos(w), 0, MathF.Sin(w)); }
            for (int k = 0; k + 1 < rings.Length; k++) for (int i = 0; i < sides; i++)
            {
                (p[0], p[1], p[2], p[3]) = (On(k, i + 1), On(k, i), On(k + 1, i), On(k + 1, i + 1)); (n[0], n[1], n[2], n[3]) = (Out(i + 1), Out(i), Out(i), Out(i + 1));
                float u = i % 4 / 4f, v = k % 2 * .5f; Skin.Quad(skin, p, n, cloth, u, v, u + .25f, v + .5f);
            }
        }

        /// <summary>Where a hook sits on this block of the rail, along and across: near its outer edge, but always on the wood as it is drawn. At bow and stern the planks run slantwise across their blocks.</summary>
        static (float Along, float Across) Wood(IGridView grid, Envelope e, (int Out, int Top) at, float r, int near, int side)
        {
            float want = at.Out + .5f + side * .3f; int x = e.AlongX ? near : at.Out, z = e.AlongX ? at.Out : near; if (grid.GetBlock(x, at.Top, z) is not BlockPlanking) return (r, want);
            Skin.Cell Around(int a, int b, int c) => BlockPlanking.Kind(grid.GetBlock(x + a, at.Top + b, z + c));
            var top = new[] { (0, 0), (1, 0), (1, 1), (0, 1) }.Select(k => Skin.Corner(Around, k.Item1, 1, k.Item2, true)).Select(c => (A: x + c.X, B: z + c.Z)).ToArray(); float ma = top.Average(c => c.A), mb = top.Average(c => c.B);
            // How far a spot lies inside the outline, at its nearest edge.
            float Inside(float a, float b)
            {
                float least = 9; for (int i = 0; i < 4; i++) { var (p, q) = (top[i], top[(i + 1) % 4]); float u = q.A - p.A, v = q.B - p.B, len = MathF.Sqrt(u * u + v * v); if (len < .01f) continue; float d = (u * (b - p.B) - v * (a - p.A)) / len, m = (u * (mb - p.B) - v * (ma - p.A)) / len; least = Math.Min(least, m < 0 ? -d : d); }
                return least;
            }
            var (sa, sb) = e.AlongX ? (r, want) : (want, r); float ga = ma, gb = mb;
            for (int k = 0; k <= 12; k++) { float t = k / 12f, a = sa + (ma - sa) * t, b = sb + (mb - sb) * t; if (Inside(a, b) >= .12f) { (ga, gb) = (a, b); break; } }
            return e.AlongX ? (ga, gb) : (gb, ga);
        }

        /// <summary>The outermost blocks of the hull on each side, that a rope can be made fast to.</summary>
        static Dictionary<(int Along, int Side), (int Out, int Top)> Rail(IGridView grid, HashSet<(int X, int Y, int Z)> space, Envelope e)
        {
            int bottom = space.Min(c => c.Y); var rail = new Dictionary<(int Along, int Side), (int Out, int Top)>(); float centre = (e.Across(e.Low) + e.Across(e.High)) / 2;
            foreach (var p in grid.Body.GetBlockPositions())
            {
                if (p.Y >= bottom || space.Contains((p.X, p.Y, p.Z)) || grid.GetBlock(p.X, p.Y, p.Z) is not { } b || !b.SideSolid[BlockFacing.UP.Index]) continue;
                int along = e.AlongX ? p.X : p.Z, across = e.AlongX ? p.Z : p.X;
                foreach (int side in new[] { -1, 1 })
                {
                    if ((across + .5f - centre) * side < -.01f) continue; var k = (along, side);
                    if (!rail.TryGetValue(k, out var r) || across * side > r.Out * side || across == r.Out && p.Y > r.Top) rail[k] = (across, p.Y);
                }
            }
            return rail;
        }
    }
}
