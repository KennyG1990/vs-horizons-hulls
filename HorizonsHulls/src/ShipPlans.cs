using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// A ship as a list of blocks, for whoever builds one: config/shipplans in the assets of any mod. One map for each level from the keel up, rows from north to south, and in a row from west to east.
    /// A dot is nothing of the ship. A sign stands for a block. {wood} is filled in, and a side at the end of a code turns with the ship.
    /// </summary>
    public sealed class ShipPlan
    {
        public string Name = "", Bow = "east", Wood = "oak";
        /// <summary>The level that lies in the top layer of the water. Under a third of the keel there has to be water as well.</summary>
        public int Water;
        public Dictionary<string, string> Signs = new();
        public string[][] Levels = Array.Empty<string[]>();
        public string Code { get; private set; }

        public static IReadOnlyList<ShipPlan> All(ICoreAPI api) => api.Assets.GetMany<ShipPlan>(api.Logger, "config/shipplans/").Select(a => { a.Value.Code = a.Key.Domain + ":" + a.Key.GetName().Replace(".json", ""); return a.Value; }).OrderBy(p => p.Code, StringComparer.Ordinal).ToList();

        /// <summary>Every block, seen from the capstan, from the keel up. Each turn is a quarter clockwise, so that a bow in the east looks south after one.</summary>
        public IReadOnlyList<(Vec3i At, AssetLocation Block)> Blocks(IWorldAccessor world, int turns = 0, string wood = null)
        {
            var all = new List<(Vec3i At, string Code)>();
            for (int y = 0; y < Levels.Length; y++) for (int z = 0; z < Levels[y].Length; z++) for (int x = 0; x < Levels[y][z].Length; x++)
                if (Levels[y][z][x] != '.') all.Add((new Vec3i(x, y, z), Signs[Levels[y][z][x].ToString()].Replace("{wood}", wood ?? Wood)));
            var from = all.Single(b => b.Code == "horizonshulls:capstan").At; turns = GameMath.Mod(turns, 4);
            return all.Select(b =>
            {
                int x = b.At.X - from.X, z = b.At.Z - from.Z; for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                var code = new AssetLocation(b.Code); if (turns > 0) code = Shafts.Turned(code, turns) ?? world.GetBlock(code)?.GetRotatedBlockCode(turns * 90) ?? code;
                return (new Vec3i(x, b.At.Y - from.Y, z), code);
            }).ToList();
        }

        /// <summary>What it takes, whichever way it looks.</summary>
        public IReadOnlyDictionary<string, int> Parts(string wood = null) => Levels.SelectMany(l => l).SelectMany(r => r).Where(c => c != '.').GroupBy(c => Signs[c.ToString()].Replace("{wood}", wood ?? Wood)).ToDictionary(g => g.Key, g => g.Count());
    }
}
