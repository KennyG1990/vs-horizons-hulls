using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Played with keys and mouse in survival: a hole outlasts laying up and is mended with the plank, bell and receiver are mounted by hand, and she keeps her place in still air (#51, #59, #17, #18).</summary>
    public sealed partial class Hands
    {
        void Hits(bool press) => mouse.Invoke(game, new object[] { EnumMouseButton.Left, press });
        Ship Afloat(ShipYard yard) => atlas.GetAllBodies().Select(q => yard.Get(q.Id)).FirstOrDefault(q => q != null);

        /// <summary>Stands before the capstan and clicks it. Sneaking lays her up, otherwise she is cast off.</summary>
        IEnumerable<double> Capstan(bool up)
        {
            var at = up && Afloat(Robot.Server.ModLoader.GetModSystem<ShipYard>()) is { } s ? World(s.Body, Part(s.Body, "capstan"), 0, .6, 0) : FindBlock("horizonshulls:capstan", 24).ToVec3d().Add(.5, .6, .5);
            if (up) { Key("sneak", true); yield return .3; }
            Look(at); yield return .3; foreach (var w in Click()) yield return w; if (up) Key("sneak", false); yield return 1.5;
        }

        IEnumerable<double> Keeps()
        {
            double w0 = 0; while ((FindBlock("horizonshulls:capstan", 24) == null || FindBlock("horizonshulls:engine", 24) == null) && w0 < 60) { yield return .5; w0 += .5; }
            foreach (var c in new[] { "/gamemode survival", "/weather setw still" }) { capi.SendChatMessage(c); yield return .5; }
            yield return 4; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            var yard = Robot.Server.ModLoader.GetModSystem<ShipYard>(); var sba = Robot.Server.World.BlockAccessor;
            var wheel = FindBlock("horizonshulls:engine", 24).AddCopy(6, 0, 0); Vec3d Rel(double x, double z) => wheel.ToVec3d().Add(x - 3 + .5, 0, z + .5); BlockPos Cell(int x, int y, int z) => wheel.AddCopy(x - 3, y - 1, z);

            // bell and receiver, put on the deck by hand while she is still blocks
            foreach (var (x, z, j) in new[] { (-3.0, 4.9, false), (1.0, 4.9, false), (1.0, .8, true), (4.4, .6, false) }) foreach (var w in Walk(() => Rel(x, z), j)) yield return w;
            foreach (var (code, x, z) in new[] { ("alarmbell", 5, 1), ("receiver", 5, -1) })
            {
                HotbarGets($"horizonshulls:{code}-north"); yield return .6; Look(Cell(x, 1, z).ToVec3d().Add(.5, .02, .5)); yield return .3; foreach (var w in Click()) yield return w; yield return .5;
                Check($"the {code} is put on the deck by hand", FindBlock("horizonshulls:" + code, 12) != null, $"at {FindBlock("horizonshulls:" + code, 12)}, looking at {Me.BlockSelection?.Block?.Code}");
            }
            HotbarGets(null); yield return .5;

            // a hen aboard, for #37: she must not be left standing in the planks or in the water when the ship becomes blocks
            Entity hen = null; var perch = Cell(2, 1, -1).ToVec3d().Add(.5, .05, .5);
            Robot.Server.Event.EnqueueMainThreadTask(() => { hen = Robot.Server.World.ClassRegistry.CreateEntity(Robot.Server.World.GetEntityType(new AssetLocation("game:chicken-hen"))); hen.Pos.SetPos(perch); Robot.Server.World.SpawnEntity(hen); }, "hullsrobot-hen"); yield return 1.5;

            // a hole, as a rock makes it, in the side towards the jetty
            foreach (var w in Capstan(false)) yield return w; var s = Afloat(yard); if (s == null) { Check("she is launched", false, $"no ship"); yield break; }
            var plank = s.Body.GetBlockPositions().Where(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:plywood-pine" && s.Body.Cavities.Any(c => !c.IsTank && c.Borders(p.X, p.Y, p.Z))).OrderByDescending(p => p.Z).ThenBy(p => Math.Abs(World(s.Body, p, 0, 0, 0).X - Rel(1, 0).X)).First();
            s.Body.Cavities.First(c => !c.IsTank && c.Borders(plank.X, plank.Y, plank.Z)).AddLeak(new Vec3d(plank.X + .5, plank.Y + .1, plank.Z + .5), .02); yield return 3; double was = s.TotalLeakArea;
            foreach (var w in Shot("k0-with-a-hole", true)) yield return w;
            foreach (var w in Capstan(true)) yield return w; bool blocks = atlas.GetAllBodies().Count == 0; yield return 1; var stands = hen == null ? new Vec3d() : hen.Pos.XYZ - Cell(0, 1, 0).ToVec3d().Add(.5, 0, .5);
            Check("a hen aboard stands on the deck when the ship is blocks again", blocks && hen is { Alive: true } && Math.Abs(stands.X) < 8 && Math.Abs(stands.Z) < 2.6 && stands.Y > -.1 && stands.Y < 1.5, $"alive {hen?.Alive}, {stands.X:0.0} {stands.Y:0.0} {stands.Z:0.0} from the middle of the deck");
            if (hen != null) { Look(hen.Pos.XYZ.Add(0, .3, 0)); foreach (var w in Shot("k0b-a-hen-on-the-deck")) yield return w; }
            foreach (var w in Capstan(false)) yield return w; s = Afloat(yard); yield return 2;
            Check("laid up and cast off again by hand, she still has her hole", blocks && s != null && was > 0 && Math.Abs(s.TotalLeakArea - was) < 1e-4, $"blocks again {blocks}, hole {was:0.000} then {s?.TotalLeakArea:0.000} m2");
            foreach (var w in Capstan(true)) yield return w;

            // the plank out and a new one in, from the jetty
            foreach (var w in Walk(() => Rel(1, .8))) yield return w; foreach (var w in Walk(() => Rel(1, 4.7), true)) yield return w;
            BlockPos hole = null;
            if (sba.GetBlockEntity(FindBlock("horizonshulls:capstan", 24)) is CapstanEntity keeper)
            {
                var t = new TreeAttribute(); keeper.ToTreeAttributes(t); var n = (t.GetString("holes") ?? "").Split(',');
                double Of(int i) => double.Parse(n[i], CultureInfo.InvariantCulture); if (n.Length > 3) hole = new Vec3d(keeper.Pos.X + Of(0), keeper.Pos.Y + Of(1), keeper.Pos.Z + Of(2)).AsBlockPos;
            }
            if (hole == null) { Check("the capstan knows the hole", false, $"nothing kept"); yield break; }
            foreach (var w in Walk(() => new Vec3d(hole.X + .5, 0, Rel(0, 4.4).Z))) yield return w; HotbarGets("game:axe-felling-iron"); yield return .6; Look(hole.ToVec3d().Add(.5, .6, .9)); yield return .3; foreach (var w in Shot("k1-the-plank-with-the-hole", true)) yield return w;
            var had = sba.GetBlock(hole).Code; Hits(true); double hit = 0; while (sba.GetBlock(hole).Id != 0 && hit < 20) { yield return .1; hit += .1; } Hits(false); yield return .5; bool gone = sba.GetBlock(hole).Id == 0; foreach (var w in Shot("k2-plank-out")) yield return w;
            HotbarGets(had.ToString()); yield return .6; Look(hole.ToVec3d().Add(.5, .02, .8)); yield return .3; foreach (var w in Click()) yield return w; yield return .5; Check("the plank comes out and a new one goes in", gone && sba.GetBlock(hole).Code.Equals(had), $"{had} out after {hit:0.0} s, now {sba.GetBlock(hole).Code}"); HotbarGets(null); yield return .3;

            // up, and hold a place in still air
            foreach (var w in TakeOff(12)) yield return w; s = yard.Get(flown.Id); Check("mended, she has no hole", s != null && s.TotalLeakArea == 0, $"{s?.TotalLeakArea:0.000} m2");
            foreach (var w in Valve(.4)) yield return w; yield return 14; double fast = helm.Status.Speed; var spot = Real.Position.Clone(); helm.Window.Click("place"); double most = 0, late = 0, lean = 0; string tale = "";
            for (int i = 0; i < 240; i++)
            {
                yield return 1; double off = Math.Sqrt(Math.Pow(Real.Position.X - spot.X, 2) + Math.Pow(Real.Position.Z - spot.Z, 2)); most = Math.Max(most, off); if (i >= 180) late = Math.Max(late, off);
                lean = Math.Max(lean, Math.Acos(GameMath.Clamp(Real.DirectionToWorld(new Vec3d(0, 1, 0)).Y, -1, 1)) * GameMath.RAD2DEG); if (i % 20 == 19) tale += $" {off:0.0}"; if (i == 60) foreach (var w in Shot("k3-holding-in-still-air", true)) yield return w;
            }
            Check("in still air she comes back to her place and stays there", late < 8 && lean < 15 && (helm.Status.On & Holds.Place) != 0, $"from {fast:0.0} blocks/s, {most:0.0} off at most, {late:0.0} in the fourth minute, leaned {lean:0} degrees at most, wind {helm.Status.Wind:0.0}, every 20 s:{tale}");
            foreach (var w in Shot("k4-still-there", true)) yield return w;
            Look(World(flown, wheelAt, 2, .4, 1)); foreach (var w in Shot("k5-the-bell")) yield return w; Look(World(flown, wheelAt, 2, .4, -1)); foreach (var w in Shot("k6-the-receiver")) yield return w;
        }
    }
}
