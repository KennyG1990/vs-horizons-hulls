using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>The practice ship without her balloon: a ring on the middle burner instead, and all the cloth in hand.</summary>
        (BlockPos Ring, int Cloth) Unsewn(BlockPos c, string onto = "horizonshulls:mouth")
        {
            Room(); var ba = sapi.World.BlockAccessor; h.Airship(c); int cloth = 0; for (int x = -30; x <= 30; x++) for (int y = 1; y <= 36; y++) for (int z = -16; z <= 16; z++) { var p = c.AddCopy(x, y, z); var b = ba.GetBlock(p); if (b is BlockBalloonCloth) cloth++; if (b is BlockBalloonCloth || b is BlockRigging) ba.SetBlock(0, p); }
            var ring = c.AddCopy(0, 2, 0); ba.SetBlock(h.Id(onto), ring); return (ring, cloth);
        }

        /// <summary>The ring on the ship, for somebody who comes to fill it by hand.</summary>
        public static BlockPos Ring; public static int InHand;
        IEnumerable<double> Launderette(Vintagestory.API.Server.IServerPlayer p)
        {
            Clear(); Ring = null; Blow(_ => new Vec3d(2, 0, .7)); yield return .5; var ba = sapi.World.BlockAccessor; var c = At(60, 45); c.Y = ba.GetTerrainMapheightAt(c) + 1; var here = p != null ? new[] { p } : sapi.World.AllOnlinePlayers.Cast<Vintagestory.API.Server.IServerPlayer>().ToArray(); int seat = 0;
            foreach (var q in here) { if (p == null) { sapi.Permissions.SetRole(q, "admin"); q.WorldData.CurrentGameMode = EnumGameMode.Creative; q.WorldData.FreeMove = q.Entity.Controls.IsFlying = true; q.BroadcastPlayerData(); } q.Entity.TeleportToDouble(c.X + 2 + 3 * seat++, c.Y + 2, c.Z + 12); } yield return 2; var (ring, cloth) = Unsewn(c, "game:air"); InHand = cloth;
            foreach (var who in here) { var bar = who.InventoryManager.GetHotbarInventory(); for (int i = 0; i < 10; i++) { bar[i].Itemstack = i == 0 ? new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:mouth"))) : i == 9 ? new ItemStack(sapi.World.GetItem(new AssetLocation("horizonshulls:canvas-red")), 64) : i < 8 ? new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:balloon-" + (i == 1 ? "red" : "plain"))), 64) : null; bar[i].MarkDirty(); } }
            Ring = ring; Log($"WAITING for {cloth} blocks of cloth"); while (true) yield return 1;
        }

        // a balloon sewn onto a ring: no cloth lost, no cloth made, and it flies like the one that was built by hand
        IEnumerable<double> SewnOn()
        {
            Clear(); Blow(_ => new Vec3d()); var ba = sapi.World.BlockAccessor; var tick = typeof(MouthEntity).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Instance); MouthEntity At(BlockPos p) => ba.GetBlockEntity(p) as MouthEntity; void Pass(BlockPos p, double sec) { for (double t = 0; t < sec; t += .25) tick.Invoke(At(p), new object[] { .25f }); } int Hung(BlockPos p) { int n = 0; for (int x = -30; x <= 30; x++) for (int y = 0; y <= 40; y++) for (int z = -30; z <= 30; z++) if (ba.GetBlock(p.AddCopy(x, y, z)) is BlockBalloonCloth) n++; return n; }
            foreach (var (cloth, stretched) in new[] { (100, false), (600, false), (2200, false), (2200, true), (6000, true) }) { var w = System.Diagnostics.Stopwatch.StartNew(); var e = SewnBag.From(cloth, stretched, true); double ms = w.Elapsed.TotalMilliseconds; double ball = 4 / 3.0 * Math.PI * e.Long * e.Wide * e.Wide; Check($"{cloth} blocks of cloth, {(stretched ? "long" : "round")}: as large as they are enough for", e.Skin.Count <= cloth && e.Skin.Count > cloth * .93 && Math.Abs(e.Volume / ball - 1) < .12 && e.Skin.Distinct().Count() == e.Skin.Count && ms < 400, $"{2 * e.Long:0} long, {2 * e.Wide:0} wide, {e.Skin.Count} used, {e.Volume} blocks of air, worked out in {ms:0} ms"); }
            Check("too little cloth is no balloon", SewnBag.From(59, false, true) == null, $"59 blocks");
            // the ship as she was built by hand, to compare
            var hand = Flyer(45, h.Surface + 1, 0); double byHand = hand.Body.Bags[0].Volume, handLift = hand.MostLift; Clear(); yield return .05;
            var c = new BlockPos(h.O.X + 45, h.Surface + 1, h.O.Z, 0); var (ring, have) = Unsewn(c); var mouth = At(ring); Check("the ring is on the burner and empty", mouth != null && mouth.Cloth == 0 && !mouth.Fill(null), $"{have} blocks of cloth in hand"); if (mouth == null) yield break;
            mouth.Sew("plain", have - 300); mouth.Sew("red", 300); typeof(MouthEntity).GetProperty("Stretched").SetValue(mouth, true); int before = mouth.Cloth; double kg = mouth.Kg;
            var stone = ring.AddCopy(3, 12, 0); ba.SetBlock(h.Id("game:rock-granite"), stone); bool blocked = !mouth.Fill(null); ba.SetBlock(0, stone); Check("something stands in the way: it does not fill", blocked && mouth.State == MouthState.Folded, $"{mouth.State}");
            bool lit = mouth.Fill(null); Pass(ring, mouth.Takes / 2); double half = mouth.Filled; int none = Hung(ring); var tree = new TreeAttribute(); mouth.ToTreeAttributes(tree); var copy = new MouthEntity { Block = mouth.Block, Pos = ring }; copy.FromTreeAttributes(tree, sapi.World); Check("saved and loaded while it fills, it goes on from there", lit && copy.State == MouthState.Filling && copy.Cloth == before && Math.Abs(copy.Filled - half) < .01 && none == 0, $"{copy.Filled:0} of {copy.Takes:0} s, {copy.Cloth} blocks, {none} standing already");
            var took = System.Diagnostics.Stopwatch.StartNew(); Pass(ring, mouth.Takes / 2 + .5); double set = took.Elapsed.TotalMilliseconds; int hung = Hung(ring), over = mouth.Cloth; Check("then it stands, and every block of cloth is accounted for", mouth.State == MouthState.Full && hung + over == before && over < before * .07, $"{hung} hang, {over} left over, {before} sewn on; ring weighed {kg:0} kg and now {mouth.Kg:0}; set in {set:0} ms"); yield return .5;
            int fullDrops = mouth.Stacks().Sum(st => st.StackSize);
            Check("breaking a Full ring still drops its leftover cloth (zero loss)", fullDrops == over && Math.Abs(mouth.Kg - (8 + over * .25)) < 1e-6, $"drops={fullDrops}, over={over}, kg={mouth.Kg:0.00}");
            // Helper: tie real zigzag flax stays from hull rails to overhead balloon cloth (prevents fore/aft slide, just like Harbour.Airship).
            int TieBalloonRopes(BlockPos origin, int minX, int maxX, int railY, int railZ)
            {
                int tied = 0;
                var spec = new RopeSpec { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = 4 * 9810, KgPerBlock = .35, Straight = true };
                int midX = (minX + maxX) / 2;
                var pairs = new[] { (minX, minX - 2), (minX, minX + 2), (midX, midX - 2), (midX, midX + 2), (maxX, maxX - 2), (maxX, maxX + 2) };
                foreach (int z in new[] { -railZ, railZ })
                    foreach (var (hx, tx) in pairs)
                    {
                        var low = origin.AddCopy(hx, railY, z);
                        if (ba.GetBlock(low).Id == 0) continue;
                        BlockPos top = null; double bestD2 = double.MaxValue;
                        for (int bx = tx - 3; bx <= tx + 3; bx++)
                            for (int by = railY + 2; by <= railY + 14; by++)
                                for (int bz = z - 3; bz <= z + 3; bz++)
                                {
                                    var p = origin.AddCopy(bx, by, bz);
                                    if (ba.GetBlock(p) is not BlockBalloonCloth) continue;
                                    double d2 = (bx - tx) * (bx - tx) + (by - railY) * (by - railY) + (bz - z) * (bz - z);
                                    if (d2 < bestD2) { bestD2 = d2; top = p; }
                                }
                        if (top == null) continue;
                        Vec3d a = low.ToVec3d().Add(.5, 1.03, .5), b = top.ToVec3d().Add(.5, -.03, .5);
                        if (atlas.AddRope(spec, RopeEnd.ToWorld(a, low), RopeEnd.ToWorld(b, top), a.DistanceTo(b), a.DistanceTo(b), new[] { a, b }) != null) tied++;
                    }
                return tied;
            }
            var again = Hung(ring); mouth.Fold(null); int gone = Hung(ring); Check("folded up again, all of it is back", gone == 0 && mouth.Cloth == before && mouth.State == MouthState.Folded, $"{again} hung, {gone} left there, {mouth.Cloth} in the ring"); mouth.Fill(null); Pass(ring, mouth.Takes + .5); yield return .5;
            // Casting off BEFORE tying ropes to the sewn balloon MUST be refused!
            bool untiedRefused = !yard.CastOff(null, c.AddCopy(6, 1, 0), out _);
            var readyUntied = yard.Ready(c.AddCopy(6, 1, 0));
            Check("casting off a sewn balloon before tying ropes is refused", untiedRefused && readyUntied != null && readyUntied[0] == "balloon-untied", $"refused={untiedRefused}, why={readyUntied?[0]}");
            int sewnStays = TieBalloonRopes(c, -5, 3, 1, 2);
            // Pre-scanned Ship Overview Ready(capstan, lang, blocks, balloons) must agree with CastOff after ropes are tied (C1)!
            var preBuild = HorizonsHulls.Overview.Gather.Take(sapi, atlas, c.AddCopy(6, 1, 0), out _);
            var readyPreScanned = preBuild != null ? yard.Ready(c.AddCopy(6, 1, 0), "en", preBuild.Blocks, preBuild.BalloonSeeds.ToList()) : new[] { "take-failed", "" };
            Check("Ship Overview pre-scanned Ready accepts a player-roped sewn balloon", readyPreScanned == null, $"why={readyPreScanned?[0]}, balloons={preBuild?.BalloonSeeds.Count()}");
            yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); if (s == null) { Check("she is launched", false, $"not (stays={sewnStays})"); yield break; } s.RaiseAnchor(); Warm(s, .97); double sewnAir = s.Bags.Count > 0 ? s.Bags[0].Volume : 0; Up(s, 12);
            Check("launched with player-tied ropes, she carries what the one built by hand carries, and flies", sewnStays >= 4 && s.Balloons.Count == 1 && s.Bags.Count == 1 && Math.Abs(sewnAir / byHand - 1) < .08 && Math.Abs(s.MostLift / handLift - 1) < .08 && s.Height(ba) > 9, $"stays={sewnStays}, balloons={s.Balloons.Count}, {sewnAir:0} blocks of air, by hand {byHand:0}; lifts {s.MostLift:0} kg, by hand {handLift:0}; weighs {s.Mass:0}; {s.Height(ba):0.0} up, tilt {Tilt(s.Body):0.0}"); yield return .05; Clear();
            // Standalone physical rigging-block attachment (no RopeWerks ropes): connecting hull to overhead bag with BlockRigging satisfies Ready & launches as one rigid body!
            {
                (ring, have) = Unsewn(c); mouth = At(ring); mouth.Sew("plain", have); typeof(MouthEntity).GetProperty("Stretched").SetValue(mouth, true);
                mouth.Fill(null); Pass(ring, mouth.Takes + .5); yield return .2;
                var rigUntied = yard.Ready(c.AddCopy(6, 1, 0));
                int rigId = h.Id("horizonshulls:rigging");
                // Find balloon cloth columns directly above hull rail cells and run vertical rigging columns straight down to the rail.
                int rigCols = 0;
                for (int dz = -2; dz <= 2; dz += 4)
                    for (int dx = -5; dx <= 3 && rigCols < 4; dx += 2)
                    {
                        var rail = c.AddCopy(dx, 1, dz);
                        if (ba.GetBlock(rail).Id == 0) continue;
                        BlockPos topCloth = null;
                        for (int dy = 2; dy <= 18 && topCloth == null; dy++)
                            if (ba.GetBlock(c.AddCopy(dx, dy, dz)) is BlockBalloonCloth) topCloth = c.AddCopy(dx, dy, dz);
                        if (topCloth == null) continue;
                        for (int y = rail.Y + 1; y < topCloth.Y; y++) ba.SetBlock(rigId, new BlockPos(rail.X, y, rail.Z, 0));
                        rigCols++;
                    }
                var rigReady = yard.Ready(c.AddCopy(6, 1, 0));
                bool rigLaunched = yard.CastOff(null, c.AddCopy(6, 1, 0), out var sRig);
                Check("connecting a sewn balloon with physical rigging blocks satisfies Ready and launches as a single rigid body",
                    rigUntied != null && rigCols > 0 && rigReady == null && rigLaunched && sRig != null && sRig.Balloons.Count == 0 && sRig.Bags.Count == 1,
                    $"before={rigUntied?[0]}, cols={rigCols}, after={rigReady?[0]}, launched={rigLaunched}, balloons={sRig?.Balloons.Count}, bags={sRig?.Bags.Count}");
                if (!rigLaunched) mouth.Fold(null);
                Clear(); Room(); yield return .05;
            }
            // a corner of it torn off before it is folded: that much is missing
            (ring, have) = Unsewn(c); mouth = At(ring); mouth.Sew("blue", 900); mouth.Fill(null); Pass(ring, mouth.Takes + .5); int stood = Hung(ring) + mouth.Cloth; int torn = 0; for (int y = 30; y > 4 && torn < 5; y--) for (int x = -3; x <= 3 && torn < 5; x++) { var p = ring.AddCopy(x, y, 0); if (ba.GetBlock(p) is BlockBalloonCloth) { ba.SetBlock(0, p); torn++; } } mouth.Fold(null); Check("what was torn off is missing when it is folded", stood == 900 && mouth.Cloth == 900 - torn, $"{torn} torn off, {mouth.Cloth} of {stood} back"); foreach (var q in mouth.Stacks()) if (q.StackSize > 64) Check("it falls out in stacks", false, $"{q.StackSize}"); ba.SetBlock(0, ring); Room(); yield return .05;

            // #44 & Open-Throat Redesign: Two rings over two burners make one long envelope with two open throats (zero narrow cloth tube!)
            // 1. Geometry across min/max spans (4, 6, 10, 18, 24), alongX and alongZ, out-of-range (3, 25), and Skin strictly subset of Space!
            foreach (var (cloth2, span2, ax) in new[] { (600, 4, true), (700, 6, false), (1800, 10, true), (2400, 18, false), (5200, 24, true) })
            {
                var w2 = System.Diagnostics.Stopwatch.StartNew();
                var e2 = SewnBag.FromTwo(cloth2, span2, ax);
                double ms2 = w2.Elapsed.TotalMilliseconds;
                var spaceSet = e2?.Space.ToHashSet();
                bool skinInSpace = e2 != null && e2.Skin.All(sc => spaceSet.Contains(sc));
                bool noClothTube = e2 != null && e2.Skin.All(sc => sc.Y >= SewnBag.ThroatY);
                var t1Center = new Vec3i(0, SewnBag.ThroatY, 0);
                var t2Center = ax ? new Vec3i(span2, SewnBag.ThroatY, 0) : new Vec3i(0, SewnBag.ThroatY, span2);
                bool openThroats = e2 != null && !e2.Skin.Contains(t1Center) && !e2.Skin.Contains(t2Center) && e2.ThroatWide >= 1.0 && e2.ThroatLong >= 1.0;
                Check($"two rings {span2} apart ({(ax ? "X" : "Z")}), {cloth2} cloth: open throats, zero cloth tube & Skin subset of Space",
                    e2 != null && noClothTube && openThroats && skinInSpace && e2.Skin.Count <= cloth2 && e2.Skin.Distinct().Count() == e2.Skin.Count && ms2 < 400,
                    $"{2 * e2?.Long:0} long, {2 * e2?.Wide:0} wide, throat {2 * e2?.ThroatLong:0.0}x{2 * e2?.ThroatWide:0.0}, {e2?.Skin.Count} used, noTube={noClothTube}, open={openThroats}, skinInSpace={skinInSpace}, {e2?.Volume} air, {ms2:0} ms");
            }
            // Round Montgolfier teardrop: zero cloth below ThroatY, open center at ThroatY, wider equator above throat!
            {
                var td = SewnBag.From(900, false, true);
                bool noTube = td != null && td.Round && td.Skin.All(sc => sc.Y >= SewnBag.ThroatY);
                bool openBottom = td != null && !td.Skin.Contains(new Vec3i(0, SewnBag.ThroatY, 0)) && td.Skin.Any(sc => sc.Y == SewnBag.ThroatY);
                double rimR = td == null ? 0 : td.Skin.Where(sc => sc.Y == SewnBag.ThroatY).Max(sc => Math.Sqrt(sc.X * sc.X + sc.Z * sc.Z));
                double maxR = td == null ? 0 : td.Skin.Max(sc => Math.Sqrt(sc.X * sc.X + sc.Z * sc.Z));
                bool ringsWide = td != null && td.Rings()[0].Y >= SewnBag.ThroatY - SewnBag.Rim - .05 && td.Rings()[0].X >= 1.1;
                Check("round Montgolfier teardrop has open throat, zero tube, and wider equator",
                    noTube && openBottom && maxR > rimR + 1.5 && ringsWide,
                    $"rimR={rimR:0.0}, maxR={maxR:0.0}, ring0=({td?.Rings()[0].X:0.0}, y={td?.Rings()[0].Y:0.0})");
            }
            Check("out-of-range spans (3, 25) and too-little cloth refused",
                SewnBag.FromTwo(1000, 3, true) == null && SewnBag.FromTwo(6000, 25, true) == null
                && SewnBag.FromTwo(SewnBag.MinClothForTwo(10) - 1, 10, true) == null,
                $"min10={SewnBag.MinClothForTwo(10)}");

            // 2. Symmetry for 3 rings in a row (distances 6 and 10 -> closest 2 pair, 3rd stays unpaired) + alongZ pairing!
            Room();
            int oakId = h.Id("horizonshulls:plywood-pine"), burnId = h.Id("horizonshulls:burner"), mouthId = h.Id("horizonshulls:mouth");
            var sym0 = new BlockPos(h.O.X + 45, h.Surface + 3, h.O.Z - 16, 0);
            var sym1 = sym0.AddCopy(0, 0, 6);
            var sym2 = sym0.AddCopy(0, 0, 16);
            foreach (var sp in new[] { sym0, sym1, sym2 }) { ba.SetBlock(burnId, sp.DownCopy()); ba.SetBlock(mouthId, sp); }
            var sm0 = At(sym0); var sm1 = At(sym1); var sm2 = At(sym2);
            Check("alongZ pairing & 3-ring nearest-partner symmetry",
                sm0.HasPartner && sm0.PartnerPos.Equals(sym1) && sm1.HasPartner && sm1.PartnerPos.Equals(sym0) && !sm2.HasPartner,
                $"sm0->{sm0.PartnerPos}, sm1->{sm1.PartnerPos}, sm2Has={sm2.HasPartner}");
            foreach (var sp in new[] { sym0, sym1, sym2 }) { ba.SetBlock(0, sp); ba.SetBlock(0, sp.DownCopy()); }

            // 3. Build a lightweight long airship hull floating on the water with two burners 10 blocks apart and a mouth ring on each.
            var c2 = new BlockPos(h.O.X + 45, h.Surface, h.O.Z, 0);
            for (int x = -4; x <= 14; x++)
                for (int z = -2; z <= 2; z++)
                {
                    ba.SetBlock(oakId, c2.AddCopy(x, 0, z));
                    if (Math.Abs(z) == 2 || x == -4 || x == 14) ba.SetBlock(oakId, c2.AddCopy(x, 1, z));
                }
            ba.SetBlock(h.Id("horizonshulls:helm-east"), c2.AddCopy(13, 1, 0));
            ba.SetBlock(h.Id("horizonshulls:capstan"), c2.AddCopy(12, 1, 0));
            var ring1 = c2.AddCopy(0, 2, 0);
            var ring2 = c2.AddCopy(10, 2, 0);
            ba.SetBlock(burnId, ring1.DownCopy());
            ba.SetBlock(burnId, ring2.DownCopy());
            ba.SetBlock(mouthId, ring1);
            ba.SetBlock(mouthId, ring2);
            var m1 = At(ring1); var m2 = At(ring2);
            Check("two rings over two burners discover each other as a pair",
                m1 != null && m2 != null && m1.HasPartner && m2.HasPartner && m1.PartnerPos.Equals(ring2) && m2.PartnerPos.Equals(ring1),
                $"m1->{m1?.PartnerPos}, m2->{m2?.PartnerPos}");
            if (m1 != null && m2 != null)
            {
                m1.Sew("plain", 1500);
                m2.Sew("red", 900);
                int total2 = 2400;

                // Missing partner burner refuses fill!
                ba.SetBlock(oakId, ring2.DownCopy());
                bool noSecondBurner = !m1.Fill(null);
                ba.SetBlock(burnId, ring2.DownCopy());
                Check("two-ring pair refuses to fill if second ring lacks a burner",
                    noSecondBurner && m1.State == MouthState.Folded && m2.State == MouthState.Folded,
                    $"refused={noSecondBurner}");

                // Obstruction at upper hose height y=4 above ring1 MUST refuse fill (C2)!
                var hoseObs = ring1.AddCopy(0, 4, 0);
                ba.SetBlock(h.Id("game:rock-granite"), hoseObs);
                bool hoseBlocked = !m2.Fill(null);
                bool hoseIntact = ba.GetBlock(hoseObs).Code.Path == "rock-granite";
                ba.SetBlock(0, hoseObs);
                Check("obstruction at upper hose height (y=4) refuses fill and is not destroyed",
                    hoseBlocked && hoseIntact && m1.State == MouthState.Folded,
                    $"blocked={hoseBlocked}, intact={hoseIntact}");

                // Fill started from SECONDARY ring lights BOTH rings and consolidates all 2400 cloth!
                bool lit2 = m2.Fill(null);
                Pass(ring1, m1.Takes / 2);
                double half2 = m1.Filled;
                var t1 = new TreeAttribute(); m1.ToTreeAttributes(t1);
                var t2 = new TreeAttribute(); m2.ToTreeAttributes(t2);
                var r1Copy = new MouthEntity { Block = m1.Block, Pos = ring1.Copy() }; r1Copy.Initialize(sapi); r1Copy.FromTreeAttributes(t1, sapi.World);
                var r2Copy = new MouthEntity { Block = m2.Block, Pos = ring2.Copy() }; r2Copy.Initialize(sapi); r2Copy.FromTreeAttributes(t2, sapi.World);
                Check("two-ring envelope saved and loaded mid-fill keeps exact cloth, state and relative pairing",
                    lit2 && r1Copy.State == MouthState.Filling && r2Copy.State == MouthState.Filling
                    && r1Copy.Cloth + r2Copy.Cloth == total2 && Math.Abs(r1Copy.Filled - half2) < .01
                    && r1Copy.LockedPartnerPos.Equals(ring2) && r2Copy.LockedPartnerPos.Equals(ring1)
                    && !r1Copy.IsSecondaryLocked && r2Copy.IsSecondaryLocked,
                    $"m1={r1Copy.State}({r1Copy.Cloth}->{r1Copy.LockedPartnerPos}), m2={r2Copy.State}({r2Copy.Cloth}->{r2Copy.LockedPartnerPos})");

                // Finish filling -> both rings Full, clear open air right above rings (no 1x1 tube), open throat rim stands at y>=ThroatY, 100% cloth accounted for!
                int expectedVol = m1.Shape?.Volume ?? 0;
                Pass(ring1, m1.Takes / 2 + .5);
                int hung2 = 0;
                for (int x = -25; x <= 35; x++)
                    for (int y = 0; y <= 40; y++)
                        for (int z = -25; z <= 25; z++)
                            if (ba.GetBlock(ring1.AddCopy(x, y, z)) is BlockBalloonCloth) hung2++;
                bool clearAir1 = ba.GetBlock(ring1.UpCopy()).Id == 0 && ba.GetBlock(ring1.AddCopy(0, 2, 0)).Id == 0 && ba.GetBlock(ring1.AddCopy(0, 3, 0)).Id == 0;
                bool clearAir2 = ba.GetBlock(ring2.UpCopy()).Id == 0 && ba.GetBlock(ring2.AddCopy(0, 2, 0)).Id == 0 && ba.GetBlock(ring2.AddCopy(0, 3, 0)).Id == 0;
                bool throat1Rim = Enumerable.Range(-4, 9).Any(dx => Enumerable.Range(-4, 9).Any(dz => Enumerable.Range(SewnBag.ThroatY, 4).Any(dy => ba.GetBlock(ring1.AddCopy(dx, dy, dz)) is BlockBalloonCloth)));
                bool throat2Rim = Enumerable.Range(-4, 9).Any(dx => Enumerable.Range(-4, 9).Any(dz => Enumerable.Range(SewnBag.ThroatY, 4).Any(dy => ba.GetBlock(ring2.AddCopy(dx, dy, dz)) is BlockBalloonCloth)));
                int leftDrops = m1.Stacks().Sum(st => st.StackSize) + m2.Stacks().Sum(st => st.StackSize);
                Check("two-ring envelope stands with open throats (zero cloth tube), 0 cloth lost, and Full drops keep leftover",
                    m1.State == MouthState.Full && m2.State == MouthState.Full && clearAir1 && clearAir2 && throat1Rim && throat2Rim
                    && hung2 + m1.Cloth + m2.Cloth == total2 && leftDrops == m1.Cloth + m2.Cloth,
                    $"hung={hung2}, left={m1.Cloth + m2.Cloth}, drops={leftDrops}, clear={clearAir1}/{clearAir2}, rim={throat1Rim}/{throat2Rim}, total={total2}");

                // Fold from secondary ring -> every single block returns!
                m2.Fold(null);
                int leftInWorld = 0;
                for (int x = -25; x <= 35; x++)
                    for (int y = 0; y <= 40; y++)
                        for (int z = -25; z <= 25; z++)
                            if (ba.GetBlock(ring1.AddCopy(x, y, z)) is BlockBalloonCloth) leftInWorld++;
                Check("folding two-ring envelope from either ring returns every block of cloth",
                    leftInWorld == 0 && m1.State == MouthState.Folded && m2.State == MouthState.Folded
                    && m1.Cloth + m2.Cloth == total2,
                    $"world={leftInWorld}, cloth={m1.Cloth + m2.Cloth}/{total2}");

                // Re-fill, tear 7 blocks, fold -> exactly 7 missing!
                m1.Fill(null); Pass(ring1, m1.Takes + .5);
                int torn2 = 0;
                for (int y = 30; y > 4 && torn2 < 7; y--)
                    for (int x = 0; x <= 10 && torn2 < 7; x++)
                    {
                        var p = ring1.AddCopy(x, y, 0);
                        if (ba.GetBlock(p) is BlockBalloonCloth) { ba.SetBlock(0, p); torn2++; }
                    }
                m1.Fold(null);
                Check("tearing a two-ring envelope before folding deducts exact torn blocks",
                    torn2 == 7 && m1.Cloth + m2.Cloth == total2 - torn2,
                    $"torn={torn2}, cloth={m1.Cloth + m2.Cloth}/{total2 - torn2}");

                // Re-fill, tie real ropes, launch -> fly & rotate 90 deg -> LayUp -> Fold cleanly after rotation/translation (C3)!
                m1.Sew("plain", torn2);
                m1.Fill(null); Pass(ring1, m1.Takes + .5); yield return .2;
                int twoStays = TieBalloonRopes(c2, -2, 12, 1, 2);
                bool launched2 = yard.CastOff(null, c2.AddCopy(12, 1, 0), out var s2);
                if (launched2 && s2 != null)
                {
                    s2.RaiseAnchor(); Warm(s2, .97);
                    double air2 = s2.Bags.Count > 0 ? s2.Bags[0].Volume : 0;
                    Up(s2, 10);
                    Check("launched two-ring ship has one long envelope matching hand-built lift and flies",
                        twoStays >= 4 && s2.Balloons.Count == 1 && s2.Bags.Count == 1 && Math.Abs(air2 / Math.Max(1, expectedVol) - 1) < .10 && s2.Height(ba) > 7,
                        $"stays={twoStays}, balloons={s2.Balloons.Count}, bags={s2.Bags.Count}, air={air2:0} (want ~{expectedVol}), lift={s2.MostLift:0} kg, mass={s2.Mass:0} kg, h={s2.Height(ba):0.0}");

                    // Rotate 90 deg, shift over wide open harbour water (Position.Y = keelY + s2.Keel!), land cleanly, LayUp, and Fold from secondary ring (C3)!
                    var rot90 = s2.Trip.UprightQuat(Math.PI / 2);
                    var targetHullPos = new Vec3d(h.O.X + 55, h.Surface + 0.8 + s2.Keel, h.O.Z + 2);
                    var oldHullPos = s2.Body.Position.Clone();
                    s2.Body.SetPose(targetHullPos, rot90);
                    foreach (var bBag in s2.Balloons)
                    {
                        var rel = bBag.Position - oldHullPos;
                        bBag.SetPose(targetHullPos + new Vec3d(-rel.Z, rel.Y, rel.X), rot90);
                    }
                    s2.Body.LinearVelocity = new Vec3d();
                    s2.Body.AngularVelocity = new Vec3d();
                    foreach (var bag in s2.Bags) bag.Vent(100);
                    s2.Climb = -1;
                    for (int k = 0; k < 120 && s2.Flying; k++) Run(.1);
                    s2.Climb = 0;
                    s2.Body.LinearVelocity = new Vec3d();
                    s2.Body.AngularVelocity = new Vec3d();
                    bool laidUp2 = yard.LayUp(null, s2);
                    yield return .2;
                    var foundRings = new List<MouthEntity>();
                    for (int x = 25; x <= 85; x++)
                        for (int y = -2; y <= 14; y++)
                            for (int z = -25; z <= 30; z++)
                                if (ba.GetBlockEntity(new BlockPos(h.O.X + x, h.Surface + y, h.O.Z + z, 0)) is MouthEntity me) foundRings.Add(me);
                    MouthEntity primAfter = foundRings.FirstOrDefault(r => !r.IsSecondaryLocked);
                    MouthEntity secAfter = foundRings.FirstOrDefault(r => r.IsSecondaryLocked);
                    bool pairedAfter = primAfter != null && secAfter != null && primAfter.HasPartner && secAfter.HasPartner
                        && primAfter.PartnerPos.Equals(secAfter.Pos) && secAfter.PartnerPos.Equals(primAfter.Pos);
                    bool foldedAfter = secAfter != null && secAfter.Fold(null);
                    int clothAfter = (primAfter?.Cloth ?? 0) + (secAfter?.Cloth ?? 0);
                    Check("two-ring pairing survives CastOff -> 90 deg rotation/shift -> LayUp -> Fold with 0 loss",
                        laidUp2 && foundRings.Count == 2 && pairedAfter && foldedAfter
                        && primAfter.State == MouthState.Folded && secAfter.State == MouthState.Folded
                        && clothAfter == total2,
                        $"laidUp={laidUp2} (fly={s2.Flying}, h={s2.Height(ba):0.0}), rings={foundRings.Count}, paired={pairedAfter}, folded={foldedAfter}, cloth={clothAfter}/{total2}");
                    foreach (var r in foundRings) { ba.SetBlock(0, r.Pos); ba.SetBlock(0, r.Pos.DownCopy()); }
                    Clear();
                }
                else Check("launched two-ring ship has one long envelope matching hand-built lift and flies", false, $"CastOff failed");

                // 4. Partner break + replace while Full does NOT deadlock Fold (M5)!
                var d1 = new BlockPos(h.O.X + 45, h.Surface + 3, h.O.Z + 18, 0);
                var d2 = d1.AddCopy(6, 0, 0);
                ba.SetBlock(burnId, d1.DownCopy()); ba.SetBlock(burnId, d2.DownCopy());
                ba.SetBlock(mouthId, d1); ba.SetBlock(mouthId, d2);
                var dm1 = At(d1); var dm2 = At(d2);
                dm1.Sew("green", 700);
                dm1.Fill(null); Pass(d1, dm1.Takes + .5);
                // Break primary and place a fresh empty Folded ring at d1.
                int droppedLeftover = dm1.Stacks().Sum(st => st.StackSize);
                ba.SetBlock(0, d1);
                ba.SetBlock(mouthId, d1);
                var freshPrim = At(d1);
                bool noFalsePair = !dm2.HasPartner && !freshPrim.HasPartner;
                bool recoveredFold = dm2.Fold(null);
                Check("breaking and replacing primary while Full does not deadlock secondary Fold",
                    noFalsePair && recoveredFold && dm2.State == MouthState.Folded && dm2.Cloth + droppedLeftover == 700,
                    $"noFalsePair={noFalsePair}, folded={recoveredFold}, cloth={dm2.Cloth}+{droppedLeftover}/700");
                ba.SetBlock(0, d1); ba.SetBlock(0, d2); ba.SetBlock(0, d1.DownCopy()); ba.SetBlock(0, d2.DownCopy());

                // 5. Land-claim protection: stranger cannot steal cloth via partner ring, fill into claim, or fold claimed balloon (C1)!
                var lcPos1 = new BlockPos(h.O.X + 45, h.Surface + 3, h.O.Z - 12, 0);
                var lcPos2 = lcPos1.AddCopy(6, 0, 0);
                ba.SetBlock(burnId, lcPos1.DownCopy()); ba.SetBlock(burnId, lcPos2.DownCopy());
                ba.SetBlock(mouthId, lcPos1); ba.SetBlock(mouthId, lcPos2);
                var lm1 = At(lcPos1); var lm2 = At(lcPos2);
                lm1.Sew("yellow", 800);
                var claim = new LandClaim
                {
                    OwnedByEntityId = 0,
                    OwnedByPlayerUid = "mouth-victim-uid",
                    LastKnownOwnerName = "Victim",
                    Areas = new List<Cuboidi> { new(lcPos1.X - 1, lcPos1.Y - 2, lcPos1.Z - 1, lcPos1.X + 2, lcPos1.Y + 20, lcPos1.Z + 2) }
                };
                sapi.World.Claims.Add(claim);
                try
                {
                    var stranger = Person("mouth-stranger-uid", 990201).Player;
                    lm2.Use(stranger);
                    bool noTheft = lm1.Cloth == 800 && lm2.Cloth == 0;
                    bool deniedFill = !lm2.Fill(stranger);
                    // Now fill legitimately (as null/owner), then stranger attempts to Fold from unclaimed lcPos2 -> MUST deny!
                    lm1.Fill(null); Pass(lcPos1, lm1.Takes + .5);
                    bool deniedFold = !lm2.Fold(stranger) && lm1.State == MouthState.Full;
                    Check("land claims block partner cloth theft, unauthorized Fill, and unauthorized Fold",
                        noTheft && deniedFill && deniedFold,
                        $"noTheft={noTheft} (lm1={lm1.Cloth}, lm2={lm2.Cloth}), deniedFill={deniedFill}, deniedFold={deniedFold}");
                    lm1.Fold(null);
                }
                finally
                {
                    sapi.World.Claims.Remove(claim);
                    ba.SetBlock(0, lcPos1); ba.SetBlock(0, lcPos2);
                    ba.SetBlock(0, lcPos1.DownCopy()); ba.SetBlock(0, lcPos2.DownCopy());
                }
                // 6. Multi-burner cluster: 3 burners in a row with 3 adjacent mouths unify as ONE cluster (not a distant pair), fill, and fold with 0 loss!
                var cl0 = new BlockPos(h.O.X + 45, h.Surface + 3, h.O.Z - 20, 0);
                var cl1 = cl0.AddCopy(1, 0, 0);
                var cl2 = cl0.AddCopy(2, 0, 0);
                foreach (var cp in new[] { cl0, cl1, cl2 }) { ba.SetBlock(burnId, cp.DownCopy()); ba.SetBlock(mouthId, cp); }
                var cm0 = At(cl0); var cm1 = At(cl1); var cm2 = At(cl2);
                var clInfo = cm1.Cluster;
                cm0.Sew("plain", 500);
                cm2.Sew("red", 400);
                bool unifiedCluster = clInfo.HasBurner && clInfo.WidthX == 3 && clInfo.DepthZ == 1
                    && !cm0.HasPartner && !cm1.HasPartner && !cm2.HasPartner
                    && cm1.TotalCloth == 900;
                bool clLit = cm1.Fill(null); // triggered from the empty middle mouth -> consolidates all 900 cloth into owner!
                var clOwner = cm0.ClusterOwner();
                Pass(clOwner.Pos, clOwner.Takes + .5);
                int clHung = 0;
                for (int x = -15; x <= 18; x++)
                    for (int y = 0; y <= 32; y++)
                        for (int z = -15; z <= 15; z++)
                            if (ba.GetBlock(cl0.AddCopy(x, y, z)) is BlockBalloonCloth) clHung++;
                bool clZeroTube = ba.GetBlock(cl0.UpCopy()).Id == 0 && ba.GetBlock(cl1.UpCopy()).Id == 0 && ba.GetBlock(cl2.UpCopy()).Id == 0;
                bool clFolded = cm2.Fold(null); // fold from opposite end mouth
                int clBack = cm0.Cloth + cm1.Cloth + cm2.Cloth;
                Check("3-burner row with 3 adjacent mouths unifies cleanly (1 envelope, wide throat, 0 cloth loss)",
                    unifiedCluster && clLit && clZeroTube && clHung > 750 && clFolded && clBack == 900,
                    $"w={clInfo.WidthX}x{clInfo.DepthZ}, lit={clLit}, zeroTube={clZeroTube}, hung={clHung}, folded={clFolded}, back={clBack}/900");

                // 7. C3: breaking active Full owner mouth on a 3-mouth cluster transfers Full ownership so surviving mouths can Fold and CastOff!
                bool clLit2 = cm0.Fill(null);
                var clOwner2 = cm0.ClusterOwner();
                Pass(clOwner2.Pos, clOwner2.Takes + .5);
                int c3Drop = clOwner2.Stacks().Sum(st => st.StackSize);
                ba.SetBlock(0, clOwner2.Pos); // break active owner while Full!
                var c3Surv = At(cl1);
                bool c3HandedOff = c3Surv != null && c3Surv.State == MouthState.Full;
                // Also verify C1: TryAttachOverheads refuses rather than silently truncating on radius or block-cap overflow!
                var limList = new List<BlockPos> { cl1 };
                bool c1RadRefused = !MouthEntity.TryAttachOverheads(ba, limList, cl1, maxRadius: 4, maxBlocks: 12000, out var c1RadErr) && !string.IsNullOrEmpty(c1RadErr);
                var capList = new List<BlockPos> { cl1 };
                bool c1CapRefused = !MouthEntity.TryAttachOverheads(ba, capList, cl1, maxRadius: 64, maxBlocks: 40, out var c1CapErr) && !string.IsNullOrEmpty(c1CapErr);
                var okList = new List<BlockPos> { cl1 };
                bool c1OkAttached = MouthEntity.TryAttachOverheads(ba, okList, cl1, maxRadius: 64, maxBlocks: 12000, out _) && okList.Count > 750;
                bool c3Folded = c3Surv != null && c3Surv.Fold(null);
                int c3Back = (c3Surv?.Cloth ?? 0) + (At(cl2)?.Cloth ?? 0) + c3Drop;
                Check("breaking Full owner mouth transfers Full to surviving sibling and TryAttachOverheads refuses overflow",
                    clLit2 && c3HandedOff && c1RadRefused && c1CapRefused && c1OkAttached && c3Folded && c3Back == 900,
                    $"handedOff={c3HandedOff}, radRefused={c1RadRefused}, capRefused={c1CapRefused}, okAttached={okList.Count}, folded={c3Folded}, back={c3Back}/900");
                foreach (var cp in new[] { cl0, cl1, cl2 }) { ba.SetBlock(0, cp); ba.SetBlock(0, cp.DownCopy()); }

                // 8. C2: 1x1 mouth does NOT reserve West/North adjacent blocks (-1,1..3,0) or (0,1..3,-1)
                var wnPos = new BlockPos(h.O.X + 45, h.Surface + 3, h.O.Z - 26, 0);
                ba.SetBlock(burnId, wnPos.DownCopy()); ba.SetBlock(mouthId, wnPos);
                int stoneId = h.Id("game:rock-granite");
                for (int y = 1; y <= 3; y++) { ba.SetBlock(stoneId, wnPos.AddCopy(-1, y, 0)); ba.SetBlock(stoneId, wnPos.AddCopy(0, y, -1)); }
                var wnm = At(wnPos); wnm.Sew("plain", 600);
                bool wnLit = wnm.Fill(null);
                if (wnLit) { Pass(wnPos, wnm.Takes + .5); wnm.Fold(null); }
                Check("1x1 mouth Fill succeeds with adjacent blocks 1 West and 1 North (no off-by-one Space column)", wnLit, $"lit={wnLit}");
                for (int y = 1; y <= 3; y++) { ba.SetBlock(0, wnPos.AddCopy(-1, y, 0)); ba.SetBlock(0, wnPos.AddCopy(0, y, -1)); }
                ba.SetBlock(0, wnPos); ba.SetBlock(0, wnPos.DownCopy());

                // 9. M4: SeedOverheadCloth / Fold / TryAttachOverheads does NOT capture an unrelated balloon 6 blocks away
                var nb1 = new BlockPos(h.O.X + 45, h.Surface + 3, h.O.Z - 32, 0);
                var nb2 = nb1.AddCopy(6, 0, 0);
                ba.SetBlock(burnId, nb1.DownCopy()); ba.SetBlock(mouthId, nb1);
                ba.SetBlock(burnId, nb2.DownCopy()); ba.SetBlock(mouthId, nb2);
                // Put cloth ONLY over nb2 (5 blocks above nb2, 6 blocks horizontally away from nb1 — outside nb1's throat radius)
                var foreignCloth = new List<BlockPos>();
                int blueClothId = h.Id("horizonshulls:balloon-blue");
                for (int dx = 0; dx <= 1; dx++) for (int dz = 0; dz <= 1; dz++)
                {
                    var fp = nb2.AddCopy(dx, 4, dz);
                    ba.SetBlock(blueClothId, fp);
                    foreignCloth.Add(fp);
                }
                var nbm1 = At(nb1);
                typeof(MouthEntity).GetProperty("State").SetValue(nbm1, MouthState.Full);
                var nbAttach = new List<BlockPos> { nb1 };
                MouthEntity.TryAttachOverheads(ba, nbAttach, nb1, 64, 12000, out _);
                nbm1.Fold(null);
                bool foreignIntact = foreignCloth.All(fp => ba.GetBlock(fp) is BlockBalloonCloth) && nbm1.Cloth == 0 && nbAttach.Count == 1;
                Check("unrelated cloth 6 blocks away is not captured by Fold or TryAttachOverheads", foreignIntact, $"attached={nbAttach.Count}, stole={nbm1.Cloth}, intact={foreignCloth.Count(fp => ba.GetBlock(fp) is BlockBalloonCloth)}/{foreignCloth.Count}");
                foreach (var fp in foreignCloth) ba.SetBlock(0, fp);
                ba.SetBlock(0, nb1); ba.SetBlock(0, nb1.DownCopy()); ba.SetBlock(0, nb2); ba.SetBlock(0, nb2.DownCopy());

                // 10. M5: 4x1 cluster never produces an inverted funnel, and two-bay Space covers bay 2's full 3x1 burner column
                var f4Small = SewnBag.From(120, false, true, 4, 1, 0, 0);
                var f4Med = SewnBag.From(450, false, true, 4, 1, 0, 0);
                bool noInverted = (f4Small == null || f4Small.Wide >= Math.Max(f4Small.ThroatLong, f4Small.ThroatWide) * 1.15)
                    && f4Med != null && f4Med.Wide >= Math.Max(f4Med.ThroatLong, f4Med.ThroatWide) * 1.15;
                var twoBayCl = SewnBag.FromTwo(1800, 10, true, 1, 1, 0, 0, 3, 1, 0, 0);
                bool bay2ColCovered = twoBayCl != null
                    && twoBayCl.Space.Any(v => v.X == 9 && v.Y == 2 && v.Z == 0)
                    && twoBayCl.Space.Any(v => v.X == 11 && v.Y == 2 && v.Z == 0);
                Check("4x1 cluster keeps equator wider than throat and two-bay Space covers bay 2's full cluster column",
                    noInverted && bay2ColCovered,
                    $"4x1Small={(f4Small == null ? "null" : $"{f4Small.Wide:0.0}/{f4Small.ThroatLong:0.0}")}, 4x1Med={(f4Med == null ? "null" : $"{f4Med.Wide:0.0}/{f4Med.ThroatLong:0.0}")}, bay2Col={bay2ColCovered}");
            }
            Clear(); Room(); yield return .05;
        }
    }
}
