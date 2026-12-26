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
    public sealed class ShipYard : ModSystem, IForceProvider
    {
        const int Reach = 64;                   // how far a hull may stretch from its capstan
        ICoreServerAPI sapi;
        IAtlasPhysicsApi atlas;
        IServerNetworkChannel net;
        readonly Dictionary<Guid, Ship> ships = new();
        /// <summary>Who reads which instrument board without steering.</summary>
        readonly Dictionary<string, (Ship Ship, BlockPos Board)> readers = new();

        public string ProviderId => "horizonshulls.ships";
        public override double ExecuteOrder() => 0.5;

        public override void Start(ICoreAPI api)
        {
            api.RegisterItemClass("HorizonsHulls.Adze", typeof(ItemAdze)); api.RegisterItemClass("HorizonsHulls.Canvas", typeof(ItemCanvas));
            api.RegisterBlockClass("HorizonsHulls.ShipPart", typeof(BlockShipPart));
            api.RegisterBlockClass("HorizonsHulls.Sail", typeof(BlockSail));
            api.RegisterBlockClass("HorizonsHulls.Engine", typeof(BlockEngine));
            api.RegisterBlockClass("HorizonsHulls.Propeller", typeof(BlockPropeller));
            api.RegisterBlockClass("HorizonsHulls.Rudder", typeof(BlockRudder));
            api.RegisterBlockClass("HorizonsHulls.Hub", typeof(BlockHub));
            api.RegisterBlockEntityClass("HorizonsHulls.Hub", typeof(HubEntity));
            api.RegisterBlockClass("HorizonsHulls.Gearbox", typeof(BlockGearbox));
            api.RegisterBlockClass("HorizonsHulls.CrossGear", typeof(BlockCrossGear));
            api.RegisterBlockClass("HorizonsHulls.Nacelle", typeof(BlockNacelle));
            api.RegisterBlockClass("HorizonsHulls.WingRoot", typeof(BlockWingRoot));
            api.RegisterBlockClass("HorizonsHulls.MillHead", typeof(BlockMillHead));
            api.RegisterBlockEntityBehaviorClass("HorizonsHulls.MillHead", typeof(MillHead));
            api.RegisterBlockClass("HorizonsHulls.Burner", typeof(BlockBurner));
            api.RegisterBlockClass("HorizonsHulls.Mouth", typeof(BlockMouth));
            api.RegisterBlockEntityClass("HorizonsHulls.Mouth", typeof(MouthEntity));
            api.RegisterBlockClass("HorizonsHulls.Rigging", typeof(BlockRigging));
            api.RegisterBlockClass("HorizonsHulls.Planking", typeof(BlockPlanking));
            api.RegisterBlockClass("HorizonsHulls.Timber", typeof(BlockTimber));
            api.RegisterBlockClass("HorizonsHulls.BalloonCloth", typeof(BlockBalloonCloth));
            api.Network.RegisterChannel("horizonshulls").RegisterMessageType<UsePart>().RegisterMessageType<HelmInput>().RegisterMessageType<HelmStatus>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) { api.Logger.Error("[horizonshulls] Atlas Core is missing, ships will not work."); return; }
            atlas.RegisterForceProvider(this);
            net = api.Network.GetChannel("horizonshulls");
            net.SetMessageHandler<UsePart>((p, m) =>
            {
                if (Guid.TryParse(m.Ship, out var id)) { if (Get(id) is { } ship) Use(p, ship, new BlockPos(m.X, m.Y, m.Z, 0), m.Sneak); return; }
                if (!string.IsNullOrEmpty(m.Ship)) return;
                var at = new BlockPos(m.X, m.Y % BlockPos.DimensionBoundary, m.Z, m.Y / BlockPos.DimensionBoundary);
                if (sapi.World.BlockAccessor.GetBlock(at) is BlockShipPart part && p.Entity != null && p.Entity.Pos.XYZ.DistanceTo(at.ToVec3d().Add(.5, .5, .5)) < p.WorldData.PickingRange + 3) UseInWorld(p, at, part, m.Sneak);
            });
            net.SetMessageHandler<HelmInput>(Steer);
            api.ObjectCache["horizonshulls.ready"] = (System.Func<BlockPos, string, string[]>)((capstan, language) => Ready(capstan, language));
            api.Event.RegisterGameTickListener(WatchHelms, 150);
            api.Event.PlayerDisconnect += p => { foreach (var s in ships.Values) if (s.Helmsman == p.PlayerUID) LetGo(s); readers.Remove(p.PlayerUID); };
        }

        public override void Dispose() { atlas?.UnregisterForceProvider(ProviderId); base.Dispose(); }

        public Ship Get(Guid id)
        {
            var body = atlas.GetBody(id);
            if (body == null) { ships.Remove(id); return null; }
            if (ships.TryGetValue(id, out var s) && ReferenceEquals(s.Body, body)) return s;
            s = Ship.From(body, atlas);
            if (s != null) ships[id] = s;
            return s;
        }

        public void ApplyForces(ISubGridBody body, double dt, ICoreServerAPI api)
        {
            Get(body.Id)?.Work(dt, api);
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
                case "sail":
                    sapi.World.BlockAccessor.ExchangeBlock(sapi.World.GetBlock(part.CodeWithVariant("state", Next(part.Variant["state"]))).Id, pos);
                    Sound("effect/ropestretch", pos.ToVec3d());
                    break;
            }
        }

        static string Next(string state) => state == "furled" ? "half" : state == "half" ? "full" : "furled";

        /// <summary>What stands round a capstan, and what keeps it from casting off. Refused is null when nothing does.</summary>
        sealed record Survey(BlockPos Helm, List<BlockPos> Balloons, string Refused, params object[] With);

        /// <param name="by">Whose rights count. Without anybody only the ship itself does.</param>
        /// <param name="blocks">What is built onto it, and one block of each balloon on ropes, for whoever has looked already.</param>
        Survey Look(IServerPlayer by, BlockPos capstan, List<BlockPos> blocks = null, List<BlockPos> balloons = null)
        {
            var ba = sapi.World.BlockAccessor; Survey No(string why, params object[] with) => new(null, null, why, with);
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
            bool airship = (balloons.Count > 0 || blocks.Any(Cloth)) && blocks.Any(p => ba.GetBlock(p).Code.Path.StartsWith("burner"));
            // Rotors that lift do as well as a balloon, and so do wings, on something with an engine.
            bool lifted = blocks.Any(p => ba.GetBlock(p).Code is { Domain: "horizonshulls" } c && (c.Path.StartsWith("wingroot-") || c.Path is "hub-up" or "hub-down" && ba.GetBlockEntity(p) is HubEntity { Pieces.Count: > 0 })) && blocks.Any(p => ba.GetBlock(p).Code is { Domain: "horizonshulls" } c && c.Path.StartsWith("engine-"));
            return !airship && !lifted && wet * 3 < keel.Count ? No("not-in-water", wet, keel.Count) : new(helm, balloons, null);
        }

        /// <summary>
        /// Would she cast off from this capstan? Null when she would, otherwise a word for the reason and a sentence in that language. Changes nothing.
        /// Other mods find it without needing this one: ObjectCache["horizonshulls.ready"] on the server, a System.Func&lt;BlockPos, string, string[]&gt;.
        /// </summary>
        public string[] Ready(BlockPos capstan, string language = "en", List<BlockPos> blocks = null, List<BlockPos> balloons = null) => Look(null, capstan, blocks, balloons) is { Refused: { } why } s ? new[] { why, why == "scan" ? (string)s.With[0] : Lang.GetL(language, "horizonshulls:" + why, s.With) } : null;

        public bool CastOff(IServerPlayer by, BlockPos capstan, out Ship ship)
        {
            ship = null; var ba = sapi.World.BlockAccessor; var found = Look(by, capstan);
            if (found.Refused == "scan") by?.SendIngameError("horizonshulls-scan", (string)found.With[0]);
            else if (found.Refused is { Length: > 0 }) Tell(by, found.Refused, found.With);
            if (found.Refused != null) return false;

            var bow = ba.GetBlock(found.Helm).Variant["side"];
            if (!atlas.TryAssembleFromWorld("ship", capstan, Reach, out var body, out var why)) { by?.SendIngameError("horizonshulls-scan", why); return false; }
            body.SetTag(Ship.BowTag, bow);
            foreach (var b in found.Balloons) if (atlas.TryAssembleFromWorld("balloon", b, Reach, out var bag, out _)) { bag.SetTag(Ship.BalloonTag, body.Id.ToString("N")); bag.SetTag(Ship.OverTag, $"{b.X - capstan.X};{b.Y - capstan.Y};{b.Z - capstan.Z}"); }
            ship = Get(body.Id);
            ship.Fill();
            ship.DropAnchor(ba, 32);            // the wind takes a free ship at once, so it lies at anchor until the crew is ready
            Sound("effect/latch", body.Position);
            Sound("block/creak/woodcreak_long1", body.Position);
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
                if (ship.Helmsman != null) { Tell(by, "helm-taken"); return; }
                foreach (var s in ships.Values) if (s.Helmsman == by.PlayerUID) LetGo(s);
                ship.Helmsman = by.PlayerUID;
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
            else if (code.StartsWith("horizonshulls:sail-"))
            {
                ship.SetSail(cell, Next(code.Split('-')[1]));
                Sound("effect/ropestretch", at);
            }
            else if (code.StartsWith("horizonshulls:capstan"))
            {
                if (sneak) { LayUp(by, ship); return; }
                if (ship.Anchored) ship.RaiseAnchor();
                else if (!ship.DropAnchor(sapi.World.BlockAccessor, 32)) { Tell(by, "anchor-high"); return; }
                Sound("effect/latch", at);
                Sound("effect/ropestretch", at);
            }
        }

        void Steer(IServerPlayer by, HelmInput m)
        {
            if (m.LookAway) { if (readers.Remove(by.PlayerUID)) net.SendPacket(new HelmStatus(), by); return; }
            var ship = ships.Values.FirstOrDefault(s => s.Helmsman == by.PlayerUID);
            if (ship == null) return;
            if (m.LetGo) { LetGo(ship); return; }
            var at = ship.Body.LocalToWorld(new Vec3d(ship.Helm.X + .5, ship.Helm.Y + .5, ship.Helm.Z + .5));
            ship.Row = Math.Sign(m.Row);
            ship.Back = m.Back;
            ship.Climb = ship.CanFly ? Math.Sign(m.Climb) : 0;
            var ended = Holds.None;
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
            if (ship.CanFly && (m.Trim != 0 || m.Climb != 0 && ship.Trim != 0))
            {
                ship.Trim = m.Climb != 0 || m.Trim >= 100 ? 0 : GameMath.Clamp(ship.Trim + Math.Sign(m.Trim) * .25, -1.5, 1.5);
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
            if (what != Holds.Speed && !ship.HasRudder) { Tell(by, "no-rudder"); return; }
            if (what != Holds.Heading && !ship.HasEngine) { Tell(by, "no-engine"); return; }
            if (what == Holds.Place && !ship.Flying) { Tell(by, "place-aloft"); return; }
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
            if (p?.ConnectionState == EnumClientState.Playing) net.SendPacket(new HelmStatus { Steering = false }, p);
        }

        /// <summary>Where on the ship somebody stands. Atlas Core knows; the world position trails behind a moving ship when their line is slow.</summary>
        Vec3d Place(IPlayer p, ISubGridBody body) => atlas.WhereAboard(p.Entity.EntityId, body.Id) ?? body.WorldToLocal(atlas.PosInWorld(p.Entity).XYZ);
        double Away(IPlayer p, Ship ship, BlockPos cell) => Place(p, ship.Body).DistanceTo(new Vec3d(cell.X + .5, cell.Y + .5, cell.Z + .5));

        /// <summary>A blade that came off flies on as a thing of its own, the way it was going. One that struck something is only splinters.</summary>
        long creaked;
        void Blades()
        {
            foreach (var ship in ships.Values.ToList())
            {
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

        void WatchHelms(float dt)
        {
            Blades();
            foreach (var ship in ships.Values.ToList())
            {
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
            net.SendPacket(new HelmStatus
            {
                Steering = ship.Helmsman == p.PlayerUID, Watching = ship.Helmsman != p.PlayerUID, Ship = ship.Body.Id.ToString(), Speed = (float)ship.Speed, Climb = (float)ship.Body.LinearVelocity.Y,
                HasEngine = ship.HasEngine, Throttle = (float)ship.Throttle, Turns = (float)(ship.ShaftSpeed / GameMath.TWOPI * 60), Thrust = (float)ship.Thrust / 1000, Drag = (float)ship.Drag / 1000,
                HasSails = ship.HasSails, Sails = (float)ship.Canvas, HasRudder = ship.HasRudder, Wind = (float)ship.WindSpeed, WindAlong = (float)ship.WindAlong,
                CanFly = ship.CanFly, Flying = ship.Flying, Celsius = (float)ship.Celsius, Flame = (float)ship.Flame,
                Height = (float)ship.Clearance(sapi.World.BlockAccessor), Weight = (float)(ship.Mass / 1000), Lift = (float)((ship.Lift + ship.Raised + ship.Winged) / 1000), MostLift = (float)((ship.MostLift + ship.MostRaised) / 1000), Warmer = (float)ship.Warmer, Rotors = (float)(ship.Raised / 1000), MostRotors = (float)(ship.MostRaised / 1000), Shakes = (float)(ship.Shakes / HubEntity.Bolts), HasBalloon = ship.Balloon,
                Anchored = ship.Anchored, Rudder = (float)ship.Steer, On = ship.Man.On | (double.IsNaN(ship.HeldHeight) ? 0 : Holds.Height), Failing = ship.Man.Failing | (ship.TooHeavy ? Holds.Height : 0),
                HeldHeight = (float)ship.HeldHeight, HeldHeading = ship.Man.Heading is { } hd ? (float)GameMath.Mod(90 - hd * GameMath.RAD2DEG, 360) : float.NaN, HeldSpeed = (float)(ship.Man.Speed ?? double.NaN),
                Trim = (float)ship.Trim, HasSteersman = ship.HasSteersman, HasBoard = ship.HasBoard, NeedsCelsius = (float)ship.NeedsCelsius, WindX = (float)ship.Body.Wind.X, WindZ = (float)ship.Body.Wind.Z, Bow = ship.Bow.Code, Keel = (float)ship.Low, Outside = (float)ship.Body.OutsideCelsius
            }, p);
        }

        // ------------------------------------------------------------ back to blocks, so the ship can be rebuilt

        public bool LayUp(IServerPlayer by, Ship ship)
        {
            var body = ship.Body;
            if (Math.Sqrt(body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z) > 0.8) { Tell(by, "too-fast"); return false; }
            // Resting on anything counts, also with the bow on the shore and the rest hanging over the water.
            if (ship.Height(sapi.World.BlockAccessor) > 1.5 && (ship.Flying || !body.OnGround)) { Tell(by, "land-first"); return false; }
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
            // Squaring a ship up to the grid can push its bow into the quay, so look for room up to two blocks away before refusing.
            int Blocked(Vec3i by) => plan.Count(b => { var there = ba.GetBlock(b.To.AddCopy(by.X, by.Y, by.Z), BlockLayersAccess.Solid); return there.Id != 0 && there.Replaceable < 6000; });
            var shifts = new List<Vec3i>();
            for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) for (int dy = 0; dy <= 1; dy++) shifts.Add(new Vec3i(dx, dy, dz));
            var shift = shifts.OrderBy(v => v.X * v.X + v.Z * v.Z + v.Y * 9).FirstOrDefault(v => Blocked(v) == 0);
            if (shift == null) { Tell(by, "no-room", Blocked(new Vec3i())); return false; }
            plan = plan.Select(b => (b.To.AddCopy(shift.X, shift.Y, shift.Z), b.Block, b.Data)).ToList();
            ox += shift.X; oy += shift.Y; oz += shift.Z;
            // Blocks set outside the loaded world would be gone for good.
            if (plan.Any(b => b.To.Y < 1 || b.To.Y >= ba.MapSizeY) || plan.Select(b => (b.To.X >> 5, b.To.Y >> 5, b.To.Z >> 5)).Distinct().Any(c => ba.GetChunk(c.Item1, c.Item2, c.Item3) == null)) { Tell(by, "beyond-world"); return false; }
            if (by != null && plan.Any(b => !sapi.World.Claims.TryAccess(by, b.To, EnumBlockAccessFlags.BuildOrBreak))) return false;

            // Everyone aboard keeps their place on deck.
            var aboard = new List<(IPlayer Who, Vec3d To)>();
            foreach (var pl in sapi.World.GetPlayersAround(origin, 60, 60))
            {
                var l = Place(pl, body);
                int cx = (int)Math.Floor(l.X), cy = (int)Math.Floor(l.Y), cz = (int)Math.Floor(l.Z);
                if (!Enumerable.Range(cy - 2, 4).Any(y => body.GetBlockCode(cx, y, cz) != null)) continue;
                double x = l.X - 0.5, z = l.Z - 0.5;
                for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                aboard.Add((pl, new Vec3d(ox + 0.5 + x, oy + l.Y + 0.05, oz + 0.5 + z)));
            }

            if (ship.Helmsman != null) LetGo(ship);
            ships.Remove(body.Id);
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
            foreach (var (part, dx, dy, dz) in all) atlas.MoveRopesAshore(part.Id, p => Knot(p, dx, dy, dz), p => Cell(p, dx, dy, dz));
            // The stays are drawn tight again. Everything else keeps its length.
            foreach (var r in atlas.Ropes) if (r.Spec.Straight && r.A.Tie == RopeTie.World && r.B.Tie == RopeTie.World && r.A.At.DistanceTo(r.B.At) is var gap && Math.Abs(gap - r.Length) < 2.5) atlas.SetRopeLength(r.Id, gap, Math.Max(gap, r.Full));
            foreach (var (part, _, _, _) in all) atlas.RemoveBody(part.Id);          // after the blocks are there, so nobody falls in between
            foreach (var (who, to) in aboard) who.Entity.TeleportToDouble(to.X, to.Y, to.Z);
            Sound("effect/latch", origin);
            return true;
        }
    }
}
