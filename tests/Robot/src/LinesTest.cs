using System.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>vs-horizons-hulls#49: a ship is drawn into her berth by lines, so a wall stops her, and on her way she climbs over land that is higher than her keel.</summary>
    public sealed partial class Robot
    {
        /// <summary>Holds the altitude she was just moved to, once the air around her is what it is there. Otherwise she lets hot air out to get back to the old one, or has too little for warmer air.</summary>
        void Here(Ship s) { s.Body.IsAnchored = true; Run(30); Stoke(s, 1); s.Body.IsAnchored = false; typeof(Ship).GetProperty("HoldHeight", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(s, s.Body.Position.Y - s.Keel); s.Body.LinearVelocity = new Vec3d(); }

        /// <summary>Voyages over 190 blocks to a berth, from behind its quay, with the wind from every side.</summary>
        IEnumerable<double> VoyagesInWind()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; sapi.WorldManager.LoadChunkColumnPriority((h.O.X - 80) >> 5, (h.O.Z - 100) >> 5, (h.O.X + 220) >> 5, (h.O.Z + 100) >> 5, new Vintagestory.API.Server.ChunkLoadOptions { KeepLoaded = true }); yield return 4;
            var at = new BlockPos(h.O.X + 160, h.Surface + 22, h.O.Z - 2, 0); for (int x = -2; x <= 2; x++) for (int z = -2; z <= 0; z++) ba.SetBlock(h.Id("game:rock-granite"), at.AddCopy(x, -1, z)); ba.SetBlock(h.Id("horizonshulls:berth-south"), at); yield return .2;
            var s = Flyer(-40, h.Surface, 0); yield return .3; Up(s, 18); var pose = s.Trip.PoseForBerth(at, BlockFacing.SOUTH);
            foreach (var (wx, wz) in new[] { (.5, 2.0), (0, -3), (3, 0), (-3, 0), (2.5, 2.5), (0, 5), (0, 0) })
            {
                Blow(_ => new Vec3d()); s.Trip.Undock(0); s.Body.SetPose(pose.CenterWorld.AddCopy(-190, 0, -20), s.Trip.UprightQuat(pose.HeadingRad)); Here(s); Run(2); Blow(_ => new Vec3d(wx, 0, wz));
                var go = yard.GoToBerth(s.Body.Id, at); int sec = 0; while (sec < 450 && (s.Trip.Running || s.Trip.ActiveBerth && !s.Trip.Clamped)) { Run(1); sec++; if (sec % 20 == 0) yield return .02; }
                Check(FormattableString.Invariant($"voyage to a berth with a wind of {wx} {wz}"), s.Trip.Clamped, $"{string.Join("/", go)}, {s.Trip.State} {s.Trip.LastError} after {sec} s, {s.Body.LocalToWorld(new Vec3d()).DistanceTo(pose.OriginWorld):0.00} off");
                Blow(_ => new Vec3d()); s.Trip.Undock(0); s.Body.SetPose(pose.CenterWorld.AddCopy(-150, 0, 40), s.Trip.UprightQuat(pose.HeadingRad)); Here(s); Run(2); Blow(_ => new Vec3d(wx, 0, wz)); var open = pose.CenterWorld.AddCopy(0, 0, 40);
                go = yard.GoThere(s.Body.Id, open, 0); sec = 0; while (sec < 450 && s.Trip.Running) { Run(1); sec++; if (sec % 20 == 0) yield return .02; } double miss = Math.Sqrt(Math.Pow(s.Body.Position.X - open.X, 2) + Math.Pow(s.Body.Position.Z - open.Z, 2));
                Check(FormattableString.Invariant($"voyage to an open place with a wind of {wx} {wz}"), s.Trip.State == VoyageState.Arrived && miss < 12.5, $"{string.Join("/", go)}, {s.Trip.State} {s.Trip.LastError} after {sec} s, {miss:0.0} off");
            }
        }

        IEnumerable<double> LinesAndLand()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); var ba = sapi.World.BlockAccessor; int rock = h.Id("game:rock-granite"); var berthAt = new BlockPos(h.O.X - 40, h.Surface + 16, h.O.Z - 14, 0); var built = new List<BlockPos>();
            void Build(int x, int y, int z, int id = -1) { var p = new BlockPos(x, y, z, 0); ba.SetBlock(id < 0 ? rock : id, p); built.Add(p); }
            for (int x = -2; x <= 2; x++) for (int z = -2; z <= 0; z++) Build(berthAt.X + x, berthAt.Y - 1, berthAt.Z + z); Build(berthAt.X, berthAt.Y, berthAt.Z, h.Id("horizonshulls:berth-south")); yield return .2;
            var s = Flyer(-40, h.Surface, 0); yield return .3; Up(s, 18); var pose = s.Trip.PoseForBerth(berthAt, BlockFacing.SOUTH); double wide = s.Body.BoundingRadius;

            // a wall between the ship and the quay
            s.Body.SetPose(pose.CenterWorld.AddCopy(0, 0, 9), s.Trip.UprightQuat(pose.HeadingRad)); int wall = berthAt.Z + 4; for (int x = -12; x <= 12; x++) for (int y = -6; y <= 6; y++) Build(berthAt.X + x, berthAt.Y + y, wall);
            // the hull of the flyer is wider than the gap, so she cannot lie between the wall and the quay
            yield return .2; bool took = s.Trip.EngageBerth(berthAt, pose.OriginWorld, pose.HeadingRad, true); double nearest = 99, most = 0; Vec3d last = s.Body.Position.Clone();
            Run(25, () => { nearest = Math.Min(nearest, s.Body.LocalToWorld(new Vec3d()).DistanceTo(pose.OriginWorld)); most = Math.Max(most, s.Body.Position.DistanceTo(last)); last = s.Body.Position.Clone(); }); yield return .1;
            Check("a wall in front of the berth stops a ship that is drawn in", took && nearest > 3 && !s.Trip.Clamped && !s.Berthed && s.Trip.LastError == "berth-blocked", $"came to within {nearest:0.0} blocks, clamped {s.Trip.Clamped}, {s.Trip.LastError ?? "no reason given"}");

            // without the wall
            foreach (var p in built) if (p.Z == wall) ba.SetBlock(0, p); yield return .2; s.Body.SetPose(pose.CenterWorld.AddCopy(2, .6, 8), s.Trip.UprightQuat(pose.HeadingRad + .4)); took = s.Trip.EngageBerth(berthAt, pose.OriginWorld, pose.HeadingRad, true); double t = 0; last = s.Body.Position.Clone(); most = 0;
            while (t < 40 && !s.Trip.Clamped) { Run(.5, () => { most = Math.Max(most, s.Body.Position.DistanceTo(last)); last = s.Body.Position.Clone(); }); t += .5; } double off = s.Body.LocalToWorld(new Vec3d()).DistanceTo(pose.OriginWorld);
            Check("with nothing in the way she lies in her place, as exactly as before", took && s.Trip.Clamped && off < .01 && most < .2, $"{off:0.000} blocks off after {t:0.0} s, never more than {most:0.00} in one step"); yield return .1;
            s.Trip.Undock(60); Blow(_ => new Vec3d(8, 0, 4)); s.Body.SetPose(pose.CenterWorld.AddCopy(-1, 0, 7), s.Trip.UprightQuat(pose.HeadingRad)); s.Trip.EngageBerth(berthAt, pose.OriginWorld, pose.HeadingRad, true); t = 0; while (t < 60 && !s.Trip.Clamped && s.Berthed) { Run(.5); t += .5; }
            Check("and in a stiff wind too", s.Trip.Clamped, $"after {t:0.0} s, {s.Trip.LastError ?? "nothing in the way"}"); Blow(_ => new Vec3d()); Clear(); foreach (var p in built) ba.SetBlock(0, p); built.Clear(); yield return .2;

            // a ridge between here and there
            s = Flyer(-20, h.Surface, 0); yield return .3; Up(s, 14); double keel = s.Body.Position.Y - s.Keel; var from = s.Body.Position.Clone(); int ridge = (int)from.X + 34, top = (int)keel + 9;
            for (int x = 0; x < 3; x++) for (int z = -26; z <= 26; z++) for (int y = top - 14; y <= top; y++) Build(ridge + x, y, (int)from.Z + z); yield return .3;
            var go = yard.GoThere(s.Body.Id, new Vec3d(from.X + 68, keel, from.Z), 0); double lowest = 99, sec = 0; bool past = false;
            while (s.Trip.Running && sec < 240) { Run(1, () => { double x = s.Body.Position.X; if (Math.Abs(x - ridge - 1.5) < 3) { lowest = Math.Min(lowest, s.Body.Position.Y - s.Keel - top - 1); past = true; } }); sec++; if (sec % 20 == 0) yield return .02; }
            double miss = Math.Sqrt(Math.Pow(s.Body.Position.X - from.X - 68, 2) + Math.Pow(s.Body.Position.Z - from.Z, 2)); Run(20); double down = s.Body.Position.Y - s.Keel - keel;
            Check("a ship on her way climbs over a ridge and comes down behind it", go[0] == "underway" && past && lowest > .5 && s.Trip.State == VoyageState.Arrived && miss < 6 && Math.Abs(down) < 4, $"{lowest:0.0} blocks between keel and ridge, {s.Trip.State} {s.Trip.LastError} after {sec:0} s, {miss:0.0} from the place, {down:0.0} above it");

            // in still air she sets out while she still drifts across the way, and a bank lies there that is higher than her keel
            foreach (var p in built) ba.SetBlock(0, p); built.Clear(); int bank = (int)from.Z + 34; top = (int)keel + 6;
            for (int x = -20; x <= 100; x++) for (int z = 0; z < 3; z++) for (int y = top - 10; y <= top; y++) Build((int)from.X + x, y, bank + z); yield return .3;
            s.Trip.CancelVoyage(); s.Man.Release(Holds.Heading | Holds.Speed | Holds.Place); s.Body.SetPose(from, s.Trip.UprightQuat(0)); Here(s); Run(2); s.Body.LinearVelocity = new Vec3d(0, s.Body.LinearVelocity.Y, 2);
            // Only what is really over the bank counts, block by block. Her middle says nothing: she is still rising when that comes near.
            var parts = s.Body.GetBlockPositions().ToList(); int floor = parts.Min(p => p.Y); parts = parts.Where(p => p.Y < floor + 5).ToList(); int tick = 0;
            double OverBank() { double least = 99; foreach (var p in parts) { var at = s.Body.LocalToWorld(new Vec3d(p.X + .5, p.Y + .5, p.Z + .5)); if (at.Z > bank - .5 && at.Z < bank + 3.5) least = Math.Min(least, at.Y - .5 - top - 1); } return least; }
            go = yard.GoThere(s.Body.Id, new Vec3d(from.X + 90, keel, from.Z), 0); lowest = 99; sec = 0; double widest = 0, highest = 0;
            while (s.Trip.Running && sec < 300) { Run(1, () => { double low = s.Body.Position.Y - s.Keel, aside = s.Body.Position.Z - from.Z; widest = Math.Max(widest, aside); highest = Math.Max(highest, low - keel); if (++tick % 5 == 0) lowest = Math.Min(lowest, OverBank()); }); sec++; if (sec % 20 == 0) yield return .02; }
            Check("drifting across her way in still air she rises above what lies there", go[0] == "underway" && s.Trip.State == VoyageState.Arrived && highest > 6 && lowest is > 0 and < 99, $"{widest:0} blocks off the way at most, {highest:0.0} up, {(lowest < 99 ? $"{lowest:0.0} blocks between hull and bank" : "never over the bank")}, {s.Trip.State} {s.Trip.LastError} after {sec:0} s");
            Clear(); foreach (var p in built) ba.SetBlock(0, p);
        }

        /// <summary>What the look ahead makes of the land, seen from her keel.</summary>
        static string Sees(Ship s)
        {
            object Of(string f) => typeof(Voyage).GetField(f, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(s.Trip); double keel = s.Body.Position.Y - s.Keel;
            string Alt(string f) => Of(f) is double d && Math.Abs(d) < 1e6 ? $"{d - keel:0.0}" : "-";
            return $"over {Alt("over")} under {Alt("under")} too high in {(Of("tooHigh") is double t && t < 1e6 ? t : 999):0} sinks {Of("sinks")}";
        }

        /// <summary>What an independent reading of the change found: a ridge at full speed, a roof, the wrong side of a pier, a place just above the ground, a helicopter and a boat at the lines, and a berth that must not grab again.</summary>
        IEnumerable<double> BerthsAndLand()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); var ba = sapi.World.BlockAccessor; int rock = h.Id("game:rock-granite"); bool there = false; var built = new List<BlockPos>();
            sapi.WorldManager.LoadChunkColumnPriority((h.O.X - 100) >> 5, (h.O.Z - 60) >> 5, (h.O.X + 400) >> 5, (h.O.Z + 60) >> 5, new Vintagestory.API.Server.ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => there = true }); for (int i = 0; i < 300 && !there; i++) yield return .1; yield return 1;
            void Build(int x, int y, int z, int id = -1) { var p = new BlockPos(x, y, z, 0); ba.SetBlock(id < 0 ? rock : id, p); built.Add(p); } void Raze() { foreach (var p in built) ba.SetBlock(0, p); built.Clear(); }
            void Quay(BlockPos at, int deep) { for (int x = -2; x <= 2; x++) for (int z = -deep; z <= 0; z++) Build(at.X + x, at.Y - 1, at.Z + z); Build(at.X, at.Y, at.Z, h.Id("horizonshulls:berth-south")); }
            var s = Flyer(-40, h.Surface, 0); yield return .3; Up(s, 18); var home = s.Body.Position.Clone(); double keel = home.Y - s.Keel, wide = s.Body.BoundingRadius; var level = s.Trip.UprightQuat(0);

            // a ridge that is much too high and has a niche at her altitude, at full speed
            int ridge = (int)home.X + 330, top = (int)keel + 60; for (int x = 0; x < 3; x++) for (int z = -30; z <= 30; z++) for (int y = top - 75; y <= top; y++) if (x == 2 || Math.Abs(z) > 5 || y < keel - 3 || y > keel + 2 * wide + 6) Build(ridge + x, y, (int)home.Z + z); yield return .5;          // with a niche that she fits in
            Here(s); Run(2); yard.GoThere(s.Body.Id, new Vec3d(home.X + 390, keel, home.Z), 0); double gap = 99, over = 99, fast = 0; int sec = 0;
            while (s.Trip.Running && sec < 600) { Run(1, () => { double x = s.Body.Position.X, low = s.Body.Position.Y - s.Keel - top - 1; fast = Math.Max(fast, s.Body.LinearVelocity.X); if (x < ridge && low < 0) gap = Math.Min(gap, ridge - x - wide); if (Math.Abs(x - ridge - 1.5) < 4) over = Math.Min(over, low); }); if (tell) Log($"R {sec} s: bow {ridge - s.Body.Position.X - wide:0.0} from the rock, keel {s.Body.Position.Y - s.Keel - top - 1:0.0} over it, {s.Body.LinearVelocity.X:0.00} ahead {s.Body.LinearVelocity.Y:0.00} up, throttle {s.Throttle:0.00}, bow {Heading(s):0}, nose {Pitch(s):0.0}, {s.Trip.State} waits {s.Trip.Waits}"); if (++sec % 20 == 0) yield return .02; }
            Check("at full speed she stops in front of a ridge that is much too high, and goes on when she is above it", gap > .5 && over > .3 && s.Trip.State == VoyageState.Arrived, $"{gap:0.0} blocks between bow and rock, {over:0.0} above it, up to {fast:0.0} blocks a second, {s.Trip.State} {s.Trip.LastError} after {sec} s"); Raze(); yield return .2;

            // a berth in a hall
            var at = new BlockPos(h.O.X - 40, h.Surface + 18, h.O.Z - 14, 0); Quay(at, 2); yield return .2; var pose = s.Trip.PoseForBerth(at, BlockFacing.SOUTH); int roof = (int)(pose.KeelY + 2 * wide + 4); for (int x = -12; x <= 12; x++) for (int z = -4; z <= 14; z++) Build(at.X + x, roof, at.Z + z); yield return .3;
            s.Trip.CancelVoyage(); s.Body.SetPose(pose.CenterWorld.AddCopy(50, 0, 6), level); Here(s); Run(2); yard.GoToBerth(s.Body.Id, at); sec = 0; double high = 0; while (sec < 300 && (s.Trip.Running || s.Berthed && !s.Trip.Clamped)) { Run(1); high = Math.Max(high, s.Body.Position.Y - pose.CenterWorld.Y); if (tell) Log($"B {sec} s: {s.Body.Position.X - pose.CenterWorld.X:0.0} {s.Body.Position.Z - pose.CenterWorld.Z:0.0} from her place, {s.Body.Position.Y - pose.CenterWorld.Y:0.0} above it, moves {s.Body.LinearVelocity.X:0.0} {s.Body.LinearVelocity.Y:0.0} {s.Body.LinearVelocity.Z:0.0}, {Sees(s)} waits {s.Trip.Waits} {s.Trip.State}"); if (++sec % 20 == 0) yield return .02; }
            Check("a berth under a roof is reached under the roof", s.Trip.Clamped && high < 5, $"{s.Trip.State} {s.Trip.LastError} after {sec} s, never more than {high:0.0} above her place"); s.Trip.Undock(0);
            s.Body.SetPose(pose.CenterWorld.AddCopy(70, 2 * wide + 12, 6), level); Here(s); Run(2); yard.GoToBerth(s.Body.Id, at); sec = 0; while (sec < 600 && (s.Trip.Running || s.Berthed && !s.Trip.Clamped)) { Run(1); if (++sec % 20 == 0) yield return .02; }
            Check("and from above the roof, by coming down in front of it", s.Trip.Clamped, $"{s.Trip.State} {s.Trip.LastError} after {sec} s"); s.Trip.Undock(0);
            yard.GoThere(s.Body.Id, pose.CenterWorld.AddCopy(60, -s.Keel, 10), 0); sec = 0; high = 0; while (sec < 300 && s.Trip.Running) { Run(1); high = Math.Max(high, s.Body.Position.Y - pose.CenterWorld.Y); if (++sec % 20 == 0) yield return .02; }
            Check("and left under the roof", s.Trip.State == VoyageState.Arrived && high < 5, $"{s.Trip.State} {s.Trip.LastError} after {sec} s, never more than {high:0.0} above her place"); foreach (var p in built) if (p.Y == roof) ba.SetBlock(0, p); yield return .2;

            // from the wrong side of the pier
            s.Trip.CancelVoyage(); s.Body.SetPose(pose.CenterWorld.AddCopy(0, 0, -9.5), level); Here(s); Run(2); yard.GoToBerth(s.Body.Id, at); sec = 0; double skim = 99; while (sec < 600 && (s.Trip.Running || s.Berthed && !s.Trip.Clamped)) { Run(1, () => { if (Math.Abs(s.Body.Position.X - at.X - .5) < s.HullHalfWidth + 2 && s.Body.Position.Z > at.Z - 3 && s.Body.Position.Z < at.Z + 1) skim = Math.Min(skim, s.Body.Position.Y - s.Keel - at.Y - 1); }); if (tell) Log($"P {sec} s: {s.Body.Position.X - at.X - .5:0.0} {s.Body.Position.Z - at.Z - .5:0.0} from the berth, keel {s.Body.Position.Y - s.Keel - at.Y - 1:0.0} over it, moves {s.Body.LinearVelocity.X:0.0} {s.Body.LinearVelocity.Y:0.0} {s.Body.LinearVelocity.Z:0.0}, bow {Heading(s):0}, {Sees(s)} {s.Trip.State}{(skim < 98 ? $" skim {skim:0.0}" : "")}"); if (++sec % 20 == 0) yield return .02; }
            Check("from the wrong side of a pier she goes round it, or over it with room", s.Trip.Clamped && skim > .3, $"{s.Trip.State} {s.Trip.LastError} after {sec} s, {(skim > 98 ? "never over it" : $"{skim:0.0} above the berth")}"); s.Trip.Undock(0);

            // a berth that had to let go leaves her alone, until somebody sends her there again
            s.Trip.CancelVoyage(); s.SetSteam(0); s.Body.SetPose(pose.CenterWorld.AddCopy(0, 0, 9), level); Here(s); for (int x = -12; x <= 12; x++) for (int y = -6; y <= 6; y++) Build(at.X + x, at.Y + y, at.Z + 4); yield return .2; Run(.1); yard.WatchBerth(at, BlockFacing.SOUTH); bool took = s.Berthed; Run(20); took |= s.Trip.LastError == "berth-blocked"; string why = FormattableString.Invariant($"{Math.Abs(s.Body.Position.Z - pose.CenterWorld.Z):0.0} off, {s.Body.LinearVelocity.Length():0.0} fast, steam {s.Throttle:0.00}"); Run(20); bool free = !s.Berthed; int again = 0;
            for (int i = 0; i < 60; i++) { Run(1); yard.WatchBerth(at, BlockFacing.SOUTH); if (s.Berthed) again++; } yield return .1; double away = Math.Sqrt(Math.Pow(s.Body.Position.X - pose.CenterWorld.X, 2) + Math.Pow(s.Body.Position.Z - pose.CenterWorld.Z, 2)); foreach (var p in built) if (p.Z == at.Z + 4) ba.SetBlock(0, p); yield return .2;
            yard.UseBerth(null, at, BlockFacing.SOUTH); Run(20); Check("a berth that had to let her go does not grab her over and over", took && free && again == 0 && s.Trip.Clamped, $"taken {took} ({why}), let go {free}, grabbed again {again} times in a minute while {away:0.0} off, fast after a click {s.Trip.Clamped} {s.Trip.LastError}"); s.Trip.Undock(0); Raze(); yield return .2;

            // an open place just above the ground
            double ground = ba.GetRainMapHeightAt((int)home.X + 40, (int)home.Z) + 1; s.Body.SetPose(new Vec3d(home.X, ground + 6 + s.Keel, home.Z), level); Here(s); Run(2); yard.GoThere(s.Body.Id, new Vec3d(home.X + 40, ground + .2, home.Z), 0); sec = 0; while (sec < 300 && s.Trip.Running) { Run(1); if (++sec % 20 == 0) yield return .02; }
            Check("she comes down to a place just above the ground", s.Trip.State == VoyageState.Arrived && s.Body.Position.Y - s.Keel - ground < 2.8, $"{s.Trip.State} {s.Trip.LastError} after {sec} s, keel {s.Body.Position.Y - s.Keel - ground:0.0} above the ground"); Clear(); yield return .2;

            // a helicopter that has to be raised and lowered by the lines
            var heli = BuildSingleRotorHeli(new Vec3d(h.O.X - 30, h.Surface + 12, h.O.Z + 6)); yield return .5; heli.Climb = 1; Run(9); heli.Climb = 0; foreach (double up in new[] { 1.2, -1.2 })
            {
                Run(3); heli.Body.LinearVelocity = new Vec3d(); heli.Body.AngularVelocity = new Vec3d(); var o = heli.Body.LocalToWorld(new Vec3d()); heli.Trip.EngageBerth(null, o.AddCopy(2, up, 1), heli.Bearing, true); double t = 0; while (t < 40 && heli.Berthed && !heli.Trip.Clamped) { Run(.5); t += .5; }
                Check($"the lines {(up > 0 ? "raise" : "lower")} a helicopter to her place", heli.Trip.Clamped, $"after {t:0.0} s, {heli.Trip.LastError ?? "nothing in the way"}, {heli.Body.LocalToWorld(new Vec3d()).DistanceTo(o.AddCopy(2, up, 1)):0.00} off"); heli.Trip.Undock(0); yield return .05;
            }
            Clear(); yield return .2;

            // a boat has to lie deeper than she floats
            var c = At(50, -6); h.Boat(c, 7); yard.CastOff(null, c.AddCopy(5, 1, 0), out var boat); yield return .2; boat.RaiseAnchor(); Run(12); foreach (double up in new[] { -.8, .8 })
            {
                var o = boat.Body.LocalToWorld(new Vec3d()); boat.Trip.EngageBerth(null, o.AddCopy(1, up, 0), boat.Bearing); double t = 0; while (t < 40 && boat.Berthed && !boat.Trip.Clamped) { Run(.5); t += .5; }
                Check($"the lines {(up > 0 ? "raise" : "press down")} a boat to the level of the quay", boat.Trip.Clamped, $"after {t:0.0} s, {boat.Trip.LastError ?? "nothing in the way"}, {boat.Body.LocalToWorld(new Vec3d()).DistanceTo(o.AddCopy(1, up, 0)):0.00} off"); boat.Trip.Undock(0); Run(8); yield return .05;
            }
            // and one that lies on the bottom before she is that deep
            var float0 = boat.Body.Position.Clone(); boat.Trip.EngageBerth(null, boat.Body.LocalToWorld(new Vec3d()).AddCopy(0, -9, 0), boat.Bearing); double fastest = 0, dive = 0; Run(40, () => { fastest = Math.Max(fastest, boat.Body.LinearVelocity.Length()); dive = Math.Max(dive, float0.Y - boat.Body.Position.Y); }); double back = boat.Body.Position.DistanceTo(float0);
            Check("a boat that lies on the bottom before she is deep enough is let go, and floats again", boat.Trip.LastError == "berth-blocked" && !boat.Berthed && fastest < 8 && back < 3, $"{boat.Trip.LastError}, {dive:0.0} down, never faster than {fastest:0.0} blocks a second, {back:0.0} from where she lay");
            Clear(); Blow(null); 
        }
    }
}
