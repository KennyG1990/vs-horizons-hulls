using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>Server side: naming berths, and sending the ship to one or to a beacon from the helm (#53).</summary>
    public sealed partial class ShipYard
    {
        /// <summary>She stops this far from a beacon at most, and so far above it that she clears its mast and mill.</summary>
        const double NearBeacon = 20, OverBeacon = 10;

        // ------------------------------------------------------------ the berth's own window

        bool NearEnough(IServerPlayer by, BlockPos pos) => by.Entity != null && by.Entity.Pos.XYZ.DistanceTo(pos.ToVec3d().Add(.5, .5, .5)) <= by.WorldData.PickingRange + 3;

        public void OpenBerth(IServerPlayer by, BlockPos pos)
        {
            if (by == null || pos == null || pos.dimension != 0 || Beacons == null || !sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.Use)) return;
            if (sapi.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityBerth be) return;
            be.RefreshGroups(by);
            net.SendPacket(new OpenBeaconUi
            {
                IsBerth = true, BeaconId = "", ShipId = "", X = pos.X, Y = pos.Y, Z = pos.Z, Name = be.BerthName, IsPublic = be.IsPublic || be.OwnerUid == "",
                Powered = OccupantOf(pos) != null, CanEdit = Beacons.CanEdit(be.OwnerUid, be.GroupUids, by)
            }, by);
        }

        void NameBerth(IServerPlayer by, UpdateBeaconConfig m)
        {
            var pos = new BlockPos(m.X, m.Y, m.Z, 0);
            if (!NearEnough(by, pos) || sapi.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityBerth be) return;
            // Whoever names a berth without an owner takes it over, so that needs the right to build there.
            if (!sapi.World.Claims.TryAccess(by, pos, be.OwnerUid == "" ? EnumBlockAccessFlags.BuildOrBreak : EnumBlockAccessFlags.Use)) return;
            if (!Beacons.CanEdit(be.OwnerUid, be.GroupUids, by)) { Tell(by, "berth-ui-readonly"); return; }
            be.Configure(m.Name, m.IsPublic, by);
            Tell(by, "berth-ui-saved");
        }

        // ------------------------------------------------------------ where the helmsman may send her

        bool MaySendTo(BerthRecord b, IServerPlayer by, List<int> groups) => Beacons.CanHear(b.IsPublic, b.OwnerUid, b.GroupUids, by.PlayerUID, groups);

        /// <summary>The berths this player may use, near and far, and the beacons the ship's receiver hears. The nearest come first.</summary>
        public List<Destination> DestinationsFor(IServerPlayer by, Ship ship)
        {
            var found = new List<Destination>(); var groups = BeaconRegistry.GroupsOf(by); var at = ship.Body.Position;
            var taken = atlas.GetAllBodies().Where(b => b.Id != ship.Body.Id).Select(b => Get(b.Id)?.Trip).Where(t => t is { ActiveBerth: true, BerthPos: not null }).Select(t => t.BerthPos).ToHashSet();
            foreach (var b in Berths.All.ToList())
            {
                if (sapi.World.BlockAccessor.GetChunkAtBlockPos(b.Pos) != null && sapi.World.BlockAccessor.GetBlock(b.Pos) is not BlockBerth) { Berths.Remove(b.Pos); continue; }
                if (!MaySendTo(b, by, groups) || sapi.World.Claims.TestAccess(by, b.Pos, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted) continue;
                if (ship.Berthed && b.Pos.Equals(ship.Trip.BerthPos)) continue;          // she lies there
                found.Add(new Destination
                {
                    Kind = GoTo.Berth, Id = $"{b.X},{b.Y},{b.Z}", Name = b.Name, Taken = taken.Contains(b.Pos),
                    Distance = (int)Math.Round(Flat(at, b.X + .5, b.Z + .5)), Bearing = (int)Math.Round(BeaconMath.BearingDeg(at.X, at.Z, b.X + .5, b.Z + .5)) % 360
                });
            }
            if (ship.HasReceiver)
                foreach (var e in Beacons.ListAudible(ship, by.PlayerUID, groups, sapi.World.SeaLevel))
                    if (e.State == (int)BeaconSignalState.Locked && !e.IsMoving) found.Add(new Destination { Kind = GoTo.Beacon, Id = e.BeaconId, Name = e.Name, Distance = e.Distance, Bearing = e.Bearing });
            return found.OrderBy(d => d.Distance).ToList();
        }

        static double Flat(Vec3d a, double x, double z) => Math.Sqrt((a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z));

        public void HandleSetOut(IServerPlayer by, SetOut m)
        {
            if (by == null || m == null || Berths == null || Beacons == null || !Guid.TryParse(m.ShipId, out var id) || Get(id) is not { } ship || ship.Helmsman != by.PlayerUID) return;
            var at = ship.Body.LocalToWorld(new Vec3d(ship.Helm.X + .5, ship.Helm.Y + .5, ship.Helm.Z + .5));
            if (m.Order == HelmOrder.Stop)
            {
                if (!ship.Trip.Running) return;
                ship.Trip.StopHere(); Bell(at); SendStatus(by, ship);
                return;
            }
            if (!ship.HasSteersman) { Tell(by, "no-steersman"); return; }
            if (m.Order == HelmOrder.Ask)
            {
                long now = sapi.World.ElapsedMilliseconds; if (now - ship.LastAsked < 400) return;
                ship.LastAsked = now; net.SendPacket(new OpenDestinations { ShipId = m.ShipId, Entries = DestinationsFor(by, ship) }, by); return;
            }
            if (m.Order != HelmOrder.Go) return;
            string[] said = m.Kind == GoTo.Berth ? SendToBerth(by, ship, m.Id) : SendToBeacon(by, ship, m.Id);
            if (said == null) return;
            if (said[0] == "error") { Tell(by, "voyage-" + (said[1] is "unloaded" or "no-ship" or "bad-target" ? "no-berth" : said[1])); return; }
            if (ship.IsHelicopter && ship.HeliManual) ship.SetHeliManual(false);          // the steersman flies her with the mechanism that keeps her level
            ship.Trip.News = null;
            Tell(by, said[0] == "arrived" ? "voyage-arrived" : "voyage-off", Called(by, ship.Trip.Goal));
            Sound("effect/latch", at); SendStatus(by, ship);
        }

        string[] SendToBerth(IServerPlayer by, Ship ship, string id)
        {
            var p = id?.Split(',');
            if (p is not { Length: 3 } || !int.TryParse(p[0], out int x) || !int.TryParse(p[1], out int y) || !int.TryParse(p[2], out int z)) return null;
            if (!Berths.TryGet(new BlockPos(x, y, z, 0), out var b) || !MaySendTo(b, by, BeaconRegistry.GroupsOf(by))) return new[] { "error", "no-berth" };
            if (!sapi.World.Claims.TryAccess(by, b.Pos, EnumBlockAccessFlags.Use)) return null;          // the game says why
            return GoToBerth(ship.Body.Id, b.Pos, new Goal { Berth = b.Pos });
        }

        string[] SendToBeacon(IServerPlayer by, Ship ship, string id)
        {
            if (!ship.HasReceiver || !Guid.TryParse(id, out var bid) || !Beacons.TryGet(bid, out var b) || b.IsMoving || !Beacons.CanHear(b, by.PlayerUID, BeaconRegistry.GroupsOf(by))) return new[] { "error", "no-beacon" };
            var at = ship.Body.Position; double far = Flat(at, b.X, b.Z);
            if (!b.Powered || far > BeaconMath.MaxRange(b.Y, at.Y, sapi.World.SeaLevel)) return new[] { "error", "no-beacon" };
            double keel = Math.Min(b.Y + OverBeacon, sapi.World.BlockAccessor.MapSizeY - 2), heading = far < 1 ? ship.Bearing : Math.Atan2(-(b.Z - at.Z), b.X - at.X);
            return ship.Trip.StartVoyage(new Vec3d(b.X, keel, b.Z), heading, null, null, new Goal { Beacon = bid }, NearBeacon);
        }

        /// <summary>What this player may call the place. Whoever may not see a private berth or beacon on a list does not learn its name aboard either.</summary>
        public string Called(IServerPlayer to, Goal g)
        {
            if (g == null) return null;
            if (g.Berth != null && Berths.TryGet(g.Berth, out var b)) (g.Name, g.IsPublic, g.OwnerUid, g.GroupUids) = (b.Name, b.IsPublic, b.OwnerUid, b.GroupUids);
            else if (g.Beacon != default && Beacons.TryGet(g.Beacon, out var e)) (g.Name, g.IsPublic, g.OwnerUid, g.GroupUids) = (e.Name, e.IsPublic, e.OwnerUid, e.GroupUids);
            if (!Beacons.CanHear(g.IsPublic, g.OwnerUid, g.GroupUids, to.PlayerUID, BeaconRegistry.GroupsOf(to))) return Lang.GetL(to.LanguageCode, "horizonshulls:dest-private");
            return string.IsNullOrEmpty(g.Name) ? Lang.GetL(to.LanguageCode, "horizonshulls:berth-nameless") : g.Name;
        }

        /// <summary>Tells everybody aboard how the voyage ended.</summary>
        /// <summary>To everybody aboard, when nobody stands at the helm to read it.</summary>
        void Warn(Ship ship, string key)
        {
            foreach (var p in sapi.World.AllOnlinePlayers) if (p is IServerPlayer { Entity: not null } sp && atlas.Aboard(sp.Entity)?.Id == ship.Body.Id) Tell(sp, key);
        }

        void Announce(Ship ship, (string Key, Goal Goal) news)
        {
            foreach (var p in sapi.World.AllOnlinePlayers)
                if (p is IServerPlayer { Entity: not null } sp && (atlas.Aboard(sp.Entity)?.Id == ship.Body.Id || ship.Helmsman == sp.PlayerUID)) Tell(sp, news.Key, Called(sp, news.Goal));
        }
    }
}
