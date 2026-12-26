using System;
using System.Collections.Generic;
using System.Linq;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Hubs, rings, nacelles, stub wings and wings in the real game: how they look, ashore and turning in the air, and what they say when a player looks at them. runclient.sh whirl</summary>
    public sealed partial class Hands
    {
        IEnumerable<double> Stand(Vec3d at, Func<Vec3d> to) { Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; capi.SendChatMessage(FormattableString.Invariant($"/tp ={at.X:0.0} {at.Y:0.0} ={at.Z:0.0}")); for (double t = 0; t < 1.8; t += .1) { Look(to()); yield return .1; } }
        string Says(BlockPos p) => capi.World.BlockAccessor.GetBlock(p).GetPlacedBlockInfo(capi.World, p, capi.World.Player).Trim().Replace("\r", "").Replace("\n", " | ");

        IEnumerable<double> Whirled()
        {
            capi.SendChatMessage("/gamemode creative"); foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            BlockPos root = null; foreach (var w in Until(() => (root = FindBlock("horizonshulls:wingroot-north-right", 24)) != null && FindBlock("horizonshulls:hub-north", 24) is { } q && (capi.World.BlockAccessor.GetBlockEntity(q) as HubEntity)?.Pieces.Count > 0, 40)) yield return w; if (root == null) { Check("the show is there", false, $"no wing root"); yield break; }
            var c = root.ToVec3d().Add(-1, -1, 0); Vec3d At(double x, double y, double z) => c.AddCopy(x + .5, y, z + .5); yield return 2;
            var hub = root.AddCopy(-4, 2, 0); var prop = root.AddCopy(-1, 1, 10); foreach (var (what, p) in new[] { ("wing", root), ("fin", root.AddCopy(-1, 3, 12)), ("rotor", hub), ("propeller", prop) }) Log($"{what} says: {Says(p)}");
            { int Points(BlockPos p) { var q = capi.World.BlockAccessor.GetBlockEntity(p) as HubEntity; var m = q?.GetType().GetMethod("Mesh", (System.Reflection.BindingFlags)62).Invoke(q, new object[] { capi }) as MeshData; return m?.VerticesCount ?? 0; } Check("the blades have a picture", Points(hub) > 400 && Points(prop) > 200, $"{Points(hub)} and {Points(prop)} points"); }
            Check("hub and wing root tell what they measured", Says(hub).Contains("4 blades") && Says(root).Contains("blocks out") && !Says(root).Contains("horizonshulls:") && !Says(hub).Contains("horizonshulls:"), $"see above");
            foreach (var (name, x, y, z, tx, ty, tz) in new[] { ("w1-both", 6.0, 3.5, -9.0, -1.0, 2.0, 2.0), ("w2-nacelle", -5.5, 2.2, -5.5, -3.0, 1.8, 0.0), ("w3-ring-from-above", -8.0, 8.5, -5.0, -3.0, 3.0, 0.0), ("w4-wing", 5.5, 3.6, -4.0, 4.0, 2.2, 0.0), ("w5-wing-tip", 10.0, 2.6, .6, 6.0, 2.4, 0.0), ("w6-propeller", 2.5, 2.4, 7.0, 0.0, 2.4, 11.0), ("w7-stub-wing", -1.5, 3.2, -2.6, -1.5, 1.3, 0.0), ("w8-from-behind", -7.0, 4.0, 7.0, -3.0, 2.4, 0.0) })
            { foreach (var w in Stand(At(x, y, z), () => At(tx, ty, tz))) yield return w; Look(At(tx, ty, tz)); foreach (var w in Shot(name)) yield return w; }
            foreach (var w in Stand(At(-3, 2.2, -4), () => At(-3, 3.4, 0))) yield return w; foreach (var w in Shot("w9-what-it-says", true)) yield return w;

            // in the air
            var quad = mine.GetAllBodies().FirstOrDefault(q => q.Name == "quad"); if (quad == null) { Check("the craft on four rotors is there", false, $"{mine.GetAllBodies().Count} bodies"); yield break; }
            foreach (var w in Until(() => quad.Position.Y > c.Y + 7, 30)) yield return w; Vec3d Q(double x, double y, double z) => quad.LocalToWorld(new Vec3d(x + .5, y, z + .5));
            foreach (var (name, x, y, z, ty) in new[] { ("w10-four-rotors", 16.0, 6.0, 20.0, 1.0), ("w11-from-below", 11.0, -5.0, 9.0, 2.0), ("w12-one-of-them", 12.5, 5.0, 13.0, 3.0) })
            { var to = name == "w12-one-of-them" ? (7.0, 3.0, 7.0) : (0.0, ty, 0.0); foreach (var w in Stand(Q(x, y, z), () => Q(to.Item1, to.Item2, to.Item3))) yield return w; Look(Q(to.Item1, to.Item2, to.Item3)); foreach (var w in Shot(name)) yield return w; }
            double a0 = quad.GetSignal("shaft0"); yield return 1; double a1 = quad.GetSignal("shaft0"); Check("the shafts turn in this player's game", Math.Abs(a1 - a0) > 10, $"{(a1 - a0) / GameMath.TWOPI * 60 / 9:0} turns a minute at the rotor");
            // the ship with a balloon and two rotors
            var big = mine.GetAllBodies().Where(q => q.Name != "quad" && q.Bags.Count > 0).OrderByDescending(q => q.BlockCount).FirstOrDefault(); if (big == null) { Check("the balloon ship is there", false, $"none"); yield break; } var hp = Part(big, "helm"); foreach (var w in Until(() => big.LocalToWorld(new Vec3d()).Y > c.Y + 6, 60)) yield return w;
            foreach (var (name, x, y, z, tx, ty) in new[] { ("w13-ship", 24.0, 2.0, 30.0, -8.0, 7.0), ("w14-ship-near", 3.0, 3.5, 17.0, -9.0, 2.0), ("w15-from-the-deck", -1.5, .2, 0.0, -10.0, 3.0) }) { foreach (var w in Stand(World(big, hp, x, y, z), () => World(big, hp, tx, ty, name == "w15-from-the-deck" ? 9 : 0))) yield return w; Look(World(big, hp, tx, ty, name == "w15-from-the-deck" ? 9 : 0)); foreach (var w in Shot(name)) yield return w; }
            var fps = capi.World.Player.Entity; yield return .5;
            // the pages in the handbook
            capi.Settings.Bool["noHandbookPause"] = true; foreach (var page in new[] { "horizonshulls-blades", "horizonshulls-wings" }) { capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://" + page)); yield return 1.5; var book = capi.Gui.OpenedGuis.FirstOrDefault(g => g.GetType().Name.Contains("Handbook")); Check($"the handbook opens at {page}", book != null, $""); foreach (var w in Shot("w16-" + page, true)) yield return w; book?.TryClose(); yield return .5; }
        }
    }
}
