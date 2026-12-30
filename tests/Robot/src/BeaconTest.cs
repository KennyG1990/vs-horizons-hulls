using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// End-to-end verification of vs-horizons-hulls#17 (Navigation Beacon, Receiver, VOR radial/CDI/TO-FROM,
        /// unloaded-base 1,500-block homing flight, privacy isolation, windmill power loss, moving beacons, and 100-beacon perf budget).
        /// </summary>
        IEnumerable<double> BeaconTests()
        {
            Clear(); Room(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            double seaY = sapi.World.SeaLevel;

            Ship MakeNavShip(string name, Vec3d pos, bool withReceiver = true)
            {
                var body = atlas.CreateBody(name, pos);
                for (int x = -2; x <= 2; x++)
                    for (int z = -1; z <= 1; z++)
                        body.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
                body.SetBlock(1, 1, 0, "horizonshulls:helm-east");
                body.SetBlock(0, 1, 0, "horizonshulls:capstan");
                if (withReceiver) body.SetBlock(1, 1, 1, "horizonshulls:receiver-north");
                body.SetTag(Ship.BowTag, "east");
                body.SetTag(Ship.FlyingTag, "1");
                body.IsAnchored = true;
                var s = yard.Get(body.Id);
                s.Work(.025, sapi);
                return s;
            }

            // Clean any leftover beacons before starting
            foreach (var r in yard.Beacons.All.ToList()) yard.Beacons.Remove(r.Id);

            // ------------------------------------------------------------ 1. Bearing accuracy (< 2 deg, target < 0.2 deg), VOR CDI & TO/FROM, and radio horizon elevation range
            {
                var bid = Guid.NewGuid();
                double bx = h.O.X + 45.5, by = seaY + 2.0, bz = h.O.Z + 0.5;
                yard.Beacons.UpsertStatic(bid, new BlockPos((int)Math.Floor(bx), (int)Math.Floor(by), (int)Math.Floor(bz), 0),
                    "Compass Check", "", null, isPublic: true, powered: true);

                var ship = MakeNavShip("nav-acc", new Vec3d(bx, seaY + 25, bz - 500));
                ship.SetNav(bid, vorMode: false, courseDeg: 0, lastName: "Compass Check");

                double worstErr = 0;
                for (int deg = 0; deg < 360; deg += 45)
                {
                    // Place ship at bearing `deg + 180` from beacon so true bearing FROM ship TO beacon is `deg`.
                    double rad = deg * GameMath.DEG2RAD;
                    double sx = bx - Math.Sin(rad) * 500.0;
                    double sz = bz + Math.Cos(rad) * 500.0;
                    ship.Body.SetPose(new Vec3d(sx, seaY + 25, sz), new AtlasQuatD(0, 0, 0, 1));
                    var nav = yard.Beacons.EvaluateNav(ship, "tester", null, seaY);
                    double err = Math.Abs(BeaconMath.WrapDeg(nav.BearingDeg - deg));
                    if (nav.State != BeaconSignalState.Locked) err = 999;
                    if (err > worstErr) worstErr = err;
                }

                // VOR course 270 deg (arriving from East along Westward line)
                ship.SetNav(bid, vorMode: true, courseDeg: 270.0, lastName: "Compass Check");
                ship.Body.SetPose(new Vec3d(bx + 500, seaY + 25, bz), new AtlasQuatD(0, 0, 0, 1));
                var vorCenter = yard.Beacons.EvaluateNav(ship, "tester", null, seaY); // directly east -> TO, cdi=0
                ship.Body.SetPose(new Vec3d(bx + 500, seaY + 25, bz - 45), new AtlasQuatD(0, 0, 0, 1));
                var vorNorth = yard.Beacons.EvaluateNav(ship, "tester", null, seaY); // north of line heading west -> line is to LEFT -> cdi < 0, TO
                ship.Body.SetPose(new Vec3d(bx + 500, seaY + 25, bz + 45), new AtlasQuatD(0, 0, 0, 1));
                var vorSouth = yard.Beacons.EvaluateNav(ship, "tester", null, seaY); // south of line heading west -> line is to RIGHT -> cdi > 0, TO
                ship.Body.SetPose(new Vec3d(bx - 500, seaY + 25, bz), new AtlasQuatD(0, 0, 0, 1));
                var vorPast = yard.Beacons.EvaluateNav(ship, "tester", null, seaY); // passed west of beacon -> FROM, cdi=0
                ship.Body.SetPose(new Vec3d(bx - 500, seaY + 25, bz - 45), new AtlasQuatD(0, 0, 0, 1));
                var vorPastNorth = yard.Beacons.EvaluateNav(ship, "tester", null, seaY); // west & north of 270 deg course -> course line is to LEFT -> cdi < 0, FROM
                ship.Body.SetPose(new Vec3d(bx - 500, seaY + 25, bz + 45), new AtlasQuatD(0, 0, 0, 1));
                var vorPastSouth = yard.Beacons.EvaluateNav(ship, "tester", null, seaY); // west & south of 270 deg course -> course line is to RIGHT -> cdi > 0, FROM

                // Radio horizon range: ground=2000 b; at 2,200 b at seaY -> OutOfRange; climb 50 b higher -> Locked!
                double rGround = BeaconMath.MaxRange(seaY, seaY, seaY);
                double rHigh = BeaconMath.MaxRange(seaY + 36, seaY + 64, seaY);
                ship.Body.SetPose(new Vec3d(bx + 2500, seaY, bz), new AtlasQuatD(0, 0, 0, 1));
                var navLowFar = yard.Beacons.EvaluateNav(ship, "tester", null, seaY);
                ship.Body.SetPose(new Vec3d(bx + 2500, seaY + 36, bz), new AtlasQuatD(0, 0, 0, 1));
                var navHighFar = yard.Beacons.EvaluateNav(ship, "tester", null, seaY);

                Check("beacon marker is within 2 deg of true bearing, VOR CDI & TO/FROM match geometry, and altitude extends radio range",
                    worstErr < 0.2
                    && vorCenter.State == BeaconSignalState.Locked && vorCenter.ToFrom == 1 && Math.Abs(vorCenter.Cdi) < 0.02
                    && vorNorth.ToFrom == 1 && vorNorth.Cdi < -0.4
                    && vorSouth.ToFrom == 1 && vorSouth.Cdi > 0.4
                    && vorPast.ToFrom == -1 && Math.Abs(vorPast.Cdi) < 0.02
                    && vorPastNorth.ToFrom == -1 && vorPastNorth.Cdi < -0.4
                    && vorPastSouth.ToFrom == -1 && vorPastSouth.Cdi > 0.4
                    && Math.Abs(rGround - 2000.0) < 0.1 && rHigh > 4000.0
                    && navLowFar.State == BeaconSignalState.OutOfRange && navHighFar.State == BeaconSignalState.Locked,
                    $"worstErr={worstErr:0.000}deg, vorCenter=(tf={vorCenter.ToFrom},cdi={vorCenter.Cdi:0.00}), vorN={vorNorth.Cdi:0.00}, vorS={vorSouth.Cdi:0.00}, vorPast=(tf={vorPast.ToFrom},cdi={vorPast.Cdi:0.00},N={vorPastNorth.Cdi:0.00},S={vorPastSouth.Cdi:0.00}), range={rGround:0}/{rHigh:0}, farLow={navLowFar.State}, farHigh={navHighFar.State}");
                yard.Beacons.Remove(bid);
                Clear();
            }

            // ------------------------------------------------------------ 2. Real windmill drives beacon; stopping windmill drops needle with clear reason
            {
                var millBase = new BlockPos(h.O.X + 40, h.Surface + 6, h.O.Z - 18, 0);
                var axleTop = millBase.UpCopy(1);
                var millPos = millBase.UpCopy(2);
                var midAxle = millBase.AddCopy(1, 0, 0);
                var farGear = millBase.AddCopy(2, 0, 0);
                var beaconPos = farGear.UpCopy(1);

                // Clear space for windmill sails
                for (int dx = -6; dx <= 8; dx++)
                    for (int dy = -2; dy <= 10; dy++)
                        for (int dz = -6; dz <= 6; dz++)
                            ba.SetBlock(0, millBase.AddCopy(dx, dy, dz));
                yield return .1;

                // Build shaft line: MillHead -> woodenaxle-ud -> angledgears-eu -> woodenaxle-we -> angledgears-wu -> Beacon (bottom port)
                ba.SetBlock(h.Id("game:angledgears-eu"), millBase);
                ba.SetBlock(h.Id("game:woodenaxle-ud"), axleTop);
                ba.SetBlock(h.Id("game:woodenaxle-we"), midAxle);
                ba.SetBlock(h.Id("game:angledgears-wu"), farGear);

                // Place MillHead and add 4 sets of sails
                var mhBlk = sapi.World.GetBlock(new AssetLocation("horizonshulls:millhead"));
                string fail = "";
                mhBlk.TryPlaceBlock(sapi.World, null, new ItemStack(mhBlk), new BlockSelection { Position = millPos, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref fail);
                var mhBe = ba.GetBlockEntity(millPos)?.GetBehavior<MillHead>();
                var who = Person("mill-wright", 990171);
                var sailItem = sapi.World.GetItem(new AssetLocation("game:sail"));
                for (int s = 0; s < 4; s++)
                {
                    who.Player.InventoryManager.ActiveHotbarSlot.Itemstack = new ItemStack(sailItem, 4);
                    mhBe?.AddSails(who.Player);
                }

                // Place Beacon on top of angledgears-wu
                var bcnBlk = sapi.World.GetBlock(new AssetLocation("horizonshulls:beacon"));
                bcnBlk.TryPlaceBlock(sapi.World, who.Player, new ItemStack(bcnBlk), new BlockSelection { Position = beaconPos, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref fail);
                var bcnBe = ba.GetBlockEntity(beaconPos) as BlockEntityBeacon;
                bcnBe?.Configure("Home Windmill", isPublic: false);

                // Blow strong wind so windmill spins and PollPower (250 ms listener) transitions BeaconRegistry ON naturally (no manual SyncStatic!)
                Blow(_ => new Vec3d(8.0, 0, 0));
                bool poweredOn = false;
                double peakRpm = 0;
                for (int t = 0; t < 40 && !poweredOn; t++)
                {
                    yield return .25;
                    if (bcnBe?.Power != null) peakRpm = Math.Max(peakRpm, bcnBe.Power.Rpm);
                    if (bcnBe != null && yard.Beacons.TryGet(bcnBe.BeaconId, out var recOn) && recOn.Powered)
                        poweredOn = true;
                }

                var ship = MakeNavShip("nav-mill", new Vec3d(h.O.X + 80, h.Surface + 25, h.O.Z + 120));
                ship.SetNav(bcnBe.BeaconId, vorMode: false, courseDeg: 0, lastName: "Home Windmill");
                var navRunning = yard.Beacons.EvaluateNav(ship, who.Player.PlayerUID, null, seaY);

                // Stop the windmill (calm wind & disconnect axle) -> PollPower MUST naturally transition BeaconRegistry OFF!
                Blow(_ => new Vec3d());
                ba.SetBlock(0, midAxle);
                bool droppedOff = false;
                for (int t = 0; t < 30 && !droppedOff; t++)
                {
                    yield return .25;
                    if (yard.Beacons.TryGet(bcnBe.BeaconId, out var recOff) && !recOff.Powered)
                        droppedOff = true;
                }
                var navStopped = yard.Beacons.EvaluateNav(ship, who.Player.PlayerUID, null, seaY);
                var dropStatus = new HelmStatus { HasReceiver = true, NavState = (int)navStopped.State, NavName = navStopped.Name };
                string dropMsg = HelmClient.NavLine(dropStatus);

                // Non-player block removal (ba.SetBlock(0)) triggers OnBlockRemoved -> immediate removal from BeaconRegistry!
                ba.SetBlock(0, beaconPos);
                var navBroken = yard.Beacons.EvaluateNav(ship, who.Player.PlayerUID, null, seaY);
                string brokenMsg = HelmClient.NavLine(new HelmStatus { HasReceiver = true, NavState = (int)navBroken.State, NavName = navBroken.Name });

                // Clean up windmill shaft blocks
                foreach (var p in new[] { beaconPos, farGear, midAxle, millPos, axleTop, millBase }) ba.SetBlock(0, p);

                Check("windmill turns beacon on, stopping drops needle with power reason, and breaking removes beacon",
                    poweredOn && navRunning.State == BeaconSignalState.Locked && double.IsFinite(navRunning.BearingDeg)
                    && droppedOff && navStopped.State == BeaconSignalState.Unpowered && double.IsNaN(navStopped.BearingDeg)
                    && dropMsg.ToLowerInvariant().Contains("no power")
                    && navBroken.State == BeaconSignalState.Removed && brokenMsg.ToLowerInvariant().Contains("gone"),
                    $"on={poweredOn} (rpm={peakRpm:0.0}), runState={navRunning.State}, off={droppedOff}, stopState={navStopped.State}, dropMsg='{dropMsg}', broken={navBroken.State} ('{brokenMsg}')");
                Clear();
            }

            // ------------------------------------------------------------ 3. Privacy isolation, no UI/packet/removed-name leaks, and CanEdit enforcement when rec == null
            {
                var bid = Guid.NewGuid();
                var bPos = new BlockPos(h.O.X + 45, h.Surface + 12, h.O.Z, 0);
                yard.Beacons.UpsertStatic(bid, bPos, "Secret Base", "owner-uid-1", new[] { 42 }, isPublic: false, powered: true);

                var ship = MakeNavShip("nav-priv", new Vec3d(h.O.X + 45, h.Surface + 25, h.O.Z + 300));
                ship.SetNav(bid, vorMode: false, courseDeg: 0, lastName: "Secret Base", lastPublic: false, lastOwnerUid: "owner-uid-1", lastGroups: new[] { 42 });

                var ownerNav = yard.Beacons.EvaluateNav(ship, "owner-uid-1", Array.Empty<int>(), seaY);
                var groupNav = yard.Beacons.EvaluateNav(ship, "ally-uid-2", new[] { 42 }, seaY);
                var strangerNav = yard.Beacons.EvaluateNav(ship, "stranger-uid-3", new[] { 99 }, seaY);
                var strangerList = yard.Beacons.ListAudible(ship, "stranger-uid-3", new[] { 99 }, seaY);

                // 3a. ListAudible sentinel (-1) & pinned-at-index-0 check for unpowered and out-of-range selected beacons (C1a, m1)
                yard.Beacons.UpsertStatic(bid, bPos, "Secret Base", "owner-uid-1", new[] { 42 }, isPublic: false, powered: false);
                var unpowList = yard.Beacons.ListAudible(ship, "owner-uid-1", Array.Empty<int>(), seaY);
                bool unpowSafe = unpowList.Count == 1 && unpowList[0].Distance == -1 && unpowList[0].Bearing == -1 && !unpowList[0].Powered && unpowList[0].State == (int)BeaconSignalState.Unpowered;

                // Add 10 closer public beacons + move selected beacon out of range -> selected beacon MUST be pinned at index 0 with Distance=-1, Bearing=-1, State=OutOfRange!
                var extraIds = new List<Guid>();
                for (int k = 0; k < 10; k++)
                {
                    var eid = Guid.NewGuid(); extraIds.Add(eid);
                    yard.Beacons.UpsertStatic(eid, new BlockPos(h.O.X + 45 + k * 5, h.Surface + 12, h.O.Z + 280, 0), $"Near-{k}", "", null, isPublic: true, powered: true);
                }
                yard.Beacons.UpsertStatic(bid, new BlockPos(h.O.X + 45, h.Surface + 2, h.O.Z + 5000, 0), "Secret Base", "owner-uid-1", new[] { 42 }, isPublic: false, powered: true);
                var rangeList = yard.Beacons.ListAudible(ship, "owner-uid-1", Array.Empty<int>(), seaY);
                bool rangeSafe = rangeList.Count == 11 && rangeList[0].BeaconId == bid.ToString("N") && rangeList[0].Distance == -1 && rangeList[0].Bearing == -1 && rangeList[0].State == (int)BeaconSignalState.OutOfRange;
                foreach (var eid in extraIds) yard.Beacons.Remove(eid);

                // 3b. Forged HandleTuneReceiver packet checks (C1b): out-of-reach, self-hull, unpowered, out-of-range, private
                var ownerP = Person("owner-uid-1", 990174);
                var strangerP = Person("stranger-uid-3", 990175);
                var rcvWorld = ship.Body.LocalToWorld(new Vec3d(1.5, 1.5, 1.5));
                var pubGoodId = Guid.NewGuid();
                yard.Beacons.UpsertStatic(pubGoodId, new BlockPos(h.O.X + 45, h.Surface + 12, h.O.Z + 250, 0), "Good Public", "", null, isPublic: true, powered: true);
                var pubOffId = Guid.NewGuid();
                yard.Beacons.UpsertStatic(pubOffId, new BlockPos(h.O.X + 45, h.Surface + 12, h.O.Z + 250, 0), "Off Public", "", null, isPublic: true, powered: false);
                var pubFarId = Guid.NewGuid();
                yard.Beacons.UpsertStatic(pubFarId, new BlockPos(h.O.X + 45, h.Surface + 2, h.O.Z + 4000, 0), "Far Public", "", null, isPublic: true, powered: true);
                var selfBcnId = Guid.NewGuid();
                yard.Beacons.UpsertAboard(selfBcnId, ship.Body.Id, new BlockPos(0, 1, 0, 0), ship.Body.Position, "Self Beacon", "", null, isPublic: true, powered: true);

                ship.SetNav(Guid.Empty, false, 0, "");
                // Out of reach -> rejected
                ownerP.Body.Pos.SetPos(rcvWorld.X + 40, rcvWorld.Y, rcvWorld.Z);
                yard.HandleTuneReceiver(ownerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = pubGoodId.ToString("N"), VorMode = false, CourseDeg = 0 });
                bool rejectFarPlayer = ship.NavBeaconId == Guid.Empty;
                // Now stand next to receiver: reject self-hull, unpowered, out-of-range, private-by-stranger
                ownerP.Body.Pos.SetPos(rcvWorld.X, rcvWorld.Y, rcvWorld.Z);
                strangerP.Body.Pos.SetPos(rcvWorld.X, rcvWorld.Y, rcvWorld.Z);
                yard.HandleTuneReceiver(ownerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = selfBcnId.ToString("N") });
                bool rejectSelfHull = ship.NavBeaconId == Guid.Empty;
                yard.HandleTuneReceiver(ownerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = pubOffId.ToString("N") });
                bool rejectUnpowered = ship.NavBeaconId == Guid.Empty;
                yard.HandleTuneReceiver(ownerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = pubFarId.ToString("N") });
                bool rejectOutOfRange = ship.NavBeaconId == Guid.Empty;
                yard.Beacons.UpsertStatic(bid, bPos, "Secret Base", "owner-uid-1", new[] { 42 }, isPublic: false, powered: true);
                yard.HandleTuneReceiver(strangerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = bid.ToString("N") });
                bool rejectPrivate = ship.NavBeaconId == Guid.Empty;
                // The same stranger is in the group of the beacon now. While anybody can join that group, it opens nothing.
                var every = sapi.Groups.PlayerGroupsById; every.TryGetValue(42, out var was42); strangerP.Group = 42;
                bool Tunes(string policy) { every[42] = new PlayerGroup { Uid = 42, Name = "market", JoinPolicy = policy }; ship.SetNav(Guid.Empty, false, 0, ""); yard.HandleTuneReceiver(strangerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = bid.ToString("N") }); bool got = ship.NavBeaconId == bid; ship.SetNav(Guid.Empty, false, 0, ""); return got; }
                bool market = Tunes("everyone"), crew = Tunes("inviteonly"); if (was42 == null) every.Remove(42); else every[42] = was42; strangerP.Group = 0;
                Check("a group that anybody can join opens no private beacon, the same group by invitation does", !market && crew, $"open to all {market}, by invitation {crew}");
                // Valid tune by owner works and stores private metadata
                yard.HandleTuneReceiver(ownerP.Player, new TuneReceiver { ShipId = ship.Body.Id.ToString(), TunedId = bid.ToString("N") });
                bool acceptOwnerTune = ship.NavBeaconId == bid;
                // 3c. Broken private beacon MUST NOT leak NavLastName to stranger (C1c)
                yard.Beacons.Remove(bid);
                var brokenStrangerNav = yard.Beacons.EvaluateNav(ship, "stranger-uid-3", new[] { 99 }, seaY);
                var brokenOwnerNav = yard.Beacons.EvaluateNav(ship, "owner-uid-1", Array.Empty<int>(), seaY);
                string anonPrivMsg = HelmClient.NavLine(new HelmStatus { HasReceiver = true, NavState = (int)brokenStrangerNav.State, NavName = brokenStrangerNav.Name });
                bool noRemovedLeak = brokenStrangerNav.State == BeaconSignalState.Private && brokenStrangerNav.Name == "" && !anonPrivMsg.Contains("Secret Base") && brokenOwnerNav.State == BeaconSignalState.Removed && brokenOwnerNav.Name == "Secret Base";

                // 3d. HandleBeaconConfig MUST reject non-owner even when rec == null (C2)
                var cfgPos = new BlockPos(h.O.X + 46, h.Surface + 4, h.O.Z + 6, 0);
                ba.SetBlock(0, cfgPos);
                var bcnBlk3 = sapi.World.GetBlock(new AssetLocation("horizonshulls:beacon"));
                string f3 = "";
                bcnBlk3.TryPlaceBlock(sapi.World, ownerP.Player, new ItemStack(bcnBlk3), new BlockSelection { Position = cfgPos, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref f3);
                var cfgBe = ba.GetBlockEntity(cfgPos) as BlockEntityBeacon;
                cfgBe?.Configure("Owner Only", isPublic: false);
                yard.Beacons.Remove(cfgBe.BeaconId); // force rec == null in BeaconRegistry!
                strangerP.Body.Pos.SetPos(cfgPos.X + .5, cfgPos.Y + .5, cfgPos.Z + 1.5);
                yard.HandleBeaconConfig(strangerP.Player, new UpdateBeaconConfig { BeaconId = cfgBe.BeaconId.ToString("N"), ShipId = "", X = cfgPos.X, Y = cfgPos.InternalY, Z = cfgPos.Z, Name = "Hacked", IsPublic = true });
                bool blockedNullRecEdit = cfgBe.BeaconName == "Owner Only" && !cfgBe.IsPublic;
                ba.SetBlock(0, cfgPos);

                // 3e. Clean up helper test beacons, then open to all players -> stranger now hears it
                foreach (var rem in new[] { pubGoodId, pubOffId, pubFarId, selfBcnId }) yard.Beacons.Remove(rem);
                yard.Beacons.UpsertStatic(bid, bPos, "Public Harbour", "owner-uid-1", new[] { 42 }, isPublic: true, powered: true);
                ship.SetNav(bid, false, 0, "Public Harbour", true, "owner-uid-1", new[] { 42 });
                var strangerPublicNav = yard.Beacons.EvaluateNav(ship, "stranger-uid-3", new[] { 99 }, seaY);
                var strangerPublicList = yard.Beacons.ListAudible(ship, "stranger-uid-3", new[] { 99 }, seaY);

                yard.Beacons.Remove(bid);

                Check("private beacon isolation, zero ListAudible/Removed leaks, forged TuneReceiver rejections, and CanEdit with rec==null all hold",
                    ownerNav.State == BeaconSignalState.Locked
                    && groupNav.State == BeaconSignalState.Locked
                    && strangerNav.State == BeaconSignalState.Private && double.IsNaN(strangerNav.BearingDeg) && strangerNav.Name == "" && strangerList.Count == 0
                    && unpowSafe && rangeSafe
                    && rejectFarPlayer && rejectSelfHull && rejectUnpowered && rejectOutOfRange && rejectPrivate && acceptOwnerTune
                    && noRemovedLeak && blockedNullRecEdit
                    && strangerPublicNav.State == BeaconSignalState.Locked && strangerPublicNav.Name == "Public Harbour" && strangerPublicList.Count == 1,
                    $"owner={ownerNav.State}, grp={groupNav.State}, str={strangerNav.State}, unpowSafe={unpowSafe}, rangeSafe={rangeSafe}, rej=({rejectFarPlayer},{rejectSelfHull},{rejectUnpowered},{rejectOutOfRange},{rejectPrivate}), noRemLeak={noRemovedLeak} ('{anonPrivMsg}'), nullRecBlock={blockedNullRecEdit}, pub={strangerPublicNav.State}");
                Clear();
            }

            // ------------------------------------------------------------ 4. Unloaded base persistence + 1,500-block homing flight landing within 30 blocks
            {
                // 4a. Unloaded chunk persistence check: beacon 1,500 b away in a guaranteed-unloaded chunk survives Save -> Load -> StepBeacons!
                var unloadedBid = Guid.NewGuid();
                var unloadedPos = new BlockPos(h.O.X + 1545, h.Surface + 18, h.O.Z, 0);
                bool chunkIsUnloaded = ba.GetChunkAtBlockPos(unloadedPos) == null;
                yard.Beacons.UpsertStatic(unloadedBid, unloadedPos, "Unloaded Outpost", "", null, isPublic: true, powered: true);
                yard.Beacons.Save();
                yard.Beacons.Load();
                yard.StepBeacons();
                var probeShip = MakeNavShip("nav-unloaded", new Vec3d(h.O.X + 45, h.Surface + 24, h.O.Z));
                probeShip.SetNav(unloadedBid, vorMode: false, courseDeg: 0, lastName: "Unloaded Outpost");
                var unloadedNav = yard.Beacons.EvaluateNav(probeShip, "pilot", null, seaY);
                bool unloadedPersisted = chunkIsUnloaded && unloadedNav.State == BeaconSignalState.Locked && Math.Abs(unloadedNav.Distance - 1500.0) < 5.0 && Math.Abs(BeaconMath.WrapDeg(unloadedNav.BearingDeg - 90.0)) < 0.5;
                yard.Beacons.Remove(unloadedBid);
                Clear();

                // 4b. Real airship 1,500+ blocks out navigates home purely by the beacon needle in a crosswind and lands within 30 blocks!
                // Build a real windmill-powered home beacon tower on the harbour shore at homePos (far enough from landing water so ship lands safely right beside it).
                var millBase4 = new BlockPos(h.O.X + 43, h.Surface + 6, h.O.Z - 14, 0);
                var axleTop4 = millBase4.UpCopy(1);
                var millPos4 = millBase4.UpCopy(2);
                var midAxle4 = millBase4.AddCopy(1, 0, 0);
                var farGear4 = millBase4.AddCopy(2, 0, 0);
                var homePos = farGear4.UpCopy(1); // (h.O.X + 45, h.Surface + 7, h.O.Z - 14)
                for (int dx = -6; dx <= 8; dx++)
                    for (int dy = -2; dy <= 10; dy++)
                        for (int dz = -6; dz <= 6; dz++)
                            ba.SetBlock(0, millBase4.AddCopy(dx, dy, dz));
                yield return .1;
                ba.SetBlock(h.Id("game:angledgears-eu"), millBase4);
                ba.SetBlock(h.Id("game:woodenaxle-ud"), axleTop4);
                ba.SetBlock(h.Id("game:woodenaxle-we"), midAxle4);
                ba.SetBlock(h.Id("game:angledgears-wu"), farGear4);
                string fail4 = "";
                var mhBlk4 = sapi.World.GetBlock(new AssetLocation("horizonshulls:millhead"));
                mhBlk4.TryPlaceBlock(sapi.World, null, new ItemStack(mhBlk4), new BlockSelection { Position = millPos4, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref fail4);
                var mhBe4 = ba.GetBlockEntity(millPos4)?.GetBehavior<MillHead>();
                var pilot4 = Person("home-pilot", 990173);
                var sail4 = sapi.World.GetItem(new AssetLocation("game:sail"));
                for (int s = 0; s < 4; s++) { pilot4.Player.InventoryManager.ActiveHotbarSlot.Itemstack = new ItemStack(sail4, 4); mhBe4?.AddSails(pilot4.Player); }
                var bcnBlk4 = sapi.World.GetBlock(new AssetLocation("horizonshulls:beacon"));
                bcnBlk4.TryPlaceBlock(sapi.World, pilot4.Player, new ItemStack(bcnBlk4), new BlockSelection { Position = homePos, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref fail4);
                var homeBe = ba.GetBlockEntity(homePos) as BlockEntityBeacon;
                homeBe?.Configure("Home Base", isPublic: true);

                // Steady crosswind (2.2 b/s) that both powers the home windmill AND pushes the airship off course!
                Blow(_ => new Vec3d(0, 0, 2.2));
                for (int t = 0; t < 40 && !(homeBe?.Power?.IsPowered == true); t++) yield return .2;
                homeBe?.SyncStatic(homeBe.Power?.IsPowered == true, force: true);
                var homeBid = homeBe.BeaconId;

                var flyer = Flyer(45, h.Surface, 0);
                flyer.Body.SetBlock(3, 1, 1, "horizonshulls:receiver-north");
                flyer.Work(.025, sapi);
                flyer.SetNav(homeBid, vorMode: false, courseDeg: 0, lastName: "Home Base");
                // Also verify NavTag persistence round-trip via Ship.From
                var reloadedNavShip = Ship.From(flyer.Body, atlas, sapi);
                bool navTagPersisted = reloadedNavShip != null && reloadedNavShip.NavBeaconId == homeBid;
                Up(flyer, 22);
                // Place the airborne ship 1,515+ blocks away from home (heading east with crosswind)
                Place(flyer.Body, new Vec3d(homePos.X - 1500.0, flyer.Body.Position.Y, homePos.Z + 220.0));
                flyer.Body.LinearVelocity = new Vec3d(4.0, 0, 0);

                var startNav = yard.Beacons.EvaluateNav(flyer, "pilot", null, seaY);
                double startDist = startNav.Distance;
                flyer.Man.Hold(Holds.Heading);
                flyer.SetSteam(1.0);

                bool arrived = false; int comes = 0;
                double simElapsed = 0;
                for (int step = 0; step < 650; step++) // up to 650 s of real flight
                {
                    var nav = yard.Beacons.EvaluateNav(flyer, "pilot", null, seaY);
                    if (nav.State != BeaconSignalState.Locked) break;
                    // Purely use nav.BearingDeg & nav.Distance (zero direct access to homePos!): convert compass deg (CW from N) to Ship.Bearing (rad CCW from E).
                    flyer.Man.Heading = Ship.Wrap((90.0 - nav.BearingDeg) * GameMath.DEG2RAD);
                    if (nav.Distance > 110.0) flyer.SetSteam(1.0);
                    else if (nav.Distance > 45.0) flyer.SetSteam(flyer.Speed > 2.4 ? -0.3 : 0.55);
                    else if (nav.Distance > 16.0) flyer.SetSteam(flyer.Speed > 1.4 ? -0.3 : 0.45);
                    else
                    {
                        arrived = true;
                        break;
                    }
                    Run(1.0);
                    simElapsed += 1.0;
                    if (step % 25 == 0) yield return .02;
                }

                // As a pilot would: hold the place in the crosswind, wait until she has come round into it and is back, then descend.
                if (arrived)
                {
                    flyer.Man.Release(Holds.Heading);
                    flyer.Man.Hold(Holds.Place);
                    var hold = flyer.Man.Place.Clone(); double Off() => Math.Sqrt(Math.Pow(flyer.Body.Position.X - hold.X, 2) + Math.Pow(flyer.Body.Position.Z - hold.Z, 2));
                    for (int calm = 0; calm < 20 && comes < 260; comes++) { Run(1); calm = Off() < 8 ? calm + 1 : 0; if (comes % 20 == 0) yield return .02; }
                    flyer.Trim = -1.2;
                    for (int s = 0; s < 160 && flyer.Flying; s++)
                    {
                        Run(0.5);
                        if (s % 20 == 0) yield return .02;
                    }
                    flyer.Man.Release(Holds.Place);
                    flyer.SetSteam(0.0);
                }
                double finalDist = Math.Sqrt(Math.Pow(flyer.Body.Position.X - (homePos.X + 0.5), 2) + Math.Pow(flyer.Body.Position.Z - (homePos.Z + 0.5), 2));

                foreach (var p in new[] { homePos, farGear4, midAxle4, millPos4, axleTop4, millBase4 }) ba.SetBlock(0, p);
                yard.Beacons.Remove(homeBid);

                Check("unloaded base beacon persists at 1,500 b, NavTag persists, and robot airship homes 1,500 b by the needle alone, holds her place in the wind and lands where the needle took her",
                    unloadedPersisted && navTagPersisted && startDist >= 1500.0 && arrived && !flyer.Flying && comes < 260 && finalDist < 26.0,
                    $"unloadedOk={unloadedPersisted} (unloadedChunk={chunkIsUnloaded}, d={unloadedNav.Distance:0}), navTag={navTagPersisted}, startDist={startDist:0}b, arrived={arrived} in {simElapsed:0}s, back over her place after {comes} s, landed={!flyer.Flying}, finalDist={finalDist:0.0}b");
                Blow(_ => new Vec3d());
                Clear();
            }

            // ------------------------------------------------------------ 5. Moving beacon aboard ship: disconnected axle stays off, coupled shaft powers on, CastOff -> Configure -> LayUp persists + Rests()
            {
                var carrier = MakeNavShip("carrier-bcn", new Vec3d(h.O.X + 45, h.Surface + 24, h.O.Z), withReceiver: false);
                // Engine at (0,1,0) outputs WEST to crossgear at (-1,1,0) -> WEST to propeller at (-2,1,0) AND UP to coupled beacon at (-1,2,0)
                carrier.Body.SetBlock(0, 1, 0, "horizonshulls:engine-east");
                carrier.Body.SetBlock(-1, 1, 0, "horizonshulls:crossgear");
                carrier.Body.SetBlock(-2, 1, 0, "horizonshulls:propeller-east");
                carrier.Body.SetBlock(-1, 2, 0, "horizonshulls:beacon");
                // Disconnected axle at (1,0,1) with beacon at (1,1,1) -> MUST stay Unpowered even while engine runs!
                carrier.Body.SetBlock(1, 0, 1, "game:woodenaxle-ud");
                carrier.Body.SetBlock(1, 1, 1, "horizonshulls:beacon");
                carrier.SetSteam(0.8);
                Run(2.0);
                var coupledBe = ba.GetBlockEntity(atlas.LivePos(carrier.Body.Id, -1, 2, 0)) as BlockEntityBeacon;
                var looseBe = ba.GetBlockEntity(atlas.LivePos(carrier.Body.Id, 1, 1, 1)) as BlockEntityBeacon;
                coupledBe?.Configure("Friend Ship", isPublic: true);
                looseBe?.Configure("Loose Axle", isPublic: true);
                yard.StepBeacons();

                var tracker = MakeNavShip("tracker", new Vec3d(h.O.X + 45, h.Surface + 24, h.O.Z + 200));
                tracker.SetNav(looseBe.BeaconId, vorMode: false, courseDeg: 0, lastName: "Loose Axle");
                var looseNav = yard.Beacons.EvaluateNav(tracker, "friend", null, seaY);
                bool disconnectedStaysOff = carrier.ShaftSpeedAt(1, 0, 1, BlockFacing.UP) == 0 && looseNav.State == BeaconSignalState.Unpowered;

                tracker.SetNav(coupledBe.BeaconId, vorMode: false, courseDeg: 0, lastName: "Friend Ship");
                var nav1 = yard.Beacons.EvaluateNav(tracker, "friend", null, seaY); // carrier is due North (0 deg)
                bool coupledTurnsOn = carrier.ShaftSpeedAt(-1, 1, 0, BlockFacing.UP) >= 0.5 && nav1.State == BeaconSignalState.Locked;

                // Move carrier 200 b East and 200 b South -> now directly East (90 deg) of tracker!
                carrier.Body.SetPose(new Vec3d(h.O.X + 245, h.Surface + 24, h.O.Z + 200), new AtlasQuatD(0, 0, 0, 1));
                yard.StepBeacons();
                var nav2 = yard.Beacons.EvaluateNav(tracker, "friend", null, seaY);
                var audible = yard.Beacons.ListAudible(tracker, "friend", null, seaY);
                bool markedMoving = audible.Any(e => e.BeaconId == coupledBe.BeaconId.ToString("N") && e.IsMoving);

                yard.Beacons.Remove(coupledBe.BeaconId);
                yard.Beacons.Remove(looseBe.BeaconId);
                Clear();

                // 5b. Full CastOff -> Configure aboard -> LayUp persistence lifecycle (C3b)
                var skipper = Person("beacon-skipper", 990176);
                int ox = h.O.X + 32, oy = h.Surface, oz = h.O.Z;
                for (int dx = -3; dx <= 6; dx++)
                    for (int dy = -1; dy <= 5; dy++)
                        for (int dz = -3; dz <= 4; dz++)
                            ba.SetBlock(dy <= 0 ? h.Id("game:water-still-7") : 0, new BlockPos(ox + dx, oy + dy, oz + dz, 0));
                for (int x = 0; x < 5; x++)
                    for (int z = 0; z < 3; z++)
                        ba.SetBlock(h.Id("horizonshulls:planking-oak"), new BlockPos(ox + x, oy, oz + z, 0));
                var capPos = new BlockPos(ox + 2, oy + 1, oz + 1, 0);
                ba.SetBlock(h.Id("horizonshulls:capstan"), capPos);
                ba.SetBlock(h.Id("horizonshulls:helm-east"), new BlockPos(ox + 4, oy + 1, oz + 1, 0));
                ba.SetBlock(h.Id("horizonshulls:engine-east"), new BlockPos(ox + 1, oy + 1, oz + 1, 0));
                ba.SetBlock(h.Id("horizonshulls:propeller-east"), new BlockPos(ox, oy + 1, oz + 1, 0));
                var staticBcnPos = new BlockPos(ox + 2, oy + 1, oz, 0);
                var bcnBlk5 = sapi.World.GetBlock(new AssetLocation("horizonshulls:beacon"));
                string f5 = "";
                bcnBlk5.TryPlaceBlock(sapi.World, skipper.Player, new ItemStack(bcnBlk5), new BlockSelection { Position = staticBcnPos, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref f5);
                var beforeBe = ba.GetBlockEntity(staticBcnPos) as BlockEntityBeacon;
                beforeBe?.Configure("Harbour Boat", isPublic: false);
                Guid origId = beforeBe?.BeaconId ?? Guid.Empty;

                bool castOk = yard.CastOff(skipper.Player, capPos, out var boat);
                bool aboardHasOrig = castOk && origId != Guid.Empty && yard.Beacons.TryGet(origId, out var aboardRec) && aboardRec.IsMoving && aboardRec.BodyId == boat.Body.Id;
                bool editedAboard = false;
                if (castOk && boat.BeaconCells.Count == 1)
                {
                    var bc = boat.BeaconCells[0];
                    var bw = boat.Body.LocalToWorld(new Vec3d(bc.X + .5, bc.Y + .5, bc.Z + .5));
                    skipper.Body.Pos.SetPos(bw.X, bw.Y, bw.Z);
                    yard.HandleBeaconConfig(skipper.Player, new UpdateBeaconConfig { BeaconId = origId.ToString("N"), ShipId = boat.Body.Id.ToString(), X = bc.X, Y = bc.Y, Z = bc.Z, Name = "Sea Beacon", IsPublic = true });
                    editedAboard = yard.Beacons.TryGet(origId, out var edRec) && edRec.Name == "Sea Beacon" && edRec.IsPublic;
                }
                if (castOk) { boat.Body.LinearVelocity = new Vec3d(); boat.Body.AngularVelocity = new Vec3d(); }
                bool laidUp = castOk && yard.LayUp(skipper.Player, boat);
                BlockEntityBeacon afterBe = null;
                for (int dx = -4; dx <= 8 && afterBe == null; dx++)
                    for (int dy = 0; dy <= 4 && afterBe == null; dy++)
                        for (int dz = -4; dz <= 6 && afterBe == null; dz++)
                            afterBe = ba.GetBlockEntity(new BlockPos(ox + dx, oy + dy, oz + dz, 0)) as BlockEntityBeacon;
                bool layUpPreserved = laidUp && afterBe != null && afterBe.BeaconId == origId && afterBe.BeaconName == "Sea Beacon" && afterBe.IsPublic && afterBe.OwnerUid == skipper.Player.PlayerUID;
                // Clean up laid-up boat blocks
                for (int dx = -4; dx <= 8; dx++)
                    for (int dy = 0; dy <= 5; dy++)
                        for (int dz = -4; dz <= 6; dz++)
                            ba.SetBlock(dy == 0 ? h.Id("game:water-still-7") : 0, new BlockPos(ox + dx, oy + dy, oz + dz, 0));
                if (origId != Guid.Empty) yard.Beacons.Remove(origId);

                // Kin & Craft Rests() check on both beacon and receiver blocks
                var bcnBlk = sapi.World.GetBlock(new AssetLocation("horizonshulls:beacon"));
                var rcvBlk = sapi.World.GetBlock(new AssetLocation("horizonshulls:receiver-north"));
                var tester = Person("bcn-rests", 990172);
                bool activeHelp = bcnBlk.GetPlacedBlockInteractionHelp(sapi.World, null, tester.Player).Length > 0
                    && rcvBlk.GetPlacedBlockInteractionHelp(sapi.World, null, tester.Player).Length > 0;
                sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                bool restedHelp;
                try
                {
                    restedHelp = bcnBlk.GetPlacedBlockInteractionHelp(sapi.World, null, tester.Player).Length == 0
                        && rcvBlk.GetPlacedBlockInteractionHelp(sapi.World, null, tester.Player).Length == 0;
                }
                finally { sapi.ObjectCache.Remove("villagers.off"); }

                Check("moving beacon enforces shaft coupling, tracks live position, persists across CastOff->Configure->LayUp, and honors Rests()",
                    disconnectedStaysOff && coupledTurnsOn
                    && Math.Abs(BeaconMath.WrapDeg(nav1.BearingDeg - 0.0)) < 2.0
                    && nav2.State == BeaconSignalState.Locked && Math.Abs(BeaconMath.WrapDeg(nav2.BearingDeg - 90.0)) < 2.0
                    && markedMoving && aboardHasOrig && editedAboard && layUpPreserved && activeHelp && restedHelp,
                    $"discOff={disconnectedStaysOff}, coupOn={coupledTurnsOn}, nav1=({nav1.State},{nav1.BearingDeg:0.0}deg), nav2=({nav2.State},{nav2.BearingDeg:0.0}deg), moving={markedMoving}, lifecycle=({castOk},{aboardHasOrig},{editedAboard},{layUpPreserved}), rests={activeHelp}/{restedHelp}");
                Clear();
            }

            // ------------------------------------------------------------ 6. 100-beacon performance benchmark (< 0.05 ms/tick)
            {
                var ids = new List<Guid>(100);
                for (int i = 0; i < 100; i++)
                {
                    var id = Guid.NewGuid();
                    ids.Add(id);
                    // Spread across unloaded chunks so StepBeacons does realistic mixed checks without removing them
                    yard.Beacons.UpsertStatic(id, new BlockPos(h.O.X + 2000 + (i % 10) * 64, h.Surface + 20, h.O.Z + (i / 10) * 64, 0),
                        $"Beacon-{i}", "", null, isPublic: true, powered: true);
                }
                var ship = MakeNavShip("nav-perf", new Vec3d(h.O.X + 2000, h.Surface + 30, h.O.Z));
                ship.SetNav(ids[50], vorMode: true, courseDeg: 45.0, lastName: "Beacon-50");

                for (int w = 0; w < 50; w++) { yard.StepBeacons(); yard.Beacons.EvaluateNav(ship, "perf", null, seaY); }
                var sw = Stopwatch.StartNew();
                const int iters = 500;
                for (int it = 0; it < iters; it++)
                {
                    yard.StepBeacons();
                    yard.Beacons.EvaluateNav(ship, "perf", null, seaY);
                }
                sw.Stop();
                double msPerEval = sw.Elapsed.TotalMilliseconds / iters;
                double msPerTick = msPerEval / 6.0; // WatchHelms runs at 150 ms (~1/6 of 25 ms physics tick)
                foreach (var id in ids) yard.Beacons.Remove(id);

                Check("100 active beacons cost less than 0.05 ms per tick",
                    msPerEval < 0.05 && msPerTick < 0.05,
                    $"eval={msPerEval:0.0000} ms (amortized {msPerTick:0.0000} ms/tick across 100 beacons)");
                Clear();
            }
        }
    }
}
