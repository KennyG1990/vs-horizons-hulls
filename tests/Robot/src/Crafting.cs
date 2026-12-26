using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Reads up in the handbook how each part is made, then makes a helm in the crafting grid, with clicks on the slots.</summary>
    public sealed partial class Hands
    {
        GuiDialogHandbook Book => capi.Gui.OpenedGuis.OfType<GuiDialogHandbook>().FirstOrDefault();
        static T Of<T>(object from, string field) => (T)AccessTools.Field(typeof(GuiDialogHandbook), field).GetValue(from);

        IEnumerable<double> Crafts()
        {
            capi.Settings.Bool["noHandbookPause"] = true; yield return 3;
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            capi.SendChatMessage("/robotcraft"); yield return 1.5;

            // ---- the pages: what is made, and the page a player finds it on
            void Open(string page) => capi.LinkProtocols["handbook"](new LinkTextComponent("handbook://" + page));
            Open("horizonshulls-building"); double t = 0; while ((Book == null || Of<bool>(Book, "loadingPagesAsync")) && t < 20) { yield return .5; t += .5; }
            if (Book == null) { Check("the handbook opens", false, $"after {t:0.0}s"); yield break; }
            foreach (var (page, name) in new[] { ("horizonshulls-building", "c1-page-building"), ("realropes-ropes", "c2-page-ropes") })
            {
                Open(page); yield return .6; var at = Of<Stack<BrowseHistoryElement>>(Book, "browseHistory").FirstOrDefault()?.Page; Check($"the page {page} opens", at?.PageCode == page, $"'{at?.PageCode}'"); foreach (var w in Shot(name, true)) yield return w;
            }
            int n = 3; string H = "block-horizonshulls:", R = "item-realropes:";
            foreach (var page in new[] { H + "helm-north", H + "capstan", H + "planking-oak", H + "timber-oak", H + "sail-furled-north", H + "rudder-north", H + "rigging", H + "balloon-red", H + "burner", H + "engine-north", H + "propeller-north", H + "instruments-north", H + "steersman-north", R + "coil-reed", R + "coil-flax", R + "coil-leather", R + "coil-iron", R + "coil-steel", R + "ladder-flax" })
            {
                Open(page); yield return .5; var at = Of<Stack<BrowseHistoryElement>>(Book, "browseHistory").FirstOrDefault()?.Page; var gui = Of<GuiComposer>(Book, "detailViewGui"); string code = page[(page.IndexOf('-') + 1)..];
                var grids = gui.GetRichtext("richtext").Components.OfType<SlideshowGridRecipeTextComponent>().Where(g => g.GridRecipesAndUnnamedIngredients.Any(r => r.Recipe.Output.ResolvedItemStack.Collectible.Code.ToString() == code)).ToList();
                var blank = grids.SelectMany(g => g.GridRecipesAndUnnamedIngredients).SelectMany(r => r.UnnamedIngredients?.Values.Where(v => v == null || v.Length == 0) ?? Array.Empty<ItemStack[]>()).Count();
                Check($"{page} shows its recipe", at?.PageCode == page && grids.Count > 0 && blank == 0, $"on page '{at?.PageCode}', {grids.Count} recipe pictures, {blank} slots without anything to show");
                // down to the recipe, as with the wheel
                if (grids.Count > 0) { var bar = gui.GetScrollbar("scrollbar"); float y = (float)Math.Max(0, grids[0].BoundsPerLine[0].Y / GuiElement.scaled(1) - 60); bar.CurrentYPosition = y; bar.TriggerChanged(); }
                if (n < 16) foreach (var w in Shot($"c{n++}-{code.Split(':')[1]}", true)) yield return w;
            }
            Book.TryClose(); yield return .5;

            // ---- the crafting grid
            var inv = capi.World.Player.InventoryManager; var bag = inv.GetHotbarInventory(); var table = inv.GetOwnInventory("craftinggrid"); if (!capi.Gui.OpenedGuis.Any(g => g.GetType().Name == "GuiDialogInventory")) foreach (var w in Tap("inventorydialog")) yield return w; yield return .6;
            GuiElementItemSlotGridBase Grid(IInventory of, int slot) => capi.Gui.OpenedGuis.SelectMany(g => g.Composers.Values).SelectMany(c => ((IDictionary<string, GuiElement>)AccessTools.Field(typeof(GuiComposer), "interactiveElements").GetValue(c)).Values).OfType<GuiElementItemSlotGridBase>().FirstOrDefault(g => Shows(g, of, slot));
            bool Shows(GuiElementItemSlotGridBase g, IInventory of, int slot) => AccessTools.Field(typeof(GuiElementItemSlotGridBase), "inventory").GetValue(g) == of && g.availableSlots.ContainsKey(slot);
            IEnumerable<double> On(IInventory of, int slot, bool one = false, int times = 1)
            {
                for (int i = 0; i < times; i++) { var g = Grid(of, slot); if (g == null) { Check($"slot {slot} of {of.ClassName} is on screen", false, $"{string.Join(" ", capi.Gui.OpenedGuis.Select(q => q.GetType().Name))}"); yield break; } g.SlotClick(capi, slot, one ? EnumMouseButton.Right : EnumMouseButton.Left, false, false, false); yield return .12; }
            }
            int Where(string code) => Enumerable.Range(0, 10).First(i => bag[i].Itemstack?.Collectible.Code.Path == code); int hammer = Where("hammer-copper"), d0 = bag[hammer].Itemstack.Collectible.GetRemainingDurability(bag[hammer].Itemstack);
            foreach (var (code, to, each) in new[] { ("hammer-copper", new[] { 0 }, 1), ("stick", new[] { 1, 3, 5 }, 2), ("chisel-copper", new[] { 2 }, 1), ("woodenaxle-ud", new[] { 4 }, 1), ("plank-oak", new[] { 6, 8 }, 4), ("metalnailsandstrips-copper", new[] { 7 }, 2) })
            {
                Check("nothing is made before everything lies there", table[9].Empty, $"{table[9].Itemstack?.Collectible.Code}"); foreach (var w in On(bag, Where(code))) yield return w; foreach (var s in to) foreach (var w in On(table, s, true, each)) yield return w;
            }
            yield return .5; Check("the grid offers a helm", table[9].Itemstack?.Collectible.Code.ToString() == "horizonshulls:helm-north", $"{table[9].Itemstack?.Collectible.Code}, laid {string.Join(" ", Enumerable.Range(0, 9).Select(i => $"{table[i].StackSize} {table[i].Itemstack?.Collectible.Code.Path}"))}"); foreach (var w in Shot("c16-grid", true)) yield return w;
            foreach (var w in On(table, 9)) yield return w; foreach (var w in On(bag, 8)) yield return w; yield return 1; int d1 = table[0].Itemstack?.Collectible.GetRemainingDurability(table[0].Itemstack) ?? 0;
            Check("the helm is made and in the hand, the hammer a little worn, the rest used up", bag[8].Itemstack?.Collectible.Code.ToString() == "horizonshulls:helm-north" && d0 - d1 == 5 && table[2].StackSize == 1 && new[] { 1, 3, 4, 5, 6, 7, 8 }.All(i => table[i].Empty), $"slot 9 holds {bag[8].Itemstack?.StackSize} {bag[8].Itemstack?.Collectible.Code}, hammer {d0} to {d1}, left {string.Join(" ", Enumerable.Range(0, 9).Where(i => !table[i].Empty).Select(i => table[i].Itemstack.Collectible.Code.Path))}");
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name == "GuiDialogInventory") g.TryClose(); yield return .5; inv.ActiveHotbarSlotNumber = 8; foreach (var w in Shot("c17-helm-in-hand", true)) yield return w;
        }
    }

    /// <summary>Puts what a helm takes into the hotbar of whoever asks, in survival mode.</summary>
    public sealed class CraftingGifts : ModSystem
    {
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;
        public override void StartServerSide(ICoreServerAPI api) => api.ChatCommands.Create("robotcraft").WithDescription("Hands out what a helm is made of").RequiresPrivilege(Privilege.controlserver).RequiresPlayer().HandleWith(a =>
        {
            var p = (IServerPlayer)a.Caller.Player; p.WorldData.CurrentGameMode = EnumGameMode.Survival; p.WorldData.FreeMove = p.WorldData.NoClip = false; p.BroadcastPlayerData(); var bar = p.InventoryManager.GetHotbarInventory(); int i = 0;
            foreach (var (code, n) in new[] { ("hammer-copper", 1), ("stick", 6), ("chisel-copper", 1), ("woodenaxle-ud", 1), ("plank-oak", 8), ("metalnailsandstrips-copper", 2) })
            {
                var at = new AssetLocation("game:" + code); bar[i].Itemstack = api.World.GetItem(at) is { } item ? new ItemStack(item, n) : new ItemStack(api.World.GetBlock(at), n); bar[i++].MarkDirty();
            }
            for (; i < 10; i++) { bar[i].Itemstack = null; bar[i].MarkDirty(); }
            return TextCommandResult.Success("ok");
        });
    }
}
