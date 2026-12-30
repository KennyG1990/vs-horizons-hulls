using System;
using System.Collections.Generic;
using System.Linq;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>Names a berth and sends the ship to another one, with the mouse and the keys of a player (#53).</summary>
    public sealed partial class Hands
    {
        /// <summary>Clicks a button of a window where it is drawn.</summary>
        IEnumerable<double> Press(GuiDialog of, string key)
        {
            var b = of.SingleComposer.GetButton(key)?.Bounds; if (b == null) { Check($"there is a button {key}", false, $"in {of.GetType().Name}"); yield break; }
            int x = (int)(b.absX + b.OuterWidth / 2), y = (int)(b.absY + b.OuterHeight / 2); of.OnMouseDown(new MouseEvent(x, y, EnumMouseButton.Left, 0)); yield return .12; of.OnMouseUp(new MouseEvent(x, y, EnumMouseButton.Left, 0)); yield return .8;
        }

        void HotbarGets(string code)
        {
            var p = Robot.Server.World.PlayerByUid(capi.World.Player.PlayerUID); var slot = p.InventoryManager.GetHotbarInventory()[0]; p.InventoryManager.ActiveHotbarSlotNumber = 0; capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = 0;
            slot.Itemstack = code == null ? null : Robot.Server.World.GetBlock(new AssetLocation(code)) is { } block ? new ItemStack(block, 1) : new ItemStack(Robot.Server.World.GetItem(new AssetLocation(code)), 1); slot.MarkDirty();
        }

        /// <summary>Opens the list at the helm the way a player does: F, then the button.</summary>
        IEnumerable<double> OpenList() { foreach (var w in Tap("toolmodeselect")) yield return w; yield return .3; foreach (var w in Press(helm.Window, "destination")) yield return w; for (double t = 0; t < 4 && !helm.Destinations.IsOpened(); t += .1) yield return .1; }

        IEnumerable<double> Dest()
        {
            double w0 = 0; while (FindBlock("horizonshulls:engine", 24) == null && w0 < 240) { yield return .5; w0 += .5; } yield return 3; if (FindBlock("horizonshulls:engine", 24) == null) { Check("the ship lies in the harbour", false, $"no engine within 24 blocks of {Me.Pos.AsBlockPos}"); yield break; }
            var sba = Robot.Server.World.BlockAccessor; var yard = Robot.Server.ModLoader.GetModSystem<ShipYard>(); var me = Me.Pos.XYZ;

            // a berth placed and named by hand
            HotbarGets("horizonshulls:berth-north"); yield return .8; Look(me.AddCopy(1.6, -.2, 1.2)); yield return .4; foreach (var w in Click()) yield return w; yield return .8;
            var rec = yard.Berths.All.OrderBy(q => q.Pos.DistanceTo(Me.Pos.AsBlockPos)).FirstOrDefault(); Check("a berth placed by hand is the player's own", rec != null && rec.OwnerUid == capi.World.Player.PlayerUID && !rec.IsPublic, $"{yard.Berths.All.Count} berths, looking at {Me.BlockSelection?.Block?.Code}"); if (rec == null) yield break;
            HotbarGets(null); yield return .6; Look(rec.Pos.ToVec3d().Add(.5, .5, .5)); foreach (var w in Shot("d0-berth-placed", true)) yield return w;
            Key("sneak", true); yield return .3; foreach (var w in Click()) yield return w; Key("sneak", false); yield return .8; var named = capi.Gui.OpenedGuis.OfType<BeaconDialog>().FirstOrDefault(); Check("shift and right-click opens its window", named != null, $"open: {string.Join(",", capi.Gui.OpenedGuis.Select(q => q.GetType().Name))}"); if (named == null) yield break;
            named.SingleComposer.GetTextInput("name").SetValue("Home"); foreach (var w in Shot("d1-berth-window", true)) yield return w; foreach (var w in Press(named, "save")) yield return w; yield return .5; yard.Berths.TryGet(rec.Pos, out var now); Check("and names it", now?.Name == "Home" && !named.IsOpened(), $"'{now?.Name}'");

            // a landing in the air some way off, open to all
            var wheel = FindBlock("horizonshulls:engine", 24).AddCopy(6, 0, 0); var at = wheel.AddCopy(105, 15, -34); int rock = Robot.Server.World.GetBlock(new AssetLocation("game:planks-walnut-ud")).Id;
            for (int x = -4; x <= 4; x++) for (int z = -5; z <= 0; z++) for (int y = -1; y <= 6; y++) sba.SetBlock(y == -1 ? rock : 0, at.AddCopy(x, y, z)); sba.SetBlock(Robot.Server.World.GetBlock(new AssetLocation("horizonshulls:berth-south")).Id, at); yield return .6; (sba.GetBlockEntity(at) as BlockEntityBerth)?.Configure("Market", true, null);

            foreach (var w in TakeOff(12)) yield return w; if (flown == null) yield break; Log($"she sets out from {(helm.Status.Berthed ? "her berth" : "the air")}");
            foreach (var w in OpenList()) yield return w; var list = helm.Destinations.Shown.Entries; int i = list.FindIndex(d => d.Name == "Market");
            Check("the button at the helm shows the places", helm.Destinations.IsOpened() && i >= 0 && list.Any(d => d.Name == "Home") != helm.Status.Berthed, $"{string.Join(", ", list.Select(d => $"{d.Name} {d.Bearing} {d.Distance}"))}"); foreach (var w in Shot("d2-destinations", true)) yield return w; if (i < 0) yield break;
            foreach (var w in Press(helm.Destinations, "go" + i)) yield return w; yield return 1.5; Check("a click sends her there", helm.Status.Voyaging && helm.Status.VoyageTo == "Market" && !helm.Destinations.IsOpened() && Hud().Contains("Market"), $"'{Hud()}'"); yield return 6; foreach (var w in Shot("d3-on-her-way", true)) yield return w;
            foreach (var w in OpenList()) yield return w; foreach (var w in Shot("d4-under-way-list", true)) yield return w; helm.Destinations.TryClose(); yield return .3;

            // she goes there and lies at the landing, with nobody touching anything
            double t = 0, worst = 0; Vec3d last = null; string talk = ""; while (t < 420 && !(helm.Status.Berthed && !helm.Status.Voyaging)) { yield return .25; t += .25; var p = Real.Position; if (last != null) worst = Math.Max(worst, p.DistanceTo(last)); last = p.Clone(); if ((int)(t * 4) % 80 == 0) talk += $" {helm.Status.VoyageLeft:0}"; }
            Look(World(flown, wheelAt, 6, 2, -9)); yield return 2; Check("she lies at the landing", helm.Status.Berthed && !helm.Status.Voyaging && yard.Get(flown.Id).Trip.Clamped && at.Equals(yard.Get(flown.Id).Trip.BerthPos), $"after {t:0} s, blocks to go every 20 s:{talk}, never more than {worst:0.0} blocks in a quarter second"); foreach (var w in Shot("d5-at-the-landing", true)) yield return w;
            Look(World(flown, wheelAt, 3, -1.5, -7)); yield return .5; foreach (var w in Shot("d6-the-landing")) yield return w;

            // home again, and the rudder takes her back
            foreach (var w in OpenList()) yield return w; list = helm.Destinations.Shown.Entries; i = list.FindIndex(d => d.Name == "Home"); Check("the berth she lies at is not on the list", i >= 0 && list.All(d => d.Name != "Market"), $"{string.Join(", ", list.Select(d => d.Name))}"); if (i < 0) yield break;
            foreach (var w in Press(helm.Destinations, "go" + i)) yield return w; yield return 12; bool off = helm.Status.Voyaging && !helm.Status.Berthed; foreach (var w in Tap("walkleft")) yield return w; yield return 1; Check("a tap on the rudder makes her the helmsman's again", off && !helm.Status.Voyaging && !Hud().Contains("Home"), $"cast off {off}, '{Hud()}'");
            foreach (var w in Middle()) yield return w; foreach (var w in OpenList()) yield return w; i = helm.Destinations.Shown.Entries.FindIndex(d => d.Name == "Market"); foreach (var w in Press(helm.Destinations, "go" + i)) yield return w; yield return 5; foreach (var w in OpenList()) yield return w; foreach (var w in Press(helm.Destinations, "stop")) yield return w; yield return 1;
            Check("and so does the button to stop", !helm.Status.Voyaging && (helm.Status.On & Holds.Place) != 0, $"on {helm.Status.On}, steam {helm.Status.Throttle:0.00}"); yield return 20; foreach (var w in Shot("d7-stopped", true)) yield return w;
        }
    }
}
