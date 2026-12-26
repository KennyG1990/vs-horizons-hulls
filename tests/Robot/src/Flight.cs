using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    // Wings that stand out from a hull: measured, carrying, gliding, breaking.
    public sealed partial class Robot
    {
        /// <summary>Builds a wing onto a root, out of chiselled blocks: chord in sixteenths of a block, a section with that much curve and thickness, set at an angle, so many blocks out.</summary>
        void Foil(BlockPos at, int chord, double curve, double thick, double set, int span, string of = "horizonshulls:ribwork")
        {
            var ba = sapi.World.BlockAccessor; var root = (BlockWingRoot)ba.GetBlock(at); Vec3i o = root.Out.Normali, f = root.Ahead.Normali, u = root.Lifts.Normali; var made = sapi.World.GetBlock(new AssetLocation(of)); double c = Math.Cos(set * GameMath.DEG2RAD), s = Math.Sin(set * GameMath.DEG2RAD); const double p = .4;
            double Mid(double x) => x < p ? curve / p / p * (2 * p * x - x * x) : curve / (1 - p) / (1 - p) * (1 - 2 * p + 2 * p * x - x * x); double Half(double x) => 5 * thick * (.2969 * Math.Sqrt(x) - .126 * x - .3516 * x * x + .2843 * x * x * x - .1036 * x * x * x * x);
            bool In(int t, int a) { double T = -(t + .5), Y = a + .5, x = (T * c - Y * s) / chord + .5, y = (T * s + Y * c) / chord; return x >= 0 && x <= 1 && Math.Abs(y - Mid(x)) <= Math.Max(Half(x), .5 / chord); }
            var cells = new Dictionary<(int T, int A), List<(int T0, int T1, int A0, int A1)>>();
            for (int t = -chord; t < chord; t++) for (int a = -24; a < 24; a++)
            {
                if (!In(t, a)) continue; int bt = (int)Math.Floor((t + 8) / 16.0), b = (int)Math.Floor((a + 8) / 16.0), a0 = a; while (a + 1 < 24 && In(t, a + 1) && (int)Math.Floor((a + 9) / 16.0) == b) a++;
                if (!cells.TryGetValue((bt, b), out var l)) cells[(bt, b)] = l = new(); int q = t + 8 - bt * 16; l.Add((q, q + 1, a0 + 8 - b * 16, a + 9 - b * 16));
            }
            for (int r = 1; r <= span; r++) foreach (var (k, list) in cells)
            {
                var pos = at.AddCopy(o.X * r + f.X * k.T + u.X * k.A, o.Y * r + f.Y * k.T + u.Y * k.A, o.Z * r + f.Z * k.T + u.Z * k.A); if (ba.GetBlock(pos).Id != 0) continue; var cubes = new List<uint>();
                foreach (var (t0, t1, a0, a1) in list) { int[] lo = new int[3], hi = new int[3]; for (int i = 0; i < 3; i++) { int ff = i == 0 ? f.X : i == 1 ? f.Y : f.Z, uu = i == 0 ? u.X : i == 1 ? u.Y : u.Z; (lo[i], hi[i]) = ff > 0 ? (t0, t1) : ff < 0 ? (16 - t1, 16 - t0) : uu > 0 ? (a0, a1) : uu < 0 ? (16 - a1, 16 - a0) : (0, 16); } cubes.Add(BlockEntityMicroBlock.ToUint(lo[0], lo[1], lo[2], hi[0], hi[1], hi[2], 0)); }
                ba.SetBlock(h.Id("game:chiseledblock"), pos); var be = (BlockEntityChisel)ba.GetBlockEntity(pos); be.WasPlaced(made, "x"); be.BlockIds = new[] { made.Id }; be.VoxelCuboids = cubes; be.RegenSelectionBoxes(sapi.World, null); be.MarkDirty(true);
            }
        }
        WingShape Seen(BlockPos at) { var ba = sapi.World.BlockAccessor; var root = (BlockWingRoot)ba.GetBlock(at); return root.Measure(root.Pieces(ba, at, atlas).Select(p => p.Piece)); }
        void Aboard(ISubGridBody b, int x, int y, int z, string root, int chord, double curve, double thick, double set, int span) { b.SetBlock(x, y, z, root); Foil(atlas.LivePos(b.Id, x, y, z), chord, curve, thick, set, span); }

        /// <summary>Put on by hand and measured ashore, then on a ship under way: what it carries against what was foretold, and what it does to a thin one.</summary>
        IEnumerable<double> Winged()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; string why = ""; var here = At(75, 0).AddCopy(0, 12, 0); ba.SetBlock(h.Id("game:rock-granite"), here); var b0 = sapi.World.GetBlock(new AssetLocation("horizonshulls:wingroot-north-right"));
            foreach (var (face, path) in new[] { (BlockFacing.EAST, "wingroot-north-right"), (BlockFacing.WEST, "wingroot-north-left"), (BlockFacing.UP, "wingroot-north-up") })
            {
                var at = here.AddCopy(face); b0.TryPlaceBlock(sapi.World, null, new ItemStack(b0), new BlockSelection { Position = at, Face = face, HitPosition = new Vec3d(.5, .5, .5) }, ref why); string got = ba.GetBlock(at).Code.Path; Foil(at, 32, .04, .12, 4, 6); var w = Seen(at); var m = w.Strips.Count == 0 ? default : w.Strips[w.Strips.Count / 2]; var (lift, drag) = w.Level(12, 1.225);
                Check($"a wing on the {face.Code} side is measured as it was built", got == path && Math.Abs(w.Span - 6.5) < .1 && Math.Abs(w.Area - 12) < .6 && m.Fore != null && Math.Abs(m.Fore.Pitch * GameMath.RAD2DEG - 4) < 1.2 && Math.Abs(m.Fore.Thick - .12) < .02 && m.Fore.Curve > .025 && w.Kg is > 60 and < 110, $"{got} {why}, {w.Span:0.0} out, {w.Area:0.0} square blocks, {w.Kg:0} kg, set at {m.Fore?.Pitch * GameMath.RAD2DEG:0.0}, thick {m.Fore?.Thick:0.000}, curve {m.Fore?.Curve:0.000}, lift middle {w.MidOut:0.0} out {w.MidAhead:0.00} ahead; at 12 blocks/s {lift / 9.81:0} kg for {drag / 9.81:0}, breaks at {w.Bears / 9.81:0}");
                foreach (var (c, _) in ((BlockWingRoot)ba.GetBlock(at)).Pieces(ba, at, atlas)) ba.SetBlock(0, at.AddCopy(c.X, c.Y, c.Z)); ba.SetBlock(0, at);
            }
            ba.SetBlock(0, here);

            List<double> drifts = new(), goes = new(), rolls = new(); int keels = 0;
            // on the balloon ship, one on each side of the hull
            var s = Flyer(45, h.Surface, 0); var b = s.Body; Up(s, 14); s.SetSteam(1); Run(60, () => Keep(s)); double bareDrag = s.Drag, bareSpeed = s.Airspeed; int half = 0; while (b.GetBlockCode(-6, 1, half) != null || b.GetBlockCode(-6, 0, half) != null) half++; half--;
            Aboard(b, -6, 0, half + 1, "horizonshulls:wingroot-east-right", 32, .04, .12, 4, 8); Aboard(b, -6, 0, -half - 1, "horizonshulls:wingroot-east-left", 32, .04, .12, 4, 8); yield return .3; Run(60, () => Keep(s)); double V = s.Airspeed, sum = 0, told = 0; int n = 0; var wing = Seen(atlas.LivePos(b.Id, -6, 0, half + 1)); var clock = System.Diagnostics.Stopwatch.StartNew(); Run(20, () => { Keep(s); n++; sum += s.Winged; told += 2 * wing.Level(s.Airspeed, b.AirDensity, Pitch(s) * GameMath.DEG2RAD).Lift / 9.81; });
            Check("under way two wings carry what was foretold", s.WingCount == 2 && sum / n > 20 && Math.Abs(sum / told - 1) < .35, $"{s.WingCount} wings, {wing.Kg:0} kg each, at {V:0.0} blocks/s they carry {sum / n:0} kg, foretold {told / n:0} with the nose {Pitch(s):0.0} up; without them she made {bareSpeed:0.0}; {clock.Elapsed.TotalMilliseconds / 400:0.000} ms a step, all of it");
            // a keel: the same raft pushed sideways, with and without
            foreach (bool keel in new[] { false, true })
            {
                Clear(); var raft = atlas.CreateBody("raft", new Vec3d(h.O.X + 45, h.Surface + .2, h.O.Z)); for (int x = -4; x <= 4; x++) for (int z = -1; z <= 1; z++) raft.SetBlock(x, 0, z, "game:planks-kapok-ud"); raft.SetTag(Ship.BowTag, "east"); raft.SetBlock(0, 1, 0, "horizonshulls:capstan"); yield return .4; if (keel) { Aboard(raft, 0, -1, 0, "horizonshulls:wingroot-east-down", 32, 0, .12, 0, 2); yield return .3; }
                var r = yard.Get(raft.Id); Run(8); raft.LinearVelocity = new Vec3d(3, 0, 1.5); double z0 = raft.Position.Z, x0 = raft.Position.X, roll = 0; Run(6, () => roll = Math.Max(roll, Tilt(raft))); drifts.Add(raft.Position.Z - z0); goes.Add(raft.Position.X - x0); rolls.Add(roll); keels = Math.Max(keels, r?.WingCount ?? 0); yield return .05;
            }
            Check("a keel holds a boat on its course", keels == 1 && Math.Abs(drifts[1]) < Math.Abs(drifts[0]) * .5 && goes[1] > goes[0] * .6 && rolls[1] < 25, $"pushed to the side it drifts {drifts[1]:0.0} blocks with a keel and {drifts[0]:0.0} without, runs {goes[1]:0.0} and {goes[0]:0.0} ahead, heels {rolls[1]:0} and {rolls[0]:0} degrees"); Clear();
        }

        /// <summary>A glider from blocks: a boom, a wing, a tail and a fin. Let go at a height, and it has to fly by itself.</summary>
        IEnumerable<double> Glider()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; double ground = ba.GetTerrainMapheightAt(At(60, 45)); var b = atlas.CreateBody("glider", new Vec3d(h.O.X + 20, ground + 150, h.O.Z + 45)); b.IsAnchored = true;
            for (int x = -9; x <= 6; x++) b.SetBlock(x, 0, 0, "horizonshulls:plywood-kapok"); b.SetBlock(3, 1, 0, "horizonshulls:capstan"); b.SetTag(Ship.BowTag, "east"); yield return .5;
            Aboard(b, 0, 0, 1, "horizonshulls:wingroot-east-right", 32, .04, .12, 3, 9); Aboard(b, 0, 0, -1, "horizonshulls:wingroot-east-left", 32, .04, .12, 3, 9); Aboard(b, -9, 0, 1, "horizonshulls:wingroot-east-right", 16, 0, .12, -2, 3); Aboard(b, -9, 0, -1, "horizonshulls:wingroot-east-left", 16, 0, .12, -2, 3); Aboard(b, -9, 1, 0, "horizonshulls:wingroot-east-up", 16, 0, .12, 0, 3);
            // a sack of lead in the nose, as every glider has: until the middle of the weight lies a little ahead of where the wing lifts
            int more = 0; yield return .3; foreach (var (x, y) in new[] { (6, 1), (5, 1), (4, 1), (6, -1), (5, -1), (4, -1) }) if (b.LocalCenterOfMass.X < 1) { b.SetBlock(x, y, 0, "horizonshulls:capstan"); more++; yield return .05; }
            var s = yard.Get(b.Id); b.IsAnchored = false; b.LinearVelocity = new Vec3d(21, -2, 0); Run(.1); double x0 = b.Position.X, y0 = b.Position.Y, far = 0, t = 0, worst = 0, top = 0; var tale = new List<string>(); Vec3d last = b.Position.Clone();
            double from = 0, high = 0; while (t < 70 && b.Position.Y > ground + 6) { if (from == 0 && t > 14) (from, high) = (far, b.Position.Y); Run(.1); t += .1; far += Math.Sqrt(Math.Pow(b.Position.X - last.X, 2) + Math.Pow(b.Position.Z - last.Z, 2)); last = b.Position.Clone(); var f = b.DirectionToWorld(new Vec3d(1, 0, 0)); double nose = Math.Asin(f.Y) * 57.3; if (t > 14) worst = Math.Max(worst, Math.Abs(nose)); top = Math.Max(top, b.LinearVelocity.Length()); if ((int)(t * 10) % 20 == 0) tale.Add($"{nose:0},{Math.Asin(Up(b, 0, 0, 1)) * 57.3:0}/{b.LinearVelocity.Length():0}/{b.LinearVelocity.Y:0.0}/{b.Position.Y - ground:0}"); if (b.Position.X > h.O.X + 110) { Place(b, b.Position.AddCopy(-80, 0, 0)); last = b.Position.Clone(); } }
            double down = high - b.Position.Y; far -= from; Log($"glider: {b.Mass:0} kg with {more} weights in the nose, middle of the weight {b.LocalCenterOfMass:0.00}, {s?.WingCount} wings; nose,bank/speed/climb/altitude every 2 s: {string.Join(" ", tale)}"); Check("a glider from blocks glides", from > 0 && far / Math.Max(1, down) > 4 && worst < 20, $"{far:0} blocks far for {down:0} down, that is {far / Math.Max(1, down):0.0} to 1, in {t - 14:0} s, nose at most {worst:0} degrees off level after the first seconds, {top:0} blocks/s at most");
            // too fast for its wings
            Place(b, new Vec3d(h.O.X + 30, ground + 70, h.O.Z + 45)); b.LinearVelocity = new Vec3d(75, 0, 0); int blocks = b.BlockCount; for (int i = 0; i < 40 && s.WingCount == 5; i++) Run(.05); yield return .3; Check("too fast, and a wing breaks off", s.WingCount < 5 && b.BlockCount < blocks, $"{s.WingCount} wings left of 5, {blocks - b.BlockCount} blocks lost, {atlas.GetAllBodies().Count(q => q.Name == "wing")} pieces fly on"); Clear();
        }
    }
}
