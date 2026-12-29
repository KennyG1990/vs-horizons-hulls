using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// Builds a ~10,000-block flying floating base (within the real production 12,000-block &amp; 64-reach limits)
        /// with two floors, rooms, chests, helm, capstan, engine/shaft/propeller, rudder, and a properly proportioned heated balloon.
        /// </summary>
        BlockPos BuildFloatingBase10k(BlockPos c, out int hullCount, out int clothCount, out double bagAir)
        {
            var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            int plank = h.Id("horizonshulls:plywood-kapok");
            int red = h.Id("horizonshulls:balloon-red");
            int burner = h.Id("horizonshulls:burner");
            int rig = h.Id("horizonshulls:rigging");
            int n = 0, m = 0;
            void Set(int x, int y, int z, int id) { ba.SetBlock(id, c.AddCopy(x, y, z)); n++; }

            const int half = 17, side = 8, floors = 1; // 35 x 17, 2 decks (lower cargo/living hall + upper flight deck)
            for (int f = 0; f <= floors; f++)
                for (int x = -half; x <= half; x++)
                    for (int z = -side; z <= side; z++)
                    {
                        bool stairs = f > 0 && x is >= 2 and <= 4 && z == 1;
                        if (!stairs) Set(x, f * 4, z, plank);
                        bool rim = Math.Abs(x) == half || Math.Abs(z) == side;
                        if (f == floors) { if (rim) Set(x, f * 4 + 1, z, plank); continue; }
                        if (rim || x % 8 == 0 && z % 4 != 1 || z % 8 == 0 && x % 4 != 1)
                            for (int y = 1; y <= 3; y++)
                                if (!(x is >= -1 and <= 5 && Math.Abs(z) < 3)) Set(x, f * 4 + y, z, plank);
                    }

            int deck = floors * 4 + 1;
            // Flight deck controls (midships capstan keeps all balloon ends comfortably inside Reach = 64) & twin stern drivetrains
            Set(4, deck, 0, h.Id("horizonshulls:helm-east"));
            var cap = c.AddCopy(2, deck, 0);
            Set(2, deck, 0, h.Id("horizonshulls:capstan"));
            foreach (int ez in new[] { -3, 3 })
            {
                Set(-half + 4, deck, ez, h.Id("horizonshulls:engine-east"));
                Set(-half + 3, deck, ez, h.Id("game:woodenaxle-we"));
                Set(-half + 2, deck, ez, h.Id("game:woodenaxle-we"));
                Set(-half + 1, deck, ez, h.Id("horizonshulls:propeller-east"));
            }
            Set(-half - 1, deck, 0, h.Id("horizonshulls:rudder-east"));

            // Ellipsoidal balloon enclosing ~80,500 blocks of air (~8,350 cloth blocks -> total ~10,300 blocks inside 12,000 cap & 64 reach)
            const double lift = 80500.0;
            bagAir = 0;
            double r = Math.Pow(lift / (4.0 / 3.0 * Math.PI * 2.4 * 1.45), 1.0 / 3.0);
            double a = 2.4 * r, w = 1.45 * r;
            int under = deck + 4, mid = under + (int)Math.Ceiling(r) - 1;
            int burners = 8;
            bool In(int x, int y, int z) { double p = x / a, q = (y - mid) / r, s = z / w; return p * p + q * q + s * s < 1.0; }
            bool Mouth(int x, int y, int z) => y < mid - r * .5 && z == 0 && Enumerable.Range(0, burners).Any(i => Math.Abs(x - (i * 4 - (burners - 1) * 2)) <= 1);
            for (int x = -(int)a - 1; x <= (int)a + 1; x++)
                for (int y = under - 2; y <= mid + (int)r + 1; y++)
                    for (int z = -(int)w - 1; z <= (int)w + 1; z++)
                    {
                        if (!In(x, y, z)) continue;
                        bagAir++;
                        if (In(x + 1, y, z) && In(x - 1, y, z) && In(x, y + 1, z) && In(x, y - 1, z) && In(x, y, z + 1) && In(x, y, z - 1) || Mouth(x, y, z)) continue;
                        ba.SetBlock(red, c.AddCopy(x, y, z));
                        m++;
                    }
            for (int i = 0; i < burners; i++)
            {
                int bx = i * 4 - (burners - 1) * 2;
                if (bx is 2 or 4) bx += 1; // keep clear of midships capstan & helm
                Set(bx, deck, 0, burner);
            }
            for (int x = -half; x <= half; x += 6)
                foreach (int z in new[] { -side, side })
                {
                    int y = deck + 1;
                    while (y < mid && !In(x, y, z)) y++;
                    if (y < mid) for (int k = deck + 1; k < y; k++) Set(x, k, z, rig);
                }
            for (int x = -half / 2; x <= half / 2; x += Math.Max(6, half))
            {
                int y = deck + 1;
                while (y < mid && !In(x, y, 1)) y++;
                for (int k = deck + 1; k < y; k++) Set(x, k, 1, rig);
            }
            ba.Commit();

            // Place working chests on the lower deck
            int chests = 0;
            for (int x = -half + 2; x < half - 6 && chests < 12; x += 4)
                for (int z = -side + 2; z < side - 1 && chests < 12; z += 5)
                {
                    var q = c.AddCopy(x, 1, z);
                    if (sapi.World.BlockAccessor.GetBlock(q).Id != 0) continue;
                    sapi.World.BlockAccessor.SetBlock(h.Id("game:chest-east"), q);
                    n++; chests++;
                }
            hullCount = n;
            clothCount = m;
            return cap;
        }

        /// <summary>
        /// #26 &amp; #13: Real production limit refusal checks (Reach = 64, MaxBlocksPerGrid = 12,000)
        /// plus end-to-end 10,000-block floating base test (launch &lt; 500 ms, two riders, live build/break,
        /// live chest cargo weight, flight &lt; 4 ms/tick, anchoring in wind, and clean LayUp).
        /// </summary>
        IEnumerable<double> Base10kTests()
        {
            Clear(); Room(); Blow(_ => new Vec3d(2.0, 0, 0.5));
            yield return .3;
            var ba = sapi.World.BlockAccessor;
            int plank = h.Id("horizonshulls:plywood-kapok");
            int capId = h.Id("horizonshulls:capstan");
            int helmId = h.Id("horizonshulls:helm-east");
            double Ms(Action a) { var w = Stopwatch.StartNew(); a(); return w.Elapsed.TotalMilliseconds; }

            // 1. Negative check: over-reach (> 64 blocks from capstan) is refused with exact limit message.
            {
                var origin = new BlockPos(h.O.X + 45, h.Surface + 24, h.O.Z - 26, 0);
                var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int dx = 0; dx <= 66; dx++) bulk.SetBlock(plank, origin.AddCopy(dx, 0, 0));
                bulk.SetBlock(capId, origin.AddCopy(0, 1, 0));
                bulk.SetBlock(helmId, origin.AddCopy(1, 1, 0));
                bulk.Commit();
                yield return .1;
                string[] why = yard.Ready(origin.AddCopy(0, 1, 0));
                bool castFail = !yard.CastOff(null, origin.AddCopy(0, 1, 0), out _);
                bool mentions64 = why != null && why.Length >= 2 && why[1].Contains("64");
                var clean = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int dx = 0; dx <= 66; dx++) clean.SetBlock(0, origin.AddCopy(dx, 0, 0));
                clean.SetBlock(0, origin.AddCopy(0, 1, 0));
                clean.SetBlock(0, origin.AddCopy(1, 1, 0));
                clean.Commit();
                Check("over-reach build (> 64 blocks) is refused with exact reach limit message",
                    castFail && mentions64,
                    $"castFail={castFail}, reason='{why?[1]}'");
            }

            // 2. Negative check: over-cap (> 12,000 blocks) is refused with exact block limit message.
            {
                var origin = new BlockPos(h.O.X + 45, h.Surface + 24, h.O.Z + 12, 0);
                // 25 x 20 x 25 = 12,500 blocks (all within 25 blocks of capstan, well inside Reach = 64, strictly above MaxBlocksPerGrid = 12,000)
                var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int dx = 0; dx < 25; dx++)
                    for (int dy = 0; dy < 20; dy++)
                        for (int dz = 0; dz < 25; dz++)
                            bulk.SetBlock(plank, origin.AddCopy(dx, dy, dz));
                bulk.SetBlock(capId, origin.AddCopy(0, 20, 0));
                bulk.SetBlock(helmId, origin.AddCopy(1, 20, 0));
                bulk.Commit();
                yield return .1;
                string[] why = yard.Ready(origin.AddCopy(0, 20, 0));
                bool castFail = !yard.CastOff(null, origin.AddCopy(0, 20, 0), out _);
                bool mentions12000 = why != null && why.Length >= 2 && why[1].Contains("12000");
                var clean = sapi.World.GetBlockAccessorBulkUpdate(false, false);
                for (int dx = 0; dx < 25; dx++)
                    for (int dy = 0; dy < 20; dy++)
                        for (int dz = 0; dz < 25; dz++)
                            clean.SetBlock(0, origin.AddCopy(dx, dy, dz));
                clean.SetBlock(0, origin.AddCopy(0, 20, 0));
                clean.SetBlock(0, origin.AddCopy(1, 20, 0));
                clean.Commit();
                Check("over-cap build (> 12,000 blocks) is refused with exact block limit message",
                    castFail && mentions12000,
                    $"castFail={castFail}, reason='{why?[1]}'");
            }
            yield return .2;

            // 3. Build & launch a real ~10,000-block floating base using PRODUCTION limits (no cap override!).
            var center = new BlockPos(h.O.X + 48, h.Surface + 4, h.O.Z, 0);
            int hull = 0, cloth = 0; double air = 0;
            BlockPos capPos = null;
            double buildMs = Ms(() => capPos = BuildFloatingBase10k(center, out hull, out cloth, out air));
            yield return .3;
            Ship s = null;
            bool castOk = false;
            string[] readyCheck = yard.Ready(capPos);
            double castMs = Ms(() => castOk = yard.CastOff(null, capPos, out s));
            Check("10,000-block floating base launches under production limits with < 500 ms stall",
                castOk && s != null && s.Body.BlockCount >= 10000 && s.Body.BlockCount <= 12000 && castMs < 500.0,
                $"blocks={s?.Body.BlockCount} (hull={hull}, cloth={cloth}, air={air:0}), mass={s?.Body.Mass / 1000:0.0}t, maxLift={s?.MostLift / 1000:0.0}t, cast={castMs:0}ms, build={buildMs:0}ms, ready={readyCheck?[1] ?? "ok"}");
            if (s == null) yield break;

            var b = s.Body;
            s.RaiseAnchor();
            yield return .2;

            // 4. Board TWO crew riders on the upper deck, then heat & climb aloft.
            var helmCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm"));
            var rider1 = Come(b, "villager", new Vec3d(helmCell.X - 2.5, helmCell.Y + 0.05, helmCell.Z - 1.5));
            var rider2 = Come(b, "villager", new Vec3d(helmCell.X - 4.5, helmCell.Y + 0.05, helmCell.Z + 1.5));
            yield return .3;
            var r1Start = b.WorldToLocal(rider1.Pos.XYZ);
            var r2Start = b.WorldToLocal(rider2.Pos.XYZ);

            // Warm balloon to near takeoff and climb > 10 blocks aloft.
            Warm(s, 0.99);
            s.Climb = 1;
            double y0 = b.Position.Y;
            double climbedSec = 0;
            for (int step = 0; step < 120 && b.Position.Y < y0 + 12.0; step++)
            {
                Run(1.0, () => Keep(s));
                climbedSec += 1.0;
                if (step % 15 == 0) yield return .02;
            }
            s.Climb = 0;
            s.SetSteam(1.0);
            for (int step = 0; step < 35; step++) { Run(1.0, () => Keep(s)); if (step % 10 == 0) yield return .02; }
            double r1Drift = b.WorldToLocal(rider1.Pos.XYZ).DistanceTo(r1Start);
            double r2Drift = b.WorldToLocal(rider2.Pos.XYZ).DistanceTo(r2Start);
            Check("10,000-block base flies under power and carries two riders cleanly",
                s.Flying && b.Position.Y > y0 + 10.0 && s.Speed > 0.8 && r1Drift < 0.35 && r2Drift < 0.35,
                $"up={b.Position.Y - y0:0.0}b in {climbedSec:0}s, speed={s.Speed:0.00}b/s, r1Drift={r1Drift:0.000}, r2Drift={r2Drift:0.000}, tilt={Tilt(b):0.0}deg");

            // 5. Live block build & break + live chest open/load cargo weight on the 10k base in flight.
            var editCell = helmCell.AddCopy(-3, 0, -2);
            var liveEditPos = atlas.LivePos(b.Id, editCell.X, editCell.Y, editCell.Z);
            int nBefore = b.BlockCount;
            double mBefore = b.Mass;
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
            var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
            double placeMs = Ms(() =>
            {
                ba.SetBlock(h.Id("game:planks-oak-ud"), liveEditPos);
                tick.Invoke(sys, new object[] { 0.05f });
            });
            bool placedOk = b.BlockCount == nBefore + 1 && b.Mass > mBefore + 20;
            double breakMs = Ms(() =>
            {
                ba.SetBlock(0, liveEditPos);
                tick.Invoke(sys, new object[] { 0.05f });
            });
            bool brokeOk = b.BlockCount == nBefore && Math.Abs(b.Mass - mBefore) < 1.0;

            var chestCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest"));
            var liveChestPos = atlas.LivePos(b.Id, chestCell.X, chestCell.Y, chestCell.Z);
            var chestInv = Hold(ba, liveChestPos);
            long bvBefore = b.BlocksVersion;
            double mPreCargo = b.Mass;
            double cargoEditMs = Ms(() =>
            {
                chestInv[0].Itemstack = Stack("game:ingot-iron", 64); chestInv[0].MarkDirty();
                chestInv[1].Itemstack = Stack("game:ingot-iron", 64); chestInv[1].MarkDirty();
                tick.Invoke(sys, new object[] { 0.05f });
            });
            double cargoAdded = b.Mass - mPreCargo;
            bool noHullRebuild = b.BlocksVersion == bvBefore;
            Check("10,000-block base supports live block build/break and chest cargo weight in flight",
                placedOk && brokeOk && chestInv != null && cargoAdded > 60.0 && noHullRebuild && cargoEditMs < 15.0,
                $"place={placeMs:0.00}ms, break={breakMs:0.00}ms, cargoEdit={cargoEditMs:0.00}ms (+{cargoAdded:0.0}kg, bvSame={noHullRebuild})");

            // 6. Measure steady airborne server tick cost (< 4.0 ms/tick budget).
            double tickMs = Ms(() => { for (int i = 0; i < 100; i++) tick.Invoke(sys, new object[] { 0.05f }); }) / 100.0;
            Check("10,000-block floating base stays well within 4 ms/tick server budget",
                tickMs < 4.0,
                $"steady={tickMs:0.00} ms/tick (blocks={b.BlockCount}, flying={s.Flying}, height={s.Height(ba):0}b)");

            // 7. Drop anchor in wind -> holds steady within rope scope without dragging.
            s.SetSteam(0);
            b.LinearVelocity = new Vec3d();
            b.AngularVelocity = new Vec3d();
            Blow(_ => new Vec3d(3.0, 0, 0.5));
            bool anchored = s.DropAnchor(ba, 48);
            var anchParts = anchored ? b.Tags[Ship.AnchorTag].Split(';').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray() : null;
            var anchPoint = anchParts != null ? new Vec3d(anchParts[0], anchParts[1], anchParts[2]) : b.Position.Clone();
            double maxHawseDist = 0;
            for (int i = 0; i < 40; i++) { Run(0.5); maxHawseDist = Math.Max(maxHawseDist, s.Hawse.DistanceTo(anchPoint)); }
            Check("10,000-block floating base anchors cleanly in wind",
                anchored && s.Anchored && !s.AnchorDragging && maxHawseDist < s.AnchorRope * 1.25 && V(s) < 0.8,
                $"anchored={anchored}, dragging={s.AnchorDragging}, hawseDist={maxHawseDist:0.0}/{s.AnchorRope:0.0}b, v={V(s):0.00}b/s");

            // 8. Descend to open water & LayUp back to blocks cleanly with chest items intact.
            s.RaiseAnchor();
            Calm();
            b.LinearVelocity = new Vec3d();
            b.AngularVelocity = new Vec3d();
            // Position back over the build spot in open harbour water (keel at water surface, clear of quay & east cliff) so LayUp has full room.
            b.SetPose(new Vec3d(center.X + 0.5, h.Surface + s.Keel + 0.5, center.Z + 0.5), new AtlasQuatD(0, 0, 0, 1));
            s.Trim = -1.5;
            for (int i = 0; i < 100 && s.Flying; i++) { Run(0.5); if (i % 15 == 0) yield return .02; }
            s.Trim = 0;
            b.LinearVelocity = new Vec3d();
            b.AngularVelocity = new Vec3d();
            rider1.Die(EnumDespawnReason.Removed);
            rider2.Die(EnumDespawnReason.Removed);
            double layUpMs = Ms(() => yard.LayUp(null, s));
            bool laidUp = atlas.GetBody(b.Id) == null;
            int foundIron = 0;
            ba.WalkBlocks(new BlockPos(h.O.X + 10, h.Surface - 6, h.O.Z - 24, 0), new BlockPos(h.O.X + 86, h.Surface + 12, h.O.Z + 24, 0), (blk, x, y, z) =>
            {
                if (blk.Code?.Path.StartsWith("chest") == true)
                    foundIron += Count(Hold(ba, new BlockPos(x, y, z, 0)), "game:ingot-iron");
            });
            Check("10,000-block floating base lays up back to world blocks preserving chest cargo",
                laidUp && foundIron == 128,
                $"laidUp={laidUp} in {layUpMs:0}ms, flying={s.Flying}, h={s.Height(ba):0.0}, onG={b.OnGround}, sub={b.SubmergedBlocks:0}, ironPreserved={foundIron}/128");

            // Clean up laid-up base blocks
            var wipe = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            ba.WalkBlocks(new BlockPos(h.O.X + 8, h.Surface - 4, h.O.Z - 32, 0), new BlockPos(h.O.X + 92, h.Surface + 48, h.O.Z + 32, 0), (blk, x, y, z) =>
            {
                if (blk.Id != 0 && (blk.Code.Domain == "horizonshulls" || blk.Code.Path.StartsWith("chest") || blk.Code.Path.StartsWith("woodenaxle")))
                    wipe.SetBlock(0, new BlockPos(x, y, z, 0));
            });
            wipe.Commit();
            Blow(null); Clear(); yield return .2;
        }

        /// <summary>
        /// #10: Unattended boat unloaded-chunk guard (negative check), plus real 1 km (1,024+ block, >= 33 chunk boundaries)
        /// continuous chunk-crossing airship voyage without Keep() warp, verifying active &amp; sleeping crew ServerChunk migration,
        /// chest &amp; firepit integrity, bounded Land section cache, and &lt; 1.5 ms/tick server cost.
        /// </summary>
        IEnumerable<double> VoyageSoakTests()
        {
            Clear(); Room(); Calm();
            yield return .3;
            var ba = sapi.World.BlockAccessor;
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
            var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
            var landObj = sys.GetType().GetField("land", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sys);
            var sectionsField = landObj.GetType().GetField("sections", BindingFlags.NonPublic | BindingFlags.Instance);
            int LandSections() => ((System.Collections.ICollection)sectionsField.GetValue(landObj)).Count;

            // 1a. Negative / edge check: unattended moving/heaving floating boat in an unloaded chunk MUST NOT plunge into the void OR force-load chunks.
            {
                var boat = Launch(30, -8, 6, out _);
                Run(3.0);
                bool settledWet = boat != null && boat.Body.SubmergedBlocks > 1.0;
                var farPos = new Vec3d(h.O.X + 4100.0, boat.Body.Position.Y, h.O.Z + 4100.0);
                var farBlock = new BlockPos((int)farPos.X, (int)farPos.Y, (int)farPos.Z, 0);
                bool unloadedBefore = ba.GetChunkAtBlockPos(farBlock) == null;
                boat.Body.Wake();
                boat.Body.LinearVelocity = new Vec3d(1.5, 0.8, 0.4); // non-zero drift + wave heave velocity, 0 riders, no keepChunks
                boat.Body.AngularVelocity = new Vec3d();
                Place(boat.Body, farPos);
                double y0 = boat.Body.Position.Y;
                Run(5.0); // 100 physics ticks (200 substeps) over unloaded chunk!
                double yAfter = boat.Body.Position.Y;
                yield return .5;
                bool stillUnloaded = ba.GetChunkAtBlockPos(farBlock) == null;
                Check("unattended moving/heaving floating boat in unloaded chunk stays safe without plunging or force-loading chunks",
                    settledWet && unloadedBefore && stillUnloaded && double.IsFinite(yAfter) && Math.Abs(yAfter - y0) < 0.05,
                    $"wet={settledWet}, unloaded={unloadedBefore}->{stillUnloaded}, dy={yAfter - y0:0.000}");
                Clear();
                yield return .1;
            }

            // 1b. Negative / edge check: grounded wheeled vehicle (WheelSuspension joint) over an unloaded chunk MUST NOT plunge or mutate via JointSolver.
            {
                var landPos = new Vec3d(h.O.X - 24.0, h.Surface + 2.5, h.O.Z);
                var cart = atlas.CreateBody("test-cart", landPos);
                cart.SetBlock(0, 0, 0, "game:planks-oak-ud"); cart.SetBlock(1, 0, 0, "game:planks-oak-ud");
                cart.SetBlock(0, 0, 1, "game:planks-oak-ud"); cart.SetBlock(1, 0, 1, "game:planks-oak-ud");
                cart.SetTag("wheelChassis", "1");
                var jHandles = new List<JointHandle>();
                foreach (var (wx, wz) in new[] { (0.2, 0.2), (1.8, 0.2), (0.2, 1.8), (1.8, 1.8) })
                    if (atlas.TryCreateJoint(new JointSpec { Type = JointType.WheelSuspension, BodyAId = cart.Id, LocalAnchorA = new Vec3d(wx, 0.2, wz), RestLength = 1.1, Stiffness = 1.0, Damping = 1.0 }, out var jh, out _))
                        jHandles.Add(jh);
                Run(2.0); // settle wheels on dry land terrain
                bool groundedBefore = cart.OnGround && jHandles.All(j => j.LastStrain > 0.01);
                var farPos = new Vec3d(h.O.X + 4400.0, cart.Position.Y, h.O.Z + 4400.0);
                var farBlock = new BlockPos((int)farPos.X, (int)farPos.Y, (int)farPos.Z, 0);
                bool unloadedBefore = ba.GetChunkAtBlockPos(farBlock) == null;
                Place(cart, farPos);
                cart.LinearVelocity = new Vec3d();
                cart.AngularVelocity = new Vec3d();
                double y0 = cart.Position.Y;
                Run(5.0);
                double yAfter = cart.Position.Y;
                double vyAfter = Math.Abs(cart.LinearVelocity.Y);
                yield return .3;
                bool stillUnloaded = ba.GetChunkAtBlockPos(farBlock) == null;
                Check("grounded wheeled vehicle in unloaded chunk stays safe without plunging or force-loading chunks",
                    jHandles.Count == 4 && groundedBefore && unloadedBefore && stillUnloaded && Math.Abs(yAfter - y0) < 0.05 && vyAfter < 0.05,
                    $"joints={jHandles.Count}/4, grounded={groundedBefore}, unloaded={unloadedBefore}->{stillUnloaded}, dy={yAfter - y0:0.000}, vy={vyAfter:0.000}");
                foreach (var jh in jHandles) atlas.RemoveJoint(jh.Id);
                atlas.RemoveBody(cart.Id);
                yield return .1;
            }

            // 1c. Negative / edge check: open-air voyage approaching from dist >= 12 into dist = 6.0 (< CaptureDist = 10.0) and blocked there cleanly trips "stalled" and clears atlas.keepChunks.
            {
                var stuck = Flyer(45, h.Surface, 0);
                yield return .3;
                Up(stuck, 22);
                var sb = stuck.Body;
                var startAt = sb.Position.Clone();
                var target = new Vec3d(startAt.X + 14.0, startAt.Y - stuck.Keel, startAt.Z);
                var pin = new Vec3d(startAt.X + 8.0, startAt.Y, startAt.Z); // dist = 6.0 from target (< 8.5 = CaptureDist - 1.5)
                var go = yard.GoThere(sb.Id, target, 0.0);
                bool hadTag = sb.Tags.ContainsKey("atlas.keepChunks");
                // Step 1 second from dist = 14 so Takeoff -> Approach initializes bestDist = 14, then pin at dist = 6.0.
                Run(1.0);
                Place(sb, pin);
                for (int sec = 0; sec < 175 && stuck.Trip.Running; sec++)
                {
                    Run(1.0, () => { Place(sb, pin); sb.LinearVelocity = new Vec3d(); sb.AngularVelocity = new Vec3d(); });
                    if (sec % 25 == 0) yield return .02;
                }
                bool clearedTag = !sb.Tags.ContainsKey("atlas.keepChunks");
                Check("voyage blocked within CaptureDist cleanly trips stalled and clears atlas.keepChunks",
                    go[0] == "underway" && hadTag && stuck.Trip.State == VoyageState.Idle && stuck.Trip.LastError == "stalled" && clearedTag,
                    $"go={go[0]}, hadTag={hadTag}, state={stuck.Trip.State}, err={stuck.Trip.LastError}, clearedTag={clearedTag}");
                Clear();
                yield return .1;
            }

            // 2. Real 1 km (1,024+ block, >= 33 chunks) continuous chunk-crossing voyage with NO Keep() warp!
            var s = Flyer(45, h.Surface, 0);
            yield return .4;
            Up(s, 22);
            var b = s.Body;
            var cap = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan"));
            var chestCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest"));
            var liveChest = atlas.LivePos(b.Id, chestCell.X, chestCell.Y, chestCell.Z);
            Hold(ba, liveChest)[3].Itemstack = Stack("game:ingot-copper", 16);
            Hold(ba, liveChest)[3].MarkDirty();

            // Place & light a working firepit aboard before departure
            var fireCell = cap.AddCopy(-2, 0, -1);
            var liveFire = atlas.LivePos(b.Id, fireCell.X, fireCell.Y, fireCell.Z);
            ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:firepit-cold")).Id, liveFire);
            yield return .1;
            var pit = ba.GetBlockEntity(liveFire) as BlockEntityFirepit;
            if (pit != null)
            {
                pit.Inventory[0].Itemstack = Stack("game:firewood", 8);
                pit.Inventory[1].Itemstack = Stack("game:bushmeat-raw", 1);
                pit.igniteFuel();
            }

            // Board BOTH an active crew villager AND an inactive (sleeping) crew villager!
            var helmCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm"));
            var activeMan = Come(b, "villager", new Vec3d(helmCell.X - 1.5, helmCell.Y + 0.05, helmCell.Z + 0.5), mind: false, asleep: false);
            var sleeperMan = Come(b, "villager", new Vec3d(helmCell.X - 3.5, helmCell.Y + 0.05, helmCell.Z - 0.5), mind: false, asleep: true);
            yield return .4;
            var activeLoc0 = b.WorldToLocal(activeMan.Pos.XYZ);
            var sleeperLoc0 = b.WorldToLocal(sleeperMan.Pos.XYZ);

            var startPos = b.Position.Clone();
            var destPos = new Vec3d(startPos.X + 1080.0, h.Surface + 26.0, startPos.Z);
            var destBlock = new BlockPos((int)destPos.X, (int)destPos.Y, (int)destPos.Z, 0);
            bool destUnloadedAtStart = ba.GetChunkAtBlockPos(destBlock) == null;

            // Start real open-air Voyage (sets atlas.keepChunks = "1", streams chunks ahead with KeepLoaded = false)
            var goRes = yard.GoThere(b.Id, destPos, 0.0);
            var visitedChunks = new HashSet<(int, int)>();
            double maxActiveDrift = 0, maxSleeperDrift = 0;
            double totalTickMs = 0;
            int measuredTicks = 0;
            int waitChunkTicks = 0;

            for (int sec = 0; sec < 320; sec++)
            {
                // Ensure the server's background chunk loader has time to satisfy Layer-0's lookahead chunk requests.
                int curCx = (int)Math.Floor(b.Position.X) >> 5;
                int curCz = (int)Math.Floor(b.Position.Z) >> 5;
                visitedChunks.Add((curCx, curCz));
                var aheadPos = new BlockPos((int)Math.Floor(b.Position.X + 24.0), (int)Math.Floor(b.Position.Y), (int)Math.Floor(b.Position.Z), 0);
                if (ba.GetChunkAtBlockPos(aheadPos) == null)
                {
                    // Trigger one tick so RequestVesselChunks requests the chunk, then yield briefly to let VS's async worldgen finish it.
                    tick.Invoke(sys, new object[] { 0.05f });
                    for (int w = 0; w < 40 && ba.GetChunkAtBlockPos(aheadPos) == null; w++)
                    {
                        waitChunkTicks++;
                        yield return 0.05;
                    }
                }

                var sw = Stopwatch.StartNew();
                for (int k = 0; k < 20; k++) tick.Invoke(sys, new object[] { 0.05f });
                double elapsed = sw.Elapsed.TotalMilliseconds;
                if (sec >= 10 && sec < 150) { totalTickMs += elapsed; measuredTicks += 20; }

                double ad = b.WorldToLocal(activeMan.Pos.XYZ).DistanceTo(activeLoc0);
                double sd = b.WorldToLocal(sleeperMan.Pos.XYZ).DistanceTo(sleeperLoc0);
                if (ad > maxActiveDrift) maxActiveDrift = ad;
                if (sd > maxSleeperDrift) maxSleeperDrift = sd;

                if (s.Trip.State == VoyageState.Arrived)
                    break;
                if (sec % 4 == 0) yield return 0.02;
            }
            yield return 0.2;

            double dist = Math.Sqrt(Math.Pow(b.Position.X - startPos.X, 2) + Math.Pow(b.Position.Z - startPos.Z, 2));
            bool destLoadedNow = ba.GetChunkAtBlockPos(new BlockPos((int)b.Position.X, (int)b.Position.Y, (int)b.Position.Z, 0)) != null;
            double avgTickMs = measuredTicks > 0 ? totalTickMs / measuredTicks : 99.0;

            long ExpectedChunkIdx(Entity e) => sapi.WorldManager.ChunkIndex3D((int)Math.Floor(e.Pos.X) >> 5, (int)Math.Floor(e.Pos.Y) >> 5, (int)Math.Floor(e.Pos.Z) >> 5);
            bool activeChunkOk = activeMan.InChunkIndex3d == ExpectedChunkIdx(activeMan);
            bool sleeperChunkOk = sleeperMan.InChunkIndex3d == ExpectedChunkIdx(sleeperMan);

            int copperAfter = Count(Hold(ba, liveChest), "game:ingot-copper");
            int ropeAfter = Count(Hold(ba, liveChest), "game:rope");
            bool fireAboard = b.GetBlockCode(fireCell.X, fireCell.Y, fireCell.Z)?.StartsWith("game:firepit") == true;
            int sectionsAfter = LandSections();

            Check("1km continuous voyage crosses >= 33 chunks without Keep() warp, arrives smoothly, and keeps < 1.5 ms/tick",
                goRes[0] == "underway" && destUnloadedAtStart && destLoadedNow && s.Trip.State == VoyageState.Arrived && dist >= 1024.0 && visitedChunks.Count >= 33 && avgTickMs < 1.5 && sectionsAfter < 400,
                $"dist={dist:0.0}b, chunks={visitedChunks.Count}, unloadedAtStart={destUnloadedAtStart}, loadedNow={destLoadedNow}, avgTick={avgTickMs:0.000}ms, landSections={sectionsAfter}, chunkWaits={waitChunkTicks}, state={s.Trip.State}");
            Check("active & sleeping crew stay on deck (< 0.25 b) and migrate ServerChunk across 33+ chunks",
                activeMan.Alive && sleeperMan.Alive && maxActiveDrift < 0.25 && maxSleeperDrift < 0.25 && activeChunkOk && sleeperChunkOk,
                $"activeDrift={maxActiveDrift:0.000} (chunkOk={activeChunkOk}), sleeperDrift={maxSleeperDrift:0.000} (chunkOk={sleeperChunkOk}, state={sleeperMan.State})");
            Check("shipboard chest cargo and firepit survive 1km chunk-crossing voyage intact",
                copperAfter == 16 && ropeAfter == 7 && fireAboard,
                $"copper={copperAfter}/16, rope={ropeAfter}/7, firepit={b.GetBlockCode(fireCell.X, fireCell.Y, fireCell.Z)}");

            activeMan.Die(EnumDespawnReason.Removed);
            sleeperMan.Die(EnumDespawnReason.Removed);
            Clear(); yield return .1;
        }

        /// <summary>
        /// #10 Part 2 (before restart): Fly > 550 blocks out from spawn with crew &amp; cargo mid-voyage, save state to disk.
        /// </summary>
        IEnumerable<double> BeforeVoyageRestart()
        {
            Clear(); Room(); Calm();
            yield return .3;
            var ba = sapi.World.BlockAccessor;
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
            var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);

            var s = Flyer(45, h.Surface, 0);
            yield return .4;
            Up(s, 22);
            var b = s.Body;
            var chestCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest"));
            var liveChest = atlas.LivePos(b.Id, chestCell.X, chestCell.Y, chestCell.Z);
            Hold(ba, liveChest)[3].Itemstack = Stack("game:ingot-copper", 12);
            Hold(ba, liveChest)[3].MarkDirty();
            yield return .15;

            var helmCell = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm"));
            var rider = Come(b, "villager", new Vec3d(helmCell.X - 2.0, helmCell.Y + 0.05, helmCell.Z + 0.5), mind: false, asleep: false);
            yield return .3;

            var startPos = b.Position.Clone();
            var destPos = new Vec3d(startPos.X + 1080.0, h.Surface + 26.0, startPos.Z);
            yard.GoThere(b.Id, destPos, 0.0);

            // Fly past 580 blocks (> 18 chunks from spawn!) so we save genuinely mid-voyage in fresh chunks.
            for (int sec = 0; sec < 160 && b.Position.X - startPos.X < 580.0; sec++)
            {
                var aheadPos = new BlockPos((int)Math.Floor(b.Position.X + 24.0), (int)Math.Floor(b.Position.Y), (int)Math.Floor(b.Position.Z), 0);
                if (ba.GetChunkAtBlockPos(aheadPos) == null)
                {
                    tick.Invoke(sys, new object[] { 0.05f });
                    for (int w = 0; w < 40 && ba.GetChunkAtBlockPos(aheadPos) == null; w++) yield return 0.05;
                }
                for (int k = 0; k < 20; k++) tick.Invoke(sys, new object[] { 0.05f });
                if (sec % 4 == 0) yield return 0.02;
            }
            yield return .2;

            var riderLoc = b.WorldToLocal(rider.Pos.XYZ);
            string saved = FormattableString.Invariant(
                $"{b.Id:N};{b.BlockCount};{b.Mass:R};{b.Position.X:R};{b.Position.Y:R};{b.Position.Z:R};{startPos.X:R};{startPos.Z:R};{rider.EntityId};{riderLoc.X:R};{riderLoc.Y:R};{riderLoc.Z:R}");
            sapi.WorldManager.SaveGame.StoreData("hulls.voyr", System.Text.Encoding.UTF8.GetBytes(saved));
            Log($"BEFORE VOYAGE RESTART dist={b.Position.X - startPos.X:0.0}b blocks={b.BlockCount} mass={b.Mass:0.0} riderId={rider.EntityId} state={s.Trip.State}");
            yield return .2;
        }

        /// <summary>
        /// #10 Part 2 (after restart): Reopen from .vcdbs, verify exact state &amp; crew at > 550 b out,
        /// stream chunks automatically, and finish the 1 km voyage to arrival!
        /// </summary>
        IEnumerable<double> AfterVoyageRestart()
        {
            Calm();
            yield return 1.0;
            var ba = sapi.World.BlockAccessor;
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
            var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);

            byte[] raw = sapi.WorldManager.SaveGame.GetData("hulls.voyr");
            if (raw == null) { Check("mid-voyage save state present", false, $"missing hulls.voyr"); yield break; }
            var p = System.Text.Encoding.UTF8.GetString(raw).Split(';');
            var expectId = Guid.Parse(p[0]);
            int expectBlocks = int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture);
            double expectMass = double.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture);
            double expectX = double.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture);
            double expectY = double.Parse(p[4], System.Globalization.CultureInfo.InvariantCulture);
            double expectZ = double.Parse(p[5], System.Globalization.CultureInfo.InvariantCulture);
            double startX = double.Parse(p[6], System.Globalization.CultureInfo.InvariantCulture);
            double startZ = double.Parse(p[7], System.Globalization.CultureInfo.InvariantCulture);
            long riderId = long.Parse(p[8], System.Globalization.CultureInfo.InvariantCulture);
            var expectRiderLoc = new Vec3d(
                double.Parse(p[9], System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(p[10], System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(p[11], System.Globalization.CultureInfo.InvariantCulture));

            var b = atlas.GetBody(expectId);
            var s = b == null ? null : yard.Get(b.Id);
            if (s == null) { Check("ship restored mid-voyage after restart", false, $"body {expectId:N} missing"); yield break; }

            // Wait for Layer-0 keepChunks streaming to load the restored ship's chunk > 550 b from spawn!
            var shipBlk = new BlockPos((int)Math.Floor(b.Position.X), (int)Math.Floor(b.Position.Y), (int)Math.Floor(b.Position.Z), 0);
            for (int w = 0; w < 60 && ba.GetChunkAtBlockPos(shipBlk) == null; w++)
            {
                tick.Invoke(sys, new object[] { 0.05f });
                yield return 0.05;
            }
            yield return 0.4;

            // Account for smooth forward flight during server shutdown/reboot (~2-3 s at cruise speed): check lateral & vertical fidelity + monotonic forward progress.
            double dxRestore = b.Position.X - expectX;
            double dyRestore = Math.Abs(b.Position.Y - expectY);
            double dzRestore = Math.Abs(b.Position.Z - expectZ);
            var chestCell = b.GetBlockPositions().First(q => b.GetBlockCode(q.X, q.Y, q.Z).StartsWith("game:chest"));
            var liveChest = atlas.LivePos(b.Id, chestCell.X, chestCell.Y, chestCell.Z);
            int copper = Count(Hold(ba, liveChest), "game:ingot-copper");
            int rope = Count(Hold(ba, liveChest), "game:rope");

            // Check that the crew villager persisted in the current chunk > 550 b out and reloaded right on deck!
            Entity rider = sapi.World.GetEntityById(riderId);
            double riderErr = rider != null ? b.WorldToLocal(rider.Pos.XYZ).DistanceTo(expectRiderLoc) : 999.0;

            Check("mid-voyage save/reopen restores ship, cargo, and crew in current chunk > 550 b from spawn",
                b.BlockCount == expectBlocks && Math.Abs(b.Mass - expectMass) < 5.0
                && dxRestore >= -1.0 && dxRestore <= 25.0 && dyRestore < 1.5 && dzRestore < 1.5 && b.Position.X - startX >= 550.0
                && copper == 12 && rope == 7
                && rider != null && rider.Alive && riderErr < 0.75 && s.Trip.Running,
                $"blocks={b.BlockCount}/{expectBlocks}, mass={b.Mass:0.0}/{expectMass:0.0}, dPos=({dxRestore:0.00},{dyRestore:0.00},{dzRestore:0.00}), out={b.Position.X - startX:0}b, cargo={copper}Cu/{rope}R, rider={(rider != null ? $"err={riderErr:0.000}" : "MISSING")}, trip={s.Trip.State}");

            // Complete the remaining leg of the 1 km voyage after restart!
            var postRestartRiderLoc = rider != null ? b.WorldToLocal(rider.Pos.XYZ) : null;
            for (int sec = 0; sec < 420 && s.Trip.State != VoyageState.Arrived && s.Trip.State != VoyageState.Idle; sec++)
            {
                var aheadPos = new BlockPos((int)Math.Floor(b.Position.X + 24.0), (int)Math.Floor(b.Position.Y), (int)Math.Floor(b.Position.Z), 0);
                if (ba.GetChunkAtBlockPos(aheadPos) == null)
                {
                    tick.Invoke(sys, new object[] { 0.05f });
                    for (int w = 0; w < 40 && ba.GetChunkAtBlockPos(aheadPos) == null; w++) yield return 0.05;
                }
                for (int k = 0; k < 20; k++) tick.Invoke(sys, new object[] { 0.05f });
                if (sec % 4 == 0) yield return 0.02;
            }
            double totalDist = Math.Sqrt(Math.Pow(b.Position.X - startX, 2) + Math.Pow(b.Position.Z - startZ, 2));
            double postRestartDrift = rider != null && rider.Alive && postRestartRiderLoc != null ? b.WorldToLocal(rider.Pos.XYZ).DistanceTo(postRestartRiderLoc) : 999.0;
            double endDist = s.Trip.TargetCenter != null ? Math.Sqrt(Math.Pow(b.Position.X - s.Trip.TargetCenter.X, 2) + Math.Pow(b.Position.Z - s.Trip.TargetCenter.Z, 2)) : -1;
            double endDy = (b.Position.Y - s.Keel) - s.Trip.TargetKeelY;
            Check("reopened ship resumes voyage automatically and completes full 1 km leg with crew aboard",
                s.Trip.State == VoyageState.Arrived && totalDist >= 1024.0 && rider != null && rider.Alive && postRestartDrift < 0.15,
                $"state={s.Trip.State}, err={s.Trip.LastError}, endDist={endDist:0.0}, endDy={endDy:0.00}, spd={s.Speed:0.00}, totalDist={totalDist:0.0}b, postRestartDrift={postRestartDrift:0.000}");

            rider?.Die(EnumDespawnReason.Removed);
            Clear(); yield return .1;
        }
    }
}
