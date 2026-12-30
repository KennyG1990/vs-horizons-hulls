using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls.Overview
{
    /// <summary>Server side of the ship overview: answers whoever looks a ship over. As long as nobody asks it does nothing.</summary>
    public sealed class OverviewYard : ModSystem
    {
        public const string Channel = "horizonshulls-overview";
        /// <summary>At most one answer in so many milliseconds for each player: about a ship under way, and about one that is still blocks and has to be looked through.</summary>
        public const long ShipEvery = 500, BuildEvery = 1500;
        const long Keep = 120000;

        ICoreServerAPI sapi; IAtlasPhysicsApi atlas; ShipYard yard; IServerNetworkChannel net;
        readonly Dictionary<string, long> asked = new(), askedBuild = new(), askedPlaces = new(), askedOwner = new();          // each kind of question by itself, or a refresh would swallow a click
        readonly Dictionary<string, (Gather.Build Build, long At)> builds = new();
        /// <summary>What the last answer cost the game's own thread, in milliseconds.</summary>
        public double Cost { get; private set; }

        public override double ExecuteOrder() => 0.55;
        public override void Start(ICoreAPI api) => api.Network.RegisterChannel(Channel).RegisterMessageType<OverviewAsk>().RegisterMessageType<OverviewReport>().RegisterMessageType<OverviewPlaces>();

        public override void StartServerSide(ICoreServerAPI api)
        {
            if (ShipYard.Rests(api)) return;
            sapi = api; atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null; yard = api.ModLoader.GetModSystem<ShipYard>(); net = api.Network.GetChannel(Channel);
            if (atlas == null) return;
            net.SetMessageHandler<OverviewAsk>(Answer);
            api.Event.PlayerDisconnect += p => { asked.Remove(p.PlayerUID); askedBuild.Remove(p.PlayerUID); askedPlaces.Remove(p.PlayerUID); askedOwner.Remove(p.PlayerUID); builds.Remove(p.PlayerUID); };
        }

        /// <summary>Whether this player may have another answer yet. Whoever asks more often gets none.</summary>
        public static bool Due(Dictionary<string, long> last, string who, long now, long every) { if (last.TryGetValue(who, out long was) && now - was < every && now >= was) return false; last[who] = now; return true; }

        // ------------------------------------------------------------ opened with a click

        public void Show(IServerPlayer by, Ship ship) { if (atlas != null && by != null && Due(asked, by.PlayerUID, sapi.World.ElapsedMilliseconds, ShipEvery)) Send(by, ship, true); }

        /// <summary>A click on a part of something that is still blocks.</summary>
        public void Show(IServerPlayer by, BlockPos part) { if (atlas != null && by != null && Due(askedBuild, by.PlayerUID, sapi.World.ElapsedMilliseconds, BuildEvery)) Survey(by, part); }

        // ------------------------------------------------------------ asked by the window

        void Answer(IServerPlayer by, OverviewAsk m)
        {
            if (by.Entity == null) return; if (m.Closed) { builds.Remove(by.PlayerUID); return; }
            long now = sapi.World.ElapsedMilliseconds;
            if (Guid.TryParse(m.Ship ?? "", out var id))
            {
                if (!Due(m.Everybody != null ? askedOwner : m.Piece > 0 ? askedPlaces : asked, by.PlayerUID, now, ShipEvery)) return;
                if (yard.Get(id) is not { } ship || !Near(by, ship)) { net.SendPacket(new OverviewReport { Gone = true, Ship = m.Ship }, by); return; }
                if (m.Everybody is { } all) yard.OpenToEverybody(by, ship, all);
                if (m.Piece > 0) net.SendPacket(Places(Weigh(ship), m), by); else Send(by, ship, m.Open);
                return;
            }
            if (m.At is not { Length: 3 } || !builds.TryGetValue(by.PlayerUID, out var known) || !known.Build.Origin.Equals(new BlockPos(m.At[0], m.At[1], m.At[2], 0)) || !(m.Piece > 0) || !Due(askedPlaces, by.PlayerUID, now, ShipEvery)) return;
            builds[by.PlayerUID] = (known.Build, now); Aside(() => Places(known.Build.Weigh(), m), a => net.SendPacket(a, by));
        }

        /// <summary>On board, or beside it.</summary>
        bool Near(IServerPlayer by, Ship ship)
        {
            var f = Frame.Of(ship.Body); var p = atlas.WhereAboard(by.Entity.EntityId, ship.Body.Id) ?? ship.Body.WorldToLocal(atlas.PosInWorld(by.Entity).XYZ); const double more = 10;
            return p.X > f.Low.X - more && p.X < f.High.X + more && p.Y > f.Low.Y - more && p.Y < f.High.Y + more && p.Z > f.Low.Z - more && p.Z < f.High.Z + more;
        }

        void Send(IServerPlayer by, Ship ship, bool open) { var r = Report(ship); r.Open = open; (r.Owner, r.Everybody, r.Switches) = yard.OwnerFor(by, ship); net.SendPacket(r, by); }

        void Survey(IServerPlayer by, BlockPos part)
        {
            long t = Stopwatch.GetTimestamp(); var build = Gather.Take(sapi, atlas, part, out var why); if (build == null) { by.SendIngameError("horizonshulls-scan", why); return; }
            string refused = build.Capstan == null ? Lang.GetL(by.LanguageCode, "horizonshulls:over-no-capstan") : yard.Ready(build.Capstan, by.LanguageCode, build.Blocks, build.BalloonSeeds.ToList())?[1];
            Cost = Stopwatch.GetElapsedTime(t).TotalMilliseconds; long now = sapi.World.ElapsedMilliseconds; if (builds.Count == 0) sapi.Event.RegisterCallback(Forget, (int)Keep); builds[by.PlayerUID] = (build, now);
            Aside(() => Report(build), r => { r.Open = true; r.Refused = refused; net.SendPacket(r, by); });
        }

        /// <summary>Drops what nobody has asked about for a while. Runs only as long as there is something.</summary>
        void Forget(float dt) { foreach (var (who, b) in builds.ToList()) if (sapi.World.ElapsedMilliseconds - b.At >= Keep) builds.Remove(who); if (builds.Count > 0) sapi.Event.RegisterCallback(Forget, (int)Keep); }

        void Aside<T>(System.Func<T> work, Action<T> then) => Task.Run(() =>
        {
            try { var done = work(); sapi.Event.EnqueueMainThreadTask(() => then(done), "horizonshulls-overview"); }
            catch (Exception e) { sapi.Logger.Warning("[horizonshulls] could not weigh a build: " + e); }
        });

        // ------------------------------------------------------------ the answers

        Balance Weigh(Ship ship) => Gather.Of(atlas, ship);

        public OverviewReport Report(Ship ship)
        {
            long t = Stopwatch.GetTimestamp(); var b = Weigh(ship); var hull = ship.Body;
            Vec3d[] Corners(ISubGridBody of) { var f = Frame.Of(of); return Enumerable.Range(0, 8).Select(i => hull.WorldToLocal(of.LocalToWorld(new Vec3d((i & 1) == 0 ? f.Low.X : f.High.X, (i & 2) == 0 ? f.Low.Y : f.High.Y, (i & 4) == 0 ? f.Low.Z : f.High.Z)))).ToArray(); }
            var r = OverviewReport.Of(b, ship.Balloons.Select(x => (Frame.Of(x), Corners(x)))); r.Ship = hull.Id.ToString("N"); r.Balloons = ship.Balloons.Count == 0 ? null : ship.Balloons.Select(x => x.Id.ToString("N")).ToArray();
            (r.Outside, r.Height, r.Flying, r.Afloat) = ((float)hull.OutsideCelsius, (float)(hull.LocalToWorld(new Vec3d(b.Weight.X, b.Frame.HullLow.Y, b.Weight.Z)).Y - sapi.World.SeaLevel), ship.Flying, hull.SubmergedBlocks > 0);
            var hInfo = Ship.InspectHeliLayout(ship.Drive, ship.Bow);
            r.HeliLayout = (int)hInfo.Layout;
            r.HeliTorqueImbalance = (float)hInfo.NetTorqueImbalance;
            Cost = Stopwatch.GetElapsedTime(t).TotalMilliseconds; return r;
        }

        public OverviewReport Report(Gather.Build build)
        {
            var b = build.Weigh(); var balloons = b.Balloons.Zip(build.Balloons, (p, x) => { var f = Frame.Of(p.Body); return (f, new[] { new Vec3d(f.Low.X, f.Low.Y, f.Low.Z) + x.From, new Vec3d(f.High.X, f.High.Y, f.High.Z) + x.From }); });
            var r = OverviewReport.Of(b, balloons); r.At = new[] { build.Origin.X, build.Origin.Y, build.Origin.Z };
            (r.Outside, r.Height) = ((float)b.Hull.OutsideCelsius, (float)(build.Origin.Y + b.Frame.HullLow.Y - build.Sea));
            r.HeliLayout = (int)build.HeliLayout;
            r.HeliTorqueImbalance = (float)build.HeliTorqueImbalance;
            return r;
        }

        public OverviewPlaces Places(Balance b, OverviewAsk m)
        {
            float kg = float.IsFinite(m.Piece) ? GameMath.Clamp(m.Piece, 1, 20000) : 100; bool air = m.Air && b.CanFly;
            var walk = b.Frame.Places(b.Hull);
            var (how, where, up) = b.Ballast(air, kg, walk);
            var shift = b.ShiftCargo(air, walk);
            return new OverviewPlaces
            {
                Outcome = how, Piece = kg, Air = air, Cells = where.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray(), Up = up,
                MoveFrom = shift is { } mv ? new[] { mv.From.X, mv.From.Y, mv.From.Z } : null,
                MoveTo = shift is { } mv2 ? new[] { mv2.To.X, mv2.To.Y, mv2.To.Z } : null,
                MoveCode = shift?.Code,
                MoveKg = (float)(shift?.TotalKg ?? 0),
                MoveUp = shift?.Up
            };
        }
    }
}
