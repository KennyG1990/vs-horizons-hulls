using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using HullsHarbour;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed class Robot : ModSystem
    {
        public static IAtlasPhysicsApi Atlas; public static ICoreServerAPI Server; ICoreServerAPI sapi; IAtlasPhysicsApi atlas; ShipYard yard; Harbour h;
        IEnumerator<double> run; double wait; const double G = 9.81;
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;
        public override double ExecuteOrder() => 1;
        void Log(FormattableString s) => sapi.Logger.Notification("[robot] " + FormattableString.Invariant(s));

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.World.FrameProfiler.PrintSlowTicks = true; api.World.FrameProfiler.PrintSlowTicksThreshold = 450;
            sapi = Server = api; Atlas = atlas = api.ObjectCache["atlasphysics.api"] as IAtlasPhysicsApi; yard = api.ModLoader.GetModSystem<ShipYard>(); h = api.ModLoader.GetModSystem<Harbour>();
            api.Event.RegisterGameTickListener(dt =>
            {
                if (run == null || (wait -= dt) > 0) return;
                try { if (run.MoveNext()) wait = run.Current; else { run = null; Log($"DONE"); } }
                catch (Exception e) { sapi.Logger.Notification("[robot] FAIL exception " + e); run = null; Log($"DONE"); }
            }, 20);
            if (Environment.GetEnvironmentVariable("HULLSROBOT_PLAYER") == "server") api.Event.PlayerNowPlaying += p => { int i = 0; var bar = p.InventoryManager.GetHotbarInventory(); foreach (var (code, n) in new[] { ("rock-granite", 4), ("ingot-copper", 3) }) { bar[i].Itemstack = Stack("game:" + code, n); bar[i++].MarkDirty(); } };
            // The server counts the cargo all the time, wherever it is: in bags, aboard, ashore or lying about.
            if (Environment.GetEnvironmentVariable("HULLSROBOT_PLAYER") == "server") { string said = ""; api.Event.RegisterGameTickListener(_ =>
            {
                int hands = api.World.AllOnlinePlayers.Sum(p => p.InventoryManager.Inventories.Values.Where(i => i.ClassName is "hotbar" or "backpack" or "mouse").Sum(i => Count(i, "game:ingot-copper")));
                int aboard = atlas.GetAllBodies().Sum(b => b.GetBlockPositions().Where(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest")).Sum(p => (api.World.BlockAccessor.GetBlockEntity(atlas.LivePos(b.Id, p.X, p.Y, p.Z)) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory is { } i ? Count(i, "game:ingot-copper") : 0));
                int ashore = 0; foreach (var c in api.WorldManager.AllLoadedChunks.Values) foreach (var be in c.BlockEntities.Values.ToArray()) if (be is Vintagestory.GameContent.BlockEntityContainer { Inventory: { } i } && be.Pos.dimension == 0) ashore += Count(i, "game:ingot-copper");
                int lying = api.World.LoadedEntities.Values.OfType<EntityItem>().Where(e => e.Itemstack?.Collectible.Code.Path == "ingot-copper").Sum(e => e.Itemstack.StackSize);
                string now = $"COUNT {hands + aboard + ashore + lying} ingots: {hands} in bags, {aboard} aboard, {ashore} in chests ashore, {lying} lying about"; if (now != said) Log($"{said = now}");
            }, 100); }
            api.ChatCommands.Create("robot").RequiresPrivilege(Privilege.chat).WithArgs(api.ChatCommands.Parsers.Word("part")).HandleWith(a =>
            {
                string part = (string)a[0];
                h.Prepare(() => (wait, run) = (0, (part switch
                {
                    "a" => Float(), "b" => Ground("shore", 10), "c" => Rebuild(), "d" => Before(), "e" => Ground("cliff", -14), "f" => Ram(), "g" => Sailing(), "h" => Fly(), "i" => Land(), "j" => Roof(), "k" => BeforeAloft(), "l" => Limits(), "m" => Beside(),
                    "n" => Laws(), "o" => Flood(), "p" => Gears(), "q" => Cost(), "x" => Look(), "r" => Moored(), "s" => Astride(), "t" => Workshop(), "u" => Stowed(), "v" => Everything(true), "zoo" => Everything(false), "aboard" => Reopened(), "show" => Show(), "aloft" => Aloft(), "restart" => Restarted(), "raft" => Raft(a.Caller.Player as IServerPlayer), "deck" => Deck(a.Caller.Player as IServerPlayer), _ => Float()
                }).GetEnumerator()));
                return TextCommandResult.Success("ok");
            });
        }

        void Check(string name, bool ok, FormattableString what) => sapi.Logger.Notification($"[robot] {(ok ? "PASS" : "FAIL")} {name}: " + FormattableString.Invariant(what));
        BlockPos At(int x, int z) => new(h.O.X + x, h.Surface, h.O.Z + z, 0);
        static double Heading(Ship s) { var f = s.Forward; return Math.Atan2(-f.Z, f.X) * 180 / Math.PI; }
        static double Up(ISubGridBody b, double x, double y, double z) => b.DirectionToWorld(new Vec3d(x, y, z)).Y;
        static double Tilt(ISubGridBody b) => Math.Acos(GameMath.Clamp(Up(b, 0, 1, 0), -1, 1)) * 180 / Math.PI;
        /// <summary>Bow up, in degrees.</summary>
        static double Pitch(Ship s) => Math.Asin(GameMath.Clamp(s.Forward.Y, -1, 1)) * 180 / Math.PI;
        static double V(Ship s) => Math.Sqrt(s.Body.LinearVelocity.X * s.Body.LinearVelocity.X + s.Body.LinearVelocity.Z * s.Body.LinearVelocity.Z);
        static double Diff(double a, double b) => GameMath.Mod(a - b + 540, 360) - 180;
        Vec3d Bow(Ship s) { double best = double.MinValue; Vec3d at = null; foreach (var p in s.Body.GetBlockPositions()) { if (s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("balloon")) continue; var w = s.Body.LocalToWorld(new Vec3d(p.X + .5, p.Y + .5, p.Z + .5)); if (w.X > best) { best = w.X; at = w; } } return at; }
        void Sails(Ship s, string state) { foreach (var x in s.Sails) s.SetSail(x, state); }
        static void Place(ISubGridBody b, Vec3d to) => b.GetType().GetProperty("Position").SetValue(b, to);

        Ship Launch(int x, int z, int half, out int built)
        {
            built = h.Boat(At(x, z), half);
            yard.CastOff(null, At(x, z).AddCopy(half - 2, 1, 0), out var s); s?.RaiseAnchor();
            return s;
        }
        Ship Flyer(int x, int y, int z, double grow = 1)
        {
            var c = new BlockPos(h.O.X + x, y, h.O.Z + z, 0); h.Airship(c, grow);
            yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); s?.RaiseAnchor();
            return s;
        }
        /// <summary>No wind, for checks where drifting would be in the way.</summary>
        void Calm() { dynamic ws = sapi.ModLoader.Systems.First(m => m.GetType().Name == "WeatherSystemServer"); foreach (var sim in ws.weatherSimByMapRegion.Values) { sim.SetWindPattern("still", true); sim.TickEvery25ms(0.025f); } }
        void Clear() { foreach (var b in atlas.GetAllBodies()) atlas.RemoveBody(b.Id); }
        /// <summary>Keeps a fast ship above the loaded part of the world without changing its movement.</summary>
        void Keep(Ship s) { var p = s.Body.Position; double x = p.X - h.O.X, z = p.Z - h.O.Z; if (x > 110) Place(s.Body, p.AddCopy(-80, 0, 0)); else if (x < 0) Place(s.Body, p.AddCopy(80, 0, 0)); if (z > 40) Place(s.Body, p.AddCopy(0, 0, -60)); else if (z < -40) Place(s.Body, p.AddCopy(0, 0, 60)); }
        IEnumerable<double> Wait(Ship s, double sec) { for (double t = 0; t < sec; t += 0.1) { Keep(s); yield return 0.1; } }

        // refusals, casting off, floating
        IEnumerable<double> Float()
        {
            var ba = sapi.World.BlockAccessor;
            var cap = At(11, 0).AddCopy(6, 1, 0);
            Check("an airship stands at the quay", ba.GetBlock(cap).Code.Path == "capstan", $"{ba.GetBlock(cap).Code}");
            int helmless = h.Boat(At(40, 10), 7, false);
            Check("refuses without a helm", !yard.CastOff(null, At(40, 10), out _) && ba.GetBlock(At(40, 10)).Code.Path.StartsWith("planking"), $"{helmless} blocks untouched");
            var dry = new BlockPos(h.O.X + Harbour.PoolL + 9, h.Surface + 1, h.O.Z + 12, 0); h.Boat(dry, 4);
            Check("refuses on dry land", !yard.CastOff(null, dry.AddCopy(2, 1, 0), out _) && ba.GetBlock(dry).Code.Path.StartsWith("planking"), $"still blocks");

            var s = Launch(20, -8, 7, out int built);
            Check("casts off from the capstan", s != null, $"ship with {s?.Body.BlockCount} of {built} blocks");
            int stray = s.Body.GetBlockPositions().Count(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("water"));
            int holes = 0, left = 0;
            for (int x = -7; x <= 7; x++) for (int z = -2; z <= 2; z++) { if (!ba.GetBlock(At(20 + x, -8 + z), BlockLayersAccess.Fluid).IsLiquid()) holes++; for (int y = 0; y < 9; y++) if (ba.GetBlock(At(20 + x, -8 + z).AddCopy(0, y, 0), BlockLayersAccess.Solid).Id != 0) left++; }
            Check("takes the whole ship and no water", s.Body.BlockCount == built && stray == 0 && left == 0, $"{s.Body.BlockCount}/{built} blocks, {stray} water, {left} left behind");
            Check("water closes behind it", holes == 0, $"{holes} holes");

            double t = 0; while (t < 7) { yield return 0.25; t += 0.25; }
            double lo = 99, hi = -99; for (int i = 0; i < 40; i++) { double y = s.Body.Position.Y; lo = Math.Min(lo, y); hi = Math.Max(hi, y); yield return 0.05; }
            Check("settles", hi - lo < 0.01, $"after {t:0.0}s, bob {hi - lo:0.000}, tilt {Tilt(s.Body):0.0}");
            double pushed = s.Body.SubmergedBlocks * 1000;
            Check("Archimedes: it pushes its own weight of water aside", Math.Abs(pushed - s.Body.Mass) < s.Body.Mass * .02, $"weighs {s.Body.Mass:0} kg, displaces {pushed:0} kg, {Water(s)}");
        }
        IEnumerable<double> Moored()
        {
            Clear(); var c = At(45, 0); h.Airship(c); yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); var p0 = s.Body.Position.Clone(); double far = 0; for (int i = 0; i < 120; i++) { yield return .1; far = Math.Max(far, s.Body.Position.DistanceTo(p0)); }
            Check("a launched ship lies at anchor", s.Anchored && far < 6 && V(s) < .6, $"wind {s.WindSpeed:0.0} blocks/s, went {far:0.0} blocks at most, {V(s):0.00} blocks/s after 12 s"); Clear();
        }
        /// <summary>One ship at anchor in the air with everything running, for the player robot to look at.</summary>
        IEnumerable<double> Show()
        {
            Clear(); var s = Flyer(45, h.Surface - 2, 60); yield return 1; s.DropAnchor(sapi.World.BlockAccessor, 32); s.RaiseAnchor(); s.Climb = 1; yield return 11; s.Climb = 0; s.DropAnchor(sapi.World.BlockAccessor, 40); yield return 6; s.Throttle = .25; s.Steer = 1; yield return 60; Log($"show height {s.Height(sapi.World.BlockAccessor):0.0} tilt {Tilt(s.Body):0.0}");
        }
        // set down on two piers, with the middle of the ship high over water: that counts as landed, so it can be laid up. Hanging in the air does not.
        IEnumerable<double> Astride()
        {
            Clear(); var ba = sapi.World.BlockAccessor; int stone = sapi.World.GetBlock(new AssetLocation("game:rock-granite")).Id, x = 45;
            var up = Flyer(x, h.Surface, 0); yield return 1; up.Climb = 1; yield return 14; up.Climb = 0; yield return 2;
            for (int i = 0; i < 40 && up.Body.LinearVelocity.X > .7; i++) { up.Throttle = -.25; yield return .5; } up.Throttle = 0;
            Check("in the air it stays a ship", !yard.LayUp(null, up), $"{up.Height(ba):0.0} up, flying {up.Flying}, on the ground {up.Body.OnGround}, {up.Speed:0.0} blocks/s");
            Clear(); foreach (int d in new[] { -5, 5 }) for (int z = -3; z <= 3; z++) for (int y = h.Surface - 3; y <= h.Surface + 4; y++) ba.SetBlock(stone, At(x + d, z).UpCopy(y - h.Surface));
            var s = Flyer(x, h.Surface + 5, 0); yield return 10; double high = s.Height(ba), tilt = Tilt(s.Body); int had = s.Body.BlockCount; bool ground = s.Body.OnGround, flying = s.Flying;
            bool ok = yard.LayUp(null, s); yield return 1; int back = 0;
            ba.WalkBlocks(new BlockPos(h.O.X + x - 25, h.Surface + 1, h.O.Z - 20, 0), new BlockPos(h.O.X + x + 25, h.Surface + 36, h.O.Z + 20, 0), (b, _, _, _) => { if (b.Id != 0 && b.Id != stone) back++; });
            Check("set down on two piers it turns back into blocks", high > 1.5 && ok && back == had, $"middle {high:0.0} above the water, tilt {tilt:0.0}, on the ground {ground}, flying {flying}, laid up {ok}, {back}/{had} blocks back");
        }
        string Water(Ship s) { double w = 0; var map = s.Body.GetType().GetProperty("Map") ?? (object)null; return FormattableString.Invariant($"water surface {h.Surface + 7 / 8.0 - s.Body.LocalToWorld(new Vec3d(-5, -1, .5)).Y:0.00} blocks above the underside of the hull"); }
        static double Inside(ISubGridBody b) { var m = b.GetType().GetField("Map", (BindingFlags)52)?.GetValue(b) ?? b.GetType().GetProperty("Map", (BindingFlags)52).GetValue(b); double w = 0; foreach (var x in (System.Collections.IEnumerable)m.GetType().GetField("Basins").GetValue(m)) w += (double)x.GetType().GetField("Water").GetValue(x); return w; }

        // what nature does by itself, against numbers worked out by hand
        IEnumerable<double> Laws()
        {
            Clear(); var ba = sapi.World.BlockAccessor;
            // stepping the engine by hand gives exact times
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
            void Steps(double s) { for (int i = 0; i < s * 20 - 1e-6; i++) tick.Invoke(sys, new object[] { 0.05f }); }
            Clear();
            var s = Flyer(45, h.Surface, 0); Steps(3); var bag = s.Body.Bags[0]; double cold = bag.Outside;
            // the weather may cool the air a little within these seconds, and the bag follows more slowly: that much lift is real
            double lag = Math.Abs(bag.Celsius - bag.Outside);
            Check("a cold balloon lifts next to nothing", lag < .5 && bag.LiftKg < 1 + 450 * lag && s.Body.SubmergedBlocks * 1000 > s.Body.Mass * .98, $"{bag.Volume:0} blocks of air at {bag.Celsius:0.00} degrees, {bag.Outside:0.00} outside, lift {bag.LiftKg:0} of the ship's {s.Body.Mass:0} kg");
            s.Climb = 1; double time = 0; while (!(s.Body.SubmergedBlocks == 0) && time < 60) { Steps(.1); time += .1; }
            double heat = bag.Celsius - cold, dens = 250 * 101325 * Math.Exp(-(s.Body.Position.Y - sapi.World.SeaLevel) / 8400) / 287.05, book = bag.Volume * (dens / (bag.Outside + 273.15) - dens / (bag.Celsius + 273.15));
            Check("lift is that of hot air", Math.Abs(book - bag.LiftKg) < book * .01 && bag.LiftKg > s.Body.Mass * .95, $"leaves the water after {time:0.0}s with {bag.Celsius:0} degrees: lift {bag.LiftKg:0} kg, by hand {book:0} kg, ship {s.Body.Mass:0} kg");
            Steps(3); s.Climb = 0; Steps(14); double vy = s.Body.LinearVelocity.Y;
            Check("hanging still, lift equals weight", Math.Abs(bag.LiftKg / s.Body.Mass - 1) < .02 && Math.Abs(vy) < .15, $"lift {bag.LiftKg:0} kg, weight {s.Body.Mass:0} kg, moving {vy:0.00} up or down, tilt {Tilt(s.Body):0.0}");
            // full ahead, no help from anything but the propeller
            s.Body.LinearVelocity = new Vec3d(); s.Throttle = 1; double top = 0, m = s.Body.Mass; var log = new List<string>();
            for (int i = 0; i < 30; i++) { double a0 = s.Speed; Steps(1); Keep(s); if (i % 5 == 0) log.Add(FormattableString.Invariant($"{s.Speed:0.0} ({s.Thrust / 1000:0}/{s.Drag / 1000:0} kN)")); top = Math.Max(top, s.Speed); }
            Check("top speed is where drag has grown as big as thrust", Math.Abs(s.Thrust - s.Drag) < s.Thrust * .06 && s.Speed > 4, $"speed (thrust/drag) every 5 s: {string.Join(", ", log)}; now {s.Speed:0.0} blocks/s, thrust {s.Thrust / 1000:0.0} kN, drag {s.Drag / 1000:0.0} kN, shaft {s.ShaftSpeed * 60 / 6.283:0} a minute, nose {Pitch(s):0.0} degrees up, wind {s.WindSpeed:0.0} along {s.WindAlong:0.0}, height {s.Height(ba):0}");
            s.Throttle = 0; double v1 = s.Speed; Steps(2); double v2 = s.Speed; Steps(18); Keep(s);
            Check("without power it coasts and slows down by drag alone", v2 > v1 * .55 && Math.Abs(s.Speed - s.WindSpeed * s.WindAlong) < v1 * .35, $"{v1:0.0}, after 2 s {v2:0.0}, after 20 s {s.Speed:0.0} blocks/s, wind {s.WindSpeed:0.0} along {s.WindAlong:0.0}, thrust {s.Thrust / 1000:0.0} kN");
            // burner out: the bag cools through its cloth and it comes down by itself
            var flying = s.GetType().GetProperty("Flying"); s.Climb = 0; double y1 = s.Body.Position.Y, t1 = bag.Celsius; foreach (var p in s.Body.GetBlockPositions()) if (s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner") { s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-oak"); break; }
            Steps(20); bag = s.Body.Bags[0]; Check("without a burner it cools and sinks", bag.Celsius < t1 - 1 && s.Body.Position.Y < y1 - .5, $"{t1:0} to {bag.Celsius:0} degrees and {y1 - s.Body.Position.Y:0.0} blocks down in 20 s");
            Clear(); Calm();
            var iron = new BlockPos(h.O.X + 45, h.Surface + 60, h.O.Z, 0); ba.SetBlock(h.Id("game:metalblock-new-plain-iron"), iron);
            if (atlas.TryAssembleFromWorld("weight", iron, 4, out var f, out var why)) { double y0 = f.Position.Y; double Clock() => (double)sys.GetType().GetField("simTime", (BindingFlags)62).GetValue(sys); double t0 = Clock(); Steps(1); int ms = (int)Math.Round((Clock() - t0) * 1000); double bv = 0, by = 0; for (int i = 0; i < ms; i++) { bv += .001 * (G - .5 * f.AirDensity * 1.1 * bv * bv / f.Mass); by += .001 * bv; } Check("a falling block of iron", Math.Abs(f.LinearVelocity.Y + bv) < .1 && Math.Abs(y0 - f.Position.Y - by) < .25, $"after {ms} ms falls at {-f.LinearVelocity.Y:0.00} (by hand {bv:0.00}, without air 9.81), fell {y0 - f.Position.Y:0.00} ({by:0.00}), weighs {f.Mass:0} kg"); } else Log($"FAIL iron {why}");
            Clear();
            yield return 0.1;
        }

        // overloading, flooding, dryness
        IEnumerable<double> Flood()
        {
            Clear(); var s = Launch(40, 0, 7, out _); yield return 6; double dry = Inside(s.Body), y0 = s.Body.Position.Y; double m0 = s.Body.Mass;
            Check("a sound hull stays dry", dry == 0, $"{dry:0.00} blocks of water inside, {Water(s)}");
            int rock = 0; for (int x = -5; x <= 1; x++) for (int z = -1; z <= 1; z++) { var cap = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("capstan")); int lx = cap.X - 5 + x, ly = cap.Y, lz = cap.Z + z; if (s.Body.GetBlockCode(lx, ly, lz) != null) continue; s.Body.SetBlock(lx, ly, lz, "game:stonebricks-granite"); rock++; if (rock >= 6) break; }
            yield return 6; double sunk = y0 - s.Body.Position.Y, more = s.Body.Mass - m0;
            Check("cargo makes it lie deeper, by its weight", sunk > .05 && Math.Abs(s.Body.SubmergedBlocks * 1000 + 0 - s.Body.Mass - Inside(s.Body) * 1000) < s.Body.Mass * .03, $"{rock} blocks of stone, {more:0} kg more: {sunk:0.00} blocks deeper, {Inside(s.Body):0.0} blocks of water inside, tilt {Tilt(s.Body):0.0}");
            var cp = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("capstan"));
            for (int x = -10; x <= -1; x++) for (int z = -1; z <= 1; z++) if (s.Body.GetBlockCode(cp.X + x, cp.Y, cp.Z + z) == null) s.Body.SetBlock(cp.X + x, cp.Y, cp.Z + z, "game:metalblock-new-plain-iron");
            yield return 12; Check("too much cargo sinks it", s.Body.Position.Y < y0 - 1.5, $"{s.Body.Mass / 1000:0} t, {y0 - s.Body.Position.Y:0.0} blocks down, on the bottom {s.Body.OnGround}, tilt {Tilt(s.Body):0.0}");
            Clear(); s = Launch(40, 0, 7, out _); yield return 4; cp = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("capstan"));
            for (int x = -10; x <= -4; x++) if (s.Body.GetBlockCode(cp.X + x, cp.Y, cp.Z + 1) == null) s.Body.SetBlock(cp.X + x, cp.Y, cp.Z + 1, "game:stonebricks-granite");
            yield return 6; double roll = Math.Asin(Up(s.Body, 0, 0, 1)) * 180 / Math.PI;
            Check("weight on one side heels it", roll < -1 && roll > -40, $"heels {-roll:0.0} degrees to the loaded side"); Clear();
        }

        // sails, rudder, stopping
        IEnumerable<double> Sailing()
        {
            Clear(); var s = Launch(12, -14, 7, out _); yield return 1.5; double wind = s.WindSpeed, along = s.WindAlong;
            Sails(s, "full"); double best = 0; for (int i = 0; i < 24; i++) { yield return 0.5; Keep(s); best = Math.Max(best, s.Speed); } double tilt = Tilt(s.Body);
            Check("sails pull with the wind there is", along < -.4 ? best < 1 : best > .4 && best < Math.Max(1, wind * 1.3), $"wind {wind:0.0} blocks/s along {along:0.0}: ship reaches {best:0.0}, tilt {tilt:0.0}, drag {s.Drag / 1000:0.0} kN");
            Clear(); Calm(); s = Launch(30, -12, 7, out _); yield return 1.5; double h0 = Heading(s); s.Steer = 1; yield return 5; double turned = Diff(Heading(s), h0); s.Steer = 0; yield return 3; double h2 = Heading(s); yield return 1; double drift = Math.Abs(Diff(Heading(s), h2));
            Check("lying still it can be turned with oars", turned > 15 && drift < 6, $"{turned:0} degrees to port in 5s, then drifts {drift:0.0} a second");
            for (int i = 0; i < 40 && V(s) > .1; i++) yield return .25; var x0 = s.Body.Position.Clone(); var fw = s.Forward; Log($"before backing: {V(s):0.00} blocks/s, wind {s.WindSpeed:0.0}"); s.Back = true; yield return 6; s.Back = false; var d = s.Body.Position - x0;
            Check("and pushed off backwards", d.X * fw.X + d.Z * fw.Z < -1, $"{-(d.X * fw.X + d.Z * fw.Z):0.0} blocks in 6 s");
            Clear();
        }

        // land, cliff
        const bool trace = false;
        IEnumerable<double> Ground(string name, int z)
        {
            Clear(); Calm();
            var s = Flyer(Harbour.PoolL - 26, h.Surface, z); yield return 1.5;
            double y0 = s.Body.Position.Y, maxX = -99, maxY = -99, hitAt = 0, fast = 0; s.Throttle = .25;
            for (int i = 0; i < 400; i++) { maxX = Math.Max(maxX, Bow(s).X + 0.5 - (h.O.X + Harbour.PoolL)); maxY = Math.Max(maxY, s.Body.Position.Y - y0); if (hitAt == 0) fast = Math.Max(fast, V(s)); if (hitAt == 0 && maxX > -0.6) hitAt = i * 0.05; if (hitAt > 0 && i * .05 > hitAt + 5) break; if (trace && i % 10 == 0) Log(($"  t {i * .05:0.0} bow {Bow(s).X + 0.5 - (h.O.X + Harbour.PoolL):0.00} y {s.Body.Position.Y - y0:0.00} v {s.Body.LinearVelocity.X:0.00},{s.Body.LinearVelocity.Y:0.00},{s.Body.LinearVelocity.Z:0.00} nose up {Math.Asin(Up(s.Body, 1, 0, 0)) * 57.3:0.0} roll {Math.Asin(Up(s.Body, 0, 0, 1)) * 57.3:0.0} heading {Heading(s):0} thrust {s.Thrust / 1000:0} under {s.Body.SubmergedBlocks:0.0}")); yield return 0.05; }
            Check($"stops at the {name}", maxX < 0.5 && maxY < 0.5 && hitAt > 0 && V(s) < .1 && Tilt(s.Body) < 4, $"at {fast:0.0} blocks/s the bow went {maxX:0.00} past the edge, rose {maxY:0.00}, touched after {hitAt:0.0}s, now {V(s):0.00} blocks/s, tilt {Tilt(s.Body):0.0}");
            s.Throttle = -.5; double x0 = s.Body.Position.X; if (false) { yield return 4; Log($"aground, the engine alone moves it {x0 - s.Body.Position.X:0.0} back"); s.Climb = 1; } yield return 9; s.Throttle = 0;
            Check($"backs off the {name} with the engine in reverse", s.Body.Position.X < x0 - 2, $"moved {x0 - s.Body.Position.X:0.0} blocks back, thrust {s.Thrust / 1000:0.0} kN, {s.Celsius:0} degrees");
            Clear();
        }

        // ramming
        IEnumerable<double> Ram()
        {
            Clear(); var a = Flyer(20, h.Surface, 0); var b = Launch(40, 1, 7, out _); yield return 1.5;
            double bx = b.Body.Position.X, overlap = 0, momentum = 0; a.Throttle = .5;
            for (int i = 0; i < 260; i++)
            {
                int inside = 0; foreach (var p in a.Body.GetBlockPositions()) { if (p.Y > 1) continue; var w = a.Body.LocalToWorld(new Vec3d(p.X + .5, p.Y + .5, p.Z + .5)); var l = b.Body.WorldToLocal(w); if (b.Body.GetBlockCode((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z)) != null) inside++; }
                overlap = Math.Max(overlap, inside); yield return 0.05;
            }
            Check("ships bump instead of passing through", overlap <= 3 && b.Body.Position.X - bx > 1, $"most blocks overlapping {overlap:0}, other ship pushed {b.Body.Position.X - bx:0.0}, tilts {Tilt(a.Body):0.0} and {Tilt(b.Body):0.0}");
            Clear();
            // the anchor is a rope to a point on the ground
            var s = Flyer(30, h.Surface, 0); yield return 1; bool down = s.DropAnchor(sapi.World.BlockAccessor, 32); var at = s.Body.Position.Clone(); s.Throttle = .5; yield return 10; double far = Math.Sqrt(Math.Pow(s.Body.Position.X - at.X, 2) + Math.Pow(s.Body.Position.Z - at.Z, 2)); yield return 3; double v = V(s), rope = s.AnchorRope; var fell = s.Body.Tags[Ship.AnchorTag].Split(';').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); far = s.Hawse.DistanceTo(new Vec3d(fell[0], fell[1], fell[2]));
            Check("the anchor rope holds against the engine", down && far < rope * 1.3 && v < 1, $"dropped {down}, the bow {far:0.0} blocks from the anchor on {rope:0.0} blocks of rope, {v:0.00} blocks/s with {s.Thrust / 1000:0} kN of thrust"); s.RaiseAnchor(); double xx = s.Body.Position.X; yield return 5;
            Check("raised, the ship leaves", s.Body.Position.X - xx > 5, $"{s.Body.Position.X - xx:0.0} blocks in 5 s"); Clear();
        }

        // turning back into blocks
        IEnumerable<double> Rebuild()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor;
            for (int q = 0; q < 2; q++)
            {
                var s = Flyer(45, h.Surface, 0); int count = s.Body.BlockCount; yield return 1.5; string bow0 = s.Bow.Code;
                if (q == 1) { s.Steer = 1; double t = 0; while (Diff(90, Heading(s)) > 6 && t < 30) { yield return 0.05; t += 0.05; } s.Steer = 0; yield return 5; }
                double hd = Heading(s); var capLocal = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("capstan"));
                var near = s.Body.LocalToWorld(new Vec3d(capLocal.X + .5, capLocal.Y + .5, capLocal.Z + .5)); var kinds = s.Body.GetBlockPositions().Select(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Split('-')[0]).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
                bool ok = yard.LayUp(null, s); yield return 1.5;
                BlockPos cap = null, box = null, helm = null; var back = new Dictionary<string, int>();
                ba.WalkBlocks(near.AsBlockPos.AddCopy(-22, -3, -22), near.AsBlockPos.AddCopy(22, 16, 22), (b, x, y, z) => { if (b.Code == null || b.Id == 0) return; var k = b.Code.ToString().Split('-')[0]; if (kinds.ContainsKey(k)) back[k] = back.GetValueOrDefault(k) + 1; var c = b.Code.ToString(); if (c.StartsWith("horizonshulls:capstan")) cap = new BlockPos(x, y, z, 0); if (c.StartsWith("horizonshulls:helm")) helm = new BlockPos(x, y, z, 0); if (c.StartsWith("game:chest")) box = new BlockPos(x, y, z, 0); });
                var lost = kinds.Where(k => back.GetValueOrDefault(k.Key) != k.Value).Select(k => $"{k.Key} {back.GetValueOrDefault(k.Key)}/{k.Value}").ToList();
                string dir = helm == null ? "none" : ba.GetBlock(helm).Variant["side"]; int rope = box != null && ba.GetBlockEntity(box) is IBlockEntityContainer bx ? bx.Inventory.Where(i => i.Itemstack != null).Sum(i => i.Itemstack.StackSize) : -1;
                Check($"turns back into blocks{(q == 1 ? " after a quarter turn" : "")}", ok && lost.Count == 0 && dir == new[] { "east", "north", "west", "south" }[(int)Math.Round(GameMath.Mod(hd, 360) / 90) % 4] && (q == 0) == (dir == "east") && atlas.GetAllBodies().Count == 0, $"heading was {hd:0}, helm faces {dir}, {count} blocks, missing: {string.Join(", ", lost)}");
                Check("the chest keeps its contents", rope == 7, $"{rope} of 7 rope");
                Ship again = null; bool off = cap != null && yard.CastOff(null, cap, out again); again?.RaiseAnchor(); yield return 1;
                Check("casts off again with its shaft whole", off && again.Body.BlockCount == count && again.HasEngine && again.Drive.All[0].Gears == 2, $"{again?.Body.BlockCount}/{count} blocks, propellers {again?.Drive.All.Sum(x => x.Propellers.Count)}, gears {again?.Drive.All.FirstOrDefault()?.Gears}");
                Clear(); yield return 0.5;
            }
            var big = Launch(28, -12, 17, out int built); yield return 2;
            Check("a 35 long ship casts off whole", big != null && big.Body.BlockCount == built, $"{big?.Body.BlockCount}/{built} blocks, {big?.Sails.Count()} sails"); Clear();
        }

        IEnumerable<double> Cost()
        {
            Clear(); var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (int n in new[] { 1, 3 })
            {
                var fleet = new List<Ship>(); for (int i = 0; i < n; i++) { var c = new BlockPos(h.O.X + 36 + i * 22, h.Surface, h.O.Z + (i % 2 * 26 - 13), 0); var w = Stopwatch.StartNew(); h.Airship(c); double built = w.Elapsed.TotalMilliseconds; w.Restart(); yard.CastOff(null, c.AddCopy(6, 1, 0), out var f); double cast = w.Elapsed.TotalMilliseconds; f.RaiseAnchor(); w.Restart(); tick.Invoke(sys, new object[] { .05f }); Log($"building {built:0} ms, casting off {cast:0} ms, first step {w.Elapsed.TotalMilliseconds:0} ms"); fleet.Add(f); }
                yield return 1; foreach (var f in fleet) { f.Climb = 1; f.Throttle = 1; f.Steer = 1; }
                for (int i = 0; i < 300; i++) tick.Invoke(sys, new object[] { 0.05f });
                var sw = Stopwatch.StartNew(); for (int i = 0; i < 200; i++) tick.Invoke(sys, new object[] { 0.05f }); double ms = sw.Elapsed.TotalMilliseconds / 200;
                if (n == 1)
                {
                    var asm = sys.GetType().Assembly; var b = fleet[0].Body; var world = (object)sapi.World; var bodies = Activator.CreateInstance(typeof(List<>).MakeGenericType(b.GetType()));
                    void Time(string what, int times, Action a) { a(); var q = Stopwatch.StartNew(); for (int i = 0; i < times; i++) a(); Log($"{what}: {q.Elapsed.TotalMilliseconds / times:0.000} ms"); }
                    var fields = Array.CreateInstance(typeof(IBuoyancyField), 0);
                    MethodInfo M(string t, string m) => asm.GetType("AtlasCore.Physics." + t).GetMethod(m, (BindingFlags)62);
                    var forces = M("Forces", "Apply"); var ground = M("GroundContacts", "Solve"); var drag = M("Forces", "Drag"); var map = M("HullMap", "Build"); var resolve = M("BodyContacts", "Resolve");
                    Time("all forces", 100, () => forces.Invoke(null, new object[] { b, sapi.World, fields, .0001 })); Time("ground", 100, () => ground.Invoke(null, new object[] { b, sapi.World, null, .025 }));
                    Time("ship machinery", 100, () => fleet[0].Work(.0001, sapi)); var rot = b.GetType().GetProperty("RotationQuat").GetValue(b); Time("collision", 100, () => resolve.Invoke(null, new object[] { b, b.Position, rot, sapi.World, null }));
                    var cells = b.GetType().GetField("voxels", (BindingFlags)62).GetValue(b); Time("hull map", 5, () => map.Invoke(null, new object[] { cells.GetType().GetProperty("Values").GetValue(cells), null }));
                    var m0 = b.GetType().GetProperty("Map", (BindingFlags)62)?.GetValue(b); Log($"{((Array)m0.GetType().GetField("Panels").GetValue(m0)).Length} panels, {((Array)m0.GetType().GetField("Feet").GetValue(m0)).Length} feet");
                }
                Check($"{n} airship(s) under way are affordable", ms < 2.5 * n, $"{ms:0.00} ms of the server's 50 per tick, {fleet[0].Body.BlockCount} blocks each, height {fleet[0].Height(sapi.World.BlockAccessor):0}");
                Clear();
            }
        }

        IEnumerable<double> Look()
        {
            Clear(); var s = Flyer(50, h.Surface, 0); yield return .5; var b = s.Body; var map = b.GetType().GetProperty("Map", (BindingFlags)62).GetValue(b);
            foreach (var (name, dir) in new[] { ("ahead", new Vec3d(1, 0, 0)), ("sideways", new Vec3d(0, 0, 1)), ("up", new Vec3d(0, 1, 0)) })
            {
                double[] cda = new double[2], face = new double[2], skin = new double[2]; var worst = new List<(double, string)>();
                foreach (var p in (Array)map.GetType().GetField("Panels").GetValue(map))
                {
                    double F(string n) => (double)p.GetType().GetField(n).GetValue(p); int k = F("Y") > 6.5 ? 1 : 0; double n = F("Nx") * dir.X + F("Ny") * dir.Y + F("Nz") * dir.Z, A = F("Area");
                    double d = 1.1 * Math.Abs(n * n * n * n) * A + 2 * .006 * A * (1 - n * n); cda[k] += d; if (n > 0) face[k] += n * A; skin[k] += A; worst.Add((d, FormattableString.Invariant($"({F("X"):0.0},{F("Y"):0.0},{F("Z"):0.0} n {F("Nx"):0.0},{F("Ny"):0.0},{F("Nz"):0.0} {d:0.00})")));
                }
                double thin = 0; foreach (var c in (Array)b.GetType().GetMethod("Solids", (BindingFlags)62).Invoke(b, null)) { var t = c.GetType(); if (!(bool)t.GetField("Item5").GetValue(c)) thin += Math.Pow((double)t.GetField("Item4").GetValue(c), 2 / 3.0); }
                Log($"{name}: hull drag area {cda[0]:0.0} of {face[0]:0.0} facing ({skin[0]:0} skin), balloon {cda[1]:0.0} of {face[1]:0.0} ({skin[1]:0}), ropes and gear {thin:0.0}; worst {string.Join(" ", worst.OrderByDescending(w => w.Item1).Take(6).Select(w => w.Item2))}");
            }
        }

        // the drivetrain by itself
        IEnumerable<double> Gears()
        {
            Clear(); var s = Flyer(45, h.Surface, 0); yield return 1; var d = s.Drive;
            Check("the shaft runs from the engine through two gears to the propeller", d.All.Count == 1 && d.All[0].Gears == 2 && d.All[0].Propellers.Count == 1, $"{d.All.Count} shafts, {d.All.FirstOrDefault()?.Gears} gears, {d.All.FirstOrDefault()?.Propellers.Count} propellers");
            s.Climb = 1; yield return 12; s.Climb = 0; s.Throttle = 1; double pitch = 0, roll = 0; for (int i = 0; i < 120; i++) { yield return 0.05; Keep(s); pitch = Math.Max(pitch, Math.Abs(Pitch(s))); roll = Math.Max(roll, Math.Abs(Math.Asin(Up(s.Body, 0, 0, 1)) * 180 / Math.PI)); }
            Check("full power pitches and rolls it only a little", pitch < 15 && roll < 10, $"nose {pitch:0.0}, roll {roll:0.0} degrees at most, {s.Speed:0.0} blocks/s, thrust {s.Thrust / 1000:0.0} kN");
            var gear = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "game:woodenaxle-ud"); s.Body.SetBlock(gear.X, gear.Y, gear.Z, null); yield return 0.2; double v = s.Speed;
            Check("take out one axle and there is no thrust", !s.HasEngine && Math.Abs(s.Thrust) < 1, $"engine drives a propeller: {s.HasEngine}, thrust {s.Thrust:0} N"); foreach (var w in Wait(s, 15)) yield return w; Check("so it slows down", s.Speed < v * .5, $"{v:0.0} to {s.Speed:0.0} blocks/s");
            Clear();
        }

        // taking off from water, holding a height, flying and turning, landing on water
        IEnumerable<double> Fly()
        {
            Clear(); var ba = sapi.World.BlockAccessor; var s = Flyer(34, h.Surface, 0); yield return 3; double y0 = s.Body.Position.Y;
            Check("an airship floats first", s.Body.SubmergedBlocks > 5 && !s.Flying, $"{s.Body.BlockCount} blocks, weighs {s.Body.Mass / 1000:0.0} t, bag of {s.Body.Bags.Sum(b => b.Volume):0} can lift {s.MostLift / 1000:0.0} t, tilt {Tilt(s.Body):0.0}, {Water(s)}");
            s.Climb = 1; double off = 0; while (s.Body.SubmergedBlocks > 0 && off < 30) { yield return 0.1; off += .1; } yield return 8; double vUp = s.Body.LinearVelocity.Y, hot = s.Celsius; s.Climb = 0; foreach (var w in Wait(s, 12)) yield return w; double y1 = s.Body.Position.Y, lo = y1, hi = y1;
            for (int i = 0; i < 100; i++) { yield return 0.05; lo = Math.Min(lo, s.Body.Position.Y); hi = Math.Max(hi, s.Body.Position.Y); }
            Check("climbs and holds its height", y1 - y0 > 6 && hi - lo < 0.3, $"off the water after {off:0.0}s at {hot:0} degrees, climbing {vUp:0.0} blocks/s 8s later, {y1 - y0:0.0} up, then moves {hi - lo:0.00} in 5s, tilt {Tilt(s.Body):0.0}, burner at {s.Flame * 100:0}%");
            s.Throttle = 1; foreach (var w in Wait(s, 12)) yield return w; double v = s.Speed, y3 = s.Body.Position.Y; double h0 = Heading(s), rate = 0; s.Steer = 1; double last = h0; for (int i = 0; i < 40; i++) { yield return 0.1; Keep(s); double a = Heading(s); rate = Math.Max(rate, Diff(a, last) / .1); last = a; } double turned = Diff(Heading(s), h0); s.Steer = 0; foreach (var w in Wait(s, 4)) yield return w; double hs = Heading(s); yield return 1; double drift = Math.Abs(Diff(Heading(s), hs));
            Check("flies and turns with its rudder", v > 4 && turned > 25 && drift < 6 && Math.Abs(y3 - y1) < 1.5, $"{v:0.0} blocks/s after 12s, thrust {s.Thrust / 1000:0} kN, {turned:0} degrees to port in 4s ({rate:0} a second at most), then {drift:0.0} a second, height changed {y3 - y1:0.00}, roll {Math.Asin(Up(s.Body, 0, 0, 1)) * 57.3:0.0}");
            s.Steer = -1; h0 = Heading(s); foreach (var w in Wait(s, 4)) yield return w; s.Steer = 0; Check("and the other way", Diff(Heading(s), h0) < -20, $"{Diff(Heading(s), h0):0} degrees");
            s.Throttle = 0; Calm(); foreach (var w in Wait(s, 10)) yield return w; Place(s.Body, new Vec3d(h.O.X + 45, s.Body.Position.Y, h.O.Z)); s.Climb = -1; double t = 0, sink = 0; while (s.Flying && t < 40) { yield return 0.1; t += 0.1; sink = Math.Min(sink, s.Body.LinearVelocity.Y); }
            s.Climb = 0; yield return 10; Check("sinks and lands on water", !s.Flying && Math.Abs(s.Body.Position.Y - y0) < 0.25, $"down in {t:0.0}s at {-sink:0.0} blocks/s at most, floats {s.Body.Position.Y - y0:0.00} from where it began, bag at {s.Celsius:0} degrees");
            Clear();
        }

        // over the cliff, down on dry land, no sliding, up again
        IEnumerable<double> Land()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(Harbour.PoolL - 24, h.Surface, 8); yield return 1; s.Climb = 1; yield return 15; s.Climb = 0; s.Throttle = .5;
            double t = 0; while (s.Body.Position.X < h.O.X + Harbour.PoolL + 8 && t < 40) { yield return 0.1; t += 0.1; }
            s.Throttle = -.5; while (s.Speed > .3 && t < 60) { yield return .1; t += .1; } s.Throttle = 0; bool down = s.DropAnchor(ba, 32); yield return 2;
            Check("flies ashore, stops with the engine in reverse and anchors in the air", down && s.Height(ba) > 2, $"{t:0.0}s, {s.Height(ba):0.0} blocks up, {V(s):0.0} blocks/s");
            s.Climb = -1; t = 0; double hard = 0; while (s.Flying && t < 40) { yield return 0.1; t += 0.1; hard = Math.Min(hard, s.Body.LinearVelocity.Y); } s.Climb = 0; yield return 6; s.RaiseAnchor(); yield return 1;
            double y = s.Body.LocalToWorld(new Vec3d(0, -1, 0)).Y, ground = h.Surface + 1; Check("lands on dry ground and stands level", !s.Flying && Math.Abs(y - ground) < 0.15 && Tilt(s.Body) < 2, $"in {t:0.0}s at {-hard:0.0} blocks/s, underside {y - ground:0.00} from the ground, tilt {Tilt(s.Body):0.0}, asleep {s.Body.IsSleeping}");
            var x0 = s.Body.Position.Clone(); s.Throttle = .25; yield return 4; double slid = s.Body.Position.DistanceTo(x0); s.Throttle = 0; yield return 2; Check("friction holds it against a quarter of its power", slid < 0.4, $"moved {slid:0.00} with {s.Thrust / 1000:0} kN");
            int n = s.Body.BlockCount; var at = s.Body.Position.AsBlockPos; bool laid = yard.LayUp(null, s); yield return 0.5; BlockPos cap = null; ba.WalkBlocks(at.AddCopy(-16, -14, -16), at.AddCopy(16, 6, 16), (b, x, yy, z) => { if (b.Code?.ToString() == "horizonshulls:capstan") cap = new BlockPos(x, yy, z, 0); });
            Ship again = null; bool off = cap != null && yard.CastOff(null, cap, out again); yield return 0.5; if (off) { again.RaiseAnchor(); again.Climb = 1; } yield return 12;
            Check("turns into blocks on land and takes off from there", laid && off && again.Body.BlockCount == n && again.Height(ba) > 3, $"laid up {laid}, cast off {off}, {again?.Body.BlockCount}/{n} blocks, {again?.Height(ba):0.0} up"); Clear();
        }

        // a roof
        IEnumerable<double> Roof()
        {
            Clear(); var ba = sapi.World.BlockAccessor; int rock = h.Id("game:rock-granite"); int roof = h.Surface + 22;
            for (int x = 24; x <= 66; x++) for (int z = -14; z <= 14; z++) ba.SetBlock(rock, new BlockPos(h.O.X + x, roof, h.O.Z + z, 0));
            var s = Flyer(45, h.Surface, 0); double Top() => s.Body.GetBlockPositions().Max(p => s.Body.LocalToWorld(new Vec3d(p.X + .5, p.Y + 1, p.Z + .5)).Y) - roof;
            yield return 1; s.Climb = 1; for (int i = 0; i < 250; i++) { var q = s.Body.Position; if (q.X > h.O.X + 52) Place(s.Body, q.AddCopy(-14, 0, 0)); yield return .1; } double top = Top();
            Check("stops under a roof", top < 0.4 && top > -1.5, $"top of the balloon {top:0.00} into it, tilt {Tilt(s.Body):0.0}"); s.Climb = -1; yield return 7; Check("and comes down from it", Top() < -2, $"{Top():0.0}"); Clear();
        }

        // too much weight, thin and warm air
        IEnumerable<double> Limits()
        {
            Clear(); var heavy = Flyer(45, h.Surface, 0, .7); yield return 4; double y0 = heavy.Body.Position.Y; heavy.Climb = 1; yield return 6;
            Check("too small a bag stays on the water", heavy.TooHeavy && !heavy.Flying && Math.Abs(heavy.Body.Position.Y - y0) < 0.1, $"weighs {heavy.Body.Mass / 1000:0.0} t, {heavy.Body.Bags.Sum(b => b.Volume):0} blocks of hot air can lift {heavy.MostLift / 1000:0.0} t"); double small = heavy.MostLift / heavy.Body.Bags.Sum(b => b.Volume); Clear();
            var s = Flyer(45, h.Surface, 0); yield return 1; Check("lift grows with the size of the bag", Math.Abs(s.MostLift / s.Body.Bags.Sum(b => b.Volume) / small - 1) < .02, $"{small:0.0} and {s.MostLift / s.Body.Bags.Sum(b => b.Volume):0.0} kg per block at most, {s.Body.Bags.Sum(b => b.Volume):0} blocks lift {s.MostLift / 1000:0.0} t");
            s.Climb = 1; yield return 10; double world = sapi.World.BlockAccessor.MapSizeY; Place(s.Body, new Vec3d(s.Body.Position.X, world - 62, s.Body.Position.Z)); double high = 0; for (int i = 0; i < 300; i++) { yield return .1; Keep(s); high = Math.Max(high, s.Body.Position.Y); }
            Check("warm air high up ends the climb below the top of the world", high < world - 14 && high > world - 60 && Math.Abs(s.Body.LinearVelocity.Y) < .8, $"world is {world:0} high, reached {high:0}, outside {s.Body.OutsideCelsius:0} degrees, still climbing {s.Body.LinearVelocity.Y:0.0}"); Clear();
        }

        // at an angle beside the shore: squaring up would push the bow into the rock
        IEnumerable<double> Beside()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Launch(40, 0, 7, out int built); yield return 1; s.Steer = 1; double t = 0;
            while (GameMath.Mod(Heading(s), 360) < 58 && t < 30) { yield return 0.05; t += 0.05; }
            s.Steer = 0; yield return 6; double hd = GameMath.Mod(Heading(s), 360);
            Place(s.Body, new Vec3d(s.Body.Position.X, s.Body.Position.Y, h.O.Z - 23 + 7.5 * Math.Sin(hd * GameMath.DEG2RAD) + 0.3)); yield return 1.5; var at = s.Body.Position.AsBlockPos;
            int rock = 0, rock2 = 0, back = 0; var min = at.AddCopy(-20, -4, -16); var max = at.AddCopy(20, 12, 20); int granite = h.Id("game:rock-granite");
            ba.WalkBlocks(min, max, (b, x, y, z) => { if (b.Id == granite) rock++; }); bool ok = yard.LayUp(null, s); yield return 0.5;
            ba.WalkBlocks(min, max, (b, x, y, z) => { if (b.Id == granite) rock2++; var c = b.Code?.ToString() ?? ""; if (c.StartsWith("game:log") || c.StartsWith("horizonshulls:") || c.StartsWith("game:chest")) back++; });
            Check("squares up beside the shore without touching it", ok && back == built && rock == rock2, $"heading was {hd:0}, laid up {ok}, {back}/{built} blocks back, shore blocks {rock} before and {rock2} after"); Clear();
        }

        // a chest, a fire, a wall built in flight: the game's own blocks work aboard and go wherever the ship goes
        static IInventory Hold(IBlockAccessor ba, BlockPos p) => (ba.GetBlockEntity(p) as IBlockEntityContainer)?.Inventory;
        static int Count(IInventory inv, string code) => inv?.Where(x => x.Itemstack?.Collectible.Code.ToString() == code).Sum(x => x.StackSize) ?? -1;
        ItemStack Stack(string code, int n) => sapi.World.GetItem(new AssetLocation(code)) is { } i ? new ItemStack(i, n) : new ItemStack(sapi.World.GetBlock(new AssetLocation(code)), n);
        int Loose(string part, Vec3d near, double r) => sapi.World.GetEntitiesAround(near, (float)r, (float)r, e => e is Vintagestory.API.Common.EntityItem i && i.Itemstack?.Collectible.Code.ToString().Contains(part) == true).Length;
        IEnumerable<double> Workshop()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface, 0); yield return 1; s.Climb = 1; yield return 12; s.Climb = 0; s.Throttle = .5; yield return 1;
            var id = s.Body.Id; BlockPos P(int x, int y, int z) => atlas.LivePos(id, x, y, z);
            var own = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest")); var chest = P(own.X, own.Y, own.Z);
            Check("the chest is there in flight, with what was in it", s.Flying && Count(Hold(ba, chest), "game:rope") == 7, $"{ba.GetBlock(chest).Code} with {Count(Hold(ba, chest), "game:rope")} of 7 rope, flying {s.Flying} at {V(s):0.0} blocks/s, {atlas.LivePos(id, 0, 0, 0)}");
            Hold(ba, chest)[3].Itemstack = Stack("game:ingot-copper", 9); Hold(ba, chest)[3].MarkDirty();

            // free deck beside the shaft: the capstan stands at the bow, five blocks before it
            var cap = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan")); BlockPos Deck(int x, int y, int z) => P(cap.X + x, cap.Y + y, cap.Z + z);
            double m0 = s.Body.Mass; int n0 = s.Body.BlockCount; var at = Deck(-2, 0, 1); var was = s.Body.LocalToWorld(new Vec3d(cap.X, cap.Y, cap.Z)); var v0 = s.Body.LinearVelocity.Clone();
            ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:rock-granite")).Id, at); yield return .1;
            var now = s.Body.LocalToWorld(new Vec3d(cap.X, cap.Y, cap.Z)); double jump = now.DistanceTo(was + v0 * .1);
            Check("a block placed in flight is part of the ship", s.Body.BlockCount == n0 + 1 && s.Body.Mass > m0 + 500 && s.Body.GetBlockCode(cap.X - 2, cap.Y, cap.Z + 1) == "game:rock-granite" && jump < .2, $"{s.Body.BlockCount - n0} block and {s.Body.Mass - m0:0} kg more, the ship jumped {jump:0.000}");
            var deck = s.Body.LocalToWorld(new Vec3d(cap.X - 1.5, cap.Y + .5, cap.Z + 1.5)); ba.BreakBlock(at, null); yield return .5;
            deck = s.Body.LocalToWorld(new Vec3d(cap.X - 1.5, cap.Y + .5, cap.Z + 1.5));
            int lost = ((IServerWorldAccessor)sapi.World).LoadedEntities.Values.Count(e => e.Pos.Dimension != 0 || e.Pos.Z > sapi.WorldManager.MapSizeZ);
            Check("broken off again it drops on the deck", s.Body.BlockCount == n0 && Math.Abs(s.Body.Mass - m0) < 1 && Loose("stone-granite", deck, 5) > 0 && lost == 0, $"{s.Body.BlockCount - n0} blocks, {s.Body.Mass - m0:0} kg, {Loose("stone-granite", deck, 5)} stones within 5 blocks of the spot, {lost} left where no ship is");

            var fire = Deck(-2, 0, -1); ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:firepit-cold")).Id, fire); yield return .1;
            var pit = ba.GetBlockEntity(fire) as Vintagestory.GameContent.BlockEntityFirepit; pit.Inventory[0].Itemstack = Stack("game:firewood", 6); pit.Inventory[1].Itemstack = Stack("game:bushmeat-raw", 1); pit.igniteFuel(); yield return 12;
            pit = ba.GetBlockEntity(fire) as Vintagestory.GameContent.BlockEntityFirepit;
            Check("a fire burns in flight", pit?.IsBurning == true && pit.furnaceTemperature > 150 && s.Body.GetBlockCode(cap.X - 2, cap.Y, cap.Z - 1) == "game:firepit-lit", $"{ba.GetBlock(fire).Code}, {pit?.furnaceTemperature:0} degrees, {pit?.Inventory[0].StackSize} of 6 wood left, meat at {pit?.InputStackTemp:0} degrees; aboard as {s.Body.GetBlockCode(cap.X - 2, cap.Y, cap.Z - 1)}");
            sapi.WorldManager.SaveGame.StoreData("hulls.fire", BitConverter.GetBytes(pit.furnaceTemperature)); s.Throttle = 0; yield return .5;
        }
        IEnumerable<double> Stowed()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface, 0); var other = Flyer(45, h.Surface, 60); yield return 2; var own = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest")); var chest = atlas.LivePos(s.Body.Id, own.X, own.Y, own.Z);
            Hold(ba, chest)[3].Itemstack = Stack("game:ingot-copper", 9); Hold(ba, chest)[3].MarkDirty(); var oc = other.Body.GetBlockPositions().First(p => other.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest")); var hold = atlas.LivePos(other.Body.Id, oc.X, oc.Y, oc.Z);
            Check("two ships do not share a hold", !hold.Equals(chest) && Count(Hold(ba, hold), "game:ingot-copper") == 0 && Count(Hold(ba, hold), "game:rope") == 7, $"{hold} and {chest}");
            // turned round and laid up, with something put in while afloat
            Hold(ba, hold)[5].Itemstack = Stack("game:ingot-tin", 5); Hold(ba, hold)[5].MarkDirty(); other.RaiseAnchor(); yield return 1; double y = other.Body.Position.Y;
            bool ok = yard.LayUp(null, other); yield return .5; int tin = 0, rope = 0, chests = 0;
            ba.WalkBlocks(new BlockPos(h.O.X + 20, h.Surface - 2, h.O.Z + 40, 0), new BlockPos(h.O.X + 70, h.Surface + 12, h.O.Z + 80, 0), (b, X, Y, Z) => { if (b.Code?.Path.StartsWith("chest") != true) return; chests++; var i = Hold(ba, new BlockPos(X, Y, Z, 0)); tin += Count(i, "game:ingot-tin"); rope += Count(i, "game:rope"); });
            Check("laid up, the chest has it all, once", ok && chests == 1 && tin == 5 && rope == 7 && ba.GetBlock(hold).Id == 0 && Hold(ba, hold) == null, $"laid up {ok}, {chests} chest, {tin} of 5 tin, {rope} of 7 rope; in the berth {ba.GetBlock(hold).Code}");
            Check("and nothing went into the other ship", Count(Hold(ba, chest), "game:rope") == 7 && Count(Hold(ba, chest), "game:ingot-copper") == 9 && Count(Hold(ba, chest), "game:ingot-tin") == 0, $"{Count(Hold(ba, chest), "game:rope")} rope, {Count(Hold(ba, chest), "game:ingot-copper")} copper");
        }
        IEnumerable<double> Reopened()
        {
            yield return 3; var ba = sapi.World.BlockAccessor; var b = atlas.GetAllBodies().FirstOrDefault(); if (b == null) { Check("the ship is still there after a restart", false, $"no ship"); yield break; }
            BlockPos Find(string code) => b.GetBlockPositions().Where(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith(code)).Select(p => atlas.LivePos(b.Id, p.X, p.Y, p.Z)).FirstOrDefault();
            var chest = Find("game:chest"); var pit = Find("game:firepit") is { } f ? ba.GetBlockEntity(f) as Vintagestory.GameContent.BlockEntityFirepit : null; float t0 = pit?.furnaceTemperature ?? 0; int wood = pit?.Inventory[0].StackSize ?? 0; yield return 5;
            Check("after a restart in flight the chest holds the same", Count(Hold(ba, chest), "game:rope") == 7 && Count(Hold(ba, chest), "game:ingot-copper") == 9, $"{Count(Hold(ba, chest), "game:rope")} of 7 rope, {Count(Hold(ba, chest), "game:ingot-copper")} of 9 copper, {atlas.GetAllBodies().Count} ship, {b.BlockCount} blocks");
            Check("and the fire burns on", pit?.IsBurning == true && pit.furnaceTemperature > 100, $"{t0:0} degrees then, {pit?.furnaceTemperature:0} now, {wood} wood then, {pit?.Inventory[0].StackSize} now, {BitConverter.ToSingle(sapi.WorldManager.SaveGame.GetData("hulls.fire"), 0):0} before the restart");
            Clear(); yield return 1; Check("a ship that is taken away leaves nothing running", ba.GetBlock(chest).Id == 0 && ba.GetBlockEntity(chest) == null, $"{ba.GetBlock(chest).Code}, {ba.GetChunkAtBlockPos(chest) == null}");
        }
        /// <summary>One of every kind of block that does something of its own, side by side aboard a ship under way.</summary>
        IEnumerable<double> Everything(bool ashore)
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface, ashore ? 0 : 60); yield return 1; s.Climb = 1; yield return 11; s.Climb = 0; s.DropAnchor(ba, 60); yield return 3;
            var id = s.Body.Id; var hp = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm")); int n0 = s.Body.BlockCount;
            var kinds = sapi.World.Blocks.Where(b => b?.Code != null && b.EntityClass != null && b.Code.Domain == "game" && !b.Code.Path.Contains("teleporter") && !b.Code.Path.Contains("translocator") && !b.Code.Path.Contains("spawner") && !b.EntityClass.Contains("Kiln") && !b.EntityClass.Contains("DynamicTree"))     // the last two know what they are only when a player places them
                .GroupBy(b => b.EntityClass).Select(g => g.First()).ToList();
            var placed = new List<(BlockPos Cell, Block Block)>(); var failed = new List<string>(); int k = 0;
            foreach (var block in kinds)
            {
                // six rows on a shelf over the stern, with room between them
                var cell = hp.AddCopy(-10 - k / 6 % 14 * 2, 1 + k / 84 * 4, -5 + k % 6 * 2); k++; var at = atlas.LivePos(id, cell.X, cell.Y, cell.Z);
                try { ba.SetBlock(h.Id("horizonshulls:planking-oak"), at.DownCopy()); ba.SetBlock(block.Id, at, new ItemStack(block)); placed.Add((cell, block)); } catch (Exception e) { failed.Add($"{block.EntityClass} {block.Code}: {e.GetType().Name} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"); }
                if (k % 10 == 0) yield return .05;
            }
            yield return 1; int aboard = placed.Count(p => s.Body.GetBlockCode(p.Cell.X, p.Cell.Y, p.Cell.Z) != null), live = placed.Count(p => ba.GetBlockEntity(atlas.LivePos(id, p.Cell.X, p.Cell.Y, p.Cell.Z)) != null);
            var none = placed.Where(p => ba.GetBlockEntity(atlas.LivePos(id, p.Cell.X, p.Cell.Y, p.Cell.Z)) == null).Select(p => p.Block.Code.Path + (s.Body.GetBlockCode(p.Cell.X, p.Cell.Y, p.Cell.Z) is { } c ? "" : " gone")).ToList();
            Check("every kind of working block stands aboard", failed.Count == 0 && live > 85, $"{kinds.Count} kinds, {aboard} aboard, {live} with their insides, {s.Body.BlockCount - n0} blocks more; without: {string.Join(", ", none.Take(30))}; failed: {string.Join(" | ", failed.Take(8))}");
            s.RaiseAnchor(); s.Throttle = .5; s.Steer = 1; Log($"ZOO READY"); if (!ashore) { while (atlas.GetBody(id) != null) yield return 1; yield break; }
            foreach (var w in Wait(s, 15)) yield return w; int still = placed.Count(p => ba.GetBlockEntity(atlas.LivePos(id, p.Cell.X, p.Cell.Y, p.Cell.Z)) != null); Check("and after fifteen seconds under way", still >= live - 6 && atlas.GetBody(id) != null, $"{still} of {live}: {string.Join(", ", placed.Where(p => ba.GetBlockEntity(atlas.LivePos(id, p.Cell.X, p.Cell.Y, p.Cell.Z)) == null).Select(p => p.Block.Code.Path).Except(none).Take(20))}");
            // and written down as for saving, and read back
            int n = s.Body.BlockCount; double m = s.Body.Mass; int data = placed.Count(p => s.Body.GetBlockEntityData(p.Cell.X, p.Cell.Y, p.Cell.Z) != null); Check("each can be written down", data >= still, $"{data} of {still}, {n} blocks, {m / 1000:0.0} t"); Clear(); yield return 1; Check("and all are gone with the ship", placed.All(p => ba.GetBlockEntity(new BlockPos(p.Cell.X, p.Cell.Y, p.Cell.Z, 0)) == null), $"");
        }
        IEnumerable<double> BeforeAloft() { Clear(); var s = Flyer(45, h.Surface, 0); yield return 1; s.Climb = 1; yield return 14; s.Climb = 0; yield return 8; Log($"BEFORE RESTART {s.Body.Position.Y:0.00}, bag {s.Celsius:0.0} degrees"); sapi.WorldManager.SaveGame.StoreData("hulls.aloft", BitConverter.GetBytes(s.Body.Position.Y)); }
        IEnumerable<double> Aloft()
        {
            yield return 4; double was = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.aloft"), 0); var b = atlas.GetAllBodies().FirstOrDefault(); var s = b == null ? null : yard.Get(b.Id);
            double y = b?.Position.Y ?? 0; Check("still in the air after a restart", s != null && s.Flying && Math.Abs(y - was) < 0.5, $"height {was:0.00} before, {y:0.00} after, bag {s?.Celsius:0.0} degrees"); if (s == null) yield break;
            s.Climb = 1; yield return 6; Check("and still flies", b.Position.Y - y > 4, $"up {b.Position.Y - y:0.0}");
        }

        // a bare plank raft beside the quay; the client robot puts the parts on by hand
        IEnumerable<double> Raft(IServerPlayer p)
        {
            var ba = sapi.World.BlockAccessor; int plank = h.Id("horizonshulls:planking-oak"), rope = h.Id("horizonshulls:rigging"), cloth = h.Id("horizonshulls:balloon-blue");
            for (int x = 3; x <= 10; x++) for (int z = -1; z <= 1; z++) { var q = At(x, -14 + z); ba.SetBlock(plank, q); ba.SetBlock(0, q, BlockLayersAccess.Fluid); }
            foreach (int x in new[] { 3, 10 }) foreach (int z in new[] { -1, 1 }) for (int y = 1; y <= 5; y++) ba.SetBlock(rope, At(x, -14 + z).AddCopy(0, y, 0));
            for (int x = 1; x <= 12; x++) for (int z = -2; z <= 2; z++) for (int y = 6; y <= 9; y++) { bool rim = x is 1 or 12 || Math.Abs(z) == 2 || y is 6 or 9; if (rim && !(y == 6 && x == 8 && z == 0)) ba.SetBlock(cloth, At(x, -14 + z).AddCopy(0, y, 0)); }
            var bar = p.InventoryManager.GetHotbarInventory(); string[] hand = { "horizonshulls:helm-north", "horizonshulls:burner", "horizonshulls:capstan", "horizonshulls:engine-north", "game:woodenaxle-ud", "horizonshulls:propeller-north" };
            for (int i = 0; i < hand.Length; i++) { bar[i].Itemstack = new ItemStack(sapi.World.GetBlock(new AssetLocation(hand[i])), 2); bar[i].MarkDirty(); }
            p.Entity.TeleportToDouble(h.O.X - 1.5, h.Surface + 1.1, h.O.Z - 13.5);
            Log($"RAFT READY"); yield return 0.1;
        }

        /// <summary>A ship that flies in circles by itself, and somebody aboard with a workshop in their bags.</summary>
        IEnumerable<double> Deck(IServerPlayer p)
        {
            Clear(); Calm(); var s = Flyer(45, h.Surface, 0); yield return 1; s.Climb = 1; yield return 11; s.Climb = 0; s.DropAnchor(sapi.World.BlockAccessor, 60); yield return 5;
            p.WorldData.CurrentGameMode = EnumGameMode.Survival; p.WorldData.FreeMove = p.WorldData.NoClip = false; p.BroadcastPlayerData(); var bar = p.InventoryManager.GetHotbarInventory(); int i = 0;
            foreach (var (code, n) in new[] { ("rock-granite", 4), ("chest-east", 2), ("drygrass", 4), ("firewood", 16), ("torch-basic-lit-up", 2), ("forge", 1), ("charcoal", 12), ("ingot-copper", 3), ("pickaxe-iron", 1), ("redmeat-raw", 4) }) { bar[i].Itemstack = Stack("game:" + code, n); bar[i++].MarkDirty(); }
            var bags = p.InventoryManager.GetOwnInventory("backpack"); bags[0].Itemstack = Stack("game:hunterbackpack", 1); bags[0].MarkDirty(); var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); var at = s.Body.LocalToWorld(new Vec3d(hp.X - 1.2, hp.Y + .1, hp.Z + .5));
            p.Entity.TeleportToDouble(at.X, at.Y, at.Z); yield return 4; s.RaiseAnchor(); s.Throttle = .5; s.Steer = 1; Log($"DECK READY"); while (atlas.GetBody(s.Body.Id) != null) yield return 1;
        }

        IEnumerable<double> Before()
        {
            Clear(); var s = Flyer(30, h.Surface, 0); yield return 2; s.Throttle = .5; yield return 4; s.Throttle = 0; yield return 6;
            Log($"BEFORE RESTART {s.Body.Id} {s.Body.BlockCount} {s.Body.Position.X:0.00}");
        }

        IEnumerable<double> Restarted()
        {
            yield return 1; var b = atlas.GetAllBodies().FirstOrDefault(); var s = b == null ? null : yard.Get(b.Id); if (s != null) s.Throttle = .5; var x = b?.Position.X ?? 0; yield return 7;
            Check("a saved ship still sails after a restart", s != null && b.Position.X - x > 3, $"{b?.Id} {b?.BlockCount} blocks, sailed {(b?.Position.X ?? 0) - x:0.0}");
        }
    }
}
