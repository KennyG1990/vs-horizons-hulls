using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Hulls of wood that somebody has worked down: a hollowed log, a boat of boards, rafts. They have to float as deep as their weight says, stay dry where the wood closes, and fill where it does not.</summary>
    public sealed partial class Robot
    {
        /// <summary>A block of which only these boxes are left, in sixteenths: from x y z to x y z.</summary>
        void Worked(ISubGridBody b, int x, int y, int z, string wood, params (int X1, int Y1, int Z1, int X2, int Y2, int Z2)[] left)
        {
            b.SetBlock(x, y, z, "game:chiseledblock"); carving.Add(() => {
            var of = sapi.World.GetBlock(new AssetLocation(wood)); if (sapi.World.BlockAccessor.GetBlockEntity(atlas.LivePos(b.Id, x, y, z)) is not BlockEntityChisel be) { Log($"no chiselled block at {x} {y} {z}"); return; }
            be.WasPlaced(of, "x"); be.BlockIds = new[] { of.Id }; be.VoxelCuboids = left.Select(q => BlockEntityMicroBlock.ToUint(q.X1, q.Y1, q.Z1, q.X2, q.Y2, q.Z2, 0)).ToList(); be.RegenSelectionBoxes(sapi.World, null); be.MarkDirty(true); sapi.World.BlockAccessor.GetChunkAtBlockPos(be.Pos)?.MarkModified(); });
        }
        readonly List<Action> carving = new();
        /// <summary>Real blocks need a moment to be there before anybody can carve them.</summary>
        IEnumerable<double> Carved() { yield return .5; foreach (var c in carving) c(); carving.Clear(); yield return .4; }
        const string Pine = "game:planks-pine-ud";

        /// <summary>A log hollowed out: walls two sixteenths thick, the floor three, the ends three.</summary>
        ISubGridBody Dugout(int x, int z, int length, int hole = 0)
        {
            var b = atlas.CreateBody("dugout", At(x, z).ToVec3d().Add(0, 1, 0)); for (int i = 0; i < length; i++)
            {
                var left = new List<(int, int, int, int, int, int)> { (0, 3, 0, 16, 16, 2), (0, 3, 14, 16, 16, 16) }; if (i == 0) left.Add((0, 3, 2, 3, 16, 14)); if (i == length - 1) left.Add((13, 3, 2, 16, 16, 14));
                if (hole > 0 && i == length / 2) { left.Add((0, 0, 0, 16, 3, 8 - hole)); left.Add((0, 0, 8, 16, 3, 16)); left.Add((0, 0, 8 - hole, 8 - hole, 3, 8)); left.Add((8, 0, 8 - hole, 16, 3, 8)); } else left.Add((0, 0, 0, 16, 3, 16));
                Worked(b, i, 0, z: 0, Pine, left.ToArray());
            }
            return b;
        }
        /// <summary>An open boat of thin boards, long by wide by high, each at the outer side of its block. With a gap where one block of the side is missing.</summary>
        ISubGridBody Skiff(int x, int z, int length, int wide, int high, int thick, bool gap = false)
        {
            var b = atlas.CreateBody("skiff", At(x, z).ToVec3d().Add(0, 1, 0)); for (int j = 0; j < high; j++) for (int i = 0; i < length; i++) for (int k = 0; k < wide; k++)
            {
                var left = new List<(int, int, int, int, int, int)>(); int f = j == 0 ? thick : 0; if (j == 0) left.Add((0, 0, 0, 16, thick, 16)); if (i == 0) left.Add((0, f, 0, thick, 16, 16)); if (i == length - 1) left.Add((16 - thick, f, 0, 16, 16, 16)); if (k == 0) left.Add((0, f, 0, 16, 16, thick)); if (k == wide - 1) left.Add((0, f, 16 - thick, 16, 16, 16));
                if (left.Count > 0 && !(gap && j == 0 && i == 2 && k == 0)) Worked(b, i, j, k, Pine, left.ToArray());
            }
            return b;
        }

        IEnumerable<double> Boatyard()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); yield return .1; double sea = double.NaN; double Line(ISubGridBody b) { var c = b.Position; return b.WorldToLocal(new Vec3d(c.X, sea, c.Z)).Y; } double Dry(ISubGridBody b) => ((SubGridBody)b).Map.Basins.Sum(q => q.Volume); double Bilge(ISubGridBody b) => ((SubGridBody)b).Map.Basins.Sum(q => q.Water);
            string Tell(ISubGridBody b) { var s = Hydrostatics.Settle(b); return FormattableString.Invariant($"weighs {b.Mass:0} kg, lies {Line(b):0.00} deep, reckoned {s.Line:0.00}, {Dry(b):0.00} blocks of dry room, {Bilge(b):0.00} of water in it, lean {Tilt(b):0.0}"); }

            // where the surface is: a beam of known weight tells
            { var b = atlas.CreateBody("beam", At(30, 0).ToVec3d().Add(0, 1, 0)); for (int i = 0; i < 4; i++) for (int k = 0; k < 4; k++) b.SetBlock(i, 0, k, Pine); yield return .3; Run(12); double deep = b.Mass / 16 / 1000; sea = b.LocalToWorld(new Vec3d(2, deep, 2)).Y; Check("a platform of whole blocks floats as deep as its wood is heavy", Math.Abs(b.SubmergedBlocks * 1000 / b.Mass - 1) < .02 && Math.Abs(sea - h.Surface - 1) < .15 && Tilt(b) < .5, $"{b.Mass / 16:0} kg a block, {deep:0.00} deep, surface {sea - h.Surface:0.00} above the topmost layer of water, {Tell(b)}"); Unmake(b); }

            { var b = Dugout(30, 0, 5); foreach (var t in Carved()) yield return t; Run(12); double book = b.Mass / 5 / 1000; Check("a hollowed log is a boat", Math.Abs(Line(b) - book) < .04 && Dry(b) > 2.5 && Bilge(b) < .001 && Tilt(b) < 2, $"worked out {book:0.00} deep, {Tell(b)}");
              double before = Line(b); var load = atlas.CreateBody("load", new Vec3d()); b.SetBlock(2, 1, 0, "game:planks-pine-ud"); yield return .4; Run(12); Check("and carries a block of wood on top", Bilge(b) < .001 && Line(b) > before + .05, $"{Tell(b)}"); atlas.RemoveBody(load.Id); Unmake(b); }
            { var b = Dugout(30, 0, 5, 2); foreach (var t in Carved()) yield return t; Run(3); double w0 = Bilge(b); Run(20); double w1 = Bilge(b);
              // How much is in her at first hangs on the moment she is hollowed out, and a busy server shifts that. So the next 20 seconds count, against what a hole of 2 by 2 sixteenths lets through under the height of the sea over it.
              double due = w0; for (int i = 0; i < 400; i++) due += .6 * .125 * .125 * Math.Sqrt(2 * G * Math.Max(0, (b.Mass + 1000 * due) / 5000 - due / Dry(b))) * .05; double rate = (w1 - w0) / (due - w0); double sec = 23, was = -1; while (Bilge(b) > was + .002 && sec < 900) { was = Bilge(b); Run(5); sec += 5; } double inside = ((SubGridBody)b).Map.Basins[0].Level; Check("a hole two fingers wide in its floor lets it fill slowly, until the water stands as high inside as outside", w0 < Dry(b) / 4 && Math.Abs(rate - 1) < .15 && sec is > 30 and < 600 && Math.Abs(inside - Line(b)) < .03 && Bilge(b) > .3, $"{w0:0.00} blocks of water after 3 s, {w1:0.00} after 23 s where {due:0.00} are due, no more after {sec:0} s, stands {inside:0.00} high, {Tell(b)}"); double low = Line(b); Worked(b, 2, 0, 0, Pine, (0, 0, 0, 16, 3, 16), (0, 3, 0, 16, 16, 2), (0, 3, 14, 16, 16, 16)); foreach (var t in Carved()) yield return t; Run(90); Check("patched, it is bailed out and rises again", Bilge(b) < .01 && Line(b) < low - .05, $"{Tell(b)}"); Unmake(b); }
            yield return .1;
            foreach (int thick in new[] { 1, 2 }) { var b = Skiff(30, 0, 7, 3, 2, thick); foreach (var t in Carved()) yield return t; Run(15); double book = b.Mass / 21 / 1000, room = (7 - thick / 8.0) * (3 - thick / 8.0) * (2 - thick / 16.0); Check($"a boat of boards {thick * 6} cm thick floats and stays dry", Math.Abs(Line(b) - book) < .05 && Math.Abs(Dry(b) - room) < .1 && Bilge(b) < .001 && Tilt(b) < 1, $"worked out {book:0.00} deep with {room:0.00} blocks of room, {Tell(b)}"); Unmake(b); }
            { var b = Skiff(30, 0, 7, 3, 2, 2, true); foreach (var t in Carved()) yield return t; Run(60); Check("with one board of its side missing it swamps", Bilge(b) > .5 || Dry(b) < 1, $"{Tell(b)}"); Unmake(b); }
            yield return .1;
            // the same boat of half slabs for a floor and whole blocks for sides, and a raft of slabs
            { var b = atlas.CreateBody("slabs", At(30, 0).ToVec3d().Add(0, 1, 0)); for (int i = 0; i < 6; i++) for (int k = 0; k < 4; k++) { bool side = i is 0 or 5 || k is 0 or 3; b.SetBlock(i, 0, k, side ? Pine : "game:plankslab-pine-down-free"); if (side) b.SetBlock(i, 1, k, Pine); } yield return .5; Run(12); double book = b.Mass / 24 / 1000; Check("a floor of slabs is tight as well", Math.Abs(Line(b) - book) < .06 && Bilge(b) < .001 && Math.Abs(Dry(b) - 12) < .1, $"worked out {book:0.00} deep, {Tell(b)}"); Unmake(b); }
            { var b = atlas.CreateBody("raft", At(30, 0).ToVec3d().Add(0, 1, 0)); for (int i = 0; i < 5; i++) for (int k = 0; k < 5; k++) b.SetBlock(i, 0, k, "game:plankslab-pine-down-free"); yield return .5; Run(12); double book = b.Mass / 25 / 1000; Check("a raft of slabs lies half as deep", Math.Abs(Line(b) - book) < .04, $"worked out {book:0.00} deep, {Tell(b)}"); Unmake(b); }
            yield return .1;
            // the long way round finds the same as the short one
            foreach (var (name, b) in new (string, ISubGridBody)[] { ("an airship", Flyer(45, h.Surface + 1, 0)?.Body), ("a barge with rooms", Barge(60, .4, 13)) })
            {
                if (b == null) { Check($"{name} is there", false, $""); continue; } yield return 1; string Sum() { var m = ((SubGridBody)b).Map; return FormattableString.Invariant($"{m.Basins.Count} rooms {m.Basins.Sum(q => q.Volume):0.00} rim {string.Join("/", m.Basins.Select(q => q.Rim is { } r ? $"{r.Y + q.Rise:0.00}" : "shut").OrderBy(q => q))} bags {m.Bags.Count} {m.Bags.Sum(q => q.Volume):0} cloth {m.Bags.Sum(q => q.Skin):0} sides {m.Panels.Length}"); }
                string was = Sum(); var top = b.GetBlockPositions().OrderByDescending(q => q.Y).ThenBy(q => q.X).First(); Worked(b, top.X, top.Y + 1, top.Z, Pine, (7, 0, 7, 9, 16, 9)); foreach (var t in Carved()) yield return t; string now = Sum(); Check($"with a small post on top {name} is still the same hull", was == now, $"{was} | {now}");
                double ms = 0; if (((SubGridBody)b).Map is { } map) { var sw = Stopwatch.StartNew(); for (int i = 0; i < 5; i++) { b.SetBlock(top.X, top.Y + 2, top.Z, i % 2 == 0 ? Pine : "game:air"); var _ = ((SubGridBody)b).Map; } ms = sw.Elapsed.TotalMilliseconds / 5; } Log($"  {name}: a change costs {ms:0.0} ms"); Unmake(b); yield return .1;
            }
            { var b = Skiff(30, 0, 20, 9, 4, 1); foreach (var t in Carved()) yield return t; int n = b.BlockCount; var sw = Stopwatch.StartNew(); b.SetBlock(5, 1, 4, Pine); var m = ((SubGridBody)b).Map; double ms = sw.Elapsed.TotalMilliseconds; Run(10); Check("a large hull of worked boards is no burden", ms < 60 && Bilge(b) < .001, $"{n} worked blocks, a change costs {ms:0.0} ms, a step {Time(b):0.000} ms, {Tell(b)}"); Unmake(b); }
            Clear(); yield return .1;
        }
        double Time(ISubGridBody b) => Cheapest(6) / 2;          // two steps in a tick
        void Unmake(ISubGridBody b) { atlas.RemoveBody(b.Id); }
    }
}
namespace HullsRobot
{
    /// <summary>The adze in somebody's hand: how many strokes a board takes, what is left, and whether a row of logs worked by it is a boat one can cast off.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> Woodworking()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); yield return .1; var ba = sapi.World.BlockAccessor; var who = Person("shipwright", 990030); var adze = sapi.World.GetItem(new AssetLocation("horizonshulls:adze-steel")) as ItemAdze; if (adze == null) { Check("there is an adze", false, $""); yield break; }
            BlockSelection On(BlockPos p, BlockFacing f, double u = .5, double v = .5) => new() { Position = p.Copy(), Face = f, HitPosition = f.Axis switch { EnumAxis.X => new Vec3d(f.Normali.X > 0 ? 1 : 0, v, u), EnumAxis.Y => new Vec3d(u, f.Normali.Y > 0 ? 1 : 0, v), _ => new Vec3d(u, v, f.Normali.Z > 0 ? 1 : 0) } };
            // As the game does it: press, hold for so long, let go.
            void Work(BlockPos p, BlockFacing f, Cut cut, double sec, double u = .5, double v = .5) { if (who.Slot.Itemstack?.Item != adze) who.Slot.Itemstack = new ItemStack(adze); adze.SetToolMode(who.Slot, who.Player, null, (int)cut); var s = On(p, f, u, v); if (!Woodwork.Takes(sapi, p, who.Player) || !adze.Begin(who.Body, who.Player, s)) return; for (double t = 0; t <= sec + .001; t += .01) adze.Work((float)t, who.Slot, who.Body, who.Player, s); }
            double Left(BlockPos p) => ba.GetBlockEntity(p) is BlockEntityMicroBlock be ? be.VolumeRel : ba.GetBlock(p).Id == 0 ? 0 : 1; string Shape(BlockPos p) { var boxes = ba.GetBlock(p).GetCollisionBoxes(ba, p); return boxes == null ? "nothing" : string.Join(" ", boxes.Select(b => FormattableString.Invariant($"{b.X1 * 16:0},{b.Y1 * 16:0},{b.Z1 * 16:0}-{b.X2 * 16:0},{b.Y2 * 16:0},{b.Z2 * 16:0}"))); }
            var o = new BlockPos(h.O.X - 14, h.Surface + 6, h.O.Z + 2, 0); int pine = h.Id("game:planks-pine-ud"), log = h.Id("game:log-placed-pine-ud"); ba.SetBlock(pine, o); yield return .2;
            Work(o, BlockFacing.UP, Cut.Board, .17); Check("one stroke takes one layer off", Math.Abs(Left(o) - 15 / 16.0) < .001, $"{Left(o) * 16:0.0} of 16 left: {Shape(o)}");
            Work(o, BlockFacing.UP, Cut.Board, .16 * 13 + .02); Check("a board two sixteenths thick is done in two or three seconds", Math.Abs(Left(o) - 2 / 16.0) < .001 && Shape(o) == "0,0,0-16,2,16", $"{Shape(o)}, blade {who.Slot.Itemstack?.Collectible.GetRemainingDurability(who.Slot.Itemstack)} left");
            Work(o, BlockFacing.UP, Cut.Board, 5); Check("the last layer stays", Math.Abs(Left(o) - 1 / 16.0) < .001, $"{Shape(o)}");
            // it goes into the bag with its shape and comes out again
            var drop = ba.GetBlock(o).GetDrops(sapi.World, o, who.Player); var q = o.AddCopy(3, 0, 0); if (drop?.Length == 1) { ba.SetBlock(drop[0].Block.Id, q, drop[0]); } yield return .2; Check("picked up and set down it is still that board", drop?.Length == 1 && Math.Abs(Left(q) - 1 / 16.0) < .001, $"{drop?.FirstOrDefault()?.GetName()}: {Shape(q)}"); ba.SetBlock(0, q);
            ba.SetBlock(pine, o); Work(o, BlockFacing.UP, Cut.Slope, .16 * 16 + .02, .1); double half = Left(o); Check("a slope of sixteen strokes is half a block", Math.Abs(half - .5) < .05, $"{half:0.000} left"); Work(o, BlockFacing.UP, Cut.Slope, .16 * 17, .1); Check("and goes on until nothing is left of it", Left(o) < .05, $"{Left(o):0.000} left");
            ba.SetBlock(h.Id("game:rock-granite"), o); Work(o, BlockFacing.UP, Cut.Board, 2); Check("stone does not mind it", Left(o) == 1, $"{ba.GetBlock(o).Code}"); ba.SetBlock(0, o); yield return .1;
            // one worked block is the pattern for others: as it is, turned with whoever cuts it, and mirrored
            {
                void Turn(BlockFacing to) { who.Body.Pos.Yaw = (float)Math.Atan2(to.Normali.X, to.Normali.Z); who.Body.Pos.Pitch = GameMath.PI; } var like = o.AddCopy(3, 0, 0); ba.SetBlock(h.Id("game:chiseledblock"), like); var one = (BlockEntityChisel)ba.GetBlockEntity(like); one.WasPlaced(sapi.World.GetBlock(pine), "x"); one.VoxelCuboids = new List<uint> { BlockEntityMicroBlock.ToUint(0, 0, 0, 16, 3, 8, 0), BlockEntityMicroBlock.ToUint(4, 3, 0, 6, 9, 5, 0) }; one.MarkDirty(true);
                bool Same(BlockPos p, System.Func<int, int, (int, int)> to) { var x0 = Woodwork.Bits(sapi.World, like); var x1 = Woodwork.Bits(sapi.World, p); if (x1 == null) return false; bool H(byte[] b, int x, int y, int z) { int i = (y * 16 + z) * 16 + x; return (b[i >> 3] >> (i & 7) & 1) != 0; } for (int x = 0; x < 16; x++) for (int y = 0; y < 16; y++) for (int z = 0; z < 16; z++) { var (u, w) = to(x, z); if (H(x0, x, y, z) != H(x1, u, y, w)) return false; } return true; }
                if (who.Slot.Itemstack?.Item != adze) who.Slot.Itemstack = new ItemStack(adze); Turn(BlockFacing.NORTH); adze.TakePattern(who.Slot, who.Body, like); ba.SetBlock(pine, o); Work(o, BlockFacing.UP, Cut.Copy, 4); bool copied = Same(o, (x, z) => (x, z)); string was = Shape(o);
                ba.SetBlock(pine, o); Turn(BlockFacing.EAST); Work(o, BlockFacing.UP, Cut.Copy, 4); bool turned = Same(o, (x, z) => (15 - z, x)); ba.SetBlock(pine, o); Turn(BlockFacing.NORTH); Work(o, BlockFacing.NORTH, Cut.Mirror, 4); bool mirrored = Same(o, (x, z) => (15 - x, z)); ba.SetBlock(pine, o); Turn(BlockFacing.SOUTH); Work(o, BlockFacing.UP, Cut.Mirror, 4); bool both = Same(o, (x, z) => (x, 15 - z));
                Check("one worked block is the pattern for the next", copied && turned && mirrored && both, $"copied {copied}, turned with whoever cuts {turned}, mirrored {mirrored}, mirrored from the other side {both}: {was}"); ba.SetBlock(0, o); ba.SetBlock(0, like); yield return .1;
            }
            // five logs in the water, hollowed from above, with a helm and a capstan: a boat
            var c = At(34, 0); int n = 6; for (int i = 0; i < n; i++) { var p = c.AddCopy(i, 0, 0); ba.SetBlock(log == 0 ? pine : log, p); } yield return .3; double took = 0; for (int i = 0; i < n; i++) { var p = c.AddCopy(i, 0, 0); Work(p, BlockFacing.UP, Cut.Hollow, .16 * 14 + .02); took += .16 * 14; } yield return .3;
            Check("a row of logs is hollowed into one trough", Enumerable.Range(0, n).All(i => Left(c.AddCopy(i, 0, 0)) < .45) && !ba.GetBlock(c.AddCopy(2, 0, 0)).GetCollisionBoxes(ba, c.AddCopy(2, 0, 0)).Any(b => b.X1 < .01 && b.X2 < .2), $"{took:0} s of work, {Shape(c)} | {Shape(c.AddCopy(2, 0, 0))}");
            var body = atlas.Assemble("trough", Enumerable.Range(0, n).Select(i => c.AddCopy(i, 0, 0)).ToList()); yield return .6; Run(12); double deep = body.Mass / n / 1000, line = body.WorldToLocal(new Vec3d(body.Position.X, h.Surface + .875, body.Position.Z)).Y; double Room() => ((SubGridBody)body).Map.Basins.Sum(b => b.Volume);
            Check("afloat it carries itself and stays dry inside", Math.Abs(line - deep) < .05 && Room() > n * .55 && Tilt(body) < 2, $"{body.Mass:0} kg, lies {line:0.00} deep, worked out {deep:0.00}, {Room():0.00} blocks of dry room, lean {Tilt(body):0.0}");
            // and somebody goes on carving aboard: through the floor
            var live = atlas.LivePos(body.Id, 2, 0, 0); var at = body.GetBlockPositions().OrderBy(b => b.X).ElementAt(2); live = atlas.LivePos(body.Id, at.X, at.Y, at.Z); double thin = Left(live); if (ba.GetBlockEntity(live) is BlockEntityChisel be) { be.BeginEdit(out var vox, out var mat); for (int x = 6; x < 10; x++) for (int z = 6; z < 10; z++) for (int y = 0; y < 16; y++) vox[x, y, z] = false; be.EndEdit(vox, mat); be.RegenSelectionBoxes(sapi.World, null); be.MarkDirty(true); } yield return .5; Run(120);
            Check("a hole in the floor lets the sea in", ((SubGridBody)body).Map.Basins.Sum(b => b.Water) > .3 && atlas.GetBody(body.Id) != null, $"floor {thin * 16:0.0} sixteenths of the block left, {((SubGridBody)body).Map.Basins.Sum(b => b.Water):0.00} blocks of water in it"); Clear(); yield return .1;
        }
    }
}
