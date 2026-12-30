using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace HullsRobot
{
    /// <summary>A windmill of the game's own on a winch: rope comes in as fast as the shaft turns, the load slows the mill, gears trade speed for strength. All in real time, for the game's shafts know no other.</summary>
    public sealed partial class Robot
    {
        static double gale = double.NaN; static bool galeHooked;
        static void OurGale(BEBehaviorWindmillRotor __instance, ref double ___windSpeed) { if (!double.IsNaN(gale) && __instance.Pos.dimension == 0) ___windSpeed = gale; }

        IEnumerable<double> Shafted()
        {
            Clear(); Blow(_ => new Vec3d()); Gale(.6); yield return .1; var ba = sapi.World.BlockAccessor; var who = Person("miller", 990009); ItemCoil Coil(string m) => (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m)); const double Unit = 12000, Turning = 5, Drum = .2;
            foreach (bool geared in new[] { false, true })
            {
                string where = geared ? "through a large gear" : "straight on"; double ratio = geared ? 5.5 : 1; int x0 = 40, up = 30, z = 0; var o = At(x0, z).AddCopy(0, up, 0); BlockPos P(int x, int y) => o.AddCopy(x, y, 0); void Solid(int x, int y) => ba.SetBlock(h.Id("game:rock-granite"), P(x, y));
                string Put(string code, int x, int y) { var b = sapi.World.GetBlock(new AssetLocation(code)); string why = ""; var sel = new BlockSelection { Position = P(x, y), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }; return b == null ? code + " is unknown" : b.TryPlaceBlock(sapi.World, who.Player, new ItemStack(b), sel, ref why) ? null : $"{code}: {why}"; }
                Solid(1, -1); var block = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south")); int mill = geared ? 5 : 2, high = geared ? 2 : 0; var wrong = new List<string>();
                if (geared) { Solid(4, 1); Solid(3, 0); Solid(3, 1); ba.SetBlock(h.Id("game:windmillrotor-wood-east"), P(mill, high)); wrong.Add(Put("game:woodenaxle-we", 4, 2)); ba.SetBlock(block.Id, P(0, 0)); wrong.Add(Put("game:woodenaxle-we", 1, 0)); wrong.Add(Put("game:angledgears-s", 2, 0)); wrong.Add(Put("game:woodenaxle-ud", 2, 1)); wrong.Add(Put("game:largegear3", 2, 2)); wrong.Add(Put("game:angledgears-s", 3, 2)); }
                else { ba.SetBlock(h.Id("game:windmillrotor-wood-east"), P(mill, high)); wrong.Add(Put("game:woodenaxle-we", 1, 0)); wrong.Add(Put("ropewerks:winch-north", 0, 0)); if (ba.GetBlock(P(0, 0)).Code.Path != "winch-south") { ba.SetBlock(0, P(0, 0)); ba.SetBlock(block.Id, P(0, 0)); ((BlockWinch)ba.GetBlock(P(0, 0))).tryConnect(sapi.World, who.Player, P(0, 0), WinchPower.End(block)); } }
                yield return .5; var rotor = ba.GetBlockEntity(P(mill, high))?.GetBehavior<BEBehaviorWindmillRotor>(); var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62); void Sails(int n) => len.SetValue(rotor, n); Sails(4); var winch = ba.GetBlockEntity(P(0, 0)) as WinchEntity; var pow = winch?.Power;
                Check($"{where}: windmill, axles{(geared ? " and gears" : "")} drive the winch", rotor != null && pow is { Joined: true }, $"rotor {rotor != null}, winch {winch != null}, joined {pow?.Joined}, {string.Join(", ", wrong.Where(w => w != null))}"); if (pow is not { Joined: true }) { Clean(); continue; }
                IEnumerable<double> Spin(double sec) { for (double t = 0; t < sec; t += .5) { Sails(4); yield return .5; } }
                foreach (var t in Spin(15)) yield return t; double free = pow.Turns, book = .6 * Turning * 60 / GameMath.TWOPI / ratio; Check($"{where}: without a load the drum's shaft makes its turns", Math.Abs(free / book - 1) < .08, $"{free:0.0} turns a minute, worked out {book:0.0}");
                // a stone on a chain, held by the brake, and then the shaft
                var sel = new BlockSelection { Position = P(0, 0), Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }; void Click() { block.OnBlockInteractStart(sapi.World, who.Player, sel); block.OnBlockInteractStop(.1f, sapi.World, who.Player, sel); }
                who.Slot.Itemstack = Coil("iron").Roll(30); Click(); var r = winch.Rope; if (r == null) { Check($"{where}: a coil goes on", false, $"{who.Told.LastOrDefault()}"); Clean(); continue; }
                void Down(double to) { for (double at = r.Length; at < to; at += .4) { atlas.SetRopeLength(r.Id, Math.Min(to, at + .4), r.Full); Run(.1); } atlas.SetRopeLength(r.Id, to, r.Full); Run(4); }
                foreach (var (stones, wind) in new[] { (1, .6), (1, .3) })
                {
                    gale = wind; var load = atlas.CreateBody("load", r.PointAt(0).AddCopy(0, 60, 6)); load.IsAnchored = true; for (int i = 0; i < stones; i++) load.SetBlock(0, -i, 0, "game:rock-granite"); double w = load.Mass * G; var ring = new Vec3d(.5, 1, .5); Down(14); load.IsAnchored = false; Place(load, load.Position + (r.PointAt(0).AddCopy(0, .1, 0) - load.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(load.Id, ring, new BlockPos(0, 0, 0, 0))); foreach (var t in Spin(3)) yield return t; double still = r.Length; bool braked = winch.Braked;
                    Click(); foreach (var t in Spin(5)) yield return t; double out0 = r.Length, y0 = load.Position.Y, sec0 = sapi.World.ElapsedMilliseconds / 1000.0; foreach (var t in Spin(6)) yield return t; double took = sapi.World.ElapsedMilliseconds / 1000.0 - sec0, reel = (out0 - r.Length) / took, rose = (load.Position.Y - y0) / took;
                    // the mill gives (wind - speed) times its sails, and the load takes its weight times the drum
                    double takes = w * Drum / Unit / ratio, speed = Math.Max(0, wind - takes), should = speed * Turning * Drum / ratio; bool lifts = speed > .02;
                    Check($"{where}: {load.Mass / 1000:0.0} t at {(wind > .5 ? "a stiff" : "half the")} wind {(lifts ? "come up as fast as the mill can" : "are too much for it, and stay where they are")}", braked && Math.Abs(reel - should) < Math.Max(.012, should * .15) && Math.Abs(rose - reel) < .03 && winch.Winding && atlas.Ropes.Contains(r), $"{pow.Turns:0.0} turns a minute, rope comes in at {reel:0.000} blocks a second (worked out {should:0.000}), the load rises at {rose:0.000}, that is {w * reel / 1000:0.0} kW; hung still at {still:0.0}, chain pulls {r.Tension / 9810:0.0} t");
                    Click(); double held = r.Length; foreach (var t in Spin(3)) yield return t; Check($"{where}: a click stops it, and the brake holds", winch.Braked && !winch.Winding && Math.Abs(r.Length - held) < .02, $"crept {r.Length - held:0.000} in five seconds, shaft back at {pow.Turns:0.0} turns"); atlas.TieRope(r.Id, false, RopeEnd.Loose()); atlas.RemoveBody(load.Id); yield return .2;
                }
                // nothing on it: all of it in, and then it stops by itself
                gale = .6; for (double at = r.Length; at > 2; at -= .4) { atlas.SetRopeLength(r.Id, Math.Max(2, at - .4), r.Full); Run(.1); } Run(2); foreach (var t in Spin(5)) yield return t; Click(); foreach (var t in Spin(geared ? 16 : 5)) yield return t; Check($"{where}: with all of it in it stops by itself", winch.Braked && !winch.Winding && r.Length < 1, $"{r.Length:0.00} blocks out, braked {winch.Braked}, winding {winch.Winding}, {pow.Turns:0.0} turns, reels {pow.Reels:0.000}, running {r.Running:0.000}, pull {r.Tension:0} N, the same rope {winch.Rope == r}");
                if (!geared)
                {   // the shaft is taken away while a stone hangs there
                    Down(8); var load = atlas.CreateBody("load", r.PointAt(0).AddCopy(0, 60, 6)); load.SetBlock(0, 0, 0, "game:rock-granite"); var ring = new Vec3d(.5, 1, .5); Place(load, load.Position + (r.PointAt(0).AddCopy(0, .1, 0) - load.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(load.Id, ring, new BlockPos(0, 0, 0, 0))); foreach (var t in Spin(2)) yield return t; Click(); foreach (var t in Spin(4)) yield return t; bool wound = winch.Winding; ba.SetBlock(0, P(1, 0)); ba.TriggerNeighbourBlockUpdate(P(1, 0)); yield return 1; double at = r.Length; yield return 3; Check($"{where}: the axle breaks, and the stone does not fall", wound && winch.Braked && Math.Abs(r.Length - at) < .03, $"was winding {wound}, braked {winch.Braked}, slipped {r.Length - at:0.000}"); atlas.RemoveBody(load.Id);
                }
                Clean(); yield return .5;
                void Clean() { Clear(); for (int x = -1; x <= 7; x++) for (int y = -2; y <= 4; y++) for (int k = -2; k <= 2; k++) { var q = P(x, y).AddCopy(0, 0, k); if (ba.GetBlock(q).Id != 0) ba.SetBlock(0, q); } }
            }
            gale = double.NaN; yield return .1;
        }

        /// <summary>One mill, three winches in a row on its shaft, each with a stone of its own and a lever of its own.</summary>
        IEnumerable<double> Rowed()
        {
            Gale(.6); Clear(); Blow(_ => new Vec3d()); yield return .1; var ba = sapi.World.BlockAccessor; var who = Person("miller", 990010); const double Unit = 12000, Turning = 5, Drum = .2; var o = At(40, 0).AddCopy(0, 30, 0); BlockPos P(int x, int y) => o.AddCopy(x, y, 0);
            var block = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south")); foreach (int x in new[] { 0, 1, 2 }) ba.SetBlock(block.Id, P(x, 0)); ba.SetBlock(h.Id("game:woodenaxle-we"), P(3, 0)); ba.SetBlock(h.Id("game:rock-granite"), P(3, -1)); ba.SetBlock(h.Id("game:windmillrotor-wood-east"), P(4, 0)); yield return .5;
            var rotor = ba.GetBlockEntity(P(4, 0)).GetBehavior<BEBehaviorWindmillRotor>(); var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62); IEnumerable<double> Spin(double sec) { for (double t = 0; t < sec; t += .5) { len.SetValue(rotor, 4); yield return .5; } }
            var w = new[] { 0, 1, 2 }.Select(x => (WinchEntity)ba.GetBlockEntity(P(x, 0))).ToArray(); Check($"three winches share one shaft", w.All(q => q.Power is { Joined: true }) && w.Select(q => q.Power.Network).Distinct().Count() == 1 && !w[0].Power.Through && w[1].Power.Through && w[2].Power.Through, $"joined {string.Join(" ", w.Select(q => q.Power?.Joined))}, crank gone {string.Join(" ", w.Select(q => q.Power?.Through))}"); if (w.Any(q => q.Power is not { Joined: true })) yield break;
            BlockSelection Sel(int x) => new() { Position = P(x, 0), Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }; void Click(int x) { block.OnBlockInteractStart(sapi.World, who.Player, Sel(x)); block.OnBlockInteractStop(.1f, sapi.World, who.Player, Sel(x)); } var stones = new List<ISubGridBody>(); var ring = new Vec3d(.5, 1, .5); var coil = (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-iron"));
            foreach (int x in new[] { 0, 1, 2 })
            {
                who.Slot.Itemstack = coil.Roll(30); Click(x); var r = w[x].Rope; for (double at = r.Length; at < (x == 1 ? 15 : 11); at += .4) { atlas.SetRopeLength(r.Id, at + .4, r.Full); Run(.1); } Run(4);
                var s = Load(r.PointAt(0).AddCopy(0, 60, 6), (0, 0, 0, "planks-aged-ud")); Place(s, s.Position + (r.PointAt(0).AddCopy(0, .1, 0) - s.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(s.Id, ring, new BlockPos(0, 0, 0, 0))); Run(3); stones.Add(s);
            }
            foreach (var t in Spin(12)) yield return t; double each = stones[0].Mass * G * Drum / Unit; int on = 0;
            foreach (int x in new[] { 1, 0, 2 })
            {
                Click(x); on++; foreach (var t in Spin(4)) yield return t; var was = w.Select(q => q.Rope.Length).ToArray(); double t0 = sapi.World.ElapsedMilliseconds / 1000.0; foreach (var t in Spin(4)) yield return t; double took = sapi.World.ElapsedMilliseconds / 1000.0 - t0; var reel = w.Select((q, i) => (was[i] - q.Rope.Length) / took).ToArray(); double should = (.6 - each * on) * Turning * Drum;
                Check($"{on} of the three winding at once", w.Select((q, i) => q.Winding ? Math.Abs(reel[i] / should - 1) < .15 : Math.Abs(reel[i]) < .002).All(b => b), $"{w[x].Power.Turns:0} turns a minute, they come in at {string.Join(", ", reel.Select(v => v.ToString("0.000")))} blocks a second (worked out {should:0.000} for those that are on)");
            }
            Clear(); for (int x = -1; x <= 6; x++) for (int y = -1; y <= 1; y++) ba.SetBlock(0, P(x, y)); gale = double.NaN; yield return .2;
        }
        static void Gale(double units)
        {
            gale = units; if (galeHooked) return; galeHooked = true;
            // Not where the wind is asked for: the game has long built that into whatever asks.
            new HarmonyLib.Harmony("hullsrobot.gale").Patch(HarmonyLib.AccessTools.Method(typeof(BEBehaviorWindmillRotor), "CheckWindSpeed"), postfix: new HarmonyLib.HarmonyMethod(typeof(Robot), nameof(OurGale)));
        }

        const double MillUnit = 12000, MillTurning = 5, MillDrum = .2;
        /// <summary>Turns a minute that a wind of so many blocks a second gives a mill with nothing on its shaft.</summary>
        static double MillTurns(double blow) => Math.Min(.6, blow / 15) * MillTurning * 60 / GameMath.TWOPI;

        /// <summary>Until the shaft turns no faster any more. How long that takes hangs on how quickly the server ticks, since the game speeds its shafts up tick by tick.</summary>
        static IEnumerable<double> Steady(System.Func<double> turns, System.Func<double, IEnumerable<double>> spin) { double was = -9; for (int i = 0, calm = 0; i < 40 && calm < 3; i++) { was = turns(); foreach (var t in spin(1.5)) yield return t; calm = Math.Abs(turns() - was) <= .1 ? calm + 1 : 0; } }

        /// <summary>A stone on a chain from the winch on a ship, over the side. Then the lever, and how fast it comes up.</summary>
        IEnumerable<double> MillHauls(ISubGridBody b, int wx, int wy, int wz, Somebody who, System.Func<double, IEnumerable<double>> spin, System.Func<double> units, string what)
        {
            var pos = atlas.LivePos(b.Id, wx, wy, wz); var winch = (WinchEntity)sapi.World.BlockAccessor.GetBlockEntity(pos); var block = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south")); var sel = new BlockSelection { Position = pos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) };
            void Click() { block.OnBlockInteractStart(sapi.World, who.Player, sel); block.OnBlockInteractStop(.1f, sapi.World, who.Player, sel); } var on = b.LocalToWorld(new Vec3d(wx + .5, wy, wz - .5)); who.Body.Pos.SetPos(on.X, on.Y, on.Z);
            who.Slot.Itemstack = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-iron"))).Roll(30); Click(); var r = winch.Rope; if (r == null) { Check($"{what}: a chain on the winch", false, $"no rope, in hand {who.Slot.Itemstack?.Collectible.Code}"); yield break; }
            for (double at = r.Length; at < 4; at += .4) { atlas.SetRopeLength(r.Id, at + .4, r.Full); Run(.1); } Run(2); var ring = new Vec3d(.5, 1, .5); var stone = Load(r.PointAt(0).AddCopy(0, 60, 6), (0, 0, 0, "planks-aged-ud")); Place(stone, stone.Position + (r.PointAt(0).AddCopy(0, .1, 0) - stone.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(stone.Id, ring, new BlockPos(0, 0, 0, 0))); foreach (var t in spin(4)) yield return t;
            Click(); foreach (var t in spin(4)) yield return t; double l0 = r.Length, y0 = stone.Position.Y, t0 = sapi.World.ElapsedMilliseconds / 1000.0; foreach (var t in spin(3)) yield return t; double took = sapi.World.ElapsedMilliseconds / 1000.0 - t0, reel = (l0 - r.Length) / took, rose = (stone.Position.Y - y0) / took, should = (Math.Min(.6, units()) - stone.Mass * G * MillDrum / MillUnit) * MillTurning * MillDrum;
            Check($"{what}: the wind hauls the load up", Math.Abs(reel / should - 1) < .15 && winch.Winding && rose > reel * .7, $"{stone.Mass:0} kg, {winch.Power.Turns:0.0} turns a minute, the chain comes in at {reel:0.000} blocks a second (worked out {should:0.000}), the load rises at {rose:0.000}, {r.Length:0.0} still out"); Click(); atlas.RemoveRope(r.Id); atlas.RemoveBody(stone.Id); yield return .2;
        }

        /// <summary>The game's own mill on the deck of a ship at anchor. It takes the wind that blows past her, along its axle, and hauls a stone up over the side.</summary>
        IEnumerable<double> MillAboard()
        {
            Gale(double.NaN); Clear(); double blow = 9; Vec3d dir = new(1, 0, 0); Blow(_ => dir * blow); yield return .2; var ba = sapi.World.BlockAccessor; var who = Person("miller", 990011); var b = Barge(60, .4, 13); yield return 1; b.IsAnchored = true;
            b.SetBlock(5, 5, 6, "ropewerks:winch-south"); b.SetBlock(6, 5, 6, "game:woodenaxle-we"); b.SetBlock(7, 5, 6, "game:windmillrotor-wood-east"); yield return 1; var rotor = ba.GetBlockEntity(atlas.LivePos(b.Id, 7, 5, 6))?.GetBehavior<BEBehaviorWindmillRotor>(); var winch = ba.GetBlockEntity(atlas.LivePos(b.Id, 5, 5, 6)) as WinchEntity;
            var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62); var gets = typeof(BEBehaviorWindmillRotor).GetField("windSpeed", (BindingFlags)62); IEnumerable<double> Spin(double sec) { for (double t = 0; t < sec; t += .5) { len.SetValue(rotor, 4); yield return .5; } }
            Check($"a mill, an axle and a winch on deck work together", rotor != null && winch?.Power is { Joined: true }, $"rotor {rotor != null}, joined {winch?.Power?.Joined}"); if (winch?.Power is not { Joined: true }) yield break; double Now() => (double)gets.GetValue(rotor); double Along(Vec3d v) => Math.Abs(v.Dot(b.DirectionToWorld(new Vec3d(1, 0, 0)))) / 15;
            foreach (var t in Spin(5)) yield return t; foreach (var t in Steady(() => winch.Power.Turns, Spin)) yield return t; Check($"at anchor it turns as fast as the wind lets it", Math.Abs(winch.Power.Turns / MillTurns(blow) - 1) < .1, $"{winch.Power.Turns:0.0} turns a minute in {blow:0.0} blocks a second of wind, worked out {MillTurns(blow):0.0}");
            double was = winch.Power.Turns; dir = new(0, 0, 1); foreach (var t in Spin(8)) yield return t; Check("wind from the side does nothing for it, it only runs down", Now() < .03 && winch.Power.Turns < was * .9, $"it gets {Now() * 100:0} % wind, {was:0.0} turns a minute became {winch.Power.Turns:0.0}"); dir = new(-1, 0, 0); foreach (var t in Spin(5)) yield return t; foreach (var t in Steady(() => winch.Power.Turns, Spin)) yield return t; Check("wind from behind turns it as well", Math.Abs(winch.Power.Turns / MillTurns(blow) - 1) < .1, $"{winch.Power.Turns:0.0} turns a minute");
            blow = 6; foreach (var t in Spin(2)) yield return t; foreach (var t in MillHauls(b, 5, 5, 6, who, Spin, () => blow / 15, "the game's mill aboard")) yield return t;
            // under way, before the wind and against it
            b.IsAnchored = false; b.Wake(); foreach (double way in new[] { 3.0, -3 })
            {
                dir = new(1, 0, 0); blow = 6; double seen = 0, book = 0; int n = 0; for (int k = 0; k < 60; k++) { b.LinearVelocity = new Vec3d(way, b.LinearVelocity.Y, 0); b.AngularVelocity = new Vec3d(); len.SetValue(rotor, 4); yield return .05; if (k > 35) { seen += Now(); book += Along(new Vec3d(blow - way, 0, 0)); n++; } }
                Check(way > 0 ? "sailing with the wind she takes it out of the sails" : "sailing against it she puts more into them", Math.Abs(seen / book - 1) < .1, $"the ship goes {way:0.0}, the wind {blow:0.0} blocks a second: the mill gets {seen / n * 100:0} % wind, worked out {book / n * 100:0} %");
            }
            Clear(); yield return .2;
        }

        /// <summary>The mill head: on a mast aboard, whichever way the wind comes and the ship lies, and on land.</summary>
        IEnumerable<double> Headed()
        {
            Gale(double.NaN); Clear(); double blow = 9; Vec3d dir = new(1, 0, 0); Blow(_ => dir * blow); yield return .2; var ba = sapi.World.BlockAccessor; var who = Person("miller", 990012); var b = Barge(60, .4, 13); yield return 1; b.IsAnchored = true;
            b.SetBlock(5, 5, 6, "ropewerks:winch-south"); b.SetBlock(6, 5, 6, "game:woodenaxle-we"); b.SetBlock(7, 5, 6, "game:angledgears-wu"); for (int y = 6; y < 10; y++) b.SetBlock(7, y, 6, "game:woodenaxle-ud"); b.SetBlock(7, 10, 6, "horizonshulls:millhead"); yield return 1;
            var at = atlas.LivePos(b.Id, 7, 10, 6); var head = ba.GetBlockEntity(at)?.GetBehavior<HorizonsHulls.MillHead>(); var winch = ba.GetBlockEntity(atlas.LivePos(b.Id, 5, 5, 6)) as WinchEntity; Check($"head, mast, gears and winch are one machine", head?.Network != null && winch?.Power?.Network == head.Network, $"head {head != null}, its network {head?.Network?.networkId}, the winch's {winch?.Power?.Network?.networkId}, blocks in it {head?.Network?.nodes.Count}"); if (head?.Network == null) yield break;
            var sail = sapi.World.GetItem(new AssetLocation("game:sail")); bool Sail() { who.Slot.Itemstack = new ItemStack(sail, 4); return head.Block.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }) && who.Slot.Itemstack == null; }
            int set = 0; while (set < 6 && Sail()) set++; Check("it takes as many sails as there is room for", set == 4 && head.Sails == 4, $"{set} lengths, five blocks above the winch (the fifth would hit it)"); IEnumerable<double> Wait(double sec) { for (double t = 0; t < sec; t += .5) yield return .5; }
            foreach (double from in new[] { 0.0, 90, 200, 20 })
            {
                double a = from * GameMath.DEG2RAD; dir = new(-Math.Cos(a), 0, -Math.Sin(a)); foreach (var t in Wait(8)) yield return t; foreach (var t in Steady(() => winch.Power.Turns, Wait)) yield return t; double off = Math.Abs(GameMath.AngleRadDistance((float)head.Yaw, (float)a)) * GameMath.RAD2DEG;
                Check($"it turns into the wind that comes from {from:0} degrees", off < 6 && head.Wind > .58 && Math.Abs(winch.Power.Turns / MillTurns(blow) - 1) < .12, $"{off:0.0} degrees off, gets {head.Wind * 100:0} % wind, {winch.Power.Turns:0.0} turns a minute at the winch (worked out {MillTurns(blow):0.0})");
            }
            blow = 6; dir = new(0, 0, 1); foreach (var t in Wait(8)) yield return t; foreach (var t in MillHauls(b, 5, 5, 6, who, Wait, () => blow / 15, "wind from the side, with a head that turns")) yield return t;
            // the ship swings, the head does not mind
            b.IsAnchored = false; b.Wake(); double least = 9, turned = 0; for (int k = 0; k < 200; k++) { b.AngularVelocity = new Vec3d(0, .15, 0); b.LinearVelocity = new Vec3d(0, b.LinearVelocity.Y, 0); turned += .15 * .05; yield return .05; if (k > 40) least = Math.Min(least, head.Wind / (blow / 15)); } Check("while the ship swings round it stays in the wind", least > .85, $"turned about {turned * GameMath.RAD2DEG:0} degrees in ten seconds, never less than {least * 100:0} % of the wind");
            // a calm, and something in the way
            b.IsAnchored = true; dir = new(); foreach (var t in Wait(1.5)) yield return t; double still = head.Yaw; foreach (var t in Wait(2)) yield return t; Check("in a calm it stays as it is", Math.Abs(head.Yaw - still) < 1e-6 && head.Wind < .01, $"wind {head.Wind * 100:0} %"); b.SetBlock(9, 10, 6, "horizonshulls:planking-oak"); yield return .3; Check("something in the way is noticed", head.Blocked(4) && !head.Blocked(1), $"a board two blocks beside it: four lengths blocked {head.Blocked(4)}, one length {head.Blocked(1)}"); Clear(); yield return .2;
        }
        /// <summary>Whatever the turning sails strike shreds them, from the tips inward: a board of the ship, a rock she lies beside, something that hangs there.</summary>
        IEnumerable<double> Shredded()
        {
            Gale(double.NaN); Clear(); double blow = 9; Vec3d dir = new(-1, 0, 0); Blow(_ => dir * blow); yield return .2; var ba = sapi.World.BlockAccessor; var who = Person("miller", 990014); var b = Barge(60, .4, 13); yield return 1; b.IsAnchored = true;
            b.SetBlock(5, 5, 6, "ropewerks:winch-south"); b.SetBlock(6, 5, 6, "game:woodenaxle-we"); b.SetBlock(7, 5, 6, "game:angledgears-wu"); for (int y = 6; y < 10; y++) b.SetBlock(7, y, 6, "game:woodenaxle-ud"); b.SetBlock(7, 10, 6, "horizonshulls:millhead"); yield return 1;
            var at = atlas.LivePos(b.Id, 7, 10, 6); var head = ba.GetBlockEntity(at)?.GetBehavior<HorizonsHulls.MillHead>(); var winch = ba.GetBlockEntity(atlas.LivePos(b.Id, 5, 5, 6)) as WinchEntity; var sail = sapi.World.GetItem(new AssetLocation("game:sail")); if (head == null) { Check("a mill head stands aboard", false, $"none"); yield break; }
            void Sew(int n) { for (int i = 0; i < 6 && head.Sails < n; i++) { who.Slot.Itemstack = new ItemStack(sail, 4); head.Block.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }); } }
            int Cloth() => sapi.World.LoadedEntities.Values.OfType<EntityItem>().Sum(e => e.Itemstack?.Collectible.Code.Path == "sail" ? e.Itemstack.StackSize : 0);
            // a place on the circle the tips run through, so far out to the side of the hub and in the plane of the sails, on the ship's grid
            Vec3d On(double r) { double x = Math.Cos(head.Yaw), z = Math.Sin(head.Yaw); return new Vec3d(7.5 + .75 * x - z * r, 10.5, 6.5 + .75 * z + x * r); }
            IEnumerable<double> Wait(double sec) { for (double t = 0; t < sec; t += .25) yield return .25; }
            Sew(4); foreach (var t in Wait(12)) yield return t; double full = winch.Power.Turns; Check("with room all round it keeps its sails", head.Sails == 4 && full > 5, $"{head.Sails} lengths, {full:0} turns a minute, wind {head.Wind * 100:0} %");
            foreach (var (what, r) in new[] { ("a board of the ship herself", 3.0), ("a rock she lies beside", 4.0), ("a stone that hangs there", 2.0) })
            {
                Sew(4); foreach (var t in Wait(1.5)) yield return t; int had = head.Sails, lay = Cloth(); var p = On(r); var w = b.LocalToWorld(p); ISubGridBody stone = null; var cell = new Vec3i((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z)); var rock = new BlockPos((int)Math.Floor(w.X), (int)Math.Floor(w.Y), (int)Math.Floor(w.Z), 0);
                if (what.Contains("board")) b.SetBlock(cell.X, cell.Y, cell.Z, "horizonshulls:planking-oak"); else if (what.Contains("rock")) ba.SetBlock(h.Id("game:rock-granite"), rock); else { stone = atlas.CreateBody("stone", w); stone.SetBlock(0, 0, 0, "game:rock-granite"); stone.IsAnchored = true; Place(stone, stone.Position + (w - stone.LocalToWorld(new Vec3d(.5, .5, .5)))); }
                double t0 = 0; while (head.Sails == had && t0 < 5) { yield return .05; t0 += .05; } yield return .3; int left = head.Sails, got = Cloth() - lay; foreach (var t in Wait(6)) yield return t; double turns = winch.Power.Turns;
                Check($"{what}, {r:0} blocks out, shreds the sails that reach it", had == 4 && left < r && left >= r - 2 && head.Sails == left && got == (4 - left) * 2 && t0 < 1, $"after {t0:0.00} s {left} of {had} lengths are left, {got} pieces of cloth lie about, then {turns:0} turns a minute");
                if (stone != null) atlas.RemoveBody(stone.Id); else if (what.Contains("rock")) ba.SetBlock(0, rock); else b.SetBlock(cell.X, cell.Y, cell.Z, "game:air"); yield return .3;
            }
            // the game's own windmill aboard: she is carried against a cliff
            b.SetBlock(7, 10, 6, "game:air"); for (int y = 5; y < 10; y++) b.SetBlock(7, y, 6, "game:air"); yield return .5; b.SetBlock(6, 10, 6, "game:woodenaxle-we"); b.SetBlock(7, 10, 6, "game:windmillrotor-wood-east"); yield return 1; var rotor = ba.GetBlockEntity(at)?.GetBehavior<BEBehaviorWindmillRotor>(); var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62); if (rotor == null) { Check("the game's windmill stands aboard", false, $"{ba.GetBlock(at).Code}, {ba.GetBlockEntity(at)?.GetType().Name}"); yield break; } len.SetValue(rotor, 4); foreach (var t in Wait(4)) yield return t; int kept = rotor.SailLength;
            var c = b.LocalToWorld(new Vec3d(7.5, 10.5, 9.5)); var cliff = new BlockPos((int)Math.Floor(c.X), (int)Math.Floor(c.Y), (int)Math.Floor(c.Z), 0); ba.SetBlock(h.Id("game:rock-granite"), cliff); foreach (var t in Wait(2.5)) yield return t; Check("the game's own windmill aboard loses its sails on a cliff as well", kept == 4 && rotor.SailLength is 1 or 2, $"{kept} lengths, a rock three blocks out leaves {rotor.SailLength}"); ba.SetBlock(0, cliff);
            var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 300; i++) atlas.RoomToTurn(at, new Vec3d(.5, .5, .5), new Vec3d(1, 0, 0), 5.4); Check("looking round costs next to nothing", sw.Elapsed.TotalMilliseconds / 300 < .3, $"{sw.Elapsed.TotalMilliseconds / 300:0.000} ms for the longest sails aboard, twice a second"); Clear(); yield return .2;
        }
        /// <summary>The same head on a mast on land, put on by hand.</summary>
        IEnumerable<double> HeadedAshore()
        {
            Gale(double.NaN); Clear(); double blow = 9; Vec3d dir = new(1, 0, 0); Blow(_ => dir * blow); yield return .2; var ba = sapi.World.BlockAccessor; var who = Person("miller", 990013); var sail = sapi.World.GetItem(new AssetLocation("game:sail")); IEnumerable<double> Wait(double sec) { for (double t = 0; t < sec; t += .5) yield return .5; }
            var o = At(40, 0).AddCopy(0, 30, 0); BlockPos P(int x, int y) => o.AddCopy(x, y, 0); ba.SetBlock(sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south")).Id, P(0, 0)); ba.SetBlock(h.Id("game:woodenaxle-we"), P(1, 0)); ba.SetBlock(h.Id("game:angledgears-wu"), P(2, 0)); for (int y = 1; y < 6; y++) ba.SetBlock(h.Id("game:woodenaxle-ud"), P(2, y)); ba.SetBlock(h.Id("game:rock-granite"), P(1, -1)); yield return .3;
            who.Slot.Itemstack = new ItemStack(sapi.World.GetBlock(new AssetLocation("horizonshulls:millhead"))); string fail = ""; bool put = sapi.World.GetBlock(new AssetLocation("horizonshulls:millhead")).TryPlaceBlock(sapi.World, who.Player, who.Slot.Itemstack, new BlockSelection { Position = P(2, 6), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref fail); yield return .5; int set = 0; var at = P(2, 6); var head = ba.GetBlockEntity(at)?.GetBehavior<HorizonsHulls.MillHead>(); var winch = ba.GetBlockEntity(P(0, 0)) as WinchEntity;
            bool Sail() { who.Slot.Itemstack = new ItemStack(sail, 4); return head.Block.OnBlockInteractStart(sapi.World, who.Player, new BlockSelection { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }) && who.Slot.Itemstack == null; }
            Check("on land, put on by hand, it joins as well", put && head?.Network != null && winch?.Power?.Network == head.Network, $"placed {put} {fail}, network {head?.Network?.networkId} and {winch?.Power?.Network?.networkId}"); if (head?.Network != null) { while (set < 6 && Sail()) set++; foreach (var t in Wait(5)) yield return t; foreach (var t in Steady(() => winch.Power.Turns, Wait)) yield return t; Check("and turns in the game's wind", set >= 4 && Math.Abs(winch.Power.Turns / MillTurns(blow) - 1) < .12, $"{set} lengths, {winch.Power.Turns:0.0} turns a minute, worked out {MillTurns(blow):0.0}"); }
            int before = sapi.World.LoadedEntities.Values.OfType<EntityItem>().Sum(e => e.Itemstack?.Collectible.Code.Path == "sail" ? e.Itemstack.StackSize : 0); ba.BreakBlock(at, null); yield return .3; int got = sapi.World.LoadedEntities.Values.OfType<EntityItem>().Sum(e => e.Itemstack?.Collectible.Code.Path == "sail" ? e.Itemstack.StackSize : 0) - before; Check("broken, it gives its sails back", got == set * 4, $"{got} sails");
            for (int x = -1; x <= 3; x++) for (int y = -1; y <= 6; y++) ba.SetBlock(0, P(x, y)); Clear(); yield return .2;
        }
    }
}
