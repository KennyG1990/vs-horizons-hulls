using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>Puts a part on a free place on the deck near the helm.</summary>
        BlockPos Mount(Ship s, string code)
        {
            var taken = s.Body.GetBlockPositions().Select(p => (p.X, p.Y, p.Z)).ToHashSet(); var helm = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm"));
            for (int far = 1; far < 6; far++) for (int x = -far; x <= far; x++) for (int z = -far; z <= far; z++)
            {
                var at = (helm.X + x, helm.Y, helm.Z + z); if (taken.Contains(at) || !taken.Contains((at.Item1, at.Y - 1, at.Item3))) continue;
                s.Body.SetBlock(at.Item1, at.Y, at.Item3, code); return new BlockPos(at.Item1, at.Y, at.Item3, 0);
            }
            return null;
        }

        void TakeHelm(Somebody who, Ship s) { s.Helmsman = who.Player.PlayerUID; s.Helm ??= s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm")).Copy(); }

        void Quay(BlockPos at) { var ba = sapi.World.BlockAccessor; for (int x = -2; x <= 2; x++) for (int z = -2; z <= 0; z++) ba.SetBlock(h.Id("game:rock-granite"), at.AddCopy(x, -1, z)); }

        /// <summary>The helmsman chooses a place. The server lets go of a helmsman who is not connected, so the test player takes the helm for each order.</summary>
        string Order(Somebody who, Ship s, SetOut m) { m.ShipId ??= s.Body.Id.ToString(); TakeHelm(who, s); who.Told.Clear(); yard.HandleSetOut(who.Player, m); s.Helmsman = null; return who.Told.LastOrDefault()?.Replace("horizonshulls-", "") ?? ""; }

        /// <summary>Who sees which places at the helm, who may send the ship there, and that she gets to a beacon and stays (#53).</summary>
        IEnumerable<double> Destinations()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; bool there = false;
            sapi.WorldManager.LoadChunkColumnPriority((h.O.X - 80) >> 5, (h.O.Z - 100) >> 5, (h.O.X + 260) >> 5, (h.O.Z + 100) >> 5, new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => there = true }); for (int i = 0; i < 300 && !there; i++) yield return .1; yield return 1;
            Somebody captain = Person("captain", 990201), stranger = Person("stranger", 990202); foreach (var b in yard.Berths.All.ToList()) yard.Berths.Remove(b.Pos);
            BlockPos mine = new(h.O.X - 40, h.Surface + 16, h.O.Z - 14, 0), open = new(h.O.X + 150, h.Surface + 20, h.O.Z - 14, 0), old = new(h.O.X + 60, h.Surface + 16, h.O.Z - 30, 0);
            foreach (var q in new[] { mine, open, old }) { Quay(q); ba.SetBlock(0, q); }
            string Place(Somebody who, BlockPos at) { string why = ""; var block = sapi.World.GetBlock(new AssetLocation("horizonshulls:berth-north")); who.Body.Pos.SetPos(at.X + .5, at.Y, at.Z - 1.5); return block.TryPlaceBlock(sapi.World, who.Player, new ItemStack(block), new BlockSelection { Position = at.Copy(), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }, ref why) ? "" : why; }
            string placed = Place(captain, mine) + Place(captain, open); ba.SetBlock(h.Id("horizonshulls:berth-south"), old); yield return .6;
            void Name(Somebody who, BlockPos at, string name, bool all) { who.Body.Pos.SetPos(at.X + .5, at.Y, at.Z + 2.5); yard.HandleBeaconConfig(who.Player, new UpdateBeaconConfig { IsBerth = true, X = at.X, Y = at.Y, Z = at.Z, Name = name, IsPublic = all }); }
            Name(captain, mine, "Home", false); Name(captain, open, "Market", true); Name(stranger, mine, "Stolen", true);
            BlockEntityBerth Be(BlockPos p) => ba.GetBlockEntity(p) as BlockEntityBerth;
            Check("a berth belongs to whoever placed it, and only they name it", placed == "" && yard.Berths.All.Count == 3 && Be(mine)?.OwnerUid == "captain" && Be(mine).BerthName == "Home" && !Be(mine).IsPublic && Be(open)?.IsPublic == true && stranger.Told.LastOrDefault()?.EndsWith("berth-ui-readonly") == true,
                $"{placed} {yard.Berths.All.Count} berths, {Be(mine)?.OwnerUid} {Be(mine)?.BerthName}, the stranger was told {stranger.Told.LastOrDefault()}");
            yard.Berths.Save(); yard.Berths.Load(); var kept = yard.Berths.TryGet(mine, out var r) ? r : null;
            Check("the list of berths is kept", yard.Berths.All.Count == 3 && kept?.Name == "Home" && kept.OwnerUid == "captain" && kept.Outward == Be(mine).Outward && !kept.IsPublic, $"{kept?.Name} of {kept?.OwnerUid}, ships lie {kept?.Side}");

            var s = Flyer(20, h.Surface, 40); yield return .3; Up(s, 22); foreach (var p in s.Body.GetBlockPositions().ToList()) if (s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:steersman")) s.Body.SetBlock(p.X, p.Y, p.Z, "game:air");
            Run(.2); string Id(BlockPos p) => $"{p.X},{p.Y},{p.Z}"; SetOut To(BlockPos p) => new() { Order = HelmOrder.Go, Kind = GoTo.Berth, Id = Id(p) };
            string none = Order(captain, s, To(open)); bool stayed = !s.Trip.Running; var man = Mount(s, "horizonshulls:steersman-east"); Run(.2);
            string mill = Guid.NewGuid().ToString("N"), off = Guid.NewGuid().ToString("N"), secret = Guid.NewGuid().ToString("N"); var bc = new BlockPos(h.O.X + 210, h.Surface + 9, h.O.Z + 40, 0);
            void Mill() => yard.Beacons.UpsertStatic(Guid.Parse(mill), bc, "Mill", "", null, true, true); Mill(); yard.Beacons.UpsertStatic(Guid.Parse(off), bc.AddCopy(0, 0, 9), "Off", "", null, true, false); yard.Beacons.UpsertStatic(Guid.Parse(secret), bc.AddCopy(0, 0, 18), "Secret", "captain", null, false, true);
            string List(Somebody who) => string.Join(" ", yard.DestinationsFor(who.Player, s).Select(d => d.Name == "" ? "(old)" : d.Name)); string deaf = List(captain); Mount(s, "horizonshulls:receiver-north"); Run(.2); string all = List(captain), his = List(stranger);
            Check("no steersman, no voyage", stayed && none == "no-steersman" && man != null && s.HasSteersman, $"told {none}");
            Check("the list has the own berths and the open ones, nearest first, and beacons only with a receiver", deaf.Split(' ').OrderBy(x => x).SequenceEqual(new[] { "(old)", "Home", "Market" }) && all.Split(' ').OrderBy(x => x).SequenceEqual(new[] { "(old)", "Home", "Market", "Mill", "Secret" }) && his.Split(' ').OrderBy(x => x).SequenceEqual(new[] { "(old)", "Market", "Mill" }) && yard.DestinationsFor(captain.Player, s) is { } l && l.SequenceEqual(l.OrderBy(d => d.Distance)),
                $"without a receiver: {deaf}; with one: {all}; a stranger: {his}");
            string a = Order(stranger, s, To(mine)); bool a1 = s.Trip.Running; string b1 = Order(stranger, s, new SetOut { Order = HelmOrder.Go, Kind = GoTo.Beacon, Id = secret }); bool b2 = s.Trip.Running; string c1 = Order(captain, s, new SetOut { Order = HelmOrder.Go, Kind = GoTo.Beacon, Id = off });
            stranger.Told.Clear(); TakeHelm(captain, s); yard.HandleSetOut(stranger.Player, new SetOut { ShipId = s.Body.Id.ToString(), Order = HelmOrder.Go, Kind = GoTo.Berth, Id = Id(open) }); s.Helmsman = null; bool d1 = s.Trip.Running; foreach (string bad in new[] { null, "", "1,2", "x,y,z", "1,2,3", "99999999999,1,1" }) { Order(captain, s, new SetOut { Order = HelmOrder.Go, Kind = GoTo.Berth, Id = bad }); Order(captain, s, new SetOut { Order = HelmOrder.Go, Kind = GoTo.Beacon, Id = bad }); d1 |= s.Trip.Running; }
            var claim = new LandClaim { OwnedByPlayerUid = "captain", LastKnownOwnerName = "captain", ProtectionLevel = 1, Areas = { new Cuboidi(open.X - 1, open.Y - 1, open.Z - 1, open.X + 1, open.Y + 1, open.Z + 1) } }; sapi.World.Claims.Add(claim); string theirs = List(stranger); Order(stranger, s, To(open)); bool e1 = s.Trip.Running; sapi.World.Claims.Remove(claim);
            Check("nobody sends her to a place that is not on their list, or from beside the helm, or onto claimed land", !a1 && a == "voyage-no-berth" && !b2 && b1 == "voyage-no-beacon" && c1 == "voyage-no-beacon" && !d1 && !e1 && !theirs.Contains("Market"), $"private berth {a}, private beacon {b1}, silent beacon {c1}, from beside the helm or with nonsense {d1}, claimed {e1}, on the list {theirs}");
            // a name must not break the text of the game, and a private one stays private aboard
            Name(captain, mine, "</>", false); string bare = Be(mine).BerthName; Name(captain, mine, " <b>Ho;me/> ", false); string plain = Be(mine).BerthName; Name(captain, mine, "Home", false); Order(captain, s, To(mine)); string own = yard.Called(captain.Player, s.Trip.Goal), other = yard.Called(stranger.Player, s.Trip.Goal); s.Trip.StopHere();
            Check("no markup in a name, and a stranger at the helm does not learn a private one", bare == "/" && plain == "bHome/" && own == "Home" && other != "" && !other.Contains("Home"), $"'{bare}' '{plain}', the owner reads '{own}', the stranger '{other}'");

            // the rudder takes her back, and so does the button
            string set = Order(captain, s, To(open)); bool on = s.Trip.Running && yard.Called(captain.Player, s.Trip.Goal) == "Market"; Run(30); TakeHelm(captain, s); typeof(ShipYard).GetMethod("Steer", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(yard, new object[] { captain.Player, new HelmInput { SetRudder = true, Rudder = .2f } }); s.Helmsman = null;
            bool back = !s.Trip.Running && s.Trip.Goal == null && Math.Abs(s.Steer - .2) < .01; Order(captain, s, To(open)); Run(40); bool again = s.Trip.Running; Order(captain, s, new SetOut { Order = HelmOrder.Stop }); var at0 = s.Body.Position.Clone(); double wild = 0; bool stopped = !s.Trip.Running && (s.Man.On & Holds.Place) != 0;
            for (int i = 0; i < 120; i++) { Run(1); if (i > 60) wild = Math.Max(wild, Math.Sqrt(Math.Pow(s.Body.Position.X - at0.X, 2) + Math.Pow(s.Body.Position.Z - at0.Z, 2))); if (i % 20 == 0) yield return .02; } double rose = s.Body.Position.Y - at0.Y;
            Check("the rudder gives her back to the helmsman, and stopping holds her where she is", set == "voyage-off" && on && back && again && stopped && wild < 40 && Math.Abs(rose) < 4, $"told {set}, back {back}, stopped {stopped}, never more than {wild:0.0} blocks from there and {rose:0.0} higher after two minutes"); yield return .05;

            // to the beacon, with and without wind
            foreach (var (wx, wz) in new[] { (0.0, 0.0), (3, 1), (-3, 0) })
            {
                Blow(_ => new Vec3d()); s.Trip.CancelVoyage(); s.Man.Release(Holds.Heading | Holds.Speed | Holds.Place); s.Body.SetPose(new Vec3d(h.O.X + 20, h.Surface + 24 + s.Keel, h.O.Z + 30), s.Trip.UprightQuat(.6)); Here(s); Run(2); Blow(_ => new Vec3d(wx, 0, wz));
                Mill();          // the list drops a beacon without a block when its land is loaded
                string go = Order(captain, s, new SetOut { Order = HelmOrder.Go, Kind = GoTo.Beacon, Id = mill }); int sec = 0; string news = ""; double Off() => Math.Sqrt(Math.Pow(s.Body.Position.X - bc.X - .5, 2) + Math.Pow(s.Body.Position.Z - bc.Z - .5, 2));
                while (sec < 450 && s.Trip.Running) { Run(1); sec++; if (sec % 20 == 0) yield return .02; } double came = Off(), most = 0, keel = s.Body.Position.Y - s.Keel - bc.Y; string how = $"{s.Trip.State} {s.Trip.LastError}"; bool here = s.Trip.State == VoyageState.Arrived; double end = 0; for (int i = 0; i < 300; i++) { Run(1); most = Math.Max(most, Off()); if (i >= 240) end = Math.Max(end, Off()); if (i % 20 == 0) yield return .02; } double low = s.Body.Position.Y - s.Keel - bc.Y;
                Check(FormattableString.Invariant($"to a beacon with a wind of {wx} {wz}, and she stays near it"), go == "voyage-off" && here && came < 21 && end < 35 && low > 6, $"{how} after {sec} s, {came:0.0} from it and {keel:0.0} above it, swung out to {most:0.0} from it while she turned into the wind, in the fifth minute at most {end:0.0} from it and {low:0.0} above it"); yield return .05;
            }

            // to the berth, and a berth that is gone
            Blow(_ => new Vec3d()); s.Trip.CancelVoyage(); s.Man.Release(Holds.Heading | Holds.Speed | Holds.Place); s.Body.SetPose(new Vec3d(h.O.X - 20, h.Surface + 24 + s.Keel, h.O.Z + 30), s.Trip.UprightQuat(0)); Here(s); Run(2); Blow(_ => new Vec3d(2, 0, 1)); Order(captain, s, To(open)); int t = 0; while (t < 450 && (s.Trip.Running || s.Trip.ActiveBerth && !s.Trip.Clamped)) { Run(1); t++; if (t % 20 == 0) yield return .02; } bool lies = s.Trip.Clamped && open.Equals(s.Trip.BerthPos); string left = List(captain);
            Check("chosen at the helm, she goes to the berth and lies there", lies && !left.Contains("Market"), $"{s.Trip.State} {s.Trip.LastError} after {t} s; the list at the berth: {left}");
            // let go while the lines draw her in, by hand ashore, by the button at the helm and by breaking the berth
            string News() { var n = typeof(Voyage).GetField("News", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(s.Trip); return n == null ? "" : (((string, Goal))n).Item1; }
            foreach (string how in new[] { "ashore", "helm", "broken" })
            {
                s.Trip.Undock(0); s.Trip.CancelVoyage(); s.Man.Release(Holds.Heading | Holds.Speed | Holds.Place); Blow(_ => new Vec3d()); s.Body.SetPose(new Vec3d(open.X + 60, open.Y + 4 + s.Keel, open.Z + 60), s.Trip.UprightQuat(0)); Here(s); Run(2); Blow(_ => new Vec3d(2, 0, 1));
                Order(captain, s, To(open)); int w = 0; while (w < 300 && !s.Trip.ActiveBerth && s.Trip.Running) { Run(.5); w++; if (w % 40 == 0) yield return .02; } bool drawn = s.Trip.ActiveBerth && !s.Trip.Clamped; if (how == "ashore") yard.UseBerth(null, open, Be(open).Outward); else if (how == "helm") Order(captain, s, new SetOut { Order = HelmOrder.Stop }); else ba.SetBlock(0, open);
                string news = News(); var let = s.Body.Position.Clone(); double farthest = 0; bool again2 = false; for (int i = 0; i < 90; i++) { Run(1); again2 |= s.Trip.ActiveBerth; farthest = Math.Max(farthest, Math.Sqrt(Math.Pow(s.Body.Position.X - let.X, 2) + Math.Pow(s.Body.Position.Z - let.Z, 2))); if (i % 20 == 0) yield return .02; }
                Check($"let go while she is drawn in ({how}), she keeps to the place and is not taken again", drawn && !again2 && !s.Trip.Running && (s.Man.On & Holds.Place) != 0 && farthest < 170 && news == (how == "ashore" ? "voyage-released" : how == "broken" ? "voyage-no-berth" : ""), $"drawn in {drawn} after {w / 2} s, told '{news}', taken again {again2}, holds {s.Man.On}, at most {farthest:0.0} blocks from there in 90 s"); yield return .05;
            }
            // without the clockwork steersman nobody takes her there
            Mill(); Order(captain, s, new SetOut { Order = HelmOrder.Go, Kind = GoTo.Beacon, Id = mill }); Run(5); bool sails = s.Trip.Running; s.Body.SetBlock(man.X, man.Y, man.Z, "game:air"); Run(1); Check("when the steersman is taken away on the voyage, it ends", sails && !s.Trip.Running && s.Trip.LastError == "no-steersman" && s.Throttle == 0, $"{sails} {s.Trip.State} {s.Trip.LastError}, steam {s.Throttle:0.00}");
            ba.SetBlock(h.Id("horizonshulls:berth-north"), open); Mount(s, "horizonshulls:steersman-east"); yield return .4;
            ba.SetBlock(0, mine); yield return .3; string gone = Order(captain, s, To(mine)); Check("a berth that was taken away is off the list, and nobody sends her there", !yard.Berths.TryGet(mine, out _) && gone == "voyage-no-berth" && !s.Trip.Running, $"told {gone}");
            foreach (string g in new[] { mill, off, secret }) yard.Beacons.Remove(Guid.Parse(g)); Clear(); Blow(_ => new Vec3d()); foreach (var q in new[] { mine, open, old }) { ba.SetBlock(0, q); for (int x = -2; x <= 2; x++) for (int z = -2; z <= 0; z++) ba.SetBlock(0, q.AddCopy(x, -1, z)); }
        }

        /// <summary>She sets out from close by, on any side of the quay. The wind carries her away while she turns, and she must not take that for being stuck.</summary>
        IEnumerable<double> NearStarts()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; bool there = false;
            sapi.WorldManager.LoadChunkColumnPriority((h.O.X - 140) >> 5, (h.O.Z - 160) >> 5, (h.O.X + 300) >> 5, (h.O.Z + 160) >> 5, new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => there = true }); for (int i = 0; i < 300 && !there; i++) yield return .1; yield return 1;
            var quay = new BlockPos(h.O.X + 80, h.Surface + 26, h.O.Z - 14, 0); Quay(quay); ba.SetBlock(h.Id("horizonshulls:berth-south"), quay); yield return .6;
            var s = Flyer(20, h.Surface, 40); yield return .3; Up(s, 22); var goal = (ba.GetBlockEntity(quay) as BlockEntityBerth); var outward = goal.Outward.Normalf; int late = 0;
            foreach (var (wx, wz) in new[] { (2.2, 1.0), (-1.0, 2.2) }) foreach (int side in new[] { 0, 90, 180, 270 })
            {
                double turn = side * GameMath.DEG2RAD, ox = outward.X * Math.Cos(turn) - outward.Z * Math.Sin(turn), oz = outward.X * Math.Sin(turn) + outward.Z * Math.Cos(turn);
                s.Trip.Undock(0); s.Trip.CancelVoyage(); s.Man.Release(Holds.Heading | Holds.Speed | Holds.Place); Blow(_ => new Vec3d()); s.Body.SetPose(new Vec3d(quay.X + .5 + ox * 28, quay.Y - 10 + s.Keel, quay.Z + .5 + oz * 28), s.Trip.UprightQuat(1)); Here(s); Run(2); Blow(_ => new Vec3d(wx, 0, wz));
                string last = ""; string Told(bool now = false) { object Of(string f) => typeof(Voyage).GetField(f, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(s.Trip); var p = s.Body.Position; return !now && last != "" ? last : FormattableString.Invariant($"{(p.X - quay.X - .5) * outward.X + (p.Z - quay.Z - .5) * outward.Z:0.0} in front of the quay, {(p.X - quay.X - .5) * outward.Z - (p.Z - quay.Z - .5) * outward.X:0.0} along it, keel {p.Y - s.Keel - quay.Y:0.0} over it, wants {s.Trip.TargetKeelY - quay.Y:0.0}, over {Of("over")} under {Of("under")} too high {Of("tooHigh")} sight {Of("sight")} waits {Of("wait")}, speed {s.Body.LinearVelocity.Length():0.00}, heading {Heading(s):0}, steam {s.Throttle * 100:0}, climb held {s.HeldHeight:0.0}, contacts {s.Body.OnGround}"); }
                var go = yard.GoToBerth(s.Body.Id, quay); var log = new List<string>(); int t = 0; double step = 0; while (t < 600 && (s.Trip.Running || s.Trip.ActiveBerth && !s.Trip.Clamped)) { var was = s.Body.Position.Clone(); Run(1); step = Math.Max(step, was.DistanceTo(s.Body.Position)); if (++t % 20 == 0) { log.Add($"{s.Trip.Left:0}"); last = Told(true); yield return .02; } }
                Check(FormattableString.Invariant($"sets out 28 blocks from the quay, {side} degrees round from its front, in a wind of {wx} {wz}"), go[0] == "underway" && s.Trip.Clamped && quay.Equals(s.Trip.BerthPos) && step < 12, $"{s.Trip.State} {s.Trip.LastError} after {t} s, at most {step:0.0} blocks in a second, blocks to go every 20 s: {string.Join(" ", log)}{(s.Trip.Clamped ? "" : "; " + Told())}"); late = Math.Max(late, t); yield return .02;
            }
            Clear(); Blow(null); ba.SetBlock(0, quay); for (int x = -2; x <= 2; x++) for (int z = -2; z <= 0; z++) ba.SetBlock(0, quay.AddCopy(x, -1, z));
        }

        // ------------------------------------------------------------ to a berth whose land is not loaded, over a restart

        static readonly Vec3i FarBerth = new(620, 18, -14);

        IEnumerable<double> BeforeDestinationRestart()
        {
            Clear(); Calm(); bool there = false; var ba = sapi.World.BlockAccessor; var far = new BlockPos(h.O.X + FarBerth.X, h.Surface + FarBerth.Y, h.O.Z + FarBerth.Z, 0);
            sapi.WorldManager.LoadChunkColumnPriority((far.X - 40) >> 5, (far.Z - 40) >> 5, (far.X + 40) >> 5, (far.Z + 40) >> 5, new ChunkLoadOptions { OnLoaded = () => there = true }); for (int i = 0; i < 300 && !there; i++) yield return .1; yield return .5;
            Quay(far); ba.SetBlock(h.Id("horizonshulls:berth-south"), far); yield return .4; if (ba.GetBlockEntity(far) is BlockEntityBerth be) { be.BelongsTo(Person("captain", 990203).Player); be.Configure("Far Harbour", false, null); }
            var s = Flyer(20, h.Surface, 0); yield return .3; Up(s, 20); Mount(s, "horizonshulls:steersman-east"); Run(1); Log($"BEFORE DESTINATION RESTART {yard.Berths.All.Count} berths, steersman {s.HasSteersman}"); yield return .3;
        }

        IEnumerable<double> AfterDestinationRestart()
        {
            Calm(); yield return 1; var ba = sapi.World.BlockAccessor; var far = new BlockPos(h.O.X + FarBerth.X, h.Surface + FarBerth.Y, h.O.Z + FarBerth.Z, 0); bool unloaded = ba.GetChunkAtBlockPos(far) == null;
            var body = atlas.GetAllBodies().FirstOrDefault(b => yard.Get(b.Id)?.HasSteersman == true); var s = body == null ? null : yard.Get(body.Id); if (s == null) { Check("the ship is there after the restart", false, $"missing"); yield break; }
            var captain = Person("captain", 990203); var list = yard.DestinationsFor(captain.Player, s); var pick = list.FirstOrDefault(d => d.Name == "Far Harbour"); string told = pick == null ? "" : Order(captain, s, new SetOut { Order = HelmOrder.Go, Kind = pick.Kind, Id = pick.Id });
            Check("after a restart the far berth is on the list, though its land is not loaded", unloaded && pick is { Distance: > 550 } && told == "voyage-off" && s.Trip.Running, $"unloaded {unloaded}, {string.Join(", ", list.Select(d => $"{d.Name} {d.Bearing} {d.Distance}"))}, told {told}");
            // what is written down for the next restart
            var tag = body.Tags.TryGetValue(Ship.VoyageTag, out var v) ? v : ""; s.Trip.RestoreVoyageTag(tag); bool same = !tag.Contains("Harbour") && yard.Called(captain.Player, s.Trip.Goal) == "Far Harbour" && far.Equals(s.Trip.TargetBerth) && s.Trip.Running;
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance); int sec = 0;
            while (sec < 600 && (s.Trip.Running || s.Trip.ActiveBerth && !s.Trip.Clamped))
            {
                var ahead = new BlockPos((int)body.Position.X + 24, (int)body.Position.Y, (int)body.Position.Z, 0);
                if (ba.GetChunkAtBlockPos(ahead) == null) { tick.Invoke(sys, new object[] { .05f }); for (int w = 0; w < 40 && ba.GetChunkAtBlockPos(ahead) == null; w++) yield return .05; }
                for (int k = 0; k < 20; k++) tick.Invoke(sys, new object[] { .05f }); if (++sec % 4 == 0) yield return .02;
            }
            Check("she knows her place again from what is saved, and gets there", same && s.Trip.Clamped && far.Equals(s.Trip.BerthPos), $"name kept {same}, {s.Trip.State} {s.Trip.LastError} after {sec} s"); Clear();
        }
    }
}
