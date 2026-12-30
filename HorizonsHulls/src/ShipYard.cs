using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>Server side: casting off, anchoring, laying up, trimming sails and steering.</summary>
    public sealed partial class ShipYard : ModSystem, IForceProvider
    {
        const int Reach = 64;                   // how far a hull may stretch from its capstan
        ICoreServerAPI sapi;
        IAtlasPhysicsApi atlas;
        IServerNetworkChannel net;
        readonly Dictionary<Guid, Ship> ships = new();
        /// <summary>Who reads which instrument board without steering.</summary>
        readonly Dictionary<string, (Ship Ship, BlockPos Board)> readers = new();
        public BeaconRegistry Beacons { get; private set; }
        public BerthBook Berths { get; private set; }

        public string ProviderId => "horizonshulls.ships";
        public override double ExecuteOrder() => 0.5;
        public static bool Rests(ICoreAPI api) => api?.ObjectCache != null && api.ObjectCache.TryGetValue("villagers.off", out var off) && off is string[] mods && Array.IndexOf(mods, "horizonshulls") >= 0;
        /// <summary>True when RopeWerks is installed and not switched off via Kin &amp; Craft's villagers.off list.</summary>
        public static bool RopeWerksActive(ICoreAPI api) => api != null && api.ModLoader.IsModEnabled("ropewerks") && !(api.ObjectCache != null && api.ObjectCache.TryGetValue("villagers.off", out var off) && off is string[] mods && Array.IndexOf(mods, "ropewerks") >= 0);

        public override void Start(ICoreAPI api)
        {
            api.RegisterItemClass("HorizonsHulls.Adze", typeof(ItemAdze)); api.RegisterItemClass("HorizonsHulls.Canvas", typeof(ItemCanvas)); api.RegisterItemClass("HorizonsHulls.Belt", typeof(ItemBelt)); api.RegisterItemClass("HorizonsHulls.Harness", typeof(ItemHarness)); api.RegisterItemClass("HorizonsHulls.PitchPatch", typeof(ItemPitchPatch));
            api.RegisterBlockClass("HorizonsHulls.ShipPart", typeof(BlockShipPart));
            api.RegisterBlockClass("HorizonsHulls.DriverSeat", typeof(BlockDriverSeat));
            api.RegisterBlockClass("HorizonsHulls.BoardingLadder", typeof(BlockBoardingLadder));
            api.RegisterBlockClass("HorizonsHulls.Berth", typeof(BlockBerth));
            api.RegisterBlockEntityClass("HorizonsHulls.Berth", typeof(BlockEntityBerth));
            api.RegisterBlockClass("HorizonsHulls.Sail", typeof(BlockSail));
            api.RegisterBlockClass("HorizonsHulls.Engine", typeof(BlockEngine));
            api.RegisterBlockClass("HorizonsHulls.Propeller", typeof(BlockPropeller));
            api.RegisterBlockClass("HorizonsHulls.Rudder", typeof(BlockRudder));
            api.RegisterBlockClass("HorizonsHulls.Hub", typeof(BlockHub));
            api.RegisterBlockEntityClass("HorizonsHulls.Hub", typeof(HubEntity));
            api.RegisterBlockEntityClass("HorizonsHulls.Capstan", typeof(CapstanEntity));
            api.RegisterBlockClass("HorizonsHulls.SwashHub", typeof(BlockSwashHub));
            api.RegisterBlockClass("HorizonsHulls.TailHub", typeof(BlockTailHub));
            api.RegisterBlockClass("HorizonsHulls.Gearbox", typeof(BlockGearbox));
            api.RegisterBlockClass("HorizonsHulls.RevGear", typeof(BlockRevGear));
            api.RegisterBlockEntityClass("HorizonsHulls.RevGear", typeof(BlockEntityRevGear));
            api.RegisterBlockClass("HorizonsHulls.Clutch", typeof(BlockClutch));
            api.RegisterBlockClass("HorizonsHulls.DriveShaft", typeof(BlockDriveShaft));
            api.RegisterBlockClass("HorizonsHulls.TailBox", typeof(BlockTailBox));
            api.RegisterBlockClass("HorizonsHulls.Skid", typeof(BlockSkid));
            api.RegisterBlockClass("HorizonsHulls.SlingHook", typeof(BlockSlingHook));
            api.RegisterBlockClass("HorizonsHulls.CrossGear", typeof(BlockCrossGear));
            api.RegisterBlockClass("HorizonsHulls.Pulley", typeof(BlockPulley));
            api.RegisterBlockEntityClass("HorizonsHulls.Pulley", typeof(BlockEntityPulley));
            api.RegisterBlockClass("HorizonsHulls.Nacelle", typeof(BlockNacelle));
            api.RegisterBlockClass("HorizonsHulls.WingRoot", typeof(BlockWingRoot));
            api.RegisterBlockEntityClass("HorizonsHulls.WingRootEntity", typeof(WingRootEntity));
            api.RegisterBlockClass("HorizonsHulls.LandingGear", typeof(BlockLandingGear));
            api.RegisterBlockClass("HorizonsHulls.BallastTank", typeof(BlockBallastTank));
            api.RegisterBlockEntityClass("HorizonsHulls.BallastTankEntity", typeof(BallastTankEntity));
            api.RegisterBlockClass("HorizonsHulls.BallastPump", typeof(BlockBallastPump));
            api.RegisterBlockClass("HorizonsHulls.Hatch", typeof(BlockHatch));
            api.RegisterBlockClass("HorizonsHulls.MillHead", typeof(BlockMillHead));
            api.RegisterBlockEntityBehaviorClass("HorizonsHulls.MillHead", typeof(MillHead));
            api.RegisterBlockClass("HorizonsHulls.Beacon", typeof(BlockBeacon));
            api.RegisterBlockEntityClass("HorizonsHulls.Beacon", typeof(BlockEntityBeacon));
            api.RegisterBlockEntityBehaviorClass("HorizonsHulls.BeaconPower", typeof(BEBehaviorBeaconPower));
            api.RegisterBlockClass("HorizonsHulls.Burner", typeof(BlockBurner));
            api.RegisterBlockClass("HorizonsHulls.Mouth", typeof(BlockMouth));
            api.RegisterBlockEntityClass("HorizonsHulls.Mouth", typeof(MouthEntity));
            api.RegisterBlockClass("HorizonsHulls.Rigging", typeof(BlockRigging));
            api.RegisterBlockClass("HorizonsHulls.Planking", typeof(BlockPlanking));
            api.RegisterBlockClass("HorizonsHulls.Timber", typeof(BlockTimber));
            api.RegisterBlockClass("HorizonsHulls.BalloonCloth", typeof(BlockBalloonCloth));
            api.Network.RegisterChannel("horizonshulls")
                .RegisterMessageType<UsePart>()
                .RegisterMessageType<HelmInput>()
                .RegisterMessageType<HelmStatus>()
                .RegisterMessageType<OpenBeaconUi>()
                .RegisterMessageType<UpdateBeaconConfig>()
                .RegisterMessageType<OpenReceiverUi>()
                .RegisterMessageType<TuneReceiver>()
                .RegisterMessageType<DraftInput>()
                .RegisterMessageType<DraftStatus>()
                .RegisterMessageType<OpenDestinations>()
                .RegisterMessageType<SetOut>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            if (Rests(api)) { api.Logger.Notification("[horizonshulls] resting (switched off by Kin & Craft)."); return; }
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) { api.Logger.Error("[horizonshulls] Atlas Core is missing, ships will not work."); return; }
            atlas.RegisterForceProvider(this);
            atlas.RopeBroke += OnRopeBroke;
            net = api.Network.GetChannel("horizonshulls");
            net.SetMessageHandler<UsePart>((p, m) =>
            {
                if (Guid.TryParse(m.Ship, out var id))
                {
                    if (atlas.GetBody(id) is { } body && body.GetBlockCode(m.X, m.Y, m.Z)?.StartsWith("horizonshulls:driverseat-") == true)
                    {
                        sapi.ModLoader.GetModSystem<DraftSystem>()?.UseSeatAboard(p, body, new BlockPos(m.X, m.Y, m.Z, 0), m.Sneak);
                        return;
                    }
                    if (Get(id) is { } ship) Use(p, ship, new BlockPos(m.X, m.Y, m.Z, 0), m.Sneak);
                    return;
                }
                if (!string.IsNullOrEmpty(m.Ship)) return;
                var at = new BlockPos(m.X, m.Y % BlockPos.DimensionBoundary, m.Z, m.Y / BlockPos.DimensionBoundary);
                if (sapi.World.BlockAccessor.GetBlock(at) is BlockShipPart part && p.Entity != null && p.Entity.Pos.XYZ.DistanceTo(at.ToVec3d().Add(.5, .5, .5)) < p.WorldData.PickingRange + 3) UseInWorld(p, at, part, m.Sneak);
            });
            net.SetMessageHandler<HelmInput>(Steer);
            net.SetMessageHandler<UpdateBeaconConfig>(HandleBeaconConfig);
            net.SetMessageHandler<TuneReceiver>(HandleTuneReceiver);
            net.SetMessageHandler<SetOut>(HandleSetOut);
            Beacons = new BeaconRegistry(api);
            Beacons.Load();
            Berths = new BerthBook(api);
            Berths.Load();
            api.Event.GameWorldSave += () => { Beacons?.Save(); Berths?.Save(); };
            api.ObjectCache["horizonshulls.ready"] = (System.Func<BlockPos, string, string[]>)((capstan, language) => Ready(capstan, language));
            api.ObjectCache["horizonshulls.mayassemble"] = (System.Func<IServerPlayer, IReadOnlyCollection<BlockPos>, bool>)MayTake;
            api.ObjectCache["horizonshulls.mayhandle"] = (System.Func<IServerPlayer, Guid, bool>)((by, id) => atlas.GetBody(id) is not { } body || Handles(by, body));
            api.ObjectCache["horizonshulls.go"] = (System.Func<Guid, Vec3d, double, string[]>)((id, pos, heading) => GoThere(id, pos, heading));
            api.ObjectCache["horizonshulls.goBerth"] = (System.Func<Guid, BlockPos, string[]>)((id, berthPos) => GoToBerth(id, berthPos));
            api.ObjectCache["horizonshulls.status"] = (System.Func<Guid, string[]>)(id => StatusOf(id));
            api.ObjectCache["horizonshulls.berth"] = (System.Func<Guid, BlockPos, string[]>)((id, berthPos) => BerthShip(id, berthPos));
            api.ObjectCache["horizonshulls.undock"] = (System.Func<Guid, bool>)(id => UndockShip(id));
            api.Event.RegisterGameTickListener(WatchHelms, 150);
            api.Event.BreakBlock += AskBeforeBreaking; api.Event.PlayerNowPlaying += OwnerIsBack;
            api.Event.DidBreakBlock += (_, _, at) => { if (CapstanEntity.Holed.Count > 0 && at?.Position != null) CapstanEntity.Broken(at.Position); };
            api.Event.PlayerDisconnect += p => { foreach (var s in ships.Values) if (s.Helmsman == p.PlayerUID) LetGo(s); readers.Remove(p.PlayerUID); };
            BlockEntityPulley.BeltsChanged += OnBeltsChanged;
        }

        void OnRopeBroke(IRope a, IRope b) => BoardingLadder.OnRopeBroke(a, b, atlas, ships.Values);
        void OnBeltsChanged(Guid bodyId) { if (ships.TryGetValue(bodyId, out var sh)) sh.RefreshDrive(); }

        public override void Dispose()
        {
            BlockEntityPulley.BeltsChanged -= OnBeltsChanged;
            if (sapi != null) CapstanEntity.Holed.Clear();
            if (sapi?.ObjectCache != null)
                foreach (string k in new[] { "horizonshulls.ready", "horizonshulls.mayassemble", "horizonshulls.mayhandle", "horizonshulls.go", "horizonshulls.goBerth", "horizonshulls.status", "horizonshulls.berth", "horizonshulls.undock" })
                    sapi.ObjectCache.Remove(k);
            if (atlas != null)
            {
                atlas.RopeBroke -= OnRopeBroke;
                atlas.UnregisterForceProvider(ProviderId);
            }
            base.Dispose();
        }

        // ------------------------------------------------------------ berths & reference-free inter-mod "Go there" API (#36)

        Ship OccupantOf(BlockPos berthPos, Guid? ignoreId = null)
        {
            if (berthPos == null || berthPos.dimension != 0 || atlas == null) return null;
            foreach (var b in atlas.GetAllBodies())
            {
                if (ignoreId.HasValue && b.Id == ignoreId.Value) continue;
                var s = Get(b.Id);
                if (s != null && s.Berthed && berthPos.Equals(s.Trip.BerthPos)) return s;
            }
            return null;
        }

        static bool WithinCoarseRange(ISubGridBody b, BlockPos berthPos, double extraDist)
        {
            double maxR = b.BoundingRadius + extraDist;
            double dx = b.Position.X - (berthPos.X + 0.5);
            double dy = b.Position.Y - (berthPos.Y + 0.5);
            double dz = b.Position.Z - (berthPos.Z + 0.5);
            return dx * dx + dy * dy + dz * dz <= maxR * maxR;
        }

        static bool OnOutwardSide(ISubGridBody b, BlockPos berthPos, BlockFacing outward) =>
            (b.Position.X - (berthPos.X + 0.5)) * outward.Normali.X + (b.Position.Z - (berthPos.Z + 0.5)) * outward.Normali.Z > 0;

        public void WatchBerth(BlockPos berthPos, BlockFacing outward)
        {
            if (sapi == null || atlas == null || berthPos == null || berthPos.dimension != 0 || OccupantOf(berthPos) != null) return;
            foreach (var b in atlas.GetAllBodies())
            {
                if (b.LinearVelocity.Length() >= Voyage.CaptureSpeed) continue;
                if (!WithinCoarseRange(b, berthPos, Voyage.CaptureDist + 4.0)) continue;
                if (!OnOutwardSide(b, berthPos, outward)) continue;
                var s = Get(b.Id);
                if (s == null || s.Berthed || s.Anchored || s.Trip.OnCooldown() || s.Trip.Refuses(berthPos)) continue;
                if (Math.Abs(s.Throttle) > 0.05 || s.Climb != 0 || s.Row != 0 || s.Back || Math.Abs(s.Trim) > 0.05
                    || Math.Abs(s.CyclicPitch) > 0.05 || Math.Abs(s.CyclicRoll) > 0.05 || Math.Abs(s.Pedal) > 0.05) continue;
                if (s.Trip.Running && !berthPos.Equals(s.Trip.TargetBerth)) continue;
                var (orig, center, head, keelY) = s.Trip.PoseForBerth(berthPos, outward);
                double dx = b.Position.X - center.X, dz = b.Position.Z - center.Z;
                if (dx * dx + dz * dz > Voyage.CaptureDist * Voyage.CaptureDist) continue;
                double maxVert = s.CanFly ? Voyage.CaptureVert : 1.5;
                if (Math.Abs((b.Position.Y - s.Keel) - keelY) > maxVert) continue;
                s.Trip.EngageBerth(berthPos, orig, head);
                Sound("effect/latch", berthPos.ToVec3d().Add(.5, .5, .5));
                return;
            }
        }

        public void UseBerth(IServerPlayer by, BlockPos berthPos, BlockFacing outward)
        {
            if (sapi == null || atlas == null || berthPos == null || berthPos.dimension != 0) return;
            if (by != null && !sapi.World.Claims.TryAccess(by, berthPos, EnumBlockAccessFlags.Use)) return;
            if (OccupantOf(berthPos) is { } docked)
            {
                docked.Trip.LetGoAshore("voyage-released");
                Sound("effect/latch", berthPos.ToVec3d().Add(.5, .5, .5));
                Tell(by, "berth-released");
                return;
            }
            Ship closest = null; double bestD2 = 12 * 12; (Vec3d Orig, double Head) bestPose = default;
            foreach (var b in atlas.GetAllBodies())
            {
                if (b.LinearVelocity.Length() >= Voyage.CaptureSpeed + 0.6) continue;
                if (!WithinCoarseRange(b, berthPos, 16.0)) continue;
                var s = Get(b.Id);
                if (s == null || s.Berthed || s.Trip.Running && !berthPos.Equals(s.Trip.TargetBerth)) continue;          // one that only comes past is left alone
                var (orig, center, head, keelY) = s.Trip.PoseForBerth(berthPos, outward);
                double d2 = (b.Position.X - center.X) * (b.Position.X - center.X) + (b.Position.Z - center.Z) * (b.Position.Z - center.Z);
                double maxVert = s.CanFly ? Voyage.CaptureVert + 1.5 : 1.5;
                if (d2 < bestD2 && Math.Abs((b.Position.Y - s.Keel) - keelY) <= maxVert)
                { bestD2 = d2; closest = s; bestPose = (orig, head); }
            }
            if (closest == null) { Tell(by, "berth-none"); return; }
            closest.Trip.EngageBerth(berthPos, bestPose.Orig, bestPose.Head);
            Sound("effect/latch", berthPos.ToVec3d().Add(.5, .5, .5));
            Tell(by, "berth-docked");
        }

        public void OnBerthRemoved(BlockPos berthPos)
        {
            Berths?.Remove(berthPos);
            if (OccupantOf(berthPos) is { } docked) docked.Trip.LetGoAshore("voyage-no-berth", 2.0);
        }

        /// <summary>Reference-free API: sends a ship in open air to a world coordinate (keel Y, horizontal CoM X/Z) and bearing, or a berth block at that spot.</summary>
        public string[] GoThere(Guid shipId, Vec3d worldPos, double headingRad)
        {
            var s = Get(shipId);
            if (s == null) return new[] { "error", "no-ship", "Ship not found." };
            if (worldPos == null || !double.IsFinite(worldPos.X) || !double.IsFinite(worldPos.Y) || !double.IsFinite(worldPos.Z) || !double.IsFinite(headingRad)
                || Math.Abs(worldPos.X) > 1e7 || Math.Abs(worldPos.Z) > 1e7 || worldPos.Y < 1 || worldPos.Y >= sapi.World.BlockAccessor.MapSizeY - 1)
                return new[] { "error", "bad-target", "Invalid destination coordinates or heading." };
            var bp = new BlockPos((int)Math.Floor(worldPos.X), (int)Math.Floor(worldPos.Y), (int)Math.Floor(worldPos.Z), 0);
            if (sapi.World.BlockAccessor.GetChunkAtBlockPos(bp) != null && sapi.World.BlockAccessor.GetBlock(bp) is BlockBerth bb)
            {
                if (OccupantOf(bp, shipId) != null) return new[] { "error", "berth-busy", "Destination berth is occupied." };
                return s.Trip.StartVoyage(worldPos, headingRad, bp, bb.Outward);
            }
            return s.Trip.StartVoyage(worldPos, headingRad, null, null);
        }

        /// <summary>Reference-free API: sends a ship in open air to a specific mooring berth block.</summary>
        public string[] GoToBerth(Guid shipId, BlockPos berthPos, Goal goal = null)
        {
            var s = Get(shipId);
            if (s == null) return new[] { "error", "no-ship", "Ship not found." };
            if (berthPos == null || berthPos.dimension != 0)
                return new[] { "error", "no-berth", "No mooring berth at that position." };
            BlockFacing outward;
            if (sapi.World.BlockAccessor.GetChunkAtBlockPos(berthPos) == null)
            {
                // Far away only the list of berths knows. Whether it still stands there shows when she gets near.
                if (Berths?.TryGet(berthPos, out var known) != true) return new[] { "error", "unloaded", "Destination berth chunk is not loaded." };
                outward = known.Outward;
            }
            else if (sapi.World.BlockAccessor.GetBlock(berthPos) is BlockBerth bb) outward = bb.Outward;
            else return new[] { "error", "no-berth", "No mooring berth at that position." };
            if (OccupantOf(berthPos, shipId) != null) return new[] { "error", "berth-busy", "Destination berth is occupied." };
            return s.Trip.StartVoyage(berthPos.ToVec3d(), double.NaN, berthPos, outward, goal);
        }

        /// <summary>Reference-free API: clamps a nearby slow ship into a berth block immediately.</summary>
        public string[] BerthShip(Guid shipId, BlockPos berthPos)
        {
            var s = Get(shipId);
            if (s == null) return new[] { "error", "no-ship", "Ship not found." };
            if (berthPos == null || berthPos.dimension != 0)
                return new[] { "error", "no-berth", "No mooring berth at that position." };
            if (sapi.World.BlockAccessor.GetChunkAtBlockPos(berthPos) == null)
                return new[] { "error", "unloaded", "Berth chunk is not loaded." };
            if (sapi.World.BlockAccessor.GetBlock(berthPos) is not BlockBerth bb)
                return new[] { "error", "no-berth", "No mooring berth at that position." };
            if (OccupantOf(berthPos, shipId) != null) return new[] { "error", "berth-busy", "Berth is occupied." };
            if (!WithinCoarseRange(s.Body, berthPos, Voyage.CaptureDist + 6.0))
                return new[] { "error", "too-far", "Ship is too far from the berth." };
            var (orig, center, head, keelY) = s.Trip.PoseForBerth(berthPos, bb.Outward);
            double flat = Math.Sqrt((s.Body.Position.X - center.X) * (s.Body.Position.X - center.X) + (s.Body.Position.Z - center.Z) * (s.Body.Position.Z - center.Z));
            double maxVert = s.CanFly ? Voyage.CaptureVert + 1.5 : 1.5;
            if (flat > Voyage.CaptureDist + 2.0 || Math.Abs((s.Body.Position.Y - s.Keel) - keelY) > maxVert)
                return new[] { "error", "too-far", "Ship is too far from the berth." };
            if (s.Body.LinearVelocity.Length() > Voyage.CaptureSpeed + 0.6)
                return new[] { "error", "too-fast", "Ship is moving too fast to berth." };
            s.Trip.EngageBerth(berthPos, orig, head);
            Sound("effect/latch", berthPos.ToVec3d().Add(.5, .5, .5));
            return new[] { "berthed", "DrawingIn" };
        }

        public bool UndockShip(Guid shipId)
        {
            if (Get(shipId) is not { Berthed: true } s) return false;
            s.Trip.LetGoAshore("voyage-released");
            return true;
        }

        public string[] StatusOf(Guid shipId) => Get(shipId) is { } s ? s.Trip.GetStatus() : new[] { "missing", "None", "0", "0", "0", "0", "0" };

        public Ship Get(Guid id)
        {
            var body = atlas.GetBody(id);
            if (body == null) { ships.Remove(id); return null; }
            if (ships.TryGetValue(id, out var s) && ReferenceEquals(s.Body, body)) return s;
            s = Ship.From(body, atlas, sapi);
            if (s != null) ships[id] = s;
            return s;
        }

        public void ApplyForces(ISubGridBody body, double dt, ICoreServerAPI api)
        {
            var ship = Get(body.Id);
            ship?.Work(dt, api, bp =>
            {
                bool exists = bp != null && bp.dimension == 0 && api.World.BlockAccessor.GetChunkAtBlockPos(bp) != null && api.World.BlockAccessor.GetBlock(bp) is BlockBerth;
                bool busy = exists && OccupantOf(bp, body.Id) != null;
                return (exists, busy);
            });
            if (ship?.Trip.LetGoAt is { } quay)
            {
                ship.Trip.LetGoAt = null;
                foreach (var p in api.World.GetPlayersAround(quay, 32, 32)) Tell(p as IServerPlayer, "berth-blocked");
            }
            if (ship?.Trip.News is { } news) { ship.Trip.News = null; Announce(ship, news); }
        }

        void Tell(IServerPlayer p, string key, params object[] args) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, args));
        void Sound(string name, Vec3d at) => sapi.World.PlaySoundAt(new AssetLocation("game:sounds/" + name), at.X, at.Y, at.Z, null, true, 24);

        Overview.OverviewYard Overlook => sapi.ModLoader.GetModSystem<Overview.OverviewYard>();

        /// <summary>A click on a part, ashore or aboard.</summary>
        public void Use(IServerPlayer by, BlockPos pos, BlockShipPart part)
        {
            // Ashore the player's own game says what was clicked and whether Shift was held (UseAshore). On a server that lags, the key is up again before the click gets its turn, and the ship would be launched instead of looked over.
            if (atlas.TryFindAboard(pos, out var body, out var cell) && Get(body.Id) is { } ship) Use(by, ship, cell, by.Entity.Controls.Sneak);
        }

        // ------------------------------------------------------------ parts that still stand in the world

        public void UseInWorld(IServerPlayer by, BlockPos pos, BlockShipPart part, bool sneak)
        {
            if (!sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.Use)) return;
            switch (part.Part)
            {
                case "capstan" when !sneak: CastOff(by, pos, out _); break;
                case "capstan": case "helm": case "instruments": Overlook.Show(by, pos); break;
                case "steersman": Tell(by, "helm-ashore"); break;
                case "alarmbell": Tell(by, "alarm-ashore"); break;
                case "receiver": Tell(by, "receiver-ashore"); break;
                case "sail":
                    sapi.World.BlockAccessor.ExchangeBlock(sapi.World.GetBlock(part.CodeWithVariant("state", Next(part.Variant["state"]))).Id, pos);
                    Sound("effect/ropestretch", pos.ToVec3d());
                    break;
                case "boardingladder":
                    if (BoardingLadder.ToggleAshore(pos, part, atlas, sapi.World.BlockAccessor, out bool depAshore, out _))
                    {
                        Tell(by, depAshore ? "ladder-lowered" : "ladder-stowed");
                        Sound("effect/ropestretch", pos.ToVec3d());
                    }
                    break;
            }
        }

        static string Next(string state) => state == "furled" ? "half" : state == "half" ? "full" : "furled";

        /// <summary>What stands round a capstan, and what keeps it from casting off. Refused is null when nothing does. All: the blocks of the balloons on ropes as well.</summary>
        sealed record Survey(BlockPos Helm, List<BlockPos> Blocks, List<BlockPos> Balloons, HashSet<BlockPos> All, string Refused, params object[] With);

        /// <param name="by">Whose rights count. Without anybody only the ship itself does.</param>
        /// <param name="blocks">What is built onto it, and one block of each balloon on ropes, for whoever has looked already.</param>
        Survey Look(IServerPlayer by, BlockPos capstan, List<BlockPos> blocks = null, List<BlockPos> balloons = null)
        {
            var ba = sapi.World.BlockAccessor; Survey No(string why, params object[] with) => new(null, null, null, null, why, with);
            if (ba.GetBlock(capstan).Code?.ToString() != "horizonshulls:capstan") return No("no-capstan");
            if (blocks == null && !atlas.TryScanBuild(capstan, Reach, out blocks, out var why)) return No("scan", why);
            var helm = blocks.FirstOrDefault(p => ba.GetBlock(p).Code.Path.StartsWith("helm-") && ba.GetBlock(p).Code.Domain == "horizonshulls");
            if (helm == null) return No("no-helm");
            if (by != null && blocks.Any(p => !sapi.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak))) return No("");      // the game has said why
            // Afloat means at least a third of the hull's underside has water under it.
            var set = new HashSet<BlockPos>(blocks);
            int bottom = blocks.Min(q => q.Y); var keel = blocks.Where(p => p.Y <= bottom + 1 && !set.Contains(p.DownCopy())).ToList();
            int wet = keel.Count(p => ba.GetBlock(p.DownCopy(), BlockLayersAccess.Fluid).IsLiquid());
            // Ropes that lead from the hull to something sewn from cloth lead to its balloons.
            bool known = balloons != null; balloons ??= new List<BlockPos>(); var taken = new HashSet<BlockPos>(set); bool Cloth(BlockPos p) => ba.GetBlock(p).Attributes?["atlasCloth"].AsBool(false) == true;
            if (known)
            {
                foreach (var seed in balloons)
                {
                    if (seed == null || taken.Contains(seed)) continue;
                    if (!atlas.TryScanBuild(seed, Reach, out var up, out _)) continue;
                    if (by != null && up.Any(p => !sapi.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak))) return No("");
                    foreach (var p in up) taken.Add(p);
                }
            }
            for (bool more = !known; more;)
            {
                more = false;
                foreach (var r in atlas.Ropes)
                    foreach (var (here, there) in new[] { (r.A, r.B), (r.B, r.A) })
                    {
                        if (here.Tie != RopeTie.World || there.Tie != RopeTie.World || here.Cell == null || there.Cell == null || !taken.Contains(here.Cell) || taken.Contains(there.Cell)) continue;
                        if (!atlas.TryScanBuild(there.Cell, Reach, out var up, out _) || !up.Any(Cloth)) continue;
                        if (by != null && up.Any(p => !sapi.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak))) return No("");
                        balloons.Add(there.Cell); foreach (var p in up) taken.Add(p); more = true;
                    }
            }
            if (MouthEntity.HasUnattachedOverhead(ba, blocks, taken))
                return No(RopeWerksActive(sapi) ? "balloon-untied" : "balloon-untied-rigging");
            bool airship = (balloons.Count > 0 || blocks.Any(Cloth)) && blocks.Any(p => ba.GetBlock(p).Code.Path.StartsWith("burner"));
            // Rotors that lift do as well as a balloon, and so do horizontal lifting wings, on something with an engine (except submarines with ballast tanks).
            bool hasBallast = blocks.Any(p => ba.GetBlock(p).Code?.ToString() == "horizonshulls:ballasttank");
            bool lifted = blocks.Any(p => ba.GetBlock(p).Code is { Domain: "horizonshulls" } c && ((!hasBallast && c.Path.StartsWith("wingroot-") && (c.Path.EndsWith("-left") || c.Path.EndsWith("-right"))) || (c.Path is "hub-up" or "hub-down" or "swashhub-up" or "swashhub-down") && ba.GetBlockEntity(p) is HubEntity { Pieces.Count: > 0 })) && blocks.Any(p => ba.GetBlock(p).Code is { Domain: "horizonshulls" } c && c.Path.StartsWith("engine-"));
            return !airship && !lifted && wet * 3 < keel.Count ? No("not-in-water", wet, keel.Count) : new(helm, blocks, balloons, taken, null);
        }

        /// <summary>
        /// Would she cast off from this capstan? Null when she would, otherwise a word for the reason and a sentence in that language. Changes nothing.
        /// Other mods find it without needing this one: ObjectCache["horizonshulls.ready"] on the server, a System.Func&lt;BlockPos, string, string[]&gt;.
        /// </summary>
        public string[] Ready(BlockPos capstan, string language = "en", List<BlockPos> blocks = null, List<BlockPos> balloons = null) => Look(null, capstan, blocks, balloons) is { Refused: { } why } s ? new[] { why, why == "scan" ? (string)s.With[0] : Lang.GetL(language, "horizonshulls:" + why, s.With) } : null;

        public bool CastOff(IServerPlayer by, BlockPos capstan, out Ship ship)
        {
            ship = null; var ba = sapi.World.BlockAccessor;
            if (ba.GetBlockEntity(capstan) is CapstanEntity known && by != null && !Owns(by, capstan) && !Handles(by, known.Owner)) return false;          // before anything else: whoever may not have her need not hear what she lacks
            var found = Look(by, capstan);
            if (found.Refused == "scan") by?.SendIngameError("horizonshulls-scan", (string)found.With[0]);
            else if (found.Refused is { Length: > 0 }) Tell(by, found.Refused, found.With);
            if (found.Refused != null) return false;

            var winches = found.Blocks.Select(p => ba.GetBlockEntity(p)).OfType<CapstanEntity>().ToList();
            if (!CastsOff(by, capstan, found.All, out var owner, out bool first) || sapi.ModLoader.GetModSystem<DraftSystem>()?.HandlesTeam(by, found.Blocks) == false) return false;

            var bow = ba.GetBlock(found.Helm).Variant["side"];
            BoardingLadder.StowAshoreOnCells(found.Blocks, atlas);
            var kept = winches.Where(c => c.Any).Select(c => (c.Pos.Copy(), c.Wear, c.Holes)).ToList();          // whichever capstan she is cast off with
            var body = atlas.Assemble("ship", found.Blocks);
            if (body == null) { by?.SendIngameError("horizonshulls-scan", "Nothing to assemble here."); return false; }
            body.SetTag(Ship.BowTag, bow);
            int tied = 0; foreach (var b in found.Balloons) if (atlas.TryAssembleFromWorld("balloon", b, Reach, out var bag, out _)) { tied++; bag.SetTag(Ship.BalloonTag, body.Id.ToString("N")); bag.SetTag(Ship.OverTag, $"{b.X - capstan.X};{b.Y - capstan.Y};{b.Z - capstan.Z}"); }
            ship = Get(body.Id); ship.Owner = owner;
            foreach (var (at, wear, holes) in kept) ship.TakeUp(body.WorldToLocal(at.ToVec3d().Add(.5, .5, .5)), wear, holes);
            ship.Fill(tied);
            ship.DropAnchor(ba, 32);            // the wind takes a free ship at once, so it lies at anchor until the crew is ready
            StepBeacons();
            Sound("effect/latch", body.Position);
            Sound("block/creak/woodcreak_long1", body.Position);
            if (first) TellOwner(by);
            return true;
        }

        // ------------------------------------------------------------ parts aboard a ship

        public void Use(IServerPlayer by, Ship ship, BlockPos cell, bool sneak)
        {
            string code = ship.Body.GetBlockCode(cell.X, cell.Y, cell.Z);
            if (code == null || !code.StartsWith("horizonshulls:")) return;
            var at = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            if (Away(by, ship, cell) > by.WorldData.PickingRange + 2.5) return;
            if (sneak && (code.StartsWith("horizonshulls:helm-") || code.StartsWith("horizonshulls:instruments"))) { Overlook.Show(by, ship); return; }
            if (code.StartsWith("horizonshulls:helm-"))
            {
                if (ship.Helmsman == by.PlayerUID) { LetGo(ship); return; }
                if (!Handles(by, ship)) return;
                if (ship.Helmsman != null) { Tell(by, "helm-taken"); return; }
                foreach (var s in ships.Values) if (s.Helmsman == by.PlayerUID) LetGo(s);
                ship.Helmsman = by.PlayerUID;
                if (ship.Owner is { } owner && owner.Uid == by.PlayerUID) ship.Owner = ShipOwner.Of(by, owner.Everybody);          // the groups they are in today, for a server that does not know them
                readers.Remove(by.PlayerUID);
                ship.Helm = cell;
                Sound("block/woodcreak_1", at);
                SendStatus(by, ship);
            }
            else if (code.StartsWith("horizonshulls:instruments"))
            {
                if (ship.Helmsman == by.PlayerUID) return;
                if (readers.Remove(by.PlayerUID)) { net.SendPacket(new HelmStatus(), by); return; }
                readers[by.PlayerUID] = (ship, cell);
                SendStatus(by, ship);
            }
            else if (code.StartsWith("horizonshulls:steersman")) Tell(by, "steersman-from-helm");
            else if (code.StartsWith("horizonshulls:alarmbell"))
            {
                if (ship.Alarm.Silence(sapi.World.ElapsedMilliseconds / 1000.0))
                {
                    Sound("effect/latch", at);
                    Tell(by, "alarm-silenced");
                }
                else Tell(by, "alarm-quiet");
                if (ship.Helmsman == by.PlayerUID || readers.ContainsKey(by.PlayerUID)) SendStatus(by, ship);
            }
            else if (code.StartsWith("horizonshulls:receiver"))
            {
                OpenReceiverFor(by, ship);
            }
            else if (code == "horizonshulls:beacon")
            {
                UseBeaconAboard(by, ship, cell);
            }
            else if (code.StartsWith("horizonshulls:sail-"))
            {
                if (!Handles(by, ship)) return;
                ship.SetSail(cell, Next(code.Split('-')[1]));
                Sound("effect/ropestretch", at);
            }
            else if (code.StartsWith("horizonshulls:wingroot-"))
            {
                UseWingRootCell(by, ship, cell, sneak);
            }
            else if (code.StartsWith("horizonshulls:ballastpump-"))
            {
                UseBallastPumpCell(by, ship, cell, sneak);
            }
            else if (code.StartsWith("horizonshulls:hatch-"))
            {
                UseHatchCell(by, ship, cell);
            }
            else if (code.StartsWith("horizonshulls:revgear-"))
            {
                UseRevGearCell(by, ship, cell, sneak);
            }
            else if (code == "horizonshulls:slinghook")
            {
                UseSlingHookCell(by, ship, at);
            }
            else if (code.StartsWith("horizonshulls:pulley-"))
            {
                if (sneak && by.InventoryManager?.ActiveHotbarSlot?.Empty == true)
                    sapi.ModLoader.GetModSystem<BeltSystem>()?.UnlinkAt(by, ship.Body, cell);
            }
            else if (code.StartsWith("horizonshulls:boardingladder-"))
            {
                if (BoardingLadder.ToggleAboard(ship.Body, cell, atlas, sapi.World.BlockAccessor, out bool deployed, out _))
                {
                    Tell(by, deployed ? "ladder-lowered" : "ladder-stowed");
                    Sound("effect/ropestretch", at);
                }
            }
            else if (code.StartsWith("horizonshulls:capstan"))
            {
                if (sneak) { LayUp(by, ship); return; }
                if (!WorksCapstan(by, ship)) return;
                if (ship.Berthed) { ship.Trip.LetGoAshore("voyage-released"); Tell(by, "berth-released"); Sound("effect/latch", at); return; }
                if (ship.Anchored) ship.RaiseAnchor();
                else if (!ship.DropAnchor(sapi.World.BlockAccessor, 32)) { Tell(by, "anchor-high"); return; }
                Sound("effect/latch", at);
                Sound("effect/ropestretch", at);
            }
        }

        internal void UseWingRootAboard(IServerPlayer by, BlockPos livePos, bool sneak)
        {
            if (by == null || livePos == null || atlas == null) return;
            if (!atlas.TryFindAboard(livePos, out var body, out var cell) || Get(body.Id) is not { } ship) return;
            if (Away(by, ship, cell) > by.WorldData.PickingRange + 2.5) return;
            UseWingRootCell(by, ship, cell, sneak);
        }

        void UseWingRootCell(IServerPlayer by, Ship ship, BlockPos cell, bool sneak)
        {
            string code = ship.Body.GetBlockCode(cell.X, cell.Y, cell.Z);
            if (code == null || !code.StartsWith("horizonshulls:wingroot-") || !Handles(by, ship)) return;
            bool vertical = code.EndsWith("-up") || code.EndsWith("-down");
            var at = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            var live = atlas.LivePos(ship.Body.Id, cell.X, cell.Y, cell.Z);
            var be = live != null ? sapi.World.BlockAccessor.GetBlockEntity(live) as WingRootEntity : null;
            var curRole = be != null ? WingRootEntity.Sanitize(be.Role, vertical) : WingRootEntity.RoleOf(ship.Body.GetBlockEntityData(cell.X, cell.Y, cell.Z), vertical);
            if (sneak && curRole == WingRole.Flap)
            {
                double nextFlap = ship.Flaps < 0.25 ? 0.5 : ship.Flaps < 0.75 ? 1.0 : 0.0;
                ship.SetFlaps(nextFlap);
                Sound("effect/latch", at);
                Tell(by, "wing-flaps-set", (int)Math.Round(nextFlap * 100));
                if (ship.Helmsman == by.PlayerUID || readers.ContainsKey(by.PlayerUID)) SendStatus(by, ship);
                return;
            }
            var nextRole = WingRootEntity.NextRole(curRole, vertical);
            if (be != null)
            {
                be.SetRole(nextRole, vertical);
                ship.Body.SetBlockEntityData(cell.X, cell.Y, cell.Z, be.ExportNbt());
            }
            else
            {
                var tree = new TreeAttribute();
                tree.SetInt("wingRole", (int)nextRole);
                ship.Body.SetBlockEntityData(cell.X, cell.Y, cell.Z, tree.ToBytes());
            }
            ship.RefreshDrive();
            Sound("effect/latch", at);
            Tell(by, "wing-role-set", Lang.GetL(by.LanguageCode ?? "en", "horizonshulls:wing-role-" + nextRole.ToString().ToLowerInvariant()));
        }

        public void UseBallastPumpAboard(IServerPlayer by, BlockPos livePos, bool sneak)
        {
            if (by == null || livePos == null || atlas == null) return;
            if (!atlas.TryFindAboard(livePos, out var body, out var cell) || Get(body.Id) is not { } ship) return;
            if (Away(by, ship, cell) > by.WorldData.PickingRange + 2.5) return;
            UseBallastPumpCell(by, ship, cell, sneak);
        }

        void UseBallastPumpCell(IServerPlayer by, Ship ship, BlockPos cell, bool sneak)
        {
            if (!Handles(by, ship)) return;
            var at = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            if (!sneak && ship.BilgeWater > 0.01)
            {
                double movedBilge = ship.HandPump(floodIn: false);
                Sound(Math.Abs(movedBilge) > 1 ? "environment/splash" : "effect/latch", at);
                Tell(by, "pump-bilge", (int)Math.Round(ship.BilgeWater * 1000.0));
                if (ship.Helmsman == by.PlayerUID || readers.ContainsKey(by.PlayerUID)) SendStatus(by, ship);
                return;
            }
            if (!ship.HasBallast) { Tell(by, "pump-notank"); return; }
            double moved = ship.HandPump(floodIn: sneak);
            Sound(Math.Abs(moved) > 1 ? "environment/splash" : "effect/latch", at);
            Tell(by, sneak ? "pump-flooded" : "pump-pumped", (int)Math.Round(ship.BallastShare * 100));
            if (ship.Helmsman == by.PlayerUID || readers.ContainsKey(by.PlayerUID)) SendStatus(by, ship);
        }

        public bool UsePitchPatchAboard(IServerPlayer by, Guid bodyId, BlockPos cell, ItemSlot slot)
        {
            if (Rests(sapi) || by?.Entity == null || cell == null || slot == null || slot.Empty || slot.Itemstack?.Collectible is not ItemPitchPatch) return false;
            if (Get(bodyId) is not { } ship) return false;
            if (Away(by, ship, cell) > by.WorldData.PickingRange + 2.5) return false;
            var at = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            if (!ship.TryPatchHull(cell, out int remaining, out bool wearOnly))
            {
                Tell(by, "pitchpatch-intact");
                return false;
            }
            if (by.WorldData.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }
            Sound("block/planks", at);
            if (wearOnly) Tell(by, "pitchpatch-wear", (int)Math.Round((1.0 - ship.HullWear) * 100));
            else if (remaining == 0) Tell(by, "pitchpatch-sealed");
            else Tell(by, "pitchpatch-patched", remaining);
            return true;
        }

        public void UseHatchAboard(IServerPlayer by, BlockPos livePos)
        {
            if (by == null || livePos == null || atlas == null) return;
            if (!atlas.TryFindAboard(livePos, out var body, out var cell) || Get(body.Id) is not { } ship) return;
            if (Away(by, ship, cell) > by.WorldData.PickingRange + 2.5) return;
            UseHatchCell(by, ship, cell);
        }

        void UseHatchCell(IServerPlayer by, Ship ship, BlockPos cell)
        {
            string code = ship.Body.GetBlockCode(cell.X, cell.Y, cell.Z);
            if (code == null || !code.StartsWith("horizonshulls:hatch-")) return;
            bool closed = code.EndsWith("-closed");
            ship.Body.SetBlock(cell.X, cell.Y, cell.Z, closed ? "horizonshulls:hatch-open" : "horizonshulls:hatch-closed");
            var at = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            Sound("effect/latch", at);
        }

        void UseRevGearCell(IServerPlayer by, Ship ship, BlockPos cell, bool sneak)
        {
            if (Rests(sapi)) return;
            string code = ship.Body.GetBlockCode(cell.X, cell.Y, cell.Z);
            if (code == null || !code.StartsWith("horizonshulls:revgear-") || !Handles(by, ship)) return;
            var side = BlockFacing.FromCode(code.Substring(code.LastIndexOf('-') + 1)) ?? BlockFacing.NORTH;
            var live = atlas.LivePos(ship.Body.Id, cell.X, cell.Y, cell.Z);
            var be = live != null ? sapi.World.BlockAccessor.GetBlockEntity(live) as BlockEntityRevGear : null;
            RevGearMode mode; int ratioIdx;
            if (be != null) { mode = be.Mode; ratioIdx = be.RatioIndex; }
            else BlockEntityRevGear.ReadConfig(ship.Body.GetBlockEntityData(cell.X, cell.Y, cell.Z), out mode, out ratioIdx);
            if (sneak) ratioIdx = (ratioIdx + 1) % BlockRevGear.Ratios.Length;
            else mode = (RevGearMode)(((int)mode + 1) % 10);
            if (be != null) { be.SetConfig(mode, ratioIdx); ship.Body.SetBlockEntityData(cell.X, cell.Y, cell.Z, be.ExportNbt()); }
            else ship.Body.SetBlockEntityData(cell.X, cell.Y, cell.Z, BlockEntityRevGear.WriteConfig(mode, ratioIdx));
            ship.RefreshDrive();
            ship.BumpRevGearSignal();
            var at = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            Sound("effect/latch", at);
            Tell(by, "revgear-set", BlockRevGear.ModeName(mode), BlockAlong.FaceText(BlockRevGear.OutputFace(side, mode)), BlockRevGear.RatioLabel(ratioIdx));
        }

        void UseSlingHookCell(IServerPlayer by, Ship ship, Vec3d at)
        {
            if (Rests(sapi) || !Handles(by, ship)) return;
            bool ok = ship.ToggleSling(out string reason, by);
            Sound(ok ? "effect/latch" : "effect/ropestretch", at);
            if (!string.IsNullOrEmpty(reason)) Tell(by, reason);
            if (ship.Helmsman == by.PlayerUID || readers.ContainsKey(by.PlayerUID)) SendStatus(by, ship);
        }

        void Steer(IServerPlayer by, HelmInput m)
        {
            if (m.LookAway) { if (readers.Remove(by.PlayerUID)) net.SendPacket(new HelmStatus(), by); return; }
            var ship = ships.Values.FirstOrDefault(s => s.Helmsman == by.PlayerUID);
            if (ship == null) return;
            if (m.LetGo) { LetGo(ship); return; }
            var at = ship.Body.LocalToWorld(new Vec3d(ship.Helm.X + .5, ship.Helm.Y + .5, ship.Helm.Z + .5));
            bool manual = m.SetRudder || m.SetSteam || m.Climb != 0 || m.Trim != 0 || m.Row != 0 || m.Back || m.Sail != 0 || m.FlapsStep != 0
                || Math.Abs(m.CyclicPitch) > 0.05f || Math.Abs(m.CyclicRoll) > 0.05f || Math.Abs(m.Pedal) > 0.05f;
            if (manual && ship.Trip.Running) { ship.Trip.HandBack(); Bell(at); }
            if (ship.Berthed && (m.Climb != 0 || m.Trim != 0 || m.Row != 0 || m.Back || m.Sail != 0 || Math.Abs(m.CyclicPitch) > 0.05f || Math.Abs(m.CyclicRoll) > 0.05f)) { ship.Trip.Undock(); Sound("effect/latch", at); }
            ship.Row = Math.Sign(m.Row);
            ship.Back = m.Back;
            ship.Climb = (ship.CanFly || ship.CanDive) ? Math.Sign(m.Climb) : 0;
            var ended = Holds.None;
            if (ship.IsHelicopter)
            {
                ship.CyclicPitch = float.IsFinite(m.CyclicPitch) ? GameMath.Clamp(m.CyclicPitch, -1f, 1f) : 0;
                ship.CyclicRoll = float.IsFinite(m.CyclicRoll) ? GameMath.Clamp(m.CyclicRoll, -1f, 1f) : 0;
                ship.Pedal = float.IsFinite(m.Pedal) ? GameMath.Clamp(m.Pedal, -1f, 1f) : 0;
                if (Math.Abs(ship.CyclicPitch) > 0.05 || Math.Abs(ship.CyclicRoll) > 0.05) ended |= ship.Man.Release(Holds.Speed | Holds.Place);
                if (Math.Abs(ship.Pedal) > 0.05) ended |= ship.Man.Release(Holds.Heading | Holds.Place);
                if (m.ToggleHeliManual) { ship.SetHeliManual(!ship.HeliManual); Sound("effect/latch", at); Tell(by, ship.HeliManual ? "heli-mode-manual" : "heli-mode-assist"); }
                if (m.CaptureTrim) { ship.CaptureHeliTrim(); Sound("effect/latch", at); Tell(by, "heli-trim-set"); }
            }
            if (m.ToggleSling && ship.HasSling) UseSlingHookCell(by, ship, at);
            if (m.SetRudder && float.IsFinite(m.Rudder)) ended |= ship.SetRudder(m.Rudder);
            if (m.SetSteam && float.IsFinite(m.Steam))
            {
                if (ship.HasEngine) ended |= ship.SetSteam(m.Steam);
                else if (!ship.HasSails) Tell(by, "no-power");
            }
            if (m.Sail != 0 && !ship.HasEngine)
            {
                if (!ship.HasSails) { Tell(by, "no-power"); return; }
                int level = GameMath.Clamp((int)Math.Round(ship.Canvas * 2) + Math.Sign(m.Sail), 0, 2);
                foreach (var s in ship.Sails) ship.SetSail(s, new[] { "furled", "half", "full" }[level]);
                Sound("effect/ropestretch", ship.Body.Position);
            }
            if ((ship.CanFly || ship.CanDive) && (m.Trim != 0 || m.Climb != 0 && ship.Trim != 0))
            {
                ship.Trim = m.Climb != 0 || m.Trim >= 100 ? 0 : GameMath.Clamp(ship.Trim + Math.Sign(m.Trim) * .25, -1.5, 1.5);
                Sound("effect/latch", at);
            }
            if (m.FlapsStep != 0 && ship.HasFlaps)
            {
                double nextFlap = m.FlapsStep > 0
                    ? (ship.Flaps < 0.25 ? 0.5 : ship.Flaps < 0.75 ? 1.0 : 0.0)
                    : (ship.Flaps > 0.75 ? 0.5 : ship.Flaps > 0.25 ? 0.0 : 1.0);
                ship.SetFlaps(nextFlap);
                Sound("effect/latch", at);
            }
            if (m.Toggle != Holds.None) Switch(by, ship, m.Toggle, at);
            if (ended != Holds.None) Bell(at);
            SendStatus(by, ship);
        }

        void Bell(Vec3d at) => sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/receptionbell"), at.X, at.Y, at.Z, null, false, 16, .5f);

        void Switch(IServerPlayer by, Ship ship, Holds what, Vec3d at)
        {
            if (what is not (Holds.Heading or Holds.Speed or Holds.Place)) return;
            if (ship.Man.Release(what) != Holds.None) { Bell(at); return; }
            if (!ship.HasSteersman) { Tell(by, "no-steersman"); return; }
            if (what != Holds.Speed && !ship.HasRudder && !ship.IsHelicopter) { Tell(by, "no-rudder"); return; }
            if (what != Holds.Heading && !ship.HasEngine && !ship.IsHelicopter) { Tell(by, "no-engine"); return; }
            if (what == Holds.Place && !ship.Flying) { Tell(by, "place-aloft"); return; }
            ship.Trip.HandBack();
            if (ship.Berthed) ship.Trip.Undock();
            ship.Man.Hold(what);
            ship.Body.Wake();
            Sound("effect/latch", at);
        }

        /// <summary>Walking away changes nothing: rudder, steam and holds stay as they are. Only what a hand was pressing springs back.</summary>
        void LetGo(Ship ship)
        {
            var p = sapi.World.PlayerByUid(ship.Helmsman) as IServerPlayer;
            ship.Helmsman = null;
            ship.Row = 0;
            ship.Back = false;
            ship.Climb = 0;
            ship.CyclicPitch = 0;
            ship.CyclicRoll = 0;
            ship.Pedal = 0;
            if (p?.ConnectionState == EnumClientState.Playing) net.SendPacket(new HelmStatus { Steering = false }, p);
        }

        /// <summary>Where on the ship somebody stands. Atlas Core knows; the world position trails behind a moving ship when their line is slow.</summary>
        Vec3d Place(IPlayer p, ISubGridBody body) => atlas.WhereAboard(p.Entity.EntityId, body.Id) ?? body.WorldToLocal(atlas.PosInWorld(p.Entity).XYZ);
        double Away(IPlayer p, Ship ship, BlockPos cell) => Place(p, ship.Body).DistanceTo(new Vec3d(cell.X + .5, cell.Y + .5, cell.Z + .5));

        /// <summary>A blade that came off flies on as a thing of its own, the way it was going. One that struck something is only splinters.</summary>
        long creaked;
        void Blades()
        {
            double nowSec = sapi.World.ElapsedMilliseconds / 1000.0;
            foreach (var ship in ships.Values.ToList())
            {
                if (ship.Lost.Count > 0 || ship.Broken.Count > 0 || ship.Breached.Count > 0) ship.Alarm.NotifyDamage(nowSec);
                if (ship.LastBreachWorld is { } bAt)
                {
                    sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/planks"), bAt.X, bAt.Y, bAt.Z, null, true, 48);
                    sapi.World.PlaySoundAt(new AssetLocation("game:sounds/environment/splash"), bAt.X, bAt.Y, bAt.Z, null, true, 32);
                    ship.LastBreachWorld = null;
                }
                foreach (var (hub, blade, at, speed) in ship.Lost)
                {
                    if (speed == null || blade.Count == 0)
                    {
                        foreach (var p in blade.Take(6)) { var block = sapi.World.GetBlock(new AssetLocation(p.Code)); if (block != null) sapi.World.SpawnCubeParticles(at.AddCopy(p.At.X, p.At.Y, p.At.Z), new ItemStack(block), .8f, 14, .8f); } continue;
                    }
                    var mid = blade.OrderBy(p => p.At.X * p.At.X + p.At.Y * p.At.Y + p.At.Z * p.At.Z).ElementAt(blade.Count / 2).At; var body = atlas.CreateBody("blade", at); if (body == null) continue;
                    foreach (var p in blade) body.SetBlock(p.At.X - mid.X, p.At.Y - mid.Y, p.At.Z - mid.Z, p.Code, p.Data); body.LinearVelocity = speed; body.AngularVelocity = ship.Body.AngularVelocity;
                }
                ship.Lost.Clear();
                if (ship.Creaking is { } at0 && sapi.World.ElapsedMilliseconds > creaked) { creaked = sapi.World.ElapsedMilliseconds + 1500; sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/creak/woodcreak_long1"), at0.X, at0.Y, at0.Z, null, true, 32); }
                if (ship.HullCreaking is { } hat) { sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/creak/woodcreak_long1"), hat.X, hat.Y, hat.Z, null, true, 32); ship.HullCreaking = null; }
                foreach (var (cell, wpos, bcode) in ship.Breached)
                {
                    var blk = sapi.World.GetBlock(new AssetLocation(bcode));
                    ship.Body.SetBlock(cell.X, cell.Y, cell.Z, "game:air");
                    if (blk != null) sapi.World.SpawnCubeParticles(wpos, new ItemStack(blk), .8f, 18, .9f);
                    string snd = blk?.BlockMaterial == EnumBlockMaterial.Glass ? "game:sounds/block/glass" : blk?.BlockMaterial == EnumBlockMaterial.Metal ? "game:sounds/block/anvil" : "game:sounds/block/planks";
                    sapi.World.PlaySoundAt(new AssetLocation(snd), wpos.X, wpos.Y, wpos.Z, null, true, 48);
                }
                ship.Breached.Clear();
                // A wing that broke leaves the ship from where it broke, and flies on by itself.
                foreach (var (root, cells) in ship.Broken)
                {
                    if (cells.Count == 0) continue; var hull = ship.Body; var first = cells[0]; var o = hull.LocalToWorld(new Vec3d(root.X + first.X + .5, root.Y + first.Y + .5, root.Z + first.Z + .5)); var body = atlas.CreateBody("wing", o); if (body == null) continue;
                    foreach (var c in cells) { int x = root.X + c.X, y = root.Y + c.Y, z = root.Z + c.Z; string code = hull.GetBlockCode(x, y, z); if (code == null) continue; body.SetBlock(c.X - first.X, c.Y - first.Y, c.Z - first.Z, code, hull.GetBlockEntityData(x, y, z)); hull.SetBlock(x, y, z, "game:air"); }
                    body.LinearVelocity = hull.VelocityAt(o); body.AngularVelocity = hull.AngularVelocity; sapi.World.PlaySoundAt(new AssetLocation("game:sounds/block/planks"), o.X, o.Y, o.Z, null, true, 48);
                }
                ship.Broken.Clear();
            }
        }

        readonly Dictionary<Guid, long> lastDragWarn = new();
        readonly List<Ship> alarmShipsBuf = new();
        Action<string, Vec3d, float, float, float> alarmSoundAction;

        void PlayAlarmSound(string name, Vec3d at, float pitch, float range, float volume) =>
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/" + name), at.X, at.Y, at.Z, null, pitch, range, volume);

        public void StepAlarms(double dt, double nowSec, bool emitSound = true)
        {
            alarmShipsBuf.Clear();
            foreach (var s in ships.Values)
                if (atlas.GetBody(s.Body.Id) != null) alarmShipsBuf.Add(s);
            if (alarmShipsBuf.Count == 0) return;
            var ba = sapi.World.BlockAccessor;
            var ropes = atlas.Ropes; // fetch once per eval (avoids per-ship ToArray allocations)
            Action<string, Vec3d, float, float, float> sound = emitSound ? (alarmSoundAction ??= PlayAlarmSound) : null;
            for (int i = 0; i < alarmShipsBuf.Count; i++)
                alarmShipsBuf[i].Alarm.Evaluate(dt, nowSec, alarmShipsBuf, ropes, ba, sound);
        }

        public void RunWatchHelms(float dt) => WatchHelms(dt);

        public void StepBeacons()
        {
            alarmShipsBuf.Clear();
            foreach (var s in ships.Values)
                if (atlas.GetBody(s.Body.Id) != null) alarmShipsBuf.Add(s);
            Beacons?.Step(alarmShipsBuf, sapi.World.BlockAccessor, atlas);
        }

        public void UseBeacon(IServerPlayer by, BlockPos pos)
        {
            if (by == null || pos == null || Beacons == null) return;
            if (atlas != null && atlas.TryFindAboard(pos, out var body, out var cell) && Get(body.Id) is { } ship)
            {
                UseBeaconAboard(by, ship, cell);
                return;
            }
            if (!sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.Use)) return;
            if (sapi.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityBeacon be) return;
            be.EnsureId();
            be.RefreshOwnerGroups(by);
            be.SyncStatic(be.Power?.IsPowered == true, force: true);
            bool canEdit = Beacons.CanEdit(be.OwnerUid, be.GroupUids, by);
            int range = (int)Math.Round(BeaconMath.MaxRange(pos.Y + 0.5, sapi.World.SeaLevel, sapi.World.SeaLevel));
            net.SendPacket(new OpenBeaconUi
            {
                BeaconId = be.BeaconId.ToString("N"),
                ShipId = "",
                X = pos.X, Y = pos.InternalY, Z = pos.Z,
                Name = be.BeaconName,
                IsPublic = be.IsPublic,
                Powered = be.LastPowered,
                CanEdit = canEdit,
                Rpm = (int)Math.Round(be.Power?.Rpm ?? 0),
                Range = range
            }, by);
        }

        void UseBeaconAboard(IServerPlayer by, Ship ship, BlockPos cell)
        {
            if (by == null || ship == null || cell == null || Beacons == null) return;
            var live = atlas.LivePos(ship.Body.Id, cell.X, cell.Y, cell.Z);
            if (live == null || sapi.World.BlockAccessor.GetBlockEntity(live) is not BlockEntityBeacon be) return;
            bool changed = be.BeaconId == Guid.Empty;
            if (changed) be.EnsureId();
            changed |= be.RefreshOwnerGroups(by);
            if (changed) ship.Body.SetBlockEntityData(cell.X, cell.Y, cell.Z, be.ExportNbt());
            var w = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            bool canEdit = Beacons.CanEdit(be.OwnerUid, be.GroupUids, by);
            double shaftRad = ship.ShaftSpeedAt(cell.X, cell.Y - 1, cell.Z, BlockFacing.UP);
            bool powered = be.Power?.IsPowered == true || shaftRad >= 0.5;
            int rpm = (int)Math.Round(Math.Max(be.Power?.Rpm ?? 0, shaftRad * 60.0 / GameMath.TWOPI));
            int range = (int)Math.Round(BeaconMath.MaxRange(w.Y, sapi.World.SeaLevel, sapi.World.SeaLevel));
            net.SendPacket(new OpenBeaconUi
            {
                BeaconId = be.BeaconId.ToString("N"),
                ShipId = ship.Body.Id.ToString(),
                X = cell.X, Y = cell.Y, Z = cell.Z,
                Name = be.BeaconName,
                IsPublic = be.IsPublic,
                Powered = powered,
                CanEdit = canEdit,
                Rpm = rpm,
                Range = range
            }, by);
        }

        public void HandleBeaconConfig(IServerPlayer by, UpdateBeaconConfig m)
        {
            if (by == null || m == null || Beacons == null) return;
            if (m.IsBerth) { NameBerth(by, m); return; }
            BlockEntityBeacon be = null;
            Ship aboardShip = null;
            BlockPos aboardCell = null;
            if (!string.IsNullOrEmpty(m.ShipId) && Guid.TryParse(m.ShipId, out var sid) && Get(sid) is { } ship)
            {
                var cell = new BlockPos(m.X, m.Y, m.Z, 0);
                if (Away(by, ship, cell) > by.WorldData.PickingRange + 3.0) return;
                var live = atlas.LivePos(ship.Body.Id, cell.X, cell.Y, cell.Z);
                if (live != null) be = sapi.World.BlockAccessor.GetBlockEntity(live) as BlockEntityBeacon;
                aboardShip = ship;
                aboardCell = cell;
            }
            else
            {
                var pos = new BlockPos(m.X, m.Y % BlockPos.DimensionBoundary, m.Z, m.Y / BlockPos.DimensionBoundary);
                if (by.Entity == null || by.Entity.Pos.XYZ.DistanceTo(pos.ToVec3d().Add(0.5, 0.5, 0.5)) > by.WorldData.PickingRange + 3.0) return;
                if (!sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.Use)) return;
                be = sapi.World.BlockAccessor.GetBlockEntity(pos) as BlockEntityBeacon;
            }
            if (be == null) return;
            if (!Beacons.CanEdit(be.OwnerUid, be.GroupUids, by)) { Tell(by, "beacon-ui-readonly"); return; }
            be.EnsureId();
            be.RefreshOwnerGroups(by);
            be.Configure(m.Name, m.IsPublic);
            if (aboardShip != null && aboardCell != null)
            {
                aboardShip.Body.SetBlockEntityData(aboardCell.X, aboardCell.Y, aboardCell.Z, be.ExportNbt());
                var w = aboardShip.Body.LocalToWorld(new Vec3d(aboardCell.X + 0.5, aboardCell.Y + 0.5, aboardCell.Z + 0.5));
                double shaftRad = aboardShip.ShaftSpeedAt(aboardCell.X, aboardCell.Y - 1, aboardCell.Z, BlockFacing.UP);
                bool powered = be.Power?.IsPowered == true || shaftRad >= 0.5;
                Beacons.UpsertAboard(be.BeaconId, aboardShip.Body.Id, aboardCell, w, be.BeaconName, be.OwnerUid, be.GroupUids, be.IsPublic, powered);
            }
            else
            {
                Beacons.UpdateConfig(be.BeaconId, be.BeaconName, be.IsPublic, be.GroupUids);
            }
            Tell(by, "beacon-ui-saved");
        }

        void OpenReceiverFor(IServerPlayer by, Ship ship)
        {
            if (by == null || ship == null || !ship.HasReceiver || Beacons == null) return;
            var entries = Beacons.ListAudible(ship, by.PlayerUID, BeaconRegistry.GroupsOf(by), sapi.World.SeaLevel);
            var f = ship.Forward;
            float headDeg = (float)GameMath.Mod(Math.Atan2(f.X, -f.Z) * GameMath.RAD2DEG, 360.0);
            net.SendPacket(new OpenReceiverUi
            {
                ShipId = ship.Body.Id.ToString(),
                TunedId = ship.NavBeaconId == Guid.Empty ? "" : ship.NavBeaconId.ToString("N"),
                VorMode = ship.NavVorMode,
                CourseDeg = (float)ship.NavCourseDeg,
                HeadingDeg = headDeg,
                Entries = entries
            }, by);
        }

        public void HandleTuneReceiver(IServerPlayer by, TuneReceiver m)
        {
            if (by == null || m == null || Beacons == null) return;
            if (!Guid.TryParse(m.ShipId, out var sid) || Get(sid) is not { } ship || !ship.HasReceiver) return;
            if (ship.Helmsman != by.PlayerUID && (ship.ReceiverCell == null || Away(by, ship, ship.ReceiverCell) > by.WorldData.PickingRange + 3.0)) return;
            float course = float.IsFinite(m.CourseDeg) ? m.CourseDeg : 0f;
            if (string.IsNullOrEmpty(m.TunedId))
            {
                ship.SetNav(Guid.Empty, m.VorMode, course, "");
                Tell(by, "receiver-ui-cleared");
            }
            else
            {
                if (!Guid.TryParse(m.TunedId, out var bid) || !Beacons.TryGet(bid, out var rec) || rec.BodyId == ship.Body.Id || !Beacons.CanHear(rec, by.PlayerUID, BeaconRegistry.GroupsOf(by)))
                {
                    Tell(by, "receiver-ui-denied");
                    return;
                }
                bool alreadyTuned = bid == ship.NavBeaconId;
                if (!alreadyTuned)
                {
                    double dx = rec.X - ship.Body.Position.X, dz = rec.Z - ship.Body.Position.Z;
                    double dist = Math.Sqrt(dx * dx + dz * dz);
                    double maxRange = BeaconMath.MaxRange(rec.Y, ship.Body.Position.Y, sapi.World.SeaLevel);
                    if (!rec.Powered || dist > maxRange)
                    {
                        Tell(by, "receiver-ui-denied");
                        return;
                    }
                }
                ship.SetNav(bid, m.VorMode, course, rec.Name, rec.IsPublic, rec.OwnerUid, rec.GroupUids);
                Tell(by, "receiver-ui-tuned", rec.Name);
            }
            if (ship.Helmsman == by.PlayerUID || readers.ContainsKey(by.PlayerUID)) SendStatus(by, ship);
        }

        internal bool NotifyAnchorDrag(Ship ship, long nowMs, IEnumerable<IServerPlayer> players)
        {
            if (ship == null || !ship.AnchorDragging) return false;
            if (lastDragWarn.TryGetValue(ship.Body.Id, out long prev) && nowMs - prev <= 8000) return false;
            lastDragWarn[ship.Body.Id] = nowMs;
            if (ship.Helmsman != null && sapi.World.PlayerByUid(ship.Helmsman) is IServerPlayer hp)
            {
                Tell(hp, "anchor-drags");
                return true;
            }
            bool sent = false;
            double warnR = Math.Max(36.0, ship.Body.BoundingRadius + 16.0);
            double warnR2 = warnR * warnR;
            foreach (var pl in players)
            {
                if (pl?.Entity == null) continue;
                bool aboard = atlas.Aboard(pl.Entity)?.Id == ship.Body.Id;
                if (aboard || pl.Entity.Pos.SquareDistanceTo(ship.Body.Position) < warnR2)
                {
                    Tell(pl, "anchor-drags");
                    sent = true;
                }
            }
            return sent;
        }

        void WatchHelms(float dt)
        {
            Blades();
            long nowMs = sapi.World.ElapsedMilliseconds;
            StepAlarms(dt, nowMs / 1000.0);
            Beacons?.Step(alarmShipsBuf, sapi.World.BlockAccessor, atlas);
            if (lastDragWarn.Count > 0)
                foreach (var id in lastDragWarn.Keys.ToList())
                    if (!ships.ContainsKey(id)) lastDragWarn.Remove(id);
            foreach (var ship in ships.Values.ToList())
            {
                if (ship.AnchorDragging)
                    NotifyAnchorDrag(ship, nowMs, sapi.World.AllOnlinePlayers.OfType<IServerPlayer>());
                if (ship.OvercomeNews && ship.Helmsman == null) { ship.OvercomeNews = false; Warn(ship, "alarm-lift-danger"); }          // whoever steers reads it at the helm. When they walk away, everybody aboard does
                if (ship.Helmsman == null) continue;
                if (sapi.World.PlayerByUid(ship.Helmsman) is not IServerPlayer p || p.Entity == null || atlas.GetBody(ship.Body.Id) == null) { LetGo(ship); continue; }
                if (Away(p, ship, ship.Helm) > 4 || !p.Entity.Alive) LetGo(ship); else SendStatus(p, ship);
            }
            foreach (var (uid, (ship, board)) in readers.ToList())
            {
                if (sapi.World.PlayerByUid(uid) is not IServerPlayer { Entity: not null } p) { readers.Remove(uid); continue; }
                if (atlas.GetBody(ship.Body.Id) != null && ship.HasBoard && p.Entity.Alive && Away(p, ship, board) < 7) SendStatus(p, ship);
                else { readers.Remove(uid); net.SendPacket(new HelmStatus(), p); }
            }
        }

        void SendStatus(IServerPlayer p, Ship ship)
        {
            var nav = Beacons != null ? Beacons.EvaluateNav(ship, p.PlayerUID, BeaconRegistry.GroupsOf(p), sapi.World.SeaLevel) : BeaconNavResult.Empty;
            net.SendPacket(new HelmStatus
            {
                Steering = ship.Helmsman == p.PlayerUID, Watching = ship.Helmsman != p.PlayerUID, Ship = ship.Body.Id.ToString(), Speed = (float)ship.Speed, Climb = (float)ship.Body.LinearVelocity.Y,
                HasEngine = ship.HasEngine, Throttle = (float)ship.Throttle, Steam = (float)ship.Steam, Turns = (float)(ship.ShaftSpeed / GameMath.TWOPI * 60), Thrust = (float)ship.Thrust / 1000, Drag = (float)ship.Drag / 1000,
                HasSails = ship.HasSails, Sails = (float)ship.Canvas, HasRudder = ship.HasRudder, Wind = (float)ship.WindSpeed, WindAlong = (float)ship.WindAlong,
                CanFly = ship.CanFly, Flying = ship.Flying, Celsius = (float)ship.Celsius, Flame = (float)ship.Flame,
                Height = (float)ship.Clearance(sapi.World.BlockAccessor), Weight = (float)(ship.Mass / 1000), Lift = (float)((ship.Lift + ship.Raised + ship.Winged) / 1000), MostLift = (float)((ship.MostLift + ship.MostRaised) / 1000), Warmer = (float)ship.Warmer, Rotors = (float)(ship.Raised / 1000), MostRotors = (float)(ship.MostRaised / 1000), Shakes = (float)(ship.Shakes / HubEntity.Bolts), HasBalloon = ship.Balloon, Berthed = ship.Berthed,
                Anchored = ship.Anchored, Rudder = (float)ship.Steer, On = ship.Man.On | (!double.IsNaN(ship.HeldHeight) || !double.IsNaN(ship.HeldDepth) ? Holds.Height : 0), Failing = ship.Man.Failing | (ship.TooHeavy ? Holds.Height : 0),
                HeldHeight = (float)ship.HeldHeight, HeldHeading = ship.Man.Heading is { } hd ? (float)GameMath.Mod(90 - hd * GameMath.RAD2DEG, 360) : float.NaN, HeldSpeed = (float)(ship.Man.Speed ?? double.NaN),
                Trim = (float)ship.Trim, HasSteersman = ship.HasSteersman, HasBoard = ship.HasBoard, NeedsCelsius = (float)ship.NeedsCelsius, WindX = (float)ship.Body.Wind.X, WindZ = (float)ship.Body.Wind.Z, Bow = ship.Bow.Code, Keel = (float)ship.Low, Outside = (float)ship.Body.OutsideCelsius,
                // Without a bell nothing rings, but whoever stands at the helm still reads that the burners cannot hold her.
                AlarmLevel = ship.Overcome ? Math.Max((int)AlarmLevel.Danger, (int)ship.Alarm.Level) : (int)ship.Alarm.Level, AlarmText = ship.Overcome && ship.Alarm.Level != AlarmLevel.Danger ? Lang.GetL(p.LanguageCode ?? "en", "horizonshulls:alarm-lift-danger") : ship.Alarm.Format(p.LanguageCode ?? "en"), AlarmSilenced = ship.Alarm.Silenced,
                HasReceiver = ship.HasReceiver, NavState = (int)nav.State, NavName = nav.Name, NavBearing = (float)nav.BearingDeg, NavDistance = (float)nav.Distance, NavVorMode = nav.VorMode, NavCourse = (float)nav.CourseDeg, NavCdi = (float)nav.Cdi, NavToFrom = nav.ToFrom,
                HasWings = ship.HasWings, HasFlaps = ship.HasFlaps, Flaps = (float)ship.Flaps,
                CanDive = ship.CanDive, Submerged = ship.Submerged, Depth = (float)ship.Depth, BallastShare = (float)ship.BallastShare, CabinAir = (float)ship.CabinAir, HullStrain = (float)ship.HullStrain, CrushDepth = double.IsFinite(ship.CrushDepth) ? (float)ship.CrushDepth : 0f,
                IsHelicopter = ship.IsHelicopter, HeliLayout = (int)ship.HelicopterLayout, RotorRpmPct = (float)(ship.HeliRpmFrac * 100.0), TorquePct = (float)(ship.HeliTorqueFrac * 100.0), HeliManual = ship.HeliManual, HasSling = ship.HasSling, SlingAttached = ship.SlingAttached, VrsWarning = ship.HeliVrsWarning,
                Voyaging = ship.Trip.Running, VoyageTo = ship.Trip.Running ? Called(p, ship.Trip.Goal) : null, VoyageLeft = (float)ship.Trip.Left, AirDensity = (float)ship.Body.AirDensity
            }, p);
        }

        // ------------------------------------------------------------ back to blocks, so the ship can be rebuilt

        public bool LayUp(IServerPlayer by, Ship ship)
        {
            var body = ship.Body;
            if (!WorksCapstan(by, ship, layUp: true)) return false;
            if (Math.Sqrt(body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z) > 0.8) { Tell(by, "too-fast"); return false; }
            // Resting on anything counts, also with the bow on the shore and the rest hanging over the water.
            if (ship.Height(sapi.World.BlockAccessor) > 1.5 && (ship.Flying || !body.OnGround)) { Tell(by, "land-first"); return false; }
            if (ship.HasBallast) ship.FlushTankNbt(force: true);
            if (ship.SlingAttached) ship.ToggleSling(out _);
            var ba = sapi.World.BlockAccessor;
            var east = body.DirectionToWorld(new Vec3d(1, 0, 0));
            int turns = GameMath.Mod((int)Math.Round(Math.Atan2(east.Z, east.X) / (Math.PI / 2)), 4);      // clockwise quarter turns
            var origin = body.LocalToWorld(new Vec3d(0.5, 0.5, 0.5));
            int ox = (int)Math.Floor(origin.X), oy = (int)Math.Floor(origin.Y), oz = (int)Math.Floor(origin.Z);
            var plan = new List<(BlockPos To, Block Block, byte[] Data)>();
            // A balloon on ropes comes down with its ship and keeps its place above it, as seen from the deck. It sways a little, so when it is near the place it was built at it goes back there exactly, and its ropes are as long as before.
            var all = new List<(ISubGridBody Body, int X, int Y, int Z)> { (body, 0, 0, 0) };
            // When the ship lies on her side, or the balloon has come down against the hull, there is no telling its place from where it is now: then it goes back to where it was built as well.
            bool lies = body.DirectionToWorld(new Vec3d(0, 1, 0)).Y < .966; var own = body.GetBlockPositions().Select(p => (p.X, p.Y, p.Z)).ToHashSet();
            bool Touches(ISubGridBody bag, Vec3i to) => bag.GetBlockPositions().Any(p => { int x = p.X + to.X, y = p.Y + to.Y, z = p.Z + to.Z; return own.Contains((x, y, z)) || own.Contains((x + 1, y, z)) || own.Contains((x - 1, y, z)) || own.Contains((x, y + 1, z)) || own.Contains((x, y - 1, z)) || own.Contains((x, y, z + 1)) || own.Contains((x, y, z - 1)); });
            foreach (var b in ship.Balloons)
            {
                var l = body.WorldToLocal(b.LocalToWorld(new Vec3d(.5, .5, .5))); var at = new Vec3i((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z));
                if (b.Tags.TryGetValue(Ship.OverTag, out var over) && over.Split(';') is { Length: 3 } o && int.TryParse(o[0], out int bx) && int.TryParse(o[1], out int up) && int.TryParse(o[2], out int bz) && (lies || l.DistanceTo(new Vec3d(bx + .5, up + .5, bz + .5)) < 3.5 || Touches(b, at))) at = new Vec3i(bx, up, bz);
                all.Add((b, at.X, at.Y, at.Z));
            }
            BlockPos Cell(BlockPos p, int dx, int dy, int dz) { int x = p.X + dx, z = p.Z + dz; for (int i = 0; i < turns; i++) (x, z) = (-z, x); return new BlockPos(ox + x, oy + p.Y + dy, oz + z, 0); }
            Vec3d Knot(Vec3d p, int dx, int dy, int dz) { double x = p.X + dx - .5, z = p.Z + dz - .5; for (int i = 0; i < turns; i++) (x, z) = (-z, x); return new Vec3d(ox + .5 + x, oy + p.Y + dy, oz + .5 + z); }
            foreach (var (part, dx, dy, dz) in all) foreach (var p in part.GetBlockPositions())
            {
                var to = Cell(p, dx, dy, dz);
                var block = sapi.World.GetBlock(new AssetLocation(part.GetBlockCode(p.X, p.Y, p.Z)));
                if (block == null) continue;
                if (turns != 0) block = sapi.World.GetBlock(Shafts.Turned(block.Code, turns) ?? block.GetRotatedBlockCode(turns * 90)) ?? block;
                plan.Add((to, block, part.GetBlockEntityData(p.X, p.Y, p.Z)));
            }
            // Squaring a ship up to the grid can push its bow into the quay or right against a jetty/boat, so look for room up to two blocks away
            // and strongly prefer a spot with at least one block of clear air/water between the ship and any built world blocks (#39).
            var probe = new BlockPos(0);
            bool IsBlocked(Vec3i delta)
            {
                for (int i = 0; i < plan.Count; i++)
                {
                    var p = plan[i].To;
                    probe.Set(p.X + delta.X, p.Y + delta.Y, p.Z + delta.Z);
                    if (!Underfoot.GivesWay(ba.GetBlock(probe, BlockLayersAccess.Solid))) return true;
                }
                return false;
            }
            int CountBlocked(Vec3i delta)
            {
                int n = 0;
                for (int i = 0; i < plan.Count; i++)
                {
                    var p = plan[i].To;
                    probe.Set(p.X + delta.X, p.Y + delta.Y, p.Z + delta.Z);
                    if (!Underfoot.GivesWay(ba.GetBlock(probe, BlockLayersAccess.Solid))) n++;
                }
                return n;
            }
            var planCells = new HashSet<(int X, int Y, int Z)>(plan.Count);
            int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue;
            int maxX = int.MinValue, maxY = int.MinValue, maxZ = int.MinValue;
            foreach (var item in plan)
            {
                int px = item.To.X, py = item.To.Y, pz = item.To.Z;
                planCells.Add((px, py, pz));
                if (px < minX) minX = px; if (px > maxX) maxX = px;
                if (py < minY) minY = py; if (py > maxY) maxY = py;
                if (pz < minZ) minZ = pz; if (pz > maxZ) maxZ = pz;
            }
            static bool IsSewn(Block blk) => blk?.Attributes is { } a && (a["atlasSewn"].AsBool(false) || a["atlasCloth"].AsBool(false));
            var outerFace = new HashSet<(int X, int Y, int Z)>();
            var outerEdge = new HashSet<(int X, int Y, int Z)>();
            foreach (var item in plan)
            {
                bool sewn = IsSewn(item.Block);
                foreach (var f in BlockFacing.ALLFACES)
                {
                    var n = (item.To.X + f.Normali.X, item.To.Y + f.Normali.Y, item.To.Z + f.Normali.Z);
                    if (!planCells.Contains(n)) outerFace.Add(n);
                }
                if (!sewn) continue;
                for (int ex = -1; ex <= 1; ex++) for (int ey = -1; ey <= 1; ey++) for (int ez = -1; ez <= 1; ez++)
                {
                    if (ex * ex + ey * ey + ez * ez != 2) continue;
                    var n = (item.To.X + ex, item.To.Y + ey, item.To.Z + ez);
                    if (!planCells.Contains(n)) outerEdge.Add(n);
                }
            }
            outerEdge.ExceptWith(outerFace);
            // Keel bottom cells (matching Look()) so a non-flying boat is never lifted out of water by a dy = +1 shift.
            var keelCells = new List<(int X, int Y, int Z)>();
            if (!ship.CanFly)
            {
                foreach (var item in plan)
                    if (item.To.Y <= minY + 1 && !planCells.Contains((item.To.X, item.To.Y - 1, item.To.Z)))
                        keelCells.Add((item.To.X, item.To.Y, item.To.Z));
            }
            bool HasWaterSupport(Vec3i delta)
            {
                if (ship.CanFly || keelCells.Count == 0) return true;
                int wet = 0, need = (keelCells.Count + 2) / 3;
                for (int i = 0; i < keelCells.Count; i++)
                {
                    var k = keelCells[i];
                    probe.Set(k.X + delta.X, k.Y + delta.Y - 1, k.Z + delta.Z);
                    if (ba.GetBlock(probe, BlockLayersAccess.Fluid).IsLiquid() && ++wet >= need) return true;
                }
                return false;
            }
            int TouchesBuilt(Vec3i delta, int cap)
            {
                int hits = 0;
                foreach (var (nx, ny, nz) in outerFace)
                {
                    probe.Set(nx + delta.X, ny + delta.Y, nz + delta.Z);
                    var nb = ba.GetBlock(probe, BlockLayersAccess.Solid);
                    if (nb != null && nb.Id != 0 && !atlas.IsLandscape(nb) && ++hits >= cap) return hits;
                }
                foreach (var (nx, ny, nz) in outerEdge)
                {
                    probe.Set(nx + delta.X, ny + delta.Y, nz + delta.Z);
                    var nb = ba.GetBlock(probe, BlockLayersAccess.Solid);
                    if (nb != null && nb.Id != 0 && !atlas.IsLandscape(nb) && IsSewn(nb) && ++hits >= cap) return hits;
                }
                return hits;
            }
            var searchBox = new Cuboidi(minX - 2, Math.Max(0, minY), minZ - 2, maxX + 3, maxY + 2, maxZ + 3);
            bool anyClaims = by != null && sapi.World.Claims?.All?.Any(c => c.Areas?.Any(a => a.Intersects(searchBox)) == true) == true;
            bool InWorldAndAllowed(Vec3i delta)
            {
                if (minY + delta.Y < 1 || maxY + delta.Y >= ba.MapSizeY) return false;
                int cx0 = (minX + delta.X) >> 5, cx1 = (maxX + delta.X) >> 5;
                int cy0 = (minY + delta.Y) >> 5, cy1 = (maxY + delta.Y) >> 5;
                int cz0 = (minZ + delta.Z) >> 5, cz1 = (maxZ + delta.Z) >> 5;
                for (int cy = cy0; cy <= cy1; cy++)
                    for (int cz = cz0; cz <= cz1; cz++)
                        for (int cx = cx0; cx <= cx1; cx++)
                            if (ba.GetChunk(cx, cy, cz) == null) return false;
                if (!anyClaims) return true;
                for (int i = 0; i < plan.Count; i++)
                {
                    var p = plan[i].To;
                    probe.Set(p.X + delta.X, p.Y + delta.Y, p.Z + delta.Z);
                    if (sapi.World.Claims.TestAccess(by, probe, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted) return false;
                }
                return true;
            }
            var horizontal = new List<Vec3i>(25);
            var lifted = new List<Vec3i>(25);
            for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) { horizontal.Add(new Vec3i(dx, 0, dz)); lifted.Add(new Vec3i(dx, 1, dz)); }
            horizontal.Sort((a, b) => (a.X * a.X + a.Z * a.Z).CompareTo(b.X * b.X + b.Z * b.Z));
            lifted.Sort((a, b) => (a.X * a.X + a.Z * a.Z).CompareTo(b.X * b.X + b.Z * b.Z));
            Vec3i shift = null, fallbackShift = null;
            int bestTouch = int.MaxValue;
            // Always try dy == 0 first; only try dy == +1 when dy == 0 cannot clear built neighbors (or is blocked) AND, for boats, water still supports the keel.
            foreach (var v in horizontal)
            {
                if (IsBlocked(v)) continue;
                if (!InWorldAndAllowed(v)) { fallbackShift ??= v; continue; }
                int touch = TouchesBuilt(v, bestTouch);
                if (touch < bestTouch) { bestTouch = touch; shift = v; if (touch == 0) break; }
            }
            if (bestTouch > 0)
            {
                bool hadLevel = shift != null;
                foreach (var v in lifted)
                {
                    if (IsBlocked(v)) continue;
                    if (!InWorldAndAllowed(v)) { fallbackShift ??= v; continue; }
                    if (hadLevel && !HasWaterSupport(v)) continue;
                    int touch = TouchesBuilt(v, bestTouch);
                    if (touch < bestTouch) { bestTouch = touch; shift = v; if (touch == 0) break; }
                }
            }
            shift ??= fallbackShift;
            if (shift == null) { Tell(by, "no-room", CountBlocked(new Vec3i())); return false; }
            plan = plan.Select(b => (b.To.AddCopy(shift.X, shift.Y, shift.Z), b.Block, b.Data)).ToList();
            ox += shift.X; oy += shift.Y; oz += shift.Z;
            // Blocks set outside the loaded world would be gone for good.
            if (plan.Any(b => b.To.Y < 1 || b.To.Y >= ba.MapSizeY) || plan.Select(b => (b.To.X >> 5, b.To.Y >> 5, b.To.Z >> 5)).Distinct().Any(c => ba.GetChunk(c.Item1, c.Item2, c.Item3) == null)) { Tell(by, "beyond-world"); return false; }
            if (by != null && plan.Any(b => !sapi.World.Claims.TryAccess(by, b.To, EnumBlockAccessFlags.BuildOrBreak))) return false;

            // Everyone aboard — players, villagers, animals and cargo entities — keeps their place on deck.
            var aboard = new List<(Vintagestory.API.Common.Entities.Entity Who, Vec3d To)>();
            float search = (float)Math.Max(60, body.BoundingRadius + 12);
            foreach (var e in sapi.World.GetEntitiesAround(body.Position, search, search, ent => ent != null && ent.Alive))
            {
                if (e is EntityAgent { MountedOn.Entity: not null }) continue;          // moves with its mount
                bool tracked = atlas.Aboard(e)?.Id == body.Id || atlas.WhereAboard(e.EntityId, body.Id) != null;
                if (e.Swimming && !tracked) continue;                                   // never pull swimmers out from under the keel
                Vec3d l;
                if (e is EntityPlayer ep && ep.Player != null) l = Place(ep.Player, body);
                else if (tracked) l = body.WorldToLocal(atlas.PosInWorld(e).XYZ);
                else l = body.WorldToLocal(e.Pos.XYZ);
                int cx = (int)Math.Floor(l.X), cy = (int)Math.Floor(l.Y), cz = (int)Math.Floor(l.Z);
                bool onDeck = Enumerable.Range(cy - 2, 3).Any(y => body.GetBlockCode(cx, y, cz) != null);
                if (!onDeck && !tracked) continue;
                double x = l.X - 0.5, z = l.Z - 0.5;
                for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                aboard.Add((e, new Vec3d(ox + 0.5 + x, oy + l.Y + 0.05, oz + 0.5 + z)));
            }

            var (wear, holes, winch, owner) = (ship.HullWear, ship.HolesFrom(turns), ship.CapstanCell, OwnerOf(ship));
            if (ship.Helmsman != null) LetGo(ship);
            ship.Trip.CancelVoyage();
            if (ship.Berthed) ship.Trip.Undock(0);
            BoardingLadder.StowAll(body, atlas);
            lastDragWarn.Remove(body.Id);
            ships.Remove(body.Id);
            // Place bottom-up so UnstableFalling blocks (barrels, anvils, gravel) and supported props always see their deck floor below them.
            plan.Sort((a, b) => a.To.Y.CompareTo(b.To.Y));
            foreach (var (to, block, data) in plan)
            {
                ba.SetBlock(block.Id, to);
                if (block.SideSolid[BlockFacing.DOWN.Index] && block.SideSolid[BlockFacing.NORTH.Index]) ba.SetBlock(0, to, BlockLayersAccess.Fluid);
                if (data == null || ba.GetBlockEntity(to) is not { } be) continue;
                var tree = new TreeAttribute();
                tree.FromBytes(data);
                tree.SetInt("posx", to.X); tree.SetInt("posy", to.InternalY); tree.SetInt("posz", to.Z);
                if (turns != 0 && be is IRotatable turned) turned.OnTransformed(sapi.World, tree, turns * 90, new Dictionary<int, AssetLocation>(), new Dictionary<int, AssetLocation>(), null);
                be.FromTreeAttributes(tree, sapi.World);
                be.MarkDirty(true);
            }
            // One capstan keeps it. Any other forgets what it still knew from another time, but not the name of somebody else: their boat was joined to her.
            foreach (var (to, _, _) in plan) if (ba.GetBlockEntity(to) is CapstanEntity c) { if (winch != null && to.Equals(Cell(winch, 0, 0, 0))) c.Keep(wear, holes, owner); else if (c.Any || c.Owner != null) c.Keep(0, new List<(Vec3d, double)>(), c.Owner?.Uid == owner?.Uid ? null : c.Owner); }
            foreach (var (part, dx, dy, dz) in all) atlas.MoveRopesAshore(part.Id, p => Knot(p, dx, dy, dz), p => Cell(p, dx, dy, dz));
            // The stays are drawn tight again. Everything else keeps its length.
            foreach (var r in atlas.Ropes) if (r.Spec.Straight && r.A.Tie == RopeTie.World && r.B.Tie == RopeTie.World && r.A.At.DistanceTo(r.B.At) is var gap && Math.Abs(gap - r.Length) < 2.5) atlas.SetRopeLength(r.Id, gap, Math.Max(gap, r.Full));
            foreach (var (part, _, _, _) in all) atlas.RemoveBody(part.Id);          // after the blocks are there, so nobody falls in between
            foreach (var (who, to) in aboard) { who.TeleportToDouble(to.X, to.Y, to.Z); who.Pos.SetPos(to.X, to.Y, to.Z); who.ServerPos.SetPos(to.X, to.Y, to.Z); }
            Sound("effect/latch", origin);
            return true;
        }
    }
}
