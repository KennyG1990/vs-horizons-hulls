using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// Draws a block of cloth or planking as part of one skin instead of as a cube. Every corner on the surface moves towards its neighbours on the surface,
    /// which turns a staircase of blocks into a straight slope and rounds an edge. A corner only looks at the eight cells around it, so all the blocks that
    /// share it move it to the same place and no gap can open.
    /// </summary>
    public static class Skin
    {
        /// <summary>What lies in a cell: nothing that matters, the same material, or a full block of something else.</summary>
        public enum Cell { Open, Same, Wall }
        public delegate Cell Around(int dx, int dy, int dz);

        /// <summary>Where the corner cx, cy, cz (each 0 or 1) of a block goes.</summary>
        public static Vec3f Corner(Around cell, int cx, int cy, int cz, bool planks)
        {
            var full = new bool[2, 2, 2]; bool wall = false; int n = 0;
            for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) for (int c = 0; c < 2; c++)
            {
                var k = cell(cx - 1 + a, cy - 1 + b, cz - 1 + c);
                full[a, b, c] = k == Cell.Same; wall |= k == Cell.Wall;
                if (full[a, b, c]) n++;
            }
            var at = new Vec3f(cx, cy, cz);
            if (n is 0 or 8 || planks && wall) return at;
            // Decks and rails keep their height, so that you walk on what you see; only their outline is smoothed.
            bool top = planks && !full[0, 1, 0] && !full[1, 1, 0] && !full[0, 1, 1] && !full[1, 1, 1];
            bool Edge(int axis, int side)
            {
                int count = 0, of = 0;
                for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++)
                {
                    int a = axis == 0 ? side : i, b = axis == 1 ? side : axis == 0 ? i : j, c = axis == 2 ? side : j;
                    if (top && b == 1) continue;
                    of++; if (full[a, b, c]) count++;
                }
                return count > 0 && count < of;
            }
            float dx = 0, dy = 0, dz = 0; int moves = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                if (top && axis == 1) continue;
                bool back = Edge(axis, 0), on = Edge(axis, 1);
                if (back == on) continue;
                moves++;
                float d = on ? 1 : -1;
                if (axis == 0) dx = d; else if (axis == 1) dy = d; else dz = d;
            }
            if (moves == 0) return at;
            return new Vec3f(at.X + .5f * dx / moves, at.Y + .5f * dy / moves, at.Z + .5f * dz / moves);
        }

        static Vec3f Outward(Around cell, int cx, int cy, int cz)
        {
            var n = new Vec3f();
            for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) for (int c = 0; c < 2; c++)
                if (cell(cx - 1 + a, cy - 1 + b, cz - 1 + c) != Cell.Same) { n.X += a * 2 - 1; n.Y += b * 2 - 1; n.Z += c * 2 - 1; }
            return n;
        }

        public static MeshData Empty(int quads) => new MeshData(quads * 4, quads * 6).WithColorMaps().WithXyzFaces().WithRenderpasses();

        public static MeshData Mesh(Around cell, TextureAtlasPosition tex, bool planks, bool square = false, bool inWorld = false)
        {
            var m = Empty(6);
            foreach (var f in BlockFacing.ALLFACES)
            {
                var o = f.Normali; var next = cell(o.X, o.Y, o.Z);
                if (next == Cell.Same || planks && next == Cell.Wall) continue;
                // The four corners, anticlockwise seen from outside.
                Vec3i u = f.Axis == EnumAxis.Y ? new Vec3i(1, 0, 0) : new Vec3i(o.Z, 0, -o.X), v = f.Axis == EnumAxis.Y ? new Vec3i(0, 0, -o.Y) : new Vec3i(0, 1, 0);
                var p = new Vec3f[4]; var n = new Vec3f[4];
                for (int i = 0; i < 4; i++)
                {
                    int s = i is 1 or 2 ? 1 : -1, t = i >= 2 ? 1 : -1;
                    int cx = (1 + o.X + u.X * s + v.X * t) / 2, cy = (1 + o.Y + u.Y * s + v.Y * t) / 2, cz = (1 + o.Z + u.Z * s + v.Z * t) / 2;
                    p[i] = square ? new Vec3f(cx, cy, cz) : Corner(cell, cx, cy, cz, planks);
                    n[i] = square ? new Vec3f(o.X, o.Y, o.Z) : Outward(cell, cx, cy, cz);
                }
                if (planks) { var flat = (p[2] - p[0]).Cross(p[3] - p[1]); for (int i = 0; i < 4; i++) n[i] = flat; }
                if (inWorld) Pieces(m, p, n[0], tex, (byte)(f.Index + 1)); else Quad(m, p, n, tex, 0, 0, 1, 1, (byte)(f.Index + 1));
            }
            return m;
        }

        /// <summary>
        /// For blocks that stand in the world. The game keeps only three corners of such a face and works out the fourth as if it were a parallelogram.
        /// A face with another shape is cut into small ones, each drawn from both of its ends, so that no gap is left and nothing sticks out by more than a pixel.
        /// </summary>
        static void Pieces(MeshData m, Vec3f[] p, Vec3f n, TextureAtlasPosition tex, byte face)
        {
            var off = p[0] - p[1] + p[2] - p[3]; float wrong = off.Length();
            if (wrong < .004f) { Quad(m, p, new[] { n, n, n, n }, tex, 0, 0, 1, 1, face); return; }
            int k = wrong < .3f ? 3 : 4;
            Vec3f At(float s, float t) => (p[0] * (1 - s) + p[1] * s) * (1 - t) + (p[3] * (1 - s) + p[2] * s) * t;
            var under = n * (.0015f / Math.Max(1e-5f, n.Length())); var all = new[] { n, n, n, n };
            for (int i = 0; i < k; i++) for (int j = 0; j < k; j++)
            {
                float s0 = i / (float)k, s1 = (i + 1) / (float)k, t0 = j / (float)k, t1 = (j + 1) / (float)k;
                Vec3f a = At(s0, t0), b = At(s1, t0), c = At(s1, t1), d = At(s0, t1);
                Quad(m, new[] { a, b, c, d }, all, tex, s0, t0, s1, t1, face);
                Quad(m, new[] { c - under, d - under, a - under, b - under }, all, tex, s1, t1, s0, t0, face);
            }
        }

        /// <summary>Corners run from bottom left anticlockwise; the texture is the part u0..u1 by v0..v1 of a block's face, v upwards.</summary>
        public static void Quad(MeshData m, Vec3f[] p, Vec3f[] n, TextureAtlasPosition tex, float u0, float v0, float u1, float v1, byte face = 0, int glow = 0)
        {
            int at = m.VerticesCount;
            for (int i = 0; i < 4; i++)
            {
                float u = i is 1 or 2 ? u1 : u0, v = i >= 2 ? v1 : v0, len = Math.Max(1e-5f, n[i].Length());
                m.AddVertexWithFlags(p[i].X, p[i].Y, p[i].Z, tex.x1 + (tex.x2 - tex.x1) * u, tex.y1 + (tex.y2 - tex.y1) * (1 - v), ColorUtil.WhiteArgb, VertexFlags.PackNormal(n[i].X / len, n[i].Y / len, n[i].Z / len) | glow);
            }
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.AddIndex(at + i);
            m.AddTextureId(tex.atlasTextureId);
            m.AddXyzFace(face);
            m.AddColorMapIndex(0, 0);
            m.AddRenderPass(-1);
        }

        /// <summary>A rope along a line of points, round, with its strands laid around it. Its pieces share their corners, so it bends without gaps; a straight stretch costs one piece a block. A bar of iron is square and shows a strip of its sheet.</summary>
        public static void Cord(MeshData m, System.Collections.Generic.IReadOnlyList<Vec3f> line, TextureAtlasPosition tex, float thick, bool iron = false)
        {
            var at = new System.Collections.Generic.List<Vec3f>(); float bend = 0, run = 0;
            for (int i = 0; i < line.Count; i++)
            {
                if (i == 0 || i == line.Count - 1) { if (at.Count == 0 || at[^1].DistanceTo(line[i]) > .01f) at.Add(line[i]); continue; }
                Vec3f u = line[i] - line[i - 1], v = line[i + 1] - line[i]; run += u.Length(); bend += (float)Math.Acos(GameMath.Clamp(u.Dot(v) / Math.Max(1e-6f, u.Length() * v.Length()), -1, 1));
                if (bend > .09f || run > .9f && bend > .03f) { at.Add(line[i]); bend = run = 0; }
            }
            if (at.Count < 2) return; var s = new Vec3f(); int sides = iron ? 4 : thick > .07f ? 6 : 5; var before = new Vec3f[sides]; var now = new Vec3f[sides]; var nb = new Vec3f[sides]; var nn = new Vec3f[sides]; float r = iron ? thick * .7071f : thick / 2; var p = new Vec3f[4]; var n = new Vec3f[4]; float v0 = 0;
            for (int i = 0; i < at.Count; i++)
            {
                var d = i == 0 ? at[1] - at[0] : i == at.Count - 1 ? at[i] - at[i - 1] : (at[i] - at[i - 1]).Normalize() + (at[i + 1] - at[i]).Normalize(); d.Normalize();
                if (i == 0) s = Math.Abs(d.Y) > .9f ? new Vec3f(1, 0, 0) : d.Cross(new Vec3f(0, 1, 0)); s = s - d * s.Dot(d); if (s.Length() < 1e-4f) s = d.Cross(new Vec3f(0, 0, 1)); s.Normalize(); var t = s.Cross(d);
                for (int e = 0; e < sides; e++) { float w = GameMath.PI * (.25f + 2f * e / sides); nn[e] = s * MathF.Cos(w) + t * MathF.Sin(w); now[e] = at[i] + nn[e] * r; }
                if (i > 0)
                {
                    float len = at[i].DistanceTo(at[i - 1]); int pieces = Math.Max(1, (int)Math.Ceiling(len - .001f)); float each = len / pieces;
                    for (int k = 0; k < pieces; k++)
                    {
                        if (v0 + each > 1.001f) v0 = 0; float f = k / (float)pieces, g = (k + 1) / (float)pieces, v1 = Math.Min(1, v0 + each);
                        for (int e = 0; e < sides; e++)
                        {
                            int o = (e + 1) % sides; var flat = nn[e] + nn[o]; (p[0], p[1], p[2], p[3]) = (before[o] + (now[o] - before[o]) * f, before[e] + (now[e] - before[e]) * f, before[e] + (now[e] - before[e]) * g, before[o] + (now[o] - before[o]) * g); if (iron) { n[0] = n[1] = n[2] = n[3] = flat; Quad(m, p, n, tex, .4f, v0, .4f + thick, v1); }
                            else { (n[0], n[1], n[2], n[3]) = (nb[o] + (nn[o] - nb[o]) * f, nb[e] + (nn[e] - nb[e]) * f, nb[e] + (nn[e] - nb[e]) * g, nb[o] + (nn[o] - nb[o]) * g); Quad(m, p, n, tex, (float)e / sides, v0, (e + 1f) / sides, v1); }
                        }
                        v0 = v1;
                    }
                }
                Array.Copy(now, before, sides); Array.Copy(nn, nb, sides);
            }
        }

        /// <summary>A rope from a to b, about a finger thick, with its texture running along it.</summary>
        public static void Rope(MeshData m, Vec3f a, Vec3f b, TextureAtlasPosition tex, float thick = .07f)
        {
            var d = b - a; float len = d.Length(); if (len < .01f) return;
            d = d * (1 / len);
            var s = Math.Abs(d.Y) > .9f ? new Vec3f(1, 0, 0) : d.Cross(new Vec3f(0, 1, 0)); s.Normalize(); var t = s.Cross(d);
            int pieces = Math.Max(1, (int)Math.Ceiling(len));
            for (int k = 0; k < pieces; k++)
            {
                Vec3f p = a + d * (len * k / pieces), q = a + d * (len * (k + 1) / pieces);
                for (int side = 0; side < 4; side++)
                {
                    Vec3f n = side == 0 ? s : side == 1 ? t : side == 2 ? s * -1 : t * -1, w = side == 0 ? t : side == 1 ? s * -1 : side == 2 ? t * -1 : s;
                    Vec3f o = n * (thick / 2), e = w * (thick / 2);
                    Quad(m, new[] { p + o + e, p + o - e, q + o - e, q + o + e }, new[] { n, n, n, n }, tex, .4f, 0, .4f + thick, 1);
                }
            }
        }
    }
}
