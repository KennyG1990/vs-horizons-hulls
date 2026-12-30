using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>Smoke from the engine, sparks and roar from the burner, creaking gears. All of it follows what the machinery is really doing.</summary>
    public sealed class Effects : ModSystem
    {
        ICoreClientAPI capi;
        IAtlasPhysicsApi atlas;
        readonly Dictionary<(Guid, string), ILoadedSound> sounds = new();
        readonly Dictionary<string, double> angles = new();

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
        public override double ExecuteOrder() => 0.55;

        public override void StartClientSide(ICoreClientAPI api)
        {
            if (ShipYard.Rests(api)) return;
            capi = api;
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) return;
            (Live.Capi, Live.Atlas) = (api, atlas); GridLooks.Extra.Clear();
            GridLooks.Extra.Add((b => b.Code != null && b.Code.Domain == "game" && b.Code.Path.StartsWith("woodenaxle-"), new AxleLook()));
            GridLooks.Extra.Add((b => b.Code != null && b.Code.Domain == "game" && b.Code.Path.StartsWith("angledgears-"), new GearLook()));
            GridLooks.Extra.Add((b => b is Vintagestory.GameContent.Mechanics.BlockWindmillRotor, new SailsLook()));
            api.Event.RegisterGameTickListener(Tick, 50);
        }

        void Tick(float dt)
        {
            var me = capi.World.Player?.Entity; if (me == null) return;
            var used = new HashSet<(Guid, string)>();
            foreach (var body in atlas.GetAllBodies())
            {
                if (!body.Tags.ContainsKey(Ship.BowTag) || body.Position.SquareDistanceTo(me.Pos.XYZ) > 100 * 100) continue;
                double flame = body.GetSignal("flame"), steam = body.GetSignal("steam"), vent = body.GetSignal("vent");
                Vec3d fire = null, engine = null;
                foreach (var p in Parts(body))
                {
                    string c = body.GetBlockCode(p.X, p.Y, p.Z);
                    if (c.StartsWith("horizonshulls:burner")) { fire = body.LocalToWorld(new Vec3d(p.X + .5, p.Y + 1, p.Z + .5)); if (flame > .03) Sparks(body, fire, flame); }
                    else if (c.StartsWith("horizonshulls:engine"))
                    {
                        engine = body.LocalToWorld(new Vec3d(p.X + .5, p.Y + 1, p.Z + .5));
                        var side = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1)).Normali;
                        Smoke(body, body.LocalToWorld(new Vec3d(p.X + .5 + side.X * .21, p.Y + 2.55, p.Z + .5 + side.Z * .21)), steam);
                    }
                }
                if (vent > .1 && body.Bags.Count > 0) Shimmer(body, vent);
                double heliWash = body.GetSignal("heli_wash");
                if (heliWash > 0.08) Downwash(body, heliWash);
                if (fire != null && flame > .02) { Loop(body, "fire", "game:sounds/environment/fire", fire, (float)(.25 + .75 * flame), .75f + .25f * (float)flame, 24); used.Add((body.Id, "fire")); }
                double turns = Turns(body, dt);
                if (engine != null && turns > .3) { Loop(body, "gears", "game:sounds/effect/gears", engine, (float)Math.Min(.6, turns / 110), GameMath.Clamp((float)turns / 60, .5f, 1.6f), 28); used.Add((body.Id, "gears")); }
            }
            foreach (var k in sounds.Keys.ToList())
                if (!used.Contains(k)) { sounds[k].FadeOutAndStop(.4f); sounds[k].Dispose(); sounds.Remove(k); }
        }

        readonly Dictionary<Guid, (long Version, List<BlockPos> At)> parts = new();
        List<BlockPos> Parts(ISubGridBody b)
        {
            if (parts.TryGetValue(b.Id, out var c) && c.Version == b.BlocksVersion) return c.At;
            var at = b.GetBlockPositions().Where(p => b.GetBlockCode(p.X, p.Y, p.Z) is { } s && (s.StartsWith("horizonshulls:burner") || s.StartsWith("horizonshulls:engine"))).ToList();
            parts[b.Id] = (b.BlocksVersion, at);
            return at;
        }

        double Turns(ISubGridBody b, float dt)
        {
            double most = 0;
            foreach (string s in new[] { "shaft0", "shaft1" })
            {
                double now = b.GetSignal(s); string k = b.Id + s;
                if (angles.TryGetValue(k, out double was) && dt > 0) most = Math.Max(most, Math.Min(40, Math.Abs(now - was) / dt));
                angles[k] = now;
            }
            return most;
        }

        void Loop(ISubGridBody b, string name, string path, Vec3d at, float volume, float pitch, float range)
        {
            var k = (b.Id, name);
            if (!sounds.TryGetValue(k, out var s))
            {
                s = capi.World.LoadSound(new SoundParams(new AssetLocation(path + ".ogg")) { ShouldLoop = true, DisposeOnFinish = false, Range = range, Volume = volume, Position = at.ToVec3f(), SoundType = EnumSoundType.Ambient });
                if (s == null) return;
                sounds[k] = s;
                s.Start();
            }
            s.SetPosition(at.ToVec3f()); s.SetVolume(volume); s.SetPitch(pitch);
        }

        static Vec3f With(ISubGridBody b, double x, double y, double z) => new((float)(b.LinearVelocity.X + x), (float)(b.LinearVelocity.Y + y), (float)(b.LinearVelocity.Z + z));

        void Sparks(ISubGridBody b, Vec3d at, double flame)
        {
            capi.World.SpawnParticles(new SimpleParticleProperties((float)flame, (float)flame * 2, ColorUtil.ToRgba(230, 255, 170 + capi.World.Rand.Next(60), 60), at.AddCopy(-.12, .2, -.12), at.AddCopy(.12, .5, .12), With(b, -.25, 2, -.25), With(b, .25, 4, .25), .35f, 0, .12f, .3f, EnumParticleModel.Quad)
            { VertexFlags = 200, SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -.25f), WithTerrainCollision = false });
        }

        void Smoke(ISubGridBody b, Vec3d at, double steam)
        {
            int dark = 70 + capi.World.Rand.Next(50);
            capi.World.SpawnParticles(new SimpleParticleProperties((float)steam * .8f, (float)steam, ColorUtil.ToRgba(110, dark, dark, dark), at.AddCopy(-.08, 0, -.08), at.AddCopy(.08, .1, .08), With(b, -.15, .7 + steam, -.15), With(b, .15, 1.2 + steam, .15), 2.6f, -.02f, .35f, .7f, EnumParticleModel.Quad)
            { SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.4f), OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -42), WindAffectednes = .6f, WithTerrainCollision = false });
        }

        /// <summary>Hot air that leaves through the vent at the top of the bag.</summary>
        void Shimmer(ISubGridBody b, double vent)
        {
            if (HotAir.Largest(b) is not { } bag) return; int top = bag.Space.Max(c => c.Y);
            var at = b.LocalToWorld(new Vec3d(bag.LocalCentre.X, top + 1.05, bag.LocalCentre.Z));
            capi.World.SpawnParticles(new SimpleParticleProperties((float)vent, (float)vent, ColorUtil.ToRgba(38, 255, 255, 255), at.AddCopy(-.5, 0, -.5), at.AddCopy(.5, .1, .5), With(b, -.2, 1, -.2), With(b, .2, 2, .2), 1.1f, -.02f, .5f, 1.1f, EnumParticleModel.Quad)
            { SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.5f), OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -34), WithTerrainCollision = false });
        }

        /// <summary>Client-side rotor downwash dust/water spray beneath low-flying helicopters (driven solely by Body signal, 0 extra packets).</summary>
        void Downwash(ISubGridBody b, double intensity)
        {
            int gx = (int)Math.Floor(b.Position.X), gz = (int)Math.Floor(b.Position.Z);
            int groundY = capi.World.BlockAccessor.GetRainMapHeightAt(gx, gz);
            if (b.Position.Y - groundY > 14.0 || groundY < 1) return;
            var under = new BlockPos(gx, groundY, gz, 0);
            var blk = capi.World.BlockAccessor.GetBlock(under, BlockLayersAccess.Fluid);
            bool overWater = blk != null && blk.IsLiquid();
            int rgba = overWater ? ColorUtil.ToRgba(120, 215, 235, 250) : ColorUtil.ToRgba(95, 195, 180, 155);
            double ang = capi.World.Rand.NextDouble() * GameMath.TWOPI;
            double r = 1.5 + capi.World.Rand.NextDouble() * 3.0;
            double dx = Math.Cos(ang), dz = Math.Sin(ang);
            double spd = 3.5 + intensity * 6.0;
            var at = new Vec3d(b.Position.X + dx * r, groundY + 1.08, b.Position.Z + dz * r);
            capi.World.SpawnParticles(new SimpleParticleProperties(
                (float)(1.0 + intensity * 2.5), (float)(2.0 + intensity * 4.0), rgba,
                at.AddCopy(-.4, 0, -.4), at.AddCopy(.4, .15, .4),
                new Vec3f((float)(dx * spd * 0.7), 0.35f, (float)(dz * spd * 0.7)),
                new Vec3f((float)(dx * spd), 0.9f, (float)(dz * spd)),
                0.75f, 0.08f, 0.28f, 0.65f, EnumParticleModel.Quad)
            { SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.3f), OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120), WithTerrainCollision = false });
        }

        public override void Dispose() { foreach (var s in sounds.Values) s.Dispose(); sounds.Clear(); GridLooks.Extra.Clear(); }
    }
}
