using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>The rigging manual in the handbook, sentence by sentence: whoever learns it there must be able to trust it anywhere. Real blocks, real coils, and the sums of the trade beside them.</summary>
    public sealed partial class Robot
    {
        ISubGridBody Load(Vec3d at, params (int X, int Y, int Z, string Code)[] blocks) { var b = atlas.CreateBody("load", at); foreach (var (x, y, z, code) in blocks) b.SetBlock(x, y, z, "game:" + code); return b; }
        static (int, int, int, string)[] Raft(int nx, int nz, System.Func<int, int, string> of) => (from x in Enumerable.Range(0, nx) from z in Enumerable.Range(0, nz) select (x, 0, z, of(x, z))).ToArray();
        RopeSpec Coil(string m, int strands = 1) { var c = (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m)); return c.SpecOf(c.Roll(20, strands)); }

        /// <summary>Ropes from one point in the world to places on a load, each as long as it is told to be, with the load where they are just tight.</summary>
        List<IRope> Hang(ISubGridBody b, Vec3d hook, BlockPos beam, Vec3d under, RopeSpec spec, params (Vec3d At, double Length)[] legs)
        {
            Place(b, b.Position + (hook - b.LocalToWorld(under)));
            return legs.Select(l => atlas.AddRope(spec, RopeEnd.ToWorld(hook, beam), RopeEnd.ToBody(b.Id, l.At, b.GetBlockPositions().OrderBy(q => Mid(q).SquareDistanceTo(l.At)).First()), l.Length, l.Length, new[] { hook, b.LocalToWorld(l.At) })).ToList();
        }

        IEnumerable<double> Rigging()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var beam = Stone(40, 34, 0); Vec3d hook = Mid(beam, -.02), far = At(40, 0).ToVec3d().Add(0, 16, 0); string plank = "planks-aged-ud", stone = "rock-granite";
            double Hold(double sec, System.Func<double> what) { double sum = 0; int n = 0; Run(sec, () => { sum += what(); n++; }); return sum / n; }
            {   // what blocks weigh: the table in the manual
                var said = new List<string>(); foreach (string code in new[] { plank, "log-placed-oak-ud", stone, "rock-limestone", "soil-medium-none", "sand-granite", "gravel-granite", "ingotpile", "metalblock-new-plain-iron", "metalblock-new-plain-copper", "metalblock-new-plain-lead", "glacierice", "hay-normal-ud", "claybricks-good-fire", "cokeovendoor-closed-north" }) { if (sapi.World.GetBlock(new AssetLocation("game:" + code)) == null) { said.Add($"no {code}"); continue; } var b = Load(far, (0, 0, 0, code), (0, 1, 0, stone)); double two = b.Mass; b.SetBlock(0, 0, 0, null); said.Add($"{code} {two - b.Mass:0}"); atlas.RemoveBody(b.Id); }
                Log($"kilograms: {string.Join(", ", said)}"); yield return .05;
            }
            {   // legs and angles
                bool good = true; var said = new List<string>(); foreach (double deg in new[] { 75.0, 60, 45, 30 })
                {
                    var b = Load(far, Raft(5, 5, (x, z) => plank)); double r = 2.5 * Math.Sqrt(2), high = r * Math.Tan(deg * GameMath.DEG2RAD), len = r / Math.Cos(deg * GameMath.DEG2RAD); var legs = Hang(b, hook, beam, new Vec3d(2.5, 1 + high, 2.5), Coil("steel"), new[] { (0, 0), (5, 0), (5, 5), (0, 5) }.Select(c => (new Vec3d(c.Item1, 1, c.Item2), len)).ToArray());
                    Run(14); double pull = Hold(2, () => legs.Average(l => l.Tension)) / 9810, now = Math.Atan2(hook.Y - b.LocalToWorld(new Vec3d(2.5, 1, 2.5)).Y, r), book = (b.Mass / 4 / Math.Sin(now) + len * legs[0].Spec.KgPerBlock * Math.Sin(now)) / 1000; good &= Math.Abs(pull / book - 1) < .03; said.Add($"{now * GameMath.RAD2DEG:0.0} degrees {pull:0.000} ({book:0.000})"); Clear(); yield return .05;
                }
                Check("the flatter the ropes, the harder they pull, by the sum in the manual", good, $"tons a rope: {string.Join(", ", said)}");
            }
            {   // four legs, two of them a little long: chain hardly stretches, rope does
                double[] Four(string what) { var b = Load(far, Raft(3, 3, (x, z) => plank)); double r = 1.5 * Math.Sqrt(2), len = 2 * r, high = r * Math.Tan(60 * GameMath.DEG2RAD); var legs = Hang(b, hook, beam, new Vec3d(1.5, 1 + high, 1.5), Coil(what), (new Vec3d(0, 1, 0), len), (new Vec3d(3, 1, 0), len + .1), (new Vec3d(3, 1, 3), len), (new Vec3d(0, 1, 3), len + .1)); Run(16); var t = legs.Select(l => l.Tension / 9810).ToArray(); Log($"  {what}: {string.Join(", ", legs.Select(l => $"{l.Length:0.000} long, {hook.DistanceTo(b.LocalToWorld(l.B.At)):0.000} apart, {l.Tension / 9810:0.00} t"))}, tilt {Tilt(b):0.0}"); Clear(); return t; }
                var chain = Four("steel"); yield return .05; var rope = Four("flax"); double Share(double[] t) => (t[0] + t[2]) / t.Sum(); string Say(double[] t) => string.Join(" ", t.Select(x => x.ToString("0.00")));
                Check("of four chains the two shorter ones carry it all, and ropes, which stretch, share a little", Share(chain) > .97 && Share(rope) > .6 && Share(rope) < .9, $"5.4 tons, two legs .1 blocks longer: chains {Say(chain)}, flax {Say(rope)}"); yield return .05;
            }
            {   // the heavy end: hangs crooked until its weight is under the hook, by the angle that follows; ropes measured to the point above the weight bring it level, and the pulls are those of the two-leg sum
                (int, int, int, string)[] skew = Raft(7, 1, (x, z) => x == 0 ? stone : plank); double high = 5; var b = Load(far, skew); var com = b.LocalCenterOfMass; double off = 3.5 - com.X, even = Math.Sqrt(3.5 * 3.5 + high * high);
                var at = new[] { new Vec3d(0, 1, .5), new Vec3d(7, 1, .5) }; var legs = Hang(b, hook, beam, new Vec3d(3.5, 1 + high, .5), Coil("steel"), (at[0], even), (at[1], even)); b.SetBlock(0, 0, 0, "game:" + stone); Run(60); double tilt = Tilt(b), book = Math.Atan2(off, 1 + high - com.Y) * GameMath.RAD2DEG;
                Check("a load with a heavy end hangs crooked until its weight is under the hook", Math.Abs(tilt - book) < 1.2 && Math.Abs(b.Position.X - hook.X) < .1, $"{tilt:0.0} degrees, the sum says {book:0.0}; its weight is {off:0.00} blocks from the middle and hangs {Math.Abs(b.Position.X - hook.X):0.00} beside the hook"); Clear(); yield return .05;
                b = Load(far, skew); double d1 = com.X, d2 = 7 - com.X, l1 = Math.Sqrt(d1 * d1 + high * high), l2 = Math.Sqrt(d2 * d2 + high * high); legs = Hang(b, hook, beam, new Vec3d(com.X, 1 + high, .5), Coil("steel"), (at[0], l1), (at[1], l2)); Run(30);
                double t1 = Hold(2, () => legs[0].Tension) / 9810, t2 = legs[1].Tension / 9810, w = b.Mass / 1000, b1 = w * d2 * l1 / (high * 7), b2 = w * d1 * l2 / (high * 7);
                Check("with the ropes measured to the point above its weight it hangs level", Tilt(b) < 1, $"{Tilt(b):0.0} degrees, ropes {l1:0.00} and {l2:0.00} long");
                Check("and the rope at the heavy end pulls harder, by the sum for unequal ropes", Math.Abs(t1 / b1 - 1) < .04 && Math.Abs(t2 / b2 - 1) < .06 && t1 > t2, $"{t1:0.00} and {t2:0.00} tons, the sum says {b1:0.00} and {b2:0.00}, load {w:0.0} tons"); Clear(); yield return .05;
            }
            {   // tied low, it turns over
                var tall = new[] { (0, 0, 0, plank), (0, 1, 0, plank), (0, 2, 0, plank), (0, 3, 0, stone) }; double Turned(double y) { var b = Load(far, tall); var legs = Hang(b, hook, beam, new Vec3d(.5, 8, .5), Coil("steel"), (new Vec3d(0, y, .5), new Vec3d(.5, 8, .5).DistanceTo(new Vec3d(0, y, .5)) + .02), (new Vec3d(1, y, .5), new Vec3d(.5, 8, .5).DistanceTo(new Vec3d(1, y, .5)) + .02)); Run(.2); b.AddImpulse(new Vec3d(b.Mass * .1, 0, b.Mass * .3), b.LocalToWorld(new Vec3d(.5, 4, .5))); Run(40); double t = Tilt(b); Clear(); return t; }
                double low = Turned(.98), top = Turned(3.98); Check("tied below its weight a load turns over, tied above it stays upright", low > 90 && top < 5, $"tied at the foot it leans {low:0} degrees, at the top {top:0.0}"); yield return .05;
            }
            {   // under the load and back up to the hook: one rope in the middle of something long slides out, two hold it
                double weighs = 0; double Under(double[] at, out bool held, out double lean) { var b = Load(far, Raft(1, 5, (x, z) => plank)); double high = 5; weighs = b.Mass / 1000; Place(b, b.Position + (hook - b.LocalToWorld(new Vec3d(.5, 1 + high, 2.5)))); var all = new List<IRope>(); foreach (double z in at) { var way = new[] { hook, b.LocalToWorld(new Vec3d(-.06, 1.06, z)), b.LocalToWorld(new Vec3d(-.06, -.06, z)), b.LocalToWorld(new Vec3d(1.06, -.06, z)), b.LocalToWorld(new Vec3d(1.06, 1.06, z)), hook }; double led = 0; for (int i = 1; i < way.Length; i++) led += way[i].DistanceTo(way[i - 1]); all.Add(atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(hook, beam), RopeEnd.ToWorld(hook, beam), led, led, way)); }
                    double y0 = b.Position.Y; Run(3); b.AddImpulse(new Vec3d(0, b.Mass * .15, 0), b.LocalToWorld(new Vec3d(.5, 1, 4.5))); Run(40); held = y0 - b.Position.Y < 1; lean = Tilt(b); double pull = Hold(2, () => all.Average(r => r.Tension)) / 9810; Clear(); return pull; }
                double one = Under(new[] { 1.8 }, out bool stays, out double slope); yield return .05; double two = Under(new[] { 1.0, 4 }, out bool both, out double lean), book = weighs / 4.0 / (5.5 / Math.Sqrt(5.5 * 5.5 + 1.5 * 1.5 + .25));
                Check("two ropes under a long load carry it with four parts, a single one beside the middle tips it out", (!stays || slope > 15) && both && lean < 8 && Math.Abs(two / book - 1) < .15, $"one {(stays ? $"holds it, leaning {slope:0}" : "lost it")}; two {(both ? "hold" : "slid out")}, {two:0.00} tons in each part (the sum says {book:0.00}) of {weighs:0.0} tons, leaning {lean:0.0}"); yield return .05;
            }
            {   // slack: what falls into its rope is many times as heavy
                double len = 10; string Fall(double kg, out bool held, out double most, out double worst) { var b = Load(far, (0, 0, 0, plank)); var spec = Coil("flax"); double k = spec.Breaks / (spec.Stretch * len), w = b.Mass * G; double slack = kg; var top = new Vec3d(.5, 1, .5); Place(b, b.Position + (hook.AddCopy(0, -len + slack, 0) - b.LocalToWorld(top))); var way = new[] { hook, hook.AddCopy(slack * .5, -len * .5, 0), b.LocalToWorld(top) }; var r = atlas.AddRope(spec, RopeEnd.ToWorld(hook, beam), RopeEnd.ToBody(b.Id, top, new BlockPos(0, 0, 0, 0)), len, len, way); double peak = 0, v = 0, acc = 0; Run(4, () => { double now = b.LinearVelocity.Y; acc = Math.Max(acc, (now - v) / .05 + G); v = now; peak = Math.Max(peak, r.Tension); }); held = atlas.Ropes.Contains(r) && r.A.Tie == RopeTie.World && r.B.Tie == RopeTie.Body; most = acc / G; double book = worst = 1 + Math.Sqrt(1 + 2 * slack * k / w); Clear(); return $"{slack:0.0} blocks of slack: {most:0.0} times its weight (the sum says {book:0.0}), {(held ? "held" : "broke")}"; }
                var said = new List<string>(); bool good = true; double before = 0; foreach (double s in new[] { 0.0, .5, 1, 2 }) { said.Add(Fall(s, out bool held, out double most, out double worst)); good &= most > before && most > .45 * worst && most < 1.1 * worst; before = most; } Check("slack makes a load many times as heavy", good && before > 4, $"{string.Join("; ", said)}"); yield return .05;
            }
            {   // light things trail, heavy ones hang
                var box = (from x in Enumerable.Range(0, 3) from y in Enumerable.Range(0, 3) from z in Enumerable.Range(0, 3) where x is 0 or 2 || y is 0 or 2 || z is 0 or 2 select (x, y, z, plank)).ToArray(); var said = new List<string>(); double[,] lean = new double[2, 5], sway = new double[2, 5]; bool books = true;
                for (int i = 0; i < 2; i++) for (int v = 1; v <= 4; v++)
                {
                    var b = i == 0 ? Load(far, (0, 0, 0, stone)) : Load(far, box.Select(q => (q.x, q.y, q.z, "linen-normal-down")).ToArray()); double top = i == 0 ? 1 : 3, mid = top / 2; int wind = v * 2; Hang(b, hook, beam, new Vec3d(mid, top + 10, mid), Coil("steel"), (new Vec3d(mid, top, mid), 10)); Blow(_ => new Vec3d(wind, 0, 0)); Run(50);
                    double lo = 99, hi = -99, drag = 0; lean[i, v] = Hold(20, () => { double a = Math.Atan2(b.Position.X - hook.X, hook.Y - b.Position.Y) * GameMath.RAD2DEG; lo = Math.Min(lo, a); hi = Math.Max(hi, a); return a; }); sway[i, v] = hi - lo; drag = Hold(2, () => b.Drag.X); books &= Math.Abs(lean[i, v] - Math.Atan2(drag, b.Mass * G) * GameMath.RAD2DEG) < 6 || sway[i, v] > 8;
                    said.Add($"{(i == 0 ? "stone" : "box of cloth")} {b.Mass / 1000:0.0} t at {wind} blocks a second trails {lean[i, v]:0} degrees, sways {sway[i, v]:0.0}, pressed by {drag / 9810:0.0} t"); Blow(_ => new Vec3d()); Clear(); yield return .05;
                }
                Check("a large light load trails far behind, a small heavy one hangs almost straight down", lean[0, 1] < 4 && lean[1, 1] > 2 * lean[0, 1] && books, $"{string.Join("; ", said)}");
            }
            sapi.World.BlockAccessor.SetBlock(0, beam); Clear(); yield return .1;
        }
    }
}
