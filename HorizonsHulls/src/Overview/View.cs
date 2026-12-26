using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    /// <summary>
    /// How the ship is looked at: from which side, how large, and what is in the middle. All of it is plain sums, no drawing. Without perspective, so side, front and top are true to scale.
    /// Places on the picture count in pixels from its upper left corner.
    /// </summary>
    public sealed class View
    {
        /// <summary>0: her starboard side, bow to the right. 90: from ahead. Then how far from above.</summary>
        public double Turned { get; private set; } = 35;
        public double Above { get; private set; } = 22;
        /// <summary>Pixels for one block.</summary>
        public double Scale { get; private set; } = 10;
        public Vec3d Middle { get; private set; } = new();
        public double Wide { get; private set; } = 1; public double High { get; private set; } = 1;
        /// <summary>Goes up with every change, so that nobody paints the same picture twice.</summary>
        public int Changes { get; private set; }

        Vec3d bow = new(1, 0, 0), side = new(0, 0, 1);
        /// <summary>In the ship's own space: what is right on the picture, what is up, and what comes towards the eye.</summary>
        public Vec3d Right { get; private set; } = new(1, 0, 0);
        public Vec3d Up { get; private set; } = new(0, 1, 0);
        public Vec3d Near { get; private set; } = new(0, 0, 1);

        public View() => Work();
        public void Set(BlockFacing b) { bow = new(b.Normali.X, 0, b.Normali.Z); side = new(-b.Normali.Z, 0, b.Normali.X); Work(); }
        public void Size(double wide, double high) { if (wide == Wide && high == High) return; Scale *= Wide > 1 ? Math.Min(wide / Wide, high / High) : 1; (Wide, High) = (wide, high); Changes++; }

        void Work()
        {
            double a = Turned * GameMath.DEG2RAD, b = Above * GameMath.DEG2RAD; var near = side * Math.Cos(a) + bow * Math.Sin(a); var up = new Vec3d(0, 1, 0);
            Right = bow * Math.Cos(a) - side * Math.Sin(a); Near = near * Math.Cos(b) + up * Math.Sin(b); Up = up * Math.Cos(b) - near * Math.Sin(b); Changes++;
        }

        // ------------------------------------------------------------ hands

        public void Look(double turned, double above) { (Turned, Above) = (GameMath.Mod(turned + 180, 360) - 180, GameMath.Clamp(above, -90, 90)); Work(); }
        /// <summary>The ship follows the mouse: half a turn across the whole width.</summary>
        public void Turn(double dx, double dy) => Look(Turned - dx * 180 / Wide, Above + dy * 180 / High);
        public void Move(double dx, double dy) { Middle += Right * (-dx / Scale) + Up * (dy / Scale); Changes++; }
        /// <summary>Larger or smaller, while what is under the mouse stays there.</summary>
        public void Zoom(double x, double y, double by)
        {
            double to = GameMath.Clamp(Scale * by, .5, 200), dx = x - Wide / 2, dy = y - High / 2; Middle += Right * (dx / Scale - dx / to) + Up * (dy / to - dy / Scale); Scale = to; Changes++;
        }
        /// <summary>This box in the middle, as large as fits with an edge around it.</summary>
        public void Fit(Vec3d lo, Vec3d hi, double edge)
        {
            Middle = (lo + hi) * .5; double w = 0, h = 0; foreach (var c in Corners(lo, hi)) { var d = c - Middle; w = Math.Max(w, Math.Abs(d.Dot(Right))); h = Math.Max(h, Math.Abs(d.Dot(Up))); }
            Scale = GameMath.Clamp(Math.Min((Wide / 2 - edge) / Math.Max(.5, w), (High / 2 - edge) / Math.Max(.5, h)), .5, 60); Changes++;
        }
        public static IEnumerable<Vec3d> Corners(Vec3d lo, Vec3d hi) { for (int i = 0; i < 8; i++) yield return new Vec3d((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z); }

        // ------------------------------------------------------------ there and back

        /// <summary>Where a place of the ship is on the picture, and how many pixels it comes forward.</summary>
        public (double X, double Y, double Z) At(Vec3d p) { var d = p - Middle; return (Wide / 2 + Scale * d.Dot(Right), High / 2 - Scale * d.Dot(Up), Scale * d.Dot(Near)); }
        /// <summary>The same as a matrix, column by column as the game has them, for a picture that is so many times as large.</summary>
        public float[] Matrix(double times = 1)
        {
            double s = Scale * times; var m = new float[16]; void Row(int r, Vec3d v, double by, double shift) { m[r] = (float)(v.X * by); m[4 + r] = (float)(v.Y * by); m[8 + r] = (float)(v.Z * by); m[12 + r] = (float)(shift - by * v.Dot(Middle)); }
            Row(0, Right, s, Wide * times / 2); Row(1, Up, -s, High * times / 2); Row(2, Near, s, 0); m[15] = 1; return m;
        }
        /// <summary>The line of sight through a spot on the picture.</summary>
        public (Vec3d From, Vec3d Way) Through(double x, double y, double before = 300) => (Middle + Right * ((x - Wide / 2) / Scale) + Up * ((High / 2 - y) / Scale) + Near * before, Near * -1);

        /// <summary>The first block on the line of sight, going from cell to cell. Null: only air.</summary>
        public BlockPos Pick(double x, double y, System.Func<int, int, int, bool> there, Vec3d lo, Vec3d hi)
        {
            var (from, way) = Through(x, y); double t0 = 0, t1 = 1e9; double[] o = { from.X, from.Y, from.Z }, d = { way.X, way.Y, way.Z }, a = { lo.X, lo.Y, lo.Z }, b = { hi.X, hi.Y, hi.Z };
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(d[i]) < 1e-9) { if (o[i] < a[i] || o[i] > b[i]) return null; continue; }
                double u = (a[i] - o[i]) / d[i], v = (b[i] - o[i]) / d[i]; t0 = Math.Max(t0, Math.Min(u, v)); t1 = Math.Min(t1, Math.Max(u, v));
            }
            if (t0 > t1) return null; t0 += 1e-6; var c = new int[3]; var step = new int[3]; var next = new double[3]; var each = new double[3];
            for (int i = 0; i < 3; i++) { double p = o[i] + d[i] * t0; c[i] = GameMath.Clamp((int)Math.Floor(p), (int)Math.Floor(a[i]), (int)Math.Ceiling(b[i]) - 1); step[i] = Math.Sign(d[i]); each[i] = step[i] == 0 ? double.MaxValue : Math.Abs(1 / d[i]); next[i] = step[i] == 0 ? double.MaxValue : t0 + ((step[i] > 0 ? c[i] + 1 - p : p - c[i]) * each[i]); }
            for (int n = 0; n < 2000; n++)
            {
                if (there(c[0], c[1], c[2])) return new BlockPos(c[0], c[1], c[2], 0);
                int i = next[0] <= next[1] && next[0] <= next[2] ? 0 : next[1] <= next[2] ? 1 : 2; if (next[i] > t1) return null; c[i] += step[i]; next[i] += each[i];
            }
            return null;
        }
    }

    /// <summary>Finds a place for the words beside each mark: close to it, inside the picture, and none on top of another.</summary>
    public static class Labels
    {
        /// <param name="marks">Where each mark is, and how large its words are.</param>
        /// <param name="taken">Other things in the picture, middle and size: the words go beside them if there is room.</param>
        /// <returns>The upper left corner of each, in the same order.</returns>
        public static (double X, double Y)[] Place(IReadOnlyList<(double X, double Y, double Wide, double High)> marks, double wide, double high, double away = 26, double gap = 2, IReadOnlyList<(double X, double Y, double Size)> taken = null)
        {
            var at = new (double X, double Y)[marks.Count]; double Inside(double v, double size, double room) => GameMath.Clamp(v, 2, Math.Max(2, room - size - 2));
            for (int i = 0; i < marks.Count; i++) { var m = marks[i]; bool right = m.X + away + m.Wide <= wide - 2; at[i] = (Inside(right ? m.X + away : m.X - away - m.Wide, m.Wide, wide), Inside(m.Y - m.High / 2, m.High, high)); }
            if (taken != null) for (int round = 0; round < taken.Count + 1; round++) for (int i = 0; i < marks.Count; i++) foreach (var t in taken)
            {
                var m = marks[i]; double r = t.Size / 2 + 3; if (at[i].X >= t.X + r || at[i].X + m.Wide <= t.X - r || at[i].Y >= t.Y + r || at[i].Y + m.High <= t.Y - r) continue;
                double to = at[i].X > m.X ? t.X + r : t.X - r - m.Wide; if (to >= 2 && to + m.Wide <= wide - 2) at[i].X = to;
            }
            // From top to bottom each one makes room below itself. What then hangs out at the bottom pushes back up. The order stays, so the lines to the marks do not cross.
            var order = Enumerable.Range(0, marks.Count).OrderBy(i => marks[i].Y).ThenBy(i => i).ToList(); bool Beside(int a, int b) => at[a].X < at[b].X + marks[b].Wide && at[b].X < at[a].X + marks[a].Wide;
            for (int k = 0; k < order.Count; k++) for (int j = 0; j < k; j++) { int a = order[j], b = order[k]; if (Beside(a, b)) at[b].Y = Math.Max(at[b].Y, at[a].Y + marks[a].High + gap); }
            double floor = high - 2; for (int k = order.Count - 1; k >= 0; k--) { int b = order[k]; at[b].Y = Math.Min(at[b].Y, floor - marks[b].High); for (int j = k + 1; j < order.Count; j++) { int a = order[j]; if (Beside(a, b)) at[b].Y = Math.Min(at[b].Y, at[a].Y - gap - marks[b].High); } }
            return at;
        }
    }
}
