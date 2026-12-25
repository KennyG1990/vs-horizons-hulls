using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>Works aboard a ship under way with bare hands: builds, stows, makes a fire, heats a forge. Survival mode, the game's own blocks, the same clicks as ashore.</summary>
    public sealed partial class Hands
    {
        BlockPos Any(ISubGridBody b, string code) => b.GetBlockPositions().FirstOrDefault(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith(code));
        BlockEntity Be(ISubGridBody b, BlockPos cell) => capi.World.BlockAccessor.GetBlockEntity(mine.LivePos(b.Id, cell.X, cell.Y, cell.Z));
        /// <summary>The same block entity as the server has it. Only when the server runs in this same game.</summary>
        BlockEntity Theirs(ISubGridBody b, BlockPos cell) => Robot.Server?.World.BlockAccessor.GetBlockEntity(Robot.Atlas.LivePos(b.Id, cell.X, cell.Y, cell.Z));
        string At(ISubGridBody b, BlockPos cell) => (mine.GetBody(b.Id) ?? b).GetBlockCode(cell.X, cell.Y, cell.Z) ?? "";
        string TheirsAt(ISubGridBody b, BlockPos cell) => Robot.Atlas?.GetBody(b.Id)?.GetBlockCode(cell.X, cell.Y, cell.Z) ?? "";
        IInventory Bar => capi.World.Player.InventoryManager.GetHotbarInventory();
        void Hold(string item) { for (int i = 0; i < 10; i++) if (Bar[i].Itemstack?.Collectible.Code.Path.StartsWith(item) == true) { capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = i; return; }
            var bag = capi.World.Player.InventoryManager.GetOwnInventory("backpack")?.FirstOrDefault(s => s.Itemstack?.Collectible.Code.Path.StartsWith(item) == true); if (bag == null) { Log($"FAIL no {item} in hand"); return; }
            capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = 0; if (Bar.TryFlipItems(0, bag) is { } p) capi.Network.SendPacketClient(p);
        }
        int Has(string item) => capi.World.Player.InventoryManager.Inventories.Values.Where(i => i.ClassName is "hotbar" or "backpack").Sum(i => i.Where(x => x.Itemstack?.Collectible.Code.Path.StartsWith(item) == true).Sum(x => x.StackSize));
        static int In(IInventory inv, string item) => inv?.Where(x => x.Itemstack?.Collectible.Code.Path.StartsWith(item) == true).Sum(x => x.StackSize) ?? -1;
        void LeftMouse(bool press) => mouse.Invoke(game, new object[] { EnumMouseButton.Left, press });
        void ShiftClick(ItemSlot slot)
        {
            var op = new ItemStackMoveOperation(capi.World, EnumMouseButton.Left, EnumModifierKey.SHIFT, EnumMergePriority.AutoMerge, slot.StackSize) { ActingPlayer = capi.World.Player };
            foreach (var p in capi.World.Player.InventoryManager.TryTransferAway(slot, ref op, false) ?? Array.Empty<object>()) capi.Network.SendPacketClient(p);
        }
        static string[] Moving(BlockEntity be)
        {
            var a = be?.GetType().GetProperty("animUtil", AccessTools.all)?.GetValue(be) as BlockEntityAnimationUtil ?? be?.GetBehavior<BEBehaviorAnimatable>()?.animUtil;
            return a?.activeAnimationsByAnimCode.Keys.ToArray() ?? Array.Empty<string>();
        }
        string Windows() => string.Join(",", capi.Gui.OpenedGuis.Select(g => g.GetType().Name).Where(n => n.Contains("BlockEntity")));
        string Aim() { var s = capi.World.Player.CurrentBlockSelection; return s == null ? "nothing" : $"{s.Block?.Code ?? capi.World.BlockAccessor.GetBlock(s.Position).Code} {s.Face?.Code}"; }

        /// <summary>Looks at a ship with one of every working block aboard, from close by and while it turns.</summary>
        IEnumerable<double> Zoo()
        {
            foreach (var w in Until(() => Vessel != null && Vessel.BlockCount > 480, 60, "the ship is there")) yield return w; var b = Vessel; if (b == null) yield break; var hp = Part(b, "helm"); yield return 3;
            int bes = mine.GetBody(b.Id).GetBlockPositions().Count(p => Be(b, p) != null); Check("they all have arrived here", bes > 85, $"{bes} with their insides, {mine.GetBody(b.Id).BlockCount} blocks"); capi.SendChatMessage("/gamemode creative"); yield return .5;
            foreach (var (name, x, y, z) in new[] { ("z1-stern", -44.0, 7.0, 0.0), ("z2-side", -24.0, 6.0, -13.0), ("z3-above", -24.0, 16.0, 4.0), ("z4-near", -14.0, 4.0, 7.5), ("z5-near", -26.0, 4.0, 7.5) })
            {
                Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; for (double t = 0; t < 2.2; t += .1) { var at = World(b, hp, x, y, z); if (t < .05) capi.SendChatMessage(FormattableString.Invariant($"/tp ={at.X:0.0} {at.Y:0.0} ={at.Z:0.0}")); Look(World(b, hp, name.EndsWith("near") ? x : -24, 2, 0)); yield return .1; }
                Look(World(b, hp, name.EndsWith("near") ? x : -24, 2, 0)); foreach (var w in Shot(name)) yield return w;
            }
        }

        Vec3d stoodAt; double slid; int slips; long walkedAt;
        /// <summary>Nobody moves over the deck without walking.</summary>
        long Standing(ISubGridBody b) { stoodAt = null; slid = 0; slips = 0; return capi.Event.RegisterGameTickListener(_ =>
        {
            if (mine.GetBody(b.Id) == null) return; var l = Aboard(b); if (held.Contains("walkforward") || Me.Controls.TriesToMove) walkedAt = capi.World.ElapsedMilliseconds; if (stoodAt == null || capi.World.ElapsedMilliseconds - walkedAt < 800) { stoodAt = l; return; }
            double d = Math.Sqrt(Math.Pow(l.X - stoodAt.X, 2) + Math.Pow(l.Z - stoodAt.Z, 2)); if (d < .004) return; slid += d; var c = Me.Controls;
            if (slips++ < 25) Log($"slipped {l.X - stoodAt.X:0.000},{l.Y - stoodAt.Y:0.000},{l.Z - stoodAt.Z:0.000}: keys {string.Join("+", held)}, sneak {c.Sneak} forward {c.Forward} back {c.Backward} left {c.Left} right {c.Right}, right mouse {c.RightMouseDown}, motion {Me.Pos.Motion.X:0.000},{Me.Pos.Motion.Z:0.000}, ground {Me.OnGround}, windows '{Windows()}'"); stoodAt = l;
        }, 0); }

        /// <summary>A door aboard, in flight: shut it stops whoever walks, open it lets them through.</summary>
        IEnumerable<double> Door()
        {
            foreach (var w in Until(() => Vessel != null && On(Vessel, Me) && Bar[0].Itemstack != null, 60, "I stand on the ship")) yield return w; var b = Vessel; if (b == null || !On(b, Me)) yield break;
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var n && (n.Contains("Chat") || n.Contains("Map") || n.Contains("Tutorial") || n.Contains("Help") || n.Contains("Character"))) g.TryClose();
            Me.Controls.IsFlying = capi.World.Player.WorldData.FreeMove = false;
            var hp = Part(b, "helm"); Vec3d D(double x, double z, double y = 0) => World(b, hp, x - 3, y, z); var at = hp.AddCopy(-2, 0, -1); double X() => Aboard(b).X - hp.X + 2.5;
            foreach (var w in Until(() => mine.GetBody(b.Id).LinearVelocity.Length() > 2, 40, "the ship is under way")) yield return w;
            var s = Robot.Server; string kind = null; s.Event.EnqueueMainThreadTask(() =>
            {
                var door = s.World.Blocks.FirstOrDefault(q => q.Code?.Domain == "game" && q.Code.Path.StartsWith("door-solid") && q.HasBehavior<BlockBehaviorDoor>()) ?? s.World.Blocks.First(q => q.Code?.Domain == "game" && q.Code.Path.StartsWith("door-") && q.HasBehavior<BlockBehaviorDoor>());
                s.World.PlayerByUid(capi.World.Player.PlayerUID).InventoryManager.TryGiveItemstack(new ItemStack(door)); kind = door.Code.ToString();
            }, "door");
            yield return 2; foreach (var w in Walk(() => D(2.3, -1), false, .15)) yield return w; Hold("door"); yield return .5; Look(D(1, -1)); yield return .3; var aim = Aim(); foreach (var w in Click()) yield return w; yield return .8;
            bool? Open() => Be(b, at)?.GetBehavior<BEBehaviorDoor>()?.Opened; bool? OpenThere() => Theirs(b, at)?.GetBehavior<BEBehaviorDoor>()?.Opened;
            Check("a door can be placed in flight", Open() == false && OpenThere() == false, $"{kind}, aimed at {aim}, '{At(b, at)}'"); capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = 9;
            foreach (var w in Walk(() => D(-1, -1), false, .3)) yield return w; double shut = X(); Check("shut, it stops me", shut > .6, $"walked to {shut:0.00}, the door stands at 1");
            foreach (var w in Walk(() => D(2.3, -1), false, .15)) yield return w; Look(D(1, -1, .9)); yield return .3; aim = Aim(); foreach (var w in Click()) yield return w; yield return 1; Check("a click opens it", Open() == true && OpenThere() == true, $"aimed at {aim}, open here {Open()}, on the server {OpenThere()}"); foreach (var w in Shot("d1-door-open")) yield return w;
            foreach (var w in Walk(() => D(-1, -1), false, .3)) yield return w; double open = X(); Check("open, it lets me through", open < 0, $"walked to {open:0.00}"); foreach (var w in Walk(() => D(-.4, -1), false, .15)) yield return w;
            Look(D(1, -1, .9)); yield return .3; aim = Aim(); foreach (var w in Click()) yield return w; yield return 1; if (Open() == true) { foreach (var y in new[] { .4, 1.3 }) foreach (var z in new[] { -1.4, -.6 }) if (Open() == true) { Look(D(1.4, z, y)); yield return .3; aim = Aim(); foreach (var w in Click()) yield return w; yield return .6; } }
            Check("and shuts from the other side", Open() == false && OpenThere() == false, $"aimed at {aim}, open here {Open()}, on the server {OpenThere()}"); Look(D(1, -1, .9)); foreach (var w in Shot("d2-door-shut")) yield return w; Check("nobody fell off meanwhile", On(mine.GetBody(b.Id), Me), $"at {X():0.0}, {mine.GetBody(b.Id).LinearVelocity.Length():0.0} blocks/s");
        }

        IEnumerable<double> Work()
        {
            foreach (var w in Until(() => Vessel != null && On(Vessel, Me) && Bar[0].Itemstack != null, 60, "I stand on the ship")) yield return w; var b = Vessel; if (b == null || !On(b, Me)) yield break;
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var n && (n.Contains("Chat") || n.Contains("Map") || n.Contains("Tutorial") || n.Contains("Help") || n.Contains("Character"))) g.TryClose();
            Me.Controls.IsFlying = capi.World.Player.WorldData.FreeMove = false;          // the part before may have left us flying
            var hp = Part(b, "helm"); Vec3d D(double x, double z, double y = 0) => World(b, hp, x - 3, y, z); BlockPos C(int x, int z) => hp.AddCopy(x - 3, 0, z);          // places as in the plan of the ship: helm at 3
            foreach (var w in Until(() => mine.GetBody(b.Id).LinearVelocity.Length() > 2, 40, "the ship is under way")) yield return w;
            foreach (var w in Walk(() => D(1.3, 0), false, .15)) yield return w; ISubGridBody now() => mine.GetBody(b.Id); int n0 = now().BlockCount; double m0 = Robot.Atlas?.GetBody(b.Id)?.Mass ?? now().Mass; Where(b, hp, $"at work at {now().LinearVelocity.Length():0.0} blocks/s, turning {now().AngularVelocity.Y * 57.3:0} degrees/s");
            capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = 9; Measure(b); yield return 4; Read("standing", false);

            // a block, set and broken off
            long standing = Standing(b); Hold("rock"); int had = Has("rock"); Look(D(1, -1)); yield return .3; var aim = Aim(); foreach (var w in Click()) yield return w; yield return .8;
            Check("a block can be placed in flight", At(b, C(1, -1)) == "game:rock-granite" && Has("rock") == had - 1 && now().BlockCount == n0 + 1, $"aimed at {aim}, there is '{At(b, C(1, -1))}', {had} in hand then {Has("rock")}, {now().BlockCount - n0} block and {(Robot.Atlas?.GetBody(b.Id)?.Mass ?? now().Mass) - m0:0} kg more"); foreach (var w in Shot("w1-block")) yield return w;
            Hold("pickaxe"); Look(D(1, -1, .5)); yield return .3; aim = Aim(); LeftMouse(true); double t = 0; while (At(b, C(1, -1)) != "" && t < 14) { yield return .1; t += .1; if (Math.Abs(t - .8) < .05) Log($"SHOT w2-breaking"); Look(D(1, -1, .5)); } LeftMouse(false); yield return 1.5;
            Check("and broken off again", At(b, C(1, -1)) == "" && now().BlockCount == n0, $"aimed at {aim}, gone after {t:0.0} s, {now().BlockCount - n0} blocks more than at the start, stones in my bags {Has("stone")}, lying about {capi.World.GetEntitiesAround(Me.Pos.XYZ, 8, 8, e => e is EntityItem).Length}");

            Robot.Server?.World.PlayerByUid(capi.World.Player.PlayerUID)?.Entity.WatchedAttributes.MarkAllDirty(); yield return 1;          // the server sends a whole new copy of me
            Where(b, hp, "after the block");
            // a chest: lid, things in and out
            Hold("chest"); Look(D(2, -1)); yield return .3; foreach (var w in Click()) yield return w; yield return .8; var box = C(2, -1); Check("a chest can be placed", At(b, box).StartsWith("game:chest") && Be(b, box) is BlockEntityGenericTypedContainer, $"'{At(b, box)}', {Be(b, box)?.GetType().Name ?? "nothing in it"}");
            Hold("ingot"); Look(D(2, -1, .4)); yield return .3; aim = Aim(); foreach (var w in Click()) yield return w; yield return 1.2; var hold = (Be(b, box) as BlockEntityContainer)?.Inventory; var lid = Moving(Be(b, box));
            Check("it opens, window and lid", Windows() != "" && lid.Length > 0, $"aimed at {aim}, windows '{Windows()}', moving '{string.Join(",", lid)}'"); foreach (var w in Shot("w3-chest-open", true)) yield return w; foreach (var w in Shot("w3b-lid")) yield return w; Check("and stays open while the ship flies on", Windows() != "", $"windows '{Windows()}'");
            int ingots = Has("ingot"); ShiftClick(capi.World.Player.InventoryManager.ActiveHotbarSlot); yield return 1; int there = In((Theirs(b, box) as BlockEntityContainer)?.Inventory, "ingot"); Check("a stack goes in", Has("ingot") == 0 && In(hold, "ingot") == ingots && there is -1 or > 0, $"{ingots} in hand, then {Has("ingot")}; {In(hold, "ingot")} in the chest, the server says {there}");
            var full = hold?.FirstOrDefault(x => !x.Empty); if (full != null) ShiftClick(full); yield return 1; Check("and out again", Has("ingot") == ingots && In(hold, "ingot") == 0, $"{Has("ingot")} in hand, {In(hold, "ingot")} in the chest, the server says {In((Theirs(b, box) as BlockEntityContainer)?.Inventory, "ingot")}");
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("BlockEntity")) g.TryClose(); yield return 1.5; Check("closed, the lid is down", Windows() == "" && Moving(Be(b, box)).Length == 0, $"windows '{Windows()}', moving '{string.Join(",", Moving(Be(b, box)))}'");

            Where(b, hp, "after the chest");
            // a camp fire, from dry grass and wood
            var fire = C(1, 1); Hold("drygrass"); Look(D(1, 1)); Key("sneak", true); yield return .4; foreach (var w in Click()) yield return w; Key("sneak", false); yield return .6; string first = At(b, fire); Hold("firewood"); for (int i = 0; i < 4; i++) { Look(D(1, 1, .05)); yield return .2; foreach (var w in Click()) yield return w; }
            yield return .5; Check("a fire can be laid", At(b, fire) == "game:firepit-cold" || At(b, fire) == "game:firepit-extinct", $"'{first}' then '{At(b, fire)}'"); Key("sneak", true); yield return .3; for (int i = 0; i < 3; i++) foreach (var w in Click()) yield return w; Key("sneak", false); yield return .3;
            Hold("torch"); Look(D(1, 1, .1)); Key("sneak", true); yield return .3; foreach (var w in Click(4.5)) yield return w; Key("sneak", false); yield return 1; var pit = Be(b, fire) as BlockEntityFirepit; Check("and lit with a torch", At(b, fire) == "game:firepit-lit" && pit?.IsBurning == true, $"'{At(b, fire)}', burning {pit?.IsBurning}, wood {pit?.fuelSlot?.StackSize}");
            Look(D(1, 1, .2)); capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = 9; yield return .3; foreach (var w in Click()) yield return w; yield return .8; Check("its window opens", Windows().Contains("Firepit"), $"'{Windows()}'"); foreach (var w in Shot("w4-fire-window", true)) yield return w; if (pit != null) { ShiftClick(capi.World.Player.InventoryManager.ActiveHotbarSlot); } yield return .6; string raw = pit?.inputSlot?.Itemstack?.Collectible.Code.Path; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("BlockEntity")) g.TryClose();

            Where(b, hp, "after the fire");
            // a forge
            var forge = C(2, 1); Hold("forge"); Look(D(2, 1)); yield return .3; aim = Aim(); foreach (var w in Click()) yield return w; yield return .6; Check("a forge can be placed", At(b, forge) == "game:forge", $"aimed at {aim}, {capi.World.Player.CurrentBlockSelection?.HitPosition}, '{At(b, forge)}', near {string.Join(",", capi.World.GetEntitiesAround(Me.Pos.XYZ, 6, 6, e => e != Me).Select(e => { var l = Aboard(b); var q = now().WorldToLocal(e.Pos.XYZ); return FormattableString.Invariant($"{e.Code.Path} {q.X - hp.X + 2.5:0.0} {q.Y - hp.Y:0.0} {q.Z - hp.Z - .5:0.0} {e.IsInteractable}"); }))}"); Look(D(2, 1, .8)); Hold("charcoal"); Key("sneak", true); yield return .3; for (int i = 0; i < 4; i++) foreach (var w in Click()) yield return w; Hold("ingot"); yield return .3; foreach (var w in Click()) yield return w;
            Hold("torch"); yield return .3; foreach (var w in Click(3)) yield return w; Key("sneak", false); yield return 1; var f = Be(b, forge) as BlockEntityForge; Check("filled and lit", f?.IsBurning == true && f.WorkItemStack != null, $"burning {f?.IsBurning}, holds {f?.WorkItemStack?.Collectible.Code}");
            foreach (var w in Walk(() => D(1.6, -.1), false, .15)) yield return w; Look(D(1.3, 1.2)); foreach (var w in Shot("w5-fire-and-forge")) yield return w; Measure(b); yield return 5; Read("with the fires burning", false); yield return 12;
            double hot = f?.WorkItemStack?.Collectible.GetTemperature(capi.World, f.WorkItemStack) ?? 0; Check("the ingot in the forge gets hot", hot > 120, $"{hot:0} degrees"); Check("the meat cooks", pit != null && raw != null && (pit.InputStackTemp > 60 || pit.outputSlot?.Empty == false), $"{raw} at {pit?.InputStackTemp:0} degrees, fire {pit?.furnaceTemperature:0}");
            Look(D(2, 1, .7)); foreach (var w in Shot("w6-forge-hot")) yield return w; foreach (var w in Walk(() => D(4.2, 0), false, .2)) yield return w; Look(D(0, .3, .8)); foreach (var w in Shot("w7-workshop")) yield return w;
            capi.Event.UnregisterGameTickListener(standing); Check("nobody slid over the deck while working", slid < .1, $"{slid:0.00} blocks in {slips} slips");
            Check("nobody fell off meanwhile", On(now(), Me) && !Me.Swimming, $"at {Aboard(b)}"); Where(b, hp, $"done at {now().LinearVelocity.Length():0.0} blocks/s, {now().Position.Y - Sea:0} up");
        }
    }
}
