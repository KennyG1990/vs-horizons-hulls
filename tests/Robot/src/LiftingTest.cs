using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using HorizonsHulls.Overview;
using RopeWerks;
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
        /// End-to-end server verification for ROPE-3 (vs-ropewerks#5):
        /// 64-block cargo baskets, lifting hooks (mounted &amp; hoist-end), bluff-body light-load sway,
        /// Balance Board slung-load accounting, breaking/unequal legs, sequential rope cuts, and claim/Rests() guards.
        /// </summary>
        IEnumerable<double> Lifting()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            var rs = sapi.ModLoader.GetModSystem<RopeSystem>();
            var doMethod = typeof(RopeSystem).GetMethod("Do", BindingFlags.Instance | BindingFlags.NonPublic);
            void SendDeed(IServerPlayer p, RopeDeed d) => doMethod.Invoke(rs, new object[] { p, d });

            ItemCoil CoilItem(string m) => (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m));
            int RingId(string side = "up") => sapi.World.GetBlock(new AssetLocation("ropewerks:ring-" + side)).Id;
            int HookId(string side = "down") => sapi.World.GetBlock(new AssetLocation("ropewerks:hook-" + side)).Id;
            int GraniteId = h.Id("game:rock-granite");
            int PlankId = h.Id("game:planks-oak-ud");
            int SlabId = h.Id("game:plankslab-pine-down-free");
            var fenceBlock = sapi.World.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Code.Path.StartsWith("woodenfence-oak-ew"))
                ?? sapi.World.Blocks.FirstOrDefault(b => b?.Code?.Domain == "game" && b.Code.Path.StartsWith("woodenfence-"));
            int FenceId = fenceBlock?.Id ?? PlankId;
            var who = Person("rigger", 990051);
            double Hold(double sec, System.Func<double> what) { double sum = 0; int n = 0; Run(sec, () => { sum += what(); n++; }); return sum / Math.Max(1, n); }

            // ------------------------------------------------------------ 1. Off-center crate on 4 legs to 1 hoist hook
            {
                var beam = Stone(40, 38, 0);
                var beamKnot = Mid(beam, -0.02);
                var crateDef = Raft(7, 2, (x, z) => x == 0 ? "rock-granite" : "planks-aged-ud"); // 11.4 t (< 25 t steel hoist)
                var corners = new[] { new Vec3d(0, 1, 0), new Vec3d(7, 1, 0), new Vec3d(7, 1, 2), new Vec3d(0, 1, 2) };
                var cornerCells = new[] { new BlockPos(0, 0, 0, 0), new BlockPos(6, 0, 0, 0), new BlockPos(6, 0, 1, 0), new BlockPos(0, 0, 1, 0) };
                double hoistLen = 4.5, legHigh = 5.0;
                var hookPt = beamKnot.AddCopy(0, -hoistLen, 0);

                // 1a. Four equal sling legs clipped to 1 hoist hook -> hangs crooked (~11.9 deg) with CoM straight under hook.
                var b1 = Load(At(40, 0).ToVec3d().Add(0, 20, 0), crateDef);
                var com = b1.LocalCenterOfMass.Clone();
                double offCenter = 3.5 - com.X;
                double bookTilt = Math.Atan2(offCenter, 1.0 + legHigh - com.Y) * GameMath.RAD2DEG;
                Place(b1, b1.Position + (hookPt - b1.LocalToWorld(new Vec3d(3.5, 1 + legHigh, 1.0))));
                var hoist1 = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToWorld(beamKnot, beam), hoistLen, hoistLen, new[] { hookPt, beamKnot });
                hoist1.Note = "hookA";
                double evenLen = Math.Sqrt(3.5 * 3.5 + 1.0 * 1.0 + legHigh * legHigh);
                for (int i = 0; i < 4; i++)
                    atlas.AddRope(Coil("steel"), RopeEnd.ToBody(b1.Id, corners[i], cornerCells[i]), RopeEnd.ToHook(hoist1.Id, false), evenLen, evenLen, new[] { b1.LocalToWorld(corners[i]), hookPt });
                Run(60);
                double tiltEven = Hold(4, () => Tilt(b1));
                double offHookEven = Math.Abs(Hold(4, () => b1.Position.X) - beamKnot.X);
                Clear(); yield return .05;

                // 1b. Four guide-shortened legs (measured from hook straight above CoM) -> hangs level (< 1.0 deg), heavy end carries more pull.
                var b2 = Load(At(40, 0).ToVec3d().Add(0, 20, 0), crateDef);
                Place(b2, b2.Position + (hookPt - b2.LocalToWorld(new Vec3d(com.X, 1 + legHigh, com.Z))));
                var hoist2 = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToWorld(beamKnot, beam), hoistLen, hoistLen, new[] { hookPt, beamKnot });
                hoist2.Note = "hookA";
                var legs2 = new List<IRope>();
                for (int i = 0; i < 4; i++)
                {
                    double dx = corners[i].X - com.X, dz = corners[i].Z - com.Z;
                    double l = Math.Sqrt(dx * dx + dz * dz + legHigh * legHigh);
                    legs2.Add(atlas.AddRope(Coil("steel"), RopeEnd.ToBody(b2.Id, corners[i], cornerCells[i]), RopeEnd.ToHook(hoist2.Id, false), l, l, new[] { b2.LocalToWorld(corners[i]), hookPt }));
                }
                Run(40);
                double tiltLevel = Tilt(b2);
                double heavyT = Hold(2, () => (legs2[0].Tension + legs2[3].Tension) * 0.5) / 9810.0;
                double lightT = (legs2[1].Tension + legs2[2].Tension) * 0.5 / 9810.0;
                Check("off-center crate hangs crooked on 4 equal hook legs and level (< 1.0 deg) on guide-shortened legs",
                    tiltEven > 8.0 && Math.Abs(tiltEven - bookTilt) < 2.5 && offHookEven < 0.45 && tiltLevel < 1.0 && heavyT > lightT * 1.4,
                    $"evenTilt={tiltEven:0.0}deg (book {bookTilt:0.0}deg, offX={offHookEven:0.00}), levelTilt={tiltLevel:0.00}deg, heavyLeg={heavyT:0.00}t vs lightLeg={lightT:0.00}t");
                ba.SetBlock(0, beam);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 2. Light large crate swings above critical speed & calms when slowed by 10%
            {
                var beam = Stone(40, 38, 0);
                var hook = Mid(beam, -0.02);
                var box = (from x in Enumerable.Range(0, 3) from y in Enumerable.Range(0, 3) from z in Enumerable.Range(0, 3)
                           where x is 0 or 2 || y is 0 or 2 || z is 0 or 2
                           select (x, y, z, "linen-normal-down")).ToArray();
                var crate = Load(At(40, 0).ToVec3d().Add(0, 20, 0), box);
                Hang(crate, hook, beam, new Vec3d(1.5, 13.0, 1.5), Coil("steel"), (new Vec3d(1.5, 3.0, 1.5), 10.0));

                double MeasureLatSway(double u, double settleSec, double sampleSec)
                {
                    Blow(_ => new Vec3d(u, 0, 0));
                    Run(settleSec);
                    double loZ = 1e9, hiZ = -1e9;
                    Run(sampleSec, () =>
                    {
                        double dz = crate.Position.Z - hook.Z;
                        double dy = Math.Max(1.0, hook.Y - crate.Position.Y);
                        double latDeg = Math.Atan2(dz, dy) * GameMath.RAD2DEG;
                        if (latDeg < loZ) loZ = latDeg;
                        if (latDeg > hiZ) hiZ = latDeg;
                    });
                    return hiZ - loZ;
                }

                double uCrit = -1, swayCrit = 0, lastSway = 0;
                for (double u = 6.5; u <= 14.0; u += 0.5)
                {
                    double sw = MeasureLatSway(u, 22, 16);
                    lastSway = sw;
                    if (sw >= 10.0) { uCrit = u; swayCrit = sw; break; }
                    yield return .02;
                }
                double swaySlow = uCrit > 0 ? MeasureLatSway(uCrit * 0.90, 40, 16) : 99;
                Check("a light large crate begins to swing above its critical airspeed and calms down when slowed by 10%",
                    uCrit > 0 && swayCrit >= 10.0 && swaySlow < swayCrit * 0.35 && swaySlow < 4.0,
                    $"mass={crate.Mass:0}kg, uCrit={uCrit:0.0} b/s -> latSway={swayCrit:0.0}deg (last={lastSway:0.0}), at 0.9*uCrit ({uCrit * 0.9:0.0} b/s) -> latSway={swaySlow:0.0}deg");
                Blow(_ => new Vec3d());
                ba.SetBlock(0, beam);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 3. 5 t release on airship (unvented vs vented) + Balance Board Gather.Of
            {
                double heldLoad = 99;
                double RunRelease(bool ventFirst, out double peakVy, out double riseH, out double boardWithLoad, out double boardAfterDrop)
                {
                    Clear(); Blow(_ => new Vec3d());
                    var ship = Flyer(45, h.Surface, 0, grow: 1.5);
                    var b = ship.Body;
                    // Bolt a lifting hook onto the underside of the hull near Balance.Under.
                    var bal0 = Gather.Of(atlas, ship);
                    var underCell = bal0.Hook()?.Cell ?? new BlockPos(0, 0, 0, 0);
                    var hookCell = underCell.DownCopy();
                    b.SetBlock(hookCell.X, hookCell.Y, hookCell.Z, "ropewerks:hook-down");
                    var hookLocal = new Vec3d(hookCell.X + 0.5, hookCell.Y + 0.34, hookCell.Z + 0.5);

                    // Climb high enough (keel ~35+ b above water) so the 5.4 t underslung load hangs completely clear of the harbour pool.
                    Up(ship, 45);
                    Up(ship, 45);
                    var hookWorld = b.LocalToWorld(hookLocal);
                    var cargo = Load(hookWorld.AddCopy(0, -6.0, 0), (0, 0, 0, "rock-granite"), (1, 0, 0, "rock-granite"));
                    Place(cargo, cargo.Position + (hookWorld.AddCopy(0, -5.0, 0) - cargo.LocalToWorld(new Vec3d(1.0, 1.0, 0.5))));
                    var hoist = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToBody(b.Id, hookLocal, hookCell), 2.5, 2.5, new[] { hookWorld.AddCopy(0, -2.5, 0), hookWorld });
                    hoist.Note = "hookA";
                    var sling = atlas.AddRope(Coil("steel"), RopeEnd.ToBody(cargo.Id, new Vec3d(1.0, 1.0, 0.5), new BlockPos(0, 0, 0, 0)), RopeEnd.ToHook(hoist.Id, false), 2.5, 2.5, new[] { cargo.LocalToWorld(new Vec3d(1.0, 1.0, 0.5)), hookWorld.AddCopy(0, -2.5, 0) });

                    // Stabilize hover carrying the 5.4 t load (governor heats balloon to match hull + 5.4 t load).
                    double totalMass = ship.Mass + cargo.Mass + 60.0;
                    double vol = ship.Bags.Sum(g => g.Volume);
                    for (int k = 0; k < 25; k++)
                        foreach (var g in ship.Bags)
                            g.AddHeat((totalMass * g.Volume / vol - g.LiftKg) / Math.Max(.1, g.LiftPerDegreeKg) * g.JoulesPerDegree);
                    // The burners need their time for a load like this: up with the key until she is back at her altitude, then let go.
                    Run(6, () => Keep(ship)); ship.Climb = 1; double climbs = 0; while (climbs < 240 && (climbs < 20 || b.Position.Y - ship.Keel < h.Surface + 45)) { Run(1, () => Keep(ship)); climbs++; }
                    ship.Climb = 0; if (tell) Log($"L up with the load after {climbs:0} s, keel {b.Position.Y - ship.Keel - h.Surface:0.0} over the water");
                    if (!ventFirst) heldLoad = 0;
                    for (int t = 0; t < 10; t++) { for (int k = 0; k < 6; k++) { Run(2, () => Keep(ship)); if (t >= 5 && !ventFirst) heldLoad = Math.Max(heldLoad, Math.Abs(b.Position.Y - ship.Keel - ship.HeldHeight)); } if (tell) Log($"L {t * 12 + 12} s: {b.Position.Y - ship.Keel - ship.HeldHeight:0.0} from the altitude to hold, {b.LinearVelocity.Y:0.00} a second, lift {ship.Lift:0} of {ship.Mass + cargo.Mass:0}, most {ship.MostLift:0}, flame {ship.Flame:0.00}, cargo {cargo.LinearVelocity.Y:0.0}"); }
                    boardWithLoad = Gather.Of(atlas, ship).Load;

                    if (ventFirst)
                    {
                        // As with any crane: set the load down, go on letting hot air out until the rope no longer carries it, then open the hook.
                        ship.Climb = -1; double down = 0;
                        while (down < 120 && ship.Lift > ship.Mass * 1.15) { Run(.5, () => Keep(ship)); down += .5; }
                        ship.Climb = 0; Log($"set down after {down:0} s, lift {ship.Lift:0} of {ship.Mass:0}");
                    }

                    double y0 = b.Position.Y;
                    // One-click release of the cargo hook under full 5.4 t load!
                    who.Body.Pos.SetPos(b.Position.X, b.Position.Y + 1.5, b.Position.Z);
                    who.Slot.Itemstack = null;
                    var hookLive = atlas.LivePos(b.Id, hookCell.X, hookCell.Y, hookCell.Z);
                    if (hookLive != null && ba.GetBlock(hookLive) is BlockHook bh)
                        bh.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = hookLive, Face = BlockFacing.DOWN });
                    else
                        atlas.TieRope(hoist.Id, true, RopeEnd.Loose());

                    peakVy = 0; double maxY = y0;
                    for (int i = 0; i < 400; i++)
                    {
                        Run(0.05, () => Keep(ship));
                        if (b.LinearVelocity.Y > peakVy) peakVy = b.LinearVelocity.Y;
                        if (b.Position.Y > maxY) maxY = b.Position.Y;
                        if (tell && i % 20 == 0) Log($"D {(ventFirst ? "vented" : "straight")} {i * .05:0} s: {b.Position.Y - y0:0.0} up of {ship.HeldHeight + ship.Keel - y0:0.0}, {b.LinearVelocity.Y:0.00} a second, lift {ship.Lift:0} of {ship.Mass:0}, flame {ship.Flame:0.00} vent {ship.Vent:0.00}, {ship.Celsius:0} C, cargo {cargo.Position.Y - y0:0.0} at {cargo.LinearVelocity.Y:0.0}, keel {ship.Height(ba):0.0} over the ground");
                    }
                    riseH = maxY - y0;
                    boardAfterDrop = Gather.Of(atlas, ship).Load;
                    return cargo.Mass;
                }

                double cargoKg = RunRelease(false, out double vyNoVent, out double dhNoVent, out double balWith, out double balAfter);
                yield return .05;
                RunRelease(true, out double vyVent, out double dhVent, out _, out _);
                Check("a balloon holds her altitude with a load on the hook that weighs more than she does", heldLoad < 4, $"{heldLoad:0.0} blocks from the altitude she is to hold at most, in the second minute after the key was let go");
                Check("releasing 5 t from a ship hook causes rapid climb in the air vs a gentle one when it was set down first, and Balance Board counts the slung load",
                    balWith >= cargoKg - 50 && balAfter < balWith - 4500 && vyNoVent > 1.0 && dhNoVent > 8.0 && vyVent < vyNoVent * 0.65 && dhVent < dhNoVent * 0.65,
                    $"cargo={cargoKg:0}kg, board={balWith:0}->{balAfter:0}kg, noVent=(peakVy={vyNoVent:0.00} b/s, rise={dhNoVent:0.0} b), vented=(peakVy={vyVent:0.00} b/s, rise={dhVent:0.0} b)");
                Clear(); yield return .05;

                // At anchor with the key held down: the pull of the anchor is no load, so she does not heat against it and does not shoot up when it is taken in.
                {
                    var ship = Flyer(45, h.Surface, 0, grow: 1.5); Up(ship, 15); Run(10, () => Keep(ship)); bool down = ship.DropAnchor(ba, 40); ship.Climb = 1; Run(240, () => Keep(ship)); double hot = ship.Lift / ship.Mass, y = ship.Body.Position.Y;
                    ship.Climb = 0; Run(5, () => Keep(ship)); ship.RaiseAnchor(); double top = 0, fast = 0; for (int i = 0; i < 40; i++) { Run(1, () => Keep(ship)); top = Math.Max(top, ship.Body.Position.Y - y); fast = Math.Max(fast, ship.Body.LinearVelocity.Y); }
                    Check("four minutes of climbing against the anchor heat her no more than climbing does", down && hot < 1.8 && top < 20, $"anchor down {down}, lift {hot:0.00} times her weight, most she could {ship.MostLift / ship.Mass:0.0} times; anchor in: {top:0.0} blocks up, {fast:0.0} a second at most");
                }
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 4. 20-block basket + chest + sheep on 4 ropes: up, 200 b away, down, settles intact
            {
                // Force-load chunk columns along x = 105..325, z = -12..12 so destination 200 b away is loaded.
                int cx0 = (h.O.X + 100) >> 5, cx1 = (h.O.X + 330) >> 5;
                int cz0 = (h.O.Z - 16) >> 5, cz1 = (h.O.Z + 16) >> 5;
                for (int cx = cx0; cx <= cx1; cx++)
                    for (int cz = cz0; cz <= cz1; cz++)
                        sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
                for (int i = 0; i < 40 && ba.GetChunkAtBlockPos(At(310, 0)) == null; i++) yield return .1;

                void MakePadAt(int x0, int x1, int z0, int z1)
                {
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            for (int y = 2; y <= 28; y++) ba.SetBlock(0, At(x, z).UpCopy(y));
                            ba.SetBlock(GraniteId, At(x, z));
                            ba.SetBlock(GraniteId, At(x, z).UpCopy(1));
                        }
                }
                MakePadAt(106, 116, -5, 5);
                MakePadAt(304, 318, -7, 7);
                yield return .2;

                // Build a symmetric 23-payload-block cargo basket (4x3 pine-slab floor + 10 perimeter fences + 1 chest, ~4.2 t) + 4 corner iron rings = 27 cells.
                int bx0 = 110, bz0 = -1;
                int floorY = 2;
                for (int dx = 0; dx < 4; dx++)
                    for (int dz = 0; dz < 3; dz++)
                        ba.SetBlock(SlabId, At(bx0 + dx, bz0 + dz).UpCopy(floorY));
                for (int dx = 0; dx < 4; dx++)
                    for (int dz = 0; dz < 3; dz++)
                    {
                        if (dz == 1 && (dx == 1 || dx == 2)) continue;
                        ba.SetBlock(FenceId, At(bx0 + dx, bz0 + dz).UpCopy(floorY + 1));
                    }
                var chestPos = At(bx0 + 1, bz0 + 1).UpCopy(floorY + 1);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:chest-east")).Id, chestPos);
                if (ba.GetBlockEntity(chestPos) is BlockEntityGenericTypedContainer beChest)
                {
                    beChest.Inventory[0].Itemstack = Stack("game:ingot-copper", 5);
                    beChest.Inventory[0].MarkDirty();
                    beChest.MarkDirty(true);
                }
                var ringPositions = new[]
                {
                    At(bx0, bz0).UpCopy(floorY + 2),
                    At(bx0 + 3, bz0).UpCopy(floorY + 2),
                    At(bx0 + 3, bz0 + 2).UpCopy(floorY + 2),
                    At(bx0, bz0 + 2).UpCopy(floorY + 2)
                };
                foreach (var rp in ringPositions) ba.SetBlock(RingId("up"), rp);

                // Spawn a real live sheep standing inside the open basket floor beside the chest!
                var sheepType = sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path.Contains("sheep-bighorn-ewe"))
                    ?? sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path.Contains("sheep"));
                Entity sheep = null;
                if (sheepType != null)
                {
                    sheep = sapi.World.ClassRegistry.CreateEntity(sheepType);
                    sheep.ServerPos.SetPos(At(bx0 + 2, bz0 + 1).X + 0.5, h.Surface + floorY + 0.55, At(bx0 + 2, bz0 + 1).Z + 0.5);
                    sheep.Pos.SetFrom(sheep.ServerPos);
                    sapi.World.SpawnEntity(sheep);
                }
                yield return .2;

                // Overhead crane carriage carrying a powered hoist drum + lifting hook + 4 corner sling ropes.
                double craneY = h.Surface + 18.0;
                var crane = atlas.CreateBody("crane", new Vec3d(At(bx0 + 2, bz0 + 1).X, craneY, At(bx0 + 2, bz0 + 1).Z + 0.5));
                crane.SetBlock(0, 0, 0, "game:rock-granite");
                crane.IsAnchored = true;
                yield return .1;

                var drumLocal = new Vec3d(0.5, 0.0, 0.5);
                var drumWorld = crane.LocalToWorld(drumLocal);
                var hookStart = drumWorld.AddCopy(0, -7.5, 0);
                var hoist = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToBody(crane.Id, drumLocal, new BlockPos(0, 0, 0, 0)), 7.5, 30.0, new[] { hookStart, drumWorld });
                hoist.Note = HookOps.HookAToken;
                // Clip 4 flax sling ropes from the 4 corner rings to the single hoist hook.
                foreach (var rp in ringPositions)
                {
                    var rAt = new Vec3d(rp.X + 0.5, rp.Y + 0.58, rp.Z + 0.5);
                    double len = Math.Max(4.2, rAt.DistanceTo(hookStart) + 0.1);
                    atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(rAt, rp), RopeEnd.ToHook(hoist.Id, false), len, len, new[] { rAt, hookStart });
                }

                // Step 1: Wind hoist drum up -> RingEntity.WatchAshore() lifts all 27 blocks + chest + live sheep off the pad!
                atlas.DriveRope(hoist.Id, new RopeDrive { Holds = 60, OutAtMost = 0, Pulls = 140000, InAtMost = 2.0, Power = 300000 });
                ISubGridBody basket = null;
                double liftedY = 0;
                for (int i = 0; i < 80; i++)
                {
                    Run(0.1); yield return .02;
                    basket ??= atlas.GetAllBodies().FirstOrDefault(x => x.Id != crane.Id && x.Tags.ContainsKey("atlasLoose"));
                    if (basket != null)
                    {
                        liftedY = basket.Position.Y - (h.Surface + floorY + 0.5);
                        if (liftedY > 5.0) break;
                    }
                }
                // Lock brake once basket is 5+ blocks aloft.
                atlas.DriveRope(hoist.Id, new RopeDrive { Holds = 140000, OutAtMost = 0 });
                bool liftedOk = basket != null && basket.BlockCount == 27 && liftedY > 4.0;
                bool sheepAloft = sheep != null && sheep.Alive && basket != null && sheep.Pos.XYZ.DistanceTo(basket.Position) < 3.5;

                // Step 2: Carry basket 200 blocks east smoothly with 4 s ramp-up / cruise / 4 s ramp-down (zero teleport jerk)!
                double startBasketX = basket?.Position.X ?? 0;
                double craneStartX = crane.Position.X;
                const int rampTicks = 80, totalTicks = 880; // integral of trapezoid = (880 - 80) * 0.25 = 200.0 b exact
                for (int i = 0; i < totalTicks && basket != null; i++)
                {
                    double ramp = i < rampTicks ? (i + 0.5) / rampTicks : i >= totalTicks - rampTicks ? (totalTicks - i - 0.5) / rampTicks : 1.0;
                    double dxStep = 0.25 * ramp;
                    Place(crane, crane.Position.AddCopy(dxStep, 0, 0));
                    Run(0.05);
                    if (i % 40 == 0) yield return .02;
                }
                // Pause 6 s over destination pad so swing settles before lowering.
                for (int i = 0; i < 60 && basket != null; i++) { Run(0.1); if (i % 15 == 0) yield return .02; }
                double traveledX = basket != null ? basket.Position.X - startBasketX : 0;

                // Step 3: Lower basket slowly onto destination pad (1.2 b/s) and pay out slack so it auto-settles!
                atlas.DriveRope(hoist.Id, new RopeDrive { Holds = 60, HoldsPerBlock = 25, OutAtMost = 1.2 });
                for (int i = 0; i < 200 && atlas.GetBody(basket?.Id ?? Guid.Empty) != null; i++)
                {
                    Run(0.1);
                    if (basket != null && basket.OnGround)
                        atlas.SetRopeLength(hoist.Id, Math.Min(hoist.Full, hoist.Length + 1.5), hoist.Full);
                    if (i % 20 == 0) yield return .02;
                }
                bool settledAtDest = basket != null && atlas.GetBody(basket.Id) == null;
                int destIngots = 0; BlockPos destChestPos = null; int destRings = 0;
                for (int x = 304; x <= 318; x++)
                    for (int z = -7; z <= 7; z++)
                        for (int y = 2; y <= 9; y++)
                        {
                            var p = At(x, z).UpCopy(y);
                            if (ba.GetBlock(p) is BlockRing) destRings++;
                            if (ba.GetBlockEntity(p) is BlockEntityContainer bc)
                            {
                                destChestPos = p;
                                destIngots += Count(bc.Inventory, "game:ingot-copper");
                            }
                        }
                double sheepDist = (sheep != null && destChestPos != null) ? sheep.Pos.XYZ.DistanceTo(destChestPos.ToVec3d().Add(0.5, 0.5, 0.5)) : 999;
                bool sheepSafe = sheep != null && sheep.Alive && sheepDist < 3.5;

                Check("20-block basket with chest & live sheep on 4 hook ropes lifts, travels 200 b, lowers, auto-settles with NBT & sheep intact",
                    liftedOk && sheepAloft && traveledX >= 195.0 && settledAtDest && destRings == 4 && destIngots == 5 && sheepSafe,
                    $"lifted={liftedOk} ({basket?.BlockCount}blk, +{liftedY:0.0}b), sheepAloft={sheepAloft}, dx={traveledX:0.0}b, settled={settledAtDest}, rings={destRings}/4, ingots={destIngots}/5, sheepAlive={sheep?.Alive} dist={sheepDist:0.00}b");

                if (sheep != null) sheep.Die(EnumDespawnReason.Removed);
                MakePadAt(106, 116, -5, 5);
                MakePadAt(304, 318, -7, 7);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 5. 4 t rope under 6 t breaks; two equal hold; two unequal break short one first
            {
                var beam = Stone(40, 38, 0);
                var hook = Mid(beam, -0.02);
                var sixTon = new[] { (0, 0, 0, "rock-granite"), (1, 0, 0, "rock-granite"), (0, 1, 0, "planks-aged-ud"), (1, 1, 0, "planks-aged-ud") }; // symmetric 6.4 t
                var flax = Coil("flax"); // 4 t

                // 5a. Single 4 t flax rope under 6.4 t -> breaks!
                var b1 = Load(hook.AddCopy(0, -7.0, 0), sixTon);
                var r1 = Hang(b1, hook, beam, new Vec3d(1.0, 8.0, 0.5), flax, (new Vec3d(1.0, 2.0, 0.5), 6.0))[0];
                Run(4.0);
                bool singleBroke = r1.B.Tie == RopeTie.Loose || !atlas.Ropes.Contains(r1);
                Clear(); yield return .05;

                // 5b. Two equal 4 t flax ropes under symmetric 6.4 t (pre-tensioned at static stretch so zero 2x elastic drop-bounce) -> both hold!
                var b2 = Load(hook.AddCopy(0, -7.0, 0), sixTon);
                double eqLen = Math.Sqrt(0.8 * 0.8 + 6.0 * 6.0);
                // Static flax elongation at 3.2 t / 4.0 t = 0.80 * 0.08 * 6.05 ≈ 0.38 b; start near equilibrium so load is taken up smoothly (no snap-drop jerk).
                var twoEq = Hang(b2, hook, beam, new Vec3d(1.0, 8.38, 0.5), flax, (new Vec3d(0.2, 2.0, 0.5), eqLen), (new Vec3d(1.8, 2.0, 0.5), eqLen));
                Run(10.0);
                bool twoHeld = twoEq.All(r => atlas.Ropes.Contains(r) && r.A.Tie == RopeTie.World && r.B.Tie == RopeTie.Body) && Math.Abs(b2.Position.Y - (hook.Y - 7.4)) < 2.5;
                Clear(); yield return .05;

                // 5c. Two unequal 4 t flax ropes (short = eqLen, long = eqLen + 0.9) -> short rope breaks FIRST!
                var b3 = Load(hook.AddCopy(0, -7.0, 0), sixTon);
                var twoUneq = Hang(b3, hook, beam, new Vec3d(1.0, 8.38, 0.5), flax, (new Vec3d(0.5, 2.0, 0.5), eqLen), (new Vec3d(1.5, 2.0, 0.5), eqLen + 0.9));
                Guid shortId = twoUneq[0].Id, longId = twoUneq[1].Id;
                Guid firstBroken = Guid.Empty;
                void OnBreak(IRope a, IRope _) { if (firstBroken == Guid.Empty) firstBroken = a.Id; }
                atlas.RopeBroke += OnBreak;
                try
                {
                    for (int i = 0; i < 120 && firstBroken == Guid.Empty; i++) Run(0.05);
                }
                finally { atlas.RopeBroke -= OnBreak; }
                Check("a 4 t rope breaks under 6 t, two equal hold, and two unequal break the short one first",
                    singleBroke && twoHeld && firstBroken == shortId,
                    $"singleBroke={singleBroke}, twoEqualHeld={twoHeld}, firstBroken={(firstBroken == shortId ? "SHORT" : firstBroken == longId ? "LONG" : "NONE")}");
                ba.SetBlock(0, beam);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 6. Cutting basket ropes one after another tips toward missing side
            {
                var beam = Stone(40, 38, 0);
                var hook = Mid(beam, -0.02);
                // Loaded basket with a granite stone in the NW corner so cutting NW puts CoM outside the remaining NE-SE-SW triangle!
                var basketCells = Raft(3, 3, (x, z) => "planks-aged-ud").Concat(new[] { (0, 1, 0, "rock-granite") }).ToArray();
                var basket = Load(hook.AddCopy(0, -8.0, 0), basketCells);
                var bCom = basket.LocalCenterOfMass.Clone();
                var bCorners = new[] { new Vec3d(0, 1, 0), new Vec3d(3, 1, 0), new Vec3d(3, 1, 3), new Vec3d(0, 1, 3) };
                // Hang initially level using guide lengths measured to CoM.
                var legs = Hang(basket, hook, beam, new Vec3d(bCom.X, 7.0, bCom.Z), Coil("steel"),
                    bCorners.Select(c => (c, Math.Sqrt((c.X - bCom.X) * (c.X - bCom.X) + (c.Z - bCom.Z) * (c.Z - bCom.Z) + 36.0))).ToArray());
                Run(14);
                double tilt0 = Tilt(basket);

                // Cut 1: NW rope -> NW corner drops sharply below opposite SE corner!
                atlas.PartRope(legs[0].Id, legs[0].Length * 0.5);
                Run(14);
                double tilt1 = Tilt(basket);
                double nwDrop = basket.LocalToWorld(new Vec3d(3, 1, 3)).Y - basket.LocalToWorld(new Vec3d(0, 1, 0)).Y;

                // Cut 2: SW rope (entire west edge missing) -> west side drops sharply below east side!
                atlas.PartRope(legs[3].Id, legs[3].Length * 0.5);
                Run(14);
                double tilt2 = Tilt(basket);
                double westDrop = basket.LocalToWorld(new Vec3d(3, 1, 1.5)).Y - basket.LocalToWorld(new Vec3d(0, 1, 1.5)).Y;

                // Cut 3: NE rope (only SE corner left) -> hangs sharply corner-down!
                atlas.PartRope(legs[1].Id, legs[1].Length * 0.5);
                Run(14);
                double tilt3 = Tilt(basket);
                double seHighest = basket.LocalToWorld(new Vec3d(3, 1, 3)).Y - basket.LocalToWorld(new Vec3d(0, 1, 0)).Y;

                Check("cutting basket ropes one after another tips the basket progressively toward the missing rope(s)",
                    tilt0 < 2.0 && tilt1 > 6.0 && nwDrop > 0.35 && tilt2 > 25.0 && westDrop > 1.2 && tilt3 > 35.0 && seHighest > 1.8,
                    $"tilt0={tilt0:0.0}deg -> cutNW={tilt1:0.0}deg (nwDrop={nwDrop:0.00}b) -> cutSW={tilt2:0.0}deg (westDrop={westDrop:0.00}b) -> cutNE={tilt3:0.0}deg (seAboveNW={seHighest:0.00}b)");
                ba.SetBlock(0, beam);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 7. Hook ergonomics (FitHook, 4-rope limit, 1-click UnclipHook, hook recovery, claim & Rests())
            {
                var beam = Stone(40, 14, 0);
                var beamAt = Mid(beam, -0.02);
                who.Body.Pos.SetPos(beam.X + 0.5, beam.Y - 3.5, beam.Z + 1.5);
                var parent = atlas.AddRope(Coil("flax"), RopeEnd.Loose(), RopeEnd.ToWorld(beamAt, beam), 3.0, 10.0, new[] { beamAt.AddCopy(0, -3.0, 0), beamAt });
                parent.Note = WinchEntity.Mark;

                // 7a. FitHook consumes 1 hook-down and adds "hookA" token while preserving "winch".
                who.Slot.Itemstack = new ItemStack(sapi.World.GetBlock(HookId("down")), 2);
                SendDeed(who.Player, new RopeDeed { Rope = parent.Id.ToString("N"), What = RopeAct.FitHook, EndB = false });
                bool fitOk = HookOps.HasHook(parent, false) && RopeSystem.OnWinch(parent) && who.Slot.Itemstack?.StackSize == 1;

                // 7b. ClipToHook accepts up to 4 sling ropes and rejects a 5th.
                int clipped = 0;
                for (int i = 0; i < 5; i++)
                {
                    var post = Stone(38 + i, 8, 0);
                    var sling = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(post, 0.5), post), RopeEnd.InHand(who.Body.EntityId), 4.0, 10.0);
                    who.Slot.Itemstack = CoilItem("flax").Roll(10);
                    who.Slot.Itemstack.Attributes.SetString(ItemCoil.Tied, sling.Id.ToString("N"));
                    SendDeed(who.Player, new RopeDeed { Rope = sling.Id.ToString("N"), What = RopeAct.ClipToHook, TargetRope = parent.Id.ToString("N"), TargetEndB = false });
                    if (sling.B.Tie == RopeTie.Hook && sling.B.HookRopeId == parent.Id) clipped++;
                }
                bool capOk = clipped == 4 && HookOps.CountHookedToRope(atlas, parent.Id, false) == 4;

                // 7c. One-click empty-hand UnclipHook releases all 4 slings immediately.
                who.Slot.Itemstack = null;
                SendDeed(who.Player, new RopeDeed { Rope = parent.Id.ToString("N"), What = RopeAct.UnclipHook, EndB = false });
                bool unclipOk = HookOps.CountHookedToRope(atlas, parent.Id, false) == 0;

                // 7d. Ctrl+CoilUp on loose hooked winch end removes hook and returns ropewerks:hook-down item.
                who.Slot.Itemstack = null;
                SendDeed(who.Player, new RopeDeed { Rope = parent.Id.ToString("N"), What = RopeAct.CoilUp, EndB = false });
                bool recoveredHook = !HookOps.HasHook(parent, false) && who.Slot.Itemstack?.Block is BlockHook;

                // 7e. Claim guard on BlockHook placement & Kin & Craft Rests() check.
                var claim = new LandClaim
                {
                    OwnedByEntityId = 0,
                    OwnedByPlayerUid = "other-owner-uid",
                    LastKnownOwnerName = "Other",
                    Areas = new List<Cuboidi> { new(At(38, -2).X, h.Surface + 10, At(38, -2).Z, At(42, 2).X, h.Surface + 16, At(42, 2).Z) },
                    PermittedPlayerUids = new Dictionary<string, EnumBlockAccessFlags> { [who.Player.PlayerUID] = EnumBlockAccessFlags.Use }
                };
                sapi.World.Claims.Add(claim);
                bool claimBlocked;
                try
                {
                    var hookBlk = (BlockHook)sapi.World.GetBlock(HookId("down"));
                    string fail = "";
                    claimBlocked = !hookBlk.TryPlaceBlock(sapi.World, who.Player, new ItemStack(hookBlk), new BlockSelection { Position = beam.DownCopy(), Face = BlockFacing.DOWN }, ref fail);
                }
                finally { sapi.World.Claims.Remove(claim); }

                var hb = sapi.World.GetBlock(HookId("down"));
                bool activeHelp = hb.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length > 0;
                sapi.ObjectCache["villagers.off"] = new[] { "ropewerks" };
                bool restedHelp;
                try { restedHelp = hb.GetPlacedBlockInteractionHelp(sapi.World, null, who.Player).Length == 0; }
                finally { sapi.ObjectCache.Remove("villagers.off"); }

                Check("lifting hook fits on rope, enforces 4-rope cap, unclips with 1 click, recovers item, blocks claimed placement, and honors Rests()",
                    fitOk && capOk && unclipOk && recoveredHook && claimBlocked && activeHelp && restedHelp,
                    $"fit={fitOk}, cap={clipped}/4 ({capOk}), unclip={unclipOk}, recover={recoveredHook}, claimBlocked={claimBlocked}, rests={activeHelp}/{restedHelp}");

                for (int i = 0; i < 5; i++) ba.SetBlock(0, At(38 + i, 0).UpCopy(8));
                ba.SetBlock(0, beam);
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 8. Slack hook ground collision, non-slung zero BluffSway, & Gather.Of direct-tagline no-double-count
            {
                // 8a (CRITICAL #1): Slack hoist hook rests on top of solid ground instead of falling underground.
                var floorY = h.Surface + 10;
                for (int x = 38; x <= 42; x++)
                    for (int z = -2; z <= 2; z++)
                        ba.SetBlock(GraniteId, new BlockPos(h.O.X + x, floorY, h.O.Z + z, 0));
                var beam = Stone(40, 18, 0);
                var beamAt = Mid(beam, -0.02);
                var weightPos = new Vec3d(h.O.X + 40.5, floorY + 1.05, h.O.Z + 0.5);
                var load8 = Load(weightPos, (0, 0, 0, "rock-granite"));
                // Generous 10 b hoist from Y=floorY+8 down to floorY+1 -> hook drops onto solid floor at floorY+1.
                var hoist8 = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToWorld(beamAt, beam), 10.0, 10.0,
                    new[] { new Vec3d(h.O.X + 40.5, floorY + 2.5, h.O.Z + 0.5), beamAt });
                hoist8.Note = "hookA";
                atlas.AddRope(Coil("steel"), RopeEnd.ToBody(load8.Id, new Vec3d(0.5, 1.0, 0.5), new BlockPos(0, 0, 0, 0)),
                    RopeEnd.ToHook(hoist8.Id, false), 3.0, 3.0,
                    new[] { load8.LocalToWorld(new Vec3d(0.5, 1.0, 0.5)), new Vec3d(h.O.X + 40.5, floorY + 2.5, h.O.Z + 0.5) });
                Run(5);
                double hookY = hoist8.PointAt(0).Y;
                bool hookAboveFloor = hookY >= floorY + 0.85;
                for (int x = 38; x <= 42; x++)
                    for (int z = -2; z <= 2; z++)
                        ba.SetBlock(0, new BlockPos(h.O.X + x, floorY, h.O.Z + z, 0));
                ba.SetBlock(0, beam);
                Clear();

                // 8b (CRITICAL #2): Identical 3x3x3 linen box with ZERO ropes in 12 b/s wind receives zero lateral BluffSway/yaw.
                var box8 = (from x in Enumerable.Range(0, 3) from y in Enumerable.Range(0, 3) from z in Enumerable.Range(0, 3)
                            where x is 0 or 2 || y is 0 or 2 || z is 0 or 2
                            select (x, y, z, "linen-normal-down")).ToArray();
                var freeBox = Load(At(40, 0).ToVec3d().Add(0, 60, 0), box8);
                Blow(_ => new Vec3d(12.0, 0, 0));
                double maxLatV = 0, maxYawW = 0;
                for (int i = 0; i < 60; i++)
                {
                    freeBox.LinearVelocity = new Vec3d(0, 0, freeBox.LinearVelocity.Z);
                    Run(0.05);
                    maxLatV = Math.Max(maxLatV, Math.Abs(freeBox.LinearVelocity.Z));
                    maxYawW = Math.Max(maxYawW, Math.Abs(freeBox.AngularVelocity.Y));
                }
                bool freeNoSway = maxLatV < 0.05 && maxYawW < 0.01;
                Blow(_ => new Vec3d());
                Clear();

                // 8c (MODERATE #5): Hook-slung cargo with an extra direct hull tagline is NOT double-counted by Gather.Of.
                var ship8 = Flyer(45, h.Surface, 0, grow: 1.35);
                var b8 = ship8.Body;
                var under8 = Gather.Of(atlas, ship8).Hook()?.Cell ?? new BlockPos(0, 0, 0, 0);
                var hookCell8 = under8.DownCopy();
                b8.SetBlock(hookCell8.X, hookCell8.Y, hookCell8.Z, "ropewerks:hook-down");
                var hookLocal8 = new Vec3d(hookCell8.X + 0.5, hookCell8.Y + 0.34, hookCell8.Z + 0.5);
                Up(ship8, 45); Up(ship8, 45);
                var hw8 = b8.LocalToWorld(hookLocal8);
                var cargo8 = Load(hw8.AddCopy(0, -6.0, 0), (0, 0, 0, "rock-granite"), (1, 0, 0, "rock-granite"));
                Place(cargo8, cargo8.Position + (hw8.AddCopy(0, -5.0, 0) - cargo8.LocalToWorld(new Vec3d(1.0, 1.0, 0.5))));
                var h8 = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToBody(b8.Id, hookLocal8, hookCell8), 2.5, 2.5, new[] { hw8.AddCopy(0, -2.5, 0), hw8 });
                h8.Note = "hookA";
                atlas.AddRope(Coil("steel"), RopeEnd.ToBody(cargo8.Id, new Vec3d(1.0, 1.0, 0.5), new BlockPos(0, 0, 0, 0)), RopeEnd.ToHook(h8.Id, false), 2.5, 2.5, new[] { cargo8.LocalToWorld(new Vec3d(1.0, 1.0, 0.5)), hw8.AddCopy(0, -2.5, 0) });
                // Direct hull tagline tied from the ship hull to the same hook-slung cargo!
                var tagCell8 = hookCell8.AddCopy(1, 0, 0);
                b8.SetBlock(tagCell8.X, tagCell8.Y, tagCell8.Z, "ropewerks:ring-down");
                var tagLocal8 = new Vec3d(tagCell8.X + 0.5, tagCell8.Y + 0.3, tagCell8.Z + 0.5);
                var tw8 = b8.LocalToWorld(tagLocal8);
                atlas.AddRope(Coil("flax"), RopeEnd.ToBody(b8.Id, tagLocal8, tagCell8), RopeEnd.ToBody(cargo8.Id, new Vec3d(0.5, 1.0, 0.5), new BlockPos(0, 0, 0, 0)), 5.2, 5.2, new[] { tw8, cargo8.LocalToWorld(new Vec3d(0.5, 1.0, 0.5)) });
                double tot8 = ship8.Mass + cargo8.Mass + 80.0;
                double vol8 = ship8.Bags.Sum(g => g.Volume);
                for (int k = 0; k < 25; k++)
                    foreach (var g in ship8.Bags)
                        g.AddHeat((tot8 * g.Volume / vol8 - g.LiftKg) / Math.Max(.1, g.LiftPerDegreeKg) * g.JoulesPerDegree);
                Run(6, () => Keep(ship8));
                double balTag = Gather.Of(atlas, ship8).Load;
                bool noDoubleCount = balTag >= cargo8.Mass - 50 && balTag <= cargo8.Mass + 350;

                Check("slack hook rests on solid floor, unslung craft gets zero BluffSway, and Gather.Of does not double-count hull taglines",
                    hookAboveFloor && freeNoSway && noDoubleCount,
                    $"hookY={hookY:0.00} (floorTop={floorY + 1}), freeLatV={maxLatV:0.000} yawW={maxYawW:0.000}, taglineBoard={balTag:0}kg (cargo={cargo8.Mass:0}kg)");

                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 9. Player-in-basket Settle relocation + 64-vs-65 payload block boundary
            {
                int floorY = h.Surface + 10;
                for (int x = 36; x <= 48; x++)
                    for (int z = -6; z <= 6; z++)
                        ba.SetBlock(GraniteId, new BlockPos(h.O.X + x, floorY, h.O.Z + z, 0));

                // 9a (CRITICAL #3): Player tracked in AtlasPhysicsModSystem.players inside a yawed/offset basket is relocated cleanly on Settle.
                var b9 = atlas.CreateBody("basket-player", new Vec3d(h.O.X + 41.35, floorY + 1.55, h.O.Z + 0.35));
                for (int x = 0; x < 3; x++)
                    for (int z = 0; z < 3; z++)
                        b9.SetBlock(x, 0, z, "game:plankslab-pine-down-free");
                b9.SetPose(b9.Position, new AtlasQuatD(0, Math.Sin(Math.PI * 0.25), 0, Math.Cos(Math.PI * 0.25)));
                var localStand = new Vec3d(2.2, 0.6, 0.8);
                var worldStand = b9.LocalToWorld(localStand);
                who.Body.Pos.SetPos(worldStand.X, worldStand.Y, worldStand.Z);
                who.Body.ServerPos.SetPos(worldStand.X, worldStand.Y, worldStand.Z);
                // Register mock player in LoadedEntities (as real connected players are) and in server `players` dictionary via OnAboard.
                sapi.World.LoadedEntities[who.Body.EntityId] = who.Body;
                bool settled9;
                try
                {
                    var onAboard = atlas.GetType().GetMethod("OnAboard", BindingFlags.Instance | BindingFlags.NonPublic);
                    var pktType = atlas.GetType().Assembly.GetType("AtlasCore.Net.AtlasAboardPacket");
                    var pkt = Activator.CreateInstance(pktType);
                    pktType.GetField("BodyId").SetValue(pkt, b9.Id.ToString("N"));
                    pktType.GetField("X").SetValue(pkt, (float)localStand.X);
                    pktType.GetField("Y").SetValue(pkt, (float)localStand.Y);
                    pktType.GetField("Z").SetValue(pkt, (float)localStand.Z);
                    onAboard.Invoke(atlas, new object[] { who.Player, pkt });
                    settled9 = atlas.Settle(b9.Id);
                }
                finally { sapi.World.LoadedEntities.TryRemove(who.Body.EntityId, out _); }
                // Verify player landed cleanly on top of the settled slab deck (inside settled bounds, not stale).
                int px = (int)Math.Floor(who.Body.Pos.X), pz = (int)Math.Floor(who.Body.Pos.Z);
                bool playerOnSlab = ba.GetBlock(new BlockPos(px, floorY + 1, pz, 0)).Id == SlabId;
                bool playerMoved = who.Body.Pos.XYZ.DistanceTo(worldStand) > 0.05 && who.Body.Pos.Y >= floorY + 1.4 && who.Body.Pos.Y <= floorY + 2.5;
                bool playersCleared = atlas.WhereAboard(who.Body.EntityId, b9.Id) == null;
                for (int x = 36; x <= 48; x++)
                    for (int z = -6; z <= 6; z++)
                        for (int y = floorY + 1; y <= floorY + 4; y++)
                            ba.SetBlock(0, new BlockPos(h.O.X + x, y, h.O.Z + z, 0));

                // 9b (MODERATE #6c): 64 payload blocks + 4 rings lifts cleanly; 65 payload blocks + 4 rings refuses cast-off.
                bool lifted64 = false, lifted65 = false;
                int blk64 = 0, blk65 = 0;
                foreach (int payloadCount in new[] { 64, 65 })
                {
                    Clear();
                    for (int x = 38; x <= 46; x++)
                        for (int z = -4; z <= 4; z++)
                            for (int y = floorY + 1; y <= floorY + 3; y++)
                                ba.SetBlock(0, new BlockPos(h.O.X + x, y, h.O.Z + z, 0));
                    int placed = 0;
                    for (int x = 0; x < 8 && placed < payloadCount; x++)
                        for (int z = 0; z < 8 && placed < payloadCount; z++)
                        {
                            ba.SetBlock(SlabId, new BlockPos(h.O.X + 38 + x, floorY + 1, h.O.Z - 4 + z, 0));
                            placed++;
                        }
                    if (payloadCount > 64)
                        ba.SetBlock(SlabId, new BlockPos(h.O.X + 41, floorY + 2, h.O.Z, 0));
                    var rPos = new[] {
                        new BlockPos(h.O.X + 38, floorY + 2, h.O.Z - 4, 0),
                        new BlockPos(h.O.X + 45, floorY + 2, h.O.Z - 4, 0),
                        new BlockPos(h.O.X + 45, floorY + 2, h.O.Z + 3, 0),
                        new BlockPos(h.O.X + 38, floorY + 2, h.O.Z + 3, 0),
                    };
                    foreach (var rp in rPos) ba.SetBlock(RingId("up"), rp);
                    yield return .2;
                    var beam9 = Stone(41, 24, 0);
                    var bKnot = Mid(beam9, -0.02);
                    foreach (var rp in rPos)
                    {
                        var rAt = new Vec3d(rp.X + 0.5, rp.Y + 0.14, rp.Z + 0.5);
                        double dist = rAt.DistanceTo(bKnot);
                        var line = atlas.AddRope(Coil("steel"), RopeEnd.ToWorld(rAt, rp), RopeEnd.ToWorld(bKnot, beam9), dist, dist, new[] { rAt, bKnot });
                        atlas.DriveRope(line.Id, new RopeDrive { Holds = 60, OutAtMost = 0, Pulls = 150000, InAtMost = 2.0, Power = 300000 });
                    }
                    ISubGridBody body9 = null;
                    for (int step = 0; step < 30 && body9 == null; step++)
                    {
                        Run(0.1); yield return .05;
                        body9 = atlas.GetAllBodies().FirstOrDefault();
                    }
                    if (payloadCount == 64) { lifted64 = body9 != null; blk64 = body9?.BlockCount ?? 0; }
                    else { lifted65 = body9 != null; blk65 = body9?.BlockCount ?? 0; }
                    ba.SetBlock(0, beam9);
                    Clear();
                    for (int x = 38; x <= 46; x++)
                        for (int z = -4; z <= 4; z++)
                            for (int y = floorY + 1; y <= floorY + 3; y++)
                                ba.SetBlock(0, new BlockPos(h.O.X + x, y, h.O.Z + z, 0));
                }

                Check("player riding in a settling basket is relocated cleanly, and basket lifts 64 payload blocks while refusing 65",
                    settled9 && playerOnSlab && playerMoved && playersCleared && lifted64 && blk64 == 68 && !lifted65 && blk65 == 0,
                    $"settled={settled9} onSlab={playerOnSlab} moved={playerMoved} cleared={playersCleared}, lift64={lifted64}({blk64}blk), lift65={lifted65}({blk65}blk)");

                for (int x = 36; x <= 48; x++)
                    for (int z = -6; z <= 6; z++)
                        ba.SetBlock(0, new BlockPos(h.O.X + x, floorY, h.O.Z + z, 0));
                Clear(); yield return .05;
            }

            // ------------------------------------------------------------ 10. UnclipHook claim guard, 2-rope cycle refusal, & clip/unclip from rope ladder
            {
                var beam10 = Stone(40, 14, 0);
                var beamAt10 = Mid(beam10, -0.02);
                var post10 = Stone(39, 8, 0);
                var post10b = Stone(41, 8, 0);
                who.Body.Pos.SetPos(beam10.X + 0.5, beam10.Y - 3.5, beam10.Z + 1.5);

                var parent10 = atlas.AddRope(Coil("flax"), RopeEnd.Loose(), RopeEnd.ToWorld(beamAt10, beam10), 3.0, 10.0, new[] { beamAt10.AddCopy(0, -3.0, 0), beamAt10 });
                parent10.Note = HookOps.HookAToken;
                var child10 = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(post10, 0.5), post10), RopeEnd.ToHook(parent10.Id, false), 4.0, 10.0);

                // 10a (MODERATE #4a): Claim on child's far anchor blocks UnclipHook on BOTH child and parent hoist hook.
                var childClaim = new LandClaim
                {
                    OwnedByEntityId = 0,
                    OwnedByPlayerUid = "other-owner-uid",
                    LastKnownOwnerName = "Other",
                    Areas = new List<Cuboidi> { new(post10.X - 1, post10.Y - 1, post10.Z - 1, post10.X + 1, post10.Y + 1, post10.Z + 1) },
                    PermittedPlayerUids = new Dictionary<string, EnumBlockAccessFlags>()
                };
                sapi.World.Claims.Add(childClaim);
                bool childUnclipBlocked, parentUnclipBlocked;
                try
                {
                    who.Slot.Itemstack = null;
                    SendDeed(who.Player, new RopeDeed { Rope = child10.Id.ToString("N"), What = RopeAct.UnclipHook, EndB = true });
                    childUnclipBlocked = child10.B.Tie == RopeTie.Hook;
                    SendDeed(who.Player, new RopeDeed { Rope = parent10.Id.ToString("N"), What = RopeAct.UnclipHook, EndB = false });
                    parentUnclipBlocked = child10.B.Tie == RopeTie.Hook;
                }
                finally { sapi.World.Claims.Remove(childClaim); }

                // 10b (MODERATE #4b): 2-rope hook cycle rejected (cannot clip a rope that already has children hooked to it onto another hook).
                var parent10b = atlas.AddRope(Coil("flax"), RopeEnd.Loose(), RopeEnd.ToWorld(Mid(post10b, 0.5), post10b), 3.0, 10.0);
                parent10b.Note = HookOps.HookAToken;
                atlas.TieRope(parent10.Id, true, RopeEnd.InHand(who.Body.EntityId));
                who.Slot.Itemstack = CoilItem("flax").Roll(10);
                who.Slot.Itemstack.Attributes.SetString(ItemCoil.Tied, parent10.Id.ToString("N"));
                SendDeed(who.Player, new RopeDeed { Rope = parent10.Id.ToString("N"), What = RopeAct.ClipToHook, TargetRope = parent10b.Id.ToString("N"), TargetEndB = false });
                bool cycleRejected = parent10.B.Tie != RopeTie.Hook;
                atlas.TieRope(parent10.Id, true, RopeEnd.ToWorld(beamAt10, beam10));

                // 10c (MODERATE #6c / AC #7): ClipToHook & 1-click UnclipHook succeed while player is climbing a rope ladder!
                var ladderRope = atlas.AddRope(CoilItem("flax").SpecOf(CoilItem("flax").Roll(10)), RopeEnd.ToWorld(beamAt10.AddCopy(1, 0, 0), beam10), RopeEnd.Loose(), 8.0, 8.0);
                var ropeHandsType = atlas.GetType().Assembly.GetType("AtlasCore.Runtime.RopeHands");
                var serverDict = (System.Collections.IDictionary)ropeHandsType.GetField("Server", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                serverDict[who.Body.EntityId] = serverDict.GetType().GetGenericArguments()[1] == typeof(Guid) ? ladderRope.Id : (object)(byte)1;          // from Atlas Core 0.3.0-rc.13 on it names the rope
                bool ladderClip, ladderUnclip;
                try
                {
                    bool onRopeNow = atlas.IsOnRope(who.Body.EntityId);
                    var ladSling = atlas.AddRope(Coil("flax"), RopeEnd.ToWorld(Mid(post10b, 0.5), post10b), RopeEnd.InHand(who.Body.EntityId), 4.0, 10.0);
                    who.Slot.Itemstack = CoilItem("flax").Roll(10);
                    who.Slot.Itemstack.Attributes.SetString(ItemCoil.Tied, ladSling.Id.ToString("N"));
                    SendDeed(who.Player, new RopeDeed { Rope = ladSling.Id.ToString("N"), What = RopeAct.ClipToHook, TargetRope = parent10.Id.ToString("N"), TargetEndB = false });
                    ladderClip = onRopeNow && ladSling.B.Tie == RopeTie.Hook && ladSling.B.HookRopeId == parent10.Id;
                    who.Slot.Itemstack = null;
                    SendDeed(who.Player, new RopeDeed { Rope = ladSling.Id.ToString("N"), What = RopeAct.UnclipHook, EndB = true });
                    ladderUnclip = ladSling.B.Tie == RopeTie.Loose;
                }
                finally { serverDict.Remove(who.Body.EntityId); }

                Check("UnclipHook honors child claims, ClipToHook rejects 2-rope cycles, and clipping/unclipping works from a rope ladder",
                    childUnclipBlocked && parentUnclipBlocked && cycleRejected && ladderClip && ladderUnclip,
                    $"childClaimBlocked={childUnclipBlocked}/{parentUnclipBlocked}, cycleRejected={cycleRejected}, fromLadder=(clip={ladderClip}, unclip={ladderUnclip})");

                ba.SetBlock(0, post10); ba.SetBlock(0, post10b); ba.SetBlock(0, beam10);
                Clear(); yield return .05;
            }
        }

        // ------------------------------------------------------------ Save/Reload restart persistence for RopeTie.Hook + 4-leg slung basket (lftr / lftrb)
        IEnumerable<double> BeforeLiftingRestart()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            var beam = Stone(40, 26, 0);
            var beamAt = Mid(beam, -0.02);
            var basket = Load(At(40, 0).ToVec3d().Add(0, 14, 0), Raft(3, 3, (x, z) => "plankslab-pine-down-free"));
            basket.SetBlock(1, 1, 1, "game:chest-east");
            yield return .3;
            int ingotsBefore = 0;
            if (atlas.LivePos(basket.Id, 1, 1, 1) is { } lp && ba.GetBlockEntity(lp) is BlockEntityGenericTypedContainer be)
            {
                be.Inventory[0].Itemstack = Stack("game:ingot-copper", 4);
                be.Inventory[0].MarkDirty();
                be.MarkDirty(true);
                ingotsBefore = Count(be.Inventory, "game:ingot-copper");
            }
            var hookPt = beamAt.AddCopy(0, -4.0, 0);
            Place(basket, basket.Position + (hookPt - basket.LocalToWorld(new Vec3d(1.5, 5.0, 1.5))));
            var hoist = atlas.AddRope(Coil("steel"), RopeEnd.Loose(), RopeEnd.ToWorld(beamAt, beam), 4.0, 12.0, new[] { hookPt, beamAt });
            hoist.Note = HookOps.HookAToken;
            var corners = new[] { new Vec3d(0.5, 1, 0.5), new Vec3d(2.5, 1, 0.5), new Vec3d(2.5, 1, 2.5), new Vec3d(0.5, 1, 2.5) };
            var cells = new[] { new BlockPos(0, 0, 0, 0), new BlockPos(2, 0, 0, 0), new BlockPos(2, 0, 2, 0), new BlockPos(0, 0, 2, 0) };
            for (int i = 0; i < 4; i++)
            {
                var cW = basket.LocalToWorld(corners[i]);
                double l = cW.DistanceTo(hookPt);
                atlas.AddRope(Coil("steel"), RopeEnd.ToBody(basket.Id, corners[i], cells[i]), RopeEnd.ToHook(hoist.Id, false), l, l, new[] { cW, hookPt });
            }
            Run(6);
            int hookCount = HookOps.CountHookedToRope(atlas, hoist.Id, false);
            sapi.WorldManager.SaveGame.StoreData("lft.restart.y", BitConverter.GetBytes(basket.Position.Y));
            Check("before restart: 4-leg hooked basket with chest hangs mid-air on RopeTie.Hook hoist",
                atlas.GetAllBodies().Count == 1 && hookCount == 4 && HookOps.HasHook(hoist, false) && basket.Position.Y > h.Surface + 8 && ingotsBefore == 4,
                $"bodies={atlas.GetAllBodies().Count}, y={basket.Position.Y:0.00}, hookedLegs={hookCount}, note={hoist.Note}, ingots={ingotsBefore}/4");
            yield return .2;
        }

        IEnumerable<double> AfterLiftingRestart()
        {
            Blow(_ => new Vec3d()); yield return 3.0;
            var ba = sapi.World.BlockAccessor;
            double wasY = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("lft.restart.y"), 0);
            var basket = atlas.GetAllBodies().FirstOrDefault();
            var hoist = atlas.Ropes.FirstOrDefault(r => HookOps.HasHook(r, false));
            int hookCount = hoist == null ? 0 : HookOps.CountHookedToRope(atlas, hoist.Id, false);
            int ingots = 0;
            if (basket != null && atlas.LivePos(basket.Id, 1, 1, 1) is { } lp && ba.GetBlockEntity(lp) is BlockEntityGenericTypedContainer be)
                ingots = Count(be.Inventory, "game:ingot-copper");
            Run(3);
            double nowY = basket?.Position.Y ?? 0;
            Check("after restart: 4-leg hooked basket and chest survive save/reload intact at the same height",
                atlas.GetAllBodies().Count == 1 && hoist != null && hookCount == 4 && Math.Abs(nowY - wasY) < 0.8 && ingots == 4,
                $"bodies={atlas.GetAllBodies().Count}, y={nowY:0.00} (was {wasY:0.00}), hookedLegs={hookCount}, ingots={ingots}/4");
            ba.SetBlock(0, At(40, 0).UpCopy(26));
            Clear(); yield return .1;
        }
    }
}
