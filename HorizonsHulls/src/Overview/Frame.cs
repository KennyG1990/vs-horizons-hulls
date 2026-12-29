using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    /// <summary>All of a hull, or of a balloon, that follows from its blocks alone. Kept until one of them changes.</summary>
    public sealed class Frame
    {
        static readonly ConditionalWeakTable<ISubGridBody, Frame> known = new();
        readonly long version, massVersion;

        /// <summary>Kinds of blocks, the heaviest first: the code of the most common one, how many there are, and what they weigh together.</summary>
        public readonly List<(string Code, int Count, double Kg)> Kinds = new();
        /// <summary>The box around everything, and around everything but cloth and rigging. The far corner is the first cell outside.</summary>
        public readonly Vec3i Low = new(int.MaxValue, int.MaxValue, int.MaxValue), High = new(int.MinValue, int.MinValue, int.MinValue), HullLow = new(int.MaxValue, int.MaxValue, int.MaxValue), HullHigh = new(int.MinValue, int.MinValue, int.MinValue);
        public readonly int Blocks, Burners;
        public readonly BlockPos Helm;
        /// <summary>For every column of blocks that ends in something a rope can be tied to: how high its underside is.</summary>
        public readonly Dictionary<(int X, int Z), double> Undersides = new();
        readonly HashSet<(int, int, int)> cloth = new();            // nobody stacks crates on a balloon

        public static Frame Of(ISubGridBody body)
        {
            long mv = Paper.MassVersion(body);
            lock (known) { if (known.TryGetValue(body, out var f) && f.version == body.BlocksVersion && f.massVersion == mv) return f; }
            var made = new Frame(body); lock (known) known.AddOrUpdate(body, made); return made;
        }

        Frame(ISubGridBody body)
        {
            version = body.BlocksVersion; massVersion = Paper.MassVersion(body); var codes = new Dictionary<string, (int Count, double Kg, bool Rigging, bool Burner, bool Helm, bool Moves)>(); var lowest = new Dictionary<(int, int), (int Y, bool Ties)>();
            foreach (var (x, y, z, code, kg, sewn) in Paper.Weights(body))
            {
                if (!codes.TryGetValue(code, out var k)) k = (0, 0, Is(code, "rigging"), Is(code, "burner"), Is(code, "helm"), Is(code, "propeller") || Is(code, "rudder") || Is(code, "sail")); codes[code] = k with { Count = k.Count + 1, Kg = k.Kg + kg };
                Blocks++; Grow(Low, High, x, y, z); if (sewn) cloth.Add((x, y, z)); if (!sewn && !k.Rigging) Grow(HullLow, HullHigh, x, y, z);
                if (k.Burner) Burners++; else if (k.Helm) Helm = new BlockPos(x, y, z, 0);
                if (!lowest.TryGetValue((x, z), out var l) || y < l.Y) lowest[(x, z)] = (y, !sewn && !k.Rigging && !k.Moves);
            }
            static string Kind(string code) { int from = code.IndexOf(':') + 1, end = code.IndexOf('-', from); return end < 0 ? code : code[..end]; }
            foreach (var g in codes.GroupBy(c => Kind(c.Key)).OrderByDescending(g => g.Sum(c => c.Value.Kg))) Kinds.Add((g.MaxBy(c => c.Value.Count).Key, g.Sum(c => c.Value.Count), g.Sum(c => c.Value.Kg)));
            foreach (var ((x, z), (y, ties)) in lowest)
            {
                if (!ties || Paper.Boxes(body, x, y, z).Where(b => b != null).ToArray() is not { Length: > 0 } boxes) continue;
                if (boxes.Any(b => b.X1 < .35 && b.X2 > .65 && b.Z1 < .35 && b.Z2 > .65)) Undersides[(x, z)] = y + boxes.Min(b => b.Y1);          // something in the middle to tie to
            }
            if (HullLow.X == int.MaxValue) { HullLow.Set(Low); HullHigh.Set(High); }
        }

        static bool Is(string code, string part) => code.StartsWith("horizonshulls:" + part, StringComparison.Ordinal);
        static void Grow(Vec3i lo, Vec3i hi, int x, int y, int z) { lo.Set(Math.Min(lo.X, x), Math.Min(lo.Y, y), Math.Min(lo.Z, z)); hi.Set(Math.Max(hi.X, x + 1), Math.Max(hi.Y, y + 1), Math.Max(hi.Z, z + 1)); }

        /// <summary>
        /// Free places aboard that can be reached on foot from the helm: something to stand on below, room for a block and a head above it. Whether a crate there is in somebody's way is for the crew to judge.
        /// </summary>
        public IReadOnlyList<BlockPos> Places(ISubGridBody body, int most = 4000) { lock (cloth) return places ??= Walk(body, most); }
        List<BlockPos> places;
        List<BlockPos> Walk(ISubGridBody body, int most)
        {
            var into = new List<BlockPos>(); if (Helm == null) return into;
            bool Free(int x, int y, int z) => Paper.Boxes(body, x, y, z).Length == 0 && body.GetBlockCode(x, y, z) == null; bool Floor(int x, int y, int z) => !cloth.Contains((x, y, z)) && Paper.Boxes(body, x, y, z).Any(b => b != null && b.Y2 > .9f && b.X2 - b.X1 > .9f && b.Z2 - b.Z1 > .9f);
            bool Open(int x, int y, int z) => Paper.Boxes(body, x, y, z).Length == 0;
            var seen = new HashSet<(int, int, int)>(); var todo = new Queue<(int X, int Y, int Z)>();
            void Try(int x, int y, int z) { if (Open(x, y, z) && Open(x, y + 1, z) && Floor(x, y - 1, z) && seen.Add((x, y, z))) todo.Enqueue((x, y, z)); }
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) Try(Helm.X + dx, Helm.Y + dy, Helm.Z + dz);
            while (todo.Count > 0 && into.Count < most)
            {
                var (x, y, z) = todo.Dequeue(); if (Free(x, y, z) && !(y == Helm.Y && Math.Abs(x - Helm.X) + Math.Abs(z - Helm.Z) == 1)) into.Add(new BlockPos(x, y, z, 0));           // room to stand at the wheel
                foreach (var f in BlockFacing.HORIZONTALS) for (int dy = -1; dy <= 1; dy++) Try(x + f.Normali.X, y + dy, z + f.Normali.Z);
                for (int dy = 1; dy < 12 && Open(x, y + dy, z); dy++) foreach (var f in BlockFacing.HORIZONTALS) if (Floor(x + f.Normali.X, y + dy - 1, z + f.Normali.Z)) Try(x + f.Normali.X, y + dy, z + f.Normali.Z);        // up a shaft with a ladder
            }
            return into;
        }
    }
}
