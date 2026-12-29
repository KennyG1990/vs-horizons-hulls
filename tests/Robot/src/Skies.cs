using System;
using System.Collections.Generic;
using System.Linq;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>The air gets thinner with height: less lift, less push, and a height that a heavy ship does not get over.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> Skies()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var s = Flyer(45, h.Surface, 0); Up(s, 12); int sea = sapi.World.SeaLevel, top = sapi.World.BlockAccessor.MapSizeY; Log($"sea at {sea}, the world is {top} high, ship {s.Body.Mass / 1000:0.0} t, lifts {s.MostLift / 1000:0.0} t at most");
            double Real(double c, double up) => 101325 * Math.Exp(-up * 25 / 8400) / (287.05 * (c + 273.15)); yield return .05; double low = 0, first = 0, warm = 0, cools = 0;
            foreach (double up in new[] { 10.0, 40, 80, 120 })
            {
                if (sea + up > top - 60) break; Place(s.Body, new Vec3d(s.Body.Position.X, sea + up, s.Body.Position.Z)); s.Body.LinearVelocity = new Vec3d(); s.Body.IsAnchored = true; Run(40); s.Body.IsAnchored = false; var bag = s.Body.Bags[0]; double at = s.Body.Position.Y - sea, book = bag.Volume * (Real(bag.Outside, at) - Real(bag.MaxCelsius, at)); if (first == 0) (first, low, warm) = (bag.MostLiftKg, s.Body.AirDensity, bag.Outside); else cools = (warm - bag.Outside) / (up - 10);
                Check($"the air at {up:0} blocks above the sea", Math.Abs(bag.MostLiftKg / book - 1) < .01 && Math.Abs(s.Body.AirDensity / (Real(bag.Outside, at)) - 1) < .03, $"{s.Body.AirDensity / low * 100:0} % as thick as down there, the balloon lifts {bag.MostLiftKg / 1000:0.0} t at most (worked out {book / 1000:0.0}), {bag.Outside:0} degrees outside"); yield return .05;
            }
            // a ship with a fifth to spare gets so far up and no further
            Clear(); s = Flyer(45, h.Surface, 0); Up(s, 12); var free = s.Body.GetBlockPositions().Where(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).Contains("plywood") && s.Body.GetBlockCode(p.X, p.Y + 1, p.Z) == null).Select(p => p.UpCopy()).ToList(); int crates = 0; while (s.MostLift / s.Body.Mass > 1.2 && crates < free.Count) { var p = free[(crates++ * 7) % free.Count]; s.Body.SetBlock(p.X, p.Y, p.Z, s.MostLift - s.Body.Mass * 1.2 > 4000 ? "game:rock-granite" : "horizonshulls:planking-oak"); if (crates % 5 == 0) Run(1, () => Keep(s)); }
            double spare = s.MostLift / s.Body.Mass, told = AtlasCore.Physics.Air.Climbs(spare, s.Body.OutsideCelsius, 120, s.Body.Position.Y, top, s.Warmer), from = s.Body.Position.Y, high = from, t = 0; Run(5, () => Keep(s)); s.Climb = 1; double sum = 0; int n = 0; while (t < 1100) { Run(20, () => { Keep(s); high = Math.Max(high, s.Body.Position.Y); if (t >= 600) { sum += s.Body.Position.Y; n++; } }); t += 20; if (t % 100 == 0) yield return .05; } s.Climb = 0;          // it overshoots and swings about its height for a while, so the middle of that counts
            double reached = sum / n - from, book2 = 0; { double at = from - sea, hold = s.Body.Mass / s.Body.Bags.Sum(b => b.Volume); while (book2 < 250 && Real(warm - cools * (at + book2 - 10) + 110 * Math.Clamp((from + book2 - (top - 56)) / 32.0, 0, 1), at + book2) - Real(120, at + book2) > hold) book2 += .5; } Run(40, () => Keep(s));
            Check("a ship with a fifth of its lift to spare has a height it does not get over", Math.Abs(reached / book2 - 1) < .1 && Math.Abs(told / reached - 1) < .12, $"{crates} crates aboard, {spare:0.00} times its weight at the start, swings about {reached:0} blocks up (worked out {book2:0}), never above {high - from:0}, the pilot is told {told:0}, there the balloon lifts {s.MostLift / s.Body.Mass:0.00} times its weight at most, {s.Celsius:0} degrees inside and {s.Body.OutsideCelsius:0} outside"); Clear(); yield return .1;
        }

        /// <summary>Holds Space until the ship will come to rest about so many blocks up, and lets it level off. A cold balloon takes minutes. Says how long it took.</summary>
        double Up(Ship s, double high, double most = 900)
        {
            var ba = sapi.World.BlockAccessor; double t = 0; s.Climb = 1; while (t < most && !(s.Flying && s.Height(ba) + Math.Max(0, s.Body.LinearVelocity.Y) * 11 > high)) { Run(.5, () => Keep(s)); t += .5; } s.Climb = 0; double up = t; Run(60, () => Keep(s)); return up;
        }

        /// <summary>How a ship feels in the hand. Only told, not judged.</summary>
        IEnumerable<double> Feel()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var clock = System.Diagnostics.Stopwatch.StartNew(); var s = Flyer(45, h.Surface, 0); if (s == null) { Log($"FEEL no ship"); yield break; } var b = s.Body; Log($"ship of {b.BlockCount} blocks launched in {clock.ElapsedMilliseconds} ms, weighs {b.Mass:0} kg, moves {b.Moves / 1000:0.0} t, lift at {b.Bags[0].LocalCentre.X:0.0} {b.Bags[0].LocalCentre.Y:0.0} {b.Bags[0].LocalCentre.Z:0.0}, weight at {b.WeightAt.X:0.0} {b.WeightAt.Y:0.0} {b.WeightAt.Z:0.0}, turns about {b.LocalCenterOfMass.X:0.0} {b.LocalCenterOfMass.Y:0.0} {b.LocalCenterOfMass.Z:0.0}, bag {b.Bags.Sum(q => q.Volume):0}, lifts at most {s.MostLift:0}, air {b.AirDensity:0.000}, {b.OutsideCelsius:0} degrees outside"); yield return .05;
            var ba = sapi.World.BlockAccessor; var trail = new List<string>(); s.Climb = 1; double t0 = 0; for (; t0 < 900 && !(s.Flying && s.Height(ba) > 15); t0 += .5) { Run(.5, () => Keep(s)); if (t0 % 30 == 0) trail.Add($"{t0:0}s {s.Celsius:0}C lifts {s.Lift:0} up {s.Height(ba):0.0} at {b.LinearVelocity.Y:0.0}"); if (t0 % 60 == 0) yield return .02; } s.Climb = 0; Log($"FEEL warming up and off: {string.Join(" | ", trail)}"); clock.Restart(); double y0 = b.Position.Y, top = y0, low = 999; trail.Clear(); for (int i = 0; i < 24; i++) { Run(5, () => { Keep(s); top = Math.Max(top, b.Position.Y); if (i > 8) low = Math.Min(low, b.Position.Y); }); trail.Add($"{b.Position.Y - y0:0.0}"); } Log($"FEEL space let go: runs on {top - y0:0.0}, then every 5 s {string.Join(" ", trail)}; {clock.ElapsedMilliseconds / 2400.0:0.00} ms a tick, tilt {Tilt(b):0.0}"); yield return .05;
            double Fast() => new Vec3d(b.LinearVelocity.X, 0, b.LinearVelocity.Z).Length(); string Series(double[] at) { var said = new List<string>(); double t = 0; foreach (double e in at) { Run(e - t, () => Keep(s)); t = e; said.Add($"{e:0}s {Fast():0.0}"); } return string.Join(", ", said); }
            s.SetSteam(1); Log($"FEEL full steam: {Series(new[] { 5.0, 10, 20, 40, 80, 160 })}, tilt {Tilt(b):0.0}, pushes {s.Thrust:0} N, shaft {s.ShaftSpeed * 60 / GameMath.TWOPI:0} a minute, height {b.Position.Y - y0:0.0}"); yield return .05; double way = 0, sec = 0, cruise = Fast(); s.SetSteam(-.5); while (s.Speed > .1 && sec < 300) { Run(.5, () => { Keep(s); way += Fast() * .05; }); sec += .5; } Log($"FEEL full astern at {cruise:0.0}: stands after {way:0} blocks, {sec:0} s"); yield return .05;
            s.SetSteam(1); Run(60, () => Keep(s)); s.SetRudder(1); trail.Clear(); foreach (int k in new[] { 5, 10, 20, 40, 60 }) { Run(k is 5 or 10 ? 5 : k == 20 ? 10 : 20, () => Keep(s)); trail.Add($"{k}s {b.AngularVelocity.Y * GameMath.RAD2DEG:0.0}"); } Log($"FEEL hard rudder, degrees a second: {string.Join(", ", trail)} at {Fast():0.0}, tilt {Tilt(b):0.0}"); s.SetRudder(0); double r0 = Math.Abs(b.AngularVelocity.Y), rt = 0; while (Math.Abs(b.AngularVelocity.Y) > r0 * .2 && rt < 300) { Run(.5, () => Keep(s)); rt += .5; } Log($"FEEL rudder back: the turn is down to a fifth after {rt:0} s"); yield return .05;
            // the clockwork: a new heading, a speed, a spot in a breeze
            s.SetSteam(.6); Run(60, () => Keep(s)); double turnTo = s.Bearing + Math.PI / 2; s.Man.Hold(Holds.Heading); s.Man.Heading = Ship.Wrap(turnTo); trail.Clear(); double worst = 0, there = 0; for (int i = 0; i < 24; i++) { Run(5, () => { Keep(s); double off = Ship.Wrap(turnTo - s.Bearing) * GameMath.RAD2DEG; worst = Math.Min(worst, off); if (Math.Abs(off) > 3) there = i * 5; }); trail.Add($"{Ship.Wrap(turnTo - s.Bearing) * GameMath.RAD2DEG:0}"); } Log($"FEEL a quarter turn, degrees left every 5 s: {string.Join(" ", trail)}; past it by {-worst:0.0}, on it after {there:0} s, rudder can change it by {s.TurnPower * GameMath.RAD2DEG:0.00} a second each second"); yield return .05;
            s.Man.Speed = 4; s.Man.Hold(Holds.Speed); s.Man.Speed = 4; trail.Clear(); for (int i = 0; i < 16; i++) { Run(10, () => Keep(s)); trail.Add($"{s.Airspeed:0.0}"); } Log($"FEEL hold a speed of 4: {string.Join(" ", trail)}"); yield return .05;
            foreach (double breeze in new[] { 0.0, 2, 3, 4.5 })
            {
                s.Man.Release(s.Man.On); s.SetSteam(0); s.SetRudder(0); double way0 = breeze * .9; Blow(_ => new Vec3d(breeze, 0, breeze * .3)); Run(30, () => Keep(s)); b.LinearVelocity = new Vec3d(); var spot = new Vec3d(h.O.X + 60, b.Position.Y, h.O.Z); Place(b, spot); s.Man.Hold(Holds.Place); trail.Clear(); double furthest = 0; for (int i = 0; i < 40; i++) { Run(10, () => { double d = b.Position.HorizontalSquareDistanceTo(spot.X, spot.Z); if (i > 24) furthest = Math.Max(furthest, Math.Sqrt(d)); }); if (i % 2 == 1) trail.Add($"{Math.Sqrt(b.Position.HorizontalSquareDistanceTo(spot.X, spot.Z)):0}"); if (i % 10 == 0) yield return .02; } Log($"FEEL hold the spot in a breeze of {breeze:0}: off every 20 s {string.Join(" ", trail)}; in the end never more than {furthest:0.0}, height off {b.Position.Y - spot.Y:0.0}"); yield return .05;
            }
            s.Man.Release(s.Man.On); Blow(_ => new Vec3d());
            s.SetSteam(0); Run(60, () => Keep(s)); b.LinearVelocity = new Vec3d(); Blow(_ => new Vec3d(4.5, 0, 0)); Log($"FEEL a breeze of 4.5 comes up: {Series(new[] { 10.0, 20, 40, 80, 160 })}, tilt {Tilt(b):0.0}"); double y1 = b.Position.Y; s.Climb = -1; Run(20, () => Keep(s)); Log($"FEEL twenty seconds of sinking: {b.LinearVelocity.Y:0.0} blocks a second, {b.Position.Y - y1:0.0} blocks"); Clear(); yield return .1;
        }
        /// <summary>Does it make sense? Things everybody knows, and what they weigh in real life, from and to. A person can lift a chest and not a block of oak. Some things are bigger in the game than ours: its watering can is half a metre wide.</summary>
        static readonly (string Code, double From, double To)[] known =
        {
            ("game:planks-oak-ud", 650, 800), ("game:planks-kapok-ud", 280, 360), ("game:planks-ebony-ud", 950, 1150), ("game:log-placed-pine-ud", 450, 560), ("game:plankslab-oak-down-free", 325, 400), ("game:rock-granite", 2500, 2800), ("game:soil-medium-none", 1300, 1900), ("game:metalblock-new-plain-iron", 7000, 8000), ("game:glacierice", 780, 950),
            ("game:chest-east", 20, 60), ("game:trunk-east", 30, 90), ("game:barrel", 25, 140), ("game:storagevessel-red-fired", 30, 120), ("game:wateringcan-red-fired", 1, 25), ("game:woodbucket", 2, 10), ("game:clayplanter-red-fired", 5, 45), ("game:crock-red-fired", 1, 7), ("game:chair-aged", 3, 25), ("game:slantedroofing-blackclay-east-free", 40, 120), ("game:chute-straight-ns", 3, 30), ("game:toolrack-north", 2, 15), ("game:rock-peridotite", 2900, 3400), ("game:metalblock-new-plain-gold", 19000, 19500), ("game:hay-normal-ud", 60, 350), ("game:supportbeam-oak", 15, 60), ("game:anvil-iron", 100, 900), ("game:quern-granite", 60, 1300), ("game:ladder-wood-oak-north", 4, 25),
            ("game:torch-basic-lit-up", .2, 2), ("game:lantern-large-up", 1, 18), ("game:oillamp-red-up", .2, 2), ("game:bed-wood-head-north", 15, 80), ("game:woodenfence-oak-empty-free", 2, 80), ("game:woodenaxle-ud", 5, 20), ("game:windmillrotor-wood-east", 60, 200), ("game:door-solid-oak", 30, 90), ("game:glasspane-leaded-oak-ns", 5, 60), ("game:table-normal", 10, 60), ("game:shelf-normal-north", 4, 40),
            ("horizonshulls:planking-oak", 35, 60), ("horizonshulls:planking-kapok", 15, 28), ("horizonshulls:plywood-kapok", 3, 8), ("horizonshulls:plywood-oak", 6, 14), ("horizonshulls:sheet-iron", 8, 14), ("horizonshulls:plywood-pine", 5, 12), ("horizonshulls:timber-oak", 6, 16), ("horizonshulls:engine-north", 200, 900), ("horizonshulls:balloon-plain", .1, .5), ("horizonshulls:helm-north", 15, 60), ("horizonshulls:propeller-north", 15, 60)
        };

        IEnumerable<double> Heavy()
        {
            int wrong = 0, missing = 0; foreach (var (code, from, to) in known)
            {
                var q = sapi.World.GetBlock(new AssetLocation(code)); if (q == null || q.Id == 0) { missing++; Log($"no such block {code}"); continue; } double kg = AtlasCore.Physics.Weights.Of(q, q.CollisionBoxes); if (kg < from || kg > to) { wrong++; Log($"WRONG {code} weighs {kg:0.#} kg, real ones {from:0.#} to {to:0.#}"); } else Log($"right {code} {kg:0.#} kg ({from:0.#} to {to:0.#})");
            }
            // a block of granite, half of it chiselled away, then a quarter of oak put back in
            Clear(); var b = atlas.CreateBody("chisel", At(40, 0).ToVec3d().Add(0, 20, 0)); b.IsAnchored = true; b.SetBlock(0, 0, 0, "game:rock-granite"); b.SetBlock(4, 0, 0, sapi.World.Blocks.First(q => q is Vintagestory.GameContent.BlockChisel && q.EntityClass != null).Code.ToString()); yield return .5; var live = sapi.World.BlockAccessor.GetBlockEntity(atlas.LivePos(b.Id, 4, 0, 0)) as Vintagestory.GameContent.BlockEntityChisel;
            if (live == null) Check("a chiselled block can be weighed", false, $"no block entity at {atlas.LivePos(b.Id, 4, 0, 0)}"); else { int g = sapi.World.GetBlock(new AssetLocation("game:rock-granite")).Id, oak = sapi.World.GetBlock(new AssetLocation("game:planks-oak-ud")).Id; double whole = 2700; live.WasPlaced(sapi.World.Blocks[g], "x"); void Carve(params uint[] cubes) { live.VoxelCuboids = cubes.ToList(); live.BlockIds = new[] { g, oak }; live.MarkDirty(true); sapi.World.BlockAccessor.GetChunkAtBlockPos(live.Pos)?.MarkModified(); }
                double Now() => (b as AtlasCore.Physics.SubGridBody).TryGetCell(4, 0, 0, out var c) ? c.CellMassKg : -1; Carve(Vintagestory.GameContent.BlockEntityMicroBlock.ToUint(0, 0, 0, 16, 8, 16, 0)); yield return .5; double half = Now(); Carve(Vintagestory.GameContent.BlockEntityMicroBlock.ToUint(0, 0, 0, 16, 8, 16, 0), Vintagestory.GameContent.BlockEntityMicroBlock.ToUint(0, 8, 0, 16, 12, 16, 1)); yield return .5; double mixed = Now(); Check("half a block of stone weighs half, and oak in it counts as oak", Math.Abs(half - whole / 2) < 5 && Math.Abs(mixed - whole / 2 - 755 / 4.0) < 5, $"whole {whole:0}, half {half:0}, with a quarter of oak {mixed:0} (worked out {whole / 2 + 755 / 4.0:0})"); } Clear();
            Check("everyday things weigh what they really weigh", wrong == 0, $"{known.Length - missing} looked at, {wrong} make no sense"); yield return .05; var said = new HashSet<string>(); int n = 0;
            foreach (var q in sapi.World.Blocks.OrderBy(q => q?.Code?.ToString()))
            {
                if (q?.Code == null || q.Id == 0 || q.ForFluidsLayer) continue; double kg = AtlasCore.Physics.Weights.Of(q, q.CollisionBoxes); if (said.Add($"{q.Code.Domain}:{q.FirstCodePart()} {kg:0}")) Log($"HEAVY {q.BlockMaterial} {q.Code} {kg:0.##} kg fill {AtlasCore.Physics.Weights.Volume(q.CollisionBoxes):0.00} density {q.MaterialDensity} class {q.GetType().Name} be {q.EntityClass}"); if (++n % 3000 == 0) yield return .02;
            }
        }
        IEnumerable<double> Lying()
        {
            Clear(); Calm(); var s = Flyer(30, h.Surface, 0); void Tell(string when) => Log($"LIE {when}: corner {s.Body.LocalToWorld(new Vec3d()).Y - h.Surface:0.00}, middle {s.Body.Position.Y - h.Surface:0.00}, x {s.Body.Position.X - h.O.X:0.0}, local {s.Body.LocalCenterOfMass.X:0.0} {s.Body.LocalCenterOfMass.Y:0.0}, lift {s.Lift:0} of {s.Mass:0}, moves {s.Moves:0}, {s.Celsius:0}C, flying {s.Flying}, under {s.Body.SubmergedBlocks:0.0}, vent {s.Vent:0.0}, tilt {Tilt(s.Body):0.0}, v {s.Body.LinearVelocity.X:0.00} {s.Body.LinearVelocity.Y:0.00}, ground {s.Body.OnGround}, anchor rope {s.AnchorRope:0.0}, hawse {s.Hawse.Y - h.Surface:0.0}");
            Tell("new"); Run(1); Tell("1 s"); Run(5); Tell("6 s"); yield return .1; bool down = s.DropAnchor(sapi.World.BlockAccessor, 32); Tell($"anchor {down}"); s.Throttle = .5; for (int i = 0; i < 6; i++) { Run(15, () => Keep(s)); Tell($"engine {i * 15 + 15} s"); } Log($"LIE tag {s.Body.Tags.GetValueOrDefault(Ship.AnchorTag)} hawse {s.Hawse}"); Clear(); yield return .1;
        }
        /// <summary>Holding a spot, second by second.</summary>
        IEnumerable<double> Hold(double speed, double from)
        {
            Clear(); double a = from * GameMath.DEG2RAD; Blow(_ => new Vec3d(speed * Math.Cos(a), 0, speed * Math.Sin(a))); var s = Flyer(45, h.Surface, 0); Up(s, 12); s.Man.Hold(Holds.Place); var spot = s.Man.Place.Clone(); var b = s.Body; yield return .05;
            for (int i = 0; i < 90; i++) { Run(10); double dx = b.Position.X - spot.X, dz = b.Position.Z - spot.Z, ux = Math.Cos(a), uz = Math.Sin(a), into = Ship.Wrap(Math.Atan2(uz, -ux) - s.Bearing) * GameMath.RAD2DEG; Log($"HOLD {i * 10 + 10}: down {dx * ux + dz * uz:0.0} side {dz * ux - dx * uz:0.0}, going {b.LinearVelocity.X * ux + b.LinearVelocity.Z * uz:0.00} {b.LinearVelocity.Z * ux - b.LinearVelocity.X * uz:0.00}, bow {into:0} off the wind turning {b.AngularVelocity.Y * GameMath.RAD2DEG:0.00}, steam {s.Throttle:0.00} thrust {s.Thrust:0}, rudder {s.Steer:0.00}, flow {s.RudderFlow:0.0}, air {s.Airspeed:0.00}, power {s.TurnPower * 1e4:0.0}"); if (i % 10 == 0) yield return .02; }
            Clear(); yield return .1;
        }
    }
}
