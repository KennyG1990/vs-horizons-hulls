using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HullsRobot
{
    /// <summary>
    /// How much this thread has worked, in milliseconds. A clock on the wall also counts the time in which the computer was busy with somebody's game, and these checks give way to everything else.
    /// </summary>
    static class Toil
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
        static readonly double perMs = Measure();
        static ulong Cycles() { QueryThreadCycleTime(GetCurrentThread(), out ulong c); return c; }
        static double Measure()
        {
            // The fastest of many short spells is one in which nobody cut in.
            double best = 0; for (int i = 0; i < 60; i++) { ulong a = Cycles(); long t = Stopwatch.GetTimestamp(); while (Stopwatch.GetElapsedTime(t).TotalMilliseconds < 2) { } best = Math.Max(best, (Cycles() - a) / Stopwatch.GetElapsedTime(t).TotalMilliseconds); } return best;
        }
        public static double Now => Cycles() / perMs;
    }
}
