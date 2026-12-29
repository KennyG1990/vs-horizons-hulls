using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    [ProtoContract]
    public sealed class BerthRecord
    {
        [ProtoMember(1)] public int X;
        [ProtoMember(2)] public int Y;
        [ProtoMember(3)] public int Z;
        /// <summary>The side its arm points to, where the ships lie.</summary>
        [ProtoMember(4)] public string Side = "north";
        [ProtoMember(5)] public string Name = "";
        [ProtoMember(6)] public string OwnerUid = "";
        [ProtoMember(7)] public List<int> GroupUids = new();
        [ProtoMember(8)] public bool IsPublic;

        public BlockPos Pos => new(X, Y, Z, 0);
        public BlockFacing Outward => BlockFacing.FromCode(Side ?? "north") ?? BlockFacing.NORTH;
    }

    [ProtoContract]
    sealed class BerthBookDto
    {
        [ProtoMember(1)] public List<BerthRecord> Berths = new();
    }

    /// <summary>Every mooring berth of the world, also those whose land is not loaded, so that a ship can be sent to one far away. Kept in the savegame.</summary>
    public sealed class BerthBook
    {
        const string SaveKey = "horizonshulls.berths";
        readonly ICoreServerAPI sapi;
        readonly Dictionary<(int, int, int), BerthRecord> all = new();

        public BerthBook(ICoreServerAPI sapi) => this.sapi = sapi;
        public IReadOnlyCollection<BerthRecord> All => all.Values;

        static (int, int, int) Key(BlockPos p) => (p.X, p.Y, p.Z);
        public bool TryGet(BlockPos p, out BerthRecord rec) { rec = null; return p != null && p.dimension == 0 && all.TryGetValue(Key(p), out rec); }
        public bool Remove(BlockPos p) => p != null && p.dimension == 0 && all.Remove(Key(p));

        public void Put(BlockPos p, BlockFacing outward, string name, string ownerUid, IEnumerable<int> groups, bool isPublic)
        {
            if (p == null || p.dimension != 0) return;
            all[Key(p)] = new BerthRecord { X = p.X, Y = p.Y, Z = p.Z, Side = outward.Code, Name = name ?? "", OwnerUid = ownerUid ?? "", GroupUids = groups?.ToList() ?? new(), IsPublic = isPublic };
        }

        public void Load()
        {
            all.Clear();
            var raw = sapi?.WorldManager?.SaveGame?.GetData(SaveKey);
            if (raw == null || raw.Length == 0) return;
            try
            {
                using var ms = new MemoryStream(raw);
                foreach (var r in Serializer.Deserialize<BerthBookDto>(ms)?.Berths ?? new())
                {
                    r.GroupUids ??= new();
                    all[(r.X, r.Y, r.Z)] = r;
                }
            }
            catch (Exception e) { sapi.Logger.Warning("[horizonshulls] could not read the list of berths: " + e.Message); }
        }

        public void Save()
        {
            if (sapi?.WorldManager?.SaveGame == null) return;
            using var ms = new MemoryStream();
            Serializer.Serialize(ms, new BerthBookDto { Berths = all.Values.ToList() });
            sapi.WorldManager.SaveGame.StoreData(SaveKey, ms.ToArray());
        }
    }

    // ------------------------------------------------------------ what helm and server say to each other about where to go

    /// <summary>
    /// The place somebody chose at the helm, and who may know what it is called. It is looked up anew each time somebody is told, so it follows a berth that gets another name or is closed to others.
    /// When the berth or the beacon is gone, what was last known of it stays.
    /// </summary>
    public sealed class Goal
    {
        public BlockPos Berth;
        public Guid Beacon;
        public string Name = "", OwnerUid = "?";
        public bool IsPublic;
        public List<int> GroupUids;
    }

    public enum GoTo { Berth = 0, Beacon = 1 }
    public enum HelmOrder { Ask = 0, Go = 1, Stop = 2 }

    [ProtoContract]
    public sealed class Destination
    {
        [ProtoMember(1)] public GoTo Kind;
        [ProtoMember(2)] public string Id;
        [ProtoMember(3)] public string Name;
        [ProtoMember(4)] public int Distance;
        [ProtoMember(5)] public int Bearing;
        [ProtoMember(6)] public bool Taken;
    }

    /// <summary>What the helmsman may choose from.</summary>
    [ProtoContract]
    public sealed class OpenDestinations
    {
        [ProtoMember(1)] public string ShipId;
        [ProtoMember(2)] public List<Destination> Entries = new();
    }

    /// <summary>What the helmsman wants: the list, a place to go to, or to stop.</summary>
    [ProtoContract]
    public sealed class SetOut
    {
        [ProtoMember(1)] public string ShipId;
        [ProtoMember(2)] public HelmOrder Order;
        [ProtoMember(3)] public GoTo Kind;
        [ProtoMember(4)] public string Id;
    }
}
