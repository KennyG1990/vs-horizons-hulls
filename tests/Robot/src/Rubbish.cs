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
