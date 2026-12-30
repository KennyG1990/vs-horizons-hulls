using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// What a ship that is laid up does not lose: the wear of her planks and the holes in them. Her capstan keeps it, since it is the one block she cannot be cast off without.
    /// A hole is gone when the block that has it is broken and another one put there.
    /// </summary>
    public sealed class CapstanEntity : BlockEntity
    {
        /// <summary>Capstans ashore whose ship has holes. Nearly always none.</summary>
        internal static readonly List<CapstanEntity> Holed = new();
        double wear; List<(Vec3d At, double Area)> holes = new();          // seen from the capstan, in the world's directions

        internal bool Any => wear > 0 || holes.Count > 0;
        internal double Wear => wear;
        internal IReadOnlyList<(Vec3d At, double Area)> Holes => holes;

        internal void Keep(double wear, IEnumerable<(Vec3d At, double Area)> holes) { this.wear = wear; this.holes = holes.ToList(); Enlist(); MarkDirty(); }

        void Enlist() { Holed.Remove(this); if (Api?.Side == EnumAppSide.Server && holes.Count > 0) Holed.Add(this); }

        /// <summary>A block has been broken: a hole in it, or right at its side, is mended with it.</summary>
        internal static void Broken(BlockPos at)
        {
            for (int i = Holed.Count - 1; i >= 0; i--)
            {
                var c = Holed[i]; if (c.Pos.dimension != at.dimension || Math.Abs(c.Pos.X - at.X) > 64 || Math.Abs(c.Pos.Z - at.Z) > 64) continue;
                double x = at.X - c.Pos.X + .5, y = at.Y - c.Pos.Y + .5, z = at.Z - c.Pos.Z + .5;
                if (c.holes.RemoveAll(h => Math.Abs(h.At.X - x) <= .6 && Math.Abs(h.At.Z - z) <= .6 && Math.Abs(h.At.Y - y) <= 1.1) > 0) { c.Enlist(); c.MarkDirty(); }
            }
        }

        public override void Initialize(ICoreAPI api) { base.Initialize(api); Enlist(); }
        public override void OnBlockRemoved() { Holed.Remove(this); base.OnBlockRemoved(); }
        public override void OnBlockUnloaded() { Holed.Remove(this); base.OnBlockUnloaded(); }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (wear > 0) tree.SetDouble("wear", wear);
            if (holes.Count > 0) tree.SetString("holes", string.Join(";", holes.Select(h => string.Create(CultureInfo.InvariantCulture, $"{h.At.X:0.###},{h.At.Y:0.###},{h.At.Z:0.###},{h.Area:0.#####}"))));
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
        {
            base.FromTreeAttributes(tree, world);
            wear = GameMath.Clamp(tree.GetDouble("wear"), 0, 1); holes = new();
            foreach (string s in (tree.GetString("holes") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var n = s.Split(',').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : double.NaN).ToArray();
                if (n.Length == 4 && !n.Any(double.IsNaN)) holes.Add((new Vec3d(n[0], n[1], n[2]), n[3]));
            }
            Enlist();
        }
    }

    public sealed partial class Ship
    {
        /// <summary>Wear and holes from when she was laid up, as her capstan kept them.</summary>
        internal void TakeUp(double wear, IReadOnlyList<(Vec3d At, double Area)> holes)
        {
            HullWear = Math.Max(HullWear, wear); FlushWearTag(force: true);
            if (capstanAt == null) return;
            foreach (var (at, area) in holes)
            {
                var l = at.AddCopy(capstanAt.X, capstanAt.Y, capstanAt.Z);
                FindCompartmentForStrike(new BlockPos((int)Math.Floor(l.X), (int)Math.Floor(l.Y), (int)Math.Floor(l.Z), 0))?.AddLeak(l, area);
            }
        }

        /// <summary>Every open hole, seen from the capstan and turned by so many quarter turns.</summary>
        internal List<(Vec3d At, double Area)> HolesFrom(int turns)
        {
            var all = new List<(Vec3d, double)>(); if (capstanAt == null) return all;
            foreach (var c in Body.Cavities)
            {
                if (c.IsTank) continue;
                foreach (var (at, area) in c.Leaks)
                {
                    double x = at.X - capstanAt.X - .5, z = at.Z - capstanAt.Z - .5; for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                    all.Add((new Vec3d(x + .5, at.Y - capstanAt.Y, z + .5), area));
                }
            }
            return all;
        }
        internal BlockPos CapstanCell => capstanAt;
    }
}
