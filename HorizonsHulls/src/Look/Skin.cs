using System;
using AtlasCore.Physics;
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
        /// Draws a hull planking block at grid coordinate (bx, by, bz) using the hull-wide <see cref="HullShape"/> bottom surface:
        /// emits one continuous bottom quad at the column's lowest cell, band-clipped exterior side walls meeting the bottom edge
        /// with zero cracks, a flat walkable top deck, and smooth 2D outline rounding at bows, sterns, and notches.
        /// </summary>
        public static MeshData MeshHull(Around cell, TextureAtlasPosition tex, HullShape shape, int bx, int by, int bz, bool inWorld = false)
        {
            // Decide MeshHull vs classic Skin.Mesh uniformly per component (no mixed-profile cracks on 1-2 high hulls),
            // and fetch per-column corner heights clamped to >= ColumnMinY (no hanging skirts on stepped keels / overhangs).
            if (shape == null || !shape.UseHullMesh(bx, bz)
                || !shape.ColumnCorners(bx, bz, out float b00, out float b10, out float b01, out float b11))
                return Mesh(cell, tex, true, false, inWorld);

            shape.OffsetXZ(bx, bz, out float ox00, out float oz00);
            shape.OffsetXZ(bx + 1, bz, out float ox10, out float oz10);
            shape.OffsetXZ(bx, bz + 1, out float ox01, out float oz01);
            shape.OffsetXZ(bx + 1, bz + 1, out float ox11, out float oz11);

            float y00 = b00 - by, y10 = b10 - by, y01 = b01 - by, y11 = b11 - by;
            bool isColMin = by == shape.ColumnMinY(bx, bz);
            bool carvedAway = y00 >= 0.999f && y10 >= 0.999f && y01 >= 0.999f && y11 >= 0.999f;

            var m = Empty(6);

            // 1. Continuous hull bottom quad (emitted once per column at by == ColumnMinY so all 4 neighbor columns share bit-exact 3D vertices).
            if (isColMin)
            {
                var bp = new[]
                {
                    new Vec3f(0f + ox00, y00, 0f + oz00),
                    new Vec3f(1f + ox10, y10, 0f + oz10),
                    new Vec3f(1f + ox11, y11, 1f + oz11),
                    new Vec3f(0f + ox01, y01, 1f + oz01)
                };
                var flat = (bp[2] - bp[0]).Cross(bp[3] - bp[1]);
                if (flat.Length() > 1e-4f)
                {
                    var bn = new Vec3f[4];
                    if (shape.ProfileAt(bx, bz) == HullProfile.Curved && !inWorld)
                    {
                        bn[0] = SmoothBottomNormal(shape, bx, bz, flat);
                        bn[1] = SmoothBottomNormal(shape, bx + 1, bz, flat);
                        bn[2] = SmoothBottomNormal(shape, bx + 1, bz + 1, flat);
                        bn[3] = SmoothBottomNormal(shape, bx, bz + 1, flat);
                    }
                    else
                    {
                        bn[0] = bn[1] = bn[2] = bn[3] = flat;
                    }
                    byte faceDown = (byte)(BlockFacing.DOWN.Index + 1);
                    if (inWorld) Pieces(m, bp, flat, tex, faceDown);
                    else Quad(m, bp, bn, tex, 0, 0, 1, 1, faceDown);
                }
            }

            if (carvedAway) return m;

            // 2. Flat walkable UP face (guaranteed above bottom surface by HullShape deck safety cap).
            // Only cull against a non-planking Cell.Wall if all 4 corners sit flush on the unit cube (avoid open fillets on L-notches/corners).
            bool flushXZ = ox00 == 0f && oz00 == 0f && ox10 == 0f && oz10 == 0f && ox01 == 0f && oz01 == 0f && ox11 == 0f && oz11 == 0f;
            var upNext = cell(0, 1, 0);
            if (upNext != Cell.Same && (upNext != Cell.Wall || !flushXZ))
            {
                var tp = new[]
                {
                    new Vec3f(0f + ox01, 1f, 1f + oz01),
                    new Vec3f(1f + ox11, 1f, 1f + oz11),
                    new Vec3f(1f + ox10, 1f, 0f + oz10),
                    new Vec3f(0f + ox00, 1f, 0f + oz00)
                };
                var tn = new Vec3f(0, 1, 0);
                byte faceUp = (byte)(BlockFacing.UP.Index + 1);
                if (inWorld) Pieces(m, tp, tn, tex, faceUp);
                else Quad(m, tp, new[] { tn, tn, tn, tn }, tex, 0, 0, 1, 1, faceUp);
            }

            // 3. Exposed DOWN ceiling face for upper deck overhangs above a hollow hold (by > ColumnMinY).
            if (!isColMin && y00 <= 0.001f && y10 <= 0.001f && y01 <= 0.001f && y11 <= 0.001f)
            {
                var dnNext = cell(0, -1, 0);
                if (dnNext != Cell.Same && (dnNext != Cell.Wall || !flushXZ))
                {
                    var dp = new[]
                    {
                        new Vec3f(0f + ox00, 0f, 0f + oz00),
                        new Vec3f(1f + ox10, 0f, 0f + oz10),
                        new Vec3f(1f + ox11, 0f, 1f + oz11),
                        new Vec3f(0f + ox01, 0f, 1f + oz01)
                    };
                    var dn = new Vec3f(0, -1, 0);
                    byte faceDn = (byte)(BlockFacing.DOWN.Index + 1);
                    if (inWorld) Pieces(m, dp, dn, tex, faceDn);
                    else Quad(m, dp, new[] { dn, dn, dn, dn }, tex, 0, 0, 1, 1, faceDn);
                }
            }

            // 4. Horizontal exterior/interior side faces clipped cleanly to [clamp(lerp(ya, yb, t), 0, 1), 1].
            float[] ts = new float[4];
            foreach (var f in BlockFacing.HORIZONTALS)
            {
                var o = f.Normali;
                var next = cell(o.X, 0, o.Z);
                if (next == Cell.Same) continue;

                // Pick left (a) and right (b) corners viewed from outside (anticlockwise: bottom-left, bottom-right, top-right, top-left).
                float ax, az, ya, bxx, bzz, yb;
                bool edgeFlush;
                switch (f.Index)
                {
                    case 0: // NORTH (z = 0, outside -Z): left is x=1, right is x=0
                        ax = 1f + ox10; az = 0f + oz10; ya = y10; bxx = 0f + ox00; bzz = 0f + oz00; yb = y00;
                        edgeFlush = ox10 == 0f && oz10 == 0f && ox00 == 0f && oz00 == 0f; break;
                    case 1: // EAST (x = 1, outside +X): left is z=1, right is z=0
                        ax = 1f + ox11; az = 1f + oz11; ya = y11; bxx = 1f + ox10; bzz = 0f + oz10; yb = y10;
                        edgeFlush = ox11 == 0f && oz11 == 0f && ox10 == 0f && oz10 == 0f; break;
                    case 2: // SOUTH (z = 1, outside +Z): left is x=0, right is x=1
                        ax = 0f + ox01; az = 1f + oz01; ya = y01; bxx = 1f + ox11; bzz = 1f + oz11; yb = y11;
                        edgeFlush = ox01 == 0f && oz01 == 0f && ox11 == 0f && oz11 == 0f; break;
                    default: // WEST (x = 0, outside -X): left is z=0, right is z=1
                        ax = 0f + ox00; az = 0f + oz00; ya = y00; bxx = 0f + ox01; bzz = 1f + oz01; yb = y01;
                        edgeFlush = ox00 == 0f && oz00 == 0f && ox01 == 0f && oz01 == 0f; break;
                }
                if (next == Cell.Wall && edgeFlush && ya <= 0.001f && yb <= 0.001f) continue;

                if (ya >= 0.999f && yb >= 0.999f) continue;

                int nt = 0;
                ts[nt++] = 0f;
                float dy = yb - ya;
                if (MathF.Abs(dy) > 1e-5f)
                {
                    float t0 = -ya / dy;
                    if (t0 > 0.001f && t0 < 0.999f) ts[nt++] = t0;
                    float t1 = (1f - ya) / dy;
                    if (t1 > 0.001f && t1 < 0.999f) ts[nt++] = t1;
                }
                ts[nt++] = 1f;
                Array.Sort(ts, 0, nt);

                byte faceIdx = (byte)(f.Index + 1);
                for (int k = 0; k + 1 < nt; k++)
                {
                    float ta = ts[k], tb = ts[k + 1];
                    if (tb - ta < 1e-4f) continue;
                    float yA = Math.Clamp(ya + dy * ta, 0f, 1f);
                    float yB = Math.Clamp(ya + dy * tb, 0f, 1f);
                    if (yA >= 0.999f && yB >= 0.999f) continue;

                    float xA = ax + (bxx - ax) * ta, zA = az + (bzz - az) * ta;
                    float xB = ax + (bxx - ax) * tb, zB = az + (bzz - az) * tb;
                    var sp = new[]
                    {
                        new Vec3f(xA, yA, zA),
                        new Vec3f(xB, yB, zB),
                        new Vec3f(xB, 1f, zB),
                        new Vec3f(xA, 1f, zA)
                    };
                    var sn = (sp[2] - sp[0]).Cross(sp[3] - sp[1]);
                    if (sn.Length() < 1e-4f) sn = new Vec3f(o.X, 0, o.Z);
                    var su = new[] { ta, tb, tb, ta };
                    var sv = new[] { yA, yB, 1f, 1f };
                    if (inWorld) PiecesUV(m, sp, sn, su, sv, tex, faceIdx);
                    else QuadUV(m, sp, new[] { sn, sn, sn, sn }, su, sv, tex, faceIdx);
                }
            }

            return m;
        }

        /// <summary>Smooth vertex normal for curved bilge surfaces by averaging surrounding column bottom slopes.</summary>
        static Vec3f SmoothBottomNormal(HullShape shape, int vx, int vz, Vec3f fallback)
        {
            float nx = 0, ny = 0, nz = 0;
            for (int a = -1; a <= 0; a++) for (int b = -1; b <= 0; b++)
            {
                int cx = vx + a, cz = vz + b;
                if (!shape.ColumnCorners(cx, cz, out float h00, out float h10, out float h01, out float h11)) continue;
                float gx = 0.5f * ((h10 - h00) + (h11 - h01));
                float gz = 0.5f * ((h01 - h00) + (h11 - h10));
                float len = MathF.Sqrt(gx * gx + 1f + gz * gz);
                nx += gx / len; ny -= 1f / len; nz += gz / len;
            }
            var n = new Vec3f(nx, ny, nz);
            return n.Length() > 1e-3f ? n : fallback;
        }

        /// <summary>
        /// For blocks that stand in the world. The game keeps only three corners of such a face and works out the fourth as if it were a parallelogram.
        /// A face with another shape is cut into small ones, each drawn from both of its ends, so that no gap is left and nothing sticks out by more than a pixel.
        /// </summary>
        static void Pieces(MeshData m, Vec3f[] p, Vec3f n, TextureAtlasPosition tex, byte face) =>
            PiecesUV(m, p, n, new[] { 0f, 1f, 1f, 0f }, new[] { 0f, 0f, 1f, 1f }, tex, face);

        static void PiecesUV(MeshData m, Vec3f[] p, Vec3f n, float[] u, float[] v, TextureAtlasPosition tex, byte face)
        {
            var off = p[0] - p[1] + p[2] - p[3]; float wrong = off.Length();
            if (wrong < .004f) { QuadUV(m, p, new[] { n, n, n, n }, u, v, tex, face); return; }
            int k = wrong < .3f ? 3 : 4;
            Vec3f At(float s, float t) => (p[0] * (1 - s) + p[1] * s) * (1 - t) + (p[3] * (1 - s) + p[2] * s) * t;
            float UAt(float s, float t) => (u[0] * (1 - s) + u[1] * s) * (1 - t) + (u[3] * (1 - s) + u[2] * s) * t;
            float VAt(float s, float t) => (v[0] * (1 - s) + v[1] * s) * (1 - t) + (v[3] * (1 - s) + v[2] * s) * t;
            var under = n * (.0015f / Math.Max(1e-5f, n.Length())); var all = new[] { n, n, n, n };
            for (int i = 0; i < k; i++) for (int j = 0; j < k; j++)
            {
                float s0 = i / (float)k, s1 = (i + 1) / (float)k, t0 = j / (float)k, t1 = (j + 1) / (float)k;
                Vec3f a = At(s0, t0), b = At(s1, t0), c = At(s1, t1), d = At(s0, t1);
                var qu = new[] { UAt(s0, t0), UAt(s1, t0), UAt(s1, t1), UAt(s0, t1) };
                var qv = new[] { VAt(s0, t0), VAt(s1, t0), VAt(s1, t1), VAt(s0, t1) };
                QuadUV(m, new[] { a, b, c, d }, all, qu, qv, tex, face);
                QuadUV(m, new[] { c - under, d - under, a - under, b - under }, all, new[] { qu[2], qu[3], qu[0], qu[1] }, new[] { qv[2], qv[3], qv[0], qv[1] }, tex, face);
            }
        }

        /// <summary>Corners run from bottom left anticlockwise; per-vertex (u, v) avoids texture skew on clipped hull trapezoids.</summary>
        public static void QuadUV(MeshData m, Vec3f[] p, Vec3f[] n, float[] u, float[] v, TextureAtlasPosition tex, byte face = 0, int glow = 0)
        {
            int at = m.VerticesCount;
            for (int i = 0; i < 4; i++)
            {
                float len = Math.Max(1e-5f, n[i].Length());
                m.AddVertexWithFlags(p[i].X, p[i].Y, p[i].Z, tex.x1 + (tex.x2 - tex.x1) * u[i], tex.y1 + (tex.y2 - tex.y1) * (1 - v[i]), ColorUtil.WhiteArgb, VertexFlags.PackNormal(n[i].X / len, n[i].Y / len, n[i].Z / len) | glow);
            }
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.AddIndex(at + i);
            m.AddTextureId(tex.atlasTextureId);
            m.AddXyzFace(face);
            m.AddColorMapIndex(0, 0);
            m.AddRenderPass(-1);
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
