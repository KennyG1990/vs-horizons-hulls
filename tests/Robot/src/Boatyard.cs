using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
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
            { var b = Dugout(30, 0, 5, 2); foreach (var t in Carved()) yield return t; Run(3); double y0 = Line(b), w0 = Bilge(b); Run(20); double w1 = Bilge(b); double sec = 23, was = -1; while (Bilge(b) > was + .002 && sec < 900) { was = Bilge(b); Run(5); sec += 5; } double inside = ((SubGridBody)b).Map.Basins[0].Level; Check("a hole two fingers wide in its floor lets it fill slowly, until the water stands as high inside as outside", w0 < .1 && w1 > w0 + .05 && sec is > 30 and < 600 && Math.Abs(inside - Line(b)) < .03 && Bilge(b) > .3, $"{w0:0.00} blocks of water after 3 s, {w1:0.00} after 23 s, no more after {sec:0} s, stands {inside:0.00} high, {Tell(b)}"); double low = Line(b); Worked(b, 2, 0, 0, Pine, (0, 0, 0, 16, 3, 16), (0, 3, 0, 16, 16, 2), (0, 3, 14, 16, 16, 16)); foreach (var t in Carved()) yield return t; Run(90); Check("patched, it is bailed out and rises again", Bilge(b) < .01 && Line(b) < low - .05, $"{Tell(b)}"); Unmake(b); }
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
        double Time(ISubGridBody b) { var sw = Stopwatch.StartNew(); Run(5); return sw.Elapsed.TotalMilliseconds / 200; }
        void Unmake(ISubGridBody b) { atlas.RemoveBody(b.Id); }
    }
}
