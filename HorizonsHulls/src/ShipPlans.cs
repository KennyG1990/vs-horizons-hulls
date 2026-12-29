using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>A sewn balloon in a ship plan: which mouth block holds it, how much cloth is sewn on, and its shape.</summary>
    public sealed class ShipPlanBalloon
    {
        /// <summary>Position [x, y, z] in the plan grid of the horizonshulls:mouth block.</summary>
        public int[] At = Array.Empty<int>();
        public int Cloth;
        public string Colour = "plain";
        public bool Stretched;
    }

    /// <summary>A stay or rigging rope in a ship plan: from a hull block to a balloon cloth block (or another block), with nominal length and coil kind.</summary>
    public sealed class ShipPlanRope
    {
        /// <summary>Start block [x, y, z] in the plan grid on the hull.</summary>
        public int[] From = Array.Empty<int>();
        /// <summary>Target hint [x, y, z] in the plan grid (on the overhead balloon when Target == "balloon", or exact block when Target == "block").</summary>
        public int[] To = Array.Empty<int>();
        public string Target = "balloon";
        /// <summary>Nominal length in blocks; 0 means tie taut to the actual endpoint distance.</summary>
        public double Length;
        public string Kind = "ropewerks:coil-flax";
        public int Strands = 1;
    }

    /// <summary>Where and how a planned ship should be supported while built, and how much clear room it needs before casting off.</summary>
    public sealed class ShipPlanSite
    {
        /// <summary>True for airships built on flat dry ground; false for boats built afloat in water.</summary>
        public bool Ground;
        /// <summary>Plain guidance on supporting the hull without touching non-landscape blocks that casting off would absorb.</summary>
        public string Support = "";
        /// <summary>Clear air box [minX, maxX, minY, maxY, minZ, maxZ] relative to the capstan (as drawn) needed for the hull and inflated balloon.</summary>
        public int[] Clearance = Array.Empty<int>();
    }

    /// <summary>
    /// A ship as a list of blocks, for whoever builds one: config/shipplans in the assets of any mod. One map for each level from the keel up, rows from north to south, and in a row from west to east.
    /// A dot is nothing of the ship. A sign stands for a block. {wood} is filled in, and a side at the end of a code turns with the ship.
    /// Optional balloons, ropes, and site fields describe sewn airships built on dry land.
    /// </summary>
    public sealed class ShipPlan
    {
        public string Name = "", Bow = "east", Wood = "oak";
        /// <summary>The level that lies in the top layer of the water. Under a third of the keel there has to be water as well (ignored when Site.Ground is true).</summary>
        public int Water;
        public Dictionary<string, string> Signs = new();
        public string[][] Levels = Array.Empty<string[]>();
        public ShipPlanBalloon[] Balloons = Array.Empty<ShipPlanBalloon>();
        public ShipPlanRope[] Ropes = Array.Empty<ShipPlanRope>();
        public ShipPlanSite Site;
        public string Code { get; private set; }

        public static IReadOnlyList<ShipPlan> All(ICoreAPI api) => api.Assets.GetMany<ShipPlan>(api.Logger, "config/shipplans/").Select(a => { a.Value.Code = a.Key.Domain + ":" + a.Key.GetName().Replace(".json", ""); return a.Value; }).OrderBy(p => p.Code, StringComparer.Ordinal).ToList();

        Vec3i CapstanInPlan()
        {
            if (Levels != null && Signs != null)
                for (int y = 0; y < Levels.Length; y++)
                    if (Levels[y] != null)
                        for (int z = 0; z < Levels[y].Length; z++)
                            if (Levels[y][z] != null)
                                for (int x = 0; x < Levels[y][z].Length; x++)
                                    if (Levels[y][z][x] != '.' && Signs.TryGetValue(Levels[y][z][x].ToString(), out var code) && code == "horizonshulls:capstan")
                                        return new Vec3i(x, y, z);
            throw new InvalidOperationException($"ShipPlan '{Code}' has no horizonshulls:capstan block.");
        }

        static Vec3i RotateFrom(Vec3i p, Vec3i from, int turns)
        {
            int x = p.X - from.X, z = p.Z - from.Z;
            turns = GameMath.Mod(turns, 4);
            for (int i = 0; i < turns; i++) (x, z) = (-z, x);
            return new Vec3i(x, p.Y - from.Y, z);
        }

        /// <summary>Every block, seen from the capstan, from the keel up. Each turn is a quarter clockwise, so that a bow in the east looks south after one.</summary>
        public IReadOnlyList<(Vec3i At, AssetLocation Block)> Blocks(IWorldAccessor world, int turns = 0, string wood = null)
        {
            var all = new List<(Vec3i At, string Code)>();
            for (int y = 0; y < Levels.Length; y++) for (int z = 0; z < Levels[y].Length; z++) for (int x = 0; x < Levels[y][z].Length; x++)
                if (Levels[y][z][x] != '.') all.Add((new Vec3i(x, y, z), Signs[Levels[y][z][x].ToString()].Replace("{wood}", wood ?? Wood)));
            var from = all.Single(b => b.Code == "horizonshulls:capstan").At; turns = GameMath.Mod(turns, 4);
            return all.Select(b =>
            {
                var rel = RotateFrom(b.At, from, turns);
                var code = new AssetLocation(b.Code); if (turns > 0) code = Shafts.Turned(code, turns) ?? world.GetBlock(code)?.GetRotatedBlockCode(turns * 90) ?? code;
                return (rel, code);
            }).ToList();
        }

        /// <summary>Sewn balloons specified by this plan, positioned relative to the capstan after quarter turns clockwise.</summary>
        public IReadOnlyList<(Vec3i At, int Cloth, string Colour, bool Stretched)> BalloonsFor(int turns = 0)
        {
            if (Balloons == null || Balloons.Length == 0) return Array.Empty<(Vec3i, int, string, bool)>();
            var from = CapstanInPlan();
            return Balloons.Where(b => b?.At is { Length: 3 } && b.Cloth > 0).Select(b =>
                (RotateFrom(new Vec3i(b.At[0], b.At[1], b.At[2]), from, turns), b.Cloth, string.IsNullOrEmpty(b.Colour) ? "plain" : b.Colour, b.Stretched)).ToList();
        }

        /// <summary>Named ropes specified by this plan, positioned relative to the capstan after quarter turns clockwise.</summary>
        public IReadOnlyList<(Vec3i From, Vec3i To, string Target, double Length, string Kind, int Strands)> RopesFor(int turns = 0)
        {
            if (Ropes == null || Ropes.Length == 0) return Array.Empty<(Vec3i, Vec3i, string, double, string, int)>();
            var from = CapstanInPlan();
            return Ropes.Where(r => r?.From is { Length: 3 } && r.To is { Length: 3 }).Select(r =>
            (
                RotateFrom(new Vec3i(r.From[0], r.From[1], r.From[2]), from, turns),
                RotateFrom(new Vec3i(r.To[0], r.To[1], r.To[2]), from, turns),
                string.IsNullOrEmpty(r.Target) ? "balloon" : r.Target,
                double.IsFinite(r.Length) ? Math.Max(0, r.Length) : 0,
                string.IsNullOrEmpty(r.Kind) ? "ropewerks:coil-flax" : r.Kind,
                Math.Max(1, r.Strands)
            )).ToList();
        }

        /// <summary>Clear air box relative to the capstan after quarter turns clockwise, or null when the plan defines none.</summary>
        public (Vec3i Min, Vec3i Max)? ClearanceFor(int turns = 0)
        {
            if (Site?.Clearance is not { Length: 6 } c) return null;
            turns = GameMath.Mod(turns, 4);
            var corners = new[]
            {
                new Vec3i(c[0], c[2], c[4]), new Vec3i(c[1], c[2], c[4]),
                new Vec3i(c[0], c[2], c[5]), new Vec3i(c[1], c[2], c[5])
            };
            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            foreach (var p in corners)
            {
                int x = p.X, z = p.Z;
                for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
            }
            int minY = Math.Min(c[2], c[3]), maxY = Math.Max(c[2], c[3]);
            return (new Vec3i(minX, minY, minZ), new Vec3i(maxX, maxY, maxZ));
        }

        /// <summary>Placed blocks it takes, whichever way it looks.</summary>
        public IReadOnlyDictionary<string, int> Parts(string wood = null) => Levels.SelectMany(l => l).SelectMany(r => r).Where(c => c != '.').GroupBy(c => Signs[c.ToString()].Replace("{wood}", wood ?? Wood)).ToDictionary(g => g.Key, g => g.Count());

        /// <summary>All materials it takes: placed blocks plus sewn balloon cloth blocks and total rope length (in blocks, rounded up) per coil kind.</summary>
        public IReadOnlyDictionary<string, int> Materials(string wood = null)
        {
            var all = new Dictionary<string, int>(Parts(wood), StringComparer.Ordinal);
            if (Balloons != null)
            {
                foreach (var b in Balloons)
                {
                    if (b == null || b.Cloth <= 0) continue;
                    string key = "horizonshulls:balloon-" + (string.IsNullOrEmpty(b.Colour) ? "plain" : b.Colour);
                    all[key] = all.GetValueOrDefault(key) + b.Cloth;
                }
            }
            if (Ropes != null)
            {
                foreach (var r in Ropes)
                {
                    if (r?.From is not { Length: 3 } || r.To is not { Length: 3 }) continue;
                    string key = string.IsNullOrEmpty(r.Kind) ? "ropewerks:coil-flax" : r.Kind;
                    double dx = r.To[0] - r.From[0], dy = r.To[1] - r.From[1], dz = r.To[2] - r.From[2];
                    double rawLen = double.IsFinite(r.Length) && r.Length > 0 ? r.Length : Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    int len = Math.Max(1, (int)Math.Ceiling(rawLen));
                    all[key] = all.GetValueOrDefault(key) + len * Math.Max(1, r.Strands);
                }
            }
            return all;
        }
    }
}
