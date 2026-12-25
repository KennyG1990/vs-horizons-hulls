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
        const int Reach = 40;                   // how far a hull may stretch from its capstan
        ICoreServerAPI sapi;
        IAtlasPhysicsApi atlas;
        IServerNetworkChannel net;
        readonly Dictionary<Guid, Ship> ships = new();

        public string ProviderId => "horizonshulls.ships";
        public override double ExecuteOrder() => 0.5;

        public override void Start(ICoreAPI api)
        {
            api.RegisterBlockClass("HorizonsHulls.ShipPart", typeof(BlockShipPart));
            api.RegisterBlockClass("HorizonsHulls.Sail", typeof(BlockSail));
            api.RegisterBlockClass("HorizonsHulls.Engine", typeof(BlockEngine));
            api.RegisterBlockClass("HorizonsHulls.Propeller", typeof(BlockPropeller));
            api.RegisterBlockClass("HorizonsHulls.Rudder", typeof(BlockRudder));
            api.RegisterBlockClass("HorizonsHulls.Burner", typeof(BlockBurner));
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
                if (Guid.TryParse(m.Ship, out var id) && Get(id) is { } ship) Use(p, ship, new BlockPos(m.X, m.Y, m.Z, 0), m.Sneak);
            });
            net.SetMessageHandler<HelmInput>(Steer);
            api.Event.RegisterGameTickListener(WatchHelms, 150);
            api.Event.PlayerDisconnect += p => { foreach (var s in ships.Values) if (s.Helmsman == p.PlayerUID) LetGo(s); };
        }

        public override void Dispose() { atlas?.UnregisterForceProvider(ProviderId); base.Dispose(); }

        public Ship Get(Guid id)
        {
            var body = atlas.GetBody(id);
            if (body == null) { ships.Remove(id); return null; }
            if (ships.TryGetValue(id, out var s) && ReferenceEquals(s.Body, body)) return s;
            s = Ship.From(body);
            if (s != null) ships[id] = s;
            return s;
        }

        public void ApplyForces(ISubGridBody body, double dt, ICoreServerAPI api)
        {
            Get(body.Id)?.Work(dt, api);
        }

        void Tell(IServerPlayer p, string key, params object[] args) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, args));
        void Sound(string name, Vec3d at) => sapi.World.PlaySoundAt(new AssetLocation("game:sounds/" + name), at.X, at.Y, at.Z, null, true, 24);

        /// <summary>A click on a part, ashore or aboard.</summary>
        public void Use(IServerPlayer by, BlockPos pos, BlockShipPart part)
        {
            if (!atlas.TryFindAboard(pos, out var body, out var cell)) UseInWorld(by, pos, part);
            else if (Get(body.Id) is { } ship) Use(by, ship, cell, by.Entity.Controls.Sneak);
        }

        // ------------------------------------------------------------ parts that still stand in the world

        void UseInWorld(IServerPlayer by, BlockPos pos, BlockShipPart part)
        {
            if (!sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.Use)) return;
            switch (part.Part)
            {
                case "capstan": CastOff(by, pos, out _); break;
                case "helm": Tell(by, "helm-ashore"); break;
                case "sail":
                    sapi.World.BlockAccessor.ExchangeBlock(sapi.World.GetBlock(part.CodeWithVariant("state", Next(part.Variant["state"]))).Id, pos);
                    Sound("effect/ropestretch", pos.ToVec3d());
                    break;
            }
        }

        static string Next(string state) => state == "furled" ? "half" : state == "half" ? "full" : "furled";

        public bool CastOff(IServerPlayer by, BlockPos capstan, out Ship ship)
        {
            ship = null;
            var ba = sapi.World.BlockAccessor;
            if (!atlas.TryScanBuild(capstan, Reach, out var blocks, out var why)) { by?.SendIngameError("horizonshulls-scan", why); return false; }
            var helm = blocks.FirstOrDefault(p => ba.GetBlock(p).Code.Path.StartsWith("helm-") && ba.GetBlock(p).Code.Domain == "horizonshulls");
            if (helm == null) { Tell(by, "no-helm"); return false; }
            if (by != null && blocks.Any(p => !sapi.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak))) return false;
            // Afloat means at least a third of the hull's underside has water under it.
            var set = new HashSet<BlockPos>(blocks);
            var keel = blocks.Where(p => !set.Contains(p.DownCopy()) && p.Y <= blocks.Min(q => q.Y) + 1).ToList();
            int wet = keel.Count(p => ba.GetBlock(p.DownCopy(), BlockLayersAccess.Fluid).IsLiquid());
            bool airship = blocks.Any(p => ba.GetBlock(p).Attributes?["atlasCloth"].AsBool(false) == true) && blocks.Any(p => ba.GetBlock(p).Code.Path.StartsWith("burner"));
            if (!airship && wet * 3 < keel.Count) { Tell(by, "not-in-water", wet, keel.Count); return false; }

            var bow = ba.GetBlock(helm).Variant["side"];
            if (!atlas.TryAssembleFromWorld("ship", capstan, Reach, out var body, out why)) { by?.SendIngameError("horizonshulls-scan", why); return false; }
            body.SetTag(Ship.BowTag, bow);
            ship = Get(body.Id);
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
            if (code.StartsWith("horizonshulls:helm-"))
            {
                if (ship.Helmsman == by.PlayerUID) { LetGo(ship); return; }
                if (ship.Helmsman != null) { Tell(by, "helm-taken"); return; }
                foreach (var s in ships.Values) if (s.Helmsman == by.PlayerUID) LetGo(s);
                ship.Helmsman = by.PlayerUID;
                ship.Helm = cell;
                Sound("block/woodcreak_1", at);
                SendStatus(by, ship);
            }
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
            var ship = ships.Values.FirstOrDefault(s => s.Helmsman == by.PlayerUID);
            if (ship == null) return;
            if (m.LetGo) { LetGo(ship); return; }
            ship.Steer = Math.Sign(m.Rudder);
            ship.Back = m.Back;
            ship.Climb = Math.Sign(m.Climb);
            if (m.Notch != 0 && ship.HasEngine)
            {
                ship.Throttle = GameMath.Clamp(Math.Round(ship.Throttle * 4 + Math.Sign(m.Notch)) / 4, -.5, 1);
                ship.Body.Wake();
                Sound("effect/latch", ship.Body.LocalToWorld(new Vec3d(ship.Helm.X + .5, ship.Helm.Y + .5, ship.Helm.Z + .5)));
            }
            else if (m.Notch != 0)
            {
                if (!ship.HasSails) { Tell(by, "no-power"); return; }
                int level = GameMath.Clamp((int)Math.Round(ship.Canvas * 2) + Math.Sign(m.Notch), 0, 2);
                foreach (var s in ship.Sails) ship.SetSail(s, new[] { "furled", "half", "full" }[level]);
                Sound("effect/ropestretch", ship.Body.Position);
            }
            SendStatus(by, ship);
        }

        void LetGo(Ship ship)
        {
            var p = sapi.World.PlayerByUid(ship.Helmsman) as IServerPlayer;
            ship.Helmsman = null;
            ship.Steer = 0;
            ship.Back = false;
            ship.Climb = 0;
            if (p?.ConnectionState == EnumClientState.Playing) net.SendPacket(new HelmStatus { Steering = false }, p);
        }

        /// <summary>Where on the ship somebody stands. Atlas Core knows; the world position trails behind a moving ship when their line is slow.</summary>
        Vec3d Place(IPlayer p, ISubGridBody body) => atlas.WhereAboard(p.Entity.EntityId, body.Id) ?? body.WorldToLocal(p.Entity.Pos.XYZ);
        double Away(IPlayer p, Ship ship, BlockPos cell) => Place(p, ship.Body).DistanceTo(new Vec3d(cell.X + .5, cell.Y + .5, cell.Z + .5));

        void WatchHelms(float dt)
        {
            foreach (var ship in ships.Values.ToList())
            {
                if (ship.Helmsman == null) continue;
                if (sapi.World.PlayerByUid(ship.Helmsman) is not IServerPlayer p || p.Entity == null || atlas.GetBody(ship.Body.Id) == null) { LetGo(ship); continue; }
                if (Away(p, ship, ship.Helm) > 4 || !p.Entity.Alive) LetGo(ship); else SendStatus(p, ship);
            }
        }

        void SendStatus(IServerPlayer p, Ship ship)
        {
            net.SendPacket(new HelmStatus
            {
                Steering = true, Ship = ship.Body.Id.ToString(), Speed = (float)ship.Speed, Climb = (float)ship.Body.LinearVelocity.Y,
                HasEngine = ship.HasEngine, Throttle = (float)ship.Throttle, Turns = (float)(ship.ShaftSpeed / GameMath.TWOPI * 60), Thrust = (float)ship.Thrust / 1000, Drag = (float)ship.Drag / 1000,
                HasSails = ship.HasSails, Sails = (float)ship.Canvas, HasRudder = ship.HasRudder, Wind = (float)ship.WindSpeed, WindAlong = (float)ship.WindAlong,
                CanFly = ship.CanFly, Flying = ship.Flying, Celsius = (float)ship.Celsius, Flame = (float)ship.Flame,
                Height = (float)ship.Height(sapi.World.BlockAccessor), Weight = (float)(ship.Body.Mass / 1000), Lift = (float)(ship.Lift / 1000), MostLift = (float)(ship.MostLift / 1000),
                Anchored = ship.Anchored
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
            foreach (var p in body.GetBlockPositions())
            {
                int x = p.X, z = p.Z;
                for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                var to = new BlockPos(ox + x, oy + p.Y, oz + z, 0);
                var block = sapi.World.GetBlock(new AssetLocation(body.GetBlockCode(p.X, p.Y, p.Z)));
                if (block == null) continue;
                if (turns != 0) block = sapi.World.GetBlock(Shafts.Turned(block.Code, turns) ?? block.GetRotatedBlockCode(turns * 90)) ?? block;
                plan.Add((to, block, body.GetBlockEntityData(p.X, p.Y, p.Z)));
            }
            // Squaring a ship up to the grid can push its bow into the quay, so look for room up to two blocks away before refusing.
            int Blocked(Vec3i by) => plan.Count(b => { var there = ba.GetBlock(b.To.AddCopy(by.X, by.Y, by.Z), BlockLayersAccess.Solid); return there.Id != 0 && there.Replaceable < 6000; });
            var shifts = new List<Vec3i>();
            for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) for (int dy = 0; dy <= 1; dy++) shifts.Add(new Vec3i(dx, dy, dz));
            var shift = shifts.OrderBy(v => v.X * v.X + v.Z * v.Z + v.Y * 9).FirstOrDefault(v => Blocked(v) == 0);
            if (shift == null) { Tell(by, "no-room", Blocked(new Vec3i())); return false; }
            plan = plan.Select(b => (b.To.AddCopy(shift.X, shift.Y, shift.Z), b.Block, b.Data)).ToList();
            ox += shift.X; oy += shift.Y; oz += shift.Z;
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
            atlas.RemoveBody(body.Id);          // after the blocks are there, so nobody falls in between
            foreach (var (who, to) in aboard) who.Entity.TeleportToDouble(to.X, to.Y, to.Z);
            Sound("effect/latch", origin);
            return true;
        }
    }
}
