using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>How evenly a ship moves on the screen, frame by frame: in the world, for whoever watches it, and for somebody aboard. With an easy server and with one that stumbles.</summary>
    public sealed partial class Hands
    {
        sealed class Watcher : IRenderer
        {
            public ICoreClientAPI Capi; public System.Func<ISubGridBody> Ship; public bool On; public readonly List<(double T, float Dt, Vec3d At, Vec3d Me, Vec3d Eye)> Seen = new(); readonly Stopwatch clock = Stopwatch.StartNew();
            public double RenderOrder => .97; public int RenderRange => 1; public void Dispose() { }
            public void OnRenderFrame(float dt, EnumRenderStage stage)
            {
                if (!On || Ship() is not { } b) return; var me = Capi.World.Player.Entity; Seen.Add((clock.Elapsed.TotalSeconds, dt, b.LocalToWorld(new Vec3d()), b.WorldToLocal(me.Pos.XYZ), b.WorldToLocal(me.CameraPos)));
            }
        }
        Watcher watcher;

        /// <summary>Which frames took long, and what happened in them: rubbish collected by the runtime, and the time our own drawing took. The game's own flight without any ship is the measure.</summary>
        sealed class Frames : IRenderer
        {
            public bool On; public readonly List<(double Ms, int Swept, double Ours)> Seen = new(); readonly Stopwatch clock = Stopwatch.StartNew(); double last; int swept; public static double Ours; public static readonly Dictionary<string, double> By = new(), Worst = new(), Slow = new(); public static int SlowOnes;
            public double RenderOrder => -1; public int RenderRange => 1; public void Dispose() { }
            public void OnRenderFrame(float dt, EnumRenderStage stage) { double now = clock.Elapsed.TotalMilliseconds; int g = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2); if (On) { Seen.Add((now - last, g - swept, Ours)); bool slow = Ours > 6; if (slow) SlowOnes++; foreach (var (k, v) in By) { Worst[k] = Math.Max(Worst.GetValueOrDefault(k), v); if (slow) Slow[k] = Slow.GetValueOrDefault(k) + v; } } By.Clear(); (last, swept, Ours) = (now, g, 0); }
        }
        static readonly System.Threading.ThreadLocal<Stopwatch> own = new(() => new Stopwatch());
        static readonly Dictionary<string, long> made = new();
        static void Starts(out (long At, long Bytes) __state) => __state = (Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
        static void Ends(System.Reflection.MethodBase __originalMethod, object[] __args, (long At, long Bytes) __state)
        {
            if (Environment.CurrentManagedThreadId != drawing) return; long b = GC.GetAllocatedBytesForCurrentThread() - __state.Bytes; double ms = (Stopwatch.GetTimestamp() - __state.At) * 1000.0 / Stopwatch.Frequency; Frames.Ours += ms;
            string n = __originalMethod.DeclaringType.Name; string at = n + (__args.Length > 1 && __args[1] is EnumRenderStage { } stage ? " " + stage : ""); Frames.By[at] = Frames.By.GetValueOrDefault(at) + ms; made[n] = made.GetValueOrDefault(n) + b;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        static int drawing; readonly Frames frames = new();
        static long sent, told; static bool counting;
        /// <summary>Counts what Atlas Core sends about positions and ropes. Only where the server runs in the same game.</summary>
        static void Listen()
        {
            if (counting || Robot.Server == null) return; counting = true; var f = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "AtlasCore").GetType("AtlasCore.AtlasPhysicsModSystem").GetField("Traffic", (System.Reflection.BindingFlags)62);
            f?.SetValue(null, new Action<object, int>((packet, n) => { using var m = new System.IO.MemoryStream(); ProtoBuf.Serializer.NonGeneric.Serialize(m, packet); System.Threading.Interlocked.Add(ref sent, m.Length); System.Threading.Interlocked.Increment(ref told); }));
        }
        IEnumerable<double> Paced(string when, double seconds)
        {
            sent = told = 0; Listen(); made.Clear(); long all0 = GC.GetTotalAllocatedBytes(), main0 = GC.GetAllocatedBytesForCurrentThread(); frames.Seen.Clear(); Frames.Worst.Clear(); Frames.Slow.Clear(); Frames.SlowOnes = 0; frames.On = true; yield return seconds; frames.On = false; double MB(long b) => b / 1048576.0 / seconds;
            Log($"LAND {when}: ship at chunk {(int)(Real?.Position.X ?? 0) / 32},{(int)(Real?.Position.Z ?? 0) / 32}, I am at {(int)capi.World.Player.Entity.Pos.X / 32},{(int)capi.World.Player.Entity.Pos.Z / 32}; {(Robot.Server == null ? "no server here" : Robot.Waiting(Robot.Server))}");
            Log($"MADE {when}: {MB(GC.GetTotalAllocatedBytes() - all0):0.0} MB a second in all, {MB(GC.GetAllocatedBytesForCurrentThread() - main0):0.0} on the drawing thread; by our own drawing {string.Join(", ", made.OrderByDescending(q => q.Value).Take(8).Select(q => $"{q.Key} {MB(q.Value):0.00}"))}");
            Log($"SENT {when}: {sent / 1024.0 / (seconds + .001):0.0} KB a second to this player, {told / seconds:0} messages");
            Log($"OURS {when}: {Frames.SlowOnes} frames in which our own drawing took over 6 ms, in those {string.Join(", ", Frames.Slow.OrderByDescending(q => q.Value).Take(5).Select(q => $"{q.Key} {q.Value / Math.Max(1, Frames.SlowOnes):0.0}"))} ms; the longest of each {string.Join(", ", Frames.Worst.OrderByDescending(q => q.Value).Take(5).Select(q => $"{q.Key} {q.Value:0.0}"))}");
            var kinds = new Robot.Kinds { Main = GetCurrentThreadId(), On = true }; yield return 5; kinds.On = false; int sum = kinds.Seen.Values.Sum(); Log($"KINDS {when}: {string.Join(", ", kinds.Seen.OrderByDescending(q => q.Value).Take(22).Select(q => $"{q.Key} {100.0 * q.Value / Math.Max(1, sum):0}%"))}"); kinds.Dispose(); var s = frames.Seen.Skip(1).ToList(); if (s.Count < 60) yield break; var ms = s.Select(q => q.Ms).OrderBy(q => q).ToArray(); var ours = s.Select(q => q.Ours).OrderBy(q => q).ToArray(); var slow = s.Where(q => q.Ms > 30).ToList();
            Log($"PACE {when}: {s.Count / seconds:0} frames a second, half of them under {ms[ms.Length / 2]:0.0} ms, one in a hundred over {ms[(int)(ms.Length * .99)]:0.0}, slowest {ms[^1]:0}; {slow.Count} over 30 ms, in {slow.Count(q => q.Swept > 0)} of them the runtime swept (it swept in {s.Count(q => q.Swept > 0)} frames); our own drawing takes {ours[ours.Length / 2]:0.00} ms, one in a hundred over {ours[(int)(ours.Length * .99)]:0.0}, slowest {ours[^1]:0.0}, in the slow ones {(slow.Count == 0 ? 0 : slow.Average(q => q.Ours)):0.0} on average");
        }
        /// <summary>Puts a clock on everything of ours that is called while a frame is drawn.</summary>
        void Clocks()
        {
            drawing = Environment.CurrentManagedThreadId; int n = 0; foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name is "AtlasCore" or "HorizonsHulls" or "RopeWerks")) foreach (var t in a.GetTypes().Where(t => typeof(IRenderer).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)) { var m = t.GetMethod("OnRenderFrame"); if (m == null || m.DeclaringType != t) continue; try { harmony.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(Hands), nameof(Starts)), postfix: new HarmonyLib.HarmonyMethod(typeof(Hands), nameof(Ends))); n++; } catch (Exception e) { Log($"no clock on {t.Name}: {e.Message}"); } } Log($"PACE clocks on {n} of our own drawings"); capi.Event.RegisterRenderer(frames, EnumRenderStage.Before, "hullsrobot-frames");
        }

        /// <summary>How far each frame lies off the even curve through the frames around it, in centimetres: a straight line and a bend over nine frames.</summary>
        static double[] Off(List<double> t, List<double> v)
        {
            var off = new List<double>(); const int K = 4; for (int i = K; i < t.Count - K; i++)
            {
                double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0, y0 = 0, y1 = 0, y2 = 0; for (int j = i - K; j <= i + K; j++) { if (j == i) continue; double x = t[j] - t[i], y = v[j] - v[i]; s0++; s1 += x; s2 += x * x; s3 += x * x * x; s4 += x * x * x * x; y0 += y; y1 += x * y; y2 += x * x * y; }
                double det = s0 * (s2 * s4 - s3 * s3) - s1 * (s1 * s4 - s2 * s3) + s2 * (s1 * s3 - s2 * s2); if (Math.Abs(det) < 1e-30) continue; off.Add(Math.Abs((y0 * (s2 * s4 - s3 * s3) - s1 * (y1 * s4 - y2 * s3) + s2 * (y1 * s3 - y2 * s2)) / det) * 100);
            }
            off.Sort(); return off.ToArray();
        }
        IEnumerable<double> Judge(string when, double seconds, double most)
        {
            watcher.Seen.Clear(); watcher.On = true; yield return seconds; watcher.On = false; var s = watcher.Seen; if (s.Count < 60) { Check($"{when}: enough frames", false, $"{s.Count}"); yield break; } var t = s.Select(q => q.T).ToList(); double P(double[] a, double q) => a.Length == 0 ? 0 : a[(int)(q * (a.Length - 1))];
            double[] All(System.Func<int, Vec3d> f) { var o = new[] { Off(t, s.Select((_, i) => f(i).X).ToList()), Off(t, s.Select((_, i) => f(i).Y).ToList()), Off(t, s.Select((_, i) => f(i).Z).ToList()) }; return o.SelectMany<double[], double>(q => q).OrderBy(q => q).ToArray(); }
            var gaps = Enumerable.Range(1, s.Count - 1).Select(i => (t[i] - t[i - 1]) * 1000).OrderBy(q => q).ToArray(); double way = s[^1].At.DistanceTo(s[0].At) / (t[^1] - t[0]); var ship = All(i => s[i].At); var me = All(i => s[i].Me); var eye = All(i => s[i].Eye);
            // told in frame time instead of real time: what is left then is the ship's own unevenness and not the picture's
            var even = new List<double>(); double sum = 0; foreach (var q in s) { sum += q.Dt; even.Add(sum); } double[] own; { var keep = t; t = even; own = All(i => s[i].At); t = keep; }
            Check($"{when}: the ship moves evenly", P(ship, .95) < most && P(me, .95) < most, $"{s.Count / (t[^1] - t[0]):0} frames a second, a frame takes {P(gaps, .5):0.0} ms, at times {P(gaps, .99):0.0} and {gaps[^1]:0.0}; the ship goes {way:0.0} blocks a second; off its course by {P(ship, .5):0.00} cm, one in twenty {P(ship, .95):0.00}, one in a hundred {P(ship, .99):0.0}, at most {ship[^1]:0.0}; by the game's own clock {P(own, .95):0.00} and {P(own, .99):0.0}; whoever stands aboard against the deck {P(me, .95):0.00} and {P(me, .99):0.0}, the eye {P(eye, .95):0.00} and {P(eye, .99):0.0}");
        }

        IEnumerable<double> Smooth()
        {
            Clocks(); foreach (var w in TakeOff(12)) yield return w; if (flown == null) yield break; var id = flown.Id; watcher = new Watcher { Capi = capi, Ship = () => mine.GetBody(id) }; capi.Event.RegisterRenderer(watcher, EnumRenderStage.Before, "hullsrobot-watcher");
            foreach (var w in Paced("hovering", 10)) yield return w; foreach (var w in Judge("hovering", 8, .5)) yield return w; foreach (var w in Valve(.7)) yield return w; yield return 20; foreach (var w in Paced("at full speed", 15)) yield return w; foreach (var w in Judge("at full speed", 15, 1)) yield return w;
            foreach (var w in Tap("walkleft")) yield return w; foreach (var w in Tap("walkleft")) yield return w; yield return 4; foreach (var w in Judge("in a turn", 10, 1)) yield return w;
            capi.SendChatMessage("/robot stall"); yield return 1; foreach (var w in Judge("while the server stumbles", 15, 4)) yield return w; yield return 12; foreach (var w in Judge("and after that", 8, 1)) yield return w;
            // off the ship, on the player's own wings: first past the ship, then far away from it, just as fast
            foreach (var w in Click()) yield return w; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; var p0 = Me.Pos.XYZ; capi.SendChatMessage(FormattableString.Invariant($"/tp ={p0.X:0} {p0.Y + 6:0} ={p0.Z + 40:0}")); yield return 6; foreach (var w in Paced("standing by, the ship in sight", 10)) yield return w;
            capi.SendChatMessage(FormattableString.Invariant($"/tp ={p0.X:0} {p0.Y + 6:0} ={p0.Z + 1500:0}")); yield return 25; foreach (var w in Paced("far away from any ship, still", 10)) yield return w;
            foreach (var w in Paced("far away from any ship, flying as fast", 15).Select((q, i) => q)) { double t = 0; while (t < w) { var m = Me.Pos.XYZ; Me.Pos.SetPos(m.X + 7 * .02, m.Y, m.Z); yield return .02; t += .02; } }
            capi.Event.UnregisterRenderer(watcher, EnumRenderStage.Before);
        }
    }

    public sealed partial class Robot
    {
        /// <summary>A server that has more to do than it can: every so often it stands still for a tenth to a third of a second.</summary>
        IEnumerable<double> Stall() { var r = new Random(7); for (double t = 0; t < 26;) { int ms = r.Next(100, 330); System.Threading.Thread.Sleep(ms); double rest = .25 + r.NextDouble() * .8; t += rest + ms / 1000.0; yield return rest; } }
    }
}
