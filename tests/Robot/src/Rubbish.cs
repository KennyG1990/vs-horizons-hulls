using Vintagestory.API.Server;
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>How much memory each part of ours uses up and throws away while ships are under way. What is thrown away has to be swept up, and every sweep stops the game for a moment.</summary>
    public sealed partial class Robot
    {
        static readonly Dictionary<string, (long Bytes, int Calls)> used = new(); static readonly Stack<(long At, long Inner)> open = new(); static bool weighing;
        static void Weigh(out bool __state) { __state = weighing; if (weighing) open.Push((GC.GetAllocatedBytesForCurrentThread(), 0)); }
        static void Weighed(MethodBase __originalMethod, bool __state)
        {
            if (!__state || open.Count == 0) return; var (at, inner) = open.Pop(); long all = GC.GetAllocatedBytesForCurrentThread() - at; string n = __originalMethod.DeclaringType.Name + "." + __originalMethod.Name; used.TryGetValue(n, out var u); used[n] = (u.Bytes + all - inner, u.Calls + 1); if (open.Count > 0) { var up = open.Pop(); open.Push((up.At, up.Inner + all)); }
        }
        internal sealed class Kinds : EventListener
        {
            public readonly Dictionary<string, int> Seen = new(); public bool On; public long Main;
            protected override void OnEventSourceCreated(EventSource s) { if (s.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(s, EventLevel.Verbose, (EventKeywords)1); }
            protected override void OnEventWritten(EventWrittenEventArgs e) { if (!On || e.EventName?.StartsWith("GCAllocationTick") != true) return; int i = e.PayloadNames.IndexOf("TypeName"); if (i < 0) return; string n = (Main == 0 ? "" : e.OSThreadId == Main ? "main " : "other ") + (e.Payload[i]?.ToString() ?? "?"); lock (Seen) Seen[n] = Seen.GetValueOrDefault(n) + 1; }
        }
        static object Peek(object o, string name) { for (var t = o?.GetType(); t != null; t = t.BaseType) if (t.GetField(name, (BindingFlags)62) is { } f) return f.GetValue(o); else if (t.GetProperty(name, (BindingFlags)62) is { } q) return q.GetValue(o); return null; }
        /// <summary>The pieces of land that the server's loading thread still has in hand, and how far each has got.</summary>
        public static string Waiting(ICoreServerAPI sapi)
        {
            var queue = new[] { "ServerThreadLoops", "Serverthreads" }.SelectMany(n => (Peek(sapi.World, n) as System.Collections.IEnumerable)?.Cast<object>() ?? Enumerable.Empty<object>()).Select(t => Peek(t, "requestedChunkColumns")).FirstOrDefault(q => q is System.Collections.IEnumerable) as System.Collections.IEnumerable; if (queue == null) return "no list found";
            var all = queue.Cast<object>().Where(q => q != null && Peek(q, "Disposed") is not true).ToList(); return $"{all.Count} waiting: " + string.Join(" ", all.GroupBy(q => $"pass {Peek(q, "CurrentIncompletePass_AsInt")} of {Peek(q, "untilPass")}").Select(g => $"{g.Count()} at {g.Key}, {string.Join(" ", g.Take(6).Select(q => $"{Peek(q, "chunkX")},{Peek(q, "chunkZ")}"))};"));
        }

        /// <summary>What the whole server uses up in real time, and which pieces of land it is still waiting for: without a ship, with one, and after her.</summary>
        IEnumerable<double> Idle()
        {
            object F(object o, string n) { for (var t = o.GetType(); t != null; t = t.BaseType) { if (t.GetField(n, (BindingFlags)62) is { } f) return f.GetValue(o); if (t.GetProperty(n, (BindingFlags)62) is { } q && q.GetIndexParameters().Length == 0) return q.GetValue(o); } return null; }
            string List() => Waiting(sapi);
            Log($"IDLE fields of the server with threads: {string.Join(" ", sapi.World.GetType().GetFields((BindingFlags)62).Where(f => f.Name.ToLowerInvariant().Contains("chunk") || f.Name.ToLowerInvariant().Contains("thread")).Select(f => f.Name).Take(40))}"); Log($"IDLE harbour at chunk {h.O.X / 32},{h.O.Z / 32}");
            yield return 40; foreach (string when in new[] { "without a ship", "with a ship", "after her" })
            {
                Clear(); if (when == "with a ship") { var s = Flyer(45, h.Surface, 0); if (s != null) s.Body.IsAnchored = true; } yield return 3; long a = GC.GetTotalAllocatedBytes(); var me = System.Diagnostics.Process.GetCurrentProcess(); var c = me.TotalProcessorTime; var w = System.Diagnostics.Stopwatch.StartNew(); yield return 5; double sec = w.Elapsed.TotalSeconds; me.Refresh(); Log($"IDLE {when}: {(GC.GetTotalAllocatedBytes() - a) / 1048576.0 / sec:0} MB a second, {(me.TotalProcessorTime - c).TotalSeconds / sec * 100:0} % of one core; {List()}");
            }
        }
        /// <summary>The game's own loading thread while a piece of land waits: with and without the rest that Atlas Core gives it. And new land has to come as fast as before.</summary>
        IEnumerable<double> LandWaits()
        {
            var off = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "AtlasCore").GetType("AtlasCore.Runtime.LandThread").GetField("Off", (BindingFlags)62); Clear(); yield return 20; Log($"{Waiting(sapi)}"); var me = System.Diagnostics.Process.GetCurrentProcess(); var made = new Dictionary<bool, double>(); var busy = new Dictionary<bool, double>(); var fresh = new Dictionary<bool, double>(); int far = 0;
            foreach (bool plain in new[] { true, false, true, false })
            {
                off.SetValue(null, plain); yield return 1; long a = GC.GetTotalAllocatedBytes(); int g = GC.CollectionCount(0); me.Refresh(); var c = me.TotalProcessorTime; var w = System.Diagnostics.Stopwatch.StartNew(); yield return 6; double sec = w.Elapsed.TotalSeconds; me.Refresh(); double mb = (GC.GetTotalAllocatedBytes() - a) / 1048576.0 / sec, cores = (me.TotalProcessorTime - c).TotalSeconds / sec; made[plain] = Math.Max(made.GetValueOrDefault(plain), mb); busy[plain] = Math.Max(busy.GetValueOrDefault(plain), cores);
                // forty new pieces of land, far from everything
                int cx = h.O.X / 32 + 60 + 20 * far++, cz = h.O.Z / 32; bool done = false; w.Restart(); sapi.WorldManager.LoadChunkColumnPriority(cx, cz, cx + 7, cz + 4, new Vintagestory.API.Server.ChunkLoadOptions { OnLoaded = () => done = true }); while (!done && w.Elapsed.TotalSeconds < 60) yield return .02; fresh[plain] = Math.Max(fresh.GetValueOrDefault(plain), w.Elapsed.TotalSeconds); Log($"{(plain ? "as the game is" : "with the rest")}: {mb:0} MB a second, {GC.CollectionCount(0) - g} sweeps, {cores:0.00} cores busy; 40 new pieces of land in {w.Elapsed.TotalSeconds:0.0} s");
            }
            off.SetValue(null, false); Check("the loading thread rests when it has nothing to do", made[false] < 25 && made[false] < made[true] * .3 && fresh[false] < fresh[true] * 1.5 + 1, $"{made[true]:0} MB a second before and {made[false]:0} after, {busy[true]:0.00} and {busy[false]:0.00} cores busy, new land in {fresh[true]:0.0} and {fresh[false]:0.0} s");
        }

        IEnumerable<double> Rubbish()
        {
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance); Clear(); Calm(); Blow(_ => new Vec3d(3, 0, 1)); yield return .1; var s = Flyer(45, h.Surface, 0); Up(s, 14); s.SetSteam(.5); Run(20, () => Keep(s)); yield return .2; const int ticks = 400;
            long Bytes(int n) { long a = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < n; i++) tick.Invoke(sys, new object[] { .05f }); return (GC.GetAllocatedBytesForCurrentThread() - a) / n; }
            Bytes(50); long under = Bytes(ticks); var kinds = new Kinds { On = true }; Bytes(ticks); kinds.On = false; Log($"RUBBISH under way: {under / 1024.0:0.0} KB a step"); Log($"RUBBISH kinds: {string.Join(", ", kinds.Seen.OrderByDescending(q => q.Value).Take(14).Select(q => $"{q.Key.Split('.')[^1]} {q.Value}"))}"); kinds.Dispose();
            var hm = new Harmony("hullsrobot-rubbish"); int n = 0; foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name is "AtlasCore" or "HorizonsHulls" or "RopeWerks")) foreach (var t in a.GetTypes().Where(t => !t.IsGenericType && !t.IsInterface && !t.IsEnum && !t.FullName.Contains("Course") && !t.FullName.Contains("Client") && !t.FullName.Contains("Look"))) foreach (var m in t.GetMethods((BindingFlags)62 | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            { if (m.IsAbstract || m.IsGenericMethod || m.GetMethodBody() is not { } body || body.GetILAsByteArray().Length < 60 || m.ReturnType.IsByRef) continue; try { hm.Patch(m, prefix: new HarmonyMethod(typeof(Robot), nameof(Weigh)) { priority = Priority.First }, postfix: new HarmonyMethod(typeof(Robot), nameof(Weighed)) { priority = Priority.Last }); n++; } catch { } }
            used.Clear(); weighing = true; Bytes(100); weighing = false; hm.UnpatchAll("hullsrobot-rubbish"); foreach (var (k, v) in used.OrderByDescending(q => q.Value.Bytes).Take(24)) Log($"RUBBISH {v.Bytes / 100 / 1024.0:0.00} KB a step by {k}, {v.Calls / 100.0:0.#} calls");
            Clear(); yield return .1;
        }
    }
}
