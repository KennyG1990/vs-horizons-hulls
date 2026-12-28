using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using AtlasCore.Api;
using HorizonsHulls;
using OpenTK.Graphics.OpenGL;
using RopeWerks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace HullsRobot
{
    /// <summary>
    /// The sets for the trailer. Everything in it is the game as it is: real ships, real ropes, the game's own weather and light. A set is put up on the server, says where the camera flies, and starts to act when the camera runs.
    /// </summary>
    public sealed partial class Robot
    {
        /// <summary>Where the eye is and what it looks at, so many seconds into the shot. Bodies are asked for as the player's game draws them.</summary>
        internal delegate (Vec3d Eye, Vec3d At) Flight(double t, System.Func<ISubGridBody, ISubGridBody> now);
        internal static volatile string want, set; internal static volatile bool action; internal static Flight flight; internal static double takes; internal static float lens; internal static Vec3d stand;

        IEnumerable<double> Film()
        {
            Clear(); yield return .5;
            while (true)
            {
                if (want == null) { yield return .05; continue; }
                string name = want; want = null; action = false; flight = null; lens = 60; takes = 8; Log($"film: setting up {name}");
                var scene = Scene(name).GetEnumerator(); while (true) { double w; try { if (!scene.MoveNext()) break; w = scene.Current; } catch (Exception e) { sapi.Logger.Notification("[robot] FAIL scene " + name + ": " + e); set = name; break; } yield return w; } Log($"film: {name} is over");          // one set that falls over costs one scene
            }
        }
        /// <summary>The nearest place ashore that is level and has nothing growing on it, just above the ground.</summary>
        BlockPos Open(int half)
        {
            var ba = sapi.World.BlockAccessor; BlockPos best = null; double least = double.MaxValue;
            for (int x = -150; x <= 150; x += 6) for (int z = -150; z <= 150; z += 6)
            {
                int low = 999, high = 0, trees = 0; bool wet = false; for (int i = -half; i <= half; i += half / 4) for (int k = -half; k <= half; k += half / 4) { var p = new BlockPos(h.O.X + x + i, 0, h.O.Z + z + k, 0); if (ba.GetMapChunkAtBlockPos(p) == null) { wet = true; continue; } p.Y = ba.GetTerrainMapheightAt(p); low = Math.Min(low, p.Y); high = Math.Max(high, p.Y); if (ba.GetRainMapHeightAt(p) > p.Y + 2) trees++; p.Y++; wet |= ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0; }
                double worth = (high - low) * 3 + trees * 2 + Math.Sqrt(x * x + z * z) * .02; if (!wet && worth < least) { least = worth; best = new BlockPos(h.O.X + x, 0, h.O.Z + z, 0); best.Y = ba.GetTerrainMapheightAt(best) + 1; }
            }
            Log($"film: open ground at {best?.X - h.O.X} {best?.Y - h.Surface} {best?.Z - h.O.Z}, {least:0.0}"); return best ?? throw new InvalidOperationException("no open ground");
        }
        /// <summary>The set stands. Waits for the camera.</summary>
        IEnumerable<double> Ready(string name, double sec, Flight f, float lens = 60) { (flight, takes, Robot.lens) = (f, sec, lens); var (eye, _) = f(0, b => b); stand = eye; set = name; double t = 0; while (!action && t < 60) { yield return .02; t += .02; } }
        static double Ease(double t) { t = GameMath.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        static Vec3d Mix(Vec3d a, Vec3d b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
        static Vec3d Round(Vec3d c, double degrees, double far, double up) { double a = degrees * GameMath.DEG2RAD; return new(c.X + Math.Cos(a) * far, c.Y + up, c.Z + Math.Sin(a) * far); }
        Vec3d Set(double x, double y, double z) => new(h.O.X + x, h.Surface + y, h.O.Z + z);
        int Like(string code) { var b = sapi.World.GetBlock(new AssetLocation(code)) ?? sapi.World.Blocks.FirstOrDefault(q => q?.Code != null && q.Code.ToString().StartsWith(code)); if (b == null) Log($"FAIL no block like {code}"); return b?.Id ?? 0; }
        void Build(int x, int y, int z, string code) => sapi.World.BlockAccessor.SetBlock(Like(code), new BlockPos(h.O.X + x, h.Surface + y, h.O.Z + z, 0));
        /// <summary>Warm air into the bag at once, enough to carry the ship. Without that it would fall first.</summary>
        void Hot(Ship s, double share) { Run(.4); s.Body.IsAnchored = true; double volume = s.Bags.Sum(b => b.Volume); for (int k = 0; k < 40; k++) foreach (var b in s.Bags) b.AddHeat((share * s.Mass * b.Volume / volume - b.LiftKg) / Math.Max(.1, b.LiftPerDegreeKg) * b.JoulesPerDegree); s.Body.IsAnchored = false; s.Body.LinearVelocity = new Vec3d(); s.Body.AngularVelocity = new Vec3d(); }
        /// <summary>Where the flights are, in blocks from the harbour. Another landscape has another best place.</summary>
        static readonly int[] over = (Environment.GetEnvironmentVariable("FILM_AT") ?? "10,0,0").Split(',').Select(int.Parse).ToArray();
        IEnumerable<double> Loaded(int x, int z)
        {
            bool here = false; int cx = (h.O.X + x) / 32, cz = (h.O.Z + z) / 32; sapi.WorldManager.LoadChunkColumnPriority(cx - 3, cz - 3, cx + 5, cz + 3, new Vintagestory.API.Server.ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => here = true }); double t = 0; while (!here && t < 90) { yield return .1; t += .1; } if (!here) Log($"FAIL the land for the flight was not loaded");
        }
        /// <summary>A ship in the air, warm, steady and under way.</summary>
        Ship Aloft(int x, int up, int z, double steam)
        {
            (x, up, z) = (x + over[0], up + over[2], z + over[1]); var s = Flyer(x, h.Surface + up, z, cold: true); Hot(s, 1); s.SetSteam(steam); s.Climb = 1; Run(1); s.Climb = 0; for (int i = 0; i < 80; i++) { Run(1); var p = s.Body.Position; Place(s.Body, new Vec3d(h.O.X + x, p.Y, h.O.Z + z)); }
            Log($"film: aloft at {s.Body.Position.Y - h.Surface:0} over the harbour, wanted {up}, {s.Speed:0.0} blocks/s, tilt {Tilt(s.Body):0.0}, {s.Height(sapi.World.BlockAccessor):0} over the ground"); return s;
        }

        /// <summary>Set in the air, warm, and let go: it has to stay where it is.</summary>
        IEnumerable<double> LetGo()
        {
            foreach (double steam in new[] { 0.0, 1 })
            {
                Clear(); Blow(_ => new Vec3d()); yield return .1; var s = Flyer(45, h.Surface + 34, 0, cold: true); Hot(s, 1); s.SetSteam(steam); double y0 = s.Body.Position.Y; string Say() => FormattableString.Invariant($"{s.Body.Position.Y - y0:0.0} up, {s.Body.LinearVelocity.Y:0.00} blocks/s, lift {s.Lift:0} of {s.Mass:0}, {s.Celsius:0.0} inside {s.Body.OutsideCelsius:0.0} outside, holds {s.HeldHeight:0.0}, flying {s.Flying}, flame {s.Flame:0.00} vent {s.Vent:0.00}, tilt {Tilt(s.Body):0.0}"); Log($"  let go: {Say()}");
                s.Climb = 1; Run(1); s.Climb = 0; double low = 0; for (int i = 0; i < 80; i++) { Run(1, () => Keep(s)); low = Math.Min(low, s.Body.Position.Y - y0); if (i < 10 || i % 10 == 9) Log($"  {i + 1} s: {Say()}"); }
                Check($"let go in the air it stays up, steam {steam:0}", low > -3 && s.Flying, $"at most {-low:0.0} blocks down, after 80 s {Say()}"); yield return .1;
            }
            Clear();
        }

        IEnumerable<double> Scene(string name)
        {
            Clear(); yield return .3; Blow(_ => new Vec3d(1.5, 0, 0)); var ba = sapi.World.BlockAccessor; foreach (var w in Loaded(over[0], over[1])) yield return w;
            if (name.StartsWith("l-")) { foreach (var w in LessonScene(name)) yield return w; yield break; }
            switch (name)
            {
                case "house":
                {
                    // a cottage on the quay, light in its window. It stays where it is
                    int cx = -5, cz = -14; for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) for (int y = 1; y <= 8; y++) Build(cx + x, y, cz + z, "game:air");
                    for (int y = 1; y <= 4; y++) for (int x = -3; x <= 3; x++) for (int z = -2; z <= 2; z++) if (Math.Abs(x) == 3 || Math.Abs(z) == 2) { bool post = Math.Abs(x) == 3 && Math.Abs(z) == 2, window = y == 3 && (Math.Abs(x) is 1 && Math.Abs(z) == 2 || Math.Abs(x) == 3 && z == 0), door = x == 0 && z == 2 && y <= 2; Build(cx + x, y, cz + z, door ? "game:air" : post ? "game:log-placed-oak-ud" : window ? "game:glass-plain" : y == 1 ? "game:cobblestone-granite" : "game:planks-aged-ud"); }
                    for (int k = 0; k <= 3; k++) for (int x = -4; x <= 4; x++) foreach (int z in new[] { -3 + k, 3 - k }) Build(cx + x, 5 + k, cz + z, "game:hay-normal-ud"); for (int k = 0; k < 3; k++) foreach (int x in new[] { -3, 3 }) for (int z = -2 + k; z <= 2 - k; z++) Build(cx + x, 5 + k, cz + z, "game:planks-aged-ud");
                    Build(cx, 3, cz, "game:torch-basic-lit-up"); Build(cx - 2, 3, cz, "game:torch-basic-lit-up"); var c = Set(cx + .5, 3, cz + .5); foreach (var w in Ready(name, 7, (t, _) => (Mix(Set(cx + 15, 3.4, cz + 15), Set(cx + 10.5, 3.1, cz + 10.5), t / 7), c), 45)) yield return w; yield return 9; yield break;
                }
                case "burner":
                {
                    var s = Flyer(45, h.Surface + 6, 0, cold: true); s.Body.IsAnchored = true; Run(1); var at = s.Body.GetBlockPositions().Where(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:burner")).OrderBy(p => p.X).ElementAt(1); Vec3d On(ISubGridBody b, double x, double y, double z) => b.LocalToWorld(new Vec3d(at.X + .5 + x, at.Y + y, at.Z + .5 + z));
                    foreach (var w in Ready(name, 5, (t, now) => { var b = now(s.Body); return (On(b, 2.6 - t * .12, .55, 2.1 - t * .06), On(b, 0, 1.0 + Ease(t / 5) * 3.2, 0)); }, 65)) yield return w; yield return .7; s.Body.IsAnchored = false; s.Climb = 1; yield return 7; yield break;
                }
                case "fill":
                {
                    // the bag fills in seconds instead of minutes
                    var s = Flyer(45, h.Surface, 0, cold: true); Run(8); s.Body.IsAnchored = true; foreach (var b in s.Bags) b.AddHeat(-1e12); var c = s.Body.LocalToWorld(s.Body.Bags[0].LocalCentre);
                    foreach (var w in Ready(name, 5, (t, _) => (Round(c.AddCopy(0, -13, 0), 62 + t * 3, 33, 0), c.AddCopy(0, -3, 0)), 62)) yield return w; for (double t = 0; t < 7; t += .05) { foreach (var b in s.Bags) if (b.Celsius < b.Outside + 62) b.AddHeat(b.JoulesPerDegree * .8); s.Body.SetSignal("fill", GameMath.Clamp((s.Celsius - s.Body.OutsideCelsius) / 60, 0, 1)); yield return .05; } yield break;
                }
                case "propeller":
                {
                    var s = Flyer(45, h.Surface + 14, 0, cold: true); s.Body.IsAnchored = true; Run(1); var at = Cell(s, "propeller"); foreach (var w in Ready(name, 5, (t, now) => { var b = now(s.Body); return (b.LocalToWorld(new Vec3d(at.X + 4.6 - t * .3, at.Y + 1.5, at.Z + 5.2 - t * .25)), b.LocalToWorld(new Vec3d(at.X + .6, at.Y + .5, at.Z + .5))); }, 60)) yield return w; s.SetSteam(1); yield return 7; yield break;
                }
                case "gears":
                {
                    var s = Flyer(45, h.Surface + 14, 0, cold: true); s.Body.IsAnchored = true; s.SetSteam(.7); Run(12); var at = Cell(s, "engine"); foreach (var w in Ready(name, 4.5, (t, now) => { var b = now(s.Body); return (b.LocalToWorld(new Vec3d(at.X + 2.4 - t * .1, at.Y + 1.5 + t * .25, at.Z + 2.5)), b.LocalToWorld(new Vec3d(at.X - .4, at.Y + .8 + t * .35, at.Z + .5))); }, 62)) yield return w; yield return 6; yield break;
                }
                case "floats":
                {
                    // wood floats, iron sinks
                    var wood = Load(Set(30, 4.5, -7), Raft(3, 2, (_, _) => "planks-oak-ud")); var iron = Load(Set(35, 5.2, -7), (0, 0, 0, "metalblock-new-plain-iron"), (1, 0, 0, "metalblock-new-plain-iron")); wood.IsAnchored = iron.IsAnchored = true;
                    foreach (var w in Ready(name, 5, (t, _) => (Mix(Set(33, 1.7, 1.2), Set(33.4, 1.4, -.4), t / 5), Set(33.8, .8 + 1.6 * (1 - Ease(t / 1.5)), -6)), 60)) yield return w; yield return .3; wood.IsAnchored = iron.IsAnchored = false; wood.Wake(); iron.Wake(); yield return 6; yield break;
                }
                case "liftoff":
                {
                    var s = Flyer(45, h.Surface, 0); Run(6); s.Climb = 1; for (int i = 0; i < 400 && s.Height(ba) < .3; i++) Run(.2); var from = s.Body.Position.Clone(); s.SetSteam(.35); Log($"film: leaves the water at {s.Body.LinearVelocity.Y:0.00} blocks/s");
                    foreach (var w in Ready(name, 11, (t, now) => { var b = now(s.Body).Position; return (Round(new Vec3d(from.X, h.Surface, from.Z), 128 - t * 2.6, 37 + t * .5, 2.2 + t * .8), Mix(from.AddCopy(0, -5, 0), b, .8)); }, 72)) yield return w; for (double t = 0; t < 13; t += .1) { s.Climb = 1; yield return .1; } yield break;
                }
                case "flyby":
                {
                    var s = Aloft(0, 30, 0, 1); var at = s.Body.Position.Clone(); double k0 = s.Low;
                    foreach (var w in Ready(name, 12, (t, now) => { var b = now(s.Body); return (new Vec3d(at.X + 48, at.Y - 13, at.Z + 9), b.LocalToWorld(s.Body.WeightAt).AddCopy(0, 5, 0)); }, 70)) yield return w; for (double t = 0; t < 14; t += .1) yield return .1; yield break;
                }
                case "above":
                {
                    var s = Aloft(0, 34, 0, 1); foreach (var w in Ready(name, 9, (t, now) => { var b = now(s.Body).Position; return (Round(b, 205 + t * 5, 44, 17 - t * .9), b.AddCopy(3, -2, 0)); }, 64)) yield return w; yield return 11; yield break;
                }
                case "sling":
                {
                    // a crate of half a tonne on four ropes
                    var s = Aloft(0, 42, 0, .55); var b = s.Body; var bal = HorizonsHulls.Overview.Gather.Of(atlas, s); var hooks = bal.Hooks(); var mid = new Vec3d(); foreach (var (_, k) in hooks) mid += k * .25; mid.Y -= 11; var load = Load(b.LocalToWorld(mid), (0, 0, 0, "planks-aged-ud"), (0, 1, 0, "chest-east")); var ring = new Vec3d(.5, 2, .5); Place(load, load.Position + (b.LocalToWorld(mid) - load.LocalToWorld(ring))); load.LinearVelocity = b.LinearVelocity.Clone();
                    foreach (var (cell, k) in hooks) { double len = k.DistanceTo(mid) + .02; atlas.AddRope(Flax(), RopeEnd.ToBody(b.Id, k, cell), RopeEnd.ToBody(load.Id, ring, new BlockPos(0, 1, 0, 0)), len, len); } for (int i = 0; i < 150; i++) { Run(1); var p = b.Position; var back = new Vec3d(h.O.X + over[0] - p.X, 0, h.O.Z + over[1] - p.Z); Place(b, p + back); Place(load, load.Position + back); } Log($"film: load {load.Mass:0} kg, {load.Position.Y - h.Surface:0} over the water, ship {b.Position.Y - h.Surface:0}"); load.LinearVelocity = load.LinearVelocity.AddCopy(-1.4, 0, 2.0);          // the burner needs its time to carry the load as well
                    foreach (var w in Ready(name, 9, (t, now) => { var c = now(load).Position; var up = now(b).Position; return (Round(c, 140 - t * 6, 13 + t * .9, -3.2 + t * .3), Mix(c, up, .22 + t * .012)); }, 74)) yield return w; yield return 11; yield break;
                }
                case "snap":
                {
                    // three tonnes on a rope for two
                    var beam = new BlockPos(h.O.X + 34, h.Surface + 14, h.O.Z - 8, 0); for (int x = -3; x <= 3; x++) ba.SetBlock(h.Id("game:log-placed-oak-we"), beam.AddCopy(x, 0, 0)); for (int y = -17; y < 0; y++) foreach (int x in new[] { -3, 3 }) ba.SetBlock(h.Id("game:log-placed-oak-ud"), beam.AddCopy(x, y, 0));
                    var top = new Vec3d(beam.X + .5, beam.Y - .04, beam.Z + .5); var ring = new Vec3d(.5, 1, .5); var stone = Load(top.AddCopy(-.5, -6.5, -.5), (0, 0, 0, "rock-granite")); stone.IsAnchored = true; var spec = Flax(); var rope = atlas.AddRope(new RopeSpec { Kind = spec.Kind, Texture = spec.Texture, KgPerBlock = spec.KgPerBlock, Stretch = spec.Stretch, Breaks = 2.2 * 9810 }, RopeEnd.ToWorld(top, beam), RopeEnd.ToBody(stone.Id, ring, new BlockPos(0, 0, 0, 0)), 6.5, 6.5);
                    foreach (var w in Ready(name, 4.5, (t, now) => { var c = now(stone).Position; return (new Vec3d(top.X + 3.6 - t * .1, top.Y - 5.2, top.Z + 5.4), new Vec3d(top.X, Math.Max(c.Y + 1.2, h.Surface + .6), top.Z)); }, 62)) yield return w; yield return .8; stone.IsAnchored = false; stone.Wake(); yield return 6; for (int x = -3; x <= 3; x++) ba.SetBlock(0, beam.AddCopy(x, 0, 0)); for (int y = -17; y < 0; y++) foreach (int x in new[] { -3, 3 }) ba.SetBlock(0, beam.AddCopy(x, y, 0)); yield break;
                }
                case "winches":
                {
                    Blow(_ => new Vec3d(15, 0, 0)); const int wx = 30, wy = 11, wz = -14; for (int x = wx - 1; x <= wx + 5; x++) for (int k = 0; k <= 1; k++) Build(x, wy - 1, wz + 1 - k, "game:planks-aged-ud"); foreach (int x in new[] { wx - 1, wx + 5 }) for (int y = -3; y < wy - 1; y++) foreach (int k in new[] { 0, 1 }) Build(x, y, wz + k, "game:log-placed-oak-ud");
                    foreach (int x in new[] { 0, 1, 2 }) Build(wx + x, wy, wz, "ropewerks:winch-south"); Build(wx + 3, wy, wz, "game:woodenaxle-we"); Build(wx + 4, wy, wz, "game:windmillrotor-wood-east"); yield return .5; for (int x = wx; x < wx + 3; x++) Build(x, wy - 1, wz + 1, "game:air");
                    var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62); var rotorAt = new BlockPos(h.O.X + wx + 4, h.Surface + wy, h.O.Z + wz, 0); void Sails() { if (ba.GetBlockEntity(rotorAt)?.GetBehavior<BEBehaviorWindmillRotor>() is { } r) { len.SetValue(r, 5); r.Blockentity.MarkDirty(true); } } Sails();
                    var who = Person("miller", 990020); var coil = (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-iron")); var winch = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south"));
                    for (int x = 0; x < 3; x++)
                    {
                        var sel = new BlockSelection { Position = new BlockPos(h.O.X + wx + x, h.Surface + wy, h.O.Z + wz, 0), Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }; who.Slot.Itemstack = coil.Roll(20); winch.OnBlockInteractStart(sapi.World, who.Player, sel); winch.OnBlockInteractStop(.1f, sapi.World, who.Player, sel); if ((ba.GetBlockEntity(sel.Position) as WinchEntity)?.Rope is not { } r) { Log($"FAIL no rope on winch {x}"); continue; }
                        for (double at = r.Length; at < 7.5 + x * .9; at += .4) { atlas.SetRopeLength(r.Id, at + .4, r.Full); Run(.1); } var stone = Load(r.PointAt(0).AddCopy(0, 40, 4), (0, 0, 0, new[] { "rock-granite", "planks-oak-ud", "rock-granite" }[x] is "rock-granite" ? "planks-aged-ud" : "planks-oak-ud")); var ring = new Vec3d(.5, 1, .5); Place(stone, stone.Position + (r.PointAt(0).AddCopy(0, .1, 0) - stone.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(stone.Id, ring, new BlockPos(0, 0, 0, 0)));
                    }
                    Run(6); for (int i = 0; i < 40; i++) { Sails(); yield return .1; } void Lever(int x) => (ba.GetBlockEntity(new BlockPos(h.O.X + wx + x, h.Surface + wy, h.O.Z + wz, 0)) as WinchEntity)?.Lever(false); for (int x = 0; x < 3; x++) (ba.GetBlockEntity(new BlockPos(h.O.X + wx + x, h.Surface + wy, h.O.Z + wz, 0)) as WinchEntity)?.Brake(true);
                    foreach (var w in Ready(name, 16, (t, _) => (Mix(Set(wx - 6, 2.2, wz + 16), Set(wx + 2, 5.5, wz + 13), Ease(t / 16)), Mix(Set(wx + 1.5, 5, wz), Set(wx + 2.2, 6.5, wz), Ease(t / 16))), 60)) yield return w; for (int x = 0; x < 3; x++) Lever(x); for (int i = 0; i < 18; i++) { Sails(); yield return 1; } yield break;
                }
                case "bridge":
                {
                    var bridge = Span(72, 8, Boards, NoTail, up: 78); Chain(bridge, 0); Chain(bridge, 3); Run(3); var p = bridge.Pivot; foreach (var w in Ready(name, 5, (t, _) => (p.AddCopy(13.5 - t * .15, 1.7, 9.5 - t * .3), p.AddCopy(3.2, 3.6 * (1 - Ease((t - .4) / 1.6)) + .6, 0)), 70)) yield return w; yield return .5; foreach (var q in bridge.Winches) ((WinchEntity)ba.GetBlockEntity(q.At)).Brake(false); foreach (var r in bridge.Ropes.ToArray()) atlas.SetRopeLength(r.Id, r.Length + 9, r.Full); bridge.Deck.Wake(); yield return 7; yield break;
                }
                case "mouth":
                {
                    // The ring on the burner, with the cloth folded, filling and full.
                    var g = Open(12); ba.SetBlock(Like("horizonshulls:burner"), g); ba.SetBlock(Like("horizonshulls:mouth"), g.UpCopy()); var m = (MouthEntity)ba.GetBlockEntity(g.UpCopy()); m.Sew("red", 420); m.GetType().GetMethod("Changed", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(m, null); ba.SetBlock(Like("horizonshulls:burner"), g.AddCopy(3, 0, -1)); ba.SetBlock(Like("horizonshulls:mouth"), g.AddCopy(3, 1, -1)); ba.SetBlock(Like("horizonshulls:mouth"), g.AddCopy(4, 0, 1)); yield return 3; Vec3d P(double x, double y, double z) => new(g.X + .5 + x, g.Y + y, g.Z + .5 + z);
                    foreach (var w in Ready(name, 36, (t, now) => t < 6 ? (P(4.2 - t * .1, 1.9, 2.7), P(2.6, .8, -.4)) : (P(2.2 - (t - 6) * .03, 1.75, 2.3), P(0, 1.15, 0)), 60)) yield return w;
                    yield return 7; Log($"film: the mouth holds {m.Cloth}, {m.State}; fills {m.Fill(null)}"); for (int i = 0; i < 230 && m.State != MouthState.Full; i++) yield return .1; Log($"film: {m.State}"); yield return 12; yield break;
                }
                case "tree": case "redwood":
                {
                    // A tree in the open is cut through, comes down, and is cut in two where it lies.
                    bool big = name == "redwood"; var g = Open(big ? 26 : 16); glade = g; sapi.World.TreeGenerators[new AssetLocation("game", big ? "redwoodpine" : "englishoak")].GrowTree(ba, g.DownCopy(), new TreeGenParams { size = 1, skipForestFloor = true }, new NormalRandom(big ? 3 : 20));
                    var cut = Wood().Where(p => p.Y < g.Y + 2 && HeavyWorld.Tree.Grown(ba.GetBlock(p)) && p.HorDistanceSqTo(g.X, g.Z) < 9).OrderBy(p => p.Y).ThenBy(p => p.HorDistanceSqTo(g.X, g.Z)).First(); double far = big ? 34 : 17, high = big ? 12 : 4.5; Vec3d P(double x, double y, double z) => new(g.X + .5 + x, g.Y + y, g.Z + .5 + z); yield return 3;
                    foreach (var w in Ready(name, 26, (t, now) => t < 13 ? (P(4 - t * .1, high * .5, far), P(3 + Ease((t - 3) / 4) * far * .3, high * (1 - .6 * Ease((t - 3) / 4)), 0)) : t < 20 ? (P(1.5 + (t - 13) * .7, 2.6, 5.5), P(4 + (t - 13) * .7, .6, 0)) : (P(far * .8, 3.5, 7 - (t - 20) * .4), P(3, .8, 0)), 62)) yield return w;
                    yield return 2.5; Strike(cut, cut.ToVec3d().Add(-1.5, 0, .5)); Log($"film: cut, {Trees.Count} on its way with {Trees.Sum(t => t.BlockCount)} blocks"); yield return 11.5;
                    var b = Trees.OrderByDescending(t => t.BlockCount).First(); var wood = WoodOf(b).OrderBy(c => c.Y).ToList(); var mid = wood[Math.Min(3, wood.Count / 3)]; Log($"film: lies at {Tilt(b):0} degrees, still {b.IsSleeping}"); Strike(atlas.LivePos(b.Id, mid.X, mid.Y, mid.Z), b.Position.AddCopy(0, 1, 2)); yield return 12; Log($"film: {Trees.Count} parts lie there"); Clear(); yield break;
                }
                case "building":
                {
                    // A timber-and-thatch roof on posts with a chest inside: knock out the last post and watch it creak, tip and crash down.
                    var g = Open(16); bool prevBld = sapi.World.Config.GetBool("heavyWorldBuildings"); sapi.World.Config.SetBool("heavyWorldBuildings", true);
                    int post = Like("game:log-placed-oak-ud"), plank = Like("game:planks-oak-ud"), roofN = Like("game:slantedroofing-thatch-north-free"), roofS = Like("game:slantedroofing-thatch-south-free"), chest = Like("game:chest-east");
                    for (int x = -4; x <= 4; x++) for (int z = -4; z <= 4; z++) for (int y = 0; y <= 8; y++) ba.SetBlock(0, g.AddCopy(x, y, z));
                    for (int y = 0; y < 3; y++) { ba.SetBlock(post, g.AddCopy(-2, y, -2)); ba.SetBlock(post, g.AddCopy(2, y, -2)); ba.SetBlock(post, g.AddCopy(-2, y, 2)); ba.SetBlock(post, g.AddCopy(2, y, 2)); }
                    for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) ba.SetBlock(plank, g.AddCopy(x, 3, z));
                    for (int x = -2; x <= 2; x++) { ba.SetBlock(roofS, g.AddCopy(x, 4, -2)); ba.SetBlock(roofN, g.AddCopy(x, 4, 2)); ba.SetBlock(plank, g.AddCopy(x, 4, 0)); }
                    ba.SetBlock(chest, g.AddCopy(0, 4, -1));
                    Vec3d P(double x, double y, double z) => new(g.X + .5 + x, g.Y + y, g.Z + .5 + z); yield return 2;
                    foreach (var w in Ready(name, 10, (t, _) => (P(9 - t * .2, 4.2, 10 - t * .15), P(0, 2.2 - Ease((t - 2) / 3) * 1.1, 0)), 60)) yield return w;
                    yield return 1.5;
                    ba.BreakBlock(g.AddCopy(-2, 0, -2), null); ba.BreakBlock(g.AddCopy(2, 0, -2), null); ba.BreakBlock(g.AddCopy(-2, 0, 2), null);
                    yield return .6;
                    ba.BreakBlock(g.AddCopy(2, 0, 2), null);
                    yield return 8; Log($"film: building fell into {FallenBuildings.Count} pieces ({FallenBuildings.Sum(b => b.BlockCount)} blocks)"); Clear(); sapi.World.Config.SetBool("heavyWorldBuildings", prevBld); yield break;
                }
                case "hull":
                {
                    // Three raised L-notched hulls side by side in the open (Curved, Straight V-hull, Flat barge) so the underside sweep is visible from low and high angles.
                    var g = Open(22);
                    string[] codes = { "horizonshulls:planking-oak", "horizonshulls:planking-vee-oak", "horizonshulls:planking-flat-oak" };
                    int[] zOff = { -11, 0, 11 };
                    for (int hIdx = 0; hIdx < 3; hIdx++)
                    {
                        int id = Like(codes[hIdx]);
                        for (int x = -7; x <= 7; x++) for (int z = -3; z <= 3; z++)
                        {
                            if (x >= 3 && z >= 2) continue; // L-notch matching reference screenshot
                            for (int y = 3; y <= 5; y++) ba.SetBlock(id, g.AddCopy(x, y, zOff[hIdx] + z));
                        }
                    }
                    Vec3d P(double x, double y, double z) => new(g.X + .5 + x, g.Y + y, g.Z + .5 + z); yield return 2;
                    foreach (var w in Ready(name, 14, (t, _) => t < 7 ? (P(-14 + t * 4, 2.2, 18 - t * 4.5), P(0, 4.0, 0)) : (P(14 - (t - 7) * 2, 8.5, -14 + (t - 7) * 4), P(0, 4.2, 0)), 60)) yield return w;
                    yield return 14;
                    for (int hIdx = 0; hIdx < 3; hIdx++) for (int x = -7; x <= 7; x++) for (int z = -3; z <= 3; z++) for (int y = 3; y <= 5; y++) ba.SetBlock(0, g.AddCopy(x, y, zOff[hIdx] + z));
                    yield break;
                }
                case "hooks":
                {
                    // Where lines, a ladder and a chain are tied: along the rail, close by, from inside and from outside.
                    var s = Aloft(0, 34, 0, 0); s.Man.Hold(Holds.Place); var b = s.Body; var hp = Cell(s, "helm"); 
                    var rail = new BlockPos(hp.X - 2, hp.Y, hp.Z + 2, 0); var knot = new Vec3d(rail.X + .5, rail.Y + 1.08, rail.Z + .8); void Down(string item, Vec3d at, float facing, double len) { var spec = ((RopeWerks.ItemCoil)sapi.World.GetItem(new AssetLocation(item))).Spec; var e = RopeEnd.ToBody(b.Id, at, rail); e.Facing = facing; atlas.AddRope(spec, e, RopeEnd.Loose(), len, len, new[] { at, at.AddCopy(0, .05, .5), at.AddCopy(0, -len, .5) }.Select(q => b.LocalToWorld(q)).ToArray()); }
                    Down("ropewerks:ladder-flax", knot, 0, 8); rail = new BlockPos(hp.X, hp.Y, hp.Z + 2, 0); Down("ropewerks:coil-iron", new Vec3d(rail.X + .5, rail.Y + .5, rail.Z + 1.08), 0, 7); rail = new BlockPos(hp.X + 1, hp.Y, hp.Z + 2, 0); Down("ropewerks:coil-flax", new Vec3d(rail.X + .5, rail.Y + .55, rail.Z + 1.08), 0, 7); Run(8);
                    foreach (var w in Ready(name, 24, (t, now) => { var q = now(b); Vec3d P(double x, double y, double z) => new(hp.X + x, hp.Y + y, hp.Z + z); double k = t % 6; (Vec3d eye, Vec3d at) = t < 6 ? (P(.2 + k * .3, 1.7, 1.9), P(.9 + k * .3, 1.08, 2.8)) : t < 12 ? (P(-.4 + k * .1, 1.5, 4), P(.5 + k * .1, 1.05, 2.8)) : t < 18 ? (P(2.2 + k * .1, 2.1, .6), P(5.4, 1, 1.8)) : (P(.4 + k * .12, .75, 4), P(1, .35, 3)); return (q.LocalToWorld(eye), q.LocalToWorld(at)); }, 55)) yield return w;
                    yield return 25; yield break;
                }
                case "deck":
                {
                    var s = Aloft(0, 34, 0, .8); var b = s.Body; var hp = Cell(s, "helm"); foreach (var (x, z) in new[] { (-2.0, 1.0), (1.4, -1.2), (2.6, .9) }) Come(b, "villager", new Vec3d(hp.X + .5 + x, hp.Y + .05, hp.Z + .5 + z)); yield return 1; var men = crew.TakeLast(3).ToList(); int k = 0; Log($"film: {men.Count} people aboard");
                    foreach (var w in Ready(name, 9, (t, now) => { var q = now(b); return (q.LocalToWorld(new Vec3d(hp.X - 2.6 + t * .16, hp.Y + 1.75, hp.Z + 1.55 - t * .05)), q.LocalToWorld(new Vec3d(hp.X + 5, hp.Y + 1.1, hp.Z - 1.2 + t * .2))); }, 74)) yield return w;
                    foreach (var q in Send(b, men[0], new Vec3d(hp.X + 2.5, hp.Y, hp.Z + .5), 12, () => k++)) yield return q; yield return 4; foreach (var e in men) e.Die(EnumDespawnReason.Removed); yield break;
                }
                case "helm":
                {
                    // the player at the wheel
                    var s = Aloft(0, 34, 0, .75); s.Climb = 0; var b = s.Body; var hp = Cell(s, "helm"); var me = (Vintagestory.API.Server.IServerPlayer)sapi.World.AllOnlinePlayers[0]; var to = b.LocalToWorld(new Vec3d(hp.X - .6, hp.Y + .1, hp.Z + .5)); me.Entity.TeleportToDouble(to.X, to.Y, to.Z); for (int i = 0; i < 6; i++) { yield return 1.2; to = b.LocalToWorld(new Vec3d(hp.X - .6, hp.Y + .1, hp.Z + .5)); if (me.Entity.Pos.DistanceTo(to) < 2) break; me.Entity.TeleportToDouble(to.X, to.Y, to.Z); } Log($"film: player {me.Entity.Pos.DistanceTo(to):0.0} from the wheel"); if (s.Helmsman == null) yard.Use(me, s, hp, false); s.SetSteam(.8);
                    set = name; takes = 9; flight = null; double t = 0; while (!action && t < 60) { yield return .02; t += .02; } yield return 1.5; s.SetRudder(.5); yield return 9; yield break;
                }
                case "dusk": case "away":
                {
                    var s = Aloft(0, 32, 0, 1); bool away = name == "away"; foreach (var w in Ready(name, away ? 12 : 10, (t, now) => { var b = now(s.Body).Position; return away ? (new Vec3d(b.X - 38 - t * 2.4, b.Y - 7 + t * .8, b.Z + 13), b.AddCopy(4, 2, 0)) : (Round(b, 4 + t * 2.4, 74, -9), b.AddCopy(0, -1, 0)); }, away ? 60 : 38)) yield return w; yield return 13; yield break;
                }
                case "overview":
                {
                    var s = Aloft(0, 32, 0, .3); var b = s.Body; var hp = Cell(s, "helm"); var me = (Vintagestory.API.Server.IServerPlayer)sapi.World.AllOnlinePlayers[0]; for (int i = 0; i < 6; i++) { var to = b.LocalToWorld(new Vec3d(hp.X - .6, hp.Y + .1, hp.Z + .5)); if (i > 0 && me.Entity.Pos.DistanceTo(to) < 2) break; me.Entity.TeleportToDouble(to.X, to.Y, to.Z); yield return 1.2; } yard.Use(me, s, hp, true); set = name; takes = 9; double t = 0; while (!action && t < 60) { yield return .02; t += .02; } yield return 11; yield break;
                }
                default: Log($"FAIL no scene {name}"); set = name; yield break;
            }
        }
        BlockPos Cell(Ship s, string part) => s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:" + part));
    }

    public sealed partial class Hands
    {
        /// <summary>Flies the camera: every frame, before anything is drawn.</summary>
        sealed class Crane : IRenderer
        {
            public Hands Me; public double T; public bool Runs; public double RenderOrder => 0; public int RenderRange => 1; public void Dispose() { }
            public void OnRenderFrame(float dt, EnumRenderStage stage)
            {
                if (Runs) T += dt; if (Robot.flight == null) return; var (eye, at) = Robot.flight(T, b => Me.mine.GetBody(b.Id) ?? b); var p = Me.capi.World.Player.Entity; double dx = at.X - eye.X, dy = at.Y - eye.Y, dz = at.Z - eye.Z;
                float yaw = (float)Math.Atan2(dx, dz), pitch = (float)(Math.PI - Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz))); p.Pos.SetPos(eye.X, eye.Y - p.LocalEyePos.Y, eye.Z); p.Pos.Motion.Set(0, 0, 0); p.CameraPos.Set(eye.X, eye.Y - p.LocalEyePos.Y, eye.Z); p.Pos.Yaw = yaw; p.Pos.Pitch = pitch; Me.capi.Input.MouseYaw = yaw; Me.capi.Input.MousePitch = pitch;
            }
        }

        /// <summary>Hands every finished picture to ffmpeg, sixty a second, by the clock.</summary>
        sealed class Tape : IRenderer
        {
            readonly int[] boxes = new int[4]; readonly BlockingCollection<(byte[] Data, int Times)> todo = new(40); readonly ConcurrentBag<byte[]> free = new(); Process ff; Thread hand; int w, h, n, shown; Stopwatch clock; bool on; readonly List<double> gaps = new(); double last; (int Slot, int Times)[] sent = new (int, int)[4];
            public double RenderOrder => 2; public int RenderRange => 1; public void Dispose() { } public const int Rate = 30; public string Told => gaps.Count == 0 ? "nothing" : FormattableString.Invariant($"{n} pictures of {w} by {h}, {gaps.Average():0.0} ms apart, {gaps.OrderBy(q => q).ElementAt(gaps.Count * 95 / 100):0.0} for the slowest twentieth, {shown} written");
            public void Start(string file, int wide, int high)
            {
                (w, h, n, shown, last) = (wide & ~1, high & ~1, 0, 0, 0); gaps.Clear(); foreach (int i in boxes) if (i != 0) GL.DeleteBuffer(i); GL.GenBuffers(4, boxes); foreach (int b in boxes) { GL.BindBuffer(BufferTarget.PixelPackBuffer, b); GL.BufferData(BufferTarget.PixelPackBuffer, w * h * 4, IntPtr.Zero, BufferUsageHint.StreamRead); } GL.BindBuffer(BufferTarget.PixelPackBuffer, 0);
                ff = Process.Start(new ProcessStartInfo("ffmpeg", $"-y -loglevel error -f rawvideo -pix_fmt bgra -s {w}x{h} -r {Rate} -i - -vf vflip -c:v h264_nvenc -preset p5 -rc constqp -qp 15 -pix_fmt yuv420p \"{file}\"") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
                hand = new Thread(() => { foreach (var (d, times) in todo.GetConsumingEnumerable()) { if (d == null) break; for (int i = 0; i < times; i++) ff.StandardInput.BaseStream.Write(d, 0, w * h * 4); free.Add(d); } ff.StandardInput.Close(); }) { IsBackground = true }; hand.Start(); clock = Stopwatch.StartNew(); on = true;
            }
            public void OnRenderFrame(float dt, EnumRenderStage stage)
            {
                if (!on) return; double now = clock.Elapsed.TotalSeconds; if (n > 0) gaps.Add((now - last) * 1000); last = now; int due = (int)(now * Rate) + 1 - shown; if (due <= 0) return; shown += due;
                int slot = n % 4; GL.PixelStore(PixelStoreParameter.PackAlignment, 4); GL.BindBuffer(BufferTarget.PixelPackBuffer, boxes[slot]); if (n >= 4) Take(slot); GL.ReadPixels(0, 0, w, h, PixelFormat.Bgra, PixelType.UnsignedByte, IntPtr.Zero); sent[slot] = (slot, due); n++; GL.BindBuffer(BufferTarget.PixelPackBuffer, 0);
            }
            void Take(int slot)
            {
                if (!free.TryTake(out var d) || d.Length < w * h * 4) d = new byte[w * h * 4]; var p = GL.MapBuffer(BufferTarget.PixelPackBuffer, BufferAccess.ReadOnly); System.Runtime.InteropServices.Marshal.Copy(p, d, 0, w * h * 4); GL.UnmapBuffer(BufferTarget.PixelPackBuffer); todo.Add((d, sent[slot].Times));
            }
            public void Stop() { on = false; for (int k = Math.Max(0, n - 4); k < n; k++) { GL.BindBuffer(BufferTarget.PixelPackBuffer, boxes[k % 4]); Take(k % 4); } GL.BindBuffer(BufferTarget.PixelPackBuffer, 0); todo.Add((null, 0)); }
            public bool Done => ff == null || ff.HasExited;
        }

        /// <summary>The player who carries the camera is not in the picture. Shadows and everybody else stay.</summary>
        /// <summary>Chat, tips and messages are not drawn while the camera runs: they come back by themselves as soon as they are closed.</summary>
        static bool rolling; static bool NotWhileRolling() => !rolling; static bool PlainOnes(GuiDialog __instance) => !rolling || __instance.GetType().Name is not ("HudDialogChat" or "HudIngameDiscovery" or "HudIngameError" or "GuiDialogFirstLaunchInfo" or "ClientSystemIntroMenu");
        static bool NotMe(Vintagestory.API.Common.Entities.Entity ___entity) => ___entity != me?.Me;
        IEnumerable<double> Film()
        {
            foreach (string part in new[] { "DoRender3DOpaque", "DoRender3DOpaqueBatched" }) harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Vintagestory.GameContent.EntityPlayerShapeRenderer), part), prefix: new HarmonyLib.HarmonyMethod(typeof(Hands), nameof(NotMe)));
            foreach (var hud in game.GetType().Assembly.GetTypes().Where(q => q.Name is "HudDialogChat" or "HudIngameDiscovery" or "HudIngameError" or "GuiDialogFirstLaunchInfo" or "ClientSystemIntroMenu")) foreach (string part in new[] { "OnRenderGUI", "OnFinalizeFrame" }) if (HarmonyLib.AccessTools.DeclaredMethod(hud, part) is { } draw && part == "OnRenderGUI") { harmony.Patch(draw, prefix: new HarmonyLib.HarmonyMethod(typeof(Hands), nameof(NotWhileRolling))); Log($"film: {hud.Name} is not drawn"); } else if (part == "OnRenderGUI") Log($"film: {hud.Name} has no picture of its own");
            harmony.Patch(HarmonyLib.AccessTools.Method(typeof(GuiDialog), "OnRenderGUI"), prefix: new HarmonyLib.HarmonyMethod(typeof(Hands), nameof(PlainOnes)));
            string dir = Environment.GetEnvironmentVariable("FILM_TO"); Directory.CreateDirectory(dir); var crane = new Crane { Me = this }; var tape = new Tape(); capi.Event.RegisterRenderer(crane, EnumRenderStage.Before, "film-crane"); capi.Event.RegisterRenderer(tape, EnumRenderStage.Done, "film-tape"); var text = game.GetType().GetField("ShouldRender2DOverlays");
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help") || gn.Contains("Discovery"))) g.TryClose(); capi.Settings.Bool["noHandbookPause"] = true; capi.Settings.Bool["showSurvivalHelpDialog"] = capi.Settings.Bool["showCreativeHelpDialog"] = false;
            // the game at its best, within what the computer draws sixty times a second
            foreach (var (k, v) in new[] { ("viewDistance", int.TryParse(Environment.GetEnvironmentVariable("FILM_FAR"), out int far) ? far : 384), ("shadowMapQuality", 2), ("ssaoQuality", 1), ("godRays", 1), ("vsyncMode", 0), ("maxFps", 241), ("maxDynamicLights", 20), ("cloudRenderMode", 1) }) capi.Settings.Int[k] = v; foreach (string k in new[] { "bloom", "fxaa", "wavingStuff", "liquidFoamAndShinyEffect", "smoothShadows", "dynamicColorGrading" }) capi.Settings.Bool[k] = true; capi.Settings.Bool["viewBobbing"] = false; capi.Settings.Float["ssaa"] = 1; capi.Shader.ReloadShaders(); var screen = game.GetType().GetField("Platform", (BindingFlags)62)?.GetValue(game); screen?.GetType().GetMethod("RebuildFrameBuffers")?.Invoke(screen, null); Log($"film: best picture, screen {screen != null}");
            capi.SendChatMessage("/robot film"); yield return 1;
            foreach (string order in Environment.GetEnvironmentVariable("FILM").Split(' '))
            {
                // name@hour#weather
                string name = order.Split('@', '#')[0], hour = order.Contains('@') ? order.Split('@')[1].Split('#')[0] : null, sky = order.Contains('#') ? order.Split('#')[1] : null; if (hour != null) capi.SendChatMessage("/time set " + hour); if (sky != null) capi.SendChatMessage("/weather seti " + sky);
                crane.Runs = false; crane.T = 0;
                if (name.StartsWith("course-")) { int down = name.Contains('+') ? int.Parse(name.Split('+')[1]) : 0; name = name.Split('+')[0]; float was = capi.Settings.Float["guiScale"]; capi.Settings.Float["guiScale"] = 1.625f; yield return 1; capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://horizonshulls-" + name)); yield return 1.5; if (capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")) is GuiDialog book) for (int i = 0; i < down; i++) { book.OnMouseWheel(new MouseWheelEventArgs { delta = -1, deltaPrecise = -1 }); yield return .05; } yield return 1; text.SetValue(game, true); tape.Start(Path.Combine(dir, name + ".mp4"), capi.Render.FrameWidth, capi.Render.FrameHeight); yield return 6; tape.Stop(); (capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")) as GuiDialog)?.TryClose(); Log($"FILMED {name}: {tape.Told}"); while (!tape.Done) yield return .1; continue; }
                if (name is "helm" or "overview") { crane.Runs = false; Me.Controls.IsFlying = false; capi.World.Player.WorldData.FreeMove = capi.World.Player.WorldData.NoClip = false; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("Chat") || g.GetType().Name.Contains("Discovery")) g.TryClose(); } Robot.set = null; Robot.want = name; double t = 0; while (Robot.set != name && t < 200) { yield return .1; t += .1; } if (Robot.set != name) { Log($"FAIL {name} was never ready"); continue; }
                if (name.StartsWith("l-") && Robot.flight == null)
                {
                    // Through the player's eyes, with what they have on screen.
                    crane.Runs = false; Me.Controls.IsFlying = false; capi.World.Player.WorldData.FreeMove = capi.World.Player.WorldData.NoClip = false; capi.Settings.Float["guiScale"] = name == "l-six" ? 1.75f : 1.375f; text.SetValue(game, true); yield return 4; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var nn && (nn.Contains("Chat") || nn.Contains("Discovery") || nn.Contains("Error") || nn.Contains("Map") || nn.Contains("Tutorial") || nn.Contains("Tip") || nn.Contains("Intro") || nn.Contains("Help") || nn.Contains("EntityInfo") && name != "l-ring")) g.TryClose(); else Log($"film: on screen {nn}");
                    aside = name is "l-six"; rolling = true; Robot.action = true; tape.Start(Path.Combine(dir, name + ".mp4"), capi.Render.FrameWidth, capi.Render.FrameHeight); lessonAt = Now; var act = Lesson(name).GetEnumerator(); while (true) { double w; try { if (!act.MoveNext()) break; w = act.Current; } catch (Exception e) { Log($"FAIL {name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()}"); break; } yield return w; }
                    foreach (var k in new[] { "walkforward", "walkbackward", "walkleft", "walkright", "jump", "sneak" }) Key(k, false); tape.Stop(); aside = rolling = false; Robot.acted = true; Log($"FILMED {name}: {tape.Told}"); while (!tape.Done) yield return .1; capi.Settings.Float["guiScale"] = 1; yield return .3; continue;
                }
                bool free = Robot.flight != null; if (free) { Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; capi.World.Player.WorldData.NoClip = true; var st = Robot.stand; capi.SendChatMessage(FormattableString.Invariant($"/tp ={st.X:0.0} {st.Y:0.0} ={st.Z:0.0}")); }
                float usual = capi.Settings.Int["fieldOfView"]; if (free) capi.Settings.Int["fieldOfView"] = (int)Robot.lens; text.SetValue(game, name is "helm" or "overview"); yield return free ? 9 : 3;             // the landscape has to be there
                if (name == "helm" && Body() is { } ship) { var hp = Part(ship, "helm"); Look(World(ship, hp, 14, 1.4, 0)); } double turned = 0;
                if (!free) { capi.Settings.Float["guiScale"] = name == "helm" ? 1.75f : 1.625f; yield return 1.5; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("Chat") || g.GetType().Name.Contains("Discovery") || g.GetType().Name.Contains("Error")) g.TryClose(); if (name == "helm" && Body() is { } on) { var wheelAt = Part(on, "helm"); Look(World(on, wheelAt, 14, 1.6, 0)); } }
                Robot.action = true; crane.Runs = true; tape.Start(Path.Combine(dir, name + ".mp4"), capi.Render.FrameWidth, capi.Render.FrameHeight);
                for (double at = 0; at < Robot.takes; at += .015) { if (name == "overview" && Over.Window is { } win && win.IsOpened()) { win.View.Look(35 + (turned += .32), 18 + 10 * Math.Sin(at * .6)); } yield return .015; }
                tape.Stop(); crane.Runs = false; Log($"FILMED {name}: {tape.Told}"); while (!tape.Done) yield return .1; Robot.flight = null; if (name == "overview") Over.Window?.TryClose(); capi.Settings.Int["fieldOfView"] = (int)usual; capi.Settings.Float["guiScale"] = 1; text.SetValue(game, true); yield return .3;
            }
            capi.Event.UnregisterRenderer(crane, EnumRenderStage.Before); capi.Event.UnregisterRenderer(tape, EnumRenderStage.Done);
        }
    }
}
