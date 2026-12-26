using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Blades that somebody shaped, on a hub: taken up from blocks, measured, turned by the steam engine, out of balance, and in the way of something.</summary>
    public sealed partial class Robot
    {
        /// <summary>Builds a blade onto a hub out of chiselled blocks, as somebody would with adze and chisel: so many blocks long, so many sixteenths wide and thick, its front edge raised by so many steps from back to front.</summary>
        void Board(BlockPos hub, BlockFacing side, int arm, int length, int wide, int thick, int rise, int hand = 1, double tip = double.NaN, double bow = 0, string wood = "kapok")
        {
            var ba = sapi.World.BlockAccessor; var arms = HubEntity.Arms(side); var a = arms[arm]; var t = arms[(arm + 1) % 4]; var p = side.Normali; var plank = sapi.World.GetBlock(new AssetLocation($"game:planks-{wood}-ud"));
            for (int r = 1; r <= length; r++)
            {
                var cubes = new List<uint>(); for (int k = 0; k < wide; k++)
                {
                    double x = (k + .5) / wide, up = double.IsNaN(tip) ? rise : rise + (tip - rise) * (r - 1) / Math.Max(1, length - 1); int T = hand > 0 ? k - wide / 2 : wide / 2 - 1 - k, A = (int)Math.Round(x * up - up / 2 + 4 * bow * x * (1 - x)) - thick / 2; int[] lo = new int[3], hi = new int[3]; int C(int i, int R, int q, int w) => (i == 0 ? a.X * R + t.X * q + p.X * w : i == 1 ? a.Y * R + t.Y * q + p.Y * w : a.Z * R + t.Z * q + p.Z * w) + 8 - 16 * r * (i == 0 ? a.X : i == 1 ? a.Y : a.Z);
                    for (int i = 0; i < 3; i++) { int u = C(i, r * 16 - 8, T, A), v = C(i, r * 16 + 8, T + 1, A + thick); lo[i] = Math.Min(u, v); hi[i] = Math.Max(u, v); } cubes.Add(BlockEntityMicroBlock.ToUint(lo[0], lo[1], lo[2], hi[0], hi[1], hi[2], 0));
                }
                var at = hub.AddCopy(a.X * r, a.Y * r, a.Z * r); ba.SetBlock(h.Id("game:chiseledblock"), at); var be = (BlockEntityChisel)ba.GetBlockEntity(at); be.WasPlaced(plank, "x"); be.BlockIds = new[] { plank.Id }; be.VoxelCuboids = cubes; be.RegenSelectionBoxes(sapi.World, null); be.MarkDirty(true);
            }
        }

        IEnumerable<double> Bladed()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; var who = Person("bladesmith", 990061);
            // ashore: built, taken up, put back
            foreach (var side in new[] { BlockFacing.UP, BlockFacing.EAST })
            {
                var at = Stone(75, 20, 0).UpCopy(); ba.SetBlock(h.Id("horizonshulls:hub-" + side.Code), at); string near = ""; for (int x = -6; x <= 6; x++) for (int y = -2; y <= 2; y++) for (int z = -6; z <= 6; z++) if (ba.GetBlock(at.AddCopy(x, y, z)) is { Id: > 0 } q0 && (x, y, z) != (0, 0, 0)) near += $" {q0.Code.Path} {x},{y},{z}"; Board(at, side, 0, 5, 8, 1, 2); Board(at, side, 2, 5, 8, 1, 2); var block = ba.GetBlock(at); var sel = new BlockSelection { Position = at, Face = side, HitPosition = new Vec3d(.5, .5, .5) };
                block.OnBlockInteractStart(sapi.World, who.Player, sel); var hub = ba.GetBlockEntity(at) as HubEntity; var s = hub?.Shape; var mid = s?.Blades.FirstOrDefault()?.Slices.ElementAtOrDefault(8) ?? default; var a = HubEntity.Arms(side)[0]; bool gone = ba.GetBlock(at.AddCopy(a.X, a.Y, a.Z)).Id == 0;
                Check($"a hub looking {side.Code} takes up two boards", s != null && hub.Pieces.Count == 10 && gone && s.Blades.Count == 2 && Math.Abs(s.Radius - 5.5) < .01 && Math.Abs(mid.Fore.Pitch * GameMath.RAD2DEG - 14) < 4 && s.Off < .01, $"{hub?.Pieces.Count} pieces, {s?.Blades.Count} blades of {s?.Radius:0.0}, {s?.Kg:0.0} kg, set at {mid.Fore?.Pitch * GameMath.RAD2DEG:0.0} degrees, {mid.Fore?.Chord:0.00} wide, off balance {s?.Off:0.00}, {who.Told.LastOrDefault()}, stood there before:{near}"); if (s == null) yield break;
                double kg = s.Kg; who.Body.Controls.ShiftKey = true; block.OnBlockInteractStart(sapi.World, who.Player, sel); who.Body.Controls.ShiftKey = false; var back = ba.GetBlockEntity(at.AddCopy(a.X * 5, a.Y * 5, a.Z * 5)) as BlockEntityMicroBlock; bool there = back?.VoxelCuboids.Count == 8; block.OnBlockInteractStart(sapi.World, who.Player, sel); Check($"  puts them back as they were and takes them up again", there && hub.Pieces.Count == 10 && Math.Abs(hub.Shape.Kg - kg) < .01, $"as blocks {there}, then {hub.Pieces.Count} pieces, {hub.Shape.Kg:0.0} kg");
                hub.TakeOff(null, true); for (int k = 0; k < 4; k++) for (int r = 1; r <= 5; r++) { var q = HubEntity.Arms(side)[k]; ba.SetBlock(0, at.AddCopy(q.X * r, q.Y * r, q.Z * r)); } ba.SetBlock(0, at); yield return .1;
            }
            // on a steam engine: engine, gears round the corner, a gear box, the hub on top. Held where it is, thirty blocks up
            var b = atlas.CreateBody("mill of blades", At(60, 0).ToVec3d().Add(0, 30, 0)); for (int x = -3; x <= 2; x++) for (int z = -1; z <= 1; z++) b.SetBlock(x, 0, z, "horizonshulls:plywood-kapok"); b.SetBlock(0, 1, 0, "horizonshulls:engine-east"); b.SetBlock(-1, 1, 0, "game:angledgears-eu"); b.SetBlock(-1, 2, 0, "game:woodenaxle-ud"); b.SetBlock(-1, 3, 0, "horizonshulls:gearbox-up"); b.SetBlock(-1, 4, 0, "horizonshulls:hub-up"); b.SetTag(Ship.BowTag, "east"); b.IsAnchored = true; yield return .5;
            var ship = yard.Get(b.Id); var on = atlas.LivePos(b.Id, -1, 4, 0); Board(on, BlockFacing.UP, 0, 6, 8, 1, 2); Board(on, BlockFacing.UP, 2, 6, 8, 1, 2); yield return .3; var rotor = ba.GetBlockEntity(on) as HubEntity; bool fits = rotor?.Fit(null) == true; yield return .3; var raise = typeof(Ship).GetProperty("Raise"); Run(.2); var sh = ship.Drive.All.FirstOrDefault();
            Check("the shaft runs from the engine through the gear box to the hub", fits && sh != null && sh.Rotors.Count == 1 && Math.Abs(Math.Abs(sh.Rotors[0].Hand) - 1.0 / BlockGearbox.Ratio) < 1e-9 && sh.Lifts, $"fits {fits}, {sh?.Rotors.Count} hubs, {sh?.Rotors.FirstOrDefault().Hand:0.00} turns for one of the engine, blades {rotor?.Shape.Kg:0} kg"); if (!fits || sh == null) yield break;
            // Which way the engine turns decides which edge has to be raised: a rotor that pushes down is turned over.
            var grip = typeof(Ship).GetField("grip", BindingFlags.NonPublic | BindingFlags.Instance); void Full() { raise.SetValue(ship, 1.0); grip.SetValue(ship, 1.0); } Run(40, Full); double up = ship.Raised; if (up < 0) { rotor.TakeOff(null, true); Board(on, BlockFacing.UP, 0, 6, 8, 1, -2); Board(on, BlockFacing.UP, 2, 6, 8, 1, -2); rotor.Fit(null); Run(40, Full); } double lifts = ship.Raised, turns = ship.ShaftSpeed / BlockGearbox.Ratio * 60 / GameMath.TWOPI, told = ship.MostRaised, takes = rotor.Shape.At(ship.ShaftSpeed * sh.Rotors[0].Hand, 0, 0, b.AirDensity).Torque * sh.Rotors[0].Hand * ship.ShaftSpeed;
            Check("at full steam it lifts what the sum says", lifts > 300 && Math.Abs(lifts / told - 1) < .06 && Math.Abs(takes / Math.Min(112e3, 1200 * ship.ShaftSpeed) - 1) < .06, $"built with the front edge up it first pushed {up:0} kg; now {lifts:0} kg at {turns:0} turns a minute, foretold {told:0}, takes {takes / 1000:0} kW of the {Math.Min(112e3, 1200 * ship.ShaftSpeed) / 1000:0} that the engine gives at those turns; ship {ship.Mass:0} kg, rotor {rotor.Kg:0} kg; shakes {ship.Shakes:0} N");
            // one blade heavier: the same wood, two blocks of it twice as thick. The shaft stands still first
            { rotor.TakeOff(null, true); Run(40, () => raise.SetValue(ship, 0.0)); yield return .1; int way = up < 0 ? -2 : 2; Board(on, BlockFacing.UP, 0, 6, 8, 1, way); Board(on, BlockFacing.UP, 2, 6, 8, 1, way); Board(on, BlockFacing.UP, 2, 2, 8, 3, way); rotor.Fit(null); double off = rotor.Shape.Off, holds = rotor.ShakesApartAt, most = 0, when = -1, at = 0; int bodies = atlas.GetAllBodies().Count; for (int i = 0; i < 60 && when < 0; i++) { Run(1, Full); most = Math.Max(most, ship.Shakes); if (rotor.Shape.Blades.Count < 2) { when = i + 1; at = ship.ShaftSpeed / BlockGearbox.Ratio * 60 / GameMath.TWOPI; } } yield return .5; var flew = atlas.GetAllBodies().FirstOrDefault(q => q.Name == "blade");
              Check("a blade that is heavier shakes the hub until one leaves", off > 5 && when > 3 && most > HubEntity.Bolts && flew != null, $"{off:0.0} kg one block out, foretold to hold up to {holds:0} turns, shook with {most:0} N, a blade left after {when:0} s at {at:0} turns, {atlas.GetAllBodies().Count - bodies} new bodies, flew at {flew?.LinearVelocity.Length():0} blocks/s, weighs {flew?.Mass:0} kg"); if (flew != null) atlas.RemoveBody(flew.Id); }
            // something in the way
            { rotor.TakeOff(null, true); Run(30, () => raise.SetValue(ship, 0.0)); int way = up < 0 ? -2 : 2; for (int k = 0; k < 4; k += 2) for (int r = 1; r <= 6; r++) { var q = HubEntity.Arms(BlockFacing.UP)[k]; ba.SetBlock(0, on.AddCopy(q.X * r, q.Y * r, q.Z * r)); } Board(on, BlockFacing.UP, 0, 6, 8, 1, way); Board(on, BlockFacing.UP, 2, 6, 8, 1, way); rotor.Fit(null); var w = b.LocalToWorld(new Vec3d(-.5, 4.5, 4.5)); var post = new BlockPos((int)Math.Floor(w.X), (int)Math.Floor(w.Y), (int)Math.Floor(w.Z), 0); ba.SetBlock(h.Id("game:rock-granite"), post); Run(20, Full); double left = rotor.Shape.Radius; ba.SetBlock(0, post); Check("a post in the way cuts the blades down to what has room", left > 1 && left < 4.6, $"post four blocks out, blades were 6.5 and are {left:0.0}"); }
            { var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 200; i++) Run(.05, Full); double t = w.Elapsed.TotalMilliseconds / 200; Log($"one ship with a rotor: {t:0.000} ms a step, all of it"); }
            Clear();
        }

        /// <summary>A good set for one hub: four blades six long, half a block wide, twisted and a little curved, for the way its shaft turns.</summary>
        HubEntity Rotor(ISubGridBody b, int x, int y, int z, double hand, int blades = 4)
        {
            var on = atlas.LivePos(b.Id, x, y, z); for (int k = 0; k < 4; k += 4 / blades) Board(on, BlockFacing.UP, k, 6, 8, 1, 3, Math.Sign(hand), 2, 1); var hub = sapi.World.BlockAccessor.GetBlockEntity(on) as HubEntity; hub?.Fit(null); return hub;
        }
        /// <summary>Shafts out to both sides from a cross gear, round the corner by angled gears, so that the two turn against each other, up through two gear boxes, and a hub on top of each.</summary>
        void Outriggers(ISubGridBody b, int x, int y, int half)
        {
            b.SetBlock(x, y, 0, "horizonshulls:crossgear"); foreach (int side in new[] { -1, 1 }) { for (int z = 1; z < half; z++) b.SetBlock(x, y, z * side, "game:woodenaxle-ns"); b.SetBlock(x, y, half * side, side > 0 ? "game:angledgears-nu" : "game:angledgears-su"); for (int k = 1; k <= 2; k++) b.SetBlock(x, y + k, half * side, "horizonshulls:gearbox-up"); b.SetBlock(x, y + 3, half * side, "horizonshulls:hub-up"); }
        }

        /// <summary>No balloon: two engines on one shaft, two rotors that turn against each other. Up, still, along and down.</summary>
        IEnumerable<double> Rotorcraft()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; var b = atlas.CreateBody("whirligig", new Vec3d(h.O.X + 60, sapi.World.BlockAccessor.GetTerrainMapheightAt(At(60, 45)) + 1.2, h.O.Z + 45)); for (int x = -3; x <= 3; x++) for (int z = -2; z <= 2; z++) b.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
            b.SetBlock(1, 1, 0, "horizonshulls:engine-east"); b.SetBlock(-1, 1, 0, "horizonshulls:engine-west"); Outriggers(b, 0, 1, 7); b.SetTag(Ship.BowTag, "east"); yield return .5; var ship = yard.Get(b.Id); Run(.2); var sh = ship.Drive.All.FirstOrDefault(); var hands = sh?.Rotors.Select(r => r.Hand).ToList() ?? new(); foreach (var (at, _, hand) in sh?.Rotors.ToList() ?? new()) Rotor(b, at.X, at.Y, at.Z, hand); yield return .5; Run(2);
            Check("one shaft, two engines, two rotors against each other", sh != null && ship.Drive.All.Count == 1 && sh.Engines.Count == 2 && hands.Count == 2 && Math.Abs(hands[0] + hands[1]) < 1e-9 && Math.Abs(Math.Abs(hands[0]) - 1.0 / 9) < 1e-9, $"{ship.Drive.All.Count} shafts, {sh?.Engines.Count} engines, hubs turn {string.Join(" and ", hands.Select(q => q.ToString("0.000")))} times"); double most = ship.MostRaised, kg = ship.Mass; double y0 = b.Position.Y;
            ship.Climb = 1; double t = 0; while (t < 40 && b.Position.Y - y0 < 12) { Run(.5); t += .5; } ship.Climb = 0; double up = b.Position.Y - y0; Run(15); double y1 = b.Position.Y, sway = 0, lean = 0, turn = 0; Run(30, () => { sway = Math.Max(sway, Math.Abs(b.Position.Y - y1)); lean = Math.Max(lean, Tilt(b)); turn = Math.Max(turn, Math.Abs(b.AngularVelocity.Y)); });
            Check("it takes off without any balloon and stands still in the air", ship.Flying && up > 11 && sway < .6 && lean < 6 && turn < .15, $"weighs {kg:0} kg, could lift {most:0}; {up:0.0} up in {t:0} s, then within {sway:0.00} blocks for half a minute, leans {lean:0.0} degrees at most, turns {turn:0.00} radians a second, steam {ship.Raise * 100:0} %, {ship.ShaftSpeed / 9 * 60 / GameMath.TWOPI:0} turns a minute, shakes {ship.Shakes:0} N");
            // a gust and a crate to one side
            Blow(_ => new Vec3d(5, 0, 0)); double worst = 0; Run(20, () => worst = Math.Max(worst, Tilt(b))); Blow(_ => new Vec3d()); Run(20); { double went = b.Position.X - h.O.X - 60; Place(b, new Vec3d(h.O.X + 60, b.Position.Y, h.O.Z + 45)); Log($"the gust carried it {went:0} blocks along"); } foreach (var (x, y) in new[] { (2, 1), (2, 2), (3, 1), (3, 2) }) b.SetBlock(x, y, 2, "horizonshulls:planking-oak"); double aside = 0; string tale = ""; for (int i = 0; i < 30; i++) { Run(1); var up0 = b.DirectionToWorld(new Vec3d(0, 1, 0)); tale += $" {Tilt(b):0.0}({up0.X:0.00},{up0.Z:0.00})/{ship.Raised:0}/{ship.Raise * 100:0}/{b.LinearVelocity.Length():0.0}/{b.AngularVelocity.Length():0.00}"; } Log($"with the crate, middle of the weight {b.LocalCenterOfMass:0.00}, lean/carries/steam/speed/turning: {tale}"); aside = Tilt(b); Check("it stands a gust and a crate to one side", ship.Flying && worst < 20 && aside < 15, $"leans {worst:0.0} degrees in the gust, {aside:0.0} with {b.Mass - kg:0} kg on one corner, blades left {string.Join(" ", sh.Rotors.Select(q => (ba.GetBlockEntity(atlas.LivePos(b.Id, q.At.X, q.At.Y, q.At.Z)) as HubEntity)?.Shape.Blades.Count))}");
            foreach (var (x, y) in new[] { (2, 1), (2, 2), (3, 1), (3, 2) }) b.SetBlock(x, y, 2, "game:air"); ship.Climb = -1; t = 0; double hard = 0; while (ship.Flying && t < 90) { hard = b.LinearVelocity.Y; Run(.25); t += .25; } Run(10); Check("and it comes down gently", !ship.Flying && Tilt(b) < 8 && hard > -2.5, $"after {t:0} s, touched down at {-hard:0.0} blocks/s and {Math.Sqrt(b.LinearVelocity.X * b.LinearVelocity.X + b.LinearVelocity.Z * b.LinearVelocity.Z):0.0} along, lies at {Tilt(b):0.0} degrees, rotors stopped {ship.ShaftSpeed < 2}"); Clear();
        }

        /// <summary>A balloon ship that is too heavy for its balloon, with and without rotors.</summary>
        IEnumerable<double> Helped()
        {
            // Places aboard count from the capstan, which stands six blocks ahead of the middle and one up.
            Clear(); Blow(_ => new Vec3d()); yield return .2; var s = Flyer(60, h.Surface, 0, .95, true); var b = s.Body; Run(20); double bare = s.MostLift, light = s.Mass; b.SetBlock(-6, 2, 0, "horizonshulls:engine-east"); Outriggers(b, -7, 2, 9); yield return .5; Run(.3); var sh = s.Drive.All.FirstOrDefault(q => q.Rotors.Count > 0);
            // cargo until the balloon alone cannot do it
            int n = 0; foreach (int x in new[] { -5, -4, -6, -3, -7 }) foreach (int z in new[] { -1, 1 }) if (s.Mass < s.MostLift * 1.1 && b.GetBlockCode(x, 0, z) is null or "game:air") { b.SetBlock(x, 0, z, "game:planks-kapok-ud"); n++; Run(.1); } Run(1); s.Climb = 1; Run(120); double without = s.Height(sapi.World.BlockAccessor); bool heavy = s.TooHeavy; s.Climb = 0; Run(5);
            Check("too heavy for its balloon it stays down", !s.Flying && heavy && without < 2, $"weighs {s.Mass:0} kg with {n} crates, the balloon lifts {s.MostLift:0} at most, {without:0.0} up"); if (sh == null) { Check("it has a shaft with rotors", false, $"no"); yield break; }
            foreach (var (at, _, hand) in sh.Rotors.ToList()) Rotor(b, at.X, at.Y, at.Z, hand); yield return .5; Run(3); double most = s.MostRaised; { string tale = ""; s.Climb = 1; for (int i = 0; i < 24; i++) { Run(1); var u0 = b.DirectionToWorld(new Vec3d(0, 1, 0)); tale += $" {Tilt(b):0.0}({u0.X:0.00},{u0.Z:0.00})/{s.Raised:0}/{s.Raise * 100:0}/{b.Position.Y - h.Surface:0.0}"; } var bag = s.Balloons.FirstOrDefault(); Log($"weight at {b.LocalCenterOfMass:0.0}, balloon over it by {(bag == null ? null : b.WorldToLocal(bag.Position)):0.0}, lean/carries/steam/up: {tale}"); } double up = Up(s, 14); double high = s.Height(sapi.World.BlockAccessor), warm = s.Celsius; Run(60, () => Both(s));
            Check("with rotors the same ship flies", s.Flying && high > 8 && s.Raised > 300, $"weighs {s.Mass:0} kg, rotors could carry {most:0} and carry {s.Raised:0}, the balloon {s.Lift:0} of {s.MostLift:0}; {high:0.0} up, air {warm:0} degrees, tilt {Tilt(b):0.0}, steam for the rotors {s.Raise * 100:0} %, blades left {string.Join(" ", sh.Rotors.Select(q => (sapi.World.BlockAccessor.GetBlockEntity(atlas.LivePos(b.Id, q.At.X, q.At.Y, q.At.Z)) as HubEntity)?.Shape.Blades.Count))}"); Clear();
        }

        /// <summary>A deck with an engine near each end and four nacelles at the ends of stub wings.</summary>
        ISubGridBody Quad(Vec3d at)
        {
            var b = atlas.CreateBody("quad", at); for (int x = -9; x <= 9; x++) for (int z = -1; z <= 1; z++) b.SetBlock(x, 0, z, "horizonshulls:plywood-kapok");
            foreach (int x in new[] { -7, 7 })
            {
                b.SetBlock(x, 1, 0, "horizonshulls:crossgear"); b.SetBlock(x + 1, 1, 0, "horizonshulls:engine-east");
                foreach (int side in new[] { -1, 1 }) { for (int z = 1; z < 7; z++) b.SetBlock(x, 1, z * side, "horizonshulls:stubwing-east"); b.SetBlock(x, 1, 7 * side, "horizonshulls:nacelle-east"); b.SetBlock(x, 2, 7 * side, "horizonshulls:gearbox-up"); b.SetBlock(x, 3, 7 * side, "horizonshulls:hub-up"); }
            }
            b.SetBlock(0, 1, 0, "horizonshulls:capstan"); b.SetTag(Ship.BowTag, "east"); return b;
        }

        /// <summary>The craft from the front page, step by step as it says there, with plain flat boards for blades, launched from dry land by its capstan.</summary>
        IEnumerable<double> FromTheFrontPage()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; var c = At(60, 45); int top = 0; for (int x = -9; x <= 9; x++) for (int z = -8; z <= 8; z++) top = Math.Max(top, ba.GetTerrainMapheightAt(c.AddCopy(x, 0, z))); c.Y = top + 1; void Set(int x, int y, int z, string code) => ba.SetBlock(h.Id(code), c.AddCopy(x, y, z));
            for (int x = -16; x <= 16; x++) for (int z = -16; z <= 16; z++) for (int y = 0; y <= 6; y++) if (ba.GetBlock(c.AddCopy(x, y, z)).Id != 0) ba.SetBlock(0, c.AddCopy(x, y, z));
            for (int x = -9; x <= 9; x++) for (int z = -1; z <= 1; z++) Set(x, 0, z, "horizonshulls:plywood-kapok"); Set(0, 1, 0, "horizonshulls:capstan"); Set(-3, 1, 0, "horizonshulls:helm-east");
            foreach (int x in new[] { -7, 7 }) { Set(x, 1, 0, "horizonshulls:crossgear"); Set(x + 1, 1, 0, "horizonshulls:engine-east"); foreach (int side in new[] { -1, 1 }) { for (int z = 1; z < 7; z++) Set(x, 1, z * side, "horizonshulls:stubwing-east"); Set(x, 1, 7 * side, "horizonshulls:nacelle-east"); Set(x, 2, 7 * side, "horizonshulls:gearbox-up"); Set(x, 3, 7 * side, "horizonshulls:hub-up"); } }
            yield return .3; var before = yard.Ready(c.AddCopy(0, 1, 0)); var hubs = new List<HubEntity>(); foreach (int x in new[] { -7, 7 }) foreach (int side in new[] { -1, 1 }) { var at = c.AddCopy(x, 3, 7 * side); foreach (int arm in new[] { 0, 2 }) Board(at, BlockFacing.UP, arm, 6, 8, 1, 2, side > 0 ? -1 : 1); var hub = ba.GetBlockEntity(at) as HubEntity; hub.Fit(null); hubs.Add(hub); } yield return .2;
            string says = string.Join(" | ", hubs.Select(q => $"{q.Shape.Blades.Count} blades, {q.Shape.Blades[0].Slices[8].Fore.Pitch * GameMath.RAD2DEG:0}/{q.Shape.Blades[0].Slices[8].Back.Pitch * GameMath.RAD2DEG:0}, off {q.Shape.Off:0.00}")); foreach (var q in hubs) q.Enclose(null, null); var ready = yard.Ready(c.AddCopy(0, 1, 0)); bool cast = yard.CastOff(null, c.AddCopy(0, 1, 0), out var ship);
            Check("without blades it stays ashore, with them it is launched from dry land", before?[0] == "not-in-water" && ready == null && cast, $"without: {before?[1]}; with: {ready?[1] ?? "ready"}, launched {cast}; hubs: {says}"); if (!cast) yield break; ship.RaiseAnchor(); yield return .3; Run(2); double most = ship.MostRaised; double y0 = ship.Body.Position.Y; ship.Climb = 1; double t = 0; while (t < 60 && ship.Body.Position.Y - y0 < 12) { Run(.5); t += .5; } ship.Climb = 0; Run(15);
            Check("the craft from the front page flies", ship.Flying && ship.Body.Position.Y - y0 > 11 && Tilt(ship.Body) < 5, $"weighs {ship.Mass:0} kg, rotors could lift {most:0}, {ship.Body.Position.Y - y0:0.0} up in {t:0} s, leans {Tilt(ship.Body):0.0}, too heavy {ship.TooHeavy}, blades left {string.Join(" ", ship.Drive.All.SelectMany(q => q.Rotors).Select(q => (ba.GetBlockEntity(atlas.LivePos(ship.Body.Id, q.At.X, q.At.Y, q.At.Z)) as HubEntity)?.Shape.Blades.Count))}"); Clear();
        }

        /// <summary>For the eye: a pillar with a wing, a nacelle and a rotor in a ring, one with a fin and a propeller of somebody's own, the craft on four nacelles in the air, and a balloon ship with two.</summary>
        IEnumerable<double> Whirl(IServerPlayer p)
        {
            Clear(); Blow(_ => new Vec3d()); yield return .5; var ba = sapi.World.BlockAccessor; var c = At(60, 45); c.Y = ba.GetTerrainMapheightAt(c) + 1; void Set(int x, int y, int z, string code) => ba.SetBlock(h.Id(code), c.AddCopy(x, y, z)); p?.Entity.TeleportToDouble(c.X + 3, c.Y + 1, c.Z + 10); yield return 2;
            for (int x = -9; x <= 9; x++) for (int z = -7; z <= 16; z++) for (int y = 0; y <= 8; y++) if (ba.GetBlock(c.AddCopy(x, y, z)).Id != 0) ba.SetBlock(0, c.AddCopy(x, y, z));
            for (int y = 0; y <= 2; y++) { if (y < 2) Set(0, y, 0, "game:stonebricks-granite"); Set(0, y, 12, "game:stonebricks-granite"); } Set(0, 3, 12, "game:stonebricks-granite");
            Set(1, 1, 0, "horizonshulls:wingroot-north-right"); Foil(c.AddCopy(1, 1, 0), 32, .04, .12, 4, 6); Set(-1, 1, 0, "horizonshulls:stubwing-north"); Set(-2, 1, 0, "horizonshulls:stubwing-north"); Set(-3, 1, 0, "horizonshulls:nacelle-north"); Set(-3, 2, 0, "horizonshulls:gearbox-up"); Set(-3, 3, 0, "horizonshulls:hub-up");
            var hub = c.AddCopy(-3, 3, 0); for (int k = 0; k < 4; k++) Board(hub, BlockFacing.UP, k, 4, 8, 1, 3, 1, 2, 1); (ba.GetBlockEntity(hub) as HubEntity).Fit(null); (ba.GetBlockEntity(hub) as HubEntity).Enclose(null, null);
            Set(0, 4, 12, "horizonshulls:wingroot-north-up"); Foil(c.AddCopy(0, 4, 12), 16, 0, .12, 0, 3); Set(0, 2, 11, "game:woodenaxle-ns"); Set(0, 2, 10, "horizonshulls:hub-north"); for (int k = 0; k < 4; k += 2) Board(c.AddCopy(0, 2, 10), BlockFacing.NORTH, k, 2, 8, 2, 5, 1, 3); (ba.GetBlockEntity(c.AddCopy(0, 2, 10)) as HubEntity).Fit(null); yield return 1;
            var b = Quad(new Vec3d(c.X, c.Y + 1.2, c.Z - 24)); yield return .6; var ship = yard.Get(b.Id); yield return .5; foreach (var (at, _, hand) in ship.Drive.All.SelectMany(q => q.Rotors).ToList()) { Rotor(b, at.X, at.Y, at.Z, hand, 2); (ba.GetBlockEntity(atlas.LivePos(b.Id, at.X, at.Y, at.Z)) as HubEntity).Enclose(null, null); } yield return 1; ship.Climb = 1; for (int i = 0; i < 40 && b.Position.Y < c.Y + 9; i++) yield return .5; ship.Climb = 0;
            // the practice ship with two rotors in rings on nacelles
            var s = Flyer(60, h.Surface, -30, .95); var v = s.Body; v.SetBlock(-6, 2, 0, "horizonshulls:engine-east"); foreach (int side in new[] { -1, 1 }) { for (int z = 1; z < 9; z++) v.SetBlock(-7, 2, z * side, z < 3 ? "game:woodenaxle-ns" : "horizonshulls:stubwing-east"); v.SetBlock(-7, 2, 9 * side, "horizonshulls:nacelle-east"); v.SetBlock(-7, 3, 9 * side, "horizonshulls:gearbox-up"); v.SetBlock(-7, 4, 9 * side, "horizonshulls:hub-up"); } v.SetBlock(-7, 2, 0, "horizonshulls:crossgear");
            yield return 1; foreach (var (at, _, hand) in s.Drive.All.Where(q => q.Lifts).SelectMany(q => q.Rotors).ToList()) { Rotor(v, at.X, at.Y, at.Z, hand); (ba.GetBlockEntity(atlas.LivePos(v.Id, at.X, at.Y, at.Z)) as HubEntity).Enclose(null, null); } yield return 1; s.Climb = 1; for (int i = 0; i < 90 && s.Height(ba) < 12; i++) yield return .5; s.Climb = 0; Log($"the show is on: ship {s.Height(ba):0} up, rotors carry {s.Raised:0} of {s.MostRaised:0}, craft {b.Position.Y - c.Y:0.0} up carries {ship.Raised:0}"); s.Man.Hold(Holds.Place); for (int i = 0; i < 400; i++) yield return .5;
        }

        /// <summary>Four rotors on nacelles at the ends of stub wings, two engines: put on by hand, flown open, flown in rings, struck, and set down on another heading.</summary>
        IEnumerable<double> Nacelles()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; string why = ""; var here = At(75, 0).AddCopy(0, 12, 0); ba.SetBlock(h.Id("game:rock-granite"), here);
            string Put(string code, BlockPos on, BlockFacing face) { var b = sapi.World.GetBlock(new AssetLocation(code)); var at = on.AddCopy(face); b.TryPlaceBlock(sapi.World, null, new ItemStack(b), new BlockSelection { Position = at, Face = face, HitPosition = new Vec3d(.5, .5, .5) }, ref why); return ba.GetBlock(at).Code.Path; }
            var put = new[] { Put("horizonshulls:stubwing-north", here, BlockFacing.EAST), Put("horizonshulls:stubwing-north", here, BlockFacing.SOUTH), Put("horizonshulls:nacelle-north", here.AddCopy(BlockFacing.SOUTH), BlockFacing.SOUTH), Put("horizonshulls:gearbox-north", here.AddCopy(0, 0, 2), BlockFacing.UP) };
            Check("wing and nacelle stand out from what they are put onto, and the nacelle looks as the wing does", put[0] == "stubwing-north" && put[1] is "stubwing-east" or "stubwing-west" && put[2] == put[1].Replace("stubwing", "nacelle") && put[3] == "gearbox-up", $"{string.Join(", ", put)} {why}"); foreach (var q in new[] { here, here.AddCopy(1, 0, 0), here.AddCopy(0, 0, 1), here.AddCopy(0, 0, 2), here.AddCopy(0, 1, 2) }) ba.SetBlock(0, q);

            var b = Quad(new Vec3d(h.O.X + 60, ba.GetTerrainMapheightAt(At(60, 45)) + 1.2, h.O.Z + 45));
            yield return .5; var ship = yard.Get(b.Id); Run(.2); var hubs = ship.Drive.All.SelectMany(s => s.Rotors).ToList(); foreach (var (at, _, hand) in hubs) Rotor(b, at.X, at.Y, at.Z, hand, 2); yield return .5; Run(2);
            HubEntity Hub(BlockPos at) => ba.GetBlockEntity(atlas.LivePos(b.Id, at.X, at.Y, at.Z)) as HubEntity; double open = ship.MostRaised, kg = ship.Mass;
            Check("two shafts through stub wings turn four rotors, the ones across from each other opposite ways", ship.Drive.All.Count == 2 && hubs.Count == 4 && Math.Abs(hubs.Sum(q => q.Hand)) < 1e-9 && hubs.All(q => Math.Abs(Math.Abs(q.Hand) - 1.0 / 9) < 1e-9), $"{ship.Drive.All.Count} shafts, hubs turn {string.Join(" ", hubs.Select(q => q.Hand.ToString("0.000")))}, {ship.Drive.All.Sum(q => q.Gears)} gears");
            foreach (var q in hubs) Hub(q.At).Enclose(null, null); yield return .3; Run(1.5); double closed = ship.MostRaised, ringKg = ship.Mass - kg;
            Check("rings lift more than they weigh", hubs.All(q => Hub(q.At).Shape.Ringed) && closed > open * 1.15 && closed - open > ringKg, $"open {open:0} kg, in rings {closed:0} kg, which is {closed / open:0.00} times; the rings weigh {ringKg:0} kg, {Hub(hubs[0].At).RingHoops} pieces each, {Hub(hubs[0].At).Ring * 2:0.0} across; ship {ship.Mass:0} kg");
            double y0 = b.Position.Y; ship.Climb = 1; double t = 0; while (t < 40 && b.Position.Y - y0 < 12) { Run(.5); t += .5; } ship.Climb = 0; Run(15); double y1 = b.Position.Y, sway = 0, lean = 0, turn = 0; Run(20, () => { sway = Math.Max(sway, Math.Abs(b.Position.Y - y1)); lean = Math.Max(lean, Tilt(b)); turn = Math.Max(turn, Math.Abs(b.AngularVelocity.Y)); });
            Check("on four rotors in rings it takes off and stands still in the air", ship.Flying && y1 - y0 > 11 && sway < .6 && lean < 6 && turn < .15, $"{y1 - y0:0.0} up, first in {t:0} s, then within {sway:0.00} blocks, leans {lean:0.0} degrees, turns {turn:0.00}, steam {ship.Raise * 100:0} %, carries {ship.Raised:0} of {ship.Mass:0} kg");
            // one step costs
            var sw = System.Diagnostics.Stopwatch.StartNew(); Run(10); double all = sw.Elapsed.TotalMilliseconds / 200; sw.Restart(); for (int k = 0; k < 100; k++) atlas.RoomToTurn(atlas.LivePos(b.Id, hubs[k % 4].At.X, hubs[k % 4].At.Y, hubs[k % 4].At.Z), new Vec3d(.5, .5, .5), new Vec3d(0, 1, 0), 6.9); Log($"four rotors in rings: {all:0.000} ms a step, all of it; looking for room takes {sw.Elapsed.TotalMilliseconds / 100:0.000} ms for one hub, twice a second");
            // something gets into the way of one ring
            var far = hubs[0].At; var post = b.LocalToWorld(new Vec3d(far.X + .5 + 6 * Math.Sign(far.X), far.Y + .5, far.Z + .5)).AsBlockPos; ba.SetBlock(h.Id("game:rock-granite"), post); for (int k = 0; k < 12 && Hub(far).Ring > 0; k++) Run(.1); bool gone = Hub(far).Ring == 0; int left = Hub(far).Shape.Blades.Count; double reach = Hub(far).Shape.Radius; ba.SetBlock(0, post); Run(5);
            Check("the ring takes the first blow, and the blades stay whole", gone && left == 2 && reach > 6 && hubs.Skip(1).All(q => Hub(q.At).Ring > 0), $"ring gone {gone}, {left} blades of {reach:0.0}, {hubs.Count(q => Hub(q.At).Ring > 0)} rings left");
            // down, and to blocks on another heading
            ship.Climb = -1; t = 0; while (ship.Flying && t < 90) { Run(.25); t += .25; } Run(6); bool down = !ship.Flying; var p0 = b.Position; double yaw = Math.PI / 2; { var turnTo = b.GetType().GetProperty("RotationQuat"); var made = Activator.CreateInstance(turnTo.PropertyType); foreach (var (n, v) in new[] { ("X", 0.0), ("Y", Math.Sin(-yaw / 2)), ("Z", 0.0), ("W", Math.Cos(yaw / 2)) }) { var f = turnTo.PropertyType.GetField(n); if (f != null) f.SetValue(made, v); else turnTo.PropertyType.GetProperty(n).SetValue(made, v); } turnTo.GetSetMethod(true).Invoke(b, new[] { made }); } Run(1.5); var was = Hub(hubs[1].At); string Say(HubEntity q) => q == null ? "none" : string.Join(" ", q.Shape.Blades.OrderBy(x => x.Arm).Select(x => { var m = x.Slices[x.Slices.Count / 2]; return $"{x.Kg:0.0}/{m.Fore.Pitch * GameMath.RAD2DEG:0.0}/{m.Back.Pitch * GameMath.RAD2DEG:0.0}"; })) + $" ring {q.Ring:0.0} off {q.Shape.Off:0.00}"; string before = Say(was); var head = b.DirectionToWorld(new Vec3d(1, 0, 0)); var mid = b.LocalToWorld(new Vec3d(.5, .5, .5)).AsBlockPos; Blow(_ => new Vec3d()); Run(1);
            bool laid = yard.LayUp(null, ship); yield return .4; var found = new List<HubEntity>(); ba.WalkBlocks(mid.AddCopy(-14, -4, -14), mid.AddCopy(14, 8, 14), (q, x, y, z) => { if (q is BlockHub && ba.GetBlockEntity(new BlockPos(x, y, z, 0)) is HubEntity e) found.Add(e); }); var one = found.FirstOrDefault(e => e.Ring > 0); string after = Say(one); int pieces = one?.Pieces.Count ?? 0; bool off = false; int placed = 0;
            if (one != null) { one.Unring(null); off = one.TakeOff(null); for (int dx = -8; dx <= 8; dx++) for (int dz = -8; dz <= 8; dz++) if (ba.GetBlock(one.Pos.AddCopy(dx, 0, dz)).Code.Path == "chiseledblock") placed++; one.Fit(null); } string again = Say(one);
            Check("set down on another heading, hubs and blades have turned with the ship", down && laid && found.Count == 4 && Math.Abs(head.X) < .1 && before == after && off && placed == pieces && again.Split(" ring")[0] == before.Split(" ring")[0], $"landed {down}, bow now {head:0.0}, laid up {laid}, {found.Count} hubs; before {before}; after {after}; {placed} of {pieces} blocks put back; taken up again {again}"); foreach (var e in found) { if (e.Ring > 0) e.Unring(null); ba.SetBlock(0, e.Pos); } Clear();
        }
    }
}
