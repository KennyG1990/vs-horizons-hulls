using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// End-to-end live server verification for Atlas Core #81 (RopeTie.Entity two-way tug-of-war, pull-out,
        /// fast zipline traverse, long-range &amp; swept hull raycast) and RopeWerks #14 (Iron/Steel Zipline Trolleys &amp; Fang &amp; Forge harpoon interop).
        /// </summary>
        IEnumerable<double> HarpoonZipline()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            var rs = sapi.ModLoader.GetModSystem<RopeSystem>();
            var doMethod = typeof(RopeSystem).GetMethod("Do", BindingFlags.Instance | BindingFlags.NonPublic);
            void SendDeed(IServerPlayer p, RopeDeed d) => doMethod.Invoke(rs, new object[] { p, d });
            var who = Person("harpooner", 990081);

            Entity SpawnCreature(Vec3d pos, string massAttr, double massKg)
            {
                var type = sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path.Contains("sheep-bighorn-ewe"))
                    ?? sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path.Contains("sheep"));
                if (type == null) return null;
                var e = sapi.World.ClassRegistry.CreateEntity(type);
                e.ServerPos.SetPos(pos.X, pos.Y, pos.Z);
                e.Pos.SetFrom(e.ServerPos);
                if (!string.IsNullOrEmpty(massAttr)) e.WatchedAttributes.SetDouble(massAttr, massKg);
                sapi.World.SpawnEntity(e);
                return e;
            }

            // ------------------------------------------------------------ 1. Boat-to-boat reel (Body <-> Body + DriveRope)
            {
                var barge = Load(new Vec3d(h.O.X + 35, h.Surface + 0.5, h.O.Z), Raft(5, 4, (x, z) => x == 2 && z == 2 ? "rock-granite" : "planks-aged-ud")); // ~12 t
                var skiff = Load(new Vec3d(h.O.X + 51, h.Surface + 0.5, h.O.Z), Raft(3, 2, (x, z) => "planks-aged-ud")); // ~3 t
                Run(2.0);
                double bargeX0 = barge.Position.X, skiffX0 = skiff.Position.X, gap0 = Math.Abs(skiffX0 - bargeX0);
                var aLocal = new Vec3d(0.0, 0.8, 1.0);
                var bLocal = new Vec3d(5.0, 0.8, 2.0);
                var aW = skiff.LocalToWorld(aLocal);
                var bW = barge.LocalToWorld(bLocal);
                double len = aW.DistanceTo(bW) + 0.5;
                var line = atlas.AddRope(Coil("steel"),
                    RopeEnd.ToBody(skiff.Id, aLocal, new BlockPos(0, 0, 1, 0)),
                    RopeEnd.ToBody(barge.Id, bLocal, new BlockPos(4, 0, 2, 0)),
                    len, len + 5.0, new[] { aW, bW });
                atlas.DriveRope(line.Id, new RopeDrive { Holds = 80, OutAtMost = 0, Pulls = 35000, InAtMost = 2.0, Power = 90000 });
                Run(6.0);
                double bargeDx = Math.Abs(barge.Position.X - bargeX0);
                double skiffDx = Math.Abs(skiff.Position.X - skiffX0);
                double gap1 = Math.Abs(skiff.Position.X - barge.Position.X);
                bool sound = double.IsFinite(barge.Position.X) && double.IsFinite(skiff.Position.X);
                Check("boat-to-boat winch reel draws the lighter skiff smoothly toward the heavy barge without jitter or NaN",
                    sound && gap0 - gap1 > 4.0 && skiffDx > bargeDx * 1.4,
                    $"gap {gap0:0.0}->{gap1:0.0}b, skiffDx={skiffDx:0.00}b vs bargeDx={bargeDx:0.00}b (m={skiff.Mass:0} vs {barge.Mass:0}kg)");
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 2. Heavy boat (12 t) vs light creature (180 kg via atlasMassKg)
            {
                var barge = Load(new Vec3d(h.O.X + 35, h.Surface + 0.5, h.O.Z), Raft(5, 4, (x, z) => x == 2 && z == 2 ? "rock-granite" : "planks-aged-ud"));
                var mob = SpawnCreature(new Vec3d(h.O.X + 49, h.Surface + 1.2, h.O.Z + 1.0), "atlasMassKg", 180.0);
                Run(1.0);
                double mobX0 = mob.ServerPos.X, bargeX0 = barge.Position.X;
                var bLocal = new Vec3d(5.0, 0.9, 2.0);
                var bW = barge.LocalToWorld(bLocal);
                var mW = mob.ServerPos.XYZ.AddCopy(0, 0.7, 0);
                double dist0 = bW.DistanceTo(mW);
                var line = atlas.AddRope(Coil("steel"),
                    RopeEnd.ToEntity(mob.EntityId, new Vec3d(0, 0.7, 0)),
                    RopeEnd.ToBody(barge.Id, bLocal, new BlockPos(4, 0, 2, 0)),
                    dist0 + 0.2, dist0 + 4.0, new[] { mW, bW });
                atlas.DriveRope(line.Id, new RopeDrive { Holds = 80, OutAtMost = 0, Pulls = 12000, InAtMost = 2.5, Power = 40000 });
                double peakTetherN = 0;
                int curStreak = 0, maxStreak = 0;
                for (int i = 0; i < 80; i++)
                {
                    // Advance entity position by ServerPos.Motion (real 1/60s tick integration) alongside physics step.
                    Run(0.05);
                    mob.ServerPos.X += mob.ServerPos.Motion.X * 3.0;
                    mob.ServerPos.Z += mob.ServerPos.Motion.Z * 3.0;
                    mob.ServerPos.Motion.Mul(0.75);
                    mob.Pos.SetFrom(mob.ServerPos);
                    double tn = mob.WatchedAttributes.GetDouble("atlasTetherN", 0);
                    peakTetherN = Math.Max(peakTetherN, tn);
                    if (tn > 10.0) { curStreak++; if (curStreak > maxStreak) maxStreak = curStreak; }
                    else curStreak = 0;
                }
                double mobDx = mobX0 - mob.ServerPos.X;
                double bargeDx = Math.Abs(barge.Position.X - bargeX0);
                bool finite = double.IsFinite(mob.ServerPos.X) && double.IsFinite(mob.ServerPos.Motion.X) && mob.ServerPos.Motion.Length() < 1.5;
                Check("heavy 12 t vessel drags & reels 180 kg creature via RopeTie.Entity with steady non-flickering atlasTetherN",
                    finite && mobDx > 2.5 && bargeDx < mobDx * 0.25 && peakTetherN > 100.0 && maxStreak >= 5,
                    $"mobPulled={mobDx:0.00}b, bargeMoved={bargeDx:0.00}b, peakTether={peakTetherN:0}N, streak={maxStreak} ticks");
                mob.Die(EnumDespawnReason.Removed);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 2b. Multi-harpoon on 1 entity + active harpoon server tick cost (< 150 us/tick p10)
            {
                var p1 = Stone(36, 12, -2);
                var p2 = Stone(36, 12, 2);
                var mob = SpawnCreature(new Vec3d(h.O.X + 46, h.Surface + 12.0, h.O.Z), "atlasMassKg", 240.0);
                var r1 = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(p1, 0.5), p1), RopeEnd.ToEntity(mob.EntityId, new Vec3d(0, 0.8, 0)), 11.0, 11.0);
                var r2 = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(p2, 0.5), p2), RopeEnd.ToEntity(mob.EntityId, new Vec3d(0, 0.8, 0)), 11.0, 11.0);
                for (int i = 0; i < 20; i++)
                {
                    mob.ServerPos.Motion.Set(4.0 / 60.0, 0, 0);
                    mob.Pos.SetFrom(mob.ServerPos);
                    Run(0.05);
                    mob.ServerPos.X += mob.ServerPos.Motion.X * 3.0;
                    mob.Pos.SetFrom(mob.ServerPos);
                }
                bool multiOk = double.IsFinite(mob.ServerPos.X) && r1.Tension > 10 && r2.Tension > 10 && mob.WatchedAttributes.GetDouble("atlasTetherN", 0) > 10;
                // Measure real 2-substep 50 ms server tick cost of a single active entity-tethered harpoon line (RopeYard.Step * 2 + FlushEntityTethers).
                atlas.RemoveRope(r2.Id);
                mob.ServerPos.SetPos(h.O.X + 44.5, h.Surface + 12.0, h.O.Z);
                mob.Pos.SetFrom(mob.ServerPos);
                var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
                var yardObj = sys.GetType().GetField("ropes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sys);
                var stepMi = yardObj.GetType().GetMethod("Step", BindingFlags.Public | BindingFlags.Instance);
                Action<double> stepFn = stepMi.GetParameters().Length == 2
                    ? ((Action<double, IReadOnlySet<Guid>>)Delegate.CreateDelegate(typeof(Action<double, IReadOnlySet<Guid>>), yardObj, stepMi)) is var fn2 ? (dt => fn2(dt, null)) : null
                    : (Action<double>)Delegate.CreateDelegate(typeof(Action<double>), yardObj, stepMi);
                var flushFn = (Action)Delegate.CreateDelegate(typeof(Action), yardObj, yardObj.GetType().GetMethod("FlushEntityTethers", BindingFlags.Public | BindingFlags.Instance));
                // Warm up across 4 rounds (1600 ticks + brief yields) so .NET 10 TieredPGO finishes full Tier-1 JIT promotion of RopeYard.Step/RopeLine.Pull.
                for (int round = 0; round < 4; round++)
                {
                    for (int w = 0; w < 400; w++)
                    {
                        mob.ServerPos.Motion.Set(0, 0, (w % 20 < 10 ? 1.5 : -1.5) / 60.0);
                        stepFn(0.025); stepFn(0.025); flushFn();
                        mob.ServerPos.Z += mob.ServerPos.Motion.Z * 3.0;
                        mob.Pos.SetFrom(mob.ServerPos);
                    }
                    yield return 0.05;
                }
                // Use repo's Toil.Now (QueryThreadCycleTime) so concurrent peer VintagestoryServer processes don't skew wall-clock measurements.
                var times = new double[200];
                var flushTimes = new double[200];
                for (int k = 0; k < times.Length; k++)
                {
                    mob.ServerPos.Motion.Set(0, 0, (k % 20 < 10 ? 1.5 : -1.5) / 60.0);
                    double t0 = Toil.Now;
                    stepFn(0.025);
                    stepFn(0.025);
                    double t1 = Toil.Now;
                    flushFn();
                    double t2 = Toil.Now;
                    times[k] = (t2 - t0) * 1000.0;
                    flushTimes[k] = (t2 - t1) * 1000.0;
                    mob.ServerPos.Z += mob.ServerPos.Motion.Z * 3.0;
                    mob.Pos.SetFrom(mob.ServerPos);
                }
                Array.Sort(times);
                Array.Sort(flushTimes);
                double p10Us = times[times.Length / 10];
                double flushP50 = flushTimes[flushTimes.Length / 2];
                var lineObj = r1.GetType().GetProperty("Line", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r1);
                var rlType = lineObj.GetType();
                int rPieces = (int)rlType.GetProperty("Pieces").GetValue(lineObj);
                int rCuts = (int)rlType.GetMethod("Cuts").Invoke(lineObj, new object[] { 0.025 });
                bool rAsleep = (bool)rlType.GetField("Asleep").GetValue(lineObj);
                Check("multi-harpoon shares one EntityWeight cleanly and single active harpoon stays < 150 us/tick p10",
                    multiOk && p10Us < 150.0,
                    $"multiOk={multiOk}(T1={r1.Tension:0}N T2={r2.Tension:0}N), activeHarpoon p10={p10Us:0.0} us/tick (median={times[times.Length / 2]:0.0} us, flushP50={flushP50:0.0} us, pcs={rPieces}, cuts={rCuts}, asleep={rAsleep})");
                mob.Die(EnumDespawnReason.Removed);
                ba.SetBlock(0, p1); ba.SetBlock(0, p2);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 3. Unanchored skiff (3 t) vs massive Elder dragon (12 t via aetherMassKg) + pull-out + snap
            {
                var skiff = Load(new Vec3d(h.O.X + 35, h.Surface + 0.5, h.O.Z), Raft(3, 2, (x, z) => "planks-aged-ud"));
                var dragon = SpawnCreature(new Vec3d(h.O.X + 47, h.Surface + 6.0, h.O.Z + 1.0), "aetherMassKg", 12000.0);
                Run(1.0);
                double skiffX0 = skiff.Position.X;
                var sLocal = new Vec3d(3.0, 0.8, 1.0);
                var sW = skiff.LocalToWorld(sLocal);
                var dW = dragon.ServerPos.XYZ.AddCopy(0, 1.5, 0);
                double len = sW.DistanceTo(dW) + 0.2;
                bool cameOffFired = false, brokeFired = false;
                void OnCameOff(IRope r, bool endB) { cameOffFired = true; }
                void OnBroke(IRope a, IRope b) { brokeFired = true; }
                atlas.RopeCameOff += OnCameOff;
                atlas.RopeBroke += OnBroke;
                try
                {
                    var harpoon = atlas.AddRope(Coil("steel"),
                        RopeEnd.ToEntity(dragon.EntityId, new Vec3d(0, 1.5, 0), pullOutNewtons: 25000),
                        RopeEnd.ToBody(skiff.Id, sLocal, new BlockPos(2, 0, 1, 0)),
                        len, len, new[] { dW, sW });
                    // Dragon ramps flight thrust smoothly east (+X up to 5 b/s) so the unanchored 3 t skiff accelerates smoothly without shock-ripping the 25 kN harpoon!
                    for (int i = 0; i < 80; i++)
                    {
                        double targetSpeed = Math.Min(5.0, (i + 1) * 0.12);
                        double curX = dragon.ServerPos.Motion.X * 60.0;
                        double nextX = curX + (targetSpeed - curX) * 0.25;
                        dragon.ServerPos.Motion.Set(nextX / 60.0, 0, 0);
                        dragon.Pos.SetFrom(dragon.ServerPos);
                        Run(0.05);
                        dragon.ServerPos.X += dragon.ServerPos.Motion.X * 3.0;
                        dragon.Pos.SetFrom(dragon.ServerPos);
                    }
                    double skiffDragged = skiff.Position.X - skiffX0;
                    bool stayedAttachedWhileDragging = harpoon.A.Tie == RopeTie.Entity;

                    // Now anchor the skiff -> tension spikes past 25 kN pullOutNewtons -> harpoon tears free (RopeCameOff) without snapping the 98 kN steel chain!
                    skiff.IsAnchored = true;
                    cameOffFired = false; brokeFired = false;
                    for (int i = 0; i < 60 && harpoon.A.Tie == RopeTie.Entity; i++)
                    {
                        dragon.ServerPos.Motion.Set(10.0 / 60.0, 0, 0);
                        dragon.Pos.SetFrom(dragon.ServerPos);
                        Run(0.05);
                        dragon.ServerPos.X += 0.45;
                        dragon.Pos.SetFrom(dragon.ServerPos);
                    }
                    bool pullOutOk = cameOffFired && !brokeFired && harpoon.A.Tie == RopeTie.Loose;
                    double clearedTether = dragon.WatchedAttributes.GetDouble("atlasTetherN", 99);
                    atlas.RemoveRope(harpoon.Id);

                    // Re-tether with pullOutNewtons = 0 on a 4 t flax line against anchored skiff -> line snaps (RopeBroke)!
                    dW = dragon.ServerPos.XYZ.AddCopy(0, 1.5, 0);
                    sW = skiff.LocalToWorld(sLocal);
                    double len2 = sW.DistanceTo(dW);
                    var flaxLine = atlas.AddRope(Coil("flax"),
                        RopeEnd.ToEntity(dragon.EntityId, new Vec3d(0, 1.5, 0), pullOutNewtons: 0),
                        RopeEnd.ToBody(skiff.Id, sLocal, new BlockPos(2, 0, 1, 0)),
                        len2, len2, new[] { dW, sW });
                    brokeFired = false;
                    for (int i = 0; i < 60 && !brokeFired; i++)
                    {
                        dragon.ServerPos.Motion.Set(12.0 / 60.0, 0, 0);
                        dragon.Pos.SetFrom(dragon.ServerPos);
                        Run(0.05);
                        dragon.ServerPos.X += 0.55;
                        dragon.Pos.SetFrom(dragon.ServerPos);
                    }
                    Check("12 t flying creature drags 3 t unanchored skiff; anchoring rips out at pullOutNewtons and snaps flax when pullOut=0",
                        skiffDragged > 2.5 && stayedAttachedWhileDragging && pullOutOk && clearedTether == 0 && brokeFired,
                        $"skiffDragged={skiffDragged:0.00}b, pullOut={pullOutOk}(clearedTether={clearedTether:0}), flaxBroke={brokeFired}");
                }
                finally { atlas.RopeCameOff -= OnCameOff; atlas.RopeBroke -= OnBroke; }
                dragon.Die(EnumDespawnReason.Removed);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 4. Creature death & missing/stale entity ID fire RopeCameOff & clear tether attributes
            {
                var post = Stone(38, 12, 0);
                var mob = SpawnCreature(new Vec3d(h.O.X + 42, h.Surface + 12, h.O.Z + 0.5), null, 0);
                var rope = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(post, 0.5), post), RopeEnd.ToEntity(mob.EntityId, new Vec3d(0, 0.6, 0)), 5.0, 5.0);
                var staleRope = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(post, 0.5), post), RopeEnd.ToEntity(999999999L, new Vec3d(double.NaN, 0, 0)), 5.0, 5.0);
                bool nanSanitized = double.IsFinite(staleRope.B.At.X) && double.IsFinite(staleRope.B.At.Y) && double.IsFinite(staleRope.B.At.Z);
                bool diedCameOff = false, staleCameOff = false;
                void OnOff(IRope r, bool endB)
                {
                    if (r.Id == rope.Id && endB) diedCameOff = true;
                    if (r.Id == staleRope.Id && endB) staleCameOff = true;
                }
                atlas.RopeCameOff += OnOff;
                try
                {
                    Run(0.4);
                    mob.Die(EnumDespawnReason.Death);
                    Run(0.6);
                    bool detached = diedCameOff && rope.B.Tie == RopeTie.Loose && mob.WatchedAttributes.GetDouble("atlasTetherN", 0) == 0;
                    bool staleDetached = staleCameOff && staleRope.B.Tie == RopeTie.Loose;
                    Check("creature death & missing entity ID cleanly detach RopeTie.Entity, fire RopeCameOff, sanitize NaN offset, and clear atlasTetherN",
                        detached && staleDetached && nanSanitized,
                        $"cameOff={diedCameOff}, endB={rope.B.Tie}, tetherN={mob.WatchedAttributes.GetDouble("atlasTetherN", 0):0}, stale={staleDetached}, nanSafe={nanSanitized}");
                }
                finally { atlas.RopeCameOff -= OnOff; }
                ba.SetBlock(0, post);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 5. Zipline physics (StepZiplineSpeed & ReleaseVelocity) & Iron/Steel ItemTrolley + Rests()
            {
                var ironItem = sapi.World.GetItem(new AssetLocation("ropewerks:trolley-iron")) as ItemTrolley;
                var steelItem = sapi.World.GetItem(new AssetLocation("ropewerks:trolley-steel")) as ItemTrolley;
                bool modesOk = ironItem?.TraverseMode == RopeTraverse.Zipline && steelItem?.TraverseMode == RopeTraverse.FastZipline;

                var rvType = atlas.GetType().Assembly.GetType("AtlasCore.Client.RopeView");
                var v3Type = atlas.GetType().Assembly.GetType("AtlasCore.Physics.V3");
                var stepZip = rvType.GetMethod("StepZiplineSpeed", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                var relVel = rvType.GetMethod("ReleaseVelocity", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                double SimZip(RopeTraverse m, double sinY, double sec, bool fwd, bool brake)
                {
                    double v = 0;
                    for (int i = 0; i < (int)(sec / 0.02); i++)
                        v = (double)stepZip.Invoke(null, new object[] { v, sinY, 0.02, m, fwd, false, brake, 1.0 });
                    return v;
                }
                double vIronSlope = SimZip(RopeTraverse.Zipline, -0.35, 6.0, false, false);
                double vSteelSlope = SimZip(RopeTraverse.FastZipline, -0.35, 6.0, false, false);
                double vLevelKick = SimZip(RopeTraverse.Zipline, 0.0, 3.0, true, false);
                double vBraked = vSteelSlope;
                for (int i = 0; i < 80; i++)
                    vBraked = (double)stepZip.Invoke(null, new object[] { vBraked, -0.35, 0.02, RopeTraverse.FastZipline, false, false, true, 1.0 });

                // Verify ReleaseVelocity does not double-count zipline tangent speed and clamps <= 22 b/s.
                object MakeV3(double x, double y, double z) => Activator.CreateInstance(v3Type, x, y, z);
                double V3Len(object v) => (double)v3Type.GetProperty("Length").GetValue(v);
                double relStatic = V3Len(relVel.Invoke(null, new object[] { MakeV3(0, 0, 0), MakeV3(1, 0, 0), 11.0, RopeTraverse.Zipline }));
                double relMoving = V3Len(relVel.Invoke(null, new object[] { MakeV3(4, 0, 0), MakeV3(1, 0, 0), 11.0, RopeTraverse.FastZipline }));
                double relClamped = V3Len(relVel.Invoke(null, new object[] { MakeV3(15, 0, 0), MakeV3(1, 0, 0), 18.0, RopeTraverse.FastZipline }));
                bool relOk = Math.Abs(relStatic - 11.0) < 0.01 && Math.Abs(relMoving - 15.0) < 0.01 && Math.Abs(relClamped - 22.0) < 0.01;

                bool activeHelp = ironItem?.GetHeldInteractionHelp(new DummySlot(new ItemStack(ironItem))).Length > 0;
                sapi.ObjectCache["villagers.off"] = new[] { "ropewerks" };
                bool restedHelp;
                try { restedHelp = ironItem?.GetHeldInteractionHelp(new DummySlot(new ItemStack(ironItem))).Length == 0; }
                finally { sapi.ObjectCache.Remove("villagers.off"); }

                Check("iron & steel trolleys accelerate smoothly under gravity (14 vs 18 b/s), preserve exact release momentum, brake, and honor Rests()",
                    modesOk && vIronSlope > 12.0 && vIronSlope <= 14.01 && vSteelSlope > vIronSlope + 2.5 && vSteelSlope <= 18.01 && vLevelKick >= 4.0 && Math.Abs(vBraked) < 0.5 && relOk && activeHelp && restedHelp,
                    $"ironSlope={vIronSlope:0.0} steelSlope={vSteelSlope:0.0} b/s, levelKick={vLevelKick:0.0}, braked={vBraked:0.00}, rel={relStatic:0.0}/{relMoving:0.0}/{relClamped:0.0}, rests={activeHelp}/{restedHelp}");
                yield return .05;
            }

            // ------------------------------------------------------------ 6. Long-range (75 b) & swept moving-hull raycast (RaycastSubGridsSegment)
            {
                var target = Load(new Vec3d(h.O.X + 115, h.Surface + 18, h.O.Z), Raft(3, 3, (x, z) => "planks-aged-ud"));
                target.IsAnchored = true;
                // Position is LocalCenterOfMass (1.5, 0.5, 1.5), so world box is [113.5..116.5] x [17.5..18.5] x [-1.5..+1.5].
                var orig = new Vec3d(h.O.X + 40, h.Surface + 18.0, h.O.Z);
                var hitFar = atlas.RaycastSubGrids(orig, new Vec3d(1, 0, 0), 100.0);
                bool farOk = hitFar != null && hitFar.Body.Id == target.Id && hitFar.Distance > 70.0 && hitFar.Distance < 80.0;

                // Moving 1-block-tall hull moving +Y from Y=13.5..14.5 (PrevPosition) to Y=15.0..16.0 (Position):
                // a static raycast at Y=14.6 misses the hull at Position, while swept RaycastSubGridsSegment catches the crossing!
                target.IsAnchored = false;
                var p0 = new Vec3d(h.O.X + 50, h.Surface + 15.5, h.O.Z);
                Place(target, p0);
                target.GetType().GetProperty("PrevPosition").SetValue(target, p0.AddCopy(0, -1.5, 0));
                var segFrom = new Vec3d(h.O.X + 47, h.Surface + 14.6, h.O.Z);
                var segTo = new Vec3d(h.O.X + 53, h.Surface + 14.6, h.O.Z);
                var staticMiss = atlas.RaycastSubGrids(segFrom, segTo - segFrom, 6.0);
                var segHit = atlas.RaycastSubGridsSegment(segFrom, segTo);
                var nanHit = atlas.RaycastSubGridsSegment(new Vec3d(double.NaN, 0, 0), new Vec3d(1, 0, 0));
                bool segOk = staticMiss == null && segHit != null && segHit.Body.Id == target.Id && nanHit == null;

                Check("long-range 100 b raycast and swept segment raycast hit moving hulls without tunneling and reject NaN",
                    farOk && segOk,
                    $"farHit={farOk}(dist={hitFar?.Distance:0.0}b), staticMiss={staticMiss == null}, sweptHit={segOk}(dist={segHit?.Distance:0.00}b)");
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 7. Fang & Forge zero-DLL harpoon rope interop (cut both halves, Chain chisel+hammer, CoilUp/TakeEnd/FitHook blocked)
            {
                var pA = Stone(38, 10, 0);
                var pB = Stone(44, 10, 0);
                who.Body.Pos.SetPos(h.O.X + 41, h.Surface + 10.5, h.O.Z + 1.5);
                var harpoonSpec = new RopeSpec { Kind = "fangforge:harpoonbolt-iron", Texture = "ropewerks:rope/flax", Thickness = 0.07, KgPerBlock = 0.35, Breaks = 39240, Stretch = 0.08, Grip = RopeGrip.Rope, Chain = false };
                var hRope = atlas.AddRope(harpoonSpec, RopeEnd.ToWorld(Mid(pA, 0.5), pA), RopeEnd.ToWorld(Mid(pB, 0.5), pB), 6.5, 6.5);
                hRope.Note = "fangforge:harpoon:player1:iron:15000";
                bool detected = RopeSystem.IsHarpoonRope(hRope);

                // CoilUp on a Fang & Forge harpoon rope (even if using a RopeWerks Spec.Kind) must be refused server-side!
                who.Slot.Itemstack = null;
                SendDeed(who.Player, new RopeDeed { Rope = hRope.Id.ToString("N"), What = RopeAct.CoilUp, EndB = false });
                bool coilBlocked = atlas.GetRope(hRope.Id) != null;

                // Knife cutting on a Fang & Forge harpoon rope must preserve harpoon note on Piece 2 so BOTH halves stay cuttable & protected!
                var knife = sapi.World.GetItem(new AssetLocation("game:knife-generic-iron"))
                    ?? sapi.World.Items.FirstOrDefault(i => i?.Tool == EnumTool.Knife);
                who.Slot.Itemstack = new ItemStack(knife);
                bool canCut = RopeSystem.Cuts(who.Player, hRope);
                int countBefore = atlas.Ropes.Count;
                SendDeed(who.Player, new RopeDeed { Rope = hRope.Id.ToString("N"), What = RopeAct.Cut, Along = 3.2 });
                bool cutSucceeded = atlas.Ropes.Count == countBefore + 1;
                var piece2 = atlas.Ropes.FirstOrDefault(r => r.Id != hRope.Id);
                bool piece2Harpoon = piece2 != null && RopeSystem.IsHarpoonRope(piece2);
                bool piece2CanCut = piece2 != null && RopeSystem.Cuts(who.Player, piece2);
                // Guard TakeEnd & FitHook on loose end of Piece 2 (even with RopeWerks Spec.Kind)
                var flaxHarpoon = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(pA, 0.5), pA), RopeEnd.Loose(), 5.0, 5.0);
                flaxHarpoon.Note = "fangforge:harpoon:dupcheck:flax:8000";
                who.Slot.Itemstack = null;
                SendDeed(who.Player, new RopeDeed { Rope = flaxHarpoon.Id.ToString("N"), What = RopeAct.TakeEnd, EndB = true });
                bool takeEndBlocked = flaxHarpoon.B.Tie == RopeTie.Loose && who.Slot.Empty;
                SendDeed(who.Player, new RopeDeed { Rope = flaxHarpoon.Id.ToString("N"), What = RopeAct.CoilUp, EndB = true });
                bool flaxCoilBlocked = atlas.GetRope(flaxHarpoon.Id) != null;
                var hookItem = sapi.World.GetBlock(new AssetLocation("ropewerks:hook-north"));
                who.Slot.Itemstack = new ItemStack(hookItem);
                SendDeed(who.Player, new RopeDeed { Rope = flaxHarpoon.Id.ToString("N"), What = RopeAct.FitHook, EndB = true });
                bool fitHookBlocked = !HookOps.HasHook(flaxHarpoon, true);

                // Chain = true Fang & Forge harpoon rejects knife alone and cuts cleanly with chisel + offhand hammer!
                var chainSpec = new RopeSpec { Kind = "fangforge:harpoonbolt-steel", Texture = "ropewerks:rope/steel", Thickness = 0.08, KgPerBlock = 1.6, Breaks = 98100, Stretch = 0.005, Grip = RopeGrip.Rope, Chain = true };
                var cRope = atlas.AddRope(chainSpec, RopeEnd.ToWorld(Mid(pA, 0.5), pA), RopeEnd.ToWorld(Mid(pB, 0.5), pB), 6.5, 6.5);
                cRope.Note = "fangforge:harpoon:player1:steel:30000";
                who.Slot.Itemstack = new ItemStack(knife);
                bool chainRejectsKnife = !RopeSystem.Cuts(who.Player, cRope);
                var chisel = sapi.World.Items.FirstOrDefault(i => i?.Tool == EnumTool.Chisel);
                var hammer = sapi.World.Items.FirstOrDefault(i => i?.Tool == EnumTool.Hammer);
                who.Slot.Itemstack = new ItemStack(chisel);
                who.Player.InventoryManager.OffhandHotbarSlot.Itemstack = new ItemStack(hammer);
                bool chainAllowsChiselHammer = RopeSystem.Cuts(who.Player, cRope);
                int beforeChainCut = atlas.Ropes.Count;
                SendDeed(who.Player, new RopeDeed { Rope = cRope.Id.ToString("N"), What = RopeAct.Cut, Along = 3.2 });
                bool chainCutOk = atlas.Ropes.Count == beforeChainCut + 1;
                who.Player.InventoryManager.OffhandHotbarSlot.Itemstack = null;

                Check("Fang & Forge harpoon interop protects CoilUp/TakeEnd/FitHook, preserves note on Piece 2, and cuts rope (knife) & chain (chisel+hammer)",
                    detected && coilBlocked && canCut && cutSucceeded && piece2Harpoon && piece2CanCut && takeEndBlocked && flaxCoilBlocked && fitHookBlocked && chainRejectsKnife && chainAllowsChiselHammer && chainCutOk,
                    $"det={detected}, p2Note={piece2Harpoon}/cut={piece2CanCut}, guards={coilBlocked}/{takeEndBlocked}/{flaxCoilBlocked}/{fitHookBlocked}, chain={chainRejectsKnife}/{chainAllowsChiselHammer}/{chainCutOk}");
                ba.SetBlock(0, pA); ba.SetBlock(0, pB);
                Clear(); yield return .05;
            }
        }

        // ------------------------------------------------------------ Save/Reload restart persistence & stale-entity cleanup for RopeTie.Entity (hzpr / hzprb)
        IEnumerable<double> BeforeHarpoonRestart()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var post = Stone(38, 12, 0);
            var type = sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path.Contains("sheep"));
            var mob = sapi.World.ClassRegistry.CreateEntity(type);
            mob.ServerPos.SetPos(h.O.X + 43, h.Surface + 12.2, h.O.Z + 0.5);
            mob.Pos.SetFrom(mob.ServerPos);
            sapi.World.SpawnEntity(mob);
            var rope = atlas.AddRope(Coil("steel"), RopeEnd.ToWorld(Mid(post, 0.5), post), RopeEnd.ToEntity(mob.EntityId, new Vec3d(0, 0.7, 0), pullOutNewtons: 12000), 6.0, 6.0);
            rope.Note = "fangforge:harpoon:restart:steel:12000";
            Run(1.0);
            sapi.WorldManager.SaveGame.StoreData("hzp.restart.eid", BitConverter.GetBytes(mob.EntityId));
            Check("before restart: RopeTie.Entity harpoon rope saved with PullOutNewtons=12000",
                atlas.Ropes.Count == 1 && rope.B.Tie == RopeTie.Entity && Math.Abs(rope.B.PullOutNewtons - 12000) < 1,
                $"ropes={atlas.Ropes.Count}, endB={rope.B.Tie}, pullOut={rope.B.PullOutNewtons:0}");
            yield return .2;
        }

        IEnumerable<double> AfterHarpoonRestart()
        {
            Blow(_ => new Vec3d()); yield return 3.0;
            long eid = BitConverter.ToInt64(sapi.WorldManager.SaveGame.GetData("hzp.restart.eid"), 0);
            var rope = atlas.Ropes.FirstOrDefault(r => RopeSystem.IsHarpoonRope(r));
            bool entAlive = sapi.World.GetEntityById(eid) is { Alive: true };
            Run(1.0);
            // If entity persisted alive -> PullOutNewtons & RopeTie.Entity restored intact; if entity despawned -> cleanly detached to Loose without error!
            bool ok = rope != null && (entAlive
                ? (rope.B.Tie == RopeTie.Entity && rope.B.EntityId == eid && Math.Abs(rope.B.PullOutNewtons - 12000) < 1)
                : (rope.B.Tie == RopeTie.Loose));
            Check("after restart: RopeTie.Entity restores PullOutNewtons when entity persists (or detaches cleanly if gone)",
                ok,
                $"ropeFound={rope != null}, entAlive={entAlive}, endB={rope?.B.Tie}, pullOut={rope?.B.PullOutNewtons:0}");
            sapi.World.BlockAccessor.SetBlock(0, At(38, 0).UpCopy(12));
            Clear(); yield return .1;
        }
    }
}
