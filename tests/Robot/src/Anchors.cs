using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// Comprehensive server verification for vs-atlas-core#60 (loose block auto-settle &amp; anchor ground grip)
        /// and vs-ropewerks#3 Part 2 (iron ring, loose weights, forged fluked iron anchor).
        /// </summary>
        IEnumerable<double> Anchors()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            ItemCoil Coil(string m) => (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m));
            int RingId(string side = "up") => sapi.World.GetBlock(new AssetLocation("ropewerks:ring-" + side)).Id;
            int AnchorId(string side = "north") => sapi.World.GetBlock(new AssetLocation("ropewerks:anchor-" + side)).Id;
            int GraniteId = h.Id("game:rock-granite");
            int PlankId = h.Id("game:planks-oak-ud");
            var who = Person("anchorman", 990042);

            // Helper: clear a box on the quay/meadow so tests start spotless.
            void Scrub(int x0, int x1, int y0, int y1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                            ba.SetBlock(0, At(x, z).AddCopy(0, y, 0));
            }

            // Build a dry flat stone landing pad on the quay east of the pool (x=105..125, z=-10..10, top at h.Surface+1)
            void MakePad(int x0, int x1, int z0, int z1)
            {
                Scrub(x0, x1, 2, 38, z0, z1);
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        ba.SetBlock(GraniteId, At(x, z));
                        ba.SetBlock(GraniteId, At(x, z).UpCopy(1));
                    }
            }
            MakePad(105, 125, -10, 10);
            yield return .2;

            // ------------------------------------------------------------ 1. 30-block drop & auto-settle (< 3 s)
            {
                // Place granite + iron ring at y = Surface + 32 (30 blocks above the pad top at Surface + 2)
                var dropStone = At(110, 0).UpCopy(32);
                var dropRing = dropStone.UpCopy(1);
                ba.SetBlock(GraniteId, dropStone);
                ba.SetBlock(RingId("up"), dropRing);
                // Wait up to 0.5 s for RingEntity.Watch (200 ms) to detect unsupported stone+ring and loosen it
                double waitStart = 0;
                for (int i = 0; i < 20 && atlas.GetAllBodies().Count == 0; i++) { yield return .05; waitStart += .05; }
                bool loosened = atlas.GetAllBodies().Count == 1;
                double fallStart = clock, landedAt = -1, settledAt = -1;
                double freeFall = Math.Sqrt(2.0 * 30.0 / G); // ~2.47 s
                for (int i = 0; i < 220; i++)
                {
                    Run(.05);
                    var bodies = atlas.GetAllBodies();
                    if (bodies.Count > 0)
                    {
                        if (landedAt < 0 && bodies[0].OnGround) landedAt = clock - fallStart;
                    }
                    else if (loosened && settledAt < 0)
                    {
                        settledAt = clock - fallStart;
                        break;
                    }
                }
                int foundGranite = 0, foundRing = 0;
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dy = 2; dy <= 5; dy++)
                        {
                            var b = ba.GetBlock(At(110 + dx, dz).UpCopy(dy));
                            if (b.Id == GraniteId) foundGranite++;
                            else if (b is BlockRing) foundRing++;
                        }
                double settleDelay = (landedAt >= 0 && settledAt >= 0) ? settledAt - landedAt : 99;
                Check("a stone with an iron ring falls 30 blocks in free-fall time and auto-settles back to blocks within 3 s",
                    loosened && landedAt > 0 && landedAt <= freeFall * 1.25 && settledAt > 0 && settleDelay <= 3.0 && atlas.GetAllBodies().Count == 0 && foundGranite == 1 && foundRing == 1,
                    $"loosened={loosened}, fell {landedAt:0.00} s (free {freeFall:0.00} s), settled +{settleDelay:0.00} s after landing, bodies={atlas.GetAllBodies().Count}, blocks={foundGranite} stone + {foundRing} ring");
                Scrub(108, 112, 2, 6, -2, 2);
                Clear();
            }

            // ------------------------------------------------------------ 2. Winch-chained 30-block drop stays tied ashore after settle
            {
                var winchSupport = At(114, 0).UpCopy(34);
                var winchPos = winchSupport.UpCopy(1);
                ba.SetBlock(GraniteId, winchSupport);
                var wb = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south"));
                ba.SetBlock(wb.Id, winchPos);
                yield return .2;
                var winch = ba.GetBlockEntity(winchPos) as WinchEntity;
                who.Body.Pos.SetPos(winchPos.X + .5, winchPos.Y + 1, winchPos.Z + .5);
                var wsel = new BlockSelection { Position = winchPos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) };
                who.Slot.Itemstack = Coil("iron").Roll(45);
                wb.OnBlockInteractStart(sapi.World, who.Player, wsel); wb.OnBlockInteractStop(.1f, sapi.World, who.Player, wsel);
                var r = winch?.Rope;
                // Set brake screw to notch 4 (unrestricted) while still braked
                winch?.Set(4);
                // Place iron anchor at y = Surface + 32 directly below winch rim (z+1) and tie chain to it
                var ancPos = At(114, 1).UpCopy(32);
                ba.SetBlock(AnchorId("north"), ancPos);
                atlas.SetRopeLength(r.Id, 4.0, r.Full);
                atlas.TieRope(r.Id, false, RopeEnd.ToWorld(new Vec3d(ancPos.X + .5, ancPos.Y + 1.01, ancPos.Z + .5), ancPos));
                // Wait for AnchorEntity to loosen (unsupported!) -> braked winch catches it, then release brake!
                for (int i = 0; i < 20 && atlas.GetAllBodies().Count == 0; i++) yield return .05;
                bool caught = atlas.GetAllBodies().Count == 1;
                double startY = caught ? atlas.GetAllBodies()[0].Position.Y : 0;
                winch?.Brake(false); // Release unrestricted!
                double t0 = clock, landed = -1, settled = -1; bool brakedAfterLand = false;
                for (int i = 0; i < 260; i++)
                {
                    Run(.05);
                    var bodies = atlas.GetAllBodies();
                    if (bodies.Count > 0)
                    {
                        if (landed < 0 && bodies[0].OnGround) landed = clock - t0;
                        // Give the drum a brief moment (0.25 s) to ease chain tension after touchdown before locking the brake, just like a human operator.
                        if (landed >= 0 && !brakedAfterLand && clock - t0 - landed >= 0.25) { brakedAfterLand = true; winch?.Brake(true); }
                    }
                    else if (caught && settled < 0)
                    {
                        settled = clock - t0;
                        break;
                    }
                }
                double freeFall = Math.Sqrt(2.0 * Math.Max(1.0, startY - (h.Surface + 2.5)) / G);
                var settledAnchor = r?.A.Tie == RopeTie.World && r.A.Cell != null ? ba.GetBlock(r.A.Cell) : null;
                Check("a winch-chained iron anchor drops 30 blocks within 20% of free fall, auto-settles, and keeps its chain tied ashore",
                    caught && landed > 0 && landed <= freeFall * 1.25 && settled > 0 && settled - landed <= 3.0 && r != null && r.A.Tie == RopeTie.World && settledAnchor is BlockAnchor,
                    $"caught={caught}, fell {landed:0.00} s (free {freeFall:0.00} s), settled +{(settled >= 0 ? settled - landed : -1):0.00} s, ropeEnd={r?.A.Tie} T={r?.Tension:0} N on {settledAnchor?.Code}");
                Scrub(112, 116, 2, 36, -2, 3);
                Clear();
            }

            // ------------------------------------------------------------ 3. Pull-loose chest with NBT preserved (sitting on wooden planks!)
            {
                // Lay a 3x3 wooden plank floor on top of the pad (proves container mode doesn't rip up the floor)
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        ba.SetBlock(PlankId, At(118 + dx, dz).UpCopy(2));
                var chestPos = At(118, 0).UpCopy(3);
                var ringPos = chestPos.UpCopy(1);
                var chestBlock = sapi.World.GetBlock(new AssetLocation("game:chest-east"));
                ba.SetBlock(chestBlock.Id, chestPos);
                if (ba.GetBlockEntity(chestPos) is BlockEntityGenericTypedContainer beChest)
                {
                    beChest.Inventory[0].Itemstack = Stack("game:ingot-copper", 7);
                    beChest.Inventory[0].MarkDirty();
                    beChest.MarkDirty(true);
                }
                ba.SetBlock(RingId("up"), ringPos);
                // Place an overhead winch 8 blocks above and wind it in with a flax rope
                var wPos = At(118, -1).UpCopy(11);
                ba.SetBlock(GraniteId, wPos.DownCopy());
                var wb = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south"));
                ba.SetBlock(wb.Id, wPos);
                yield return .2;
                var winch = ba.GetBlockEntity(wPos) as WinchEntity;
                who.Body.Pos.SetPos(wPos.X + .5, wPos.Y + 1, wPos.Z + .5);
                var wsel = new BlockSelection { Position = wPos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) };
                who.Slot.Itemstack = Coil("flax").Roll(20);
                wb.OnBlockInteractStart(sapi.World, who.Player, wsel); wb.OnBlockInteractStop(.1f, sapi.World, who.Player, wsel);
                var r = winch?.Rope;
                atlas.SetRopeLength(r.Id, 7.6, r.Full);
                atlas.TieRope(r.Id, false, RopeEnd.ToWorld(new Vec3d(ringPos.X + .5, ringPos.Y + .58, ringPos.Z + .5), ringPos));
                // Crank the winch up -> pulls chest + ring loose WITHOUT taking the plank floor!
                wb.OnBlockInteractStart(sapi.World, who.Player, wsel);
                double maxLift = 0; int liftedBlocks = 0;
                for (int i = 0; i < 60; i++)
                {
                    wb.OnBlockInteractStep(1f, sapi.World, who.Player, wsel);
                    Run(.1);
                    yield return .02; // allow RingEntity 200ms Watch to fire while rope tension builds
                    var b = atlas.GetAllBodies().FirstOrDefault();
                    if (b != null) { liftedBlocks = b.BlockCount; maxLift = Math.Max(maxLift, b.Position.Y - (chestPos.Y + .5)); }
                }
                wb.OnBlockInteractStop(6f, sapi.World, who.Player, wsel);
                int planksLeft = 0;
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (ba.GetBlock(At(118 + dx, dz).UpCopy(2)).Id == PlankId) planksLeft++;
                // Lower back to floor and verify auto-settle + all 7 copper ingots preserved!
                winch?.Set(2); // 1.2 b/s controlled lowering
                winch?.Brake(false);
                for (int i = 0; i < 160 && atlas.GetAllBodies().Count > 0; i++) Run(.1);
                int ingotsAfter = 0; bool settledChest = false;
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dy = 3; dy <= 5; dy++)
                            if (ba.GetBlockEntity(At(118 + dx, dz).UpCopy(dy)) is BlockEntityContainer bc)
                            {
                                settledChest = true;
                                ingotsAfter += Count(bc.Inventory, "game:ingot-copper");
                            }
                Check("a chest with an iron ring pulls loose off a wooden floor without ripping the floor, lifts, auto-settles, and keeps all NBT contents",
                    liftedBlocks == 2 && maxLift > 2.0 && planksLeft == 9 && atlas.GetAllBodies().Count == 0 && settledChest && ingotsAfter == 7,
                    $"lifted {liftedBlocks} blocks up {maxLift:0.0} b, floor planks={planksLeft}/9, bodies={atlas.GetAllBodies().Count}, ingots={ingotsAfter}/7");
                Scrub(116, 120, 2, 13, -3, 3);
                Clear();
            }

            // ------------------------------------------------------------ 4. Wall (> 64 blocks) stays fixed as a tie-down ring
            {
                // Build a 9x8 (72 blocks > 64) granite wall and bolt an iron ring to it
                for (int x = 0; x < 9; x++)
                    for (int y = 2; y < 10; y++)
                        ba.SetBlock(GraniteId, At(116 + x, -6).UpCopy(y));
                var wallRing = At(120, -5).UpCopy(3);
                ba.SetBlock(RingId("south"), wallRing);
                // Tie a chain to an anchor body pulling 15 kN horizontally on the wall ring
                var tugBody = atlas.CreateBody("tugger", new Vec3d(wallRing.X + .5, wallRing.Y + .5, wallRing.Z + 6.0));
                tugBody.SetBlock(0, 0, 0, "game:rock-granite");
                tugBody.IsAnchored = true;
                var rWall = atlas.AddRope(Coil("iron").Spec, RopeEnd.ToWorld(new Vec3d(wallRing.X + .5, wallRing.Y + .5, wallRing.Z + .58), wallRing), RopeEnd.ToBody(tugBody.Id, new Vec3d(.5, .5, .5), new BlockPos(0, 0, 0, 0)), 4.5, 10);
                for (int i = 0; i < 15; i++) { Run(.1); yield return .05; }
                bool wallStillSolid = atlas.GetAllBodies().Count == 1 && ba.GetBlock(wallRing) is BlockRing;
                // Also try explicit Shift+Right-Click cast-off -> must refuse!
                who.Body.Controls.ShiftKey = true;
                who.Slot.Itemstack = null;
                var rBlock = (BlockRing)ba.GetBlock(wallRing);
                rBlock.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = wallRing, Face = BlockFacing.SOUTH });
                who.Body.Controls.ShiftKey = false;
                bool refusedCast = atlas.GetAllBodies().Count == 1 && ba.GetBlock(wallRing) is BlockRing;
                Check("an iron ring bolted to a >64-block wall stays fixed under load and refuses cast-off",
                    wallStillSolid && refusedCast,
                    $"bodies={atlas.GetAllBodies().Count}, blockStillRing={ba.GetBlock(wallRing) is BlockRing}");
                Scrub(115, 126, 2, 11, -7, -4);
                Clear();
            }

            // ------------------------------------------------------------ 5. Stone anchor vs Iron anchor (atlasGrip=4.0): breeze holds, storm drags stone, iron holds storm & lifts straight up
            {
                // Use a continuous 40 Hz ForceProvider so steady horizontal pull + hover hold act on every substep (identical to real wind).
                var puller = new TestPullForce();
                atlas.RegisterForceProvider(puller);
                try
                {
                    // Part A: Granite + Iron Ring (2525 kg, mu = 0.5 -> holds ~12.4 kN)
                    var stonePos = At(108, 0).UpCopy(2);
                    var ringPos = stonePos.UpCopy(1);
                    ba.SetBlock(GraniteId, stonePos);
                    ba.SetBlock(RingId("up"), ringPos);
                    var tug = atlas.CreateBody("barge", new Vec3d(stonePos.X + 12.5, stonePos.Y + 2.5, stonePos.Z + .5));
                    for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++) tug.SetBlock(x, 0, z, "horizonshulls:planking-oak");
                    var rStone = atlas.AddRope(Coil("iron").Spec, RopeEnd.ToWorld(new Vec3d(ringPos.X + .5, ringPos.Y + .58, ringPos.Z + .5), ringPos), RopeEnd.ToBody(tug.Id, new Vec3d(0.5, 0.5, 1.5), new BlockPos(0, 0, 1, 0)), 12.5, 20);
                    // Light breeze pull (4,000 N << 12,385 N) -> stone stays settled at 0 extra bodies!
                    puller.TargetId = tug.Id; puller.HoverY = stonePos.Y + 2.5; puller.PullX = 4000;
                    for (int i = 0; i < 30; i++) { Run(.1); yield return .02; }
                    bool stoneHeldBreeze = atlas.GetAllBodies().Count == 1 && ba.GetBlock(stonePos).Id == GraniteId;
                    // Storm pull (18,000 N > 12,385 N) -> stone pulls loose and drags east!
                    puller.PullX = 18000;
                    double stoneStartX = stonePos.X + .5, stoneDrag = 0;
                    for (int i = 0; i < 60; i++)
                    {
                        Run(.1); yield return .02;
                        var dragged = atlas.GetAllBodies().FirstOrDefault(b => b.Id != tug.Id);
                        if (dragged != null) stoneDrag = Math.Max(stoneDrag, dragged.Position.X - stoneStartX);
                    }
                    puller.TargetId = Guid.Empty;
                    Check("a stone block + ring holds firm in a breeze (4 kN, 0 bodies) and drags in a storm (18 kN)",
                        stoneHeldBreeze && stoneDrag > 2.0,
                        $"heldBreeze={stoneHeldBreeze}, stormDrag={stoneDrag:0.00} b");
                    Clear();
                    Scrub(106, 125, 2, 6, -3, 3);

                    // Part B: Forged Iron Anchor (900 kg, atlasGrip=4.0 -> holds ~35.3 kN!) under the EXACT SAME 18 kN storm pull!
                    var ancPos = At(108, 0).UpCopy(2);
                    ba.SetBlock(AnchorId("north"), ancPos);
                    var tug2 = atlas.CreateBody("barge2", new Vec3d(ancPos.X + 12.5, ancPos.Y + 2.5, ancPos.Z + .5));
                    for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++) tug2.SetBlock(x, 0, z, "horizonshulls:planking-oak");
                    var rAnc = atlas.AddRope(Coil("iron").Spec, RopeEnd.ToWorld(new Vec3d(ancPos.X + .5, ancPos.Y + 1.01, ancPos.Z + .5), ancPos), RopeEnd.ToBody(tug2.Id, new Vec3d(0.5, 0.5, 1.5), new BlockPos(0, 0, 1, 0)), 12.5, 20);
                    puller.TargetId = tug2.Id; puller.HoverY = ancPos.Y + 2.5; puller.PullX = 18000;
                    for (int i = 0; i < 60; i++) { Run(.1); yield return .02; }
                    puller.TargetId = Guid.Empty;
                    bool ironHeldStorm = atlas.GetAllBodies().Count == 1 && ba.GetBlock(ancPos) is BlockAnchor;
                    double bargeDrift = tug2.Position.X - (ancPos.X + 12.5);
                    // Now haul the SAME 900 kg iron anchor STRAIGHT UP with a hand-crank winch (1,100 kgf > 900 kg)!
                    atlas.RemoveRope(rAnc.Id); atlas.RemoveBody(tug2.Id);
                    var wTop = At(108, -1).UpCopy(10);
                    ba.SetBlock(GraniteId, wTop.DownCopy());
                    var wb = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south"));
                    ba.SetBlock(wb.Id, wTop);
                    yield return .2;
                    var winch = ba.GetBlockEntity(wTop) as WinchEntity;
                    who.Body.Pos.SetPos(wTop.X + .5, wTop.Y + 1, wTop.Z + .5);
                    var wsel = new BlockSelection { Position = wTop, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) };
                    who.Slot.Itemstack = Coil("iron").Roll(20);
                    wb.OnBlockInteractStart(sapi.World, who.Player, wsel); wb.OnBlockInteractStop(.1f, sapi.World, who.Player, wsel);
                    var rUp = winch?.Rope;
                    atlas.SetRopeLength(rUp.Id, 7.6, rUp.Full);
                    atlas.TieRope(rUp.Id, false, RopeEnd.ToWorld(new Vec3d(ancPos.X + .5, ancPos.Y + 1.01, ancPos.Z + .5), ancPos));
                    wb.OnBlockInteractStart(sapi.World, who.Player, wsel);
                    double ironRise = 0;
                    for (int i = 0; i < 120; i++)
                    {
                        wb.OnBlockInteractStep(1f, sapi.World, who.Player, wsel);
                        Run(.1); yield return .02;
                        var ab = atlas.GetAllBodies().FirstOrDefault();
                        if (ab != null) ironRise = Math.Max(ironRise, ab.Position.Y - (ancPos.Y + .5));
                    }
                    wb.OnBlockInteractStop(12f, sapi.World, who.Player, wsel);
                    Check("a 900 kg iron anchor (atlasGrip=4.0) holds firm in the 18 kN storm where stone dragged, yet breaks straight out on a hand crank",
                        ironHeldStorm && bargeDrift < 2.0 && ironRise > 0.8,
                        $"heldStorm={ironHeldStorm}, bargeDrift={bargeDrift:0.00} b, verticalCrankLift={ironRise:0.00} b");
                }
                finally
                {
                    atlas.UnregisterForceProvider(puller.ProviderId);
                }
                Scrub(106, 125, 2, 12, -3, 3);
                Clear();
            }

            // ------------------------------------------------------------ 6. Bow anchor aboard a real boat: winch Release -> auto-Part -> seabed settle -> anchor holds boat
            {
                var boat = Launch(30, 0, 7, out _);
                yield return .5;
                var b = boat.Body;
                var hp = b.GetBlockPositions().First(q => b.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm"));
                // Find the bowmost hull/deck cell AT hp.Y & hp.Z so the outboard anchor at (bowX + 1, hp.Y, hp.Z) connects directly to the bow rail!
                int bowX = b.GetBlockPositions().Where(q => q.Y == hp.Y && q.Z == hp.Z).Max(q => q.X);
                b.SetBlock(bowX - 1, hp.Y + 1, hp.Z, "ropewerks:winch-east");
                b.SetBlock(bowX + 1, hp.Y, hp.Z, "ropewerks:anchor-north"); // outboard off bow, connected to bowX!
                yield return .3;
                var wLive = atlas.LivePos(b.Id, bowX - 1, hp.Y + 1, hp.Z);
                var wb = (BlockWinch)ba.GetBlock(wLive);
                var winch = ba.GetBlockEntity(wLive) as WinchEntity;
                who.Body.Pos.SetPos(b.Position.X, b.Position.Y + 2, b.Position.Z);
                var wsel = new BlockSelection { Position = wLive, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) };
                who.Slot.Itemstack = Coil("iron").Roll(30);
                wb.OnBlockInteractStart(sapi.World, who.Player, wsel); wb.OnBlockInteractStop(.1f, sapi.World, who.Player, wsel);
                var rBow = winch?.Rope;
                winch?.Set(4); // unrestricted anchor drop
                atlas.SetRopeLength(rBow.Id, 2.8, rBow.Full);
                atlas.TieRope(rBow.Id, false, RopeEnd.ToBody(b.Id, new Vec3d(bowX + 1.5, hp.Y + 1.01, hp.Z + .5), new BlockPos(bowX + 1, hp.Y, hp.Z, 0)));
                // While braked, anchor stays stowed aboard (still 1 body!) AND must NOT leak Grip=4.0 onto the parent boat hull (Mod #3)!
                var gripProp = b.GetType().GetProperty("Grip", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                double stowedBoatGrip = gripProp != null ? (double)gripProp.GetValue(b) : -1;
                for (int i = 0; i < 10; i++) { Run(.1); yield return .05; }
                bool stayedStowed = atlas.GetAllBodies().Count == 1;
                // Flip winch lever to Release -> anchor auto-parts from ship bow and plunges to seabed!
                winch?.Brake(false);
                bool parted = false; bool tagsClean = false; double hitAt = -1; bool brakedBow = false; double partedAncGrip = -1;
                for (int i = 0; i < 60; i++)
                {
                    Run(.1); yield return .05;
                    var ancBody = atlas.GetAllBodies().FirstOrDefault(x => x.Id != b.Id);
                    if (ancBody != null)
                    {
                        parted = true;
                        tagsClean = ancBody.Tags.ContainsKey("atlasLoose") && !ancBody.Tags.ContainsKey(Ship.BowTag) && !ancBody.Tags.ContainsKey(Ship.AnchorTag);
                        if (gripProp != null) partedAncGrip = (double)gripProp.GetValue(ancBody);
                        if (hitAt < 0 && ancBody.OnGround && ancBody.Position.Y < h.Surface - 2) hitAt = clock;
                        if (hitAt >= 0 && !brakedBow && clock - hitAt >= 0.30) { brakedBow = true; winch?.Brake(true); break; }
                    }
                    else if (parted) break;
                }
                // Let anchor settle onto seabed blocks
                for (int i = 0; i < 80 && atlas.GetAllBodies().Count > 1; i++) Run(.1);
                int depth = rBow?.A.Tie == RopeTie.World && rBow.A.Cell != null ? h.Surface - rBow.A.Cell.Y : -99;
                bool settledSeabed = atlas.GetAllBodies().Count == 1 && rBow != null && rBow.A.Tie == RopeTie.World && rBow.A.Cell != null && ba.GetBlock(rBow.A.Cell) is BlockAnchor && depth >= 3;
                Check("an outboard bow iron anchor keeps boat hull grip normal while stowed, auto-parts on winch release with 4.0 grip & clean tags, and settles on seabed",
                    stayedStowed && stowedBoatGrip == 0 && parted && partedAncGrip >= 3.9 && tagsClean && settledSeabed,
                    $"stayedStowed={stayedStowed}, boatGrip={stowedBoatGrip:0.0}, ancGrip={partedAncGrip:0.0}, parted={parted}, tagsClean={tagsClean}, settledSeabed={settledSeabed}, depth={depth} b, chainOut={rBow?.Length:0.0} b");
                if (rBow?.A.Tie == RopeTie.World && rBow.A.Cell != null) ba.SetBlock(0, rBow.A.Cell);
                Clear();
            }

            // ------------------------------------------------------------ 7. Land-claim security (Crit #1) + own-claim auto-settle (Crit #2)
            {
                MakePad(105, 120, -6, 6);
                var owner = Person("claim-owner-uid", 990044);
                var stranger = Person("claim-stranger-uid", 990045);
                var claim = new LandClaim
                {
                    OwnedByEntityId = 0,
                    OwnedByPlayerUid = "claim-owner-uid",
                    LastKnownOwnerName = "Owner",
                    Areas = new List<Cuboidi> { new(At(108, -4).X, h.Surface + 2, At(108, -4).Z, At(116, 4).X, h.Surface + 15, At(116, 4).Z) },
                    PermittedPlayerUids = new Dictionary<string, EnumBlockAccessFlags> { ["claim-stranger-uid"] = EnumBlockAccessFlags.Use }
                };
                sapi.World.Claims.Add(claim);
                try
                {
                    var rs = sapi.ModLoader.GetModSystem<RopeSystem>();
                    var claimedAnc = At(110, 0).UpCopy(2);
                    var claimedChest = At(112, 0).UpCopy(2);
                    var claimedRing = claimedChest.UpCopy(1);
                    ba.SetBlock(AnchorId("north"), claimedAnc);
                    ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, claimedChest);
                    ba.SetBlock(RingId("up"), claimedRing);
                    // Corner double-chest in a wooden room (C1 adjacent to wooden walls N/E + floor DOWN, C2 west of C1 with ring on top of C2).
                    for (int wx = 113; wx <= 116; wx++) for (int wz = -3; wz <= -1; wz++) ba.SetBlock(PlankId, At(wx, wz).UpCopy(2));
                    for (int wy = 3; wy <= 5; wy++)
                    {
                        for (int wx = 113; wx <= 116; wx++) ba.SetBlock(PlankId, At(wx, -3).UpCopy(wy));
                        for (int wz = -3; wz <= -1; wz++) ba.SetBlock(PlankId, At(116, wz).UpCopy(wy));
                    }
                    var cornerC1 = At(115, -2).UpCopy(3);
                    var cornerC2 = At(114, -2).UpCopy(3);
                    var cornerRing = cornerC2.UpCopy(1);
                    int chestId = sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id;
                    ba.SetBlock(chestId, cornerC1);
                    ba.SetBlock(chestId, cornerC2);
                    ba.SetBlock(RingId("up"), cornerRing);
                    yield return .1;

                    // 7a. Stranger with Use-only permission MUST NOT tie to claimed anchor, ring, single chest, or corner double-chest (Crit #1)!
                    stranger.Body.Pos.SetPos(claimedAnc.X + .5, claimedAnc.Y + 1, claimedAnc.Z + 1.5);
                    int beforeRopes = atlas.Ropes.Count;
                    stranger.Slot.Itemstack = Coil("flax").Roll(15);
                    rs.Tie(stranger.Player, stranger.Slot, new BlockSelection { Position = claimedAnc, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
                    rs.Tie(stranger.Player, stranger.Slot, new BlockSelection { Position = claimedRing, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) });
                    rs.Tie(stranger.Player, stranger.Slot, new BlockSelection { Position = claimedChest, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) });
                    stranger.Body.Pos.SetPos(cornerC1.X + .5, cornerC1.Y + 1, cornerC1.Z + 1.5);
                    rs.Tie(stranger.Player, stranger.Slot, new BlockSelection { Position = cornerC1, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) });
                    bool useOnlyBlocked = atlas.Ropes.Count == beforeRopes;

                    // 7b. Mining an unclaimed block right beneath the claim floor (y = Surface + 1) MUST NOT auto-drop claimed anchor!
                    ba.SetBlock(0, claimedAnc.DownCopy());
                    for (int i = 0; i < 10; i++) { Run(.1); yield return .05; }
                    bool floorProtected = atlas.GetAllBodies().Count == 0 && ba.GetBlock(claimedAnc) is BlockAnchor;
                    ba.SetBlock(GraniteId, claimedAnc.DownCopy());

                    // 7c. Owner's dropped anchor inside their OWN claim MUST auto-settle (Crit #2), while unowned/foreign body MUST NOT!
                    var ownDrop = At(110, 2).UpCopy(6);
                    ba.SetBlock(AnchorId("north"), ownDrop);
                    if (ba.GetBlockEntity(ownDrop) is AnchorEntity ownAe) ownAe.OwnerUid = "claim-owner-uid";
                    for (int i = 0; i < 20 && atlas.GetAllBodies().Count == 0; i++) yield return .05;
                    bool ownLoosened = atlas.GetAllBodies().Count == 1;
                    for (int i = 0; i < 120 && atlas.GetAllBodies().Count > 0; i++) Run(.05);
                    bool ownSettled = ownLoosened && atlas.GetAllBodies().Count == 0 && ba.GetBlock(At(110, 2).UpCopy(2)) is BlockAnchor;

                    // Foreign/unowned loose body dropped directly into owner's claim MUST stay blocked from settling!
                    var foreignPos = At(114, 2).UpCopy(3);
                    var foreignBody = atlas.CreateBody("anchor", new Vec3d(foreignPos.X + .5, foreignPos.Y + .5, foreignPos.Z + .5));
                    foreignBody.SetBlock(0, 0, 0, "ropewerks:anchor-north");
                    foreignBody.SetTag("atlasLoose", "1"); foreignBody.SetTag("atlasSimple", "1");
                    for (int i = 0; i < 60; i++) Run(.05);
                    bool foreignBlocked = atlas.GetBody(foreignBody.Id) != null;

                    Check("land claims block Use-only rope ties and floor-mining griefing, allow owner auto-settle, and block foreign settle",
                        useOnlyBlocked && floorProtected && ownSettled && foreignBlocked,
                        $"useBlocked={useOnlyBlocked}, floorProt={floorProtected}, ownSettled={ownSettled}, foreignBlocked={foreignBlocked}");
                }
                finally
                {
                    sapi.World.Claims.Remove(claim);
                    Clear();
                    Scrub(105, 120, 2, 16, -6, 6);
                }
            }

            // ------------------------------------------------------------ 8. 90-deg yawed chest auto-settle rotates BOTH block & BE MeshAngle (Mod #5) + Ledge settle avoids mid-air (Mod #4) + Rests() guard
            {
                MakePad(105, 120, -6, 6);
                var cPos = At(112, 0).UpCopy(2);
                var rPos = cPos.UpCopy(1);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, cPos);
                float beforeAngle = 0f;
                if (ba.GetBlockEntity(cPos) is BlockEntityGenericTypedContainer be0)
                {
                    be0.Inventory[0].Itemstack = Stack("game:ingot-copper", 3);
                    be0.Inventory[0].MarkDirty();
                    beforeAngle = be0.MeshAngle;
                    be0.MarkDirty(true);
                }
                ba.SetBlock(RingId("up"), rPos);
                yield return .1;
                // Cast off, yaw 90 deg clockwise around +Y (East -> South: local +X -> +Z, i.e., -90 deg right-handed Y), let auto-settle!
                (ba.GetBlockEntity(rPos) as RingEntity)?.CastOff(null);
                var chestBody = atlas.GetAllBodies().FirstOrDefault();
                if (chestBody != null)
                {
                    double half = -Math.PI / 4.0; // rotates (1,0,0) -> (0,0,1)
                    chestBody.SetPose(chestBody.Position.AddCopy(0, 0.25, 0), new AtlasQuatD(0, Math.Sin(half), 0, Math.Cos(half)));
                    chestBody.LinearVelocity = new Vec3d(); chestBody.AngularVelocity = new Vec3d();
                }
                for (int i = 0; i < 120 && atlas.GetAllBodies().Count > 0; i++) Run(.05);
                Block settledBlk = null; float afterAngle = beforeAngle; int afterIngots = 0;
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dy = 2; dy <= 4; dy++)
                        {
                            var p = At(112 + dx, dz).UpCopy(dy);
                            if (ba.GetBlockEntity(p) is BlockEntityGenericTypedContainer be1)
                            {
                                settledBlk = ba.GetBlock(p);
                                afterAngle = be1.MeshAngle;
                                afterIngots = Count(be1.Inventory, "game:ingot-copper");
                            }
                        }
                float angleDelta = Math.Abs(GameMath.AngleRadDistance(beforeAngle, afterAngle));
                bool yawRotatedBoth = settledBlk?.Code?.Path == "chest-south" && Math.Abs(angleDelta - GameMath.PIHALF) < 0.08f && afterIngots == 3;

                // Ledge check (Mod #4): anchor resting on a 1x1 pillar (empty air on all 4 sides) with a slab occupying (0,0,0) settles at (0,+1,0) on top, NOT sideways into air!
                Scrub(116, 120, 0, 10, -3, 3);
                var pillar = At(118, 0).UpCopy(3);
                ba.SetBlock(GraniteId, pillar);
                var slabPos = pillar.UpCopy(1);
                ba.SetBlock(h.Id("game:plankslab-pine-down-free"), slabPos);
                var ledgeBody = atlas.CreateBody("anchor", new Vec3d(slabPos.X + .5, slabPos.Y + 1.0, slabPos.Z + .5));
                ledgeBody.SetBlock(0, 0, 0, "ropewerks:anchor-north");
                ledgeBody.SetTag("atlasLoose", "1"); ledgeBody.SetTag("atlasSimple", "1");
                for (int i = 0; i < 120 && atlas.GetAllBodies().Count > 0; i++) Run(.05);
                bool ledgeSettledOnTop = atlas.GetAllBodies().Count == 0 && ba.GetBlock(slabPos.UpCopy(1)) is BlockAnchor;
                // Wait another 1.0 s -> must NOT re-loosen or fall off the pillar!
                for (int i = 0; i < 15; i++) { Run(.05); yield return .05; }
                bool ledgeStayed = atlas.GetAllBodies().Count == 0 && ba.GetBlock(slabPos.UpCopy(1)) is BlockAnchor;

                // Kin & Craft Rests() check on BlockRing & BlockAnchor
                var ringBlk = sapi.World.GetBlock(RingId("up"));
                var ancBlk = sapi.World.GetBlock(AnchorId("north"));
                bool activeHelp = ringBlk.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length > 0
                    && ancBlk.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length > 0;
                sapi.ObjectCache["villagers.off"] = new[] { "ropewerks" };
                bool restedHelp;
                try
                {
                    restedHelp = ringBlk.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length == 0
                        && ancBlk.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length == 0;
                }
                finally { sapi.ObjectCache.Remove("villagers.off"); }

                Check("90-deg yawed chest rotates block+MeshAngle on auto-settle, ledge settle stays supported, and Ring/Anchor honor Rests()",
                    yawRotatedBoth && ledgeSettledOnTop && ledgeStayed && activeHelp && restedHelp,
                    $"chest={settledBlk?.Code?.Path} dAngle={angleDelta * GameMath.RAD2DEG:0.0}deg ingots={afterIngots}/3, ledge={ledgeSettledOnTop}/{ledgeStayed}, rests={activeHelp}/{restedHelp}");
                Scrub(105, 120, 0, 10, -6, 6);
                Clear();
            }
        }

        // ------------------------------------------------------------ Save / Restart mid-hang verification (ancr / ancrb)

        IEnumerable<double> BeforeAnchorRestart()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            ItemCoil Coil(string m) => (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m));
            int GraniteId = h.Id("game:rock-granite");
            int AnchorId = sapi.World.GetBlock(new AssetLocation("ropewerks:anchor-north")).Id;
            var who = Person("anchorman2", 990043);
            // Put winch 20 blocks above pad, hang iron anchor 10 blocks below it on braked chain
            var wPos = At(115, 5).UpCopy(22);
            ba.SetBlock(GraniteId, wPos.DownCopy());
            var wb = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south"));
            ba.SetBlock(wb.Id, wPos);
            yield return .2;
            var winch = ba.GetBlockEntity(wPos) as WinchEntity;
            who.Body.Pos.SetPos(wPos.X + .5, wPos.Y + 1, wPos.Z + .5);
            var wsel = new BlockSelection { Position = wPos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) };
            who.Slot.Itemstack = Coil("iron").Roll(35);
            wb.OnBlockInteractStart(sapi.World, who.Player, wsel); wb.OnBlockInteractStop(.1f, sapi.World, who.Player, wsel);
            var r = winch?.Rope;
            var ancPos = At(115, 6).UpCopy(12);
            ba.SetBlock(AnchorId, ancPos);
            atlas.SetRopeLength(r.Id, 10.2, r.Full);
            atlas.TieRope(r.Id, false, RopeEnd.ToWorld(new Vec3d(ancPos.X + .5, ancPos.Y + 1.01, ancPos.Z + .5), ancPos));
            for (int i = 0; i < 20 && atlas.GetAllBodies().Count == 0; i++) yield return .05;
            Run(3);
            var body = atlas.GetAllBodies().FirstOrDefault();
            Check("before restart: iron anchor hangs mid-air on braked winch chain",
                body != null && body.BlockCount == 1 && body.Tags.ContainsKey("atlasLoose") && !body.OnGround && r != null && r.A.Tie == RopeTie.Body,
                $"bodies={atlas.GetAllBodies().Count}, y={body?.Position.Y:0.00}, chainOut={r?.Length:0.0}");
        }

        IEnumerable<double> AfterAnchorRestart()
        {
            yield return .5;
            Run(2);
            var bodies = atlas.GetAllBodies();
            var anchorBody = bodies.FirstOrDefault(b => b.Tags.ContainsKey("atlasLoose"));
            var winchRope = atlas.Ropes.FirstOrDefault(RopeSystem.OnWinch);
            // Count any stray anchor blocks on the ground below to ensure zero duplication
            var ba = sapi.World.BlockAccessor;
            int stray = 0;
            for (int dx = -3; dx <= 3; dx++)
                for (int dz = -3; dz <= 3; dz++)
                    for (int dy = 0; dy <= 25; dy++)
                        if (ba.GetBlock(At(115 + dx, 6 + dz).UpCopy(dy)) is BlockAnchor) stray++;
            double expectedY = h.Surface + 12.0;
            Check("after restart: iron anchor still hangs at the same height on its chain with zero loss or duplication",
                bodies.Count == 1 && anchorBody != null && anchorBody.BlockCount == 1 && !anchorBody.OnGround && Math.Abs(anchorBody.Position.Y - expectedY) < 2.0 && winchRope != null && winchRope.A.Tie == RopeTie.Body && winchRope.A.BodyId == anchorBody.Id && stray == 0,
                $"bodies={bodies.Count}, y={anchorBody?.Position.Y:0.00} (expected ~{expectedY:0.0}), ropeEnd={winchRope?.A.Tie}, strayBlocks={stray}");
            // Cleanup
            ba.SetBlock(0, At(115, 5).UpCopy(22));
            ba.SetBlock(0, At(115, 5).UpCopy(21));
            Clear();
        }
        sealed class TestPullForce : IForceProvider
        {
            public string ProviderId => "hullsrobot.anchorpull";
            public Guid TargetId;
            public double HoverY, PullX;
            public void ApplyForces(ISubGridBody body, double dt, ICoreServerAPI sapi)
            {
                if (body.Id != TargetId) return;
                // Gentle vertical hold spring + steady horizontal storm pull (identical to real wind drag on a hull).
                double fy = body.Mass * G + (HoverY - body.Position.Y) * body.Mass * 8.0 - body.LinearVelocity.Y * body.Mass * 4.0;
                body.AddForce(new Vec3d(PullX, fy, 0));
            }
        }
    }
}
