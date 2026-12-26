using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Essentials;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Villagers and wolves find their way about a vessel, with the game's own path finder asking and nothing else helping them.</summary>
    public sealed partial class Robot
    {
        string Wood(System.Func<Block, bool> which) => sapi.World.Blocks.First(q => q.Code?.Domain == "game" && which(q)).Code.ToString();

        /// <summary>A barge of 14 by 7 with a rail: a cabin with a door aft, a ladder inside to a hatch in its roof, another outside, and steps up to a higher deck forward.</summary>
        ISubGridBody Barge(int x, double up, int z)
        {
            const string plank = "horizonshulls:planking-oak"; var b = atlas.CreateBody("barge", At(x, z).ToVec3d().Add(0, up, 0));
            for (int i = 0; i <= 13; i++) for (int k = 0; k <= 6; k++) { b.SetBlock(i, 0, k, plank); if (i is 0 or 13 || k is 0 or 6) b.SetBlock(i, 1, k, plank); }
            for (int k = 1; k <= 5; k++) for (int j = 1; j <= 3; j++) if (k != 3 || j == 3) b.SetBlock(5, j, k, plank);
            for (int i = 0; i <= 5; i++) for (int k = 0; k <= 6; k++) { if (i != 1 || k != 3) b.SetBlock(i, 4, k, plank); if (i == 0 || k is 0 or 6) for (int j = 1; j <= 3; j++) b.SetBlock(i, j, k, plank); }
            for (int i = 11; i <= 12; i++) for (int k = 1; k <= 5; k++) b.SetBlock(i, 2, k, plank);
            string rung = Wood(q => q.Code.Path.StartsWith("ladder-wood") && q.CollisionBoxes?.FirstOrDefault() is { } c && c.X1 < .1 && c.X2 < .4), step = Wood(q => q.Code.Path.StartsWith("plankstairs") && q.Code.Path.Contains("up") && q.CollisionBoxes?.Length > 1 && q.CollisionBoxes.Any(c => c.Y1 > .4 && c.X1 > .4) && !q.CollisionBoxes.Any(c => c.Y1 > .4 && c.X1 < .4));
            for (int j = 1; j <= 4; j++) b.SetBlock(6, j, 1, rung); for (int j = 1; j <= 3; j++) b.SetBlock(1, j, 3, rung);
            b.SetBlock(9, 1, 3, step); b.SetBlock(10, 1, 3, plank); b.SetBlock(10, 2, 3, step);
            return b;
        }
        /// <summary>A door as if by hand, and a hatch.</summary>
        void Doors(ISubGridBody b)
        {
            var ba = sapi.World.BlockAccessor; Hang(b, new BlockPos(5, 1, 3, 0)); BlockPos at;
            var hatch = sapi.World.Blocks.First(q => q.Code?.Domain == "game" && q.Code.Path.StartsWith("trapdoor-") && q.HasBehavior<BlockBehaviorTrapDoor>() && q.Code.Path.Contains("solid") || q.Code?.Path.StartsWith("trapdoor-") == true && q.HasBehavior<BlockBehaviorTrapDoor>()); at = atlas.LivePos(b.Id, 1, 4, 3); ba.SetBlock(hatch.Id, at, new ItemStack(hatch));
            var th = ba.GetBlockEntity(at).GetBehavior<BEBehaviorTrapDoor>(); th.AttachedFace = BlockFacing.UP.Index; typeof(BEBehaviorTrapDoor).GetMethod("SetupRotationsAndColSelBoxes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(th, new object[] { true }); th.Blockentity.MarkDirty(true); ba.MarkBlockDirty(at);
        }
        static Cuboidf[] Boxes(ISubGridBody b, (int, int, int) c) => (Cuboidf[])b.GetType().GetMethod("Boxes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(b, new object[] { c.Item1, c.Item2, c.Item3 }) ?? Array.Empty<Cuboidf>();
        bool DoorOpen(ISubGridBody b) => sapi.World.BlockAccessor.GetBlockEntity(atlas.LivePos(b.Id, 5, 1, 3))?.GetBehavior<BEBehaviorDoor>()?.Opened == true;
        bool HatchOpen(ISubGridBody b) => sapi.World.BlockAccessor.GetBlockEntity(atlas.LivePos(b.Id, 1, 4, 3))?.GetBehavior<BEBehaviorTrapDoor>()?.Opened == true;

        /// <summary>Without a player the server moves no creature. Here they are moved as it would, thirty times a second.</summary>
        Action<EntityAgent> stepped; readonly List<EntityAgent> crew = new(); long legs; double owed;
        void Walk(float dt)
        {
            if (sapi.World.AllOnlinePlayers.Length > 0) return; crew.RemoveAll(e => !e.Alive || e.State == EnumEntityState.Despawned); owed = Math.Min(owed + dt, .3);
            for (; owed > 0; owed -= 1 / 30.0) foreach (var e in crew) if (e.State == EnumEntityState.Active) foreach (var q in e.SidedProperties.Behaviors) if (q is IPhysicsTickable t) { t.OnPhysicsTick(1 / 30f); t.AfterPhysicsTick(1 / 30f); stepped?.Invoke(e); }
        }

        EntityAgent Come(ISubGridBody b, string code, Vec3d local, bool mind = false, bool asleep = false)
        {
            var type = sapi.World.EntityTypes.First(t => t.Code.Path.StartsWith(code)); var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type); var p = b.LocalToWorld(local); e.Pos.SetPos(p.X, p.Y + .05, p.Z); e.PositionBeforeFalling.Set(p.X, p.Y, p.Z);
            e.AlwaysActive = !asleep; sapi.World.SpawnEntity(e); if (legs == 0) legs = sapi.Event.RegisterGameTickListener(Walk, 20); crew.Add(e); if (mind) return e;
            var tasks = e.GetBehavior<EntityBehaviorTaskAI>().TaskManager; tasks.StopTasks(); foreach (var t in tasks.AllTasks.ToArray()) tasks.RemoveTask(t);
            return e;
        }

        string told; double took, lowest;
        /// <summary>Sends somebody to a place aboard and watches until they are there or give up.</summary>
        IEnumerable<double> Send(ISubGridBody b, EntityAgent e, Vec3d to, double most, Action during = null, float speed = .02f)
        {
            told = "nothing"; lowest = double.MaxValue; var way = e.GetBehavior<EntityBehaviorTaskAI>().PathTraverser; double t0 = sapi.World.ElapsedMilliseconds; string trail = ""; int n = 0;
            way.NavigateTo_Async(b.LocalToWorld(to), speed, .3f, () => told = "there", () => told = "stuck", () => told = "no way");
            while (told == "nothing" && (took = (sapi.World.ElapsedMilliseconds - t0) / 1000) < most)
            {
                var p = b.WorldToLocal(e.Pos.XYZ); lowest = Math.Min(lowest, p.Y); if (n++ % 10 == 0) trail += $" {p.X:0.0},{p.Y:0.0},{p.Z:0.0}"; during?.Invoke(); yield return .05;
            }
            if (told != "there") Log(FormattableStringFactory($"  {told}, trail{trail}, the way {string.Join(" ", (atlas.FindWayAboard(e, to) ?? Array.Empty<Vec3d>()).Select(q => FormattableString.Invariant($"{q.X:0.#},{q.Y:0.#},{q.Z:0.#}")))}")); way.Stop();
        }
        static FormattableString FormattableStringFactory(string s) => System.Runtime.CompilerServices.FormattableStringFactory.Create("{0}", s);

        /// <param name="under">Pushed about at some speed and turning, or lying still.</param>
        IEnumerable<double> Walkers(bool under)
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var b = Barge(under ? 60 : 30, .4, under ? 13 : 0); yield return 2; Doors(b); yield return 3; var dry = b.LocalToWorld(new Vec3d(8, 1, 3)); Log($"barge of {b.BlockCount} blocks, {b.Mass:0} kg, deck {dry.Y - h.Surface - 1:0.0} over the water");
            double fastest = 0, turned = 0, was = 0; Action push = null;
            if (under) { was = b.Yaw(); push = () => { double t = sapi.World.ElapsedMilliseconds / 1000.0; var p = b.Position - At(60, 0).ToVec3d(); double w = b.Mass; b.AddForce(new Vec3d(w * (-p.Z * .5 - p.X * .25), 0, w * (p.X * .5 - p.Z * .25))); b.AddTorque(new Vec3d(0, w * 12, 0)); fastest = Math.Max(fastest, b.LinearVelocity.Length()); double y = b.Yaw(); turned += Math.Abs(GameMath.AngleRadDistance((float)was, (float)y)); was = y; }; for (int i = 0; i < 60; i++) { push(); yield return .05; } }
            foreach (var c in new[] { (5, 1, 3), (5, 2, 3), (1, 4, 3), (9, 1, 3), (10, 2, 3), (6, 2, 1), (1, 2, 3) }) Log(FormattableStringFactory($"cell {c}: {b.GetBlockCode(c.Item1, c.Item2, c.Item3)} {string.Join(" ", Boxes(b, c).Select(k => FormattableString.Invariant($"[{k.X1:0.00}-{k.X2:0.00} {k.Y1:0.00}-{k.Y2:0.00} {k.Z1:0.00}-{k.Z2:0.00}]")))}"));
            foreach (int j in new[] { 1, 2 }) { var q = atlas.LivePos(b.Id, 5, j, 3); var d = BlockBehaviorDoor.getDoorAt(sapi.World, q); Log($"door cell {j}: {sapi.World.BlockAccessor.GetBlock(q).Code}, door {d != null}, by hand {d?.doorBh?.handopenable}, locked '{d?.StoryLockedCode}', breaks {d?.Block.Attributes?["breakOnTriggerChance"].AsFloat()}, cost {d?.Block.GetTraversalCost(q, EnumAICreatureType.Humanoid)}"); }
            Vec3d L(Entity e) => b.WorldToLocal(e.Pos.XYZ); bool By(Entity e, double x, double y, double z, double d = .6) => L(e) is var p && Math.Abs(p.Y - y) < .35 && Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)) < d; string Where(Entity e) { var p = L(e); return FormattableString.Invariant($"{told} after {took:0.0} s at {p.X:0.0} {p.Y:0.0} {p.Z:0.0}"); }

            var man = Come(b, "villager", new Vec3d(8.5, 1, 4.5)); yield return 1; Check("a villager stands on deck", By(man, 8.5, 1, 4.5, 1) && atlas.Aboard(man)?.Id == b.Id, $"{L(man).X:0.0} {L(man).Y:0.0} {L(man).Z:0.0}, can climb {man.Properties.CanClimb}, {man.CollisionBox.XSize:0.00} wide, {man.Code.Path}");
            var clock = Stopwatch.StartNew(); IReadOnlyList<Vec3d> w = null; for (int i = 0; i < 100; i++) w = atlas.FindWayAboard(man, new Vec3d(2.5, 5, 1.5)); Log($"a way with {w?.Count} steps takes {clock.Elapsed.TotalMilliseconds / 100:0.000} ms to find");
            bool opened = false; foreach (var q in Send(b, man, new Vec3d(3.5, 1, 1.5), 20, () => { push?.Invoke(); opened |= DoorOpen(b); })) yield return q;
            Check("through the door into the cabin, and shuts it", told == "there" && By(man, 3.5, 1, 1.5) && opened && !DoorOpen(b), $"{Where(man)}, door was opened {opened}, open now {DoorOpen(b)}");
            opened = false; foreach (var q in Send(b, man, new Vec3d(3.5, 5, 4.5), 25, () => { push?.Invoke(); opened |= HatchOpen(b); })) yield return q;
            Check("up the ladder and through the hatch onto the roof", told == "there" && By(man, 3.5, 5, 4.5) && opened, $"{Where(man)}, hatch was opened {opened}, open now {HatchOpen(b)}");
            float hp = man.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0; foreach (var q in Send(b, man, new Vec3d(8.5, 1, 1.5), 25, push)) yield return q;
            Check("down the ladder outside, back to the deck", told == "there" && By(man, 8.5, 1, 1.5) && (man.GetBehavior<EntityBehaviorHealth>()?.Health ?? 0) >= hp, $"{Where(man)}");
            foreach (var q in Send(b, man, new Vec3d(12.5, 3, 2.5), 20, push)) yield return q; Check("up the steps to the higher deck", told == "there" && By(man, 12.5, 3, 2.5), $"{Where(man)}");
            foreach (var q in Send(b, man, new Vec3d(7.5, 1, 5.5), 20, push)) yield return q; Check("and down again", told == "there" && By(man, 7.5, 1, 5.5), $"{Where(man)}");
            foreach (var q in Send(b, man, new Vec3d(8.5, 0, 12), 6, push)) yield return q; Check("a place out in the water: stays aboard", told == "no way" && lowest > .9, $"{Where(man)}");

            var wolf = Come(b, "wolf-eurasian-adult", new Vec3d(8.5, 1, 2.5)); yield return .5; foreach (var q in Send(b, wolf, new Vec3d(12, 3, 4), 15, push)) yield return q; Check("a wolf goes up the steps", told == "there" && By(wolf, 12, 3, 4, .9), $"{Where(wolf)}, {wolf.CollisionBox.XSize:0.00} wide, step {wolf.GetBehavior<EntityBehaviorControlledPhysics>()?.StepHeight:0.00}");
            foreach (var q in Send(b, wolf, new Vec3d(3.5, 1, 2.5), 6, push)) yield return q; Check("but opens no door", told == "no way" && !DoorOpen(b), $"{Where(wolf)}"); wolf.Die(EnumDespawnReason.Removed);
            // nobody near: asleep, and still aboard
            var sleeper = Come(b, "villager", new Vec3d(9.5, 1, 1.5), true, true); yield return 1; var bed = L(sleeper); var there = b.Position; for (int i = 0; i < 60; i++) { push?.Invoke(); yield return .05; }
            Check("somebody asleep, with no player near, is taken along", (L(sleeper) - bed).Length() < .3 && sleeper.State == EnumEntityState.Inactive, $"{sleeper.State}, moved {(L(sleeper) - bed).Length():0.00} on deck while the ship went {(b.Position - there).Length():0.0} blocks"); sleeper.Die(EnumDespawnReason.Removed);
            // what the game itself makes them do
            var free = Come(b, "wolf-eurasian-adult", new Vec3d(9, 1, 2.5), true); double least = double.MaxValue, walked = 0; var last = L(free); for (int i = 0; i < 400; i++) { push?.Invoke(); yield return .05; var p = L(free); walked += Math.Sqrt((p.X - last.X) * (p.X - last.X) + (p.Z - last.Z) * (p.Z - last.Z)); last = p; least = Math.Min(least, p.Y); }
            Check("a wolf left to itself for twenty seconds stays aboard", least > .8 && atlas.Aboard(free)?.Id == b.Id, $"walked {walked:0.0} blocks, never lower than {least:0.0}, now at {last.X:0.0} {last.Y:0.0} {last.Z:0.0}");
            if (under) Check("all that on a moving ship", fastest > 3 && turned > 1, $"up to {fastest:0.0} blocks/s, turned {turned * 57.3:0} degrees");
            foreach (var e in new Entity[] { man, free }) e.Die(EnumDespawnReason.Removed); Clear(); yield return .1;
        }

        /// <summary>A flying airship with a wall and a door across the deck, a ladder to a crow's nest and a step, a villager on their round and a wolf. For the player who looks on.</summary>
        IEnumerable<double> Crewed(IServerPlayer p)
        {
            Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface + 1, 0, 1, true); if (s == null) { Log($"FAIL no ship"); yield break; }
            var b = s.Body; yield return 1; Up(s, 14); var hp = Fit(b); yield return 1;
            Vec3d D(double x, double y, double z) => new(hp.X + .5 + x, hp.Y + y, hp.Z + .5 + z); var at = b.LocalToWorld(D(-1, .1, -1)); p.Entity.TeleportToDouble(at.X, at.Y, at.Z); s.SetSteam(.5); s.SetRudder(1); yield return 4;
            var man = Come(b, "villager", D(-1, .05, 0)); Come(b, "wolf-eurasian-adult", D(-5, .05, 1), true); crewed = s; mate = man; helm = hp;
            // What the server knows of them, for the moment when somebody gets lost.
            string State(EntityAgent e) { var q = b.WorldToLocal(e.Pos.XYZ); return FormattableString.Invariant($"{q.X - hp.X - .5:0.00} {q.Y - hp.Y:0.00} {q.Z - hp.Z - .5:0.00}{(e.OnGround ? " ground" : "")}{(e.Controls.IsClimbing ? " climbs" : "")}{(e.CollidedVertically ? " v" : "")}{(e.CollidedHorizontally ? " h" : "")}{(atlas.Aboard(e) == null ? " NOT ABOARD" : "")}{(e.State == EnumEntityState.Active ? "" : " " + e.State)}{(e.Alive ? "" : " DEAD")} walk {e.Controls.WalkVector.X:0.000} {e.Controls.WalkVector.Y:0.000} {e.Controls.WalkVector.Z:0.000} motion {e.Pos.Motion.X:0.000} {e.Pos.Motion.Y:0.000} {e.Pos.Motion.Z:0.000} {told}"); }
            var seen = new List<string>(); int after = 0; long watch = 0; watch = sapi.Event.RegisterGameTickListener(_ =>
            {
                if (atlas.GetBody(b.Id) == null) { sapi.Event.UnregisterGameTickListener(watch); return; } var q = b.WorldToLocal(man.Pos.XYZ); if (after == 0) { seen.Add(State(man)); if (seen.Count > 60) seen.RemoveAt(0); if (Math.Abs(q.Z - hp.Z - .5) < 2.9 && q.Y > hp.Y - .5) return; Log(FormattableStringFactory("  LOST, the three seconds before: " + string.Join(" | ", seen.Where((_, k) => k % 2 == 0)))); }
                if (after++ % 10 == 0 && after < 80) Log(FormattableStringFactory($"  afterwards {State(man)}, world {man.Pos.X:0.00} {man.Pos.Y:0.00} {man.Pos.Z:0.00}"));
            }, 50);
            for (int i = 0; atlas.GetBody(b.Id) != null && man.Alive; i++) foreach (var q in Send(b, man, round.Select(q => D(q.X, q.Y, q.Z)).ElementAt(i < 8 ? i % 4 : 1 + i % 2), 25)) yield return q;
        }

        /// <summary>From the helm: through the door to the foot of the ladder, up to the crow's nest, down and aft, and back forward. All of it clear of burner, engine and shaft.</summary>
        static readonly Vec3d[] round = { new(-5, 0, 1), new(-4, 4, -.5), new(-7, 0, 1), new(-1, 0, 0) };

        /// <summary>The same round with nobody looking on: a ladder that goes on past the platform it leads to.</summary>
        IEnumerable<double> Rounds()
        {
            Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface + 1, 0, 1, true); if (s == null) { Log($"FAIL no ship"); yield break; }
            var b = s.Body; yield return 1; Up(s, 14); var hp = Fit(b); yield return 1; Vec3d D(double x, double y, double z) => new(hp.X + .5 + x, hp.Y + y, hp.Z + .5 + z);
            for (int j = 2; j <= 4; j++) Log(FormattableStringFactory($"ladder cell {j}: {b.GetBlockCode(hp.X - 5, hp.Y + j, hp.Z)} {string.Join(" ", Boxes(b, (hp.X - 5, hp.Y + j, hp.Z)).Select(k => FormattableString.Invariant($"[{k.X1:0.00}-{k.X2:0.00} {k.Y1:0.00}-{k.Y2:0.00} {k.Z1:0.00}-{k.Z2:0.00}]")))}"));
            foreach (bool turning in new[] { false, true })
            {
                if (turning) { s.RaiseAnchor(); s.SetSteam(.5); s.SetRudder(1); for (int i = 0; i < 12; i++) { yield return .5; Along(s); Log($"  under way: valve {s.Throttle:0.00}, shaft {s.Turns():0} a minute, thrust {s.Thrust:0} N, {s.Speed:0.00} blocks/s, turning {s.Body.AngularVelocity.Y * 57.3:0.0} degrees/s, engine {s.HasEngine}, asleep {s.Body.IsSleeping}, anchor {s.Anchored}, flying {s.Flying}"); } }
                var man = Come(b, "villager", D(-1, .05, 0)); yield return .5; int there = 0; var places = round.Select(q => D(q.X, q.Y, q.Z)).ToArray(); string said = ""; double last = 0;
                for (int i = 0; i < 8; i++)
                {
                    foreach (var q in Send(b, man, places[i % 4], 20, () => { if (turning) Along(s); if (sapi.World.ElapsedMilliseconds - last > 500 && i % 4 is 1 or 2) { last = sapi.World.ElapsedMilliseconds; var m = b.WorldToLocal(man.Pos.XYZ); said += FormattableString.Invariant($" | {m.X - hp.X - .5:0.00} {m.Y - hp.Y:0.00} {m.Z - hp.Z - .5:0.00} ground {man.OnGround} climbing {man.Controls.IsClimbing} walk {man.Controls.WalkVector.X:0.000} {man.Controls.WalkVector.Y:0.000} {man.Controls.WalkVector.Z:0.000} motion {man.Pos.Motion.X:0.000} {man.Pos.Motion.Y:0.000} {man.Pos.Motion.Z:0.000}"); } })) yield return q;
                    if (told == "there") { there++; said = ""; } else { Log(FormattableStringFactory($"  leg {i}:{said[..Math.Min(1500, said.Length)]}")); break; }
                }
                Check($"twice round by door, ladder and crow's nest {(turning ? "on a turning ship" : "on a ship at rest")}", there == 8, $"{there} of 8 places reached, {told}, ship at {b.LinearVelocity.Length():0.0} blocks/s"); man.Die(EnumDespawnReason.Removed);
            }
            // and a wolf left to itself: nothing about how it goes may be sudden
            var wolf = Come(b, "wolf-eurasian-adult", D(-5, .05, 1), true); yield return .5; var jumps = new List<string>(); int ticks = 0; double far = 0; Vec3d last2 = null, last1 = null;
            stepped = e => { if (e != wolf) return; var q = b.WorldToLocal(e.Pos.XYZ); ticks++; if (last1 != null) { var d = q - last1; far += d.Length(); if (d.Length() > .3) jumps.Add(FormattableString.Invariant($"{last1.X - hp.X - .5:0.00},{last1.Y - hp.Y:0.00},{last1.Z - hp.Z - .5:0.00} by {d.X:0.00},{d.Y:0.00},{d.Z:0.00}")); } (last2, last1) = (last1, q); };
            for (int i = 0; i < 900; i++) { Along(s); yield return .05; } stepped = null; if (jumps.Count > 0) Log(FormattableStringFactory("  " + string.Join(" | ", jumps.Take(25))));
            Check("a wolf aboard never jumps in its place", jumps.Count == 0 && far > 20, $"{jumps.Count} jumps in {ticks} steps, walked {far:0} blocks, ship at {b.LinearVelocity.Length():0.0} blocks/s"); wolf.Die(EnumDespawnReason.Removed);
            Clear(); yield return .1;
        }

        /// <summary>The same round again and again on a turning ship, with a wolf in the way that shoves whoever it meets. Nobody may be left behind in the air.</summary>
        IEnumerable<double> Crowded()
        {
            Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface + 1, 0, 1, true); if (s == null) { Log($"FAIL no ship"); yield break; }
            var b = s.Body; yield return 1; Up(s, 14); var hp = Fit(b); yield return 1; Vec3d D(double x, double y, double z) => new(hp.X + .5 + x, hp.Y + y, hp.Z + .5 + z); s.RaiseAnchor(); s.SetSteam(.5); s.SetRudder(1); for (int i = 0; i < 40; i++) { Along(s); yield return .1; }
            var man = Come(b, "villager", D(-1, .05, 0)); var wolf = Come(b, "wolf-eurasian-adult", D(-5, .05, 1), true); yield return .5; int there = 0, legs2 = 0; var seen = new List<string>(); bool lost = false; string State(EntityAgent e) { var q = b.WorldToLocal(e.Pos.XYZ); return FormattableString.Invariant($"{q.X - hp.X - .5:0.00} {q.Y - hp.Y:0.00} {q.Z - hp.Z - .5:0.00}{(e.OnGround ? " ground" : "")}{(e.Controls.IsClimbing ? " climbs" : "")}{(atlas.Aboard(e) == null ? " NOT ABOARD" : "")} walk {e.Controls.WalkVector.X:0.000} {e.Controls.WalkVector.Y:0.000} {e.Controls.WalkVector.Z:0.000} motion {e.Pos.Motion.X:0.000} {e.Pos.Motion.Y:0.000} {e.Pos.Motion.Z:0.000}"); }
            stepped = e => { if (e != man || lost) return; seen.Add(State(man)); if (seen.Count > 45) seen.RemoveAt(0); var q = b.WorldToLocal(e.Pos.XYZ); lost = Math.Abs(q.Z - hp.Z - .5) > 3.2 || q.Y < hp.Y - .5; };
            double until = sapi.World.ElapsedMilliseconds + 100000; var places = round.Select(q => D(q.X, q.Y, q.Z)).ToArray();
            for (int i = 0; sapi.World.ElapsedMilliseconds < until && !lost; i++) { foreach (var q in Send(b, man, places[i % 4], 20, () => Along(s))) { yield return q; if (lost) break; } legs2++; if (told == "there") there++; }
            stepped = null; if (lost) Log(FormattableStringFactory($"  lost near the wolf at {State(wolf)}; the last second and a half: " + string.Join(" | ", seen.Where((_, k) => k % 3 == 0))));
            Check("with a wolf in the way the round goes on, and nobody is left behind", !lost && there >= legs2 - 1 && legs2 > 8, $"{there} of {legs2} places reached, {(lost ? "lost" : "still aboard")}, ship at {b.LinearVelocity.Length():0.0} blocks/s"); man.Die(EnumDespawnReason.Removed); wolf.Die(EnumDespawnReason.Removed); Clear(); yield return .1;
        }

        /// <summary>Keeps a ship over the loaded land, with its balloon and everybody aboard.</summary>
        void Along(Ship s) { var was = s.Body.Position.Clone(); Both(s); var d = s.Body.Position - was; if (d.LengthSq() > 1) foreach (var e in crew) if (e.Alive) e.Pos.SetPos(e.Pos.X + d.X, e.Pos.Y + d.Y, e.Pos.Z + d.Z); }
        /// <summary>Puts a wall with a door, a ladder to a crow's nest and a step on an airship's deck. Returns where the helm is.</summary>
        BlockPos Fit(ISubGridBody b)
        {
            var hp = b.GetBlockPositions().First(q => b.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); const string plank = "horizonshulls:plywood-kapok";          // an oak log weighs 700 kilos, and this ship lifts a few hundred
            for (int k = -1; k <= 0; k++) for (int j = 0; j <= 1; j++) b.SetBlock(hp.X - 4, hp.Y + j, hp.Z + k, plank);
            string rung = Wood(q => q.Code.Path.StartsWith("ladder-wood") && q.CollisionBoxes?.FirstOrDefault() is { } c && c.Z1 < .1 && c.Z2 < .4), step = Wood(q => q.Code.Path.StartsWith("plankstairs") && q.Code.Path.Contains("up") && q.CollisionBoxes?.Length > 1 && q.CollisionBoxes.Any(c => c.Y1 > .4 && c.X2 < .6) && !q.CollisionBoxes.Any(c => c.Y1 > .4 && c.X2 > .6));
            for (int j = 0; j < 5; j++) { b.SetBlock(hp.X - 5, hp.Y + j, hp.Z - 1, plank); b.SetBlock(hp.X - 5, hp.Y + j, hp.Z, rung); }
            for (int k = -1; k <= 1; k++) b.SetBlock(hp.X - 4, hp.Y + 3, hp.Z + k, plank);
            b.SetBlock(hp.X - 2, hp.Y, hp.Z - 1, step); b.SetBlock(hp.X - 3, hp.Y, hp.Z - 1, plank); Hang(b, hp.AddCopy(-4, 0, 1)); return hp;
        }
        public static Ship crewed; public static EntityAgent mate; public static BlockPos helm;
        void Hang(ISubGridBody b, BlockPos cell)
        {
            var ba = sapi.World.BlockAccessor; var door = sapi.World.Blocks.First(q => q.Code?.Domain == "game" && q.Code.Path.StartsWith("door-solid") && !q.Code.Path.Contains("aged") && q.GetBehavior<BlockBehaviorDoor>() is { handopenable: true, width: 1, height: 2 }); var at = atlas.LivePos(b.Id, cell.X, cell.Y, cell.Z);
            ba.SetBlock(door.Id, at, new ItemStack(door)); var be = ba.GetBlockEntity(at).GetBehavior<BEBehaviorDoor>(); be.RotateYRad = GameMath.PIHALF;
            typeof(BEBehaviorDoor).GetMethod("SetupRotationsAndColSelBoxes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(be, new object[] { true }); door.GetBehavior<BlockBehaviorDoor>().placeMultiblockParts(sapi.World, at); be.Blockentity.MarkDirty(true); ba.MarkBlockDirty(at);
        }
    }
    internal static class Turned { public static double Turns(this Ship s) => s.ShaftSpeed / GameMath.TWOPI * 60; public static double Yaw(this ISubGridBody b) { var f = b.DirectionToWorld(new Vec3d(1, 0, 0)); return Math.Atan2(-f.Z, f.X); } }
}
