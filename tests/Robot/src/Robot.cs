using System;
using HarmonyLib;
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
    public sealed partial class Robot : ModSystem
    {
        public static IAtlasPhysicsApi Atlas; public static ICoreServerAPI Server; ICoreServerAPI sapi; IAtlasPhysicsApi atlas; ShipYard yard; Harbour h;
        IEnumerator<double> run; double wait, asked, waited; long since; const double G = 9.81;
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;
        public override double ExecuteOrder() => 1;
        void Log(FormattableString s) => sapi.Logger.Notification("[robot] " + FormattableString.Invariant(s));

        /// <summary>For the film: a landscape that is known, in a world that is new.</summary>
        public override void AssetsLoaded(ICoreAPI api) { if (api is ICoreServerAPI s && int.TryParse(Environment.GetEnvironmentVariable("FILM_SEED"), out int seed) && s.WorldManager.SaveGame is { } save && save.WorldName?.StartsWith("atlas-ship-test") == true && save.TotalGameSeconds < 60 * 60 * 24 * 400) { save.Seed = seed; s.Logger.Notification("[robot] film: seed " + save.Seed + ", play style " + save.PlayStyle); } }

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.World.FrameProfiler.PrintSlowTicks = true; api.World.FrameProfiler.PrintSlowTicksThreshold = 450;
            sapi = Server = api; Atlas = atlas = api.ObjectCache["atlasphysics.api"] as IAtlasPhysicsApi; yard = api.ModLoader.GetModSystem<ShipYard>(); h = api.ModLoader.GetModSystem<Harbour>();
            api.Event.RegisterGameTickListener(dt =>
            {
                if (run == null || (wait -= dt) > 0) return;
                long now = api.World.ElapsedMilliseconds; if (asked == 0) waited = 0; else waited += (now - since) / 1000.0;
                try { if (run.MoveNext()) { wait = run.Current; asked += Math.Max(.05, wait); since = api.World.ElapsedMilliseconds; } else { run = null; Log($"the checks waited {asked:0} s and the clock ran {waited:0} s meanwhile{(waited > asked * 1.3 && waited > 5 ? ": a slow server" : "")}"); asked = 0; Log($"DONE"); } }
                catch (Exception e) { sapi.Logger.Notification("[robot] FAIL exception " + e); run = null; Log($"DONE"); }
            }, 20);
            api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => api.Event.OnGetClimate += OurAir);          // after the game's own weather, so that ours counts
            if (Environment.GetEnvironmentVariable("HULLSROBOT_PLAYER") == "server") api.Event.PlayerNowPlaying += p => { int i = 0; var bar = p.InventoryManager.GetHotbarInventory(); foreach (var (code, n) in new[] { ("rock-granite", 4), ("ingot-copper", 3) }) { bar[i].Itemstack = Stack("game:" + code, n); bar[i++].MarkDirty(); } if (sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) is { } coil) { bar[i].Itemstack = new ItemStack(coil); bar[i].Itemstack.Attributes.SetDouble("blocks", 12); bar[i].MarkDirty(); } };
            // Two players fly in the same light breeze every time. What the weather happens to be would throw the ship against the jetty one day and not the next.
            if (Environment.GetEnvironmentVariable("HULLSROBOT_PLAYER") == "server") Blow(_ => new Vec3d(1.5, 0, .4));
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
                h.Prepare(() => (wait, asked, run) = (0, 0, (part switch
                {
                    "a" => Float(), "b" => Ground("shore", 10), "c" => Rebuild(), "d" => Before(), "e" => Ground("cliff", -14), "f" => Ram(), "g" => Sailing(), "h" => Fly(), "i" => Land(), "j" => Roof(), "k" => BeforeAloft(), "l" => Limits(), "m" => Beside(),
                    "ra" => Hanging(), "rb" => Mooring(), "rbb" => StillMoored(), "rc" => Draped(), "rd" => Balloon(), "re" => RopeCost(), "rf" => Strangers(), "rg" => OverTheRail(), "rh" => Tethered(), "ri" => Parting(), "rm" => Hauled(), "pk" => Parked(), "gr" => Meadow(), "tr" => Felled(), "trc" => CutUp(), "trw" => Afloat(), "trs" => OnSlopes(), "trn" => Counted(), "bld" => BuildingsBasics(), "bld50" => BuildingsHouses(), "bld15k" => BuildingsCastle(), "sl" => SlidesTests(), "wt" => WaterTests(), "wf" => WaterFaults(), "wtr" => BeforeWaterRestart(), "wtrb" => AfterWaterRestart(), "crewkg" => RiderWeightAndLayUp(), "hullshape" => HullShapeTests(), "cl" => Clothes(), "cvs" => ByTheCorners(), "chute" => SailAndParachute(), "mb" => MultiBalloonsAndBelts(), "mbr" => BeforeMultiBalloonRestart(), "mbrb" => AfterMultiBalloonRestart(), "hang" => Drapery(a.Caller.Player as IServerPlayer), "sew" => SewnOn(), "fill" => Launderette(a.Caller.Player as IServerPlayer), "cloth" => Dressed(a.Caller.Player as IServerPlayer), "rn" => RoomToHang(), "rk" => Rigging(), "wn" => Shafted(), "wr" => Rowed(), "wa" => MillAboard(), "ws" => Shredded(), "cv" => Boatyard(), "ad" => Woodworking(), "mh" => Headed(), "ml" => HeadedAshore(), "bl" => Struck(), "al" => Skies(), "oa" => Feel(), "kg" => Heavy(), "ly" => Lying(), "hz" => Hold(2, 90), "hz2" => Hold(3.5, 60), "co" => CourseText(), "tour" => Tour(), "dr0" => OldHinge(), "dr1" => Lowered(), "dr2" => Braking(), "dr3" => Crossing(), "dr7" => Unwinding(), "dr8" => Creeping(), "dr9" => Milled(), "dr10" => AirBridge(), "dr11" => BeforeAirRestart(), "dr11b" => AfterAirRestart(), "hb" => HarbourGate(), "hub" => Bladed(), "hub2" => Rotorcraft(), "hub3" => Helped(), "hub4" => Nacelles(), "hub5" => FromTheFrontPage(), "whirl" => Whirl(a.Caller.Player as IServerPlayer), "yaw" => Yaws(), "wing1" => Winged(), "wing2" => Glider(), "yaw2" => Slips(), "agl" => NearRocks(), "rl" => Relaunched(), "gate" => Gatehouse(), "dr4" => CutAndCost(), "dr5" => BeforeBridges(), "dr5b" => AfterBridges(), "dr6" => ByHand(), "rj" => Winching(), "na" => Walkers(false), "nb" => Walkers(true), "nc" => Rounds(), "nd" or "nd2" or "nd3" => Crowded(), "ne" => Boarding(), "bh" => BerthAndVoyage(), "bhr" => BeforeBerthRestart(), "bhrb" => AfterBerthRestart(), "norope" => StandaloneNoRope(), "noroper" => BeforeNoRopeRestart(), "noroperb" => AfterNoRopeRestart(), "pl" => Planned(), "lb" => LongBag(), "big1" => Bigger(30, 12, 1, 52000), "big2" => Bigger(44, 20, 2, 135000), "big3" => Bigger(64, 28, 3, 230000), "tower" => Tower(a.Caller.Player as IServerPlayer), "park" => Park(a.Caller.Player as IServerPlayer), "crew" => Crewed(a.Caller.Player as IServerPlayer),
                    "scout" => Scout(), "film" => Film(), "lg" => LetGo(), "anc" => Anchors(), "ancr" => BeforeAnchorRestart(), "ancrb" => AfterAnchorRestart(), "lft" => Lifting(), "frt" => Fronts(), "whose" => ForTwo(), "snk" => Sinking(), "snc" => Sinking(true), "own" => WhoseShip(), "ownh" => InSomebodysHarbour(), "ownv" => OwnerLeaves(), "ownr" => BeforeOwnerRestart(), "ownrb" => AfterOwnerRestart(), "lftr" => BeforeLiftingRestart(), "lftrb" => AfterLiftingRestart(), "spn" => SpanRealism(), "spnr" => BeforeSpanRestart(), "spnrb" => AfterSpanRestart(), "hzp" => HarpoonZipline(), "hzpr" => BeforeHarpoonRestart(), "hzprb" => AfterHarpoonRestart(), "btk" => BetterRopes(), "btkr" => BeforeBetterRopesRestart(), "btkrb" => AfterBetterRopesRestart(), "wv" => WaveTests(), "wng" => WingsFlightTests(), "wngr" => BeforeWingsRestart(), "wngrb" => AfterWingsRestart(), "sub" => SubmarineTests(), "subr" => BeforeSubmarineRestart(), "subrb" => AfterSubmarineRestart(), "dft" => DraftHarnessTests(), "dftr" => BeforeDraftRestart(), "dftrb" => AfterDraftRestart(), "alm" => AlarmTests(), "bcn" => BeaconTests(),
                    "hvh" => HoverHeadings(), "ov" => OverAir(false), "ovr" => OverAir(true), "ovw" => OverWater(), "tip" => Tipping(), "ovb" => OverBuilds(), "ovc" => OverCost(), "ovd" => OverDump(), "cgo" => CargoTests(), "cgor" => BeforeCargoRestart(), "cgorb" => AfterCargoRestart(), "voy" => VoyageSoakTests(), "voyr" => BeforeVoyageRestart(), "voyrb" => AfterVoyageRestart(), "dst" => Destinations(), "dsn" => NearStarts(), "dstr" => BeforeDestinationRestart(), "dstrb" => AfterDestinationRestart(), "base10k" => Base10kTests(), "crk" => LightRafts(), "vsl" => SlowVoyage(), "brch" => BreachTests(), "brchr" => BeforeBreachRestart(), "brchrb" => AfterBreachRestart(), "hl" => HeliTests(), "hls" => HeliShapes(), "lin" => LinesAndLand(), "vw" => VoyagesInWind(), "bhg" => RopedAtBerthOften(), "lif" => BerthsAndLand(), "impr" => BeforeOldWorld(), "imprb" => AfterOldWorld(), "hlb" => HeliBalanceTests(), "hlp" => HeliPerfTests(), "hlr" => BeforeHeliRestart(), "hlrb" => AfterHeliRestart(),
                    "n" => Laws(), "o" => Flood(), "p" => Gears(), "q" => Cost(), "x" => Look(), "r" => Moored(), "s" => Astride(), "t" => Workshop(), "u" => Stowed(), "v" => Everything(true), "zoo" => Everything(false), "stall" => Stall(), "gc" => Rubbish(), "idle" => Idle(), "land" => LandWaits(), "wood" => Woodlot(), "w" => Controls(), "w1" => FiveMinutes(), "trace" => Trace(), "fit" => Fit(), "y0" => Course(0), "y1" => Course(5), "y2" => Course(-5), "z0" => Hover(0, 0, 0), "z1" => Hover(2, 90, 0), "z2" => Hover(2.5, 0, 0), "z3" => Hover(4.5, 200, 0), "z4" => Hover(3.5, 60, .8), "z5" => Hover(.2, 200, 0, .5), "z6" => Hover(.7, 20, 0, 1), "z7" => Hover(.4, 90, .2, .3), "z8" => Hover(1.2, 150, .1), "z9" => Hover(.1, 120, 0, .5), "z10" => HoverTransitions(), "zp" => BeforePlaceRestart(), "zpb" => AfterPlaceRestart(), "aboard" => Reopened(), "show" => Show(), "aloft" => Aloft(), "restart" => Restarted(), "raft" => Raft(a.Caller.Player as IServerPlayer), "deck" => Deck(a.Caller.Player as IServerPlayer), _ => Float()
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
        /// <summary>The airship that lies in the harbour goes, so that there is room for another: its balloon is 44 blocks long.</summary>
        void Room()
        {
            if (roomy) return; roomy = true; var ba = sapi.World.BlockAccessor; void Empty(int x0, int x1, int y0, int y1, int z) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int k = -z; k <= z; k++) { var p = new BlockPos(h.O.X + x, h.Surface + y, h.O.Z + k, 0); var b = ba.GetBlock(p); if (b.Id != 0 && b.Code.Domain != "game" || b.Code?.Path is { } q && (q.StartsWith("woodenaxle") || q.StartsWith("angledgears") || q.StartsWith("chest"))) ba.SetBlock(0, p); } }
            Empty(2, 21, 0, 7, 3); Empty(-18, 41, 7, 36, 15);          // the balloon of the ship that lies in the harbour, to its very ends

        }
        static bool roomy;
        /// <summary>The balloon is warm already and just does not lift the ship yet, unless a test wants to see it heat up from cold.</summary>
        Ship Flyer(int x, int y, int z, double grow = 1, bool roped = false, bool cold = false)
        {
            Room(); var c = new BlockPos(h.O.X + x, y, h.O.Z + z, 0); h.Airship(c, grow, 0, roped);
            yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); s?.RaiseAnchor(); if (s != null && !cold) Warm(s, .97);
            return s;
        }
        /// <summary>The fire is kept lit: the air is as warm again as it takes to carry so much of her weight.</summary>
        void Stoke(Ship s, double share) { double volume = s.Bags.Sum(b => b.Volume); foreach (var b in s.Bags) b.AddHeat((share * s.Mass * b.Volume / volume - b.LiftKg) / Math.Max(.1, b.LiftPerDegreeKg) * b.JoulesPerDegree); }
        void Warm(Ship s, double share) { Run(8);          // a ship this light jumps out of the water like a cork when it is launched
             double volume = s.Bags.Sum(b => b.Volume); for (int k = 0; k < 30; k++) foreach (var b in s.Bags) b.AddHeat((share * s.Mass * b.Volume / volume - b.LiftKg) / Math.Max(.1, b.LiftPerDegreeKg) * b.JoulesPerDegree); }
        /// <summary>So many seconds pass, but not on the clock.</summary>
        IEnumerable<double> Go(Ship s, double sec) { for (double t = 0; t < sec; t += 2) { Run(Math.Min(2, sec - t), () => Keep(s)); if (t % 20 == 0) yield return .02; } }
        /// <summary>No wind, for checks where drifting would be in the way.</summary>
        void Calm() { Blow(_ => new Vec3d()); dynamic ws = sapi.ModLoader.Systems.First(m => m.GetType().Name == "WeatherSystemServer"); foreach (var sim in ws.weatherSimByMapRegion.Values) { sim.SetWindPattern("still", true); sim.TickEvery25ms(0.025f); } }
        void Clear() { foreach (var c in atlas.Cloths) atlas.RemoveCloth(c.Id); foreach (var r in atlas.Ropes) atlas.RemoveRope(r.Id); foreach (var b in atlas.GetAllBodies()) atlas.RemoveBody(b.Id); }
        /// <summary>Keeps a fast ship above the loaded part of the world without changing its movement.</summary>
        void Keep(Ship s) { if (s.Balloons.Count > 0) { Both(s); return; } var p = s.Body.Position; double x = p.X - h.O.X, z = p.Z - h.O.Z; if (x > 110) Place(s.Body, p.AddCopy(-80, 0, 0)); else if (x < 0) Place(s.Body, p.AddCopy(80, 0, 0)); if (z > 40) Place(s.Body, p.AddCopy(0, 0, -60)); else if (z < -40) Place(s.Body, p.AddCopy(0, 0, 60)); }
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
        // ---- wind made to measure, and time run by hand
        static System.Func<Vec3d, Vec3d> wind; static bool windHooked;
        static void OurWind(ref Vec3d __result, Vec3d __0) { if (wind != null) __result = wind(__0) * (1 / AtlasCore.Physics.Air.StiffWind); }
        /// <summary>From here on the wind is this, in blocks a second. None gives it back to the weather.</summary>
        void Blow(System.Func<Vec3d, Vec3d> w)
        {
            wind = w; if (windHooked) return; windHooked = true;
            new HarmonyLib.Harmony("hullsrobot.wind").Patch(HarmonyLib.AccessTools.Method(sapi.World.BlockAccessor.GetType(), "GetWindSpeedAt", new[] { typeof(Vec3d) }).GetDeclaredMember(), postfix: new HarmonyLib.HarmonyMethod(typeof(Robot), nameof(OurWind)));
        }
        /// <summary>How warm it is at sea level in the check world. It gets colder with every block up, as everywhere. A result must not hang on the season in which the world was made. HULLSROBOT_CELSIUS sets another one, "world" leaves it to the weather.</summary>
        static double? celsius = Environment.GetEnvironmentVariable("HULLSROBOT_CELSIUS") is { Length: > 0 } t ? double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double c) ? c : null : 20;
        void OurAir(ref ClimateCondition climate, BlockPos pos, EnumGetClimateMode mode, double totalDays)
        {
            if (climate != null && celsius is { } warm && mode == EnumGetClimateMode.NowValues) climate.Temperature = (float)(warm - AtlasCore.Physics.Air.Cooler * (pos.Y - sapi.World.SeaLevel));
        }
        double clock;
        void Run(double s, Action each = null)
        {
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < s * 20 - 1e-6; i++) { tick.Invoke(sys, new object[] { 0.05f }); clock += .05; each?.Invoke(); }
        }
        /// <summary>What a tick costs, in milliseconds: the cheapest of eight short stretches. Whatever else the computer has to do in between makes some of them dearer and none of them cheaper.</summary>
        double Cheapest(double s, Action each = null)
        {
            double best = double.MaxValue; int ticks = (int)Math.Round(s * 20 / 8);
            for (int i = 0; i < 8; i++) { var w = System.Diagnostics.Stopwatch.StartNew(); Run(ticks / 20.0, each); best = Math.Min(best, w.Elapsed.TotalMilliseconds / ticks); }
            return best;
        }
        static double Rms(List<double> d) => d.Count == 0 ? 99 : Math.Sqrt(d.Average(x => x * x));

        // controls that stay where they are left, with nobody at the helm
        IEnumerable<double> Controls()
        {
            Clear(); var ba = sapi.World.BlockAccessor; Blow(_ => new Vec3d(3, 0, 1)); var s = Flyer(45, h.Surface, 0); Run(3);
            s.Climb = 1; Run(.4); s.Climb = 0; Run(150, () => Keep(s)); double air = s.Height(ba);
            Check("a tap of Space is enough to lift off, to about three blocks", s.Flying && air > 2 && air < 6 && Math.Abs(s.Body.LinearVelocity.Y) < .15, $"{air:0.0} blocks up after two and a half minutes, moving {s.Body.LinearVelocity.Y:0.00}"); yield return .05;
            s.Climb = 1; Run(16, () => Keep(s)); s.Climb = 0; double y0 = s.Body.Position.Y, v0 = s.Body.LinearVelocity.Y, top = y0, dip = 0; int n = 0; Run(120, () => { Keep(s); double y = s.Body.Position.Y; top = Math.Max(top, y); dip = Math.Max(dip, top - y); if (tell && n++ % 60 == 0) Log($"L {n * .05:0} s: {y - y0:0.0} up, holds {s.HeldHeight + s.Keel - y0:0.0}, {s.Body.LinearVelocity.Y:0.00} a second, air {s.Celsius:0.0} of {s.NeedsCelsius:0.0}, outside {s.Body.OutsideCelsius:0.0}, lift {s.Lift:0} of {s.Body.Mass:0}, flame {s.Flame:0.00} vent {s.Vent:0.00}, burners {s.Bags.Count} bags"); });
            Check("letting go of Space levels off without falling back", dip < 2 && top - y0 < 26, $"was climbing {v0:0.0} blocks/s, ran on {top - y0:0.0} blocks, then fell back {dip:0.00}"); yield return .05;
            s.SetRudder(10 / 35.0); s.SetSteam(.4); double h0 = Heading(s); Run(60, () => Keep(s)); double held = s.Body.GetSignal("rudder") * 57.3;
            Check("the rudder is where it was left, a minute later with nobody at the helm", s.Helmsman == null && Math.Abs(held - 10) < .1 && s.Throttle == .4, $"rudder {held:0.0} degrees, steam {s.Throttle * 100:0}%, turned {Diff(Heading(s), h0):0}"); yield return .05;
            s.Trim = .5; Run(60, () => Keep(s)); double y2 = s.Body.Position.Y; Run(10, () => Keep(s)); double up = (s.Body.Position.Y - y2) / 10; s.Trim = -.5; Run(60, () => Keep(s)); y2 = s.Body.Position.Y; Run(10, () => Keep(s)); double down = (s.Body.Position.Y - y2) / 10;
            Check("climb trim climbs and sinks steadily with no key held", Math.Abs(up - .5) < .08 && Math.Abs(down + .5) < .08, $"{up:0.00} and {down:0.00} blocks/s"); yield return .05;
            s.Trim = -1; double w = 0, touch = 0; while (s.Flying && w < 300) { double vy = s.Body.LinearVelocity.Y; Run(.5, () => Keep(s)); w += .5; if (s.Flying) touch = vy; if ((int)(w * 2) % 40 == 0) yield return .05; } s.Trim = s.Flying ? s.Trim : s.Trim;
            Check("sinking steadily lands it and puts the burner out", !s.Flying && s.Trim == 0 && s.Flame == 0, $"down after {w:0} s, flying {s.Flying}, trim {s.Trim:0.0}"); Blow(null); Clear();
        }

        // five minutes with crates set down and taken away and somebody heavy walking up and down
        IEnumerable<double> FiveMinutes()
        {
            Clear(); Blow(_ => new Vec3d(3, 0, 1)); var s = Flyer(45, h.Surface, 0); Up(s, 12); yield return .05;
            double Keel() => s.Body.Position.Y - s.Keel; double y1 = s.HeldHeight, off = 0, t = 0; int crates = 0; var free = new List<BlockPos>();
            foreach (var p in s.Body.GetBlockPositions()) if (s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("plywood") && s.Body.GetBlockCode(p.X, p.Y + 1, p.Z) == null) free.Add(p.UpCopy());
            for (int i = 0; i < 30; i++)
            {
                var p = free[i * 7 % free.Count]; if (i % 4 == 3) { s.Body.SetBlock(p.X, p.Y, p.Z, null); } else { s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:plywood-oak"); crates++; }
                Run(10, () => { Keep(s); t += .05; var at = s.Body.LocalToWorld(new Vec3d(s.Body.LocalCenterOfMass.X + 6 * Math.Sin(t * .4), 1, s.Body.LocalCenterOfMass.Z)); s.Body.AddForce(new Vec3d(0, -80 * 9.81, 0), at); double o = Math.Abs(Keel() - y1); if (i < 5 && (int)(t * 20 + .5) % 40 == 1) Log($"crate {i} at {p}, {t:0.0} s: {Keel() - y1:0.00}, held {s.HeldHeight - y1:0.00}, {s.Body.LinearVelocity.Y:0.00} a second, lift {s.Lift / 1000:0.00} of {s.Body.Mass / 1000:0.00}, {s.Celsius:0.0} C, keel {s.Keel:0.00}, flame {s.Flame:0.00} vent {s.Vent:0.00}"); off = Math.Max(off, o); });
                if (i % 5 == 4) { Log($"{i + 1} crates: {off:0.00} off at most, now {Keel() - y1:0.00}, {s.Body.LinearVelocity.Y:0.00} a second, lift {s.Lift / 1000:0.0} of {s.Body.Mass / 1000:0.0}, tilt {Tilt(s.Body):0.0}"); yield return .05; }
            }
            Check("keeps its height for five minutes while crates come and go and people walk", off < 1 && !double.IsNaN(y1), $"never more than {off:0.00} blocks off, {crates} boxes of 10 kg, {s.Body.Mass / 1000:0.0} t");
            Blow(null); Clear();
        }
        IEnumerable<double> Trace()
        {
            Clear(); Blow(_ => new Vec3d(3, 0, 1)); var s = Flyer(45, h.Surface, 0); Up(s, 12); double y0 = s.Body.Position.Y;
            for (int i = 0; i < 60; i++) { Run(.5, () => Keep(s)); Log($"{(i + 1) * .5:0.0} s: {s.Body.Position.Y - y0:0.00} of {s.HeldHeight + s.Keel - y0:0.00}, {s.Body.LinearVelocity.Y:0.00} a second, lift {s.Lift / 1000:0.0} of {s.Body.Mass / 1000:0.0}, flame {s.Flame:0.00} vent {s.Vent:0.00}, {s.Celsius:0.0} C, {s.Body.OutsideCelsius:0.00} outside, tilt {Tilt(s.Body):0.0}, y {s.Body.Position.Y:0.0}"); yield return .02; }
        }

        // which way the ship wants to turn by itself, and how much rudder it takes to stop that
        IEnumerable<double> Yaws()
        {
            foreach (double bag in new[] { -.6, -1.0, -1.4 })
            {
                Clear(); Blow(_ => new Vec3d()); HullsHarbour.Harbour.BagMiddle = bag; var s = Flyer(45, h.Surface, 0); Up(s, 12); var hang = Pitch(s); s.SetSteam(.6); Run(60, () => Keep(s)); s.Man.Hold(Holds.Heading); double to = s.Man.Heading.Value * 57.29578; Run(60, () => Keep(s)); double steer = 0, slip = 0, roll = 0, nose = 0; int n = 0;
                Run(40, () => { Keep(s); n++; steer += s.Steer; var v = s.Body.LinearVelocity; slip += Diff(Math.Atan2(-v.Z, v.X) * 57.3, Heading(s)); roll += Math.Asin(Up(s.Body, 0, 0, 1)) * 57.3; nose += Pitch(s); }); double fast = s.Airspeed, power = s.TurnPower, flow = s.RudderFlow; yield return .02;
                // let go: rudder straight, a little push
                s.Man.Release(Holds.Heading); s.SetRudder(0); var tale = new List<string>(); s.Body.AngularVelocity = new Vec3d(0, .02, 0); double h0 = Heading(s); for (int i = 0; i < 20; i++) { Run(3, () => Keep(s)); tale.Add($"{Diff(Heading(s), h0):0}"); }
                Log($"bag at {bag}: hangs {hang:0.0} nose up, at {fast:0.0} through the air nose {nose / n:0.0}, roll {roll / n:0.0}, slips {slip / n:0.0} degrees, rudder {steer / n * 35:0.0}, rudder power {power:0.0000}, stream {flow:0.0}; weight at {s.Body.LocalCenterOfMass:0.00}, bag at {s.Bags[0].LocalCentre:0.00}, drag {s.Drag:0}; let go, heading every 3 s: {string.Join(" ", tale)}"); yield return .02;
            }
            HullsHarbour.Harbour.BagMiddle = -1; Clear();
        }

        IEnumerable<double> Slips()
        {
            Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface, 0); Up(s, 12); Blow(_ => new Vec3d(0, 0, 5)); s.SetSteam(.6); var tale = new List<string>();
            for (int k = 0; k < 48; k++) { if (k == 18) s.Man.Hold(Holds.Heading); Run(5, () => Keep(s)); var v = s.Body.LinearVelocity - s.Body.Wind; tale.Add($"{(k + 1) * 5}s head {Heading(s):0} slip {Diff(Math.Atan2(-v.Z, v.X) * 57.3, Heading(s)):0} air {s.Airspeed:0.0} rudder {s.Steer * 35:0} nose {Pitch(s):0} roll {Math.Asin(Up(s.Body, 0, 0, 1)) * 57.3:0} at {s.Body.Position.X - h.O.X:0},{s.Height(sapi.World.BlockAccessor):0},{s.Body.Position.Z - h.O.Z:0} drag {s.Drag:0} thrust {s.Thrust:0} flow {s.RudderFlow:0.0} ground {s.Body.OnGround}"); if (k % 8 == 0) yield return .02; }
            for (int k = 0; k < 48; k += 6) Log($"{string.Join(" | ", tale.Skip(k).Take(6))}"); Clear();
        }

        // the clockwork: heading and speed in a side wind
        IEnumerable<double> Course(double side)
        {
            {
                Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface, 0); Up(s, 12); Blow(_ => new Vec3d(0, 0, side)); s.SetSteam(.6); Run(90, () => Keep(s)); yield return .05;
                s.Man.Hold(Holds.Heading); double to = s.Man.Heading.Value * 57.29578; Run(90, () => Keep(s)); var off = new List<double>(); double worst = 0; Run(60, () => { Keep(s); double d = Diff(Heading(s), to); off.Add(d); worst = Math.Max(worst, Math.Abs(d)); });
                Check($"holds a heading, wind {side:0} blocks/s from the side", worst < 2 && s.Man.On == Holds.Heading, $"at most {worst:0.0} degrees off in a minute, usually {Rms(off):0.0}, rudder {s.Steer * 35:0}, {s.Airspeed:0.0} through the air, {s.Speed:0.0} ahead"); yield return .05;
                // a new course, a quarter turn away
                s.Man.Heading = Ship.Wrap(s.Man.Heading.Value + Math.PI / 2); to += 90; double most = 0, t = 0, there = 0; Run(150, () => { Keep(s); t += .05; double d = Diff(Heading(s), to); most = Math.Max(most, d); if (Math.Abs(d) > 3) there = t; });
                Check($"and comes round to a new one without overshooting", there < 90 && most < 3, $"within 3 degrees after {there:0.0} s, {most:0.0} degrees too far at most"); yield return .05;
                double was = s.Airspeed; s.SetSteam(.3); Run(60, () => Keep(s)); double slow = s.Airspeed; s.Man.Hold(Holds.Speed); s.Man.Speed = 4; Run(120, () => Keep(s)); double lo = 99, hi = -99; Run(30, () => { Keep(s); lo = Math.Min(lo, s.Airspeed); hi = Math.Max(hi, s.Airspeed); });
                Check("holds a speed through the air", lo > 3.7 && hi < 4.3 && s.Man.On == (Holds.Heading | Holds.Speed), $"from {slow:0.0} to between {lo:0.0} and {hi:0.0} blocks/s, steam {s.Throttle * 100:0}%"); yield return .05;
                var ended = s.SetRudder(.1); Check("a hand on the wheel ends only the heading", ended == Holds.Heading && s.Man.On == Holds.Speed, $"ended {ended}, still on {s.Man.On}");
                if (side == 5) { s.Man.Speed = 30; Run(120, () => Keep(s)); Check("says when it cannot", s.Man.Failing == Holds.Speed, $"asked for 30 blocks/s, gets {s.Airspeed:0.0}, failing {s.Man.Failing}"); }
            }
            Blow(null); Clear();
        }

        // staying over one spot
        IEnumerable<double> Fit()
        {
            Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface, 0); Up(s, 12); yield return .05;
            Log($"mass {s.Body.Mass:0} yaw inertia {((AtlasCore.Physics.SubGridBody)s.Body).InertiaDiag.Y:0} air {s.Body.AirDensity:0} heading {Heading(s):0}");
            foreach (var (vx, vz) in new[] { (.2, 0.0), (.5, 0), (1, 0), (2, 0), (-1, 0), (0, .2), (0, .5), (0, 1), (0, 2), (.5, .5), (1, 1) })
            { s.Body.LinearVelocity = new Vec3d(vx, 0, vz); s.Body.AngularVelocity = new Vec3d(); Run(.05); double w = s.Body.AngularVelocity.Y; Log($"v ({vx},{vz}) drag/mass ({s.Body.Drag.X / s.Body.Mass:0.0000},{s.Body.Drag.Z / s.Body.Mass:0.0000}) turning after .05 s {w:0.00000}"); }
            foreach (double w0 in new[] { .02, .05, .1, .2 }) { s.Body.LinearVelocity = new Vec3d(); s.Body.AngularVelocity = new Vec3d(0, w0, 0); Run(.5); Log($"turning {w0} after .5 s {s.Body.AngularVelocity.Y:0.0000}"); }
            Blow(null); Clear();
        }
        /// <summary>HULLSROBOT_TRACE=1 writes down every second of a hover, to compare the ship with the model in tools/station.py.</summary>
        static readonly bool tell = Environment.GetEnvironmentVariable("HULLSROBOT_TRACE") == "1";
        static string State(Ship s, Vec3d spot, double t) => FormattableString.Invariant($"T {t:0} {s.Body.Position.X - spot.X:0.000} {s.Body.Position.Z - spot.Z:0.000} {s.Body.LinearVelocity.X:0.0000} {s.Body.LinearVelocity.Z:0.0000} {s.Bearing:0.0000} {s.Turning:0.00000} {s.Throttle:0.000} {s.Thrust / s.Moves:0.00000} {s.MostThrust / s.Moves:0.00000} {s.Steer:0.000} {s.RudderFlow:0.000} {s.TurnPower:0.000000} {s.Body.Wind.X:0.000} {s.Body.Wind.Z:0.000} {Pitch(s):0.00}");
        IEnumerable<double> Hover(double speed, double from, double gust, double adrift = 0)
        {
            {
                Clear(); clock = 0; Blow(_ => { double v = speed + gust * Math.Sin(clock * .35), a = (from + gust * 12 * Math.Sin(clock * .1)) * GameMath.DEG2RAD; return new Vec3d(v * Math.Cos(a), 0, v * Math.Sin(a)); });
                double near = speed > 1.1 ? 12 : 18;          // without a wind to lean on a few blocks are near enough
                var s = Flyer(45, h.Surface, 0); Up(s, 12); yield return .05;
                if (adrift > 0) { s.SetRudder(-.3); s.Body.LinearVelocity = new Vec3d(adrift * .6, 0, adrift * .8); }
                s.Man.Hold(Holds.Place); var spot = s.Man.Place.Clone(); double far = 0, settled = 0, t = 0; double Off() => Math.Sqrt(Math.Pow(s.Body.Position.X - spot.X, 2) + Math.Pow(s.Body.Position.Z - spot.Z, 2));
                var log = new List<string>(); for (int i = 0; i < 600; i++) { Run(1); t++; if (tell) Log($"{State(s, spot, t)}"); far = Math.Max(far, Off()); if (Off() > near) settled = t; if (i % 60 == 59) log.Add(FormattableString.Invariant($"{Off():0.0}{(adrift > 0 ? $" ({s.Body.Position.X - spot.X:0.0},{s.Body.Position.Z - spot.Z:0.0} at {s.Speed:0.00} heading {Heading(s):0} steam {s.Throttle * 100:0} rudder {s.Steer * 35:0})" : "")}")); if (i % 15 == 0) yield return .05; }
                var off = new List<double>(); double worst = 0; for (int i = 0; i < 120; i++) { Run(1, () => { double d = Off(); off.Add(d); worst = Math.Max(worst, d); }); if (i % 15 == 0) yield return .05; }
                Check($"stays over one spot, wind {speed:0.0} from {from:0}{(gust > 0 ? " with gusts" : "")}", worst < near && s.Man.On == Holds.Place, $"swung out {far:0.0} blocks while turning into the wind, back after {settled:0} s, then at most {worst:0.00} off in 2 minutes, usually {Rms(off):0.00}; steam {s.Throttle * 100:0}%, rudder {s.Steer * 35:0}, every minute: {string.Join(" ", log)}");
            }
            Blow(null); Clear();
        }
        /// <summary>The wind carries her along while she comes round into it. After four minutes she has to be back, whichever way she lay.</summary>
        IEnumerable<double> HoverHeadings()
        {
            Clear(); Calm(); var s = Flyer(45, h.Surface, 0); Up(s, 16); yield return .05;
            foreach (double blow in new[] { 2.24, 4 }) foreach (int bow in new[] { 0, 60, 120, 180, 240, 300 })
            {
                s.Man.Release(Holds.Heading | Holds.Speed | Holds.Place); s.SetRudder(0); s.Throttle = 0; Blow(_ => new Vec3d()); s.Body.SetPose(new Vec3d(h.O.X + 45, h.Surface + 16 + s.Keel, h.O.Z), s.Trip.UprightQuat(bow * GameMath.DEG2RAD)); Here(s); Run(1); Blow(_ => new Vec3d(blow * .894, 0, blow * .447));
                s.Man.Hold(Holds.Place); var spot = s.Man.Place.Clone(); double far = 0, end = 0; var log = new List<string>(); double Off() => Math.Sqrt(Math.Pow(s.Body.Position.X - spot.X, 2) + Math.Pow(s.Body.Position.Z - spot.Z, 2));
                for (int i = 0; i < 240; i++) { Run(1); far = Math.Max(far, Off()); if (i >= 200) end = Math.Max(end, Off()); if (i % 20 == 19) log.Add(FormattableString.Invariant($"{Off():0}({Ship.Wrap(Math.Atan2(.447, -.894) - s.Bearing) * GameMath.RAD2DEG:0} {s.Throttle * 100:0}% {s.Steer * 35:0})")); if (i % 20 == 0) yield return .02; }
                Check(FormattableString.Invariant($"holds her place from a bow {bow} in a wind of {blow}"), far < 170 && end < 25, $"swung out {far:0.0}, at the end {end:0.0}; every 20 s (off the wind, steam, rudder): {string.Join(" ", log)}");
            }
            Blow(null); Clear();
        }
        /// <summary>Covers dynamic windy/calm boundary crossings (0.8 / 1.0 m/s), Failing alarm & recovery, and Recall NaN resilience (#35).</summary>
        IEnumerable<double> HoverTransitions()
        {
            Clear(); clock = 0;
            // Phase 1: calm -> windy (across 1.0, 140 deg reversal) -> calm (across 0.8), shifting direction.
            Blow(_ =>
            {
                if (clock < 150) return new Vec3d(0.3, 0, 0.1);
                if (clock < 600) return new Vec3d(1.6, 0, 1.4);     // ~2.13 m/s (windy = true)
                return new Vec3d(-0.2, 0, 0.1);                      // ~0.22 m/s (windy = false)
            });
            var s = Flyer(45, h.Surface, 0); Up(s, 12); yield return .05;
            s.Man.Hold(Holds.Place); var spot = s.Man.Place.Clone();
            double Off() => Math.Sqrt(Math.Pow(s.Body.Position.X - spot.X, 2) + Math.Pow(s.Body.Position.Z - spot.Z, 2));
            bool nan = false;
            for (int i = 0; i < 780; i++)
            {
                Run(1);
                if (!double.IsFinite(s.Steer) || !double.IsFinite(s.Throttle) || !double.IsFinite(s.Body.Position.X)) nan = true;
                if (i % 30 == 0) yield return .02;
            }
            double worstCalm = 0;
            for (int i = 0; i < 60; i++) { Run(1, () => worstCalm = Math.Max(worstCalm, Off())); if (i % 20 == 0) yield return .02; }
            Check("crosses calm -> windy -> calm cleanly without NaN or stuck state", !nan && worstCalm < 14 && s.Man.On == Holds.Place && s.Man.Failing == Holds.None, $"worst after return to calm {worstCalm:0.00}, failing {s.Man.Failing}, steam {s.Throttle * 100:0}%");

            // Phase 2: unholdable gale triggers Failing == Holds.Place, then calms to moderate breeze and recovers cleanly.
            Blow(_ => new Vec3d(9.5, 0, 0));
            for (int i = 0; i < 110; i++) { Run(1); if (i % 30 == 0) yield return .02; }
            var galeFail = s.Man.Failing; double galeOff = Off();
            Check("flags Failing == Holds.Place in an unholdable gale", galeFail == Holds.Place && galeOff > 15, $"off {galeOff:0.0}, failing {galeFail}");
            Blow(_ => new Vec3d(2.0, 0, 0));
            for (int i = 0; i < 420; i++) { Run(1); if (i % 30 == 0) yield return .02; }
            double recOff = Off();
            Check("recovers to station and clears Failing once gale subsides", recOff < 12 && s.Man.Failing == Holds.None, $"off {recOff:0.00}, failing {s.Man.Failing}");

            // Phase 3: Recall finite-guard rejects malformed NaN in n[7].
            var recallM = typeof(Ship).GetMethod("Recall", BindingFlags.Instance | BindingFlags.NonPublic);
            s.Man.Release(Holds.Place);
            recallM.Invoke(s, new object[] { "NaN;0.2;1.5;12;NaN;NaN;100;NaN" });
            double trimHi = s.Trim;
            recallM.Invoke(s, new object[] { "NaN;0.2;-1.5;12;NaN;NaN;100;NaN" });
            Check("Recall rejects partial NaN Place, sanitizes Steer, and preserves +-1.5 Trim", s.Man.Place == null && double.IsFinite(s.Steer) && s.Steer == 0 && Math.Abs(trimHi - 1.5) < 1e-6 && Math.Abs(s.Trim + 1.5) < 1e-6, $"place={s.Man.Place}, steer={s.Steer}, trimHi={trimHi}, trimLo={s.Trim}");

            Blow(null); Clear();
        }
        IEnumerable<double> BeforePlaceRestart()
        {
            Clear(); Blow(_ => new Vec3d(2.0, 0, 0));
            var s = Flyer(45, h.Surface, 0); yield return .5; Up(s, 12);
            s.Man.Hold(Holds.Place); var spot = s.Man.Place.Clone();
            Run(15);
            sapi.WorldManager.SaveGame.StoreData("hulls.placex", BitConverter.GetBytes(spot.X));
            sapi.WorldManager.SaveGame.StoreData("hulls.placez", BitConverter.GetBytes(spot.Z));
            Log($"BEFORE PLACE RESTART spot ({spot.X:0.00},{spot.Z:0.00}), on {s.Man.On}");
            yield return .1;
        }
        IEnumerable<double> AfterPlaceRestart()
        {
            Blow(_ => new Vec3d(2.0, 0, 0)); yield return 2;
            double sx = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.placex"), 0);
            double sz = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.placez"), 0);
            var b = atlas.GetAllBodies().FirstOrDefault(); var s = b == null ? null : yard.Get(b.Id);
            bool okRestore = s != null && s.Man.On == Holds.Place && s.Man.Place != null && Math.Abs(s.Man.Place.X - sx) < .05 && Math.Abs(s.Man.Place.Z - sz) < .05;
            Check("Holds.Place survives server restart", okRestore, $"on {s?.Man.On}, place ({s?.Man.Place?.X:0.00},{s?.Man.Place?.Z:0.00}) was ({sx:0.00},{sz:0.00})");
            if (s != null && s.Man.Place != null)
            {
                double worst = 0;
                for (int i = 0; i < 360; i++) { Run(1); if (i >= 300) worst = Math.Max(worst, Math.Sqrt(Math.Pow(s.Body.Position.X - sx, 2) + Math.Pow(s.Body.Position.Z - sz, 2))); if (i % 30 == 0) yield return .02; }
                Check("keeps station after restart", worst < 12 && s.Man.Failing == Holds.None, $"worst {worst:0.00}, failing {s.Man.Failing}");
            }
            Blow(null); Clear();
        }
        IEnumerable<double> Moored()
        {
            Clear(); Room(); Blow(_ => new Vec3d(3, 0, 0)); var c = At(45, 0); h.Airship(c); yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); var p0 = s.Body.Position.Clone(); double far = 0; for (int i = 0; i < 1200; i++) { Run(.1); if (i % 100 == 0) yield return .02; far = Math.Max(far, s.Body.Position.DistanceTo(p0)); }
            Check("a launched ship lies at anchor", s.Anchored && far < 14 && V(s) < .6, $"wind {s.WindSpeed:0.0} blocks/s, went {far:0.0} blocks at most, {V(s):0.00} blocks/s after two minutes"); Clear();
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
            var up = Flyer(x, h.Surface, 0); yield return .5; Up(up, 12);
            for (int i = 0; i < 200 && up.Body.LinearVelocity.X > .7; i++) { up.Throttle = -.25; Run(.5); } up.Throttle = 0;
            Check("in the air it stays a ship", !yard.LayUp(null, up), $"{up.Height(ba):0.0} up, flying {up.Flying}, on the ground {up.Body.OnGround}, {up.Speed:0.0} blocks/s");
            Clear(); foreach (int d in new[] { -5, 5 }) for (int z = -3; z <= 3; z++) for (int y = h.Surface - 3; y <= h.Surface + 4; y++) ba.SetBlock(stone, At(x + d, z).UpCopy(y - h.Surface));
            var s = Flyer(x, h.Surface + 5, 0, cold: true); yield return 10; double high = s.Height(ba), tilt = Tilt(s.Body); int had = s.Body.BlockCount; bool ground = s.Body.OnGround, flying = s.Flying;
            int others = 0; ba.WalkBlocks(new BlockPos(h.O.X + x - 30, h.Surface + 1, h.O.Z - 20, 0), new BlockPos(h.O.X + x + 30, h.Surface + 44, h.O.Z + 20, 0), (b, _, _, _) => { if (b.Id != 0 && b.Id != stone) others++; });
            bool ok = yard.LayUp(null, s); yield return 1; int back = -others;
            ba.WalkBlocks(new BlockPos(h.O.X + x - 30, h.Surface + 1, h.O.Z - 20, 0), new BlockPos(h.O.X + x + 30, h.Surface + 44, h.O.Z + 20, 0), (b, _, _, _) => { if (b.Id != 0 && b.Id != stone) back++; });
            Check("set down on two piers it turns back into blocks", high > 1.5 && ok && back == had, $"middle {high:0.0} above the water, tilt {tilt:0.0}, on the ground {ground}, flying {flying}, laid up {ok}, {back}/{had} blocks back");
        }
        string Water(Ship s) { double w = 0; var map = s.Body.GetType().GetProperty("Map") ?? (object)null; return FormattableString.Invariant($"water surface {h.Surface + 7 / 8.0 - s.Body.LocalToWorld(new Vec3d(-5, -1, .5)).Y:0.00} blocks above the underside of the hull"); }
        static double Inside(ISubGridBody b) { var m = b.GetType().GetField("Map", (BindingFlags)52)?.GetValue(b) ?? b.GetType().GetProperty("Map", (BindingFlags)52).GetValue(b); double w = 0; foreach (var x in (System.Collections.IEnumerable)m.GetType().GetField("Basins").GetValue(m)) w += (double)x.GetType().GetField("Water").GetValue(x); return w; }

        // what nature does by itself, against numbers worked out by hand
        IEnumerable<double> Laws()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor;
            // stepping the engine by hand gives exact times
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", BindingFlags.NonPublic | BindingFlags.Instance);
            void Steps(double s) { for (int i = 0; i < s * 20 - 1e-6; i++) tick.Invoke(sys, new object[] { 0.05f }); }
            Clear();
            var s = Flyer(45, h.Surface, 0, cold: true); Steps(40); var bag = s.Body.Bags[0]; double cold = bag.Outside;
            // the weather may cool the air a little within these seconds, and the bag follows more slowly: that much lift is real
            double lag = Math.Abs(bag.Celsius - bag.Outside);
            Check("a cold balloon lifts next to nothing", lag < .5 && bag.LiftKg < 1 + 1.1 * bag.LiftPerDegreeKg * lag && s.Body.SubmergedBlocks * 1000 > s.Body.Mass * .98, $"{bag.Volume:0} blocks of air at {bag.Celsius:0.00} degrees, {bag.Outside:0.00} outside, lift {bag.LiftKg:0} of the ship's {s.Body.Mass:0} kg");
            s.Climb = 1; double time = 0; while (!(s.Flying && s.Height(ba) > 3) && time < 400) { Steps(.1); time += .1; }
            double heat = bag.Celsius - cold, dens = 101325 * Math.Exp(-(s.Body.Position.Y - sapi.World.SeaLevel) * 25 / 8400) / 287.05, book = bag.Volume * (dens / (bag.Outside + 273.15) - dens / (bag.Celsius + 273.15));
            Check("lift is that of hot air", Math.Abs(book - bag.LiftKg) < book * .01 && bag.LiftKg > s.Body.Mass * .95, $"three blocks up after {time:0.0}s with {bag.Celsius:0} degrees: lift {bag.LiftKg:0} kg, by hand {book:0} kg, ship {s.Body.Mass:0} kg");
            Steps(8); s.Climb = 0; for (int i = 0; i < 100; i++) { Steps(1); Keep(s); } double vy = s.Body.LinearVelocity.Y;
            Check("hanging still, lift equals weight", Math.Abs(bag.LiftKg / s.Body.Mass - 1) < .02 && Math.Abs(vy) < .15, $"lift {bag.LiftKg:0} kg, weight {s.Body.Mass:0} kg, moving {vy:0.00} up or down, tilt {Tilt(s.Body):0.0}");
            // full ahead, no help from anything but the propeller
            s.Body.LinearVelocity = new Vec3d(); s.Throttle = 1; double top = 0, m = s.Body.Mass; var log = new List<string>();
            for (int i = 0; i < 260; i++) { double a0 = s.Speed; Steps(1); Keep(s); if (i % 40 == 0) log.Add(FormattableString.Invariant($"{s.Speed:0.0} ({s.Thrust:0}/{s.Drag:0} N)")); top = Math.Max(top, s.Speed); }
            Check("top speed is where drag has grown as big as thrust", Math.Abs(s.Thrust - s.Drag) < s.Thrust * .06 && s.Speed > 4, $"speed (thrust/drag) every 40 s: {string.Join(", ", log)}; now {s.Speed:0.0} blocks/s, thrust {s.Thrust / 1000:0.0} kN, drag {s.Drag / 1000:0.0} kN, shaft {s.ShaftSpeed * 60 / 6.283:0} a minute, nose {Pitch(s):0.0} degrees up, wind {s.WindSpeed:0.0} along {s.WindAlong:0.0}, height {s.Height(ba):0}");
            s.Throttle = 0; double v1 = s.Speed; Steps(2); double v2 = s.Speed; for (int i = 0; i < 78; i++) { Steps(1); Keep(s); }
            Check("without power it coasts and slows down by drag alone", v2 > v1 * .9 && s.Speed < v1 * .75 && s.Speed > v1 * .3, $"{v1:0.0}, after 2 s {v2:0.0}, after 80 s {s.Speed:0.0} blocks/s, wind {s.WindSpeed:0.0} along {s.WindAlong:0.0}, thrust {s.Thrust / 1000:0.0} kN");
            // burner out: the bag cools through its cloth and it comes down by itself
            var flying = s.GetType().GetProperty("Flying"); s.Climb = 0; double y1 = s.Body.Position.Y, t1 = bag.Celsius; foreach (var p in s.Body.GetBlockPositions().ToList()) if (s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner") { s.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-ebony"); }
            for (int i = 0; i < 60; i++) { Steps(1); Keep(s); } bag = s.Body.Bags[0]; Check("without a burner it cools and sinks", bag.Celsius < t1 - 1 && s.Body.Position.Y < y1 - .5, $"{t1:0} to {bag.Celsius:0} degrees and {y1 - s.Body.Position.Y:0.0} blocks down in a minute");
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
            Clear(); Blow(_ => new Vec3d(9, 0, 0)); var s = Launch(12, -14, 7, out _); yield return 1.5; double wind = s.WindSpeed, along = s.WindAlong;
            Sails(s, "full"); double best = 0; for (int i = 0; i < 24; i++) { yield return 0.5; Keep(s); best = Math.Max(best, s.Speed); } double tilt = Tilt(s.Body);
            Check("sails pull with the wind there is", along < -.4 ? best < 1 : best > .4 && best < Math.Max(1, wind * 1.3), $"wind {wind:0.0} blocks/s along {along:0.0}: ship reaches {best:0.0}, tilt {tilt:0.0}, drag {s.Drag / 1000:0.0} kN");
            Clear(); Calm(); s = Launch(30, -12, 7, out _); yield return 1.5; double h0 = Heading(s); s.Row = 1; yield return 5; double turned = Diff(Heading(s), h0); s.Row = 0; yield return 3; double h2 = Heading(s); yield return 1; double drift = Math.Abs(Diff(Heading(s), h2));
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
            double Low() => s.Body.LocalToWorld(new Vec3d()).Y; double y0 = Low(), maxX = -99, maxY = -99, hitAt = 0, fast = 0; s.Throttle = .25;
            for (int i = 0; i < 4000; i++) { maxX = Math.Max(maxX, Bow(s).X + 0.5 - (h.O.X + Harbour.PoolL)); maxY = Math.Max(maxY, Low() - y0); if (hitAt == 0) fast = Math.Max(fast, V(s)); if (hitAt == 0 && maxX > -0.6) hitAt = i * 0.05; if (hitAt > 0 && i * .05 > hitAt + 40) break; if (trace && i % 10 == 0) Log(($"  t {i * .05:0.0} bow {Bow(s).X + 0.5 - (h.O.X + Harbour.PoolL):0.00} y {s.Body.Position.Y - y0:0.00} v {s.Body.LinearVelocity.X:0.00},{s.Body.LinearVelocity.Y:0.00},{s.Body.LinearVelocity.Z:0.00} nose up {Math.Asin(Up(s.Body, 1, 0, 0)) * 57.3:0.0} roll {Math.Asin(Up(s.Body, 0, 0, 1)) * 57.3:0.0} heading {Heading(s):0} thrust {s.Thrust / 1000:0} under {s.Body.SubmergedBlocks:0.0}")); Run(.05); if (i % 200 == 0) yield return .02; }
            Check($"stops at the {name}", maxX < 0.5 && maxY < 0.5 && hitAt > 0 && V(s) < .3 && Tilt(s.Body) < 4, $"at {fast:0.0} blocks/s the bow went {maxX:0.00} past the edge, rose {maxY:0.00}, touched after {hitAt:0.0}s, now {V(s):0.00} blocks/s, tilt {Tilt(s.Body):0.0}");
            s.Throttle = -.5; double x0 = s.Body.Position.X; if (false) { yield return 4; Log($"aground, the engine alone moves it {x0 - s.Body.Position.X:0.0} back"); s.Climb = 1; } foreach (var w in Go(s, 60)) yield return w; s.Throttle = 0;
            Check($"backs off the {name} with the engine in reverse", s.Body.Position.X < x0 - 2, $"moved {x0 - s.Body.Position.X:0.0} blocks back, thrust {s.Thrust / 1000:0.0} kN, {s.Celsius:0} degrees");
            Clear();
        }

        // ramming
        IEnumerable<double> Ram()
        {
            Clear(); var a = Flyer(20, h.Surface, 0); var b = Launch(40, 1, 7, out _); yield return 1.5;
            double bx = b.Body.Position.X, overlap = 0, momentum = 0; a.Throttle = .5;
            for (int i = 0; i < 1600; i++)
            {
                int inside = 0; foreach (var p in a.Body.GetBlockPositions()) { if (p.Y > 1) continue; var w = a.Body.LocalToWorld(new Vec3d(p.X + .5, p.Y + .5, p.Z + .5)); var l = b.Body.WorldToLocal(w); if (b.Body.GetBlockCode((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z)) != null) inside++; }
                if (inside > overlap && inside > 2) Log($"  {inside} blocks inside after {i * .05:0.0} s, {a.Body.LinearVelocity.X:0.00} and {b.Body.LinearVelocity.X:0.00} blocks/s, tilts {Tilt(a.Body):0.0} {Tilt(b.Body):0.0}, heights {a.Body.LocalToWorld(new Vec3d()).Y - h.Surface:0.0} {b.Body.LocalToWorld(new Vec3d()).Y - h.Surface:0.0}"); overlap = Math.Max(overlap, inside); Run(.05); if (i % 100 == 0) yield return .02;
            }
            Check("ships bump instead of passing through", overlap <= 3 && b.Body.Position.X - bx > 1, $"most blocks overlapping {overlap:0}, other ship pushed {b.Body.Position.X - bx:0.0}, tilts {Tilt(a.Body):0.0} and {Tilt(b.Body):0.0}");
            Clear();
            // the anchor is a rope to a point on the ground
            var s = Flyer(30, h.Surface, 0); yield return 1; bool down = s.DropAnchor(sapi.World.BlockAccessor, 32); Log($"  dropped at {s.Body.Tags[Ship.AnchorTag]} rope {s.AnchorRope:0.0}, bow {s.Hawse.X - h.O.X:0.0} {s.Hawse.Y - h.Surface:0.0}, on ground {s.Body.OnGround}, {s.Celsius:0} degrees, lift {s.Lift:0} of {s.Mass:0}"); var at = s.Body.Position.Clone(); s.Throttle = .5; for (int k = 0; k < 18; k++) { foreach (var w in Go(s, 5)) yield return w; Stoke(s, .9); } double far = Math.Sqrt(Math.Pow(s.Body.Position.X - at.X, 2) + Math.Pow(s.Body.Position.Z - at.Z, 2)); yield return 3; double v = V(s), rope = s.AnchorRope; var fell = s.Body.Tags[Ship.AnchorTag].Split(';').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); far = s.Hawse.DistanceTo(new Vec3d(fell[0], fell[1], fell[2]));
            Log($"  anchor {fell[0] - h.O.X:0.0} {fell[1] - h.Surface:0.0} {fell[2] - h.O.Z:0.0}, bow {s.Hawse.X - h.O.X:0.0} {s.Hawse.Y - h.Surface:0.0} {s.Hawse.Z - h.O.Z:0.0}, corner {s.Body.LocalToWorld(new Vec3d()).Y - h.Surface:0.0}, on ground {s.Body.OnGround}, asleep {s.Body.IsSleeping}, lift {s.Lift:0} of {s.Mass:0}, tilt {Tilt(s.Body):0.0}, bodies {atlas.GetAllBodies().Count}"); Check("the anchor rope holds against the engine", down && far < rope * 1.3 && v < 1, $"dropped {down}, the bow {far:0.0} blocks from the anchor on {rope:0.0} blocks of rope, {v:0.00} blocks/s with {s.Thrust / 1000:0} kN of thrust"); s.RaiseAnchor(); double xx = s.Body.Position.X; foreach (var w in Go(s, 40)) yield return w;
            { double went = s.Body.Position.X - xx; if (went < -20) went += 80; Check("raised, the ship leaves", went > 5, $"{went:0.0} blocks in 40 s"); }          // a fast one was put back by 80 on the way Clear();
        }

        // turning back into blocks
        IEnumerable<double> Rebuild()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor;
            for (int q = 0; q < 2; q++)
            {
                var s = Flyer(45, h.Surface, 0); int count = s.Body.BlockCount; yield return 1.5; string bow0 = s.Bow.Code;
                if (q == 1) { double t = 0; while (Diff(90, Heading(s)) > 6 && t < 100) { s.Body.AngularVelocity = new Vec3d(0, .1, 0); Run(.05, () => Keep(s)); t += 0.05; } s.Body.AngularVelocity = new Vec3d();          // turned by hand: two people with oars do not turn a balloon like this one
                     foreach (var w in Go(s, 60)) yield return w; }
                double hd = Heading(s); var capLocal = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("capstan"));
                var near = s.Body.LocalToWorld(new Vec3d(capLocal.X + .5, capLocal.Y + .5, capLocal.Z + .5)); var kinds = s.Body.GetBlockPositions().Select(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Split('-')[0]).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
                var around = new Dictionary<string, int>(); ba.WalkBlocks(near.AsBlockPos.AddCopy(-36, -3, -36), near.AsBlockPos.AddCopy(36, 32, 36), (b, x, y, z) => { if (b.Code == null || b.Id == 0) return; var k = b.Code.ToString().Split('-')[0]; around[k] = around.GetValueOrDefault(k) + 1; });          // the boat in the harbour has a capstan too
                bool ok = yard.LayUp(null, s); yield return 1.5;
                BlockPos cap = null, box = null, helm = null; var back = new Dictionary<string, int>();
                ba.WalkBlocks(near.AsBlockPos.AddCopy(-36, -3, -36), near.AsBlockPos.AddCopy(36, 32, 36), (b, x, y, z) => { if (b.Code == null || b.Id == 0) return; var k = b.Code.ToString().Split('-')[0]; if (kinds.ContainsKey(k)) back[k] = back.GetValueOrDefault(k) + 1; var c = b.Code.ToString(); if (Math.Abs(x + .5 - s.Body.Position.X) > 16 || Math.Abs(z + .5 - s.Body.Position.Z) > 16 || Math.Abs(z + .5 - near.Z) + Math.Abs(x + .5 - near.X) > 16) return; if (c.StartsWith("horizonshulls:capstan") && (cap == null || cap.DistanceTo(near.AsBlockPos) > new BlockPos(x, y, z, 0).DistanceTo(near.AsBlockPos))) cap = new BlockPos(x, y, z, 0); if (c.StartsWith("horizonshulls:helm")) helm = new BlockPos(x, y, z, 0); if (c.StartsWith("game:chest")) box = new BlockPos(x, y, z, 0); });
                foreach (var k in around.Keys) if (back.ContainsKey(k)) back[k] -= around[k]; var lost = kinds.Where(k => back.GetValueOrDefault(k.Key) != k.Value).Select(k => $"{k.Key} {back.GetValueOrDefault(k.Key)}/{k.Value}").ToList();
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
                var fleet = new List<Ship>(); for (int i = 0; i < n; i++) { Room(); var c = new BlockPos(h.O.X + 45, h.Surface, h.O.Z + (i - (n - 1) / 2) * 24, 0); var w = Stopwatch.StartNew(); h.Airship(c); double built = w.Elapsed.TotalMilliseconds; w.Restart(); yard.CastOff(null, c.AddCopy(6, 1, 0), out var f); double cast = w.Elapsed.TotalMilliseconds; f.RaiseAnchor(); w.Restart(); tick.Invoke(sys, new object[] { .05f }); Log($"building {built:0} ms, casting off {cast:0} ms, first step {w.Elapsed.TotalMilliseconds:0} ms"); fleet.Add(f); }
                yield return 1; foreach (var f in fleet) { Warm(f, .97); foreach (var part in f.Balloons.Append(f.Body).ToList()) Place(part, part.Position.AddCopy(0, 45, 0)); f.Climb = 1; f.Throttle = 1; f.Steer = 1; }          // up where ships fly: nothing but air round them
                for (int i = 0; i < 300; i++) tick.Invoke(sys, new object[] { 0.05f });
                var sw = Stopwatch.StartNew(); for (int i = 0; i < 200; i++) tick.Invoke(sys, new object[] { 0.05f }); double ms = sw.Elapsed.TotalMilliseconds / 200;
                if (n == 1)
                {
                    var asm = sys.GetType().Assembly; var b = fleet[0].Body; var world = (object)sapi.World; var bodies = Activator.CreateInstance(typeof(List<>).MakeGenericType(b.GetType()));
                    void Time(string what, int times, Action a) { a(); var q = Stopwatch.StartNew(); for (int i = 0; i < times; i++) a(); Log($"{what}: {q.Elapsed.TotalMilliseconds / times:0.000} ms"); }
                    var fields = Array.CreateInstance(typeof(IBuoyancyField), 0);
                    MethodInfo M(string t, string m) => asm.GetType("AtlasCore.Physics." + t).GetMethods((BindingFlags)62).First(x => x.Name == m && x.GetParameters().Length > 1); var land = sys.GetType().GetField("land", (BindingFlags)62).GetValue(sys);
                    var forces = M("Forces", "Apply"); var waveFrame = Activator.CreateInstance(asm.GetType("AtlasCore.Physics.WaveFrame")); var ground = M("GroundContacts", "Solve"); var drag = M("Forces", "Drag"); var map = M("HullMap", "Build"); var resolve = M("BodyContacts", "Resolve");
                    Time("all forces", 100, () => forces.Invoke(null, new object[] { b, sapi.World, land, fields, waveFrame, .0001 })); Time("ground", 100, () => ground.Invoke(null, new object[] { b, sapi.World, land, null, .025 }));
                    Time("ship machinery", 100, () => fleet[0].Work(.0001, sapi)); var rot = b.GetType().GetProperty("RotationQuat").GetValue(b); Time("collision", 100, () => resolve.Invoke(null, new object[] { b, b.Position, rot, sapi.World, land, null }));
                    var cells = b.GetType().GetField("voxels", (BindingFlags)62).GetValue(b); Time("hull map", 5, () => map.Invoke(null, new object[] { cells.GetType().GetProperty("Values").GetValue(cells), null }));
                    var m0 = b.GetType().GetProperty("Map", (BindingFlags)62)?.GetValue(b); Log($"{((Array)m0.GetType().GetField("Panels").GetValue(m0)).Length} panels, {((Array)m0.GetType().GetField("Feet").GetValue(m0)).Length} feet");
                    // The wind on all panels one by one, against the wind on those that were taken together: from twenty directions, as a push and as a turn.
                    {
                        var sides = (double[][])m0.GetType().GetField("Sides", (BindingFlags)62).GetValue(m0); var one = new List<double[]>(); foreach (var q in (Array)m0.GetType().GetField("Panels").GetValue(m0)) { double F(string f) => (double)q.GetType().GetField(f).GetValue(q); one.Add(new[] { F("X"), F("Y"), F("Z"), F("Nx"), F("Ny"), F("Nz"), F("Area") }); }
                        var few = Enumerable.Range(0, sides[0].Length).Select(k => Enumerable.Range(0, 7).Select(r => sides[r][k]).ToArray()).Where(q => q[6] > 0).ToList(); var c0 = b.LocalCenterOfMass; double worstPush = 0, worstTurn = 0; var rnd = new Random(3);
                        (Vec3d, Vec3d) Wind(List<double[]> on, Vec3d u, Vec3d spin) { Vec3d f = new(), t = new(); foreach (var q in on) { double rx = q[0] - c0.X, ry = q[1] - c0.Y, rz = q[2] - c0.Z, ux = u.X + spin.Y * rz - spin.Z * ry, uy = u.Y + spin.Z * rx - spin.X * rz, uz = u.Z + spin.X * ry - spin.Y * rx, v = Math.Sqrt(ux * ux + uy * uy + uz * uz), n = (ux * q[3] + uy * q[4] + uz * q[5]) / v, p = -v * (v + .5) * .55 * n * Math.Pow(n, 6) * q[6], w = -(v + .5) * .006 * q[6]; double gx = p * q[3] + w * ux, gy = p * q[4] + w * uy, gz = p * q[5] + w * uz; f.Add(gx, gy, gz); t.Add(ry * gz - rz * gy, rz * gx - rx * gz, rx * gy - ry * gx); } return (f, t); }
                        for (int i = 0; i < 20; i++) { var u = new Vec3d(rnd.NextDouble() * 2 - 1, (rnd.NextDouble() * 2 - 1) * .4, rnd.NextDouble() * 2 - 1).Normalize() * 8; var spin = new Vec3d(rnd.NextDouble() - .5, rnd.NextDouble() - .5, rnd.NextDouble() - .5) * .1; var (f0, t0) = Wind(one, u, spin); var (f1, t1) = Wind(few, u, spin); worstPush = Math.Max(worstPush, f1.SubCopy(f0).Length() / f0.Length()); worstTurn = Math.Max(worstTurn, t1.SubCopy(t0).Length() / (f0.Length() * 10)); }
                        Check("panels taken together catch the wind like all of them one by one", worstPush < .04 && worstTurn < .04 && few.Count < one.Count * .7, $"{few.Count} instead of {one.Count}, at most {worstPush * 100:0.0} percent off in push, {worstTurn * 100:0.0} in turn");
                    }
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
            Clear(); Calm(); var s = Flyer(45, h.Surface, 0); yield return .1; var d = s.Drive;
            Check("the shaft runs from the engine through two gears to the propeller", d.All.Count == 1 && d.All[0].Gears == 2 && d.All[0].Propellers.Count == 1, $"{d.All.Count} shafts, {d.All.FirstOrDefault()?.Gears} gears, {d.All.FirstOrDefault()?.Propellers.Count} propellers");
            Up(s, 12); s.Throttle = 1; double pitch = 0, roll = 0; var tale = new List<string>(); for (int i = 0; i < 2400; i++) { Run(.05, () => Keep(s)); if (i % 60 == 0) tale.Add($"{Pitch(s):0.0}/{s.Speed:0.0}/{s.Thrust / 1000:0.0}/{s.Height(sapi.World.BlockAccessor):0}/{s.Body.Position.X - h.O.X:0},{s.Body.Position.Z - h.O.Z:0}"); if (i % 200 == 0) yield return .02; pitch = Math.Max(pitch, Math.Abs(Pitch(s))); roll = Math.Max(roll, Math.Abs(Math.Asin(Up(s.Body, 0, 0, 1)) * 180 / Math.PI)); }
            Log($"nose/speed/thrust/altitude/turns every 3 s: {string.Join(" ", tale)}");
            Check("full power pitches and rolls it only a little", pitch < 20 && roll < 10, $"nose {pitch:0.0}, roll {roll:0.0} degrees at most, {s.Speed:0.0} blocks/s, thrust {s.Thrust / 1000:0.0} kN");
            var gear = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "game:woodenaxle-ud"); s.Body.SetBlock(gear.X, gear.Y, gear.Z, null); yield return 0.2; double v = s.Speed;
            Check("take out one axle and there is no thrust", !s.HasEngine && Math.Abs(s.Thrust) < 1, $"engine drives a propeller: {s.HasEngine}, thrust {s.Thrust:0} N"); foreach (var w in Go(s, 120)) yield return w; Check("so it slows down", s.Speed < v * .7, $"{v:0.0} to {s.Speed:0.0} blocks/s");
            Clear();
        }

        // taking off from water, holding a height, flying and turning, landing on water
        IEnumerable<double> Fly()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(34, h.Surface, 0, cold: true); Run(30); yield return .02; double y0 = s.Body.Position.Y;
            Check("an airship floats first", s.Body.SubmergedBlocks > 1 && !s.Flying, $"{s.Body.BlockCount} blocks, weighs {s.Body.Mass / 1000:0.0} t, bag of {s.Body.Bags.Sum(b => b.Volume):0} can lift {s.MostLift / 1000:0.0} t, tilt {Tilt(s.Body):0.0}, {Water(s)}");
            Warm(s, .97); s.Climb = 1; double off = 0; while (!(s.Flying && s.Height(ba) > 1) && off < 200) { Run(.5, () => Keep(s)); off += .5; } yield return .02; Run(8, () => Keep(s)); double vUp = s.Body.LinearVelocity.Y, hot = s.Celsius; s.Climb = 0; foreach (var w in Go(s, 60)) yield return w; double y1 = s.Body.Position.Y, lo = y1, hi = y1;
            for (int i = 0; i < 100; i++) { yield return 0.05; lo = Math.Min(lo, s.Body.Position.Y); hi = Math.Max(hi, s.Body.Position.Y); }
            Check("climbs and holds its height", y1 - y0 > 6 && hi - lo < 0.3, $"off the water after {off:0.0}s at {hot:0} degrees, climbing {vUp:0.0} blocks/s 8s later, {y1 - y0:0.0} up, then moves {hi - lo:0.00} in 5s, tilt {Tilt(s.Body):0.0}, burner at {s.Flame * 100:0}%");
            s.Throttle = 1; foreach (var w in Go(s, 120)) yield return w; double v = s.Speed, y3 = s.Body.Position.Y; double h0 = Heading(s), rate = 0; s.Steer = 1; double last = h0; for (int i = 0; i < 200; i++) { Run(.1, () => Keep(s)); double a = Heading(s); rate = Math.Max(rate, Diff(a, last) / .1); last = a; if (i % 50 == 0) yield return .02; } double turned = Diff(Heading(s), h0); s.Steer = 0; foreach (var w in Go(s, 120)) yield return w; double hs = Heading(s); Run(1, () => Keep(s)); double drift = Math.Abs(Diff(Heading(s), hs));
            Check("flies and turns with its rudder", v > 4 && turned > 25 && drift < 1 && Math.Abs(y3 - y1) < 1.5, $"{v:0.0} blocks/s after two minutes, thrust {s.Thrust / 1000:0} kN, {turned:0} degrees to port in 20 s ({rate:0} a second at most), two minutes later {drift:0.00} a second, height changed {y3 - y1:0.00}, roll {Math.Asin(Up(s.Body, 0, 0, 1)) * 57.3:0.0}");
            s.Steer = -1; h0 = Heading(s); foreach (var w in Go(s, 20)) yield return w; s.Steer = 0; Check("and the other way", Diff(Heading(s), h0) < -20, $"{Diff(Heading(s), h0):0} degrees");
            s.Throttle = 0; s.Body.LinearVelocity = new Vec3d(); s.Body.AngularVelocity = new Vec3d(); Place(s.Body, new Vec3d(h.O.X + 45, s.Body.Position.Y, h.O.Z)); s.Climb = -1; double t = 0, sink = 0; while (s.Flying && t < 90) { Run(.1); t += 0.1; sink = Math.Min(sink, s.Body.LinearVelocity.Y); }
            s.Climb = 0; foreach (var w in Go(s, 120)) yield return w; Check("sinks and lands on water", !s.Flying && Math.Abs(s.Body.Position.Y - y0) < 0.4, $"down in {t:0.0}s at {-sink:0.0} blocks/s at most, floats {s.Body.Position.Y - y0:0.00} from where it began, bag at {s.Celsius:0} degrees");
            Clear();
        }

        // over the cliff, down on dry land, no sliding, up again
        IEnumerable<double> Land()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(Harbour.PoolL - 24, h.Surface, 8); yield return .5; Up(s, 12); double goal = h.O.X + Harbour.PoolL + 12, t = 0; bool There() => Math.Abs(goal - s.Body.Position.X) < 2 && Math.Abs(s.Speed) < .15;
            while (!There() && t < 400) { s.Throttle = GameMath.Clamp(.05 * (goal - s.Body.Position.X) - .6 * s.Speed, -.5, .6); Run(.1); t += .1; if ((int)(t * 10) % 100 == 0) yield return .02; } s.Throttle = 0; bool down = s.DropAnchor(ba, 32); yield return 2;
            Check("flies ashore, stops with the engine in reverse and anchors in the air", down && s.Height(ba) > 2, $"{t:0.0}s, {s.Height(ba):0.0} blocks up, {V(s):0.0} blocks/s");
            s.Climb = -1; t = 0; double hard = 0; while (s.Flying && t < 90) { Run(.1); t += 0.1; hard = Math.Min(hard, s.Body.LinearVelocity.Y); } s.Climb = 0; foreach (var w in Go(s, 120)) yield return w; s.RaiseAnchor(); yield return 1;
            double y = s.Body.LocalToWorld(new Vec3d(0, -1, 0)).Y, ground = h.Surface + 1; Check("lands on dry ground and stands level", !s.Flying && Math.Abs(y - ground) < 0.15 && Tilt(s.Body) < 2, $"in {t:0.0}s at {-hard:0.0} blocks/s, underside {y - ground:0.00} from the ground, tilt {Tilt(s.Body):0.0}, asleep {s.Body.IsSleeping}");
            var x0 = s.Body.Position.Clone(); s.Throttle = .25; yield return 4; double slid = s.Body.Position.DistanceTo(x0); s.Throttle = 0; yield return 2; Check("friction holds it against a quarter of its power", slid < 0.4, $"moved {slid:0.00} with {s.Thrust / 1000:0} kN");
            int n = s.Body.BlockCount; var at = s.Body.LocalToWorld(new Vec3d()).AsBlockPos; bool laid = yard.LayUp(null, s); yield return 0.5; BlockPos cap = null; ba.WalkBlocks(at.AddCopy(-16, -14, -16), at.AddCopy(16, 6, 16), (b, x, yy, z) => { if (b.Code?.ToString() == "horizonshulls:capstan") cap = new BlockPos(x, yy, z, 0); });
            Ship again = null; bool off = cap != null && yard.CastOff(null, cap, out again); yield return 0.5; if (off) { again.RaiseAnchor(); Warm(again, .97); Up(again, 6); }
            Check("turns into blocks on land and takes off from there", laid && off && again.Body.BlockCount == n && again.Height(ba) > 2.5, $"laid up {laid}, cast off {off}, {again?.Body.BlockCount}/{n} blocks, {again?.Height(ba):0.0} up"); Clear();
        }

        // a roof
        IEnumerable<double> Roof()
        {
            Clear(); var ba = sapi.World.BlockAccessor; int rock = h.Id("game:rock-granite"); int roof = h.Surface + 36;
            for (int x = 14; x <= 82; x++) for (int z = -14; z <= 14; z++) ba.SetBlock(rock, new BlockPos(h.O.X + x, roof, h.O.Z + z, 0));
            var s = Flyer(45, h.Surface, 0); double Top() => s.Body.GetBlockPositions().Max(p => s.Body.LocalToWorld(new Vec3d(p.X + .5, p.Y + 1, p.Z + .5)).Y) - roof;
            s.Climb = 1; for (int i = 0; i < 1200; i++) { var q = s.Body.Position; if (q.X > h.O.X + 52) Place(s.Body, q.AddCopy(-14, 0, 0)); Run(.1); if (i % 100 == 0) yield return .02; } double top = Top();
            Check("stops under a roof", top < 0.4 && top > -1.5, $"top of the balloon {top:0.00} into it, tilt {Tilt(s.Body):0.0}"); s.Climb = -1; Run(20); double soon = Top(); Run(20);
            // It takes her about 14 seconds to let off the heat that pressed her against the roof. Then she sinks only as fast as her burners can still stop her over the ground.
            Check("and comes down from it", soon < -.5 && Top() < -4, $"{soon:0.0} after 20 s, {Top():0.0} after 40 s"); Clear();
        }

        // too much weight, thin and warm air
        IEnumerable<double> Limits()
        {
            Clear(); var heavy = Flyer(45, h.Surface, 0, .7, cold: true); Run(40); yield return .1; double y0 = heavy.Body.Position.Y; heavy.Climb = 1; Run(20);
            Check("too small a bag stays on the water", heavy.TooHeavy && !heavy.Flying && Math.Abs(heavy.Body.Position.Y - y0) < 0.1, $"weighs {heavy.Body.Mass / 1000:0.0} t, {heavy.Body.Bags.Sum(b => b.Volume):0} blocks of hot air can lift {heavy.MostLift / 1000:0.0} t"); double small = heavy.MostLift / heavy.Body.Bags.Sum(b => b.Volume); Clear();
            var s = Flyer(45, h.Surface, 0); yield return 1; Check("lift grows with the size of the bag", Math.Abs(s.MostLift / s.Body.Bags.Sum(b => b.Volume) / small - 1) < .02, $"{small:0.0} and {s.MostLift / s.Body.Bags.Sum(b => b.Volume):0.0} kg per block at most, {s.Body.Bags.Sum(b => b.Volume):0} blocks lift {s.MostLift / 1000:0.0} t");
            s.Climb = 1; yield return 10; double world = sapi.World.BlockAccessor.MapSizeY; Place(s.Body, new Vec3d(s.Body.Position.X, world - 62, s.Body.Position.Z)); double high = 0; for (int i = 0; i < 1500; i++) { Run(.1); if (i % 100 == 0) yield return .02; Keep(s); high = Math.Max(high, s.Body.Position.Y); }
            Check("thin air ends the climb below the top of the world", high < world - 14 && high > 120 && Math.Abs(s.Body.LinearVelocity.Y) < .8, $"world is {world:0} high, reached {high:0}, outside {s.Body.OutsideCelsius:0} degrees, still climbing {s.Body.LinearVelocity.Y:0.0}"); Clear();
        }

        // at an angle beside the shore: squaring up would push the bow into the rock
        IEnumerable<double> Beside()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Launch(40, 0, 7, out int built); yield return 1; s.Row = 1; double t = 0;
            while (Diff(Heading(s), 0) < 58 && t < 60) { yield return 0.05; t += 0.05; }
            s.Row = 0; yield return 6; double hd = GameMath.Mod(Heading(s), 360);
            Place(s.Body, new Vec3d(s.Body.Position.X, s.Body.Position.Y, h.O.Z - 23 + 7.5 * Math.Sin(hd * GameMath.DEG2RAD) + 0.3)); yield return 1.5; var at = s.Body.Position.AsBlockPos;
            int rock = 0, rock2 = 0, back = 0; var min = at.AddCopy(-20, -4, -16); var max = at.AddCopy(20, 12, 20); int granite = h.Id("game:rock-granite");
            ba.WalkBlocks(min, max, (b, x, y, z) => { if (b.Id == granite) rock++; }); int others = 0; ba.WalkBlocks(min, max, (b, x, y, z) => { var c = b.Code?.ToString() ?? ""; if (c.StartsWith("game:log") || c.StartsWith("horizonshulls:") || c.StartsWith("game:chest")) others++; }); bool ok = yard.LayUp(null, s); yield return 0.5;
            ba.WalkBlocks(min, max, (b, x, y, z) => { if (b.Id == granite) rock2++; var c = b.Code?.ToString() ?? ""; if (c.StartsWith("game:log") || c.StartsWith("horizonshulls:") || c.StartsWith("game:chest")) back++; });
            Check("squares up beside the shore without touching it", ok && (back -= others) == built && rock == rock2, $"heading was {hd:0}, laid up {ok}, {back}/{built} blocks back, shore blocks {rock} before and {rock2} after"); Clear();
        }

        // a chest, a fire, a wall built in flight: the game's own blocks work aboard and go wherever the ship goes
        static IInventory Hold(IBlockAccessor ba, BlockPos p) => (ba.GetBlockEntity(p) as IBlockEntityContainer)?.Inventory;
        static int Count(IInventory inv, string code) => inv?.Where(x => x.Itemstack?.Collectible.Code.ToString() == code).Sum(x => x.StackSize) ?? -1;
        ItemStack Stack(string code, int n) => sapi.World.GetItem(new AssetLocation(code)) is { } i ? new ItemStack(i, n) : new ItemStack(sapi.World.GetBlock(new AssetLocation(code)), n);
        int Loose(string part, Vec3d near, double r) => sapi.World.GetEntitiesAround(near, (float)r, (float)r, e => e is Vintagestory.API.Common.EntityItem i && i.Itemstack?.Collectible.Code.ToString().Contains(part) == true).Length;
        IEnumerable<double> Workshop()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface, 0); yield return .5; Up(s, 12); s.Throttle = .5; yield return 1;
            var id = s.Body.Id; BlockPos P(int x, int y, int z) => atlas.LivePos(id, x, y, z);
            var own = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest")); var chest = P(own.X, own.Y, own.Z);
            Check("the chest is there in flight, with what was in it", s.Flying && Count(Hold(ba, chest), "game:rope") == 7, $"{ba.GetBlock(chest).Code} with {Count(Hold(ba, chest), "game:rope")} of 7 rope, flying {s.Flying} at {V(s):0.0} blocks/s, {atlas.LivePos(id, 0, 0, 0)}");
            double mBeforeCargo = s.Body.Mass;
            Hold(ba, chest)[3].Itemstack = Stack("game:ingot-copper", 9); Hold(ba, chest)[3].MarkDirty();
            yield return .15;
            Check("cargo put into a chest in flight weighs on the ship", s.Body.Mass > mBeforeCargo + 20, $"{s.Body.Mass - mBeforeCargo:0.0} kg added for 9 copper ingots");

            // free deck beside the shaft: the capstan stands at the bow, five blocks before it
            var cap = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan")); BlockPos Deck(int x, int y, int z) => P(cap.X + x, cap.Y + y, cap.Z + z);
            double m0 = s.Body.Mass; int n0 = s.Body.BlockCount; var at = Deck(-2, 0, 1); var was = s.Body.LocalToWorld(new Vec3d(cap.X, cap.Y, cap.Z)); var v0 = s.Body.LinearVelocity.Clone();
            ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:log-placed-kapok-ud")).Id, at); yield return .1;
            var now = s.Body.LocalToWorld(new Vec3d(cap.X, cap.Y, cap.Z)); double jump = now.DistanceTo(was + v0 * .1);
            Check("a block placed in flight is part of the ship", s.Body.BlockCount == n0 + 1 && s.Body.Mass > m0 + 200 && s.Body.GetBlockCode(cap.X - 2, cap.Y, cap.Z + 1) == "game:log-placed-kapok-ud" && jump < .2, $"{s.Body.BlockCount - n0} block and {s.Body.Mass - m0:0} kg more, the ship jumped {jump:0.000}");
            var deck = s.Body.LocalToWorld(new Vec3d(cap.X - 1.5, cap.Y + .5, cap.Z + 1.5)); ba.BreakBlock(at, null); yield return .5;
            deck = s.Body.LocalToWorld(new Vec3d(cap.X - 1.5, cap.Y + .5, cap.Z + 1.5));
            int lost = ((IServerWorldAccessor)sapi.World).LoadedEntities.Values.Count(e => e.Pos.Dimension != 0 || e.Pos.Z > sapi.WorldManager.MapSizeZ);
            Check("broken off again it drops on the deck", s.Body.BlockCount == n0 && Math.Abs(s.Body.Mass - m0) < 1 && Loose("log-placed-kapok", deck, 5) > 0 && lost == 0, $"{s.Body.BlockCount - n0} blocks, {s.Body.Mass - m0:0} kg, {Loose("log-placed-kapok", deck, 5)} logs within 5 blocks of the spot, {lost} left where no ship is");

            var fire = Deck(-2, 0, -1); ba.SetBlock(sapi.World.GetBlock(new AssetLocation("game:firepit-cold")).Id, fire); yield return .1;
            var pit = ba.GetBlockEntity(fire) as Vintagestory.GameContent.BlockEntityFirepit; pit.Inventory[0].Itemstack = Stack("game:firewood", 6); pit.Inventory[1].Itemstack = Stack("game:bushmeat-raw", 1); pit.igniteFuel(); yield return 12;
            pit = ba.GetBlockEntity(fire) as Vintagestory.GameContent.BlockEntityFirepit;
            Check("a fire burns in flight", pit?.IsBurning == true && pit.furnaceTemperature > 150 && s.Body.GetBlockCode(cap.X - 2, cap.Y, cap.Z - 1) == "game:firepit-lit", $"{ba.GetBlock(fire).Code}, {pit?.furnaceTemperature:0} degrees, {pit?.Inventory[0].StackSize} of 6 wood left, meat at {pit?.InputStackTemp:0} degrees; aboard as {s.Body.GetBlockCode(cap.X - 2, cap.Y, cap.Z - 1)}");
            sapi.WorldManager.SaveGame.StoreData("hulls.fire", BitConverter.GetBytes(pit.furnaceTemperature)); s.Throttle = 0; yield return .5;
        }
        IEnumerable<double> Stowed()
        {
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface, 0, cold: true); var other = Flyer(45, h.Surface, 60, cold: true); Run(20); yield return 2; var own = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("game:chest")); var chest = atlas.LivePos(s.Body.Id, own.X, own.Y, own.Z);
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
            Clear(); Calm(); var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface, ashore ? 0 : 60); yield return .5; Up(s, 12); s.DropAnchor(ba, 60); yield return 3;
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
        IEnumerable<double> BeforeAloft() { Clear(); Calm(); var s = Flyer(45, h.Surface, 0); yield return .5; Up(s, 12); s.SetSteam(.35); s.Man.Hold(Holds.Heading); s.Man.Hold(Holds.Speed); s.Trim = 0; Run(20, () => Keep(s)); sapi.WorldManager.SaveGame.StoreData("hulls.course", BitConverter.GetBytes(s.Man.Heading.Value)); Log($"BEFORE RESTART {s.Body.Position.Y:0.00}, bag {s.Celsius:0.0} degrees"); sapi.WorldManager.SaveGame.StoreData("hulls.aloft", BitConverter.GetBytes(s.Body.Position.Y)); }
        IEnumerable<double> Aloft()
        {
            Calm(); yield return 4; double was = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.aloft"), 0); var b = atlas.GetAllBodies().FirstOrDefault(); var s = b == null ? null : yard.Get(b.Id);
            double y = b?.Position.Y ?? 0; Check("still in the air after a restart", s != null && s.Flying && Math.Abs(y - was) < 0.5, $"height {was:0.00} before, {y:0.00} after, bag {s?.Celsius:0.0} degrees"); if (s == null) yield break;
            double course = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.course"), 0); Check("and still set as it was left", s.Man.On == (Holds.Heading | Holds.Speed) && Math.Abs(s.Man.Heading.Value - course) < .01 && Math.Abs(s.HeldHeight + s.Keel - was) < .6, $"holds {s.Man.On}, heading {s.Man.Heading * 57.3:0} was {course * 57.3:0}, height {s.HeldHeight:0.00}");
            s.Climb = 1; foreach (var w in Go(s, 60)) yield return w; Check("and still flies", b.Position.Y - y > 4, $"up {b.Position.Y - y:0.0}");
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
            Clear(); Calm(); var s = Flyer(45, h.Surface, 0); yield return .5; Up(s, 12); s.DropAnchor(sapi.World.BlockAccessor, 60); yield return 5;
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
            yield return 1; var b = atlas.GetAllBodies().FirstOrDefault(); var s = b == null ? null : yard.Get(b.Id); if (s != null) { Calm(); s.Throttle = .5; } var x = b?.Position.X ?? 0; if (s != null) Run(60);
            Check("a saved ship still sails after a restart", s != null && b.Position.X - x > 3, $"{b?.Id} {b?.BlockCount} blocks, sailed {(b?.Position.X ?? 0) - x:0.0}");
        }
    }
}
