using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Vintagestory.GameContent;

namespace HullsCrafting
{
    /// <summary>
    /// Lays real stacks into the game's own crafting grid for every recipe of the two mods, traces each ingredient back to something found in survival,
    /// and breaks every part to see whether it gives itself back. Starts by itself and stops with DONE.
    /// </summary>
    public sealed class Crafting : ModSystem
    {
        static readonly string[] Ours = { "horizonshulls", "ropewerks" };
        const string Uid = "crafting-test";
        ICoreServerAPI api; IServerWorldAccessor World => api.World; static IServerPlayer player;
        InventoryCraftingGrid grid; List<GridRecipe> recipes; readonly Dictionary<string, List<CollectibleObject>> fits = new();
        int passed, failed;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;
        public override double ExecuteOrder() => 2;

        public override void StartServerSide(ICoreServerAPI a)
        {
            api = a;
            // The grid asks the world who is crafting. Nobody is online here, so it gets a stand-in.
            var find = AccessTools.Method(typeof(Vintagestory.Server.ServerMain), "PlayerByUid", new[] { typeof(string) });
            new Harmony("hullscrafting").Patch(find, prefix: new HarmonyMethod(typeof(Crafting), nameof(StandIn)));
            api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => api.Event.RegisterCallback(_ => Prepare(), 500));
        }

        static bool StandIn(string playerUid, ref IPlayer __result) { if (playerUid != Uid) return true; __result = player; return false; }
        void Log(FormattableString s) => api.Logger.Notification("{0}", "[crafting] " + FormattableString.Invariant(s));
        void Check(string name, bool ok, FormattableString what) { if (ok) passed++; else failed++; Log($"{(ok ? "PASS" : "FAIL")} {name}: {FormattableString.Invariant(what)}"); }

        void Prepare()
        {
            var sp = World.DefaultSpawnPosition.AsBlockPos;
            api.WorldManager.LoadChunkColumnPriority(sp.X / 32, sp.Z / 32, new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => api.Event.RegisterCallback(_ => Run(sp), 200) });
        }

        void Run(BlockPos spawn)
        {
            try
            {
                player = Stand.In(api, spawn, Uid);
                grid = new InventoryCraftingGrid("craftinggrid", Uid, api);
                recipes = World.GridRecipes.Where(r => Ours.Contains(r.Output.ResolvedItemStack?.Collectible.Code.Domain)).ToList();
                Log($"{World.GridRecipes.Count} grid recipes in the game, {recipes.Count} of them make our parts");
                Listed(); Recipes(); Sources(); Coils(); Breaking(spawn.AddCopy(0, 12, 0)); Handbook();
            }
            catch (Exception e) { failed++; api.Logger.Notification("{0}", "[crafting] FAIL exception " + e); }
            Log($"RESULT {passed} passed, {failed} failed"); Log($"DONE");
        }

        // ------------------------------------------------------------ what a player can hold

        static bool Shown(CollectibleObject c) => c.CreativeInventoryTabs?.Length > 0 || c.CreativeInventoryStacks?.Length > 0;
        static bool InHandbook(CollectibleObject c) => c.Attributes?["handbook"]?["exclude"].AsBool() != true && (Shown(c) || c.Attributes?["handbook"]?["include"].AsBool() == true);
        IEnumerable<CollectibleObject> Parts => World.Collectibles.Where(c => c.Code != null && Ours.Contains(c.Code.Domain) && c.Id != 0);
        /// <summary>A recipe that makes this out of something else. Joining and cutting a rope needs a rope first.</summary>
        IEnumerable<GridRecipe> Makes(CollectibleObject c) => recipes.Where(r => r.Output.ResolvedItemStack.Collectible == c && !r.ResolvedIngredients.Any(i => i?.ResolvedItemStack?.Collectible == c));

        void Listed()
        {
            foreach (var c in Parts.Where(c => Shown(c) || InHandbook(c)))
            {
                int n = Makes(c).Count(); string name = c.GetHeldItemName(new ItemStack(c));
                Check($"{c.Code} can be made", n > 0, $"'{name}', {n} recipes");
                if (name.Contains("block-") || name.Contains("item-")) Check($"{c.Code} has a name", false, $"'{name}'");
            }
            foreach (var g in Parts.Where(Shown).GroupBy(c => c.GetHeldItemName(new ItemStack(c))).Where(g => g.Count() > 1)) Check($"{g.Key} is the name of one thing", false, $"{g.Count()} things are called that");
            foreach (var c in World.Collectibles.Where(c => c.Code?.Domain == "atlasphysics" && c.Id != 0)) Log($"INFO {c.Code}: creative inventory {Shown(c)}, handbook {InHandbook(c)}, recipes {World.GridRecipes.Count(r => r.Output.ResolvedItemStack?.Collectible == c)}");
        }

        // ------------------------------------------------------------ in the grid

        List<CollectibleObject> Fits(CraftingRecipeIngredient i)
        {
            string key = $"{i.Type}|{i.Code}|{i.Quantity}|{i.IsTool}|{string.Join(",", i.AllowedVariants ?? Array.Empty<string>())}|{string.Join(",", i.SkipVariants ?? Array.Empty<string>())}|{(i.IsTool ? i.Id : "")}";
            if (!i.IsTool && fits.TryGetValue(key, out var known)) return known;
            var list = World.Collectibles.Where(c => c.Code != null && c.Id != 0 && c.ItemClass == i.Type && i.SatisfiesAsIngredient(new ItemStack(c, i.Quantity))).ToList();
            return i.IsTool ? list : fits[key] = list;
        }
        void Lay(GridRecipe r, System.Func<CraftingRecipeIngredient, CollectibleObject> pick, int without = -1, int fewer = -1)
        {
            for (int s = 0; s < 9; s++) grid[s].Itemstack = null;
            for (int i = 0; i < r.ResolvedIngredients.Length; i++)
                if (r.ResolvedIngredients[i] is { } ing && i != without) { int n = ing.Quantity - (i == fewer ? 1 : 0); if (n > 0) grid[i / r.Width * 3 + i % r.Width].Itemstack = new ItemStack(pick(ing), n); }
            grid.OnItemSlotModified(grid[0]);
        }
        ItemStack Made => grid[9].Itemstack;
        static string Say(ItemStack s) => s == null ? "nothing" : $"{s.StackSize} {s.Collectible.Code}{(s.Attributes.Count > 0 ? " " + s.Attributes.ToJsonToken() : "")}";
        static string Recipe(GridRecipe r) => $"{r.Name.Path.Split('/').Last()} > {r.Output.ResolvedItemStack.Collectible.Code}";
        /// <summary>How much rope is in it: its length times its strands.</summary>
        static double Rope(ItemStack s) => s?.Collectible is RopeWerks.ItemCoil ? RopeWerks.ItemCoil.LengthOf(s) * RopeWerks.ItemCoil.StrandsOf(s) * s.StackSize : 0;
        bool Right(GridRecipe r) => Made != null && Made.Collectible == r.Output.ResolvedItemStack.Collectible && Made.StackSize == r.Output.ResolvedItemStack.StackSize;

        void Recipes()
        {
            int stacks = 0, refused = 0, clash = 0, worn = 0; var slots = Enumerable.Range(0, 9).Select(i => grid[i]).ToArray();
            foreach (var r in recipes)
            {
                var used = r.ResolvedIngredients.Where(i => i != null).ToList(); var by = used.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => Fits(g.First()));
                if (by.FirstOrDefault(k => k.Value.Count == 0) is { Key: not null } none) { Check($"{Recipe(r)}: ingredient {none.Key} exists", false, $"{used.First(i => i.Id == none.Key).Code}"); continue; }
                CollectibleObject First(CraftingRecipeIngredient i) => by[i.Id][0];
                Lay(r, First); bool ok = Right(r) && grid.MatchingRecipe == r; string got = Say(Made); double rope = Rope(Made); bool big = used.Any(i => i.Quantity > First(i).MaxStackSize);
                Check($"{Recipe(r)} works in the grid", ok && !big, $"{got} from {string.Join(" + ", used.GroupBy(i => i.Id).Select(g => $"{g.Sum(i => i.Quantity)} {(g.First().IsTool ? $"tool({by[g.Key].Count} kinds, wear {g.First().ToolDurabilityCost})" : by[g.Key].Count == 1 ? by[g.Key][0].Code.Path : $"{g.First().Code.Path}({by[g.Key].Count} kinds)")}"))}{(ok ? "" : $", matched {(grid.MatchingRecipe == null ? "none" : Recipe(grid.MatchingRecipe))}")}{(big ? ", more than fits in one slot" : "")}");
                // every material it says it takes
                foreach (var (id, list) in by) foreach (var c in list)
                {
                    Lay(r, i => i.Id == id ? c : First(i)); stacks++;
                    if (!Right(r)) Check($"{Recipe(r)} takes {c.Code}", false, $"gives {Say(Made)}");
                    // nothing else may answer to the same grid
                    foreach (var other in World.GridRecipes) if (other != r && other.Enabled && (r.Shapeless || !other.Shapeless) && other.Output.ResolvedItemStack?.Collectible != r.Output.ResolvedItemStack.Collectible && other.Matches(player, World, slots, 3)) { clash++; Check($"{Recipe(r)} is the only one", false, $"with {c.Code} the grid is also {Recipe(other)}"); }
                }
                // one thing missing, or one too few
                for (int i = 0; i < r.ResolvedIngredients.Length; i++) if (r.ResolvedIngredients[i] != null) for (int k = 0; k < (r.ResolvedIngredients[i].Quantity > 1 ? 2 : 1); k++)
                {
                    Lay(r, First, k == 0 ? i : -1, k == 1 ? i : -1); refused++;
                    if (Right(r) && !(rope > 0 && Rope(Made) < rope - 1e-6)) Check($"{Recipe(r)} refuses a grid without {r.ResolvedIngredients[i].Code}", false, $"still gives {Say(Made)}");
                }
                // take it out: the tools stay and wear, the rest is gone
                Lay(r, First); var before = slots.Select(s => s.Itemstack?.Clone()).ToArray(); var hand = new DummyInventory(api, 1)[0]; var op = new ItemStackMoveOperation(World, EnumMouseButton.Left, 0, EnumMergePriority.AutoMerge, Made?.StackSize ?? 0) { ActingPlayer = player };
                grid.ActivateSlot(9, hand, ref op); if (hand.Itemstack == null) { var o2 = new ItemStackMoveOperation(World, EnumMouseButton.Left, 0, EnumMergePriority.AutoMerge, 99) { ActingPlayer = player }; grid[9].TryPutInto(hand, ref o2); }
                bool clean = hand.Itemstack?.Collectible == r.Output.ResolvedItemStack.Collectible; var left = new List<string>();
                for (int i = 0; i < r.ResolvedIngredients.Length; i++)
                {
                    var ing = r.ResolvedIngredients[i]; if (ing == null) continue; int s = i / r.Width * 3 + i % r.Width; var now = slots[s].Itemstack;
                    if (ing.IsTool) { worn++; int d0 = before[s].Collectible.GetRemainingDurability(before[s]), d1 = now == null ? 0 : now.Collectible.GetRemainingDurability(now); if (d0 - d1 != ing.ToolDurabilityCost) { clean = false; left.Add($"{before[s].Collectible.Code} went from {d0} to {d1}"); } }
                    else if (now != null) { clean = false; left.Add($"{Say(now)} left over"); }
                }
                if (!clean) Check($"{Recipe(r)} takes what it needs", false, $"in the hand {Say(hand.Itemstack)}; {string.Join(", ", left)}");
            }
            for (int s = 0; s < 9; s++) grid[s].Itemstack = null;
            Check("every material each recipe names is accepted", true, $"{stacks} grids laid; failures are listed above");
            Check("no grid of ours makes anything else in the game", clash == 0, $"{clash} clashes against {World.GridRecipes.Count} recipes");
            Check("grids with one thing missing were tried", refused > 0, $"{refused}; failures are listed above"); Check("tools were worn", worn > 0, $"{worn} tools");
        }

        // ------------------------------------------------------------ where the ingredients come from

        void Sources()
        {
            // Nobody has to find a trader for anything: the search is made without them.
            var s = new Survival(api, Log); s.Work(); var never = World.Collectibles.Where(c => c.Code?.Domain == "game" && c.FirstCodePart() is "creativerotor" or "commandblock" or "creativegrass" or "teleporterbase" or "mantle").ToList();
            Check("control: the search does not simply find everything", never.Count >= 4 && !never.Any(s.Has) && s.Has("game:stick") && s.Has("game:ingot-steel"), $"it finds {s.Count} of {World.Collectibles.Count(c => c.Code != null)} things, and none of {string.Join(", ", never.Select(c => c.FirstCodePart()).Distinct())}{string.Join("", never.Where(s.Has).Select(c => "; BUT " + s.Trail(c)))}");
            var told = new HashSet<string>();
            foreach (var r in recipes) foreach (var g in r.ResolvedIngredients.Where(i => i != null).GroupBy(i => i.Id))
            {
                var all = Fits(g.First()); var have = all.Where(c => s.Has(c)).OrderBy(c => s.Steps(c)).ToList();
                if (have.Count == 0) Check($"{Recipe(r)}: {g.First().Code} can be had in survival", false, $"no source found for {string.Join(", ", all.Take(5).Select(c => c.Code))}");
                else if (told.Add(have[0].Code.ToString())) Check($"{have[0].Code} can be had in survival", true, $"{s.Trail(have[0])}{(all.Count > 1 ? $"  ({have.Count} of {all.Count} kinds)" : "")}");
            }
            foreach (var c in Parts.Where(Shown)) Check($"{c.Code} can be had in survival", s.Has(c), $"{(s.Has(c) ? s.Trail(c) : "no way found")}");
        }

        // ------------------------------------------------------------ ropes keep count of their length

        void Coils()
        {
            var coils = Parts.OfType<RopeWerks.ItemCoil>().ToList();
            foreach (var c in coils)
            {
                double Try(string name, params double[] lengths)
                {
                    var r = recipes.FirstOrDefault(q => q.Name.Path == name && q.Output.ResolvedItemStack.Collectible == c); if (r == null) return -1; int n = 0;
                    Lay(r, i => Fits(i)[0]); foreach (var s in Enumerable.Range(0, 9).Select(i => grid[i])) if (s.Itemstack?.Collectible is RopeWerks.ItemCoil) s.Itemstack.Attributes.SetDouble("blocks", lengths[n++]);
                    grid.OnItemSlotModified(grid[0]); return Made == null ? 0 : RopeWerks.ItemCoil.LengthOf(Made) * Made.StackSize;
                }
                double join = Try("join", 12, 9.5), longJoin = Try("join", 40, 30), over = Try("join", 60, 50), cut = Try("halve", 21), bit = Try("halve", .8);
                Check($"{c.Code} can be joined and cut", join == 21.5 && longJoin == 70 && over == 0 && cut == 21 && bit == 0, $"12 + 9.5 gives {join}, 40 + 30 gives {longJoin}, 60 + 50 gives {over} ({RopeWerks.ItemCoil.Longest:0} is the most), 21 cut in half gives {cut} in all, 0.8 cut gives {bit}");
                // a short piece from little, and never more rope from the same stuff than a whole coil gives
                var whole = Makes(c).First(q => q.Name.Path is not "join" and not "halve" && !q.Name.Path.StartsWith("short") && !q.Name.Path.StartsWith("lay")); double Stuff(GridRecipe q) => q.ResolvedIngredients.Where(i => i != null && !i.IsTool).Sum(i => i.Quantity);
                if (!c.Ladder)
                {
                    Lay(whole, i => Fits(i)[0]); double rate = RopeWerks.ItemCoil.LengthOf(Made) / Stuff(whole); var said = new List<string>(); bool right = Math.Abs(RopeWerks.ItemCoil.LengthOf(Made) - 10) < 1e-6;
                    foreach (var q in Makes(c).Where(q => q.Name.Path.StartsWith("short"))) { Lay(q, i => Fits(i)[0]); double got = Made == null ? 0 : RopeWerks.ItemCoil.LengthOf(Made), stuff = Stuff(q); said.Add($"{stuff}: {got}"); right &= got > 0 && got <= stuff * rate + 1e-6 && got > stuff * rate - .11; }
                    Check($"{c.Code} can be made short from little", right && said.Count > 0, $"a coil gives {rate:0.00} blocks for each, short ones {string.Join(", ", said)}");
                    double two = Try("lay2", 12, 12), odd = Try("lay2", 12, 10), three = Try("lay3", 7, 7, 7); Lay(recipes.FirstOrDefault(q => q.Name.Path == "lay3" && q.Output.ResolvedItemStack.Collectible == c) ?? whole, i => Fits(i)[0]); int strands = RopeWerks.ItemCoil.StrandsOf(Made);
                    if (c.Spec.Chain) Check($"{c.Code} cannot be laid together", two == -1, $"{two}"); else Check($"{c.Code} can be laid from two or three of the same length", two == 12 && odd == 0 && three == 7 && strands == 3, $"12 and 12 give {two}, 12 and 10 give {odd}, three of 7 give {three} of {strands} strands");
                }
                var make = whole;
                Lay(make, i => Fits(i)[0]); double plain = RopeWerks.ItemCoil.LengthOf(Made); Check($"{c.Code} has a length when made", plain > 0 && plain <= RopeWerks.ItemCoil.Longest, $"{plain} blocks");
            }
        }

        // ------------------------------------------------------------ placed and broken again

        void Breaking(BlockPos at)
        {
            var ba = World.BlockAccessor; int tried = 0; var bad = new List<string>();
            foreach (var b in World.Blocks.Where(b => b?.Code != null && Ours.Contains(b.Code.Domain) && b.Id != 0))
            {
                ba.SetBlock(b.Id, at); ba.BreakBlock(at, player); var got = Drops(at); tried++;
                bool ok = got.Count == 1 && got[0].StackSize == 1 && Shown(got[0].Collectible) && got[0].Collectible.FirstCodePart() == b.FirstCodePart() && Makes(got[0].Collectible).Any();
                if (!ok) bad.Add($"{b.Code} gives {(got.Count == 0 ? "nothing" : string.Join(" + ", got.Select(Say)))}"); ba.SetBlock(0, at);
            }
            Check("every placed part gives itself back when broken", bad.Count == 0, $"{tried} blocks broken{(bad.Count > 0 ? "; " + string.Join("; ", bad) : "")}");
            // from the grid to the hand, onto the ground and back, looking four ways
            Check("the stand-in player may build here", World.Claims.TestAccess(player, at, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted, $"{World.Claims.TestAccess(player, at, EnumBlockAccessFlags.BuildOrBreak)}");
            bad.Clear(); tried = 0; ba.SetBlock(World.GetBlock(new AssetLocation("game:rock-granite")).Id, at.DownCopy());
            foreach (var r in recipes.Where(r => r.Output.Type == EnumItemClass.Block)) for (int q = 0; q < 4; q++)
            {
                Lay(r, i => Fits(i)[0]); if (Made == null) continue; var stack = Made.Clone(); ba.SetBlock(0, at); string why = ""; tried++;
                player.Entity.Pos.SetPos(at.X + .5 + new[] { 2, 0, -2, 0 }[q], at.Y, at.Z + .5 + new[] { 0, 2, 0, -2 }[q]);
                bool put = stack.Block.TryPlaceBlock(World, player, stack, new BlockSelection { Position = at.Copy(), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref why); var placed = ba.GetBlock(at);
                ba.BreakBlock(at, player); var got = Drops(at);
                if (!put || placed.FirstCodePart() != stack.Block.FirstCodePart() || got.Count != 1 || got[0].Collectible != stack.Collectible) bad.Add($"{stack.Collectible.Code} from side {q}: placed {placed.Code} {why}, broken {(got.Count == 0 ? "nothing" : string.Join(" + ", got.Select(Say)))}");
            }
            for (int s = 0; s < 9; s++) grid[s].Itemstack = null;
            Check("crafted, placed from four sides and broken, it is the same thing again", bad.Count == 0 && tried > 0, $"{tried} times{(bad.Count > 0 ? "; " + string.Join("; ", bad.Take(12)) : "")}");
        }
        List<ItemStack> Drops(BlockPos at)
        {
            var list = World.LoadedEntities.Values.OfType<EntityItem>().Where(e => e.Pos.DistanceTo(at.ToVec3d()) < 6).ToList(); var got = list.Select(e => e.Itemstack.Clone()).ToList();
            foreach (var e in list) World.DespawnEntity(e, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            return got;
        }

        // ------------------------------------------------------------ what the handbook says

        /// <summary>The pages the handbook makes for a thing: one for each stack in the creative inventory, or a plain one.</summary>
        static List<ItemStack> PagesOf(CollectibleObject c)
        {
            if (!InHandbook(c)) return new();
            if (!(c.CreativeInventoryStacks?.Length > 0) || c.Attributes?["handbook"]?["ignoreCreativeInvStacks"].AsBool() == true) return new() { new ItemStack(c) };
            return c.CreativeInventoryStacks.SelectMany(t => t.Stacks).Select(s => s.ResolvedItemstack).Where(s => s != null).ToList();
        }
        void Handbook()
        {
            var pages = new HashSet<string>(World.Collectibles.Where(c => c.Code != null && c.Id != 0).SelectMany(PagesOf).Select(GuiHandbookItemStackPage.PageCodeForStack));
            var texts = api.Assets.GetMany("config/handbook").ToDictionary(a => a.Location.ToString(), a => a.ToObject<JsonPage>()); foreach (var t in texts.Values) pages.Add(t.pageCode);
            foreach (var c in Parts.Where(InHandbook)) foreach (var s in PagesOf(c))
            {
                // the same question the game's handbook asks before it shows a recipe
                int shown = recipes.Count(r => r.ShowInCreatedBy && Makes(c).Contains(r) && r.Output.ResolvedItemStack.Satisfies(s));
                Check($"the handbook page {GuiHandbookItemStackPage.PageCodeForStack(s)} shows how to make it", shown > 0, $"{shown} recipes");
            }
            // a crafted thing pointed at with H has to find its page too
            foreach (var r in recipes) { string code = GuiHandbookItemStackPage.PageCodeForStack(new ItemStack(r.Output.ResolvedItemStack.Collectible)); if (!pages.Contains(code)) Check($"{Recipe(r)}: H on it opens a page", false, $"no page {code}"); }
            foreach (var (at, t) in texts.Where(t => Ours.Contains(new AssetLocation(t.Key).Domain)))
            {
                string text = Lang.Get(t.text); var links = Regex.Matches(text, "href=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList(); var dead = links.Where(l => l.StartsWith("handbook://") && !l.StartsWith("handbook://horizonshulls-course") && !pages.Contains(l[11..])).ToList();
                Check($"{at}: its text is there and its links lead somewhere", text != t.text && Lang.Get(t.title) != t.title && dead.Count == 0 && Regex.Matches(text, "<strong>").Count == Regex.Matches(text, "</strong>").Count && Regex.Matches(text, "<a ").Count == Regex.Matches(text, "</a>").Count, $"'{Lang.Get(t.title)}', {text.Length} letters, {links.Count} links{(dead.Count > 0 ? ", dead: " + string.Join(", ", dead) : "")}");
                foreach (var l in links.Where(l => l.StartsWith("handbooksearch://"))) Log($"INFO {at} searches for '{l[17..]}'");
            }
        }
        sealed class JsonPage { public string pageCode, title, text; }
    }
}
