using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// The shape of a balloon aloft, worked out from the blocks it was built of, and where its ropes run. Only sums, nothing of the game's drawing, so that it can be checked without the game.
    /// The cloth swells out between hoops of rope. From a girdle around its waist ropes lie on the cloth, leave it where a straight line to the hull just touches it, and run straight to the rail.
    /// </summary>
    public sealed class Envelope
    {
        public readonly struct Spot { public readonly Vec3f At, Out; public Spot(Vec3f at, Vec3f o) { At = at; Out = o; } }
        /// <summary>A rope as a line of points. The first <see cref="Lying"/> of them lie on the cloth, the others hang free.</summary>
        public sealed class Line { public List<Vec3f> At = new(); public int Lying; public float Thick; }

        public readonly List<Vec3f> At = new();
        public readonly List<(int A, int B, int C, int D, (int X, int Y, int Z) Cell, int Quarter)> Quads = new();
        public Vec3f[] Normals; public Vec3f Low, High; public bool AlongX;
        /// <summary>Where the hoops are, along the balloon, and how high the girdle is.</summary>
        public readonly List<float> Hoops = new(); public float Girdle;
        const float Apart = 2;

        public float Along(Vec3f p) => AlongX ? p.X : p.Z;
        public float Across(Vec3f p) => AlongX ? p.Z : p.X;
        public Vec3f Place(float along, float y, float across) => AlongX ? new Vec3f(along, y, across) : new Vec3f(across, y, along);

        public static Envelope Of(IReadOnlyCollection<(int X, int Y, int Z)> cells, Func<(int X, int Y, int Z), bool> cloth)
        {
            Envelope result = null;
            foreach (var step in Build(cells, cloth)) if (step != null) result = step;
            return result;
        }

        /// <summary>Cooperative frame-sliced version of <see cref="Of"/>: yields null between heavy geometry stages and the finished <see cref="Envelope"/> last (#38).</summary>
        public static IEnumerable<Envelope> Build(IReadOnlyCollection<(int X, int Y, int Z)> cells, Func<(int X, int Y, int Z), bool> cloth)
        {
            var e = new Envelope(); var space = cells as HashSet<(int X, int Y, int Z)> ?? new HashSet<(int X, int Y, int Z)>(cells); var at = e.At;
            var index = new Dictionary<(int, int, int), int>(); var quads = new List<(int A, int B, int C, int D, (int, int, int) Cell)>();
            int Point(int x, int y, int z) { if (index.TryGetValue((x, y, z), out int i)) return i; index[(x, y, z)] = i = at.Count; at.Add(new Vec3f(x / 2f, y / 2f, z / 2f)); return i; }
            foreach (var (x, y, z) in space)
            {
                if (!cloth((x, y, z))) continue;                                       // hot air at the open mouth of the bag: no cloth there
                foreach (var f in BlockFacing.ALLFACES)
                {
                    var o = f.Normali; if (space.Contains((x + o.X, y + o.Y, z + o.Z))) continue;
                    Vec3i u = f.Axis == EnumAxis.Y ? new Vec3i(1, 0, 0) : new Vec3i(o.Z, 0, -o.X), v = f.Axis == EnumAxis.Y ? new Vec3i(0, 0, -o.Y) : new Vec3i(0, 1, 0);
                    int P(int s, int t) => Point(2 * x + 1 + o.X + u.X * s + v.X * t, 2 * y + 1 + o.Y + u.Y * s + v.Y * t, 2 * z + 1 + o.Z + u.Z * s + v.Z * t);
                    quads.Add((P(-1, -1), P(1, -1), P(1, 1), P(-1, 1), (x, y, z)));
                }
            }
            if (quads.Count == 0) yield break;
            var lo = e.Low = Least(at); var hi = e.High = Most(at);
            var coarse = quads.Select(q => (q.A, q.B, q.C, q.D)).ToList();
            yield return null;
            Relax(at, coarse, 4);
            yield return null;
            Relax(at, coarse, 3);
            yield return null;

            // One finer level: every patch becomes four.
            var mids = new Dictionary<(int, int), int>();
            int Mid(int a, int b) { var k = a < b ? (a, b) : (b, a); if (mids.TryGetValue(k, out int i)) return i; mids[k] = i = at.Count; at.Add((at[a] + at[b]) * .5f); return i; }
            foreach (var (a, b, c, d, cell) in quads)
            {
                int ab = Mid(a, b), bc = Mid(b, c), cd = Mid(c, d), da = Mid(d, a), mid = at.Count; at.Add((at[a] + at[b] + at[c] + at[d]) * .25f);
                e.Quads.Add((a, ab, mid, da, cell, 0)); e.Quads.Add((ab, b, bc, mid, cell, 1)); e.Quads.Add((mid, bc, c, cd, cell, 2)); e.Quads.Add((da, mid, cd, d, cell, 3));
            }
            yield return null;
            var faces = e.Quads.Select(q => (q.A, q.B, q.C, q.D)).ToList();
            Relax(at, faces, 1);
            yield return null;
            Relax(at, faces, 1);
            yield return null;
            // Smoothing shrinks it; a full bag reaches as far as the blocks did.
            Vec3f l2 = Least(at), h2 = Most(at);
            for (int i = 0; i < at.Count; i++) at[i] = new Vec3f(Map(at[i].X, l2.X, h2.X, lo.X, hi.X), Map(at[i].Y, l2.Y, h2.Y, lo.Y, hi.Y), Map(at[i].Z, l2.Z, h2.Z, lo.Z, hi.Z));

            // Hoops every two blocks along its length, as many as fit between the ends, and the cloth swells out between them.
            e.AlongX = hi.X - lo.X >= hi.Z - lo.Z; float first = e.Along(lo), last = e.Along(hi), span = last - first; int n = Math.Max(1, (int)Math.Floor((span - 2) / Apart) + 1);
            float start = (first + last) / 2 - (n - 1) * Apart / 2; for (int i = 0; i < n; i++) e.Hoops.Add(start + i * Apart);
            e.Girdle = lo.Y + (hi.Y - lo.Y) * .47f;
            var normals = Upright(at, faces);
            for (int i = 0; i < at.Count; i++) { float s = GameMath.Sin(GameMath.PI * (e.Along(at[i]) - start) / Apart); at[i] = at[i] + normals[i] * (.12f * s * s); }
            yield return null;
            e.Normals = Upright(at, faces);
            yield return e;
        }

        /// <summary>Where a plane cuts the cloth: lines of points in order, evenly spaced. The plane is where f is nought.</summary>
        public List<List<Spot>> Cut(Func<Vec3f, float> f, float even = .4f, float low = float.MinValue, float high = float.MaxValue)
        {
            // Only the cloth between two places along the balloon is looked at, which for a hoop is hardly any of it.
            if (shelf == null) { shelf = new List<int>[(int)Math.Ceiling(Along(High) - Along(Low)) + 3]; for (int i = 0; i < Quads.Count; i++) (shelf[Shelf(Along(At[Quads[i].A]))] ??= new()).Add(i); side = new float[At.Count]; when = new int[At.Count]; }
            turn++; float Side(int i) { if (when[i] == turn) return side[i]; float v = f(At[i]); when[i] = turn; return side[i] = Math.Abs(v) < 1e-5f ? 1e-5f : v; }
            var spots = new List<Spot>(); var next = new List<(int A, int B)>(); var index = new Dictionary<(int, int), int>(); var tri = new int[3]; var pair = new int[2];
            int On(int a, int b)
            {
                var k = a < b ? (a, b) : (b, a); if (index.TryGetValue(k, out int i)) return i;
                float t = side[a] / (side[a] - side[b]); index[k] = i = spots.Count; spots.Add(new Spot(At[a] + (At[b] - At[a]) * t, Normals[a] + (Normals[b] - Normals[a]) * t)); next.Add((-1, -1)); return i;
            }
            void Link(int a, int b) { var p = next[a]; if (p.A < 0) next[a] = (b, p.B); else if (p.B < 0) next[a] = (p.A, b); }
            int s1 = high == float.MaxValue ? shelf.Length - 1 : Shelf(high + 1); for (int sh = low == float.MinValue ? 0 : Shelf(low - 1); sh <= s1; sh++) if (shelf[sh] is { } here) foreach (int qi in here)
            {
                var q = Quads[qi]; bool a = Side(q.A) > 0, b = Side(q.B) > 0, c = Side(q.C) > 0, d = Side(q.D) > 0; if (a == b && b == c && c == d) continue;
                for (int h = 0; h < 2; h++)
                {
                    tri[0] = q.A; tri[1] = h == 0 ? q.B : q.C; tri[2] = h == 0 ? q.C : q.D; int n = 0;
                    for (int k = 0; k < 3; k++) { int s = tri[k], t = tri[(k + 1) % 3]; if (side[s] > 0 != side[t] > 0) pair[n++] = On(s, t); }
                    if (n == 2 && pair[0] != pair[1]) { Link(pair[0], pair[1]); Link(pair[1], pair[0]); }
                }
            }
            var seen = new bool[spots.Count]; var all = new List<List<Spot>>();
            for (int round = 0; round < 2; round++)                                     // open lines from one of their ends first, then the closed ones
                for (int i = 0; i < spots.Count; i++)
                {
                    if (seen[i] || round == 0 && next[i].B >= 0) continue;
                    var line = new List<Spot>(); int at = i, from = -1; while (at >= 0 && !seen[at]) { seen[at] = true; line.Add(spots[at]); int to = next[at].A == from ? next[at].B : next[at].A; from = at; at = to; }
                    bool closed = round == 1; if (line.Count < 4) continue; if (closed) line.Add(line[0]);
                    all.Add(Even(line, even, closed));
                }
            return all;
        }

        List<int>[] shelf; float[] side; int[] when; int turn; List<List<Spot>>[] hoops;
        int Shelf(float along) => GameMath.Clamp((int)Math.Floor(along - Along(Low)) + 1, 0, shelf.Length - 1);
        List<List<Spot>> Hoop(int i) => (hoops ??= new List<List<Spot>>[Hoops.Count])[i] ??= Cut(p => Along(p) - Hoops[i], .4f, Hoops[i], Hoops[i]);

        static List<Spot> Even(List<Spot> line, float step, bool closed)
        {
            float len = 0; for (int i = 1; i < line.Count; i++) len += line[i].At.DistanceTo(line[i - 1].At);
            int n = Math.Max(closed ? 32 : 4, (int)Math.Round(len / step)); var got = new List<Spot>(n + 1); float gone = 0; int k = 1;
            for (int i = 0; i <= n; i++)
            {
                float want = len * i / n; float d = line[k].At.DistanceTo(line[k - 1].At);
                while (k < line.Count - 1 && gone + d < want) { gone += d; k++; d = line[k].At.DistanceTo(line[k - 1].At); }
                float t = d < 1e-6f ? 0 : GameMath.Clamp((want - gone) / d, 0, 1); got.Add(new Spot(line[k - 1].At + (line[k].At - line[k - 1].At) * t, line[k - 1].Out + (line[k].Out - line[k - 1].Out) * t));
            }
            for (int round = 0; round < 5; round++)                                     // a rope under load lies smoother than the cloth beneath it
            {
                var was = got.ToArray(); int m = was.Length;
                for (int i = 0; i < m; i++)
                {
                    if (!closed && (i == 0 || i == m - 1)) continue;
                    var a = was[i == 0 ? m - 2 : i - 1]; var b = was[i == m - 1 ? 1 : i + 1]; got[i] = new Spot(was[i].At * .5f + (a.At + b.At) * .25f, was[i].Out * .5f + (a.Out + b.Out) * .25f);
                }
            }
            for (int i = 0; i < got.Count; i++) { var o = got[i].Out; if (o.Length() > 1e-6f) o.Normalize(); got[i] = new Spot(got[i].At, o); }
            return got;
        }

        /// <summary>The net: a hoop at every two blocks and the girdle.</summary>
        public List<Line> Net()
        {
            var all = new List<Line>();
            for (int i = 0; i < Hoops.Count; i++) foreach (var l in Hoop(i)) all.Add(new Line { At = l.Select(s => s.At + s.Out * .03f).ToList(), Lying = l.Count, Thick = .08f });
            foreach (var l in Cut(p => p.Y - Girdle)) all.Add(new Line { At = l.Select(s => s.At + s.Out * .035f).ToList(), Lying = l.Count, Thick = .11f });
            return all;
        }

        /// <summary>The ropes that carry the hull. The rail is given for each side as places along it, with how far out and how high it is there. Wood says where on such a block there is some to screw a hook into.</summary>
        public List<Line> Shrouds(IReadOnlyDictionary<(int Along, int Side), (int Out, int Top)> rail, System.Func<float, int, int, (float Along, float Across)> wood = null)
        {
            var all = new List<Line>(); if (rail.Count == 0 || Hoops.Count == 0) return all; float centre = (Across(Low) + Across(High)) / 2;
            foreach (int side in new[] { -1, 1 })
            {
                var spots = rail.Keys.Where(k => k.Side == side).Select(k => k.Along).OrderBy(a => a).ToList(); if (spots.Count == 0) continue;
                // A balloon longer than its hull fans its ropes out along the whole rail; over a longer hull they hang straight down.
                float r0 = spots[0] + .5f, r1 = spots[^1] + .5f, h0 = Hoops[0], h1 = Hoops[^1]; bool fan = h0 < r0 || h1 > r1;
                float from = fan ? Math.Max(r0, h0) : h0, to = fan ? Math.Min(r1, h1) : h1; if (to < from) (from, to) = (r0, r1);
                for (int i = 0; i < Hoops.Count; i++)
                {
                    float c = Hoops[i];
                    float r = h1 - h0 < .01f ? GameMath.Clamp(c, r0, r1) : from + (to - from) * (c - h0) / (h1 - h0); int near = spots.OrderBy(a => Math.Abs(a + .5f - r)).First(); var (o, top) = rail[(near, side)];
                    var (fa, fo) = wood?.Invoke(r, near, side) ?? (r, o + .5f + side * .3f); var foot = Place(fa, top + 1, fo);
                    // The knot: where this hoop crosses the girdle on this side.
                    Spot knot = default; float best = float.MaxValue;
                    foreach (var l in Hoop(i)) foreach (var s in l) { float out_ = (Across(s.At) - centre) * side; if (out_ < 0) continue; float d = Math.Abs(s.At.Y - Girdle) - out_ * .01f; if (d < best) { best = d; knot = s; } }
                    if (knot.At == null || knot.At.Y <= foot.Y + .5f || knot.At.DistanceTo(foot) > 64) continue;
                    var line = Shroud(knot, foot, side, centre); if (line != null) all.Add(line);
                }
            }
            return all;
        }

        Line Shroud(Spot knot, Vec3f foot, int side, float centre)
        {
            // Everything lies in the plane through the knot, the foot and straight across the ship.
            float slope = (Along(foot) - Along(knot.At)) / (foot.Y - knot.At.Y), a0 = Along(knot.At), y0 = knot.At.Y; List<Spot> chain = null; int at = 0; float near = 1.5f;
            float a1 = Along(foot); foreach (var l in Cut(p => Along(p) - a0 - slope * (p.Y - y0), .25f, Math.Min(a0, a1), Math.Max(a0, a1))) for (int i = 0; i < l.Count; i++) { float d = l[i].At.DistanceTo(knot.At); if (d < near) { near = d; chain = l; at = i; } }
            var line = new Line { Thick = .06f }; line.At.Add(knot.At + knot.Out * .05f);
            if (chain != null)
            {
                int n = chain.Count; bool closed = chain[0].At.DistanceTo(chain[n - 1].At) < .01f; int Step(int i, int by) { i += by; if (closed) return GameMath.Mod(i, n - 1); return i < 0 || i >= n ? -1 : i; }
                int a = Step(at, 3), b = Step(at, -3); int by = b < 0 || a >= 0 && chain[a].At.Y < chain[b].At.Y ? 1 : -1;
                double Lean(Vec3f p) => Math.Atan2((Across(p) - Across(foot)) * side, p.Y - foot.Y);
                var down = new List<Vec3f>(); double most = Lean(line.At[0]); int last = -1;
                for (int i = Step(at, by), k = 0; i >= 0 && k < n; i = Step(i, by), k++)
                {
                    var p = chain[i].At + chain[i].Out * .05f; if ((Across(p) - centre) * side < 0 || p.Y < foot.Y) break; if (p.Y > line.At[0].Y - .1f) { if (down.Count > 0) break; continue; }
                    down.Add(p); double lean = Lean(p); if (lean >= most) { most = lean; last = down.Count - 1; }
                }
                for (int i = 0; i <= last; i++) line.At.Add(down[i]);
            }
            line.Lying = line.At.Count; line.At.Add(foot); return line;
        }

        /// <summary>How the bag looks when it is not full: the cloth a little narrower and lower, the free ropes sagging.</summary>
        public Line Slack(Line l, float full)
        {
            var mid = (Low + High) * .5f; float wide = .965f + .035f * full, high = .93f + .07f * full; Vec3f Sunk(Vec3f p) => new(mid.X + (p.X - mid.X) * wide, Low.Y + (p.Y - Low.Y) * high, mid.Z + (p.Z - mid.Z) * wide);
            var got = new Line { Thick = l.Thick, Lying = l.Lying }; for (int i = 0; i < l.Lying; i++) got.At.Add(Sunk(l.At[i]));
            if (l.Lying == l.At.Count) return got;
            Vec3f a = got.At[^1], b = l.At[^1]; float fall = a.Y - b.Y, flat = (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)), sag = (1 - full) * Math.Min(.14f * flat, .16f * fall);
            int n = sag < .05f ? 1 : 12; for (int i = 1; i <= n; i++) { float t = i / (float)n; var p = a + (b - a) * t; p.Y -= 4 * t * (1 - t) * sag; got.At.Add(p); }
            return got;
        }

        static float Map(float v, float a, float b, float c, float d) => b - a < 1e-4f ? v : c + (v - a) / (b - a) * (d - c);
        static Vec3f Least(List<Vec3f> p) => new(p.Min(q => q.X), p.Min(q => q.Y), p.Min(q => q.Z));
        static Vec3f Most(List<Vec3f> p) => new(p.Max(q => q.X), p.Max(q => q.Y), p.Max(q => q.Z));

        static void Relax(List<Vec3f> at, List<(int A, int B, int C, int D)> quads, int rounds)
        {
            for (int r = 0; r < rounds; r++)
            {
                var sum = new Vec3f[at.Count]; var n = new int[at.Count];
                void Add(int a, int b) { sum[a] = (sum[a] ?? new Vec3f()) + at[b]; n[a]++; }
                foreach (var q in quads) { Add(q.A, q.B); Add(q.B, q.C); Add(q.C, q.D); Add(q.D, q.A); Add(q.B, q.A); Add(q.C, q.B); Add(q.D, q.C); Add(q.A, q.D); }
                for (int i = 0; i < at.Count; i++) if (n[i] > 0) at[i] = at[i] * .45f + sum[i] * (.55f / n[i]);
            }
        }

        static Vec3f[] Upright(List<Vec3f> at, List<(int A, int B, int C, int D)> quads)
        {
            var n = new Vec3f[at.Count];
            foreach (var (a, b, c, d) in quads) { var f = (at[c] - at[a]).Cross(at[d] - at[b]); foreach (int i in new[] { a, b, c, d }) n[i] = (n[i] ?? new Vec3f()) + f; }
            for (int i = 0; i < n.Length; i++) { n[i] ??= new Vec3f(0, 1, 0); if (n[i].Length() > 1e-6f) n[i].Normalize(); }
            return n;
        }
    }
}
