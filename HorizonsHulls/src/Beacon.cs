using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AtlasCore.Api;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace HorizonsHulls
{
    public enum BeaconSignalState
    {
        None = 0,
        Locked = 1,
        Unpowered = 2,
        OutOfRange = 3,
        Private = 4,
        Removed = 5
    }

    public readonly struct BeaconNavResult
    {
        public static readonly BeaconNavResult Empty = new(BeaconSignalState.None, "", double.NaN, 0, false, 0, 0, 0);

        public readonly BeaconSignalState State;
        public readonly string Name;
        public readonly double BearingDeg;
        public readonly double Distance;
        public readonly bool VorMode;
        public readonly double CourseDeg;
        public readonly double Cdi;
        public readonly int ToFrom;

        public BeaconNavResult(BeaconSignalState state, string name, double bearingDeg, double distance, bool vorMode, double courseDeg, double cdi, int toFrom)
        {
            State = state;
            Name = name ?? "";
            BearingDeg = bearingDeg;
            Distance = distance;
            VorMode = vorMode;
            CourseDeg = courseDeg;
            Cdi = cdi;
            ToFrom = toFrom;
        }
    }

    /// <summary>Pure radio-horizon, compass bearing, and VOR radial math (zero allocations).</summary>
    public static class BeaconMath
    {
        public const double GroundRange = 2000.0;
        public const double HeightBonusPerRootBlock = 180.0;
        public const double VorFullScaleDeg = 10.0;

        /// <summary>Radio range in blocks: 2,000 b at ground/sea level, extending with both transmitter tower height and receiver flight altitude.</summary>
        public static double MaxRange(double txY, double rxY, double seaY)
        {
            double hTx = Math.Max(0.0, txY - seaY);
            double hRx = Math.Max(0.0, rxY - seaY);
            return GroundRange + HeightBonusPerRootBlock * Math.Sqrt(hTx) + HeightBonusPerRootBlock * Math.Sqrt(hRx);
        }

        /// <summary>True compass bearing in [0, 360) degrees clockwise from North (-Z = 0, +X = 90, +Z = 180, -X = 270).</summary>
        public static double BearingDeg(double fromX, double fromZ, double toX, double toZ)
        {
            double dx = toX - fromX, dz = toZ - fromZ;
            if (dx * dx + dz * dz < 1e-9) return 0.0;
            return GameMath.Mod(Math.Atan2(dx, -dz) * GameMath.RAD2DEG, 360.0);
        }

        /// <summary>Wraps an angle difference in degrees into [-180, +180).</summary>
        public static double WrapDeg(double deg)
        {
            double w = GameMath.Mod(deg + 180.0, 360.0) - 180.0;
            return w >= 180.0 ? w - 360.0 : w;
        }

        /// <summary>
        /// Computes VOR Course Deviation Indicator deflection in [-1, +1] (full scale at +-10 deg) and TO (+1) / FROM (-1) / abeam (0) flag
        /// for a ship whose bearing TO the station is <paramref name="bearingToDeg"/> with OBS course set to <paramref name="courseDeg"/>.
        /// Positive CDI means the chosen course line lies to the right when flying <paramref name="courseDeg"/>.
        /// </summary>
        public static void ComputeVor(double bearingToDeg, double courseDeg, out double cdi, out int toFrom)
        {
            double diff = WrapDeg(bearingToDeg - courseDeg);
            double abs = Math.Abs(diff);
            if (abs < 88.0)
            {
                toFrom = 1; // TO
                cdi = Math.Clamp(diff / VorFullScaleDeg, -1.0, 1.0);
            }
            else if (abs > 92.0)
            {
                toFrom = -1; // FROM
                double outDiff = WrapDeg(courseDeg + 180.0 - bearingToDeg);
                cdi = Math.Clamp(outDiff / VorFullScaleDeg, -1.0, 1.0);
            }
            else
            {
                toFrom = 0; // abeam cone of ambiguity
                cdi = 0.0;
            }
        }
    }

    // ------------------------------------------------------------ SaveGame & network DTOs

    [ProtoContract]
    public sealed class BeaconRecord
    {
        [ProtoMember(1)] public string IdStr = "";
        [ProtoMember(2)] public string Name = "Beacon";
        [ProtoMember(3)] public double X;
        [ProtoMember(4)] public double Y;
        [ProtoMember(5)] public double Z;
        [ProtoMember(6)] public string OwnerUid = "";
        [ProtoMember(7)] public List<int> GroupUids = new();
        [ProtoMember(8)] public bool IsPublic;
        [ProtoMember(9)] public bool Powered;
        [ProtoMember(10)] public string BodyIdStr = "";
        [ProtoMember(11)] public int LocalX;
        [ProtoMember(12)] public int LocalY;
        [ProtoMember(13)] public int LocalZ;

        [ProtoIgnore] public Guid Id;
        [ProtoIgnore] public Guid BodyId;

        public bool IsMoving => BodyId != Guid.Empty;
    }

    [ProtoContract]
    sealed class BeaconStoreDto
    {
        [ProtoMember(1)] public List<BeaconRecord> Beacons = new();
    }

    [ProtoContract]
    public sealed class OpenBeaconUi
    {
        [ProtoMember(1)] public string BeaconId;
        [ProtoMember(2)] public string ShipId;
        [ProtoMember(3)] public int X;
        [ProtoMember(4)] public int Y;
        [ProtoMember(5)] public int Z;
        [ProtoMember(6)] public string Name;
        [ProtoMember(7)] public bool IsPublic;
        [ProtoMember(8)] public bool Powered;
        [ProtoMember(9)] public bool CanEdit;
        [ProtoMember(10)] public int Rpm;
        [ProtoMember(11)] public int Range;
        /// <summary>The same window names a mooring berth. Powered then says that a ship lies there.</summary>
        [ProtoMember(12)] public bool IsBerth;
    }

    [ProtoContract]
    public sealed class UpdateBeaconConfig
    {
        [ProtoMember(1)] public string BeaconId;
        [ProtoMember(2)] public string ShipId;
        [ProtoMember(3)] public int X;
        [ProtoMember(4)] public int Y;
        [ProtoMember(5)] public int Z;
        [ProtoMember(6)] public string Name;
        [ProtoMember(7)] public bool IsPublic;
        [ProtoMember(8)] public bool IsBerth;
    }

    [ProtoContract]
    public sealed class BeaconListEntry
    {
        [ProtoMember(1)] public string BeaconId;
        [ProtoMember(2)] public string Name;
        [ProtoMember(3)] public int Distance;
        [ProtoMember(4)] public int Bearing;
        [ProtoMember(5)] public bool Powered;
        [ProtoMember(6)] public bool IsMoving;
        [ProtoMember(7)] public int State;
    }

    [ProtoContract]
    public sealed class OpenReceiverUi
    {
        [ProtoMember(1)] public string ShipId;
        [ProtoMember(2)] public string TunedId;
        [ProtoMember(3)] public bool VorMode;
        [ProtoMember(4)] public float CourseDeg;
        [ProtoMember(5)] public float HeadingDeg;
        [ProtoMember(6)] public List<BeaconListEntry> Entries = new();
    }

    [ProtoContract]
    public sealed class TuneReceiver
    {
        [ProtoMember(1)] public string ShipId;
        [ProtoMember(2)] public string TunedId;
        [ProtoMember(3)] public bool VorMode;
        [ProtoMember(4)] public float CourseDeg;
    }

    // ------------------------------------------------------------ Server-wide persistent beacon registry

    /// <summary>
    /// Server-side registry of every navigation beacon in the world (static bases and moving ships).
    /// Persists across SaveGame reload and keeps unloaded bases active using their last-known powered state.
    /// Designed for O(1) receiver lookup and &lt; 0.05 ms/tick across 100+ beacons.
    /// </summary>
    public sealed class BeaconRegistry
    {
        const string SaveKey = "horizonshulls.beacons";
        readonly ICoreServerAPI sapi;
        readonly Dictionary<Guid, BeaconRecord> byId = new();
        readonly List<BeaconRecord> list = new();
        readonly HashSet<Guid> seenMovingBuf = new();
        readonly BlockPos probe = new(0);
        int pruneCursor;
        bool dirty;

        public BeaconRegistry(ICoreServerAPI sapi) => this.sapi = sapi;

        public int Count => list.Count;
        public IReadOnlyList<BeaconRecord> All => list;

        /// <summary>
        /// The groups of a player that make friends: for private beacons and berths, ships, carts and harnesses alike. Only the server knows them.
        /// One that anybody can join by themselves is none of them, or a stranger would join it and have all that is only for its members.
        /// </summary>
        public static List<int> GroupsOf(IPlayer player)
        {
            var res = new List<int>(); var all = (player?.Entity?.World?.Api as ICoreServerAPI)?.Groups?.PlayerGroupsById;
            bool Anybodys(int id) => all != null && all.TryGetValue(id, out var g) && string.Equals(g?.JoinPolicy, "everyone", StringComparison.OrdinalIgnoreCase);
            if (player is IServerPlayer sp && sp.Groups != null)
            {
                for (int i = 0; i < sp.Groups.Length; i++)
                {
                    int gid = sp.Groups[i].GroupUid;
                    if (gid != 0 && !res.Contains(gid) && !Anybodys(gid)) res.Add(gid);
                }
            }
            return res;
        }

        /// <summary>A name as players may read it. The game takes angle brackets for markup, and a lone one can bring down whoever looks at the block.</summary>
        public static string CleanName(string raw, string otherwise = "Beacon")
        {
            if (string.IsNullOrWhiteSpace(raw)) return otherwise;
            var sb = new StringBuilder(Math.Min(32, raw.Length));
            foreach (char ch in raw.Trim())
            {
                if (ch < 32 || ch is ';' or '<' or '>') continue;
                sb.Append(ch);
                if (sb.Length >= 32) break;
            }
            return sb.ToString().Trim() is { Length: > 0 } name ? name : otherwise;
        }

        public void Load()
        {
            byId.Clear();
            list.Clear();
            dirty = false;
            var raw = sapi?.WorldManager?.SaveGame?.GetData(SaveKey);
            if (raw == null || raw.Length == 0) return;
            try
            {
                using var ms = new MemoryStream(raw);
                var dto = Serializer.Deserialize<BeaconStoreDto>(ms);
                if (dto?.Beacons == null) return;
                foreach (var rec in dto.Beacons)
                {
                    if (!Guid.TryParse(rec.IdStr, out var id) || id == Guid.Empty) continue;
                    rec.Id = id;
                    rec.BodyId = Guid.TryParse(rec.BodyIdStr, out var bid) ? bid : Guid.Empty;
                    rec.Name = CleanName(rec.Name);
                    rec.GroupUids ??= new List<int>();
                    if (!byId.ContainsKey(id))
                    {
                        byId[id] = rec;
                        list.Add(rec);
                    }
                }
            }
            catch (Exception e)
            {
                sapi.Logger.Warning("[horizonshulls] could not load beacon registry: " + e.Message);
            }
        }

        public void Save()
        {
            if (sapi?.WorldManager?.SaveGame == null) return;
            var dto = new BeaconStoreDto { Beacons = new List<BeaconRecord>(list.Count) };
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                r.IdStr = r.Id.ToString("N");
                r.BodyIdStr = r.BodyId == Guid.Empty ? "" : r.BodyId.ToString("N");
                dto.Beacons.Add(r);
            }
            using var ms = new MemoryStream();
            Serializer.Serialize(ms, dto);
            sapi.WorldManager.SaveGame.StoreData(SaveKey, ms.ToArray());
            dirty = false;
        }

        public bool TryGet(Guid id, out BeaconRecord rec) => byId.TryGetValue(id, out rec);

        public BeaconRecord UpsertStatic(Guid id, BlockPos pos, string name, string ownerUid, IReadOnlyCollection<int> groupUids, bool isPublic, bool powered)
        {
            if (id == Guid.Empty || pos == null) return null;
            if (!byId.TryGetValue(id, out var rec))
            {
                rec = new BeaconRecord { Id = id, IdStr = id.ToString("N") };
                byId[id] = rec;
                list.Add(rec);
            }
            rec.Name = CleanName(name);
            rec.X = pos.X + 0.5;
            rec.Y = pos.Y + 0.5;
            rec.Z = pos.Z + 0.5;
            rec.OwnerUid = ownerUid ?? "";
            SetGroups(rec, groupUids);
            rec.IsPublic = isPublic;
            rec.Powered = powered;
            rec.BodyId = Guid.Empty;
            rec.BodyIdStr = "";
            dirty = true;
            return rec;
        }

        public BeaconRecord UpsertAboard(Guid id, Guid bodyId, BlockPos cell, Vec3d worldPos, string name, string ownerUid, IReadOnlyCollection<int> groupUids, bool isPublic, bool powered)
        {
            if (id == Guid.Empty || bodyId == Guid.Empty || worldPos == null) return null;
            if (!byId.TryGetValue(id, out var rec))
            {
                rec = new BeaconRecord { Id = id, IdStr = id.ToString("N") };
                byId[id] = rec;
                list.Add(rec);
            }
            rec.Name = CleanName(name);
            rec.X = worldPos.X;
            rec.Y = worldPos.Y;
            rec.Z = worldPos.Z;
            rec.OwnerUid = ownerUid ?? "";
            SetGroups(rec, groupUids);
            rec.IsPublic = isPublic;
            rec.Powered = powered;
            rec.BodyId = bodyId;
            rec.BodyIdStr = bodyId.ToString("N");
            if (cell != null) { rec.LocalX = cell.X; rec.LocalY = cell.Y; rec.LocalZ = cell.Z; }
            dirty = true;
            return rec;
        }

        static void SetGroups(BeaconRecord rec, IReadOnlyCollection<int> groupUids)
        {
            rec.GroupUids ??= new List<int>();
            rec.GroupUids.Clear();
            if (groupUids == null) return;
            foreach (int g in groupUids)
                if (g != 0 && !rec.GroupUids.Contains(g)) rec.GroupUids.Add(g);
        }

        public bool Remove(Guid id)
        {
            if (!byId.Remove(id)) return false;
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].Id == id) { list.RemoveAt(i); break; }
            dirty = true;
            return true;
        }

        public bool UpdateConfig(Guid id, string name, bool isPublic, IReadOnlyCollection<int> groupUids = null)
        {
            if (!byId.TryGetValue(id, out var rec)) return false;
            rec.Name = CleanName(name);
            rec.IsPublic = isPublic;
            if (groupUids != null) SetGroups(rec, groupUids);
            dirty = true;
            return true;
        }

        /// <summary>Returns true if the given player (by UID and group memberships) is permitted to hear a beacon with these access attributes.</summary>
        public bool CanHear(bool isPublic, string ownerUid, IReadOnlyCollection<int> groupUids, string playerUid, IReadOnlyCollection<int> playerGroups)
        {
            if (isPublic) return true;
            if (string.IsNullOrEmpty(ownerUid)) return true; // unowned / world-placed beacon
            if (!string.IsNullOrEmpty(playerUid) && ownerUid == playerUid) return true;
            if (playerGroups == null || playerGroups.Count == 0) return false;
            // Check against live owner groups when owner is online, otherwise persisted owner group snapshot.
            if (sapi?.World?.PlayerByUid(ownerUid) is IServerPlayer onlineOwner && onlineOwner.Groups != null)
            {
                for (int i = 0; i < onlineOwner.Groups.Length; i++)
                {
                    int g = onlineOwner.Groups[i].GroupUid;
                    if (g != 0 && ContainsGroup(playerGroups, g)) return true;
                }
                return false;
            }
            if (groupUids != null)
            {
                foreach (int g in groupUids)
                    if (ContainsGroup(playerGroups, g)) return true;
            }
            return false;
        }

        /// <summary>Returns true if the given player (by UID and group memberships) is permitted to hear this beacon.</summary>
        public bool CanHear(BeaconRecord rec, string playerUid, IReadOnlyCollection<int> playerGroups) =>
            rec != null && CanHear(rec.IsPublic, rec.OwnerUid, rec.GroupUids, playerUid, playerGroups);

        /// <summary>Only the beacon owner (or a member of the owner's group, or anyone if unowned) may rename or change privacy.</summary>
        public bool CanEdit(string ownerUid, IReadOnlyCollection<int> groupUids, IServerPlayer player)
        {
            if (player == null) return false;
            if (string.IsNullOrEmpty(ownerUid) || ownerUid == player.PlayerUID) return true;
            var groups = GroupsOf(player);
            if (groups.Count == 0) return false;
            if (sapi?.World?.PlayerByUid(ownerUid) is IServerPlayer onlineOwner && onlineOwner.Groups != null)
            {
                for (int i = 0; i < onlineOwner.Groups.Length; i++)
                    if (onlineOwner.Groups[i].GroupUid != 0 && groups.Contains(onlineOwner.Groups[i].GroupUid)) return true;
                return false;
            }
            return groupUids != null && groupUids.Any(groups.Contains);
        }

        /// <summary>Only the beacon owner (or a member of the owner's group, or anyone if unowned) may rename or change privacy.</summary>
        public bool CanEdit(BeaconRecord rec, IServerPlayer player) =>
            rec != null && CanEdit(rec.OwnerUid, rec.GroupUids, player);

        static bool ContainsGroup(IReadOnlyCollection<int> groups, int target)
        {
            if (groups is List<int> l) return l.Contains(target);
            foreach (int g in groups) if (g == target) return true;
            return false;
        }

        /// <summary>Evaluates a ship's tuned receiver in O(1) time (zero allocations).</summary>
        public BeaconNavResult EvaluateNav(Ship ship, string listenerUid, IReadOnlyCollection<int> listenerGroups, double seaY)
        {
            if (ship == null || !ship.HasReceiver || ship.NavBeaconId == Guid.Empty) return BeaconNavResult.Empty;
            if (!byId.TryGetValue(ship.NavBeaconId, out var rec))
            {
                if (!CanHear(ship.NavLastPublic, ship.NavLastOwnerUid, ship.NavLastGroupUids, listenerUid, listenerGroups))
                    return new BeaconNavResult(BeaconSignalState.Private, "", double.NaN, 0, ship.NavVorMode, ship.NavCourseDeg, 0, 0);
                return new BeaconNavResult(BeaconSignalState.Removed, ship.NavLastName, double.NaN, 0, ship.NavVorMode, ship.NavCourseDeg, 0, 0);
            }
            if (!CanHear(rec, listenerUid, listenerGroups))
                return new BeaconNavResult(BeaconSignalState.Private, "", double.NaN, 0, ship.NavVorMode, ship.NavCourseDeg, 0, 0);
            ship.UpdateNavCache(rec.Name, rec.IsPublic, rec.OwnerUid, rec.GroupUids);
            if (!rec.Powered)
                return new BeaconNavResult(BeaconSignalState.Unpowered, rec.Name, double.NaN, 0, ship.NavVorMode, ship.NavCourseDeg, 0, 0);

            var pos = ship.Body.Position;
            double dx = rec.X - pos.X, dz = rec.Z - pos.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            double maxRange = BeaconMath.MaxRange(rec.Y, pos.Y, seaY);
            if (dist > maxRange)
                return new BeaconNavResult(BeaconSignalState.OutOfRange, rec.Name, double.NaN, dist, ship.NavVorMode, ship.NavCourseDeg, 0, 0);

            double bearing = BeaconMath.BearingDeg(pos.X, pos.Z, rec.X, rec.Z);
            double cdi = 0; int toFrom = 0;
            if (ship.NavVorMode) BeaconMath.ComputeVor(bearing, ship.NavCourseDeg, out cdi, out toFrom);
            return new BeaconNavResult(BeaconSignalState.Locked, rec.Name, bearing, dist, ship.NavVorMode, ship.NavCourseDeg, cdi, toFrom);
        }

        /// <summary>Builds the list of beacons currently audible to a player from a ship's position (for ReceiverDialog).</summary>
        public List<BeaconListEntry> ListAudible(Ship ship, string playerUid, IReadOnlyCollection<int> playerGroups, double seaY)
        {
            var entries = new List<BeaconListEntry>();
            if (ship == null) return entries;
            var pos = ship.Body.Position;
            string selectedStr = ship.NavBeaconId == Guid.Empty ? "" : ship.NavBeaconId.ToString("N");
            for (int i = 0; i < list.Count; i++)
            {
                var rec = list[i];
                if (rec.BodyId == ship.Body.Id) continue; // do not home onto a beacon mounted on your own hull
                if (!CanHear(rec, playerUid, playerGroups)) continue;
                double dx = rec.X - pos.X, dz = rec.Z - pos.Z;
                double dist = Math.Sqrt(dx * dx + dz * dz);
                double maxRange = BeaconMath.MaxRange(rec.Y, pos.Y, seaY);
                bool selected = rec.Id == ship.NavBeaconId;
                BeaconSignalState state = !rec.Powered
                    ? BeaconSignalState.Unpowered
                    : dist > maxRange ? BeaconSignalState.OutOfRange : BeaconSignalState.Locked;
                if (!selected && state != BeaconSignalState.Locked) continue;
                bool locked = state == BeaconSignalState.Locked;
                entries.Add(new BeaconListEntry
                {
                    BeaconId = rec.Id.ToString("N"),
                    Name = rec.Name,
                    Distance = locked ? (int)Math.Round(dist) : -1,
                    Bearing = locked ? (int)Math.Round(BeaconMath.BearingDeg(pos.X, pos.Z, rec.X, rec.Z)) % 360 : -1,
                    Powered = locked,
                    IsMoving = rec.IsMoving,
                    State = (int)state
                });
            }
            entries.Sort((a, b) =>
            {
                bool aSel = a.BeaconId == selectedStr, bSel = b.BeaconId == selectedStr;
                if (aSel != bSel) return aSel ? -1 : 1;
                return a.Distance.CompareTo(b.Distance);
            });
            return entries;
        }

        /// <summary>
        /// Steps moving ship beacons and lazily prunes broken static beacons in currently loaded chunks.
        /// Never removes static beacons whose chunk is unloaded!
        /// </summary>
        public void Step(IReadOnlyList<Ship> ships, IBlockAccessor ba, IAtlasPhysicsApi atlas)
        {
            seenMovingBuf.Clear();
            if (ships != null && atlas != null && ba != null)
            {
                for (int i = 0; i < ships.Count; i++)
                {
                    var ship = ships[i];
                    var cells = ship.BeaconCells;
                    if (cells.Count == 0) continue;
                    for (int j = 0; j < cells.Count; j++)
                    {
                        var cell = cells[j];
                        var live = atlas.LivePos(ship.Body.Id, cell.X, cell.Y, cell.Z);
                        if (live == null || ba.GetBlockEntity(live) is not BlockEntityBeacon be) continue;
                        if (be.BeaconId == Guid.Empty)
                        {
                            be.EnsureId();
                            ship.Body.SetBlockEntityData(cell.X, cell.Y, cell.Z, be.ExportNbt());
                        }
                        seenMovingBuf.Add(be.BeaconId);
                        var worldPos = ship.Body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
                        double shaftRad = ship.ShaftSpeedAt(cell.X, cell.Y - 1, cell.Z, BlockFacing.UP);
                        bool powered = be.Power?.IsPowered == true || shaftRad >= 0.5;
                        UpsertAboard(be.BeaconId, ship.Body.Id, cell, worldPos, be.BeaconName, be.OwnerUid, be.GroupUids, be.IsPublic, powered);
                    }
                }
            }

            // Remove moving beacons whose ship body or block is gone; lazily validate up to 16 static beacons in loaded chunks.
            int checks = 0;
            int total = list.Count;
            if (total == 0) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var rec = list[i];
                if (rec.BodyId != Guid.Empty && !seenMovingBuf.Contains(rec.Id))
                {
                    // Only remove if body itself is gone or block was removed while body still exists
                    if (atlas == null || atlas.GetBody(rec.BodyId) == null || atlas.GetBody(rec.BodyId).GetBlockCode(rec.LocalX, rec.LocalY, rec.LocalZ) != "horizonshulls:beacon")
                    {
                        byId.Remove(rec.Id);
                        list.RemoveAt(i);
                        dirty = true;
                    }
                }
            }
            if (ba == null || list.Count == 0) return;
            int limit = Math.Min(16, list.Count);
            while (checks < limit && list.Count > 0)
            {
                pruneCursor %= list.Count;
                var rec = list[pruneCursor];
                checks++;
                if (rec.BodyId == Guid.Empty)
                {
                    probe.Set((int)Math.Floor(rec.X), (int)Math.Floor(rec.Y), (int)Math.Floor(rec.Z));
                    if (ba.GetChunkAtBlockPos(probe) != null && ba.GetBlock(probe)?.Code?.Path != "beacon")
                    {
                        byId.Remove(rec.Id);
                        list.RemoveAt(pruneCursor);
                        dirty = true;
                        continue;
                    }
                }
                pruneCursor++;
            }
        }

        public bool IsDirty => dirty;
    }

    // ------------------------------------------------------------ Block, Mechanical Power Behavior & BlockEntity

    public sealed class BlockBeacon : BlockMPBase
    {
        public override bool HasMechPowerConnectorAt(IWorldAccessor world, BlockPos pos, BlockFacing face, BlockMPBase forBlock) => face == BlockFacing.DOWN;
        public override void DidConnectAt(IWorldAccessor world, BlockPos pos, BlockFacing face) { }

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer byPlayer, ItemStack stack, BlockSelection sel, ref string failureCode)
        {
            if (!base.TryPlaceBlock(world, byPlayer, stack, sel, ref failureCode)) return false;
            tryConnect(world, byPlayer, sel.Position, BlockFacing.DOWN);
            if (world.BlockAccessor.GetBlockEntity(sel.Position) is BlockEntityBeacon be)
                be.InitializeOwner(byPlayer);
            return true;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api)) return false;
            if (byPlayer is IServerPlayer sp)
                world.Api.ModLoader.GetModSystem<ShipYard>()?.UseBeacon(sp, blockSel.Position);
            return true;
        }

        public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1f)
        {
            if (world.Side == EnumAppSide.Server && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityBeacon be)
                world.Api.ModLoader.GetModSystem<ShipYard>()?.Beacons?.Remove(be.BeaconId);
            base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[] { new WorldInteraction { ActionLangCode = "horizonshulls:use-beacon", MouseButton = EnumMouseButton.Right } };
        }
    }

    public sealed class BEBehaviorBeaconPower : BEBehaviorMPBase
    {
        public const double MinSpeed = 0.015;

        public BEBehaviorBeaconPower(BlockEntity be) : base(be) => OutFacingForNetworkDiscovery = BlockFacing.DOWN;

        public override void Initialize(ICoreAPI api, JsonObject properties)
        {
            base.Initialize(api, properties);
            AxisSign = new[] { 0, 1, 0 };
        }

        public double Speed => Math.Abs((Network?.Speed ?? 0) * GearedRatio);
        public double Rpm => Speed * 5.0 * 60.0 / GameMath.TWOPI;
        public bool IsPowered => Speed >= MinSpeed;

        public override float GetResistance() => 0.004f;
        protected override CompositeShape GetShape() => null;
        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator) { base.OnTesselation(mesher, tesselator); return false; }
        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder sb) { }
    }

    public sealed class BlockEntityBeacon : BlockEntity
    {
        public Guid BeaconId { get; private set; }
        public string BeaconName { get; set; } = "Beacon";
        public string OwnerUid { get; private set; } = "";
        public List<int> GroupUids { get; private set; } = new();
        public bool IsPublic { get; set; }
        public bool LastPowered { get; private set; }

        public BEBehaviorBeaconPower Power => GetBehavior<BEBehaviorBeaconPower>();
        bool registered;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (ShipYard.Rests(api)) return;
            if (api is ICoreServerAPI)
                RegisterGameTickListener(PollPower, 250, api.World.Rand.Next(250));
        }

        public void EnsureId()
        {
            if (BeaconId == Guid.Empty) { BeaconId = Guid.NewGuid(); MarkDirty(false); }
        }

        public void InitializeOwner(IPlayer by)
        {
            EnsureId();
            OwnerUid = by?.PlayerUID ?? "";
            GroupUids = BeaconRegistry.GroupsOf(by);
            if (Api is ICoreServerAPI && Pos.dimension == 0)
                SyncStatic(Power?.IsPowered == true, force: true);
            MarkDirty(true);
        }

        public void Configure(string name, bool isPublic)
        {
            BeaconName = BeaconRegistry.CleanName(name);
            IsPublic = isPublic;
            if (Api is ICoreServerAPI && Pos.dimension == 0)
                SyncStatic(Power?.IsPowered == true, force: true);
            MarkDirty(true);
        }

        public bool RefreshOwnerGroups(IServerPlayer player)
        {
            if (player == null || string.IsNullOrEmpty(OwnerUid) || player.PlayerUID != OwnerUid) return false;
            GroupUids = BeaconRegistry.GroupsOf(player);
            MarkDirty(false);
            return true;
        }

        public byte[] ExportNbt()
        {
            var tree = new TreeAttribute();
            ToTreeAttributes(tree);
            return tree.ToBytes();
        }

        void PollPower(float dt)
        {
            if (Pos.dimension != 0) return;
            SyncStatic(Power?.IsPowered == true, force: !registered);
        }

        public void SyncStatic(bool powered, bool force = false)
        {
            if (Api is not ICoreServerAPI sapi || Pos.dimension != 0) return;
            EnsureId();
            if (!force && registered && powered == LastPowered) return;
            LastPowered = powered;
            registered = true;
            sapi.ModLoader.GetModSystem<ShipYard>()?.Beacons?.UpsertStatic(BeaconId, Pos, BeaconName, OwnerUid, GroupUids, IsPublic, powered);
            MarkDirty(false);
        }

        public override void OnBlockRemoved()
        {
            if (Api is ICoreServerAPI sapi && Pos.dimension == 0 && BeaconId != Guid.Empty)
                sapi.ModLoader.GetModSystem<ShipYard>()?.Beacons?.Remove(BeaconId);
            base.OnBlockRemoved();
        }

        public override void OnBlockUnloaded()
        {
            // Persist last-known powered state so unloaded bases keep transmitting cleanly.
            if (Api is ICoreServerAPI && Pos.dimension == 0 && BeaconId != Guid.Empty)
                SyncStatic(LastPowered, force: true);
            base.OnBlockUnloaded();
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (BeaconId != Guid.Empty) tree.SetString("beaconId", BeaconId.ToString("N"));
            tree.SetString("beaconName", BeaconName ?? "Beacon");
            tree.SetString("ownerUid", OwnerUid ?? "");
            tree.SetString("groupUids", GroupUids == null || GroupUids.Count == 0 ? "" : string.Join(",", GroupUids));
            tree.SetBool("isPublic", IsPublic);
            tree.SetBool("lastPowered", LastPowered);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            Guid prevId = BeaconId;
            if (Guid.TryParse(tree.GetString("beaconId", ""), out var id) && id != Guid.Empty) BeaconId = id;
            if (prevId != Guid.Empty && prevId != BeaconId && Api is ICoreServerAPI sapiPrev)
                sapiPrev.ModLoader.GetModSystem<ShipYard>()?.Beacons?.Remove(prevId);
            BeaconName = BeaconRegistry.CleanName(tree.GetString("beaconName", "Beacon"));
            OwnerUid = tree.GetString("ownerUid", "");
            GroupUids = new List<int>();
            string gs = tree.GetString("groupUids", "");
            if (!string.IsNullOrEmpty(gs))
            {
                foreach (string part in gs.Split(','))
                    if (int.TryParse(part, out int gid) && gid != 0 && !GroupUids.Contains(gid)) GroupUids.Add(gid);
            }
            IsPublic = tree.GetBool("isPublic", false);
            LastPowered = tree.GetBool("lastPowered", false);
            registered = false;
            if (Api is ICoreServerAPI && Pos.dimension == 0 && BeaconId != Guid.Empty)
                SyncStatic(LastPowered, force: true);
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            dsc.AppendLine(Lang.Get("horizonshulls:beacon-info-name", BeaconName));
            dsc.AppendLine(Lang.Get("horizonshulls:beacon-info-privacy", Lang.Get(IsPublic ? "horizonshulls:beacon-ui-privacy-public" : "horizonshulls:beacon-ui-privacy-private")));
            var p = Power;
            if (p != null && p.IsPowered)
            {
                int range = (int)Math.Round(BeaconMath.MaxRange(Pos.Y + 0.5, Api.World.SeaLevel, Api.World.SeaLevel));
                dsc.AppendLine(Lang.Get("horizonshulls:beacon-status-on", (int)Math.Round(p.Rpm), range));
            }
            else dsc.AppendLine(Lang.Get("horizonshulls:beacon-status-off"));
        }
    }
}
