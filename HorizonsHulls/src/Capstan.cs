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
    /// What a ship that is laid up does not lose: the wear of her planks, the holes in them, and whose she is. Her capstan keeps it, since it is the one block she cannot be cast off without.
    /// A hole is gone when the block that has it is broken and another one put there.
    /// </summary>
    public sealed class CapstanEntity : BlockEntity, IRotatable
    {
        /// <summary>Capstans ashore whose ship has holes. Nearly always none.</summary>
        internal static readonly List<CapstanEntity> Holed = new();
        const double InIt = .52;          // a hole lies in its plank, a few hundredths above the lower edge at least
        double wear; List<(Vec3d At, double Area)> holes = new();          // seen from the capstan, in the world's directions

        internal bool Any => wear > 0 || holes.Count > 0;
        internal double Wear => wear;
        internal IReadOnlyList<(Vec3d At, double Area)> Holes => holes;
        internal ShipOwner Owner { get; private set; }

        internal void Keep(double wear, IEnumerable<(Vec3d At, double Area)> holes, ShipOwner owner) { this.wear = wear; this.holes = holes.ToList(); Owner = owner; Enlist(); MarkDirty(); }

        void Enlist() { Holed.Remove(this); if (Api?.Side == EnumAppSide.Server && holes.Count > 0) Holed.Add(this); }

        /// <summary>A block has been broken: a hole in it is mended with it.</summary>
        internal static void Broken(BlockPos at)
        {
            for (int i = Holed.Count - 1; i >= 0; i--)
            {
                var c = Holed[i]; if (c.Pos.dimension != at.dimension) continue;          // however far off: another capstan of the same hull may be the one that knows
                double x = at.X - c.Pos.X + .5, y = at.Y - c.Pos.Y + .5, z = at.Z - c.Pos.Z + .5;
                if (c.holes.RemoveAll(h => Math.Abs(h.At.X - x) <= InIt && Math.Abs(h.At.Z - z) <= InIt && Math.Abs(h.At.Y - y) <= InIt) > 0) { c.Enlist(); c.MarkDirty(); }
            }
        }

        /// <summary>Whoever turns the hull as blocks, turns the holes with it.</summary>
        public void OnTransformed(IWorldAccessor world, ITreeAttribute tree, int degrees, Dictionary<int, AssetLocation> oldBlocks, Dictionary<int, AssetLocation> oldItems, EnumAxis? flip)
        {
            var turned = Read(tree.GetString("holes")); if (turned.Count == 0) return;
            for (int k = 0; k < turned.Count; k++) turned[k] = (Turned(turned[k].At, GameMath.Mod(degrees / 90, 4)), turned[k].Area);
            tree.SetString("holes", Write(turned));
        }

        /// <summary>Seen from the middle of the capstan, the way the ship's blocks turn when she is laid up.</summary>
        internal static Vec3d Turned(Vec3d at, int turns) { double x = at.X - .5, z = at.Z - .5; for (int i = 0; i < turns; i++) (x, z) = (-z, x); return new Vec3d(x + .5, at.Y, z + .5); }

        static string Write(List<(Vec3d At, double Area)> holes) => string.Join(";", holes.Select(h => string.Create(CultureInfo.InvariantCulture, $"{h.At.X:0.###},{h.At.Y:0.###},{h.At.Z:0.###},{h.Area:0.#####}")));
        static List<(Vec3d At, double Area)> Read(string text)
        {
            var all = new List<(Vec3d, double)>();
            foreach (string s in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var n = s.Split(',').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : double.NaN).ToArray();
                if (n.Length == 4 && !n.Any(double.IsNaN)) all.Add((new Vec3d(n[0], n[1], n[2]), n[3]));
            }
            return all;
        }

        public override void Initialize(ICoreAPI api) { base.Initialize(api); Enlist(); }
        public override void OnBlockRemoved() { Holed.Remove(this); base.OnBlockRemoved(); }
        public override void OnBlockUnloaded() { Holed.Remove(this); base.OnBlockUnloaded(); }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (wear > 0) tree.SetDouble("wear", wear);
            if (holes.Count > 0) tree.SetString("holes", Write(holes));
            if (Owner != null) tree.SetString("owner", Owner.Write());
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
        {
            base.FromTreeAttributes(tree, world);
            wear = GameMath.Clamp(tree.GetDouble("wear"), 0, 1); holes = Read(tree.GetString("holes")); Owner = ShipOwner.Read(tree.GetString("owner"));
            Enlist();
        }
    }

    public sealed partial class Ship
    {
        /// <summary>Wear and holes from when she was laid up, as the capstan in this place aboard kept them.</summary>
        internal void TakeUp(Vec3d winch, double wear, IReadOnlyList<(Vec3d At, double Area)> holes)
        {
            HullWear = Math.Max(HullWear, wear); FlushWearTag(force: true);
            foreach (var (at, area) in holes)
            {
                var l = at.AddCopy(Math.Floor(winch.X), Math.Floor(winch.Y), Math.Floor(winch.Z));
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
                    all.Add((CapstanEntity.Turned(new Vec3d(at.X - capstanAt.X, at.Y - capstanAt.Y, at.Z - capstanAt.Z), turns), area));
                }
            }
            return all;
        }
        internal BlockPos CapstanCell => capstanAt;
    }
}
