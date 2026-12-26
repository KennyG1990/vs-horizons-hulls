using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using HorizonsHulls;
using Vintagestory.API.MathTools;

static class Paper
{
    static int bad; static void Check(string what, bool ok, FormattableString how) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}: {FormattableString.Invariant(how)}"); if (!ok) bad++; }

    static HashSet<(int, int, int)> Egg(double a, double b, double c, int open, Func<int, int, int, bool> also = null)
    {
        var s = new HashSet<(int, int, int)>(); int A = (int)Math.Ceiling(a) + 1, B = (int)Math.Ceiling(b) + 1, C = (int)Math.Ceiling(c) + 1;
        for (int x = -A; x <= A; x++) for (int y = -B; y <= B; y++) for (int z = -C; z <= C; z++) if (x * x / (a * a) + y * y / (b * b) + z * z / (c * c) <= 1 || also != null && also(x, y, z)) s.Add((x, y + 40, z)); return s;
    }

    static double Turn(Vec3f a, Vec3f b, Vec3f c) { Vec3f u = b - a, v = c - b; return Math.Acos(Math.Clamp(u.Dot(v) / Math.Max(1e-9, u.Length() * v.Length()), -1, 1)) * 57.29578; }

    static bool Hits(Vec3f o, Vec3f d, Vec3f a, Vec3f b, Vec3f c)
    {
        Vec3f e = b - a, f = c - a, p = d.Cross(f); float det = e.Dot(p); if (Math.Abs(det) < 1e-9f) return false; var t = o - a; float u = t.Dot(p) / det; if (u < 0 || u > 1) return false;
        var q = t.Cross(e); float v = d.Dot(q) / det; if (v < 0 || u + v > 1) return false; float w = f.Dot(q) / det; return w > 0 && w < 1;
    }

    static int Main(string[] arg)
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        var all = new (string Name, HashSet<(int, int, int)> Space, int Half, int Wide, int Deck, int Off)[]
        {
            ("big", Egg(23, 10.5, 10.5, 0), 8, 3, 20, 0),
            ("small-round", Egg(4.2, 4.6, 4.2, 0), 2, 2, 28, 0),
            ("long-thin", Egg(30, 4.6, 4.6, 0), 10, 3, 27, 0),
            ("lopsided", Egg(13, 7, 7, 0, (x, y, z) => (x - 6) * (x - 6) / 36.0 + (y - 3) * (y - 3) / 49.0 + (z - 6) * (z - 6) / 36.0 <= 1), 6, 3, 24, -3),
            ("over-long-hull", Egg(9, 6, 6, 0), 20, 5, 28, 0),
        };
        foreach (var (name, space, half, wide, deck, off) in all.Take(1).Concat(all))
        {
            int low = space.Min(c => c.Item2); bool Cloth((int X, int Y, int Z) c) => c.Y > low;
            var clock = Stopwatch.StartNew(); var e = Envelope.Of(space, Cloth); double shape = clock.Elapsed.TotalMilliseconds;
            var rail = new Dictionary<(int, int), (int, int)>(); for (int x = -half; x <= half; x++) { rail[(x + off, -1)] = (-wide, deck); rail[(x + off, 1)] = (wide, deck); }
            clock.Restart(); var net = e.Net(); var ropes = e.Shrouds(rail); double lines = clock.Elapsed.TotalMilliseconds;
            Console.WriteLine($"---- {name}: {space.Count} cells, {e.Quads.Count} pieces of cloth, {net.Count} lines in the net, {ropes.Count} ropes to the hull, {shape:0} ms for the cloth, {lines:0} ms for the ropes");
            Check("every hoop has a rope on each side", ropes.Count >= e.Hoops.Count * 2 - 2, $"{ropes.Count} for {e.Hoops.Count} hoops");
            double sharp = 0, leave = 0; string where = ""; foreach (var l in net) for (int i = 1; i < l.At.Count - 1; i++) { double t = Turn(l.At[i - 1], l.At[i], l.At[i + 1]); if (t > sharp) { sharp = t; where = $"{l.At[i]}, point {i} of {l.At.Count}, {l.At[i].DistanceTo(l.At[i - 1]):0.00} and {l.At[i].DistanceTo(l.At[i + 1]):0.00} long, closed {l.At[0].DistanceTo(l.At[^1]) < .01f}"; } }
            Check("the net bends like a rope, also around a pointed nose", sharp < 30, $"{sharp:0.0} degrees at most from piece to piece, at {where}");
            double zig = 0; foreach (var l in net) { Vec3f before = null; for (int i = 1; i < l.At.Count - 1; i++) { var bend = (l.At[i] - l.At[i - 1]).Normalize().Cross((l.At[i + 1] - l.At[i]).Normalize()); if (before != null && bend.Dot(before) < 0) zig = Math.Max(zig, Math.Min(bend.Length(), before.Length()) * 57.29578); before = bend; } }
            Check("and never zigzags", zig < 3, $"{zig:0.0} degrees back and forth at most");
            Vec3f worst = null; foreach (var l in ropes) if (l.Lying > 1) { double t = Turn(l.At[l.Lying - 2], l.At[l.Lying - 1], l.At[l.Lying]); if (t > leave) { leave = t; worst = l.At[l.Lying - 1]; } }
            Check("a rope leaves the cloth without a corner", leave < 10, $"{leave:0.0} degrees at most, at {worst}, {ropes.Count(l => l.Lying == 1)} of {ropes.Count} leave at the girdle");
            foreach (float full in new[] { 1f, 0f })
            {
                int through = 0; double deep = 0; foreach (var r in ropes)
                {
                    var l = e.Slack(r, full); var at = full == 1 ? e.At : null; if (at == null) { var m = (e.Low + e.High) * .5f; at = e.At.Select(p => new Vec3f(m.X + (p.X - m.X) * .965f, e.Low.Y + (p.Y - e.Low.Y) * .93f, m.Z + (p.Z - m.Z) * .965f)).ToList(); }
                    bool hit = false; for (int i = l.Lying - 1; i < l.At.Count - 1 && !hit; i++) { Vec3f o = l.At[i], d = l.At[i + 1] - o; if (i == l.Lying - 1) { o = o + d * (.3f / Math.Max(.3f, d.Length())); d = l.At[i + 1] - o; } foreach (var q in e.Quads) if (Hits(o, d, at[q.A], at[q.B], at[q.C]) || Hits(o, d, at[q.A], at[q.C], at[q.D])) { hit = true; deep = Math.Max(deep, o.DistanceTo(l.At[^1])); break; } }
                    if (hit) through++;
                }
                Check(full == 1 ? "no free rope passes through the cloth" : "nor when the bag is limp", through == 0, $"{through} of {ropes.Count}, farthest {deep:0.0} from the hull");
            }
            double lift = ropes.Max(l => l.At[l.Lying - 1].DistanceTo(l.At[^1])), sag = ropes.Max(l => { var s = e.Slack(l, 0); double most = 0; Vec3f a = s.At[s.Lying - 1], b = s.At[^1]; for (int i = s.Lying; i < s.At.Count - 1; i++) { float t = (i - s.Lying + 1) / (float)(s.At.Count - s.Lying); most = Math.Max(most, a.Y + (b.Y - a.Y) * t - s.At[i].Y); } return most; });
            Check("slack ropes sag and stay above the rail", (sag > .3 || name.StartsWith("small") || name.StartsWith("over")) && ropes.All(l => e.Slack(l, 0).At.All(p => p.Y >= deck + .99f)), $"{sag:0.0} blocks at most, longest free rope {lift:0.0}");
            string Pts(IEnumerable<Vec3f> l) => "[" + string.Join(",", l.Select(p => FormattableString.Invariant($"[{p.X:0.00},{p.Y:0.00},{p.Z:0.00}]"))) + "]"; string Lines(IEnumerable<Envelope.Line> l) => "[" + string.Join(",", l.Select(q => Pts(q.At))) + "]";
            File.WriteAllText(Path.Combine(arg[0], name + ".json"), "{\"at\":" + Pts(e.At) + ",\"quads\":[" + string.Join(",", e.Quads.Select(q => $"[{q.A},{q.B},{q.C},{q.D}]")) + "],\"net\":" + Lines(net) + ",\"shrouds\":" + Lines(ropes) + ",\"slack\":" + Lines(ropes.Select(l => e.Slack(l, 0))) + "}");
        }
        Console.WriteLine(bad == 0 ? "ALL WELL" : $"{bad} FAILED"); return bad == 0 ? 0 : 1;
    }
}
