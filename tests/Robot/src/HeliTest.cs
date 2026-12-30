using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>Fits 2 wide Huey/Bell-style carved blades (chord 0.875 b, radius 6.5 b, solidity 0.086) onto a swashplate rotor hub.</summary>
        HubEntity FitMainRotor(ISubGridBody b, int x, int y, int z, double hand, double bow = 1)
        {
            var on = atlas.LivePos(b.Id, x, y, z);
            for (int k = 0; k < 4; k += 2) Board(on, BlockFacing.UP, k, 6, 14, 1, 3, Math.Sign(hand == 0 ? 1 : hand), 2, bow);
            var hub = sapi.World.BlockAccessor.GetBlockEntity(on) as HubEntity;
            hub?.Fit(null);
            return hub;
        }

        /// <summary>Fits 4 compact carved tail blades (radius 1.5 b, full ground clearance from y=1 tail boom) onto a horizontal variable-pitch tail hub.</summary>
        HubEntity FitTailRotor(ISubGridBody b, int x, int y, int z, BlockFacing side, double hand)
        {
            var on = atlas.LivePos(b.Id, x, y, z);
            for (int k = 0; k < 4; k++) Board(on, side, k, 1, 8, 1, 2, Math.Sign(hand == 0 ? 1 : hand), 1, 0);
            var hub = sapi.World.BlockAccessor.GetBlockEntity(on) as HubEntity;
            hub?.Fit(null);
            return hub;
        }

        void LaunchAirborne(Ship s) { s.Climb = 1; Run(0.15); s.Climb = 0; }

        /// <summary>Builds a true single-main-rotor + tail-rotor scout helicopter driven from ONE engine via clutch + driveshaft + tailbox.</summary>
        Ship BuildSingleRotorHeli(Vec3d pos, bool withSling = false)
        {
            var b = atlas.CreateBody("heli-single", pos);
            for (int x = -1; x <= 2; x++)
                for (int z = -1; z <= 1; z++)
                    b.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
            foreach (int x in new[] { -1, 2 })
                foreach (int z in new[] { -1, 1 })
                    b.SetBlock(x, -1, z, "horizonshulls:skid-we");
            if (withSling) b.SetBlock(0, -1, 0, "horizonshulls:slinghook");

            b.SetBlock(2, 1, 0, "horizonshulls:engine-east");   // output WEST -> (1, 1, 0), counterbalances light tail boom
            b.SetBlock(1, 1, 0, "horizonshulls:clutch-we");     // overrunning freewheel clutch
            b.SetBlock(0, 1, 0, "horizonshulls:crossgear");     // splits UP to main mast & WEST to tail boom
            b.SetBlock(0, 2, 0, "horizonshulls:driveshaft-ud");
            b.SetBlock(0, 3, 0, "horizonshulls:swashhub-up");
            for (int x = -1; x >= -6; x--) b.SetBlock(x, 1, 0, "horizonshulls:driveshaft-we");
            b.SetBlock(-7, 1, 0, "horizonshulls:tailbox-west"); // 90 deg bevel, 2:1 step-up to SOUTH, inline with CoM!
            b.SetBlock(-7, 1, 1, "horizonshulls:tailhub-south");

            b.SetBlock(1, 1, -1, "horizonshulls:helm-east");    // port-side cockpit balances starboard tailhub laterally
            b.SetBlock(0, 1, -1, "horizonshulls:capstan");
            b.SetTag(Ship.BowTag, "east");
            var ship = yard.Get(b.Id);
            Run(0.1);
            var sh = ship.Drive.All.FirstOrDefault();
            if (sh != null)
            {
                foreach (var (at, side, hand) in sh.Rotors.ToList())
                {
                    if (sh.SwashHubs.Contains(at)) FitMainRotor(b, at.X, at.Y, at.Z, hand);
                    else if (sh.TailHubs.Contains(at)) FitTailRotor(b, at.X, at.Y, at.Z, side, hand);
                }
            }
            Run(0.15);
            return ship;
        }

        /// <summary>Builds a twin-rotor counter-rotating tandem CH-47 Chinook with elevated aft pylon, revgear, twin engines + clutches, and zero tail rotor.</summary>
        Ship BuildChinookHeli(Vec3d pos, bool withSling = true, bool sameDirection = false, double bow = 1)
        {
            var b = atlas.CreateBody("heli-chinook", pos);
            for (int x = -5; x <= 5; x++)
                for (int z = -1; z <= 1; z++)
                    b.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
            foreach (int x in new[] { -4, 0, 4 })
                foreach (int z in new[] { -1, 1 })
                    b.SetBlock(x, -1, z, "horizonshulls:skid-we");
            if (withSling) b.SetBlock(0, -1, 0, "horizonshulls:slinghook");

            // Twin engines on port/starboard each isolated by a freewheel clutch feeding central crossgear
            b.SetBlock(0, 2, 2, "horizonshulls:engine-south");
            b.SetBlock(0, 2, 1, "horizonshulls:clutch-ns");
            b.SetBlock(0, 2, -2, "horizonshulls:engine-north");
            b.SetBlock(0, 2, -1, "horizonshulls:clutch-ns");
            b.SetBlock(0, 2, 0, "horizonshulls:crossgear");

            // Fore sync shaft -> angledgears-wu -> mast -> fore swashhub-up (2 blocks above fuselage sync shaft)
            for (int x = 1; x <= 4; x++) b.SetBlock(x, 2, 0, "horizonshulls:driveshaft-we");
            b.SetBlock(5, 2, 0, "game:angledgears-wu");
            b.SetBlock(5, 3, 0, "horizonshulls:driveshaft-ud");
            b.SetBlock(5, 4, 0, "horizonshulls:swashhub-up");

            // Aft sync shaft through revgear -> elevated aft pylon -> aft swashhub-up (clears fore blades cleanly!)
            b.SetBlock(-1, 2, 0, "horizonshulls:driveshaft-we");
            b.SetBlock(-2, 2, 0, "horizonshulls:revgear-west", BlockEntityRevGear.WriteConfig(sameDirection ? RevGearMode.Reverse : RevGearMode.Straight, 2));
            b.SetBlock(-3, 2, 0, "horizonshulls:driveshaft-we");
            b.SetBlock(-4, 2, 0, "horizonshulls:driveshaft-we");
            b.SetBlock(-5, 2, 0, "game:angledgears-eu");
            b.SetBlock(-5, 3, 0, "horizonshulls:driveshaft-ud");
            b.SetBlock(-5, 4, 0, "horizonshulls:driveshaft-ud");
            b.SetBlock(-5, 5, 0, "horizonshulls:driveshaft-ud");
            b.SetBlock(-5, 6, 0, "horizonshulls:swashhub-up");

            b.SetBlock(3, 1, 0, "horizonshulls:helm-east");
            b.SetBlock(2, 1, 0, "horizonshulls:capstan");
            b.SetTag(Ship.BowTag, "east");
            var ship = yard.Get(b.Id);
            Run(0.1);
            var sh = ship.Drive.All.FirstOrDefault();
            if (sh != null)
            {
                foreach (var (at, _, hand) in sh.Rotors.ToList())
                    if (sh.SwashHubs.Contains(at)) FitMainRotor(b, at.X, at.Y, at.Z, hand, bow);
            }
            Run(0.15);
            return ship;
        }

        /// <summary>Clears trees/shrubs/terrain above the landing pad around (60, 45) &amp; (40, 45) so ground takeoffs have clear rotor sweep.</summary>
        int ClearHelipad(IBlockAccessor ba)
        {
            var c = At(60, 45);
            int top = ba.GetTerrainMapheightAt(c);
            for (int x = -14; x <= 14; x++)
                for (int z = -14; z <= 14; z++)
                    top = Math.Max(top, ba.GetTerrainMapheightAt(c.AddCopy(x, 0, z)));
            int padY = top;
            for (int x = -28; x <= 18; x++)
                for (int z = -18; z <= 18; z++)
                {
                    var p = new BlockPos(c.X + x, padY, c.Z + z, 0);
                    for (int y = 1; y <= 14; y++)
                        if (ba.GetBlock(p.AddCopy(0, y, 0)).Id != 0) ba.SetBlock(0, p.AddCopy(0, y, 0));
                    if (Math.Abs(x) <= 12 && Math.Abs(z) <= 12 && ba.GetBlock(p).Id == 0)
                        ba.SetBlock(h.Id("game:rock-granite"), p);
                }
            return padY;
        }

        /// <summary>Core helicopter verification suite (`hl`): drivetrain/revgear, single-rotor, Chinook, 90-deg flapping, gyro precession, ETL/IGE/VRS, autorotation, sling hook, overview diagnostics.</summary>
        IEnumerable<double> HeliTests()
        {
            Clear(); Room(); Calm();
            yield return 0.2;
            var ba = sapi.World.BlockAccessor;
            int groundY = ClearHelipad(ba);

            // 1. Modular drivetrain & BlockRevGear direction/ratio cycling + CastOff/LayUp persistence + Rests() guard.
            {
                var oBase = new BlockPos(h.O.X + 75, 0, h.O.Z + 25, 0);
                int oGround = Math.Max(groundY, ba.GetTerrainMapheightAt(oBase));
                var o = new BlockPos(oBase.X, oGround + 4, oBase.Z, 0);
                for (int x = -6; x <= 6; x++) for (int y = -1; y <= 7; y++) for (int z = -6; z <= 6; z++) ba.SetBlock(0, o.AddCopy(x, y, z));
                for (int x = -2; x <= 2; x++) for (int z = -1; z <= 1; z++) ba.SetBlock(h.Id("horizonshulls:plywood-kapok"), o.AddCopy(x, 0, z));
                ba.SetBlock(h.Id("horizonshulls:engine-west"), o.AddCopy(-2, 1, 0));     // outputs EAST -> (-1,1,0)
                ba.SetBlock(h.Id("horizonshulls:clutch-we"), o.AddCopy(-1, 1, 0));
                ba.SetBlock(h.Id("horizonshulls:revgear-east"), o.AddCopy(0, 1, 0));    // default Reverse 1:1
                ba.SetBlock(h.Id("horizonshulls:driveshaft-we"), o.AddCopy(1, 1, 0));
                ba.SetBlock(h.Id("horizonshulls:tailbox-east"), o.AddCopy(2, 1, 0));
                ba.SetBlock(h.Id("horizonshulls:tailhub-south"), o.AddCopy(2, 1, 1));
                ba.SetBlock(h.Id("horizonshulls:helm-east"), o.AddCopy(0, 1, 1));
                ba.SetBlock(h.Id("horizonshulls:capstan"), o.AddCopy(0, 1, -1));
                ba.SetBlock(h.Id("horizonshulls:driveshaft-ud"), o.AddCopy(-1, 2, 0));
                ba.SetBlock(h.Id("horizonshulls:swashhub-up"), o.AddCopy(-1, 3, 0));
                var rgPos = o.AddCopy(0, 1, 0);
                var rgBe = ba.GetBlockEntity(rgPos) as BlockEntityRevGear;
                var rgBlk = ba.GetBlock(rgPos);
                var who = Person("gearwright", 99021);
                var sel = new BlockSelection { Position = rgPos, Face = BlockFacing.UP, HitPosition = new Vec3d(0.5, 0.5, 0.5) };
                var mode0 = rgBe?.Mode ?? (RevGearMode)(-1);
                int ratio0 = rgBe?.RatioIndex ?? -1;

                // Test Rests() blocks revgear interaction
                sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                bool restsBlocked;
                try { restsBlocked = !rgBlk.OnBlockInteractStart(sapi.World, who.Player, sel); }
                finally { sapi.ObjectCache.Remove("villagers.off"); }

                // Test holding a placeable block passes through so players can attach driveshafts/clutches directly to revgear faces ashore!
                who.Slot.Itemstack = new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:driveshaft-ns")));
                bool blockPass = !rgBlk.OnBlockInteractStart(sapi.World, who.Player, sel) && rgBe.Mode == mode0;
                who.Slot.Itemstack = null;

                // Cycle mode ashore (Reverse -> Straight) and ratio (1:1 -> 2:1)
                rgBlk.OnBlockInteractStart(sapi.World, who.Player, sel);
                var mode1 = rgBe.Mode;
                who.Body.Controls.ShiftKey = true;
                rgBlk.OnBlockInteractStart(sapi.World, who.Player, sel);
                who.Body.Controls.ShiftKey = false;
                int ratio1 = rgBe.RatioIndex;

                // Verify Shafts.Find honors Straight vs Reverse sign and 2:1 ratio + TailBox 2:1 step-up (net 2/3 on tailhub!)
                var blocks = new List<BlockPos>();
                for (int x = -2; x <= 2; x++) for (int y = 0; y <= 3; y++) for (int z = -1; z <= 1; z++) { var p = o.AddCopy(x, y, z); if (ba.GetBlock(p).Id != 0) blocks.Add(p); }
                var set = blocks.ToHashSet();
                string CodeAt(int x, int y, int z) { var p = new BlockPos(x, y, z, 0); return set.Contains(p) ? ba.GetBlock(p).Code?.ToString() : null; }
                byte[] DataAt(int x, int y, int z) => ba.GetBlockEntity(new BlockPos(x, y, z, 0)) is BlockEntityRevGear r ? r.ExportNbt() : null;
                var shStraight = Shafts.Find(blocks, CodeAt, null, DataAt).All.FirstOrDefault();
                double handStraight = shStraight?.Rotors.FirstOrDefault(r => shStraight.TailHubs.Contains(r.At)).Hand ?? 0;

                rgBe.SetConfig(RevGearMode.Reverse, ratio1); // flip back to Reverse 2:1
                var shRev = Shafts.Find(blocks, CodeAt, null, DataAt).All.FirstOrDefault();
                double handRev = shRev?.Rotors.FirstOrDefault(r => shRev.TailHubs.Contains(r.At)).Hand ?? 0;

                // Verify CastOff -> LayUp preserves revgear config (net tailhub hand = 2:1 revgear * 2:1 tailbox * 1:4 tailhub = 1.0)
                Board(o.AddCopy(-1, 3, 0), BlockFacing.UP, 0, 3, 6, 1, 2);
                Board(o.AddCopy(-1, 3, 0), BlockFacing.UP, 2, 3, 6, 1, 2);
                bool hubFitOk = (ba.GetBlockEntity(o.AddCopy(-1, 3, 0)) as HubEntity)?.Fit(null) == true;
                var readyWhy = yard.Ready(o.AddCopy(0, 1, -1));
                bool castOk = yard.CastOff(null, o.AddCopy(0, 1, -1), out var benchShip);
                Run(0.2);
                var rgCell = benchShip?.Body.GetBlockPositions().FirstOrDefault(p => benchShip.Body.GetBlockCode(p.X, p.Y, p.Z)?.StartsWith("horizonshulls:revgear-") == true);
                RevGearMode aboardMode = RevGearMode.Straight; int aboardRatio = -1;
                if (rgCell != null) BlockEntityRevGear.ReadConfig(benchShip.Body.GetBlockEntityData(rgCell.X, rgCell.Y, rgCell.Z), out aboardMode, out aboardRatio);
                // Verify aboard revgear cycling bumps revgear_ver AND LiveDataFrom reads live berth BE config immediately (and restore Reverse/3 for LayUp test)
                double rv0 = benchShip?.Body.GetSignal("revgear_ver") ?? -1;
                bool liveBeReadOk = false;
                if (benchShip != null && rgCell != null)
                {
                    var rgW = benchShip.Body.LocalToWorld(new Vec3d(rgCell.X + 0.5, rgCell.Y + 0.5, rgCell.Z + 0.5));
                    who.Body.Pos.SetPos(rgW.X, rgW.Y, rgW.Z);
                    yard.Use(who.Player, benchShip, rgCell, sneak: true);
                    BlockEntityRevGear.ReadConfig(BlockEntityRevGear.LiveDataFrom(sapi.World, atlas, benchShip.Body, rgCell.X, rgCell.Y, rgCell.Z), out var liveM, out int liveR);
                    BlockEntityRevGear.ReadConfig(BlockEntityRevGear.LiveData(null, benchShip.Body, rgCell.X, rgCell.Y, rgCell.Z), out var fbM, out int fbR);
                    liveBeReadOk = liveM == RevGearMode.Reverse && liveR == 4 && fbM == RevGearMode.Reverse && fbR == 4;
                    for (int k = 0; k < BlockRevGear.Ratios.Length - 1; k++) yard.Use(who.Player, benchShip, rgCell, sneak: true);
                }
                double rv1 = benchShip?.Body.GetSignal("revgear_ver") ?? -1;
                bool revSigBumped = rv1 > rv0;
                // Settle onto ground before LayUp (LayUp requires Height <= 1.5 or OnGround)
                if (benchShip != null) { benchShip.RaiseAnchor(); Run(2.0); }
                bool layOk = benchShip != null && yard.LayUp(null, benchShip);
                BlockEntityRevGear laidBe = null;
                for (int x = -5; x <= 5 && laidBe == null; x++)
                    for (int y = -5; y <= 7 && laidBe == null; y++)
                        for (int z = -5; z <= 5 && laidBe == null; z++)
                            laidBe = ba.GetBlockEntity(o.AddCopy(x, y, z)) as BlockEntityRevGear;
                // Clean up dry-land bench blocks
                for (int x = -6; x <= 6; x++) for (int y = -5; y <= 8; y++) for (int z = -6; z <= 6; z++) ba.SetBlock(0, o.AddCopy(x, y, z));

                Check("revgear cycles direction/ratio, passes block placement, flips CW<->CCW & scales RPM, signals/reads live BE aboard, persists across CastOff/LayUp, and honors Rests()",
                    mode0 == RevGearMode.Reverse && ratio0 == 2 && restsBlocked && blockPass && revSigBumped && liveBeReadOk
                    && mode1 == RevGearMode.Straight && ratio1 == 3
                    && Math.Abs(handStraight + handRev) < 1e-6 && Math.Abs(Math.Abs(handRev) - 1.0) < 1e-6
                    && shRev.HasClutch && hubFitOk && castOk && aboardMode == RevGearMode.Reverse && aboardRatio == 3
                    && layOk && laidBe != null && laidBe.Mode == RevGearMode.Reverse && laidBe.RatioIndex == 3,
                    $"modes={mode0}->{mode1}, ratios={ratio0}->{ratio1}, hands={handStraight:0.00}/{handRev:0.00}, rests={restsBlocked}, blockPass={blockPass}, revSig={rv0:0}->{rv1:0}, liveBe={liveBeReadOk}, fit={hubFitOk}, ready={readyWhy?[0] ?? "ok"}, cast={castOk}(aboard={aboardMode}/{aboardRatio}), lay={layOk}({laidBe?.Mode}/{laidBe?.RatioIndex})");
                Clear(); yield return 0.1;
            }

            // 2. Single-rotor + tail-rotor helicopter: takeoff, < 1 deg/s hands-off hover yaw drift, 360 deg pedal turn, > 12 b/s cyclic cruise, smooth skid landing.
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 2.2, h.O.Z + 45));
                var b = heli.Body;
                var sh = heli.Drive.All.FirstOrDefault();
                bool singleShaftOk = heli.Drive.All.Count == 1 && sh != null && sh.Lifts && sh.HasSwash && sh.HasClutch && sh.TailHubs.Count == 1 && heli.HelicopterLayout == HeliLayout.SingleRotor;

                // Lift off and stabilize hover at ~15 blocks AGL
                heli.Climb = 1;
                double tUp = 0;
                while (tUp < 25 && b.Position.Y - groundY < 16) { Run(0.5); tUp += 0.5; }
                heli.Climb = 0;
                Run(6.0);
                double hoverH0 = Heading(heli);
                double yHover0 = b.Position.Y;
                double maxYawRateDeg = 0;
                Run(8.0, () => { Keep(heli); maxYawRateDeg = Math.Max(maxYawRateDeg, Math.Abs(b.AngularVelocity.Y) * GameMath.RAD2DEG); });
                double hoverDriftDegPerSec = Math.Abs(Diff(Heading(heli), hoverH0)) / 8.0;

                // 360-degree pedal yaw turn
                heli.Pedal = 1.0;
                double turned = 0, lastH = Heading(heli), tYaw = 0;
                while (tYaw < 20 && turned < 360.0)
                {
                    Run(0.25, () => Keep(heli));
                    double nowH = Heading(heli);
                    turned += Math.Abs(Diff(nowH, lastH));
                    lastH = nowH;
                    tYaw += 0.25;
                }
                heli.Pedal = 0.0;
                Run(2.0, () => Keep(heli));

                // Forward cyclic cruise > 12 b/s on cyclic alone
                heli.CyclicPitch = 1.0;
                double maxCruise = 0;
                Run(14.0, () => { Keep(heli); maxCruise = Math.Max(maxCruise, heli.Speed); });
                heli.CyclicPitch = 0.0;
                Run(4.0, () => Keep(heli));

                // Smooth landing on flat cleared helipad on skids (reposition horizontally from cruise wrap without altering velocity/attitude)
                Place(b, new Vec3d(h.O.X + 60, b.Position.Y, h.O.Z + 45));
                heli.Climb = -1;
                double tLand = 0, touchVy = 0;
                while (heli.Flying && tLand < 35)
                {
                    touchVy = b.LinearVelocity.Y;
                    Run(0.25);
                    tLand += 0.25;
                }
                heli.Climb = 0;
                Run(2.0);
                Check("single-rotor + tail-rotor helicopter hovers (< 1 deg/s yaw drift), turns 360 deg on pedals, cruises > 12 b/s on cyclic, and lands smoothly",
                    singleShaftOk && b.Position.Y - groundY < 4.5 && !heli.Flying
                    && hoverDriftDegPerSec < 1.0 && turned >= 355.0 && maxCruise > 12.0 && Math.Abs(touchVy) < 3.5 && Tilt(b) < 12.0,
                    $"shaft={singleShaftOk}, layout={heli.HelicopterLayout}, mass={heli.Mass:0}kg, lift={heli.MostRaised:0}kg, hoverDrift={hoverDriftDegPerSec:0.00}deg/s(peak={maxYawRateDeg:0.0}), yaw={turned:0}deg in {tYaw:0.0}s, cruise={maxCruise:0.0}b/s, landVy={touchVy:0.0}b/s, tilt={Tilt(b):0.0}deg");
                Clear(); yield return 0.1;
            }

            // 3. Twin-rotor counter-rotating Chinook (0 tail rotor): hover, differential collective forward pitch, lateral cyclic roll, 360 deg differential lateral cyclic yaw, and 1-engine-out clutch control!
            {
                var ch = BuildChinookHeli(new Vec3d(h.O.X + 60, groundY + 2.2, h.O.Z + 45));
                var b = ch.Body;
                var sh = ch.Drive.All.FirstOrDefault();
                bool chinookLayout = ch.HelicopterLayout == HeliLayout.TandemChinook && sh != null && ch.SwashRotors.Count == 2 && ch.TailRotors.Count == 0
                    && Math.Sign(ch.SwashRotors[0].Hand) == -Math.Sign(ch.SwashRotors[1].Hand);

                ch.Climb = 1;
                double tUp = 0;
                while (tUp < 25 && b.Position.Y - groundY < 16) { Run(0.5); tUp += 0.5; }
                ch.Climb = 0;
                Run(5.0, () => Keep(ch));
                double h0 = Heading(ch);
                Run(6.0, () => Keep(ch));
                double chinookDrift = Math.Abs(Diff(Heading(ch), h0)) / 6.0;

                // 360 deg yaw via differential lateral cyclic (zero tail rotor!)
                ch.Pedal = 1.0;
                double turned = 0, lastH = Heading(ch), tYaw = 0;
                while (tYaw < 22 && turned < 360.0)
                {
                    Run(0.25, () => Keep(ch));
                    double nowH = Heading(ch);
                    turned += Math.Abs(Diff(nowH, lastH));
                    lastH = nowH;
                    tYaw += 0.25;
                }
                ch.Pedal = 0.0;
                Run(2.0, () => Keep(ch));

                // Forward pitch via differential collective + symmetric cyclic
                ch.CyclicPitch = 1.0;
                double maxFwd = 0;
                Run(12.0, () => { Keep(ch); maxFwd = Math.Max(maxFwd, ch.Speed); });
                ch.CyclicPitch = 0.0;
                Run(5.5, () => Keep(ch));

                // Lateral cyclic sidestep (re-center inside loaded room so Keep() teleport never aliases displacement)
                Place(b, new Vec3d(h.O.X + 55, b.Position.Y, h.O.Z));
                var rightStart = b.DirectionToWorld(new Vec3d(-ch.Bow.Normali.Z, 0, ch.Bow.Normali.X));
                var pSide0 = b.Position.Clone();
                ch.CyclicRoll = 1.0;
                Run(5.0);
                ch.CyclicRoll = 0.0;
                double sidestep = (b.Position.X - pSide0.X) * rightStart.X + (b.Position.Z - pSide0.Z) * rightStart.Z;
                Run(3.0, () => Keep(ch));

                // 1-Engine-Out Redundancy: disable 1 of 2 engines behind its freewheel clutch -> surviving live engine keeps BOTH rotors spinning & stays airborne/controllable!
                var eng2 = sh.Engines[1];
                ch.SetEngineDisabled(eng2, true);
                double yOei0 = b.Position.Y;
                double minOeiRpm = 9.0;
                Run(8.0, () => { Keep(ch); minOeiRpm = Math.Min(minOeiRpm, ch.HeliRpmFrac); });
                double oeiDrop = yOei0 - b.Position.Y;
                bool oeiAlive = ch.Flying && minOeiRpm > 0.72 && oeiDrop < 5.0 && Tilt(b) < 15.0;

                Check("tandem Chinook counter-rotates with 0 tail rotor, hovers, yaws 360 deg via differential lateral cyclic, cruises, sidesteps, and stays controllable 1-engine-out via clutch",
                    chinookLayout && chinookDrift < 1.0 && turned >= 355.0 && maxFwd > 10.0 && sidestep > 4.0 && oeiAlive,
                    $"layout={chinookLayout}, mass={ch.Mass:0}kg, lift={ch.MostRaised:0}kg, drift={chinookDrift:0.00}deg/s, yaw={turned:0}deg, fwd={maxFwd:0.0}b/s, side={sidestep:0.0}b, OEI=(rpm={minOeiRpm * 100:0}%, drop={oeiDrop:0.0}b, tilt={Tilt(b):0.0}deg)");
                Clear(); yield return 0.1;
            }

            // 4. Flapping 90-degree gyroscopic phase lag & forward-flight dissymmetry blowback.
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45));
                heli.Body.IsAnchored = true;
                heli.ManualCollectiveOverride = 0.10;
                Run(4.0); // spin up to 100% RPM
                var hr = heli.SwashRotors[0];
                int spinSign = Math.Sign(heli.ShaftSpeed * hr.Hand);
                if (spinSign == 0) spinSign = 1;

                // Test A: Raw cyclic pitch peaking at advancing side (theta1s = +0.10, theta1c = 0) -> 90 deg later disc flaps aft (A1 < -0.07, |B1| < 0.02)
                heli.SetRawCyclicTest(true, theta1c: 0.0, theta1s: 0.10);
                Run(0.8);
                double a1Adv = hr.A1, b1Adv = hr.B1;

                // Test B: Raw cyclic pitch peaking at aft (theta1c = +0.10, theta1s = 0) -> 90 deg later disc tilts toward retreating side (Sign(B1) == -spinSign, |B1| > 0.07)
                heli.SetRawCyclicTest(true, theta1c: 0.10, theta1s: 0.0);
                Run(0.8);
                double a1Aft = hr.A1, b1Aft = hr.B1;

                // Test C: Forward airspeed (12 b/s wind from East = Bow) with 0 cyclic -> nose-up blowback (A1 < -0.03)
                heli.SetRawCyclicTest(false);
                Blow(_ => new Vec3d(-12.0, 0, 0)); // headwind from east along Bow -> air flows aft over disc like flying east at 12 b/s!
                Run(0.8);
                double a1Blow = hr.A1;
                Blow(_ => new Vec3d());

                Check("TPP flapping obeys exact 90-degree gyroscopic phase lag and exhibits forward-flight dissymmetry blowback",
                    a1Adv < -0.07 && Math.Abs(b1Adv) < 0.025
                    && Math.Sign(b1Aft) == -spinSign && Math.Abs(b1Aft) > 0.07 && Math.Abs(a1Aft) < 0.025
                    && a1Blow < -0.03,
                    $"adv=(a1={a1Adv:0.000}, b1={b1Adv:0.000}), aft=(a1={a1Aft:0.000}, b1={b1Aft:0.000}, spin={spinSign}), blowbackA1={a1Blow:0.000}");
                Clear(); yield return 0.1;
            }

            // 5. Analytical rigid-body gyroscopic precession -(Omega x L) within 15% AND Chinook counter-rotating cancellation.
            {
                var single = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45));
                single.Body.IsAnchored = true;
                single.ManualCollectiveOverride = 0.12;
                Run(5.5);
                single.Body.IsAnchored = false;
                var hr = single.SwashRotors[0];
                double wr = single.ShaftSpeed * hr.Hand;
                var ahead = single.Body.DirectionToWorld(new Vec3d(0, 1, 0));
                var L = ahead * (hr.Inertia * wr * Ship.GyroCoupling);
                var omegaPitch = new Vec3d(0, 0, 0.35); // pure nose-up pitch rate about +South (+right)
                var expectedGyro = new Vec3d(
                    -(omegaPitch.Y * L.Z - omegaPitch.Z * L.Y),
                    -(omegaPitch.Z * L.X - omegaPitch.X * L.Z),
                    -(omegaPitch.X * L.Y - omegaPitch.Y * L.X));
                single.Body.AngularVelocity = omegaPitch;
                single.Work(0.025, sapi);
                var actualGyro = single.LastGyroTorque.Clone();
                double expMag = expectedGyro.Length();
                double actMag = actualGyro.Length();
                double magErr = expMag > 1e-3 ? Math.Abs(actMag - expMag) / expMag : 1.0;
                double dirCos = expMag > 1e-3 && actMag > 1e-3 ? (actualGyro.X * expectedGyro.X + actualGyro.Y * expectedGyro.Y + actualGyro.Z * expectedGyro.Z) / (actMag * expMag) : 0.0;
                Clear(); yield return 0.05;

                // Counter-rotating Chinook: L_fore + L_aft ≈ 0 -> gyroscopic cross-coupling cancels!
                var chinook = BuildChinookHeli(new Vec3d(h.O.X + 60, groundY + 40, h.O.Z + 45));
                chinook.Body.IsAnchored = true;
                chinook.ManualCollectiveOverride = 0.12;
                Run(5.5);
                chinook.Body.IsAnchored = false;
                chinook.Body.AngularVelocity = omegaPitch;
                chinook.Work(0.025, sapi);
                double chinookGyroMag = chinook.LastGyroTorque.Length();

                Check("rigid-body gyroscopic precession matches analytical -(Omega x L) within 15% on single-rotor and cancels on counter-rotating Chinook",
                    expMag > 100.0 && magErr < 0.15 && dirCos > 0.99 && chinookGyroMag < expMag * 0.15,
                    $"single=(actual={actMag:0.0}N*m, expected={expMag:0.0}N*m, err={magErr * 100:0.0}%, cos={dirCos:0.000}), chinook={chinookGyroMag:0.0}N*m");
                Clear(); yield return 0.1;
            }

            // 6. Effective Translational Lift (ETL +10-30%), Cheeseman-Bennett Ground Effect (IGE), and Vortex Ring State (VRS) + Vuichard forward-cyclic recovery.
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 35, h.O.Z + 45));
                heli.Body.IsAnchored = true;
                heli.ManualCollectiveOverride = 0.15; // what these blades hover at (~7.5 kN); steeper than .2 they stall, and faster air past them then costs lift
                Run(6.5); // settle at 100% governor RPM before baseline OGE hover measurement
                var hr = heli.SwashRotors[0];
                double tHoverOge = hr.LastThrust;

                // ETL: 6 b/s horizontal inflow at identical collective & RPM -> +12-28% lift gain!
                Blow(_ => new Vec3d(-6.0, 0, 0));
                Run(0.6);
                double tEtl = hr.LastThrust;
                double etlGain = (tEtl - tHoverOge) / Math.Max(1.0, tHoverOge);
                Blow(_ => new Vec3d());
                Run(0.4);

                // IGE: drop height to 3 blocks AGL -> Cheeseman-Bennett ground cushion!
                Place(heli.Body, new Vec3d(h.O.X + 60, groundY + 3.0, h.O.Z + 45));
                Run(0.8); // lets m.Below refresh on 0.5 s cadence
                double tIge = hr.LastThrust;
                double igeGain = (tIge - tHoverOge) / Math.Max(1.0, tHoverOge);

                // VRS: back up to 35 m AGL, steep vertical descent (-3.2 b/s) with zero horizontal speed under collective -> VRS stalls rotor!
                Place(heli.Body, new Vec3d(h.O.X + 60, groundY + 35, h.O.Z + 45));
                Run(0.7);
                heli.Body.IsAnchored = false;
                heli.Body.LinearVelocity = new Vec3d(0, -3.2, 0);
                heli.Work(0.025, sapi);
                bool vrsHit = heli.HeliVrsWarning && hr.LastVrs > 0.3;
                double tVrs = hr.LastThrust;
                // Vuichard recovery: fly forward at 6 b/s out of own downwash -> VRS clears & thrust recovers!
                heli.Body.LinearVelocity = new Vec3d(6.0, -3.2, 0);
                heli.Work(0.025, sapi);
                bool vrsCleared = !heli.HeliVrsWarning && hr.LastVrs < 0.05;
                double tRecovered = hr.LastThrust;

                Check("ETL (+10-30% lift at 6 b/s), Cheeseman-Bennett IGE ground cushion, and VRS stall + forward Vuichard recovery work physically",
                    etlGain > 0.10 && etlGain < 0.35 && igeGain > 0.05
                    && vrsHit && tVrs < tHoverOge * 0.85 && vrsCleared && tRecovered > tVrs * 1.25,
                    $"hover={tHoverOge:0}N, ETL=+{etlGain * 100:0.0}%({tEtl:0}N), IGE=+{igeGain * 100:0.0}%({tIge:0}N), VRS=(hit={vrsHit}, T={tVrs:0}N -> cleared={vrsCleared}, T={tRecovered:0}N)");
                Clear(); yield return 0.1;
            }

            // 7. Freewheel Clutch Autorotation: engine cut at 80 blocks AGL -> lowered collective maintains green RPM -> flare lands safely on skids!
            {
                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 80, h.O.Z + 45));
                var b = heli.Body;
                LaunchAirborne(heli);
                heli.ManualCollectiveOverride = 0.11;
                Run(5.5, () => { Place(b, new Vec3d(h.O.X + 60, groundY + 80, h.O.Z + 45)); b.LinearVelocity = new Vec3d(8.0, 0, 0); });
                heli.ManualCollectiveOverride = double.NaN;

                // Cut engine at 80 blocks AGL and enter autorotation glide (collective down, slight forward glide cyclic)
                heli.EngineCut = true;
                heli.Climb = -1;
                heli.CyclicPitch = 0.25;
                double minGlideRpm = 9.0, maxGlideRpm = 0.0;
                double tAuto = 0;
                while (tAuto < 25 && b.Position.Y - groundY > 21.0)
                {
                    Run(0.1, () => Keep(heli));
                    tAuto += 0.1;
                    if (tAuto > 2.5)
                    {
                        minGlideRpm = Math.Min(minGlideRpm, heli.HeliRpmFrac);
                        maxGlideRpm = Math.Max(maxGlideRpm, heli.HeliRpmFrac);
                    }
                }
                double rpmAtFlare = heli.HeliRpmFrac;
                double vyBeforeFlare = b.LinearVelocity.Y;

                // Pull flare collective below 21 blocks AGL and modulate cushioning onto skids like a real autorotation touchdown!
                heli.CyclicPitch = -0.35;
                double touchVy = b.LinearVelocity.Y;
                double tFlare = 0;
                while (tFlare < 12 && !b.OnGround && b.Position.Y - groundY > 2.2)
                {
                    heli.Climb = b.LinearVelocity.Y < -1.4 ? 1 : 0;
                    touchVy = b.LinearVelocity.Y;
                    Run(0.05, () => Keep(heli));
                    tFlare += 0.05;
                }
                heli.Climb = 0; heli.CyclicPitch = 0;

                Check("freewheel clutch autorotation sustains rotor RPM in power-off glide from 80 b AGL and flares safely onto skids",
                    rpmAtFlare >= 0.72 && maxGlideRpm >= 0.80 && Math.Abs(touchVy) < 2.8 && Math.Abs(touchVy) < Math.Abs(vyBeforeFlare),
                    $"glide={tAuto:0.0}s, rpm=(min={minGlideRpm * 100:0}%, max={maxGlideRpm * 100:0}%, atFlare={rpmAtFlare * 100:0}%), vy={vyBeforeFlare:0.0}->{touchVy:0.0}b/s");
                Clear(); yield return 0.1;
            }

            // 8. Belly Sling Hook (`slinghook`): refuses anchored ships, roped balloons, & foreign claims; re-hooks immediately after snapped sling; airlifts ~640 kg cargo A->B!
            {
                var ch = BuildChinookHeli(new Vec3d(h.O.X + 40, groundY + 8.0, h.O.Z + 45), withSling: true, bow: 2);   // blades that are curved more lift a quarter more before they stall
                // Safety negative checks: capstan-anchored ship & roped balloon directly below must NEVER be snatched!
                var anchoredDummy = atlas.CreateBody("anchored-dummy", new Vec3d(h.O.X + 40, groundY + 1.5, h.O.Z + 45));
                anchoredDummy.SetBlock(0, 0, 0, "game:planks-kapok-ud");
                anchoredDummy.SetTag(Ship.AnchorTag, "0;0;0;10");
                bool refusedAnchored = !ch.ToggleSling(out _);
                atlas.RemoveBody(anchoredDummy.Id);

                var balloonDummy = atlas.CreateBody("balloon-dummy", new Vec3d(h.O.X + 40, groundY + 1.5, h.O.Z + 45));
                balloonDummy.SetBlock(0, 0, 0, "game:planks-kapok-ud");
                balloonDummy.SetTag(Ship.BalloonTag, Guid.NewGuid().ToString("N"));
                bool refusedBalloon = !ch.ToggleSling(out _);
                atlas.RemoveBody(balloonDummy.Id);

                var crate = atlas.CreateBody("sling-crate", new Vec3d(h.O.X + 40, groundY + 1.5, h.O.Z + 45));
                crate.SetBlock(0, 0, 0, "game:planks-kapok-ud");
                crate.SetBlock(1, 0, 0, "game:planks-kapok-ud");

                // Land-claim refusal check for a stranger player
                var stranger = Person("sling-stranger", 99028);
                var cPos = crate.Position.AsBlockPos;
                var slingClaim = new LandClaim { OwnedByPlayerUid = "sling-owner-uid", LastKnownOwnerName = "Owner", ProtectionLevel = 1, Areas = { new Cuboidi(cPos.X - 3, cPos.Y - 2, cPos.Z - 3, cPos.X + 4, cPos.Y + 6, cPos.Z + 4) } };
                sapi.World.Claims.Add(slingClaim);
                bool refusedClaim;
                try { refusedClaim = !ch.ToggleSling(out _, stranger.Player); }
                finally { sapi.World.Claims.Remove(slingClaim); }

                LaunchAirborne(ch);
                Run(3.0);
                double crateX0 = crate.Position.X;
                bool hooked = ch.ToggleSling(out string hookMsg);
                bool attached = ch.SlingAttached;

                // Post-snap immediate re-hook: delete the active sling rope externally -> single ToggleSling click re-hooks immediately!
                if (ch.SlingRopeId != Guid.Empty) atlas.RemoveRope(ch.SlingRopeId);
                bool snapRehooked = ch.ToggleSling(out string rehookMsg) && rehookMsg == "sling-attached" && ch.SlingAttached;

                // Climb with slung load and fly east 25+ blocks
                ch.Climb = 1;
                Run(7.0);
                ch.Climb = 0;
                ch.CyclicPitch = 0.75;
                double maxCrateY = crate.Position.Y;
                Run(9.0, () => maxCrateY = Math.Max(maxCrateY, crate.Position.Y));
                ch.CyclicPitch = 0;
                Run(2.0);
                bool released = ch.ToggleSling(out string dropMsg);
                Run(2.0);
                double movedX = crate.Position.X - crateX0;

                Check("belly sling hook guards anchored ships/balloons/claims, recovers post-snap, airlifts external cargo A->B, and releases cleanly",
                    refusedAnchored && refusedBalloon && refusedClaim && snapRehooked
                    && hooked && attached && released && !ch.SlingAttached && maxCrateY > groundY + 5.0 && movedX > 18.0,
                    $"guards=(anch:{refusedAnchored},bag:{refusedBalloon},claim:{refusedClaim},snap:{snapRehooked}), hook={hookMsg}, drop={dropMsg}, crateMass={crate.Mass:0}kg, maxY={maxCrateY - groundY:0.0}b, moved={movedX:0.0}b");
                Clear(); yield return 0.1;
            }

            // 9. Pre-Flight Overview Helicopter Diagnostics: detects Single-Rotor, balanced Chinook, AND flags unbalanced same-direction tandem rotors!
            {
                var single = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 3, h.O.Z + 45));
                var rSingle = Ship.InspectHeliLayout(single.Drive, single.Bow);
                Clear(); yield return 0.05;

                var chinBal = BuildChinookHeli(new Vec3d(h.O.X + 60, groundY + 3, h.O.Z + 45), sameDirection: false);
                var rBal = Ship.InspectHeliLayout(chinBal.Drive, chinBal.Bow);
                Clear(); yield return 0.05;

                var chinUnbal = BuildChinookHeli(new Vec3d(h.O.X + 60, groundY + 3, h.O.Z + 45), sameDirection: true);
                var rUnbal = Ship.InspectHeliLayout(chinUnbal.Drive, chinUnbal.Bow);
                Clear();

                Check("Overview helicopter diagnostics identify Single-Rotor, balanced Chinook, and warn on unbalanced same-direction rotors",
                    rSingle.Layout == HeliLayout.SingleRotor && rSingle.NetTorqueImbalance < 0.01
                    && rBal.Layout == HeliLayout.TandemChinook && rBal.NetTorqueImbalance < 0.01
                    && rUnbal.Layout == HeliLayout.TandemChinook && rUnbal.NetTorqueImbalance > 0.9,
                    $"single=({rSingle.Layout}, imb={rSingle.NetTorqueImbalance:0.00}), bal=({rBal.Layout}, imb={rBal.NetTorqueImbalance:0.00}), unbal=({rUnbal.Layout}, imb={rUnbal.NetTorqueImbalance:0.00})");
            }

            // 10. Helicopter Steersman holds (Heading/Speed/Place), #36 GoThere Voyage, skid ground friction, clean HasEngine, and Overview/Course lang keys!
            {
                // Verify Overview & Course lang keys resolve cleanly (no raw key fallbacks & valid format strings!)
                bool overFmtOk = Lang.Get("horizonshulls:over-heli", "Single", "1 t", "1.2 t") != "horizonshulls:over-heli";
                string[] checkKeys = {
                    "horizonshulls:over-heli-unbalanced",
                    "horizonshulls:coursepic-heli-tab-single", "horizonshulls:coursepic-heli-tab-chinook",
                    "horizonshulls:coursepic-heli-single-title", "horizonshulls:coursepic-heli-chinook-title",
                    "horizonshulls:coursepic-part-engine", "horizonshulls:coursepic-part-clutch",
                    "horizonshulls:coursepic-part-swash", "horizonshulls:coursepic-part-tail",
                    "horizonshulls:coursepic-part-revgear", "horizonshulls:coursepic-heli-twin-eng",
                    "horizonshulls:coursepic-heli-cap-single", "horizonshulls:coursepic-heli-cap-chinook"
                };
                int missingKeys = (overFmtOk ? 0 : 1) + checkKeys.Count(k => Lang.Get(k) == k);

                var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 55, groundY + 2.2, h.O.Z + 45));
                heli.Body.SetBlock(-1, 1, 1, "horizonshulls:steersman-east");
                Run(0.3);
                bool cleanHasEngine = !heli.HasEngine && heli.HasSkids && heli.HasSteersman;

                // Test skid ground friction braking on resting helicopter
                Run(1.5); // settle onto skids
                heli.Body.LinearVelocity = new Vec3d(4.0, 0, 0);
                Run(1.0);
                double skidAfter = Math.Sqrt(heli.Body.LinearVelocity.X * heli.Body.LinearVelocity.X + heli.Body.LinearVelocity.Z * heli.Body.LinearVelocity.Z);

                // Climb to 18 blocks AGL and test Steersman Heading + Speed + Place holds in crosswind
                heli.Climb = 1;
                double tUp = 0;
                while (tUp < 20 && heli.Body.Position.Y - groundY < 18) { Run(0.5); tUp += 0.5; }
                heli.Climb = 0;
                Run(3.0);

                heli.Man.Hold(Holds.Heading);
                heli.Man.Heading = 0.0; // due east
                heli.Man.Hold(Holds.Speed);
                heli.Man.Speed = 8.0;
                Run(8.0, () => Keep(heli));
                double heldSpd = heli.Airspeed;
                double headErrDeg = Math.Abs(Ship.Wrap(heli.Bearing - 0.0)) * GameMath.RAD2DEG;

                // Bring helicopter smoothly to hover via Speed=0 hold before testing Place auto-hover in a 5 m/s crosswind
                heli.Man.Speed = 0.0;
                Run(6.0, () => Keep(heli));
                var vBeforePlace = heli.Body.LinearVelocity.Clone();
                Blow(_ => new Vec3d(0, 0, 5.0));
                heli.Man.Hold(Holds.Place);
                var station = heli.Man.Place.Clone();
                double maxPlaceDrift = 0;
                Run(8.0, () => maxPlaceDrift = Math.Max(maxPlaceDrift, Math.Sqrt(Math.Pow(heli.Body.Position.X - station.X, 2) + Math.Pow(heli.Body.Position.Z - station.Z, 2))));
                Blow(_ => new Vec3d());

                // #36 GoThere open-air Voyage 35 blocks east
                var dest = new Vec3d(heli.Body.Position.X + 35.0, groundY + 18.0, heli.Body.Position.Z);
                var goRes = yard.GoThere(heli.Body.Id, dest, 0.0);
                double tVoy = 0;
                while (tVoy < 35 && heli.Trip.Running) { Run(0.5); tVoy += 0.5; }
                var voyState = heli.Trip.State;
                double voyDist = Math.Sqrt(Math.Pow(heli.Body.Position.X - dest.X, 2) + Math.Pow(heli.Body.Position.Z - dest.Z, 2));
                double voyDy = (heli.Body.Position.Y - heli.Keel) - dest.Y;
                double voySpd = Math.Sqrt(heli.Body.LinearVelocity.X * heli.Body.LinearVelocity.X + heli.Body.LinearVelocity.Z * heli.Body.LinearVelocity.Z);
                bool voyOk = goRes[0] == "underway" && voyState == VoyageState.Arrived && voyDist < 6.5;

                // Stopped on the way up she stays at the altitude she has, and does not climb on to where she was going.
                yard.GoThere(heli.Body.Id, new Vec3d(heli.Body.Position.X, heli.Body.Position.Y - heli.Keel + 45, heli.Body.Position.Z + 60), 0.0);
                Run(6); double stoppedAt = heli.Body.Position.Y; heli.Trip.StopHere(); int stopTick = 0;
                Run(25, () => { if (tell && stopTick++ % 20 == 0) Log($"S {stopTick / 20} s: {heli.Body.Position.Y - stoppedAt:0.0} from where she stopped, moves {heli.Body.LinearVelocity.X:0.0} {heli.Body.LinearVelocity.Y:0.0} {heli.Body.LinearVelocity.Z:0.0}, rotor {heli.HeliRpmFrac * 100:0}%, tilt {Tilt(heli.Body):0}, lift {heli.Lift + heli.Raised:0} of {heli.Mass:0} kg, on {heli.Man.On}"); }); double wentOn = heli.Body.Position.Y - stoppedAt;
                Check("a helicopter that is stopped while she climbs stays at that altitude", !heli.Trip.Running && Math.Abs(wentOn) < 4, $"{wentOn:0.0} blocks higher 25 s later, holds {heli.Man.On}");

                // Full Manual mode ground shutoff (Minor #1): hold Climb=-1 on ground in Manual -> shuts off cleanly!
                heli.Trip.CancelVoyage();
                heli.Man.Release(Holds.Heading | Holds.Speed | Holds.Place);
                heli.SetHeliManual(true);
                heli.Climb = -1;
                double tMan = 0;
                while (tMan < 25 && heli.Flying) { Run(0.25); tMan += 0.25; }
                heli.Climb = 0;
                bool manualLandOff = !heli.Flying;
                Clear(); yield return 0.05;

                // Multi-shaft helicopter verification (M4): two independent engine+swashhub shafts lift cleanly without overwriting telemetry
                var b2 = atlas.CreateBody("heli-2shaft", new Vec3d(h.O.X + 45, groundY + 12, h.O.Z + 45));
                for (int x = -4; x <= 4; x++)
                    for (int z = -1; z <= 1; z++)
                        b2.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
                b2.SetBlock(3, 1, 0, "horizonshulls:engine-west");
                b2.SetBlock(4, 1, 0, "horizonshulls:revgear-east", BlockEntityRevGear.WriteConfig(RevGearMode.Straight, 2));
                b2.SetBlock(5, 1, 0, "game:angledgears-wu");
                b2.SetBlock(5, 2, 0, "horizonshulls:driveshaft-ud");
                b2.SetBlock(5, 3, 0, "horizonshulls:swashhub-up");
                b2.SetBlock(-3, 1, 0, "horizonshulls:engine-east");
                b2.SetBlock(-4, 1, 0, "horizonshulls:revgear-west", BlockEntityRevGear.WriteConfig(RevGearMode.Straight, 2));
                b2.SetBlock(-5, 1, 0, "game:angledgears-eu");
                b2.SetBlock(-5, 2, 0, "horizonshulls:driveshaft-ud");
                b2.SetBlock(-5, 3, 0, "horizonshulls:driveshaft-ud");
                b2.SetBlock(-5, 4, 0, "horizonshulls:swashhub-up");
                b2.SetBlock(0, 1, 0, "horizonshulls:helm-east");
                b2.SetBlock(0, 1, 1, "horizonshulls:capstan");
                b2.SetTag(Ship.BowTag, "east");
                var dual = yard.Get(b2.Id);
                Run(0.1);
                foreach (var sh2 in dual.Drive.All)
                    foreach (var r2 in sh2.Rotors.ToList())
                        if (sh2.SwashHubs.Contains(r2.At)) FitMainRotor(b2, r2.At.X, r2.At.Y, r2.At.Z, r2.Hand);
                Run(0.15);
                LaunchAirborne(dual);
                Run(3.5);
                bool multiShaftOk = dual.Drive.All.Count == 2 && dual.SwashRotors.Count == 2
                    && dual.SwashRotors.All(r => r.LastThrust > 500) && dual.HeliRpmFrac > 0.75;

                Check("helicopter Steersman holds (Heading/Speed/Place), GoThere voyage, multi-shaft lift, skid braking, clean HasEngine, Manual shutoff, and Overview/Course lang keys all work",
                    missingKeys == 0 && cleanHasEngine && skidAfter < 1.2
                    && heldSpd > 5.0 && heldSpd < 12.0 && headErrDeg < 15.0
                    && maxPlaceDrift < 6.0 && voyOk && manualLandOff && multiShaftOk,
                    $"missingLang={missingKeys}, cleanEng={cleanHasEngine}, skidV={skidAfter:0.00}b/s, speedHold={heldSpd:0.0}b/s(hErr={headErrDeg:0.0}deg), v0=({vBeforePlace.X:0.0},{vBeforePlace.Z:0.0}), placeDrift={maxPlaceDrift:0.0}b, voy={goRes[0]}/{voyState}(d={voyDist:0.0}b dy={voyDy:0.0}b spd={voySpd:0.0}), manOff={manualLandOff}, dualShaft=({dual.Drive.All.Count}sh,{dual.HeliRpmFrac * 100:0}%rpm,T={dual.SwashRotors.Sum(r => r.LastThrust):0}N)");
                Clear(); yield return 0.1;
            }

            Blow(null); Clear(); yield return 0.1;
        }

        /// <summary>Airship vs Helicopter strict role balance gate (`hlb`): neither obsoletes the other.</summary>
        IEnumerable<double> HeliBalanceTests()
        {
            Clear(); Room(); Calm();
            yield return 0.2;
            var ba = sapi.World.BlockAccessor;
            int groundY = ClearHelipad(ba);

            // 1. Equal engine tier (1 steam engine): Hot-air freighter (grow=1.65 heavy cargo airship) vs Single-rotor scout helicopter -> useful payload & hover endurance per payload-tonne.
            var airship = Flyer(45, h.Surface + 2, 0, grow: 1.65, roped: false);
            Run(3.0);
            double airEmpty = airship.Mass;
            double airMaxLift = airship.MostLift;
            double airUseful = Math.Max(1.0, airMaxLift - airEmpty);
            // Measure steady hover thermal loss at full useful load (airship carrying its max payload = LossWatts at needed ΔT)
            double airSteadyWatts = airship.Bags.Sum(g => g.LossPerDegree * Math.Min(100.0, (airMaxLift / Math.Max(0.1, g.LiftPerDegreeKg)) * (g.Volume / Math.Max(1.0, airship.Bags.Sum(x => x.Volume)))));
            double airWattsPerPayloadTonne = airSteadyWatts / (airUseful / 1000.0);
            double airRadius = airship.Body.BoundingRadius;

            // Test airship headwind authority in 12 m/s headwind!
            LaunchAirborne(airship);
            Blow(_ => new Vec3d(-12.0, 0, 0));
            airship.SetSteam(1.0);
            Run(12.0, () => Keep(airship));
            double airHeadwindSpeed = airship.Body.LinearVelocity.X;
            Blow(_ => new Vec3d());
            Clear(); yield return 0.1;

            var heli = BuildSingleRotorHeli(new Vec3d(h.O.X + 60, groundY + 18, h.O.Z + 45));
            LaunchAirborne(heli);
            Run(6.0, () => Keep(heli));
            double heliEmpty = heli.Mass;
            double heliMaxLift = heli.MostRaised;
            double heliUseful = Math.Max(1.0, heliMaxLift - heliEmpty);
            // Helicopter thermal fuel rate at max hover load (100% engine power / 12% wood-fired steam thermal efficiency)
            double heliFullThermalWatts = 112e3 / 0.12;
            double heliWattsPerPayloadTonne = heliFullThermalWatts / (heliUseful / 1000.0);
            double heliRadius = heli.Body.BoundingRadius;

            // Test helicopter headwind authority in the exact same 12 m/s headwind!
            Blow(_ => new Vec3d(-12.0, 0, 0));
            heli.CyclicPitch = 1.0;
            Run(12.0, () => Keep(heli));
            double heliHeadwindSpeed = heli.Body.LinearVelocity.X;
            Blow(_ => new Vec3d());

            double payloadRatio = airUseful / heliUseful;
            double endurancePerTonneRatio = heliWattsPerPayloadTonne / Math.Max(1.0, airWattsPerPayloadTonne);
            double footprintRatio = airRadius / Math.Max(1.0, heliRadius);

            Check("role balance gate: hot-air freighter achieves >= 3x useful payload & >= 3x hover fuel efficiency/t, while helicopter beats airship in 12 m/s headwind & tight footprint",
                payloadRatio >= 3.0 && endurancePerTonneRatio >= 3.0 && heliHeadwindSpeed > Math.Max(4.0, airHeadwindSpeed * 2.0) && footprintRatio >= 2.0,
                $"payload=(air {airUseful:0}kg vs heli {heliUseful:0}kg, {payloadRatio:0.0}x), fuelEff/t=(air {airWattsPerPayloadTonne / 1000:0}kW/t vs heli {heliWattsPerPayloadTonne / 1000:0}kW/t, {endurancePerTonneRatio:0.0}x), 12m/s headwind=(heli {heliHeadwindSpeed:0.0} vs air {airHeadwindSpeed:0.0}b/s), radius=(air {airRadius:0.0} vs heli {heliRadius:0.0}b, {footprintRatio:0.0}x)");
            Clear(); yield return 0.1;
        }

        /// <summary>Server performance benchmark (`hlp`): 20 active flying helicopters simultaneously strictly &lt; 0.50 ms/tick.</summary>
        IEnumerable<double> HeliPerfTests()
        {
            Clear(); Room(); Calm();
            yield return 0.2;
            var ba = sapi.World.BlockAccessor;
            int groundY = ba.GetTerrainMapheightAt(At(60, 45));

            // In land that is not loaded a ship is held still, and its rotor stops.
            bool there = false; sapi.WorldManager.LoadChunkColumnPriority((h.O.X - 10) >> 5, (h.O.Z - 70) >> 5, (h.O.X + 150) >> 5, (h.O.Z + 70) >> 5, new Vintagestory.API.Server.ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => there = true });
            for (int i = 0; i < 600 && !there; i++) yield return .1;

            var fleet = new List<Ship>(20);
            for (int i = 0; i < 20; i++)
            {
                int row = i / 5, col = i % 5;
                // Stagger column altitudes by 8 blocks so opposing-cruise test helicopters never collide mid-air!
                var pos = new Vec3d(h.O.X + 20 + col * 24, groundY + 35 + row * 16 + (col % 2) * 8, h.O.Z - 40 + row * 24);
                var heli = BuildSingleRotorHeli(pos);
                heli.Climb = 1;
                heli.CyclicPitch = (i % 2 == 0) ? 0.35 : -0.20;
                heli.Pedal = (i % 3 == 0) ? 0.25 : 0.0;
                fleet.Add(heli);
            }
            Run(0.15);
            foreach (var hShip in fleet) hShip.Climb = 0;
            // Warm up all 20 helicopters so rotor specs, TPP states, and JIT are hot
            Run(3.0);

            var times = new List<double>(120);
            var sw = new Stopwatch();
            for (int step = 0; step < 120; step++)
            {
                sw.Restart();
                for (int i = 0; i < fleet.Count; i++)
                    fleet[i].Work(0.025, sapi);
                sw.Stop();
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            double trimMean = times.Skip(10).Take(100).Average();
            double median = times[times.Count / 2];
            double p90 = times[(int)(times.Count * 0.90)];
            bool allFinite = fleet.All(s => double.IsFinite(s.Body.Position.X) && double.IsFinite(s.Body.Position.Y) && double.IsFinite(s.HeliRpmFrac)); var slowest = fleet.OrderBy(s => s.HeliRpmFrac).First();

            Check("20 simultaneous flying helicopters (flapping + gyro + tail rotors + governor) stay strictly < 0.50 ms/tick",
                fleet.Count == 20 && allFinite && slowest.HeliRpmFrac > .5 && trimMean < 0.50,
                $"fleet=20, trimMean={trimMean:0.000}ms/tick ({trimMean / 20:0.000}ms/heli), med={median:0.000}ms, p90={p90:0.000}ms, allFinite={allFinite}, slowest rotor {slowest.HeliRpmFrac:0%} (number {fleet.IndexOf(slowest)}, {fleet.Count(s => s.HeliRpmFrac <= .5)} below half), {slowest.Body.BlockCount} of {fleet.Max(s => s.Body.BlockCount)} blocks, {slowest.SwashRotors.Sum(r => r.BladeCount)} blades, {(slowest.Body.OnGround ? "on the ground" : "in the air")}");
            Clear(); yield return 0.1;
        }

        /// <summary>Helicopter restart persistence (`hlr` before): save Chinook with revgear 2:1 and Manual mode in flight.</summary>
        IEnumerable<double> BeforeHeliRestart()
        {
            Clear(); Room(); Calm();
            yield return 0.2;
            int groundY = sapi.World.BlockAccessor.GetTerrainMapheightAt(At(60, 45));
            var ch = BuildChinookHeli(new Vec3d(h.O.X + 55, groundY + 14, h.O.Z + 45), withSling: true);
            var rgCell = ch.Body.GetBlockPositions().First(p => ch.Body.GetBlockCode(p.X, p.Y, p.Z)?.StartsWith("horizonshulls:revgear-") == true);
            var who = Person("heli-mech", 99029);
            var rgW = ch.Body.LocalToWorld(new Vec3d(rgCell.X + 0.5, rgCell.Y + 0.5, rgCell.Z + 0.5));
            who.Body.Pos.SetPos(rgW.X, rgW.Y, rgW.Z);
            yard.Use(who.Player, ch, rgCell, sneak: true); // cycles ratio 1:1 (2) -> 2:1 (3) aboard and refreshes drive!
            ch.SetHeliManual(true);
            LaunchAirborne(ch);
            Run(6.5);
            string saved = FormattableString.Invariant($"{ch.Body.Id:N};{(int)ch.HelicopterLayout};{(ch.HeliManual ? 1 : 0)};{rgCell.X};{rgCell.Y};{rgCell.Z};{ch.Body.Position.Y:0.00}");
            sapi.WorldManager.SaveGame.StoreData("hulls.hlr", System.Text.Encoding.UTF8.GetBytes(saved));
            Log($"BEFORE HELI RESTART layout={ch.HelicopterLayout} manual={ch.HeliManual} rpm={ch.HeliRpmFrac * 100:0}%");
            yield return 0.2;
        }

        /// <summary>Helicopter restart persistence (`hlrb` after): verify layout, Manual mode, revgear NBT, and stable flight survive restart.</summary>
        IEnumerable<double> AfterHeliRestart()
        {
            Calm();
            yield return 1.0;
            byte[] raw = sapi.WorldManager.SaveGame.GetData("hulls.hlr");
            if (raw == null) { Check("heli restart state present", false, $"missing hulls.hlr"); yield break; }
            var p = System.Text.Encoding.UTF8.GetString(raw).Split(';');
            var id = Guid.Parse(p[0]);
            var expectLayout = (HeliLayout)int.Parse(p[1], CultureInfo.InvariantCulture);
            bool expectManual = p[2] == "1";
            int rx = int.Parse(p[3], CultureInfo.InvariantCulture), ry = int.Parse(p[4], CultureInfo.InvariantCulture), rz = int.Parse(p[5], CultureInfo.InvariantCulture);

            var b = atlas.GetBody(id);
            var s = b == null ? null : yard.Get(b.Id);
            if (s == null) { Check("helicopter restored after restart", false, $"missing {id:N}"); yield break; }
            double was = double.Parse(p[6], CultureInfo.InvariantCulture), least = b.Position.Y, slowest = 9; Run(6.5, () => { least = Math.Min(least, b.Position.Y); slowest = Math.Min(slowest, s.HeliRpmFrac); });
            Check("her rotor turns on over a restart, so she does not drop", slowest > .6 && least > was - 1.5, $"never slower than {slowest * 100:0}%, at most {was - least:0.0} blocks lower than before");
            BlockEntityRevGear.ReadConfig(b.GetBlockEntityData(rx, ry, rz), out var modeAfter, out int ratioAfter);
            Check("helicopter layout, Manual mode, revgear config, and stable flight survive server restart",
                s.HelicopterLayout == expectLayout && s.HeliManual == expectManual && s.Flying
                && modeAfter == RevGearMode.Straight && ratioAfter == 3 && double.IsFinite(b.Position.Y) && s.HeliRpmFrac > 0.7,
                $"layout={s.HelicopterLayout}/{expectLayout}, manual={s.HeliManual}/{expectManual}, flying={s.Flying}, revgear={modeAfter}/{ratioAfter}, rpm={s.HeliRpmFrac * 100:0}%");
            Clear(); yield return 0.1;
        }
    }
}
