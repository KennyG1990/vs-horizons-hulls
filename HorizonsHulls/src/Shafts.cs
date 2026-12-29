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
            /// <summary>Swashplate lifting rotor hubs on this shaft.</summary>
            public readonly HashSet<BlockPos> SwashHubs = new();
            /// <summary>Variable-pitch anti-torque tail rotor hubs on this shaft.</summary>
            public readonly HashSet<BlockPos> TailHubs = new();
            /// <summary>Ballast pumps coupled to this shaft.</summary>
            public readonly List<(BlockPos At, BlockFacing Side, double Hand)> Pumps = new();
            /// <summary>True when at least one freewheel overrunning clutch sits on this shaft (enables autorotation).</summary>
            public bool HasClutch;
            /// <summary>Per-engine flag indicating whether an overrunning clutch isolates that engine from dragging the shaft.</summary>
            public readonly List<bool> EngineClutched = new();
            /// <summary>True when at least one swashplate rotor hub sits on this shaft.</summary>
            public bool HasSwash => SwashHubs.Count > 0;
            /// <summary>It only turns rotors that lift (plus optional lateral anti-torque tail rotors on the same helicopter shaft). Then the steam for it does not depend on how fast the ship is to go, but on what is to be carried.</summary>
            /// A swash hub has its own governor, so there a propeller or a plain hub may sit on the same shaft.
            public bool Lifts => HasSwash || Rotors.Count > 0 && Propellers.Count == 0
                && Rotors.Any(r => r.Side.IsVertical)
                && Rotors.All(r => r.Side.IsVertical || TailHubs.Contains(r.At));
            /// <summary>It only drives ballast pumps (no propellers or rotors), so the submarine ballast governor runs it automatically.</summary>
            public bool PumpsOnly => Pumps.Count > 0 && Propellers.Count == 0 && Rotors.Count == 0;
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
            if (code.StartsWith("game:woodenaxle-") || code.StartsWith("game:woodenaxlehub-") || code.StartsWith("horizonshulls:driveshaft-") || code.StartsWith("horizonshulls:clutch-"))
                return last == "ud" ? new[] { BlockFacing.UP, BlockFacing.DOWN } : last == "ns" ? new[] { BlockFacing.NORTH, BlockFacing.SOUTH } : new[] { BlockFacing.EAST, BlockFacing.WEST };
            if (code.StartsWith("game:angledgears-"))
            {
                var f = last.Select(BlockFacing.FromFirstLetter).ToArray();
                return f.Length == 2 && f[0] == f[1] ? new[] { f[0], f[0].Opposite } : f;
            }
            if (code.StartsWith("horizonshulls:propeller-") || code.StartsWith("horizonshulls:hub-") || code.StartsWith("horizonshulls:swashhub-") || code.StartsWith("horizonshulls:tailhub-") || code.StartsWith("horizonshulls:gearbox-") || code.StartsWith("horizonshulls:ballastpump-") || BlockPulley.IsPulley(code)) { var s = BlockFacing.FromCode(last); return new[] { s, s.Opposite }; }
            if (code.StartsWith("horizonshulls:revgear-")) return BlockFacing.ALLFACES;
            if (code.StartsWith("horizonshulls:tailbox-")) { var s = BlockFacing.FromCode(last); return new[] { s, s.Opposite, s.GetCW(), s.GetCCW() }; }
            if (code.StartsWith("horizonshulls:engine-")) return new[] { BlockFacing.FromCode(last).Opposite };
            if (code == "horizonshulls:crossgear") return BlockFacing.ALLFACES;
            // In a nacelle and its stub wing the shaft runs along the wing, across the way they look. The nacelle passes it on up, down and ahead, but not to its tail.
            if (code.StartsWith("horizonshulls:nacelle-") || code.StartsWith("horizonshulls:stubwing-")) { var ahead = BlockFacing.FromCode(last); var a = ahead.GetCW(); return code.StartsWith("horizonshulls:stubwing-") ? new[] { a, a.Opposite } : new[] { a, a.Opposite, BlockFacing.UP, BlockFacing.DOWN, ahead }; }
            return Array.Empty<BlockFacing>();
        }

        /// <summary>How fast the shaft on this side of a block goes round, against its fast one. Gear boxes and nacelles have a slow side; swashplate &amp; tail hubs include internal rotor transmission reduction; tailboxes step up laterally.</summary>
        static double Pace(string code, BlockFacing f)
        {
            if (code.StartsWith("horizonshulls:gearbox-")) return f.Code == code.Substring(code.LastIndexOf('-') + 1) ? 1.0 / BlockGearbox.Ratio : 1;
            if (code.StartsWith("horizonshulls:nacelle-")) return f.IsVertical || f.Code == code.Substring(code.LastIndexOf('-') + 1) ? 1.0 / BlockGearbox.Ratio : 1;
            if (code.StartsWith("horizonshulls:swashhub-")) return f.Code == code.Substring(code.LastIndexOf('-') + 1) ? 1.0 / 9.0 : 1;
            if (code.StartsWith("horizonshulls:tailhub-")) return f.Code == code.Substring(code.LastIndexOf('-') + 1) ? 1.0 / 4.0 : 1;
            if (code.StartsWith("horizonshulls:tailbox-")) { var s = BlockFacing.FromCode(code.Substring(code.LastIndexOf('-') + 1)); return f.Axis != s.Axis ? BlockTailBox.StepUp : 1; }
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

        public static Shafts Find(IEnumerable<BlockPos> cells, System.Func<int, int, int, string> code, System.Func<int, int, int, IEnumerable<BlockPos>> belts = null, System.Func<int, int, int, byte[]> beData = null)
        {
            var found = new Shafts();
            var engines = cells.Where(p => code(p.X, p.Y, p.Z)?.StartsWith("horizonshulls:engine-") == true).OrderBy(p => p.Y).ThenBy(p => p.Z).ThenBy(p => p.X).ToList();
            foreach (var e in engines)
            {
                if (found.turning.ContainsKey((e.X, e.Y, e.Z))) continue;
                var shaft = new Shaft { Key = "shaft" + found.All.Count };
                found.All.Add(shaft);
                var todo = new Queue<(BlockPos At, BlockFacing Into, double Spin, bool ByBelt)>();
                todo.Enqueue((e, null, 1, false));
                while (todo.TryDequeue(out var t))
                {
                    var (p, into, s, byBelt) = t;
                    if (found.turning.ContainsKey((p.X, p.Y, p.Z))) continue;
                    string c = code(p.X, p.Y, p.Z);
                    if (string.IsNullOrEmpty(c)) continue;
                    bool isRevGear = c.StartsWith("horizonshulls:revgear-");
                    RevGearMode revMode = RevGearMode.Reverse;
                    double revRatio = 1.0;
                    BlockFacing revSide = null;
                    BlockFacing[] ends;
                    if (isRevGear)
                    {
                        revSide = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1));
                        BlockEntityRevGear.ReadConfig(beData?.Invoke(p.X, p.Y, p.Z), out revMode, out int rIdx);
                        revRatio = BlockRevGear.RatioOf(rIdx);
                        ends = BlockRevGear.ActivePorts(revSide, revMode);
                    }
                    else ends = Ends(c);
                    if (into != null && !ends.Contains(into)) continue;
                    var spin = new Dictionary<int, double>();
                    foreach (var f in ends)
                    {
                        // Two gears that mesh at a corner, and the two ends of a straight shaft, both turn opposite ways seen from outside.
                        // In a cross gear three shafts run through each other and turn alike, each about its own length: the two ends of one look opposite ways, so from outside they seem to turn opposite ways.
                        // A belt drives the pulley rim directly, so both shaft ports are outputs turning in the same physical direction as the driver pulley.
                        if (byBelt) spin[f.Index] = f == into ? s : -s;
                        else if (isRevGear && into != null)
                        {
                            if (f == into) spin[f.Index] = -s;
                            else
                            {
                                double sign = BlockRevGear.IsReversed(revMode) ? -1.0 : 1.0;
                                double ratio = into == revSide.Opposite ? revRatio : 1.0 / revRatio;
                                spin[f.Index] = s * sign * ratio;
                            }
                        }
                        else if (into != null && c == "horizonshulls:crossgear") spin[f.Index] = -s * Sense(into) * Sense(f);
                        else spin[f.Index] = into == null ? s : f == into ? -s : s * Pace(c, f) / Pace(c, into);
                        if (byBelt || f != into) todo.Enqueue((p.AddCopy(f), f.Opposite, spin[f.Index], false));
                    }
                    found.turning[(p.X, p.Y, p.Z)] = (shaft, spin);
                    if (belts != null && BlockPulley.IsPulley(c) && BlockPulley.SideOf(c) is { } pSide)
                    {
                        var posFace = pSide.Axis == EnumAxis.X ? BlockFacing.EAST : pSide.Axis == EnumAxis.Y ? BlockFacing.UP : BlockFacing.SOUTH;
                        double sAlong = spin[posFace.Index];
                        double rA = BlockPulley.RadiusOf(c);
                        foreach (var q in belts(p.X, p.Y, p.Z) ?? Array.Empty<BlockPos>())
                        {
                            if (q == null || found.turning.ContainsKey((q.X, q.Y, q.Z))) continue;
                            string qc = code(q.X, q.Y, q.Z);
                            if (!BlockPulley.IsPulley(qc) || BlockPulley.SideOf(qc)?.Axis != pSide.Axis) continue;
                            int dx = q.X - p.X, dy = q.Y - p.Y, dz = q.Z - p.Z;
                            if (dx * posFace.Normali.X + dy * posFace.Normali.Y + dz * posFace.Normali.Z != 0) continue;
                            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                            if (dist < .99 || dist > BlockPulley.MaxSpan + .01) continue;
                            double ratio = rA / BlockPulley.RadiusOf(qc);
                            shaft.Gears++;
                            todo.Enqueue((q, posFace, sAlong * ratio, true));
                        }
                    }
                    if (c.StartsWith("horizonshulls:engine-"))
                    {
                        shaft.Engines.Add(p);
                        shaft.Paces.Add(Math.Abs(s));
                        var outFace = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1)).Opposite;
                        string n1 = code(p.X + outFace.Normali.X, p.Y + outFace.Normali.Y, p.Z + outFace.Normali.Z);
                        string n2 = code(p.X + outFace.Normali.X * 2, p.Y + outFace.Normali.Y * 2, p.Z + outFace.Normali.Z * 2);
                        bool AlignedClutch(string cc) => cc?.StartsWith("horizonshulls:clutch-") == true && Array.IndexOf(Ends(cc), outFace.Opposite) >= 0;
                        bool AlignedShaft(string cc) => cc != null && (cc.StartsWith("game:woodenaxle-") || cc.StartsWith("horizonshulls:driveshaft-")) && Array.IndexOf(Ends(cc), outFace.Opposite) >= 0;
                        bool clutched = AlignedClutch(n1) || (AlignedShaft(n1) && AlignedClutch(n2));
                        shaft.EngineClutched.Add(clutched);
                    }
                    else if (c.StartsWith("horizonshulls:clutch-")) shaft.HasClutch = true;
                    else if (c.StartsWith("game:angledgears-") || c == "horizonshulls:crossgear" || c.StartsWith("horizonshulls:gearbox-") || c.StartsWith("horizonshulls:revgear-") || c.StartsWith("horizonshulls:tailbox-") || c.StartsWith("horizonshulls:nacelle-")) shaft.Gears++;
                    else if (c.StartsWith("horizonshulls:propeller-"))
                    {
                        var side = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1));
                        found.At(p.X, p.Y, p.Z, side, out double hand);
                        shaft.Propellers.Add((p, side, hand));
                    }
                    else if (c.StartsWith("horizonshulls:hub-") || c.StartsWith("horizonshulls:swashhub-") || c.StartsWith("horizonshulls:tailhub-"))
                    {
                        var side = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1));
                        found.At(p.X, p.Y, p.Z, side, out double hand);
                        shaft.Rotors.Add((p, side, hand));
                        if (c.StartsWith("horizonshulls:swashhub-")) shaft.SwashHubs.Add(p);
                        else if (c.StartsWith("horizonshulls:tailhub-")) shaft.TailHubs.Add(p);
                    }
                    else if (c.StartsWith("horizonshulls:ballastpump-")) { var side = BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1)); found.At(p.X, p.Y, p.Z, side, out double hand); shaft.Pumps.Add((p, side, hand)); }
                }
            }
            return found;
        }
    }
}
