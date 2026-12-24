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
    /// It follows whatever shape was built; each piece keeps the colour of its block.
    /// </summary>
    public static class Bag
    {
        sealed class Net
        {
            public readonly List<Vec3f> At = new(); public readonly List<(int, int, int)> Grid = new();      // place, and where it was in the grid of half blocks
            readonly Dictionary<(int, int, int), int> index = new();
            public int Point(int x, int y, int z)
            {
                if (index.TryGetValue((x, y, z), out int i)) return i;
                index[(x, y, z)] = i = At.Count; At.Add(new Vec3f(x / 2f, y / 2f, z / 2f)); Grid.Add((x, y, z));
                return i;
            }
        }

        public static IEnumerable<GridPart> Make(ICoreClientAPI capi, IGridView grid, IGasBag bag, TextureAtlasPosition rope, System.Func<Block, TextureAtlasPosition> cloth)
        {
            var space = new HashSet<(int X, int Y, int Z)>(bag.Space); var net = new Net();
            var quads = new List<(int A, int B, int C, int D, TextureAtlasPosition Tex)>();
            foreach (var (x, y, z) in space)
            {
                var tex = cloth(grid.GetBlock(x, y, z));
                if (tex == null) continue;                                             // hot air at the open mouth of the bag: no cloth there
                foreach (var f in BlockFacing.ALLFACES)
                {
                    var o = f.Normali;
                    if (space.Contains((x + o.X, y + o.Y, z + o.Z))) continue;
                    Vec3i u = f.Axis == EnumAxis.Y ? new Vec3i(1, 0, 0) : new Vec3i(o.Z, 0, -o.X), v = f.Axis == EnumAxis.Y ? new Vec3i(0, 0, -o.Y) : new Vec3i(0, 1, 0);
                    int P(int s, int t) => net.Point(2 * x + 1 + o.X + u.X * s + v.X * t, 2 * y + 1 + o.Y + u.Y * s + v.Y * t, 2 * z + 1 + o.Z + u.Z * s + v.Z * t);
                    quads.Add((P(-1, -1), P(1, -1), P(1, 1), P(-1, 1), tex));
                }
            }
            if (quads.Count == 0) yield break;
            var at = net.At;
            Vec3f lo = Low(at), hi = High(at);
            Relax(at, quads, 7);

            // One finer level: every patch becomes four.
            var fine = new List<(int A, int B, int C, int D, TextureAtlasPosition Tex, int Quarter)>(); var mids = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                var k = a < b ? (a, b) : (b, a);
                if (mids.TryGetValue(k, out int i)) return i;
                var (g, h) = (net.Grid[a], net.Grid[b]);
                mids[k] = i = at.Count; at.Add((at[a] + at[b]) * .5f); net.Grid.Add(((g.Item1 + h.Item1) / 2, (g.Item2 + h.Item2) / 2, (g.Item3 + h.Item3) / 2));
                return i;
            }
            foreach (var (a, b, c, d, tex) in quads)
            {
                int ab = Mid(a, b), bc = Mid(b, c), cd = Mid(c, d), da = Mid(d, a), mid = at.Count;
                var (g, h) = (net.Grid[a], net.Grid[c]);
                at.Add((at[a] + at[b] + at[c] + at[d]) * .25f); net.Grid.Add(((g.Item1 + h.Item1) / 2, (g.Item2 + h.Item2) / 2, (g.Item3 + h.Item3) / 2));
                fine.Add((a, ab, mid, da, tex, 0)); fine.Add((ab, b, bc, mid, tex, 1)); fine.Add((mid, bc, c, cd, tex, 2)); fine.Add((da, mid, cd, d, tex, 3));
            }
            Relax(at, fine.Select(q => (q.A, q.B, q.C, q.D, q.Tex)).ToList(), 2);
            // Smoothing shrinks it; a full bag reaches as far as the blocks did.
            Vec3f l2 = Low(at), h2 = High(at);
            for (int i = 0; i < at.Count; i++) at[i] = new Vec3f(Map(at[i].X, l2.X, h2.X, lo.X, hi.X), Map(at[i].Y, l2.Y, h2.Y, lo.Y, hi.Y), Map(at[i].Z, l2.Z, h2.Z, lo.Z, hi.Z));

            // Ropes go around it every two blocks along its length, and the cloth swells out between them.
            bool alongX = hi.X - lo.X >= hi.Z - lo.Z; int first = 2 * (int)Math.Round(alongX ? lo.X : lo.Z), last = 2 * (int)Math.Round(alongX ? hi.X : hi.Z);
            int Along((int, int, int) g) => alongX ? g.Item1 : g.Item3;
            int span = last - first, step = 4, start = first + (span % step) / 2; if (start - first < 2) start += step / 2;
            var normals = Normals(at, fine.Select(q => (q.A, q.B, q.C, q.D)));
            for (int i = 0; i < at.Count; i++)
            {
                int phase = GameMath.Mod(Along(net.Grid[i]) - start, step);
                float swell = phase == 0 ? 0 : .11f * GameMath.Sin(GameMath.PI * phase / step);
                at[i] = at[i] + normals[i] * swell;
            }
            normals = Normals(at, fine.Select(q => (q.A, q.B, q.C, q.D)));

            var skin = Skin.Empty(fine.Count); var ropes = Skin.Empty(400); var seen = new HashSet<(int, int)>();
            int belt = (int)Math.Round((lo.Y + hi.Y) * .8f) ; belt -= belt % 2; belt = Math.Max(belt, (int)Math.Round(lo.Y * 2) + 2);
            // Where the cloth lies between, so that a rope runs along the edge of a step and never in a grid across it.
            var beside = new Dictionary<(int, int), (float LowAlong, float HighAlong, float Low, float High)>();
            foreach (var q in fine)
            {
                int[] v = { q.A, q.B, q.C, q.D }; float along = v.Average(i => (float)Along(net.Grid[i])), up = v.Average(i => (float)net.Grid[i].Item2);
                for (int e = 0; e < 4; e++)
                {
                    int a = v[e], b = v[(e + 1) % 4]; var k = a < b ? (a, b) : (b, a);
                    beside[k] = beside.TryGetValue(k, out var s) ? (Math.Min(s.LowAlong, along), Math.Max(s.HighAlong, along), Math.Min(s.Low, up), Math.Max(s.High, up)) : (along, along, up, up);
                }
            }
            foreach (var q in fine)
            {
                int[] v = { q.A, q.B, q.C, q.D };
                float u0 = q.Quarter is 1 or 2 ? .5f : 0, v0 = q.Quarter >= 2 ? .5f : 0;
                Skin.Quad(skin, v.Select(i => at[i]).ToArray(), v.Select(i => normals[i]).ToArray(), q.Tex, u0, v0, u0 + .5f, v0 + .5f);
                for (int e = 0; e < 4; e++)
                {
                    int a = v[e], b = v[(e + 1) % 4]; var (g, h) = (net.Grid[a], net.Grid[b]);
                    var s = beside[a < b ? (a, b) : (b, a)];
                    bool hoop = Along(g) == Along(h) && s.HighAlong > Along(g) && s.LowAlong <= Along(g) && GameMath.Mod(Along(g) - start, step) == 0 && Along(g) >= start && Along(g) <= last - 2, girdle = g.Item2 == h.Item2 && g.Item2 == belt && s.High > belt && s.Low <= belt;
                    if (!hoop && !girdle || !seen.Add(a < b ? (a, b) : (b, a))) continue;
                    Skin.Rope(ropes, at[a] + normals[a] * .03f, at[b] + normals[b] * .03f, rope, girdle ? .11f : .08f);
                }
            }
            var middle = (lo + hi) * .5f;
            void Swell(GridPart p, ISubGridBody body, float dt)
            {
                float full = (float)body.GetSignal("fill"), wide = .965f + .035f * full, high = .93f + .07f * full;
                Mat4f.Identity(p.Matrix);
                Mat4f.Translate(p.Matrix, p.Matrix, middle.X, lo.Y, middle.Z);
                Mat4f.Scale(p.Matrix, p.Matrix, new[] { wide, high, wide });
                Mat4f.Translate(p.Matrix, p.Matrix, -middle.X, -lo.Y, -middle.Z);
            }
            yield return new GridPart { Mesh = skin, TwoSided = true, OpenAir = true, Update = Swell };
            yield return new GridPart { Mesh = ropes, OpenAir = true, Update = Swell };

            var lines = Skin.Empty(200);
            Hang(lines, grid, space, net, at, normals, belt, start, step, last, alongX, rope);
            if (lines.VerticesCount > 0) yield return new GridPart { Mesh = lines, OpenAir = true };
        }

        /// <summary>From every hoop a rope on each side runs down to the rail of the hull.</summary>
        static void Hang(MeshData m, IGridView grid, HashSet<(int X, int Y, int Z)> space, Net net, List<Vec3f> at, Vec3f[] normals, int belt, int start, int step, int last, bool alongX, TextureAtlasPosition tex)
        {
            int bottom = space.Min(c => c.Y);
            var rail = new Dictionary<(int Along, int Side), (int Out, int Top)>();
            float centre = (alongX ? at.Average(p => p.Z) : at.Average(p => p.X));
            foreach (var p in grid.Body.GetBlockPositions())
            {
                if (p.Y >= bottom || space.Contains((p.X, p.Y, p.Z)) || grid.GetBlock(p.X, p.Y, p.Z) is not { } b || !b.SideSolid[BlockFacing.UP.Index]) continue;
                int along = alongX ? p.X : p.Z, across = alongX ? p.Z : p.X;
                foreach (int side in new[] { -1, 1 })
                {
                    if ((across + .5f - centre) * side < -.01f) continue;
                    var k = (along, side);
                    if (!rail.TryGetValue(k, out var r) || across * side > r.Out * side || across == r.Out && p.Y > r.Top) rail[k] = (across, p.Y);
                }
            }
            if (rail.Count == 0) return;
            foreach (int side in new[] { -1, 1 })
            {
                var spots = rail.Keys.Where(k => k.Side == side).Select(k => k.Along).OrderBy(a => a).ToList();
                if (spots.Count == 0) continue;
                for (int s = start; s <= last - 2; s += step)
                {
                    int from = -1;
                    for (int i = 0; i < at.Count; i++)
                    {
                        var g = net.Grid[i]; if ((alongX ? g.Item1 : g.Item3) != s || g.Item2 != belt) continue;
                        float across = alongX ? at[i].Z : at[i].X;
                        if (from < 0 || (across - (alongX ? at[from].Z : at[from].X)) * side > 0) from = i;
                    }
                    if (from < 0) continue;
                    // Hoops beyond the ends of the hull share out along its rail instead of all meeting in one point.
                    int near = GameMath.Clamp((int)Math.Floor(s / 2f), spots[0], spots[^1]); near = spots.OrderBy(a => Math.Abs(a - near)).First();
                    var (o, top) = rail[(near, side)];
                    float x = near + .5f, z = o + .5f + side * .3f;
                    var a = at[from] + normals[from] * .05f; var b = alongX ? new Vec3f(x, top + 1, z) : new Vec3f(z, top + 1, x);
                    if (a.DistanceTo(b) > 24) continue;
                    // Around the belly first, then straight down.
                    float belly = space.Min(c => c.Y);
                    var c1 = new Vec3f(a.X, Math.Min(a.Y, belly + .6f), a.Z);
                    if (a.Y - c1.Y > .5f) { Skin.Rope(m, a, c1, tex, .06f); a = c1; }
                    Skin.Rope(m, a, b, tex, .06f);
                }
            }
        }

        static float Map(float v, float a, float b, float c, float d) => b - a < 1e-4f ? v : c + (v - a) / (b - a) * (d - c);
        static Vec3f Low(List<Vec3f> p) => new(p.Min(q => q.X), p.Min(q => q.Y), p.Min(q => q.Z));
        static Vec3f High(List<Vec3f> p) => new(p.Max(q => q.X), p.Max(q => q.Y), p.Max(q => q.Z));

        static void Relax(List<Vec3f> at, List<(int A, int B, int C, int D, TextureAtlasPosition Tex)> quads, int rounds)
        {
            for (int r = 0; r < rounds; r++)
            {
                var sum = new Vec3f[at.Count]; var n = new int[at.Count];
                void Add(int a, int b) { sum[a] = (sum[a] ?? new Vec3f()) + at[b]; n[a]++; }
                foreach (var q in quads) { Add(q.A, q.B); Add(q.B, q.C); Add(q.C, q.D); Add(q.D, q.A); Add(q.B, q.A); Add(q.C, q.B); Add(q.D, q.C); Add(q.A, q.D); }
                for (int i = 0; i < at.Count; i++) if (n[i] > 0) at[i] = at[i] * .45f + sum[i] * (.55f / n[i]);
            }
        }

        static Vec3f[] Normals(List<Vec3f> at, IEnumerable<(int A, int B, int C, int D)> quads)
        {
            var n = new Vec3f[at.Count];
            foreach (var (a, b, c, d) in quads)
            {
                var f = (at[c] - at[a]).Cross(at[d] - at[b]);
                foreach (int i in new[] { a, b, c, d }) n[i] = (n[i] ?? new Vec3f()) + f;
            }
            for (int i = 0; i < n.Length; i++) { n[i] ??= new Vec3f(0, 1, 0); if (n[i].Length() > 1e-6f) n[i].Normalize(); }
            return n;
        }
    }
}
