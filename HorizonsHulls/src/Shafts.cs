using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// Follows the power from every engine through the game's own wooden axles and angled gears to the propellers. Server and player work it out
    /// from the same blocks, so what is drawn turning is what drives the ship.
    /// </summary>
    public sealed class Shafts
    {
        public sealed class Shaft
        {
            public string Key;
            public readonly List<BlockPos> Engines = new();
            /// <summary>How many times each engine goes round while the first one does so once. A gear box between them makes it more or less than one.</summary>
            public readonly List<double> Paces = new();
            /// <summary>Hand is above nothing when the propeller turns clockwise seen from behind while the engine runs ahead, below nothing the other way round, and says how many times it turns for each turn of the engine.</summary>
            public readonly List<(BlockPos At, BlockFacing Side, double Hand)> Propellers = new();
            /// <summary>Hubs with blades that somebody shaped, the same way.</summary>
            public readonly List<(BlockPos At, BlockFacing Side, double Hand)> Rotors = new();
            /// <summary>It only turns rotors that lift. Then the steam for it does not depend on how fast the ship is to go, but on what is to be carried.</summary>
            public bool Lifts => Rotors.Count > 0 && Propellers.Count == 0 && Rotors.All(r => r.Side.IsVertical);
            public int Gears;
        }

        public readonly List<Shaft> All = new();
        /// <summary>For each side of each block on a shaft: which way it turns seen along the outward direction of that side, and how fast against the engine.</summary>
        readonly Dictionary<(int, int, int), (Shaft On, Dictionary<int, double> Spin)> turning = new();

        public Shaft At(int x, int y, int z, BlockFacing side, out double spin)
        {
            spin = 0;
            if (!turning.TryGetValue((x, y, z), out var t)) return null;
            if (t.Spin.TryGetValue(side.Index, out spin)) return t.On;
            if (t.Spin.TryGetValue(side.Opposite.Index, out spin)) { spin = -spin; return t.On; }
            return null;
        }

        /// <summary>The sides of a block a shaft goes in or out of.</summary>
        public static BlockFacing[] Ends(string code)
        {
            if (code == null) return Array.Empty<BlockFacing>();
            string last = code.Substring(code.LastIndexOf('-') + 1);
            if (code.StartsWith("game:woodenaxle-") || code.StartsWith("game:woodenaxlehub-"))
                return last == "ud" ? new[] { BlockFacing.UP, BlockFacing.DOWN } : last == "ns" ? new[] { BlockFacing.NORTH, BlockFacing.SOUTH } : new[] { BlockFacing.EAST, BlockFacing.WEST };
            if (code.StartsWith("game:angledgears-"))
            {
                var f = last.Select(BlockFacing.FromFirstLetter).ToArray();
                return f.Length == 2 && f[0] == f[1] ? new[] { f[0], f[0].Opposite } : f;
            }
            if (code.StartsWith("horizonshulls:propeller-") || code.StartsWith("horizonshulls:hub-") || code.StartsWith("horizonshulls:gearbox-")) { var s = BlockFacing.FromCode(last); return new[] { s, s.Opposite }; }
            if (code.StartsWith("horizonshulls:engine-")) return new[] { BlockFacing.FromCode(last).Opposite };
            if (code == "horizonshulls:crossgear") return BlockFacing.ALLFACES;
            // In a nacelle and its stub wing the shaft runs along the wing, across the way they look. The nacelle passes it on up, down and ahead, but not to its tail.
            if (code.StartsWith("horizonshulls:nacelle-") || code.StartsWith("horizonshulls:stubwing-")) { var ahead = BlockFacing.FromCode(last); var a = ahead.GetCW(); return code.StartsWith("horizonshulls:stubwing-") ? new[] { a, a.Opposite } : new[] { a, a.Opposite, BlockFacing.UP, BlockFacing.DOWN, ahead }; }
            return Array.Empty<BlockFacing>();
        }

        /// <summary>How fast the shaft on this side of a block goes round, against its fast one. Gear boxes and nacelles have a slow side.</summary>
        static double Pace(string code, BlockFacing f)
        {
            if (code.StartsWith("horizonshulls:gearbox-")) return f.Code == code.Substring(code.LastIndexOf('-') + 1) ? 1.0 / BlockGearbox.Ratio : 1;
            if (code.StartsWith("horizonshulls:nacelle-")) return f.IsVertical || f.Code == code.Substring(code.LastIndexOf('-') + 1) ? 1.0 / BlockGearbox.Ratio : 1;
            return 1;
        }

        static int Sense(BlockFacing f) => f.Normali.X + f.Normali.Y + f.Normali.Z;

        /// <summary>The same axle or gears after quarter turns clockwise, or null for any other block.</summary>
        public static AssetLocation Turned(AssetLocation code, int turns)
        {
            string s = code.ToString();
            bool axle = s.StartsWith("game:woodenaxle-");
            if (!axle && !s.StartsWith("game:angledgears-")) return null;
            int cut = s.LastIndexOf('-') + 1; string last = s.Substring(cut);
            if (axle) return new AssetLocation(last == "ud" || turns % 2 == 0 ? s : s.Substring(0, cut) + (last == "ns" ? "we" : "ns"));
            var t = new string(last.Select(c => "nesw".IndexOf(c) is >= 0 and var i ? "nesw"[(i + turns) % 4] : c).ToArray());
            string[] known = { "en", "nw", "ws", "es", "nu", "nd", "eu", "ed", "su", "sd", "wu", "wd" };
            if (t.Length == 2 && t[0] != t[1] && !known.Contains(t)) t = new string(new[] { t[1], t[0] });
            return new AssetLocation(s.Substring(0, cut) + t);
        }

        public static Shafts Find(IEnumerable<BlockPos> cells, System.Func<int, int, int, string> code)
        {
            var found = new Shafts();
            var engines = cells.Where(p => code(p.X, p.Y, p.Z)?.StartsWith("horizonshulls:engine-") == true).OrderBy(p => p.Y).ThenBy(p => p.Z).ThenBy(p => p.X).ToList();
            foreach (var e in engines)
            {
                if (found.turning.ContainsKey((e.X, e.Y, e.Z))) continue;
                var shaft = new Shaft { Key = "shaft" + found.All.Count };
                found.All.Add(shaft);
                var todo = new Queue<(BlockPos At, BlockFacing Into, double Spin)>();
                todo.Enqueue((e, null, 1));
                while (todo.TryDequeue(out var t))
                {
                    var (p, into, s) = t;
                    if (found.turning.ContainsKey((p.X, p.Y, p.Z))) continue;
                    string c = code(p.X, p.Y, p.Z);
                    var ends = Ends(c);
                    if (into != null && !ends.Contains(into)) continue;
                    var spin = new Dictionary<int, double>();
                    foreach (var f in ends)
                    {
                        // Two gears that mesh at a corner, and the two ends of a straight shaft, both turn opposite ways seen from outside.
                        // In a cross gear three shafts run through each other and turn alike, each about its own length: the two ends of one look opposite ways, so from outside they seem to turn opposite ways.
                        if (into != null && c == "horizonshulls:crossgear") spin[f.Index] = -s * Sense(into) * Sense(f);
                        else spin[f.Index] = into == null ? s : f == into ? -s : s * Pace(c, f) / Pace(c, into);
                        if (f != into) todo.Enqueue((p.AddCopy(f), f.Opposite, spin[f.Index]));
                    }
                    found.turning[(p.X, p.Y, p.Z)] = (shaft, spin);
                    if (c.StartsWith("horizonshulls:engine-")) { shaft.Engines.Add(p); shaft.Paces.Add(Math.Abs(s)); }
                    else if (c.StartsWith("game:angledgears-") || c == "horizonshulls:crossgear" || c.StartsWith("horizonshulls:gearbox-") || c.StartsWith("horizonshulls:nacelle-")) shaft.Gears++;
                    else if (c.StartsWith("horizonshulls:propeller-"))
                    {
                        var side = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1));
                        found.At(p.X, p.Y, p.Z, side, out double hand);
                        shaft.Propellers.Add((p, side, hand));
                    }
                    else if (c.StartsWith("horizonshulls:hub-")) { var side = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1)); found.At(p.X, p.Y, p.Z, side, out double hand); shaft.Rotors.Add((p, side, hand)); }
                }
            }
            return found;
        }
    }
}
