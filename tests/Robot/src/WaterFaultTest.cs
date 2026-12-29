using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HeavyWorld;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>vs-heavy-world#10: a lake that reaches into somebody's claim, buckets with ten litres in them, and a search for a lake that keeps to its share of a tick.</summary>
    public sealed partial class Robot
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
        static double perMs;
        /// <summary>What this thread itself has worked, in milliseconds. A clock on the wall also counts the time in which other programs had the processor.</summary>
        static double Worked()
        {
            if (!OperatingSystem.IsWindows()) return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
            ulong c; if (perMs == 0) for (int i = 0; i < 60; i++) { QueryThreadCycleTime(GetCurrentThread(), out var a); var t = Stopwatch.StartNew(); while (t.Elapsed.TotalMilliseconds < .3) { } double ms = t.Elapsed.TotalMilliseconds; QueryThreadCycleTime(GetCurrentThread(), out c); perMs = Math.Max(perMs, (c - a) / ms); }
            QueryThreadCycleTime(GetCurrentThread(), out c); return c / perMs;
        }

        /// <summary>A pond of the game's own water with a floor and a rim of rock, unknown to the water system.</summary>
        void RawPond(BlockPos o, int x0, int x1, int z0, int z1, int deep)
        {
            var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false); int rock = h.Id("game:rock-granite"), water = h.Id("game:water-still-7");
            Lakes.SuppressHooks = Slides.SuppressHooks = Buildings.SuppressHooks = true;
            try
            {
                for (int x = x0 - 1; x <= x1 + 1; x++) for (int z = z0 - 1; z <= z1 + 1; z++)
                {
                    bool rim = x < x0 || x > x1 || z < z0 || z > z1; ba.SetBlock(rock, o.AddCopy(x, -1, z));
                    for (int y = 0; y < deep; y++) { ba.SetBlock(rim ? rock : 0, o.AddCopy(x, y, z)); ba.SetBlock(rim ? 0 : water, o.AddCopy(x, y, z), BlockLayersAccess.Fluid); }
                }
                ba.Commit();
            }
            finally { Lakes.SuppressHooks = Slides.SuppressHooks = Buildings.SuppressHooks = false; }
        }

        /// <summary>What is to be seen, in sevenths of a block.</summary>
        int Seen(BlockPos o, int x0, int x1, int z0, int z1, int y0, int y1)
        {
            int n = 0; var ba = sapi.World.BlockAccessor;
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) { var b = ba.GetBlock(o.AddCopy(x, y, z), BlockLayersAccess.Fluid); if (Lakes.IsManagedWater(b)) n += b.LiquidLevel; }
            return n;
        }

        /// <summary>The game looks a player up by name. The one with the bucket is not logged in, so it is told here who that is, and that there is nothing else in the pockets.</summary>
        static Somebody carries;
        static bool WhoCarries(string __0, ref IPlayer __result) { if (carries == null || __0 != carries.Player.PlayerUID) return true; __result = carries.Player; return false; }
        static bool NoSplash() => false;
        static bool NoPockets(EntityPlayer __instance) => carries == null || !ReferenceEquals(__instance, carries.Body);

        IEnumerable<double> WaterFaults()
        {
            Clear(); Calm(); var w = HeavyWorldSystem.Water; var ba = sapi.World.BlockAccessor; var cfg = sapi.World.Config; int rock = h.Id("game:rock-granite");
            var hooks = new HarmonyLib.Harmony("hullsrobot.carrier"); carries = null;
            hooks.Patch(HarmonyLib.AccessTools.Method(sapi.World.GetType(), "PlayerByUid"), prefix: new HarmonyLib.HarmonyMethod(typeof(Robot), nameof(WhoCarries)));
            hooks.Patch(HarmonyLib.AccessTools.Method(typeof(EntityPlayer), nameof(EntityPlayer.WalkInventory)), prefix: new HarmonyLib.HarmonyMethod(typeof(Robot), nameof(NoPockets)));
            hooks.Patch(HarmonyLib.AccessTools.Method(typeof(BlockLiquidContainerBase), nameof(BlockLiquidContainerBase.DoLiquidMovedEffects)), prefix: new HarmonyLib.HarmonyMethod(typeof(Robot), nameof(NoSplash)));
            bool was = cfg.GetBool("heavyWorldWater"), slides = cfg.GetBool("heavyWorldSlides"), houses = cfg.GetBool("heavyWorldBuildings"); cfg.SetBool("heavyWorldWater", true); cfg.SetBool("heavyWorldSlides", false); cfg.SetBool("heavyWorldBuildings", false);
            var o = At(40, 0).AddCopy(0, Math.Max(44, sapi.World.SeaLevel - At(40, 0).Y + 12), 0);
            void Dig(int x, int y, int z, IPlayer by) { var p = o.AddCopy(x, y, z); Lakes.SuppressHooks = true; ba.SetBlock(0, p); Lakes.SuppressHooks = false; w.OnBlockRemoved(p, by); }
            try
            {
                // a pond, half of it on somebody's land
                ClearWaterPad(o, 22, 14, 10); RawPond(o, -8, 7, -3, 3, 4);
                var owner = Person("lake-owner", 990401); var other = Person("lake-other", 990402);
                var claim = new LandClaim { OwnedByPlayerUid = owner.Player.PlayerUID, LastKnownOwnerName = "Owner", ProtectionLevel = 1, Areas = { new Cuboidi(o.X, o.Y - 2, o.Z - 6, o.X + 12, o.Y + 9, o.Z + 6) } };
                sapi.World.Claims.Add(claim);
                try
                {
                    int full = Seen(o, 0, 7, -3, 3, 0, 3);
                    Dig(-9, 0, 0, other.Player); for (int i = 0; i < 6; i++) { StepWater(60); yield return .02; }
                    int kept = Seen(o, 0, 7, -3, 3, 0, 3);
                    Dig(-9, 1, 1, null); for (int i = 0; i < 6; i++) { StepWater(60); yield return .02; }
                    int still = Seen(o, 0, 7, -3, 3, 0, 3);
                    Check("a lake that reaches into a claim is not let out from beside it", full == 8 * 7 * 4 * 7 && kept == full && still == full, $"{full} sevenths inside the claim, {kept} after a stranger dug at the far shore, {still} after a block there fell");
                    long whole = w.TotalWorldLitres(); for (int i = 0; i < 5; i++) { var p = o.AddCopy(-6 + i, 1, 0); Lakes.SuppressHooks = true; ba.SetBlock(rock, p); Lakes.SuppressHooks = false; w.OnBlockPlaced(p, other.Player); } StepWater(60); yield return .02;
                    for (int i = 0; i < 5; i++) Dig(-6 + i, 1, 0, other.Player); for (int i = 0; i < 6; i++) { StepWater(60); yield return .02; }
                    long rest = w.TotalWorldLitres(); Check("blocks that a stranger puts into it take no water away", Math.Abs(rest - whole) <= 20, $"{whole} litres before, {rest} after five blocks were put in and taken out");
                    Dig(-9, 0, 2, owner.Player); for (int i = 0; i < 10; i++) { StepWater(60); yield return .02; }
                    int let = Seen(o, 0, 7, -3, 3, 0, 3);
                    Check("the owner of the claim can let it out", let < full - 100, $"{full} before, {let} after");
                }
                finally { sapi.World.Claims.Remove(claim); }

                // ten litres are ten litres
                ClearWaterPad(o, 22, 14, 10); RawPond(o, -8, -1, -3, 3, 2); RawPond(o, 4, 4, 0, 0, 1); Lakes.SuppressHooks = true; ba.SetBlock(0, o.AddCopy(4, 0, 0), BlockLayersAccess.Fluid); Lakes.SuppressHooks = false;
                var carrier = Person("carrier", 990403); carries = carrier; carrier.Body.WatchedAttributes.SetString("playerUID", carrier.Player.PlayerUID); var bucket = (BlockLiquidContainerBase)sapi.World.GetBlock(new AssetLocation("game:woodbucket")); carrier.Bar[0].Itemstack = new ItemStack(bucket);
                float In() => bucket.GetCurrentLitres(carrier.Bar[0].Itemstack);
                var spill = typeof(BlockLiquidContainerBase).GetMethod("SpillContents", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool Fill(int x, int y, int z) => bucket.TryFillFromBlock(carrier.Bar[0], carrier.Body, o.AddCopy(x, y, z));
                bool Pour(int x, int y, int z) => (bool)spill.Invoke(bucket, new object[] { carrier.Bar[0], carrier.Body, new BlockSelection { Position = o.AddCopy(x, y, z), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) } });
                float first = 0; int trips = 0; for (int i = 0; i < 30; i++) { Fill(-4, 1, 0); if (i == 0) first = In(); if (Pour(4, -1, 0)) trips++; StepWater(12); if (i % 10 == 9) yield return .02; }
                for (int i = 0; i < 4; i++) { StepWater(60); yield return .02; }
                var pond = w.FindLakeAt(o.X - 4, o.Y, o.Z); long left = pond?.TotalLitres ?? -1; int hole = w.GetCellLitres(o.X + 4, o.Y, o.Z);
                Check("thirty buckets are 300 litres less here and 300 more there", first == 10 && trips == 30 && hole == 300 && left == 8 * 7 * 2 * 1000 - 300, $"{first:0.#} in a bucket, {trips} trips, the hole has {hole}, the pond {left} of {8 * 7 * 2 * 1000}");
                Fill(4, 0, 0); Pour(-4, 1, 0); for (int i = 0; i < 3; i++) { StepWater(60); yield return .02; }
                long back = w.FindLakeAt(o.X - 4, o.Y, o.Z)?.TotalLitres ?? -1; Check("and one bucket back", back == left + 10 && w.GetCellLitres(o.X + 4, o.Y, o.Z) == 290, $"the pond {back}, the hole {w.GetCellLitres(o.X + 4, o.Y, o.Z)}");
                w.SetCellLitres(o.X + 4, o.Y, o.Z, 4); StepWater(5); Fill(4, 0, 0); float little = In(); Check("a puddle of 4 litres gives 4", little == 4 && w.GetCellLitres(o.X + 4, o.Y, o.Z) == 0 && Seen(o, 4, 4, 0, 0, 0, 0) == 0, $"{little:0.#} in the bucket, {w.GetCellLitres(o.X + 4, o.Y, o.Z)} left");
                Pour(4, -1, 0); StepWater(5); int puddle = w.GetCellLitres(o.X + 4, o.Y, o.Z); Check("and 4 litres poured on dry ground are a puddle of 4", puddle == 4 && In() == 0, $"{puddle} there, {In():0.#} in the bucket");
                long clear = w.FindLakeAt(o.X - 4, o.Y, o.Z)?.TotalLitres ?? -1; bucket.SetContent(carrier.Bar[0].Itemstack, new ItemStack(sapi.World.GetItem(new AssetLocation("game:ciderportion-apple")) ?? sapi.World.SearchItems(new AssetLocation("game:ciderportion-*")).First(), 1000)); bool gone = Pour(-4, 1, 0); StepWater(5);
                long after = w.FindLakeAt(o.X - 4, o.Y, o.Z)?.TotalLitres ?? -1; Check("cider poured into a pond does not become water", after == clear && clear > 0, $"the pond {clear} before, {after} after, poured {gone}");

                var can = (BlockWateringCan)sapi.World.SearchBlocks(new AssetLocation("game:wateringcan*")).First(b => b is BlockWateringCan); w.SetCellLitres(o.X + 4, o.Y, o.Z, 2); StepWater(1); carrier.Bar[0].Itemstack = new ItemStack(can); var hand = EnumHandHandling.NotHandled;
                can.OnHeldInteractStart(carrier.Bar[0], carrier.Body, new BlockSelection { Position = o.AddCopy(4, 0, 0), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) }, null, true, ref hand); double part = can.GetRemainingWateringSeconds(carrier.Bar[0].Itemstack) / Math.Max(1, can.CapacitySeconds);
                Check("a watering can takes its water out of the puddle, and no more than there is", Math.Abs(part - .4) < .02 && w.GetCellLitres(o.X + 4, o.Y, o.Z) == 0, $"{part * 100:0} % full from 2 litres, {w.GetCellLitres(o.X + 4, o.Y, o.Z)} left"); carrier.Bar[0].Itemstack = new ItemStack(bucket);

                // the largest lake there is, and one that is larger
                int waiting = 0; foreach (int half in new[] { 62, 66 })
                {
                    bool here = false; sapi.WorldManager.LoadChunkColumnPriority((o.X - 72) / 32, (o.Z - 72) / 32, (o.X + 72) / 32, (o.Z + 72) / 32, new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => here = true });
                    for (int i = 0; i < 400 && !here; i++) yield return .1;
                    ClearWaterPad(o, half + 4, half + 4, 4); yield return .1; RawPond(o, -half, half, -half, half, 1); yield return .1; int cols = (2 * half + 1) * (2 * half + 1);
                    var t = Stopwatch.StartNew(); Dig(half + 1, 0, 0, null); double dig = t.Elapsed.TotalMilliseconds; int ticks = 0; var each = new List<double>(); var wall = new List<double>(); Worked(); int swept = 0; double sweeping = 0; void Tick1() { int gc = GC.CollectionCount(0); double a = Worked(); StepWater(1); double took = Worked() - a; if (GC.CollectionCount(0) != gc) { swept++; sweeping = Math.Max(sweeping, took); } else each.Add(took); wall.Add(w.LastTickMs); }
                    for (; ticks < 2000 && w.FindLakeAt(o.X, o.Y, o.Z) == null && (ticks < 40 || half == 62); ticks++) { Tick1(); if (ticks % 40 == 39) yield return .02; }
                    if (half == 66) { for (int i = 0; i < 5; i++) { bucket.SetContent(carrier.Bar[0].Itemstack, null); Fill(half - 2, 0, half - 2); } waiting = w.SearchCount; }
                    if (half == 66) for (int i = 0; i < 600; i++) { Tick1(); if (i % 40 == 39) yield return .02; }
                    double again = 0; for (int i = 1; i <= 5; i++) { t.Restart(); Dig(half + 1, 0, 3 * i, null); again = Math.Max(again, t.Elapsed.TotalMilliseconds); StepWater(1); }
                    string slow = string.Join(" ", each.Select((ms, i) => (ms, i)).OrderByDescending(e => e.ms).Take(4).Select(e => $"{e.i}:{e.ms:0.0}")); each.Sort(); wall.Sort(); double At(List<double> l, double part) => l.Count > 0 ? l[Math.Min(l.Count - 1, (int)(l.Count * part))] : 0; double most = At(each, .95); bool found = w.FindLakeAt(o.X, o.Y, o.Z) != null;
                    Check($"digging at the shore of a lake of {cols} columns", found == (half == 62) && dig < 4 && again < 4 && most < 1.0 && At(each, 1) < 2.5, $"{dig:0.00} ms for the first block, {again:0.00} at most for five more, {most:0.00} ms of work in a tick, {At(each, 1):0.00} in the longest ({slow} of {each.Count}), {swept} ticks with a memory sweep up to {sweeping:0.0} left out, by the clock {At(wall, .5):0.00} and {At(wall, .97):0.00}, {(found ? "found" : "not found")} after {ticks} ticks");
                }
                Check("five buckets from a lake that is being looked at wait together", waiting is 1 or 2, $"{waiting} searches"); carrier.Bar[0].Itemstack = null;
            }
            finally { carries = null; hooks.UnpatchAll("hullsrobot.carrier"); ClearWaterPad(o, 70, 70, 4); w.ClearAll(); cfg.SetBool("heavyWorldWater", was); cfg.SetBool("heavyWorldSlides", slides); cfg.SetBool("heavyWorldBuildings", houses); Clear(); }
        }
    }
}
