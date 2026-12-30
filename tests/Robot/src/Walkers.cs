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

        // ------------------------------------------------------------ #74: Land <-> Ship & Drawbridge Body Pathing

        EntityAgent ComeWorld(string code, Vec3d worldPos)
        {
            var type = sapi.World.EntityTypes.First(t => t.Code.Path.StartsWith(code));
            var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type);
            e.Pos.SetPos(worldPos.X, worldPos.Y + .05, worldPos.Z);
            e.PositionBeforeFalling.Set(worldPos.X, worldPos.Y, worldPos.Z);
            e.AlwaysActive = true;
            sapi.World.SpawnEntity(e);
            if (legs == 0) legs = sapi.Event.RegisterGameTickListener(Walk, 20);
            crew.Add(e);
            var tasks = e.GetBehavior<EntityBehaviorTaskAI>().TaskManager;
            tasks.StopTasks();
            foreach (var t in tasks.AllTasks.ToArray()) tasks.RemoveTask(t);
            return e;
        }

        IEnumerable<double> SendWorld(EntityAgent e, Vec3d worldTarget, double most, Action during = null, float speed = .02f, float near = .4f)
        {
            told = "nothing"; lowest = double.MaxValue;
            var way = e.GetBehavior<EntityBehaviorTaskAI>().PathTraverser;
            double t0 = sapi.World.ElapsedMilliseconds;
            string trail = ""; int n = 0;
            way.NavigateTo_Async(worldTarget.Clone(), speed, near, () => told = "there", () => told = "stuck", () => told = "no way");
            while (told == "nothing" && (took = (sapi.World.ElapsedMilliseconds - t0) / 1000) < most)
            {
                lowest = Math.Min(lowest, e.Pos.Y);
                if (n++ % 10 == 0) trail += FormattableString.Invariant($" {e.Pos.X:0.0},{e.Pos.Y:0.0},{e.Pos.Z:0.0}");
                during?.Invoke();
                yield return .05;
            }
            if (told != "there")
                Log(FormattableStringFactory($"  world {told} after {took:0.0}s, trail{trail}, FindWay={atlas.FindWay(e, worldTarget)?.Count}"));
            way.Stop();
        }

        /// <summary>A moored two-deck ship with a wide gangway opening on its -X rail, an upper main deck (feet y=4), 3-step stairs down to a real covered hold below deck (feet y=1, headroom 2 blocks under y=3 deck).</summary>
        ISubGridBody TwoDeckShip(Vec3d worldOrigin)
        {
            const string plank = "horizonshulls:planking-oak";
            string stepW = Wood(q => q.Code.Path.StartsWith("plankstairs") && q.Code.Path.Contains("up") && q.CollisionBoxes?.Length > 1 && q.CollisionBoxes.Any(c => c.Y1 > .4 && c.X2 < .6) && !q.CollisionBoxes.Any(c => c.Y1 > .4 && c.X2 > .6));
            var b = atlas.CreateBody("twodeck", worldOrigin);
            // Hull bottom at y=0 (feet y=1), hull sides at y=1..3, main deck at y=3 (feet y=4).
            for (int i = 0; i <= 9; i++)
                for (int k = 0; k <= 6; k++)
                {
                    b.SetBlock(i, 0, k, plank);
                    if (i is 0 or 9 || k is 0 or 6) for (int j = 1; j <= 3; j++) b.SetBlock(i, j, k, plank);
                }
            // Main deck at y=3 covering the aft hold (i=7..8 has real ceiling overhead!) and forward deck (i=1..2), leaving stairwell open at i=3..6, k=2..4.
            for (int i = 1; i <= 8; i++)
                for (int k = 1; k <= 5; k++)
                    if (!(i >= 3 && i <= 6 && k >= 2 && k <= 4))
                        b.SetBlock(i, 3, k, plank);
            // Rail at y=4 all round EXCEPT gangway opening on -X side (i=0, k=2..4).
            for (int i = 0; i <= 9; i++)
                for (int k = 0; k <= 6; k++)
                    if ((i is 0 or 9 || k is 0 or 6) && !(i == 0 && k >= 2 && k <= 4))
                        b.SetBlock(i, 4, k, plank);
            // Wide 3-step stairs from main deck (i=2, feet y=4) down to covered below-deck hold (i=6..8, feet y=1).
            for (int k = 2; k <= 4; k++)
            {
                b.SetBlock(3, 1, k, plank); b.SetBlock(3, 2, k, plank); b.SetBlock(3, 3, k, stepW);
                b.SetBlock(4, 1, k, plank); b.SetBlock(4, 2, k, stepW);
                b.SetBlock(5, 1, k, stepW);
            }
            return b;
        }

        /// <summary>Atlas Core #74: villager & wolf board over a plank to below deck and back; over a moving Axle drawbridge body and back; stop safely if ship leaves 3 steps away.</summary>
        IEnumerable<double> Boarding()
        {
            Clear(); Blow(_ => new Vec3d());
            var ba = sapi.World.BlockAccessor;
            int rock = h.Id("game:rock-granite"), plankId = h.Id("game:planks-aged-ud");

            // Build a dry quay platform 1 block above water (x = -5..0, z = qz-4..qz+4, top at Surface + 2) so the drawbridge hangs dry in air above the water.
            int qz = -11;
            for (int x = -5; x <= 0; x++)
                for (int z = qz - 4; z <= qz + 4; z++)
                {
                    ba.SetBlock(rock, At(x, z));
                    ba.SetBlock(rock, At(x, z).AddCopy(0, 1, 0));
                    for (int y = 2; y <= 6; y++) ba.SetBlock(0, At(x, z).AddCopy(0, y, 0));
                }
            // Clear air above water out to x = 22 around qz.
            for (int x = 1; x <= 22; x++)
                for (int z = qz - 5; z <= qz + 5; z++)
                    for (int y = 1; y <= 8; y++) ba.SetBlock(0, At(x, z).AddCopy(0, y, 0));

            // ---- Part 1: 1-block-wide world plank from quay (x=0) across x=1..4 at y=Surface+1 (top at Surface+2) to moored ship at x=5 ----
            for (int x = 1; x <= 4; x++)
                ba.SetBlock(plankId, At(x, qz).AddCopy(0, 1, 0));
            // Ship moored steady & anchored with main deck gangway (local x=0, y=4, z=3.5) flush with plank east end (x=5.05, y=Surface+2, z=qz+0.5).
            var ship = TwoDeckShip(new Vec3d(h.O.X + 10, h.Surface + 1, h.O.Z + qz));
            void Align(ISubGridBody body, Vec3d localAnchor, Vec3d worldTarget) => Place(body, body.Position + (worldTarget - body.LocalToWorld(localAnchor)));
            Align(ship, new Vec3d(0, 4.0, 3.5), new Vec3d(h.O.X + 5.05, h.Surface + 2.0, h.O.Z + qz + 0.5));
            var shipOrigin = ship.Position.Clone();
            ship.IsAnchored = true;
            yield return 1;
            Log($"#74 ship gangway world={ship.LocalToWorld(new Vec3d(0.5, 4.0, 3.5))}, hold world={ship.LocalToWorld(new Vec3d(7.5, 1.0, 3.5))}, plank tip=({h.O.X + 4.5},{h.Surface + 2.0},{h.O.Z + qz + 0.5})");

            var quayGoal = new Vec3d(h.O.X - 2.5, h.Surface + 2.0, h.O.Z + qz + 0.5);
            var holdLocal = new Vec3d(7.5, 1.0, 3.5);
            var holdWorld = ship.LocalToWorld(holdLocal);
            bool NearW(Entity e, Vec3d w, double d = 1.1) => Math.Abs(e.Pos.Y - w.Y) < .7 && Math.Sqrt(Math.Pow(e.Pos.X - w.X, 2) + Math.Pow(e.Pos.Z - w.Z, 2)) < d;

            // 1a. Villager: Land -> plank -> ship -> below deck -> back to Land (with targetDistance=0.8f to verify C1!).
            var man = ComeWorld("villager", quayGoal);
            yield return .5;
            var wayManIn = atlas.FindWay(man, holdWorld);
            Check("FindWay finds land -> plank -> below deck", wayManIn != null && wayManIn.Count >= 4, $"steps={wayManIn?.Count}");
            foreach (var q in SendWorld(man, holdWorld, 30, near: .8f)) yield return q;
            Check("villager walks over plank onto ship and below deck (near=0.8)", told == "there" && atlas.Aboard(man)?.Id == ship.Id && NearW(man, holdWorld, 1.3), $"{told} in {took:0.0}s, aboard={atlas.Aboard(man)?.Name}, local={ship.WorldToLocal(man.Pos.XYZ)}");
            var wayManOut = atlas.FindWay(man, quayGoal);
            Check("FindWay finds below deck -> plank -> land", wayManOut != null && wayManOut.Count >= 4, $"steps={wayManOut?.Count}");
            foreach (var q in SendWorld(man, quayGoal, 30, near: .8f)) yield return q;
            Check("villager walks back from below deck to land (near=0.8)", told == "there" && atlas.Aboard(man) == null && NearW(man, quayGoal, 1.3), $"{told} in {took:0.0}s, aboard={atlas.Aboard(man)?.Name}, pos={man.Pos.XYZ}");

            // 1b. Wolf: Land -> plank -> ship -> below deck -> back to Land.
            var wolf = ComeWorld("wolf-eurasian-adult", quayGoal.AddCopy(0, 0, -1));
            yield return .5;
            var wolfToPlank = atlas.FindWay(wolf, new Vec3d(h.O.X + 4.5, h.Surface + 2.0, h.O.Z + qz + 0.5));
            var wolfToDeck = atlas.FindWay(wolf, ship.LocalToWorld(new Vec3d(1.5, 4.0, 3.5)));
            var wolfToHold = atlas.FindWay(wolf, holdWorld);
            Log($"#74 wolf diag (plank): toPlank={wolfToPlank?.Count}, toDeck={wolfToDeck?.Count}, toHold={wolfToHold?.Count}");
            foreach (var q in SendWorld(wolf, holdWorld, 30)) yield return q;
            Check("wolf walks over plank onto ship and below deck", told == "there" && atlas.Aboard(wolf)?.Id == ship.Id && NearW(wolf, holdWorld, 1.3), $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}, local={ship.WorldToLocal(wolf.Pos.XYZ)}");
            foreach (var q in SendWorld(wolf, quayGoal, 30)) yield return q;
            Check("wolf walks back from below deck to land", told == "there" && atlas.Aboard(wolf) == null && NearW(wolf, quayGoal, 1.3), $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}, pos={wolf.Pos.XYZ}");

            // 1c. M1 & C3 & M2 regression checks: 0.65-block open-water gap rejected; non-flush wolf embark/disembark (-0.35 drop and +0.80 step-up).
            Align(ship, new Vec3d(0, 4.0, 3.5), new Vec3d(h.O.X + 5.65, h.Surface + 2.0, h.O.Z + qz + 0.5));
            yield return .2;
            Check("0.65-block open-water gap rejected by FindWay", atlas.FindWay(man, ship.LocalToWorld(holdLocal)) == null, $"got {atlas.FindWay(man, ship.LocalToWorld(holdLocal))?.Count}");

            Align(ship, new Vec3d(0, 4.0, 3.5), new Vec3d(h.O.X + 5.05, h.Surface + 1.65, h.O.Z + qz + 0.5)); // deck 0.35 below plank (C3 drop-in)
            yield return .3;
            var lowDeck = ship.LocalToWorld(new Vec3d(2.0, 4.0, 3.5));
            foreach (var q in SendWorld(wolf, lowDeck, 25)) yield return q;
            Check("wolf boards lower deck (-0.35) without straddle deadlock", told == "there" && atlas.Aboard(wolf)?.Id == ship.Id, $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}");
            foreach (var q in SendWorld(wolf, quayGoal, 25)) yield return q;
            Check("wolf disembarks from lower deck (+0.35 step) back to land", told == "there" && atlas.Aboard(wolf) == null, $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}");

            Align(ship, new Vec3d(0, 4.0, 3.5), new Vec3d(h.O.X + 5.05, h.Surface + 2.80, h.O.Z + qz + 0.5)); // deck 0.80 above plank (M2 > 0.65 wolf step-up)
            yield return .3;
            var highDeck = ship.LocalToWorld(new Vec3d(2.0, 4.0, 3.5));
            foreach (var q in SendWorld(wolf, highDeck, 25)) yield return q;
            Check("wolf boards higher deck (+0.80 step-up) without wall deadlock", told == "there" && atlas.Aboard(wolf)?.Id == ship.Id, $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}");
            foreach (var q in SendWorld(wolf, quayGoal, 25)) yield return q;
            Check("wolf disembarks from higher deck (-0.80 drop) back to land", told == "there" && atlas.Aboard(wolf) == null, $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}");

            // Restore ship flush for Part 2.
            Align(ship, new Vec3d(0, 4.0, 3.5), new Vec3d(h.O.X + 5.05, h.Surface + 2.0, h.O.Z + qz + 0.5));
            yield return .2;

            // ---- Part 2: Remove world plank; span quay -> ship with a dry moving Axle drawbridge body! ----
            for (int x = 1; x <= 4; x++) ba.SetBlock(0, At(x, qz).AddCopy(0, 1, 0));
            yield return .2;
            // Verify negative check with open water gap: FindWay returns null!
            Check("FindWay returns null across open water gap", atlas.FindWay(man, holdWorld) == null, $"got {atlas.FindWay(man, holdWorld)?.Count}");

            // Create a dry 4x3 drawbridge body on an Axle joint at the quay edge (local (0,1,1.5) aligned to world (O.X+1.0, Surface+2.0, O.Z+qz+0.5), level stop MinLimit=0).
            var bridge = atlas.CreateBody("drawbridge", new Vec3d(h.O.X + 3, h.Surface + 1, h.O.Z + qz));
            for (int i = 0; i <= 3; i++) for (int k = 0; k <= 2; k++) bridge.SetBlock(i, 0, k, "horizonshulls:planking-oak");
            Align(bridge, new Vec3d(0, 1.0, 1.5), new Vec3d(h.O.X + 1.0, h.Surface + 2.0, h.O.Z + qz + 0.5));
            var bridgeOrigin = bridge.Position.Clone();
            atlas.TryCreateJoint(new JointSpec
            {
                Type = JointType.Axle, BodyAId = bridge.Id,
                LocalAnchorA = new Vec3d(0, 1, 1.5),
                LocalAnchorB = new Vec3d(h.O.X + 1.0, h.Surface + 2.0, h.O.Z + qz + 0.5),
                LocalAxisA = new Vec3d(0, 0, 1), LocalAxisB = new Vec3d(0, 0, 1),
                MinLimit = 0, MaxLimit = 1.4
            }, out var axleHandle, out var jErr);
            yield return 1;
            Log($"#74 bridge west={bridge.LocalToWorld(new Vec3d(0.5, 1.0, 1.5))}, east={bridge.LocalToWorld(new Vec3d(3.5, 1.0, 1.5))}");

            var wayBrIn = atlas.FindWay(man, holdWorld); double asked = 0; var stood = man.Pos.XYZ; int before = wayBrIn?.Count ?? -1;
            while (wayBrIn == null && asked < 5) { yield return .25; asked += .25; wayBrIn = atlas.FindWay(man, holdWorld); }
            Log($"#74 way over the new bridge: {before} steps at once, {wayBrIn?.Count ?? -1} after {asked:0.00} s; he stood at {stood}, now at {man.Pos.XYZ}, bridge moves {bridge.LinearVelocity.Length():0.000}, turns {bridge.AngularVelocity.Length():0.000}, asleep {bridge.IsSleeping}");
            Check("FindWay crosses moving drawbridge body (Land -> Bridge -> Ship)", wayBrIn != null && wayBrIn.Count >= 5 && atlas.GetBody(bridge.Id) != null, $"steps={wayBrIn?.Count}, axleErr={jErr}");

            // 2a. Villager over drawbridge body to below deck and back.
            foreach (var q in SendWorld(man, holdWorld, 35)) yield return q;
            Check("villager walks over drawbridge body to below deck", told == "there" && atlas.Aboard(man)?.Id == ship.Id && NearW(man, holdWorld, 1.2), $"{told} in {took:0.0}s, aboard={atlas.Aboard(man)?.Name}");
            foreach (var q in SendWorld(man, quayGoal, 35)) yield return q;
            Check("villager walks back over drawbridge body to land", told == "there" && atlas.Aboard(man) == null && NearW(man, quayGoal, 1.2), $"{told} in {took:0.0}s, aboard={atlas.Aboard(man)?.Name}");

            // 2b. Wolf over drawbridge body to below deck and back.
            Log($"#74 wolf diag (bridge): toDeck={atlas.FindWay(wolf, ship.LocalToWorld(new Vec3d(1.5, 4.0, 3.5)))?.Count}, toHold={atlas.FindWay(wolf, holdWorld)?.Count}");
            foreach (var q in SendWorld(wolf, holdWorld, 35)) yield return q;
            Check("wolf walks over drawbridge body to below deck", told == "there" && atlas.Aboard(wolf)?.Id == ship.Id && NearW(wolf, holdWorld, 1.3), $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}");
            foreach (var q in SendWorld(wolf, quayGoal, 35)) yield return q;
            Check("wolf walks back over drawbridge body to land", told == "there" && atlas.Aboard(wolf) == null && NearW(wolf, quayGoal, 1.3), $"{told} in {took:0.0}s, aboard={atlas.Aboard(wolf)?.Name}");

            // ---- Part 3: Ship leaves while villager is ~3 steps away -> stops safely (both Land->Ship and Ship->Land!) ----
            // 3a. Land -> Ship: villager starts 3.5 blocks from quay edge; ship pulls away when villager is ~3 steps from the ship seam.
            man.Pos.SetPos(h.O.X - 3.5, h.Surface + 2.05, h.O.Z + qz + 0.5);
            yield return .4;
            bool departed = false;
            var deckTarget = ship.LocalToWorld(new Vec3d(2.5, 4.0, 3.5));
            foreach (var q in SendWorld(man, deckTarget, 15, () =>
            {
                if (!departed && man.Pos.X > h.O.X - 2.0)
                {
                    departed = true;
                    ship.IsAnchored = false;
                    ship.Wake();
                    ship.LinearVelocity = new Vec3d(1.6, 0, 0);
                }
                else if (departed) ship.LinearVelocity = new Vec3d(1.6, 0, 0);
            })) yield return q;
            yield return .5;
            bool stoppedSafeLand = departed && told == "stuck" && man.Pos.Y >= h.Surface + 1.9 && !man.Swimming && atlas.Aboard(man) == null;
            Check("ship leaves 3 steps away (Land -> Ship): villager stops dry on quay/bridge", stoppedSafeLand, $"departed={departed}, told={told}, pos=({man.Pos.X - h.O.X:0.00},{man.Pos.Y - h.Surface:0.00}), swim={man.Swimming}, aboard={atlas.Aboard(man)?.Name}");

            // 3b. Ship -> Land: re-moor ship & level bridge cleanly, place villager 3.5 steps back from rail on deck, send ashore, ship leaves!
            Place(ship, shipOrigin); ship.LinearVelocity = new Vec3d(); ship.AngularVelocity = new Vec3d(); ship.IsAnchored = true;
            Place(bridge, bridgeOrigin); bridge.GetType().GetProperty("RotationQuat").SetValue(bridge, AtlasCore.Math.QuaternionD.Identity); bridge.LinearVelocity = new Vec3d(); bridge.AngularVelocity = new Vec3d();
            yield return .5;
            var deckStart = ship.LocalToWorld(new Vec3d(2.5, 4.0, 3.5));
            man.Pos.SetPos(deckStart.X, deckStart.Y + .05, deckStart.Z);
            yield return .6;
            departed = false;
            foreach (var q in SendWorld(man, quayGoal, 15, () =>
            {
                var loc = ship.WorldToLocal(man.Pos.XYZ);
                if (!departed && loc.X < 2.2)
                {
                    departed = true;
                    ship.IsAnchored = false;
                    ship.Wake();
                    ship.LinearVelocity = new Vec3d(1.6, 0, 0);
                }
                else if (departed) ship.LinearVelocity = new Vec3d(1.6, 0, 0);
            })) yield return q;
            yield return .5;
            var endLoc = ship.WorldToLocal(man.Pos.XYZ);
            bool stoppedSafeShip = departed && told == "stuck" && atlas.Aboard(man)?.Id == ship.Id && endLoc.Y >= 3.8 && !man.Swimming;
            Check("ship leaves 3 steps away (Ship -> Land): villager stops safely aboard", stoppedSafeShip, $"departed={departed}, told={told}, local=({endLoc.X:0.00},{endLoc.Y:0.00}), swim={man.Swimming}, aboard={atlas.Aboard(man)?.Name}");

            // 3c. Negative check: raised drawbridge (tilted > 40 deg) is rejected by FindWay and NavigateTo_Async.
            Place(ship, shipOrigin); ship.LinearVelocity = new Vec3d(); ship.AngularVelocity = new Vec3d(); ship.IsAnchored = true;
            var raisedQ = new AtlasCore.Math.QuaternionD(0, 0, Math.Sin(0.45), Math.Cos(0.45)); // ~51.5 deg raised
            bridge.GetType().GetProperty("RotationQuat").SetValue(bridge, raisedQ);
            man.Pos.SetPos(quayGoal.X, quayGoal.Y + .05, quayGoal.Z);
            yield return .4;
            Check("raised drawbridge body rejected by FindWay", atlas.FindWay(man, holdWorld) == null, $"got {atlas.FindWay(man, holdWorld)?.Count}");

            // 3d. M9: Land -> Bridge -> Land across a moat (even when a long 18-block land detour exists around the moat!).
            // Build an east bank at x=5..8, z=qz-4..qz+4 and a long 1-wide detour causeway along z=qz+5 connecting x=0..5.
            for (int x = 5; x <= 8; x++)
                for (int z = qz - 4; z <= qz + 4; z++)
                { ba.SetBlock(rock, At(x, z)); ba.SetBlock(rock, At(x, z).AddCopy(0, 1, 0)); }
            for (int x = 0; x <= 5; x++) { ba.SetBlock(rock, At(x, qz + 5)); ba.SetBlock(rock, At(x, qz + 5).AddCopy(0, 1, 0)); }
            for (int z = qz - 4; z <= qz + 5; z++) { ba.SetBlock(rock, At(0, z).AddCopy(0, 1, 0)); ba.SetBlock(rock, At(5, z).AddCopy(0, 1, 0)); }
            // Move ship away so bridge lands directly on east bank at x=5.
            Place(ship, shipOrigin.AddCopy(30, 0, 0));
            Place(bridge, bridgeOrigin); bridge.GetType().GetProperty("RotationQuat").SetValue(bridge, AtlasCore.Math.QuaternionD.Identity);
            yield return .4;
            var eastBank = new Vec3d(h.O.X + 6.5, h.Surface + 2.0, h.O.Z + qz + 0.5);
            var bridgeCross = atlas.FindWay(man, eastBank);
            Check("Land -> Bridge -> Land prefers lowered bridge over detour", bridgeCross != null && bridgeCross.Count < 14, $"steps={bridgeCross?.Count}");
            foreach (var q in SendWorld(man, eastBank, 25, near: .8f)) yield return q;
            Check("villager crosses Land -> Bridge -> Land", told == "there" && atlas.Aboard(man) == null && NearW(man, eastBank, 1.3), $"{told} in {took:0.0}s, pos={man.Pos.XYZ}");

            // 3e. C2: Multi-ship unreachable performance budget (< 12 ms for 3 moored ships + walled-off goal).
            var s2 = TwoDeckShip(shipOrigin.AddCopy(0, 0, 12)); s2.IsAnchored = true;
            var s3 = TwoDeckShip(shipOrigin.AddCopy(0, 0, -12)); s3.IsAnchored = true;
            // The quickest of five: the others tell how busy the computer is. Half a second apart, so that the seams are looked for anew each time.
            double quickest = double.MaxValue, slowest = 0; bool never = true;
            for (int i = 0; i < 5; i++)
            {
                yield return .5;
                var swPerf = System.Diagnostics.Stopwatch.StartNew();
                never &= atlas.FindWay(man, new Vec3d(h.O.X + 40, h.Surface + 2.0, h.O.Z + qz + 0.5)) == null;
                double ms = swPerf.Elapsed.TotalMilliseconds; quickest = Math.Min(quickest, ms); slowest = Math.Max(slowest, ms);
            }
            Check("multi-ship unreachable FindWay bounded (< 12 ms)", never && quickest < 12.0, $"null={never}, ms={quickest:0.00} at best, {slowest:0.00} at worst of five");

            man.Die(EnumDespawnReason.Removed);
            wolf.Die(EnumDespawnReason.Removed);
            Clear();
            yield return .1;
        }
    }
    internal static class Turned { public static double Turns(this Ship s) => s.ShaftSpeed / GameMath.TWOPI * 60; public static double Yaw(this ISubGridBody b) { var f = b.DirectionToWorld(new Vec3d(1, 0, 0)); return Math.Atan2(-f.Z, f.X); } }
}
