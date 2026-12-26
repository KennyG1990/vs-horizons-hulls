using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>What happens to whoever is under a load, a deck or a bow.</summary>
    public sealed partial class Robot
    {
        /// <summary>Somebody who stands still, with a hundred health so that nothing kills them.</summary>
        (EntityAgent Who, EntityBehaviorHealth Health) Standing(string code, Vec3d at)
        {
            var type = sapi.World.EntityTypes.First(t => t.Code.Path.StartsWith(code)); var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type); e.Pos.SetPos(at.X, at.Y, at.Z); e.AlwaysActive = true; sapi.World.SpawnEntity(e);
            var hp = e.GetBehavior<EntityBehaviorHealth>(); hp.BaseMaxHealth = 100; hp.MaxHealth = 100; hp.Health = 100; return (e, hp);
        }

        IEnumerable<double> Struck()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var o = At(40, 0).AddCopy(0, 30, 0); var ba = sapi.World.BlockAccessor; for (int x = -4; x <= 12; x++) for (int z = -4; z <= 4; z++) { ba.SetBlock(h.Id("game:rock-granite"), o.AddCopy(x, -1, z)); for (int y = 0; y < 14; y++) ba.SetBlock(0, o.AddCopy(x, y, z)); }
            var under = o.ToVec3d().Add(.5, 0, .5); ISubGridBody Stone(double high, string what = "metalblock-new-plain-iron") { var b = Load(under.AddCopy(0, high + .5, 0), (0, 0, 0, what)); return b; } double Books(double speed, double kg, double weight) => Math.Max(0, speed * kg / (kg + weight) - 3) * 2.5;

            // dropped on their heads from so far above them
            foreach (double fall in new[] { .3, 1.0, 2, 4 })
            {
                var (who, hp) = Standing("villager", under); yield return .3; who.Pos.SetPos(under.X, under.Y, under.Z); who.Pos.Motion.Set(0, 0, 0); double tall = who.CollisionBox.Y2, weight = who.Properties.Weight; var s = Stone(tall + fall); double fast = 0; Run(3, () => { if (hp.Health > 99.9) fast = Math.Max(fast, -s.LinearVelocity.Y); who.Pos.SetPos(under.X, under.Y, under.Z); });
                double lost = 100 - hp.Health, book = Books(Math.Sqrt(2 * G * fall), s.Mass, weight); Check($"a {s.Mass:0} kg block from {fall:0.0} blocks above their head", Math.Abs(lost - book) < Math.Max(1.6, book * .15), $"takes {lost:0.0} health (worked out {book:0.0}), it came at {fast:0.0} blocks a second"); who.Die(EnumDespawnReason.Removed); Clear(); yield return .05;
            }
            // once more as it really runs, with the game moving them itself
            { var (who, hp) = Standing("villager", under); yield return 1.5; var at = who.Pos.XYZ; double tall = who.CollisionBox.Y2; var s = Stone(tall + 3); Place(s, at.AddCopy(0, tall + 3.5, 0)); for (int i = 0; i < 50; i++) yield return .05; double lost = 100 - hp.Health, book = Books(Math.Sqrt(2 * G * 3), s.Mass, who.Properties.Weight); Check("and in the running game", Math.Abs(lost - book) < 2.5, $"from three blocks it takes {lost:0.0} (worked out {book:0.0}), on the ground {who.OnGround}"); who.Die(EnumDespawnReason.Removed); Clear(); yield return .05; }
            // let down onto them slowly
            { var (who, hp) = Standing("villager", under); yield return .3; var s = Stone(5); Run(6, () => { s.LinearVelocity = new Vec3d(0, -1, 0); who.Pos.SetPos(under.X, under.Y, under.Z); }); Check("let down at one block a second it does nothing", hp.Health > 99.9 && s.Position.Y < under.Y + 3, $"health {hp.Health:0.0}, the block is {s.Position.Y - under.Y:0.0} above their feet"); who.Die(EnumDespawnReason.Removed); Clear(); yield return .05; }
            // nothing holds a falling thing up but the air, and that is thin
            foreach (var (what, high) in new[] { ("rock-granite", 75.0), ("hay-normal-ud", 60) })
            {
                var b = Load(under.AddCopy(30, high, 30), (0, 0, 0, what)); double y0 = b.Position.Y; int n = 0; while (y0 - b.Position.Y < high - 20 && n++ < 400) Run(.05); double book = Math.Sqrt(2 * G * (y0 - b.Position.Y)); Check($"{b.Mass:0} kg of {what} fall like a stone", -b.LinearVelocity.Y > book * .85 && -b.LinearVelocity.Y < book * 1.03, $"after {y0 - b.Position.Y:0} blocks at {-b.LinearVelocity.Y:0.0} blocks a second, without any air {book:0.0}"); Clear(); yield return .05;
            }
            // a light one
            { var (who, hp) = Standing("villager", under); yield return .3; who.Pos.Motion.Set(0, 0, 0); double tall = who.CollisionBox.Y2; var s = Stone(tall + 2, "hay-normal-ud"); double kg = s.Mass; Run(3, () => who.Pos.SetPos(under.X, under.Y, under.Z)); double lost = 100 - hp.Health, book = Books(Math.Sqrt(2 * G * 2), kg, who.Properties.Weight); Check("something light hits less hard", Math.Abs(lost - book) < 1.6, $"{kg:0} kg from two blocks takes {lost:0.0} (worked out {book:0.0})"); who.Die(EnumDespawnReason.Removed); Clear(); yield return .05; }
            // a bow comes along; and they run ahead of it
            foreach (double run in new[] { 0.0, 7 })
            {
                var (who, hp) = Standing("villager", under); yield return .3; var b = atlas.CreateBody("bow", under.AddCopy(-7, 1.3, 0)); for (int x = 0; x < 3; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 3; z++) b.SetBlock(x, y, z, "horizonshulls:planking-oak"); double at = 0; Run(1.4, () => { at += run * .05; who.Pos.SetPos(under.X + at, under.Y, under.Z); who.Pos.Motion.Set(run / 60, 0, 0); b.LinearVelocity = new Vec3d(8, 0, 0); b.AngularVelocity = new Vec3d(); });
                double lost = 100 - hp.Health, book = run > 0 ? 0 : Books(8, b.Mass, who.Properties.Weight); Check(run > 0 ? "running ahead of it nearly as fast they are only pushed" : "a bow that comes at eight blocks a second", Math.Abs(lost - book) < 1.6, $"takes {lost:0.0} (worked out {book:0.0})"); who.Die(EnumDespawnReason.Removed); Clear(); yield return .05;
            }
            // whoever stands on it is not hurt by it, however it jerks
            { var b = atlas.CreateBody("raft", under.AddCopy(-2, 3, -2)); for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++) b.SetBlock(x, 0, z, "horizonshulls:planking-oak"); b.IsAnchored = true; yield return .3; var stand = b.LocalToWorld(new Vec3d(2.5, 1.02, 2.5)); var (who, hp) = Standing("villager", stand); yield return 1.5; bool on = atlas.Aboard(who)?.Id == b.Id; b.IsAnchored = false; b.Wake(); foreach (double v in new[] { 9.0, -9, 6 }) for (int k = 0; k < 6; k++) { b.LinearVelocity = new Vec3d(0, v, 0); b.AngularVelocity = new Vec3d(); yield return .05; } Check("whoever stands aboard is not hurt by their own deck", on && hp.Health > 99.9, $"aboard {on}, health {hp.Health:0.0} after it shot up, down and up again"); who.Die(EnumDespawnReason.Removed); Clear(); yield return .05; }
            // a deck on its hinge: let go, and let down on the brake
            foreach (bool brake in new[] { false, true })
            {
                var b = Span(40, 0, Halves, up: 70); var r = Chain(b, 1); Settle(b); Run(3); var foot = b.Foot.ToVec3d().Add(5.5, .02, 2); var (who, hp) = Standing("villager", foot); yield return .3; double fast = 0, end = 0; if (!brake) { ((RopeWerks.WinchEntity)sapi.World.BlockAccessor.GetBlockEntity(b.Winches[0].At)).Set(4); Click(b, 0); } else { b.Winches[0].By.Body.Controls.Sneak = b.Winches[0].By.Body.Controls.ShiftKey = true; }
                for (int i = 0; i < (brake ? 260 : 80); i++) { if (brake) { winchBlock.OnBlockInteractStart(sapi.World, b.Winches[0].By.Player, Sel(b, 0)); winchBlock.OnBlockInteractStep(1, sapi.World, b.Winches[0].By.Player, Sel(b, 0)); } Run(.05, () => { if (hp.Health > 99.9) fast = b.Deck.AngularVelocity.Length() * 5.5; end = Math.Max(end, b.Deck.AngularVelocity.Length() * 5.5); }); }
                double lost = 100 - hp.Health; if (!brake) Check("under a drawbridge that is let go", lost > 5 && Math.Abs(lost - Books(fast, b.Deck.Mass, who.Properties.Weight)) < 4, $"takes {lost:0.0}, the deck came at {fast:0.0} blocks a second"); else Check("under one that is let down on the crank", lost < .1, $"takes {lost:0.0}, the deck never came faster than {end:0.0} blocks a second, now at {b.Up:0} degrees"); who.Die(EnumDespawnReason.Removed); Unbuild(b); yield return .05;
            }
            // what it costs with a crowd around and twenty things falling
            { var crowd = Enumerable.Range(0, 30).Select(i => Standing("villager", under.AddCopy(i % 6 * 1.2 - 3, 0, i / 6 * 1.2 - 3)).Who).ToList(); yield return .3; var all = Enumerable.Range(0, 20).Select(i => Load(under.AddCopy(i % 5 * 2 - 3, 5 + i / 5 * 2, 2), (0, 0, 0, "rock-granite"))).ToList(); var deal = typeof(IAtlasPhysicsApi).Assembly.GetType("AtlasCore.Runtime.Blows").GetMethod("Deal", (System.Reflection.BindingFlags)60); var reg = typeof(IAtlasPhysicsApi).Assembly.GetTypes().First(t => t.Name == "AtlasGridRegistry").GetMethod("ForSide").Invoke(null, new object[] { EnumAppSide.Server }); foreach (var b in all) b.LinearVelocity = new Vec3d(0, -5, 0); var none = new List<KeyValuePair<long, Guid>>();
                var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 100; i++) deal.Invoke(null, new object[] { reg, sapi, 1e6, .05, none }); double ms = watch.Elapsed.TotalMilliseconds / 100; Check("looking after thirty people under twenty falling blocks costs next to nothing", ms < 1, $"{ms:0.000} ms a tick"); foreach (var e in crowd) e.Die(EnumDespawnReason.Removed); }
            for (int x = -4; x <= 12; x++) for (int z = -4; z <= 4; z++) ba.SetBlock(0, o.AddCopy(x, -1, z)); Clear(); yield return .2;
        }
    }
}
