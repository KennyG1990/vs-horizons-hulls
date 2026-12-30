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
    /// <summary>
    /// Whose ship it is: whoever cast her off first. Everybody: they have opened her to all. The groups are those they were in when they last cast her off or took her helm, and only speak for somebody this server knows nothing about.
    /// Afloat it is written on the ship, laid up in her capstan. A ship without one belongs to nobody.
    /// </summary>
    internal sealed record ShipOwner(string Uid, IReadOnlyList<int> Groups, bool Everybody)
    {
        public static ShipOwner Of(IServerPlayer by, bool everybody = false) => new(by.PlayerUID, BeaconRegistry.GroupsOf(by), everybody);

        /// <summary>The player comes last, so that whatever a player id is made of can stand in it.</summary>
        public string Write() => $"{(Everybody ? 1 : 0)};{string.Join(",", Groups)};{Uid}";
        public static ShipOwner Read(string text) =>
            text?.Split(';', 3) is { Length: 3 } t && t[2].Length > 0 ? new(t[2], t[1].Split(',').Select(g => int.TryParse(g, out int id) ? id : 0).Where(id => id != 0).ToList(), t[0] == "1") : null;
    }

    /// <summary>What the game knows about players who may not be here now.</summary>
    internal static class Players
    {
        public static string NameOf(ICoreServerAPI api, string uid) => api.PlayerData?.GetPlayerDataByUid(uid)?.LastKnownPlayername ?? "?";

        /// <summary>
        /// Whether somebody shares a group with the owner of a ship or a harness. A group counts as it is now: whoever joins later is a friend, whoever has left is none. One that anybody can join by themselves makes no friends, or a stranger would join and sail away.
        /// The groups that were written down with the thing only speak for an owner this server knows nothing about. SledWerks and RopeWerks go by the same rule.
        /// </summary>
        public static bool Friends(ICoreServerAPI api, IServerPlayer by, string uid, IEnumerable<int> written = null)
        {
            var mine = BeaconRegistry.GroupsOf(by); mine.RemoveAll(g => Anybodys(api, g)); if (mine.Count == 0) return false;
            IEnumerable<int> theirs = api.World.PlayerByUid(uid) is IServerPlayer { Groups: not null } there ? BeaconRegistry.GroupsOf(there) : api.PlayerData?.GetPlayerDataByUid(uid)?.PlayerGroupMemberships?.Keys;
            return (theirs ?? written)?.Any(mine.Contains) == true;
        }
        static bool Anybodys(ICoreServerAPI api, int group) => api.Groups?.PlayerGroupsById is { } all && all.TryGetValue(group, out var g) && string.Equals(g?.JoinPolicy, "everyone", StringComparison.OrdinalIgnoreCase);

        /// <summary>The game writes down when somebody joins, by the real calendar. Of somebody it knows nothing about, nobody can say that they are gone.</summary>
        public static bool LongAway(ICoreServerAPI api, string uid) => !api.World.AllOnlinePlayers.Any(p => p.PlayerUID == uid)
            && DateTime.TryParse(api.PlayerData?.GetPlayerDataByUid(uid)?.LastJoinDate, out var last) && (DateTime.UtcNow - last).TotalDays > DraftSystem.AwayDays;
    }

    public sealed partial class Ship
    {
        /// <summary>What <see cref="ShipOwner.Write"/> gives. Other mods read it and write it, so name and form stay.</summary>
        public const string OwnerTag = "horizonshulls.owner";
        internal ShipOwner Owner { get => Body.Tags.TryGetValue(OwnerTag, out var text) ? ShipOwner.Read(text) : null; set => Body.SetTag(OwnerTag, value?.Write()); }

        /// <summary>She lies on the ground with her capstan under water, and either a cabin is full of water or her helm is under as well. A deep boat that has only run aground is dry inside and no wreck, and a submarine lies on the bottom on purpose.</summary>
        internal bool Wrecked => !Flying && Body.OnGround && Under(capstanAt) && (WorstFloodShare > .5 || !CanDive && Under(helmCell) && !Dry(helmCell));
        /// <summary>In a cabin without much water in it.</summary>
        bool Dry(BlockPos c) { foreach (var room in Body.Cavities) if (!room.IsTank && room.Water < .5 * room.Volume && (room.Contains(c.X, c.Y, c.Z) || room.Contains(c.X, c.Y + 1, c.Z))) return true; return false; }
        bool Under(BlockPos cell) => cell != null && Body.LocalToWorld(new Vec3d(cell.X + .5, cell.Y + 1, cell.Z + .5)).Y < Body.WaterSurfaceY;
        internal Vec3d AnchorAt => anchor?.At;
    }

    public sealed partial class ShipYard
    {
        // ------------------------------------------------------------ whose ship it is, and who may handle her. Asked once for each click and each broken capstan, never in between.

        /// <summary>The owner, their group, and anybody in creative mode. Only they open a ship to everybody.</summary>
        bool Belongs(IServerPlayer by, ShipOwner owner) => by.WorldData.CurrentGameMode == EnumGameMode.Creative || owner.Uid == by.PlayerUID || Players.Friends(sapi, by, owner.Uid, owner.Groups);

        /// <summary>Whose ship it is now. A hull that another mod has raised as a ship comes without a name on her, but the capstan aboard still knows it.</summary>
        ShipOwner OwnerOf(Ship ship)
        {
            if (ship.Owner is { } owner) return owner;
            if (ship.CapstanCell is { } c && atlas.LivePos(ship.Body.Id, c.X, c.Y, c.Z) is { } at && sapi.World.BlockAccessor.GetBlockEntity(at) is CapstanEntity { Owner: { } name }) ship.Owner = name;
            return ship.Owner;
        }

        /// <summary>
        /// Whether this player may handle a ship. Everybody may when nobody's name is on her, when her owner has opened her to everybody, or has not been here for a month.
        /// Whoever may not is told whose she is. Another mod asks for nobody, and is never refused.
        /// </summary>
        bool Handles(IServerPlayer by, ShipOwner owner) { if (May(by, owner)) return true; Tell(by, "ship-not-yours", Players.NameOf(sapi, owner.Uid)); return false; }
        bool May(IServerPlayer by, ShipOwner owner) => by == null || owner == null || owner.Everybody || Belongs(by, owner) || Players.LongAway(sapi, owner.Uid);
        /// <summary>The same for anything that floats or flies. What is no ship belongs to nobody.</summary>
        internal bool Handles(IServerPlayer by, ISubGridBody body) => Get(body.Id) is not { } ship || Handles(by, ship);
        bool Handles(IServerPlayer by, Ship ship) => by == null || Handles(by, OwnerOf(ship));
        /// <summary>A ship with an owner whom this player may stand in for. Not told: it is only asked whether the land has a say.</summary>
        internal bool Theirs(IServerPlayer by, ISubGridBody body) => Get(body.Id) is { } ship && OwnerOf(ship) is { } owner && Belongs(by, owner);
        internal bool Handles(IServerPlayer by, BlockPos part) => atlas == null || !atlas.TryFindAboard(part, out var body, out _) || Handles(by, body);

        /// <summary>
        /// In a claimed harbour its owner works the capstan of a strange ship, or she could block it for good: weighs her anchor, and casts her off. It is their harbour where her capstan or her anchor lies on their land.
        /// They lay her up only as a wreck. A ship that sails would be theirs in two clicks.
        /// </summary>
        bool WorksCapstan(IServerPlayer by, Ship ship, bool layUp = false) => by != null && (!layUp || ship.Wrecked) && (Owns(by, ship.Hawse) || Owns(by, ship.AnchorAt)) || Handles(by, ship);
        bool Owns(IServerPlayer by, Vec3d at) => at != null && Owns(by, new BlockPos((int)Math.Floor(at.X), (int)Math.Floor(at.Y), (int)Math.Floor(at.Z), 0));
        bool Owns(IServerPlayer by, BlockPos land) =>
            sapi.World.Claims?.Get(land)?.Any(c => c.OwnedByPlayerUid == by.PlayerUID || c.OwnedByPlayerGroupUid != 0 && BeaconRegistry.GroupsOf(by).Contains((int)c.OwnedByPlayerGroupUid)) == true;

        /// <summary>
        /// Every capstan in the hull and in the balloons on its ropes is asked, or a second one would be the way round the first. Returns whose ship she is from now on: of whoever casts her off when there is no name.
        /// Somebody else's name goes before one's own, so that nobody makes a strange ship theirs by joining their own boat to it.
        /// </summary>
        bool CastsOff(IServerPlayer by, BlockPos capstan, IReadOnlyCollection<BlockPos> all, out ShipOwner owner, out bool first)
        {
            var named = Named(all).OrderBy(c => c.Pos.Equals(capstan) ? 0 : 1).ToList(); first = false; owner = named.FirstOrDefault()?.Owner;
            if (by == null) return true;
            foreach (var c in named)
            {
                if (Owns(by, c.Pos) || May(by, c.Owner)) continue;
                // Somebody whose own name is in the other capstan has two ships in one hull. "Join their group" would be no help to them.
                Tell(by, named.Exists(o => Belongs(by, o.Owner)) ? "ship-joined" : "ship-not-yours", Players.NameOf(sapi, c.Owner.Uid)); return false;
            }
            owner = named.Find(c => !Belongs(by, c.Owner))?.Owner ?? owner; first = owner == null;
            if (first || owner.Uid == by.PlayerUID) owner = ShipOwner.Of(by, owner?.Everybody == true);
            return true;
        }

        /// <summary>
        /// The capstans with a name in them among these blocks, and those within two blocks of them that stand on no ship of their own: whoever takes the planks away from around a capstan has not made the ship nobody's.
        /// A ship that lies alongside keeps her capstan to herself. The game keeps a list of such blocks for every chunk, so nothing is searched block by block.
        /// </summary>
        List<CapstanEntity> Named(IReadOnlyCollection<BlockPos> all)
        {
            const int near = 2, Few = 10; int size = GlobalConstants.ChunkSize; var ba = sapi.World.BlockAccessor; var set = all as HashSet<BlockPos> ?? new HashSet<BlockPos>(all); var named = new List<CapstanEntity>();
            if (set.Count == 0) return named;
            int x0 = int.MaxValue, y0 = x0, z0 = x0, x1 = int.MinValue, y1 = x1, z1 = x1;
            foreach (var p in set) { int y = p.InternalY; if (p.X < x0) x0 = p.X; if (p.X > x1) x1 = p.X; if (y < y0) y0 = y; if (y > y1) y1 = y; if (p.Z < z0) z0 = p.Z; if (p.Z > z1) z1 = p.Z; }
            for (int x = (x0 - near) / size; x <= (x1 + near) / size; x++) for (int y = Math.Max(0, y0 - near) / size; y <= (y1 + near) / size; y++) for (int z = (z0 - near) / size; z <= (z1 + near) / size; z++)
                foreach (var be in ba.GetChunk(x, y, z)?.BlockEntities?.Values.ToArray() ?? Array.Empty<BlockEntity>())
                    if (be is CapstanEntity { Owner: not null } c && (set.Contains(c.Pos) || Close(c.Pos) && CutOff(c.Pos))) named.Add(c);
            return named;
            bool Close(BlockPos p) { for (int x = -near; x <= near; x++) for (int y = -near; y <= near; y++) for (int z = -near; z <= near; z++) if (set.Contains(p.AddCopy(x, y, z))) return true; return false; }
            // Her helm stands near her capstan, so it is among the blocks also where the build goes on for too long. A helm set down beside a capstan that stands alone makes no ship of it.
            bool CutOff(BlockPos p) { atlas.TryScanBuild(p, Reach, out var hull, out _); return hull.Count < Few || !hull.Any(h => ba.GetBlock(h) is BlockShipPart { Part: "helm" }); }
        }

        /// <summary>
        /// Whether this player may make something else than a ship of these blocks: a cart, a load, something raised from the bottom. Whoever may not is told whose ship it is.
        /// Other mods find it without needing this one, on the server: ObjectCache["horizonshulls.mayassemble"], a System.Func&lt;IServerPlayer, IReadOnlyCollection&lt;BlockPos&gt;, bool&gt;. And ObjectCache["horizonshulls.mayhandle"],
        /// a System.Func&lt;IServerPlayer, Guid, bool&gt;, says whether they may handle the ship with this id. What is no ship, everybody may.
        /// </summary>
        internal bool MayTake(IServerPlayer by, IReadOnlyCollection<BlockPos> blocks) => by == null || Named(blocks).All(c => Handles(by, c.Owner));

        /// <summary>Once for each ship. Whoever has always been alone in the world need not hear of owners.</summary>
        void TellOwner(IServerPlayer by) { if (sapi.PlayerData.PlayerDataByUid.Count > 1) by.SendMessage(GlobalConstants.GeneralChatGroup, Lang.GetL(by.LanguageCode, "horizonshulls:ship-yours"), EnumChatType.Notification); }

        /// <summary>
        /// The capstan has the name in it, so nobody takes it out who may not handle the ship, ashore, afloat or on a cart. Not even when she is open to everybody: with a new one she would be theirs. The game puts it back before the player's eyes.
        /// On their own land the owner of a claim may once her helm is gone: that is the end of clearing a wreck away.
        /// </summary>
        void AskBeforeBreaking(IServerPlayer by, BlockSelection sel, ref float drops, ref EnumHandling handling)
        {
            var ba = sapi.World.BlockAccessor; if (by == null || sel?.Position is not { } at || ba.GetBlock(at) is not BlockShipPart { Part: "capstan" }) return;
            bool aboard = atlas.TryFindAboard(at, out var body, out _); var owner = aboard && Get(body.Id) is { } ship ? OwnerOf(ship) : (ba.GetBlockEntity(at) as CapstanEntity)?.Owner;
            if (owner is { Everybody: true }) owner = owner with { Everybody = false };
            if (May(by, owner) || !aboard && Owns(by, at) && atlas.TryScanBuild(at, Reach, out var hull, out _) && !hull.Any(p => ba.GetBlock(p) is BlockShipPart { Part: "helm" })) return;
            Handles(by, owner); handling = EnumHandling.PreventDefault;
        }

        /// <summary>The switch in the overview. Whoever has the helm and may not keep it is taken off it.</summary>
        internal void OpenToEverybody(IServerPlayer by, Ship ship, bool open)
        {
            if (OwnerOf(ship) is not { } owner || owner.Everybody == open || !Belongs(by, owner)) return;
            ship.Owner = owner with { Everybody = open }; Sound("effect/latch", ship.Body.Position);
            if (!open) AskHelmsman(ship);
        }

        void AskHelmsman(Ship ship) { if (ship.Helmsman != null && (sapi.World.PlayerByUid(ship.Helmsman) is not IServerPlayer steers || !Handles(steers, ship))) LetGo(ship); }
        /// <summary>After a long time away the owner is back. Whoever had their ship meanwhile gives the helm back.</summary>
        void OwnerIsBack(IServerPlayer owner) { foreach (var ship in ships.Values) if (OwnerOf(ship)?.Uid == owner.PlayerUID) AskHelmsman(ship); }

        /// <summary>What the overview says about it: the owner's name, whether she is open to everybody, and whether this player may change that.</summary>
        internal (string Name, bool Everybody, bool Switches) OwnerFor(IServerPlayer by, Ship ship) => OwnerOf(ship) is { } o ? (Players.NameOf(sapi, o.Uid), o.Everybody, Belongs(by, o)) : (null, false, false);
    }
}
