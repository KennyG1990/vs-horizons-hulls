using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace HullsCrafting
{
    /// <summary>
    /// Works out what can be had without creative mode, from the loaded game. It starts with the blocks the world generator places, what animals and monsters drop
    /// and what grows, and goes on with every recipe and process until nothing new turns up.
    /// </summary>
    public sealed class Survival
    {
        readonly ICoreServerAPI api; readonly Action<FormattableString> log;
        readonly Dictionary<CollectibleObject, (string How, CollectibleObject From, int Steps)> have = new(); readonly Queue<CollectibleObject> fresh = new();
        public Survival(ICoreServerAPI api, Action<FormattableString> log) { this.api = api; this.log = log; }
        public int Count => have.Count;
        public bool Has(CollectibleObject c) => have.ContainsKey(c);
        public bool Has(string code) { var l = new AssetLocation(code); return api.World.GetItem(l) is { } i && Has(i) || api.World.GetBlock(l) is { } b && Has(b); }
        public int Steps(CollectibleObject c) => have[c].Steps;
        public string Trail(CollectibleObject c)
        {
            var s = new List<string>(); for (int n = 0; c != null && n < 14; n++) { var (how, from, _) = have[c]; s.Add($"{c.Code.Path} [{how}]"); c = from; }
            return string.Join(" < ", s);
        }
        void Add(CollectibleObject c, string how, CollectibleObject from) { if (c?.Code == null || c.Id == 0 || have.ContainsKey(c)) return; have[c] = (how, from, from == null ? 0 : have[from].Steps + 1); fresh.Enqueue(c); }
        void Add(JsonItemStack s, string how, CollectibleObject from) { if (s == null) return; if (s.ResolvedItemstack == null) s.Resolve(api.World, "crafting check", false); Add(s.ResolvedItemstack?.Collectible, how, from); }
        bool Any(IRecipeIngredient i, out CollectibleObject with)
        {
            with = null; if (i == null) return true;
            foreach (var c in have.Keys) if (c.ItemClass == i.Type && i.SatisfiesAsIngredient(new ItemStack(c, Math.Max(1, i.Quantity)), false)) { if (with == null || Steps(c) < Steps(with)) with = c; if (i.ResolvedItemStack != null) break; }
            return with != null;
        }
        bool All(IEnumerable<IRecipeIngredient> list, out CollectibleObject last) { last = null; foreach (var i in list) { if (!Any(i, out var w)) return false; if (w != null && (last == null || Steps(w) > Steps(last))) last = w; } return true; }

        static IEnumerable<string> Strings(JToken t) => t is JValue { Type: JTokenType.String } v ? new[] { (string)v } : t is JContainer c ? c.Children().SelectMany(Strings) : Array.Empty<string>();

        /// <summary>Blocks the world generator names in its patches, trees, deposits, layers and rock strata. Ruins and story places are left out.</summary>
        void FromTheWorld()
        {
            var blocks = api.World.Blocks.Where(b => b?.Code != null && b.Id != 0 && !b.IsMissing).ToList(); var byPath = blocks.GroupBy(b => b.Code.Domain + ":" + b.Code.Path).ToDictionary(g => g.Key, g => g.First());
            foreach (var part in new[] { "worldgen/blockpatches/", "worldgen/treegen/", "worldgen/treengenproperties", "worldgen/deposits/", "worldgen/blocklayers", "worldgen/rockstrata", "worldgen/global" })
                foreach (var a in api.Assets.GetMany(part)) foreach (var raw in Strings(JToken.Parse(a.ToText())).Distinct())
                {
                    if (raw.Length < 4 || raw.StartsWith("locustnest") || raw.Contains(' ') || raw.Contains('/') || raw.StartsWith('*') || raw.StartsWith('@')) continue; var loc = AssetLocation.Create(Regex.Replace(raw, "\\{[^}]*\\}", "*").ToLowerInvariant(), "game"); string from = "world generation, " + part.Split('/')[1];
                    if (!loc.Path.Contains('*')) { if (byPath.TryGetValue(loc.Domain + ":" + loc.Path, out var b) && (!part.EndsWith("global") || b.IsLiquid())) Add(b, from, null); continue; }
                    if (loc.Path.TrimEnd('*').Length < 3) continue; foreach (var b in blocks) if (b.Code.Domain == loc.Domain && WildcardUtil.Match(loc.Path, b.Code.Path)) Add(b, from, null);
                }
        }
        void FromCreatures()
        {
            foreach (var e in api.World.EntityTypes)
            {
                if (Regex.IsMatch(e.Code.Path, "villager|trader|eidolon|erel|humanoid|player")) continue;
                foreach (var d in e.Drops ?? Array.Empty<BlockDropItemStack>()) Add(d.ResolvedItemstack?.Collectible, "drops from " + e.Code.Path, null);
                foreach (var b in e.Server?.BehaviorsAsJsonObj ?? Array.Empty<JsonObject>()) if (b["code"].AsString() == "harvestable")
                    foreach (var code in Codes(b["drops"], e.Code.Domain)) Add(code, "from a dead " + e.Code.Path, null);
            }
        }
        IEnumerable<CollectibleObject> Codes(JsonObject j, string domain)
        {
            if (j?.Exists != true) yield break;
            foreach (var o in (j.Token as JContainer)?.DescendantsAndSelf().OfType<JObject>() ?? Enumerable.Empty<JObject>()) if (o["type"] != null && o["code"] is JValue { Type: JTokenType.String } c)
            {
                var loc = AssetLocation.Create((string)c, domain); if ((string)o["type"] == "item") yield return api.World.GetItem(loc); else yield return api.World.GetBlock(loc);
            }
        }
        /// <summary>What can be got out of one thing alone.</summary>
        void Follow(CollectibleObject c)
        {
            if (c is Block b)
            {
                foreach (var d in b.Drops ?? Array.Empty<BlockDropItemStack>()) Add(d.ResolvedItemstack?.Collectible, "break", c);
                foreach (var h in b.BlockBehaviors) { if (h is BlockBehaviorHarvestable hv) foreach (var d in hv.harvestedStacks ?? Array.Empty<BlockDropItemStack>()) Add(d.ResolvedItemstack?.Collectible, "harvest", c); }
                if (b.Code.Path.StartsWith("crop-")) Grow(b.Variant["type"], c);
                if (b.LiquidCode != null) Add(api.World.GetItem(new AssetLocation(b.LiquidCode + "portion")), "scoop up", c);
                foreach (var drop in Codes(b.Attributes?["panningDrops"], b.Code.Domain)) Add(drop, "panning", c);
                foreach (var fruit in Codes(b.Attributes?["harvestedStacks"], b.Code.Domain)) Add(fruit, "pick", c);
            }
            else if (c.FirstCodePart() == "seeds") Grow(c.Code.Path[6..], c);
            Add(c.CombustibleProps?.SmeltedStack, "fire", c); Add(c.GrindingProps?.GroundStack, "quern", c); Add(c.CrushingProps?.CrushedStack, "pulverizer", c);
            foreach (var t in c.TransitionableProps ?? Array.Empty<TransitionableProperties>()) Add(t.TransitionedStack, t.Type.ToString().ToLowerInvariant(), c);
            Add(c.Attributes?["carburizableProps"]?["carburizedOutput"]?.AsObject<JsonItemStack>(null, c.Code.Domain), "cementation furnace", c);
            var j = c.Attributes?["juiceableProperties"]; if (j?.Exists == true) foreach (var d in Codes(j, c.Code.Domain)) Add(d, "fruit press", c);
        }
        void Grow(string crop, CollectibleObject from) { foreach (var b in api.World.Blocks) if (b?.Code?.Domain == "game" && b.Code.Path.StartsWith($"crop-{crop}-")) Add(b, "grow", from); }

        /// <summary>Runs until nothing new comes up. The mods' own recipes take part too, since a rope is made of rope and a part may need a part.</summary>
        public void Work()
        {
            // Peaceful sources first, so that a trail through a monster means there is no other.
            FromTheWorld(); int w = Count; Spread(); int k = Count; FromCreatures(); Spread(); log($"INFO {w} blocks come from world generation, {k} things can be made of them, {Count} with what animals and monsters leave");
        }
        void Spread()
        {
            var grid = api.World.GridRecipes.Where(r => r.Enabled && r.Output.ResolvedItemStack != null && r.RequiresTrait == null).ToList(); var smith = api.GetSmithingRecipes(); var clay = api.GetClayformingRecipes(); var knap = api.GetKnappingRecipes(); var barrel = api.GetBarrelRecipes(); var alloys = api.GetMetalAlloys(); var cook = api.GetCookingRecipes();
            for (int round = 0, last = -1; round < 40 && last != Count; round++)
            {
                last = Count; while (fresh.Count > 0) Follow(fresh.Dequeue());
                foreach (var r in grid) if (!Has(r.Output.ResolvedItemStack.Collectible) && All(r.ResolvedIngredients, out var f)) Add(r.Output.ResolvedItemStack.Collectible, "craft", f);
                foreach (var r in smith) if (!Has(r.Output.ResolvedItemStack.Collectible) && Any(r.Ingredient, out var f)) Add(r.Output.ResolvedItemStack.Collectible, "smith", f);
                foreach (var r in clay) if (!Has(r.Output.ResolvedItemStack.Collectible) && Any(r.Ingredient, out var f)) Add(r.Output.ResolvedItemStack.Collectible, "clay forming", f);
                foreach (var r in knap) if (!Has(r.Output.ResolvedItemStack.Collectible) && Any(r.Ingredient, out var f)) Add(r.Output.ResolvedItemStack.Collectible, "knap", f);
                foreach (var r in barrel) if (r.Output.ResolvedItemStack is { } o && !Has(o.Collectible) && All(r.Ingredients, out var f)) Add(o.Collectible, "barrel", f);
                foreach (var r in alloys) if (r.Output.ResolvedItemstack is { } o && !Has(o.Collectible) && r.Ingredients.All(i => i.ResolvedItemstack != null && Has(i.ResolvedItemstack.Collectible))) Add(o.Collectible, "alloy of " + string.Join(", ", r.Ingredients.Select(i => i.Code.Path.Replace("ingot-", ""))), r.Ingredients.Select(i => i.ResolvedItemstack.Collectible).OrderByDescending(Steps).First());
                foreach (var r in cook) if (r.CooksInto?.ResolvedItemStack is { } o && !Has(o.Collectible) && r.Ingredients.Where(i => i.MinQuantity > 0).All(i => i.ValidStacks.Any(v => have.Keys.Any(c => c.ItemClass == v.Type && WildcardUtil.Match(v.Code, c.Code))))) Add(o.Collectible, "cooking pot", null);
            }
        }
    }
}
