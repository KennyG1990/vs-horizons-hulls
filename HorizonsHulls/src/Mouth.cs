using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>
    /// A contiguous horizontal group of adjacent <see cref="BlockBurner"/> blocks directly beneath a balloon mouth
    /// (e.g. 1x1, 1x2, 1x3, 2x2, up to 9 burners in a 4x4 footprint). Coordinates are relative to the queried mouth block.
    /// </summary>
    public readonly struct BurnerCluster
    {
        public readonly int MinX, MaxX, MinZ, MaxZ;
        public readonly Vec3i[] Burners;

        public BurnerCluster(int minX, int maxX, int minZ, int maxZ, Vec3i[] burners)
        {
            MinX = minX; MaxX = maxX; MinZ = minZ; MaxZ = maxZ; Burners = burners;
        }

        public bool HasBurner => Burners != null && Burners.Length > 0;
        public int WidthX => HasBurner ? MaxX - MinX + 1 : 1;
        public int DepthZ => HasBurner ? MaxZ - MinZ + 1 : 1;
        public double CenterDx => HasBurner ? (MinX + MaxX) * 0.5 : 0;
        public double CenterDz => HasBurner ? (MinZ + MaxZ) * 0.5 : 0;

        public static BurnerCluster Find(IBlockAccessor ba, BlockPos mouthPos)
        {
            if (ba == null || mouthPos == null) return default;
            var probe = new BlockPos(0, 0, 0, mouthPos.dimension);
            return Find((dx, dz) =>
            {
                probe.Set(mouthPos.X + dx, mouthPos.Y - 1, mouthPos.Z + dz);
                return ba.GetChunkAtBlockPos(probe) != null && ba.GetBlock(probe) is BlockBurner;
            });
        }

        public static BurnerCluster Find(IGridView grid, int x, int y, int z)
        {
            if (grid == null) return default;
            return Find((dx, dz) => grid.GetBlock(x + dx, y - 1, z + dz) is BlockBurner);
        }

        static BurnerCluster Find(System.Func<int, int, bool> isBurner)
        {
            if (!isBurner(0, 0)) return default;
            var seen = new HashSet<(int, int)> { (0, 0) };
            var q = new Queue<(int X, int Z)>();
            var list = new List<Vec3i>(9);
            q.Enqueue((0, 0));
            int minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            while (q.Count > 0 && list.Count < 9)
            {
                var (cx, cz) = q.Dequeue();
                list.Add(new Vec3i(cx, 0, cz));
                if (cx < minX) minX = cx; if (cx > maxX) maxX = cx;
                if (cz < minZ) minZ = cz; if (cz > maxZ) maxZ = cz;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int nz = cz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (seen.Contains((nx, nz))) continue;
                    int nMinX = Math.Min(minX, nx), nMaxX = Math.Max(maxX, nx);
                    int nMinZ = Math.Min(minZ, nz), nMaxZ = Math.Max(maxZ, nz);
                    if (nMaxX - nMinX > 3 || nMaxZ - nMinZ > 3) continue;
                    if (!isBurner(nx, nz)) continue;
                    seen.Add((nx, nz));
                    q.Enqueue((nx, nz));
                }
            }
            list.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
            return new BurnerCluster(minX, maxX, minZ, maxZ, list.ToArray());
        }

        /// <summary>True when this mouth has the smallest (X, Z) among all mouths sitting directly on this burner cluster.</summary>
        public bool IsRenderLead(System.Func<int, int, bool> isMouth)
        {
            if (!HasBurner) return true;
            for (int i = 0; i < Burners.Length; i++)
            {
                var b = Burners[i];
                if (b.X == 0 && b.Z == 0) continue;
                if ((b.X < 0 || (b.X == 0 && b.Z < 0)) && isMouth(b.X, b.Z)) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// The shape of a balloon sewn in one piece above a burner cluster (or two paired burner bays 4-24 blocks apart):
    /// an authentic open-throated Montgolfier teardrop (round) or open-bellied thermal airship envelope (long / two-bay)
    /// suspended above the burners on taut flying wires, with zero narrow cloth tube.
    /// Everything is counted in block offsets from the primary mouth block.
    /// </summary>
    public sealed class SewnBag
    {
        /// <summary>Blocks above the mouth collar where the open balloon throat begins (y = 1..ThroatY-1 is open air for flames and flying wires).</summary>
        public const int ThroatY = 4;
        /// <summary>Height of the collar rail / shackle plane inside the mouth block.</summary>
        public const double Rim = .22;

        /// <summary>Half its length, and half its width.</summary>
        public double Long { get; private init; }
        public double Wide { get; private init; }
        /// <summary>Half-axes of the open throat mouth (along and across the envelope's main axis).</summary>
        public double ThroatLong { get; private init; }
        public double ThroatWide { get; private init; }
        /// <summary>Envelope horizontal center relative to the primary mouth block.</summary>
        public double CenterX { get; private init; }
        public double CenterZ { get; private init; }
        /// <summary>Distance between two paired mouth bays (0 for a single-bay balloon).</summary>
        public int Span { get; private init; }
        public bool AlongX { get; private init; }
        public bool Round { get; private init; }
        public List<Vec3i> Skin { get; } = new();
        public int Volume { get; private set; }
        public int High { get; private set; }

        double yEq, midY, t1x, t1z, t2x, t2z, throatRx, throatRz, throat2Rx, throat2Rz;
        int colMinX, colMaxX, colMinZ, colMaxZ, col2MinX, col2MaxX, col2MinZ, col2MaxZ, colTopY;

        /// <summary>All the room it takes up: the envelope (skin + air) plus the clear flame/cable columns directly above the burner cluster(s).</summary>
        public IEnumerable<Vec3i> Space
        {
            get
            {
                int l = (int)Math.Ceiling(Long) + 1, w = (int)Math.Ceiling(Wide) + 1;
                int minX = (int)Math.Floor(CenterX - (AlongX ? l : w));
                int maxX = (int)Math.Ceiling(CenterX + (AlongX ? l : w));
                int minZ = (int)Math.Floor(CenterZ - (AlongX ? w : l));
                int maxZ = (int)Math.Ceiling(CenterZ + (AlongX ? w : l));
                var emitted = new HashSet<(int, int, int)>();

                for (int y = 1; y <= colTopY; y++)
                    for (int x = colMinX; x <= colMaxX; x++)
                        for (int z = colMinZ; z <= colMaxZ; z++)
                            if (emitted.Add((x, y, z))) yield return new Vec3i(x, y, z);

                if (Span > 0)
                {
                    for (int y = 1; y <= colTopY; y++)
                        for (int x = col2MinX; x <= col2MaxX; x++)
                            for (int z = col2MinZ; z <= col2MaxZ; z++)
                                if (emitted.Add((x, y, z))) yield return new Vec3i(x, y, z);
                }

                for (int y = ThroatY; y <= High; y++)
                    for (int x = minX; x <= maxX; x++)
                        for (int z = minZ; z <= maxZ; z++)
                            if (In(x, y, z) && emitted.Add((x, y, z))) yield return new Vec3i(x, y, z);
            }
        }

        bool In(int x, int y, int z)
        {
            if (y < ThroatY) return false;
            if (Round)
            {
                double yc = y + .5;
                double rx, rz;
                if (yc < yEq)
                {
                    double s = Math.Clamp((yc - ThroatY) / (yEq - ThroatY), 0, 1);
                    double f = 1.0 - Math.Pow(1.0 - s, 1.65);
                    rx = throatRx + (Wide - throatRx) * f;
                    rz = throatRz + (Wide - throatRz) * f;
                }
                else
                {
                    double u = (yc - yEq) / Wide;
                    if (u >= 1.0) return false;
                    rx = rz = Wide * Math.Sqrt(1.0 - u * u);
                }
                if (rx <= 1e-4 || rz <= 1e-4) return false;
                double dx = (x - CenterX) / rx, dz = (z - CenterZ) / rz;
                return dx * dx + dz * dz < 1.0;
            }
            else
            {
                double a = (AlongX ? x - CenterX : z - CenterZ) / Long;
                double b = (y + .5 - midY) / Wide;
                double c = (AlongX ? z - CenterZ : x - CenterX) / Wide;
                return a * a + b * b + c * c < 1.0;
            }
        }

        bool InLongThroatCut(int x, int y, int z)
        {
            if (y + .5 >= midY - Wide * .25) return false;
            double dx1 = (x - t1x) / throatRx, dz1 = (z - t1z) / throatRz;
            if (dx1 * dx1 + dz1 * dz1 < 1.0) return true;
            if (Span > 0)
            {
                double dx2 = (x - t2x) / throat2Rx, dz2 = (z - t2z) / throat2Rz;
                if (dx2 * dx2 + dz2 * dz2 < 1.0) return true;
            }
            return false;
        }

        static (double Along, double Across) ThroatDims(bool round, double wide, double halfLong, int span, double cAlong, double cAcross)
        {
            if (round)
            {
                double rBase = Math.Clamp(wide * .34, 1.15, Math.Min(wide * .58, 3.2));
                double ta = Math.Clamp(Math.Max(rBase, cAlong + .60), cAlong + .52, Math.Max(cAlong + .58, wide * .68));
                double tc = Math.Clamp(Math.Max(rBase, cAcross + .60), cAcross + .52, Math.Max(cAcross + .58, wide * .68));
                return (ta, tc);
            }
            double maxAlong = Math.Min(halfLong * .55, Math.Max(3.4, cAlong + 2.2));
            if (span > 0) maxAlong = Math.Min(maxAlong, Math.Max(1.25, span * .32));
            double tAlong = Math.Clamp(Math.Max(halfLong * .22, cAlong + .65), Math.Min(maxAlong, cAlong + .55), maxAlong);
            double maxAcross = Math.Min(wide * .58, Math.Max(3.0, cAcross + 2.0));
            double tAcross = Math.Clamp(Math.Max(wide * .30, cAcross + .65), Math.Min(maxAcross, cAcross + .55), maxAcross);
            return (tAlong, tAcross);
        }

        static SewnBag Of(double wide, double longer, bool alongX, int span = 0, int clusterW = 1, int clusterD = 1, double centerDx = 0, double centerDz = 0, int cluster2W = 1, int cluster2D = 1, double center2Dx = 0, double center2Dz = 0)
        {
            bool round = span == 0 && longer <= 1.05;
            int cw1 = Math.Max(1, clusterW), cd1 = Math.Max(1, clusterD);
            int cw2 = Math.Max(1, cluster2W), cd2 = Math.Max(1, cluster2D);
            double cHalfX = cw1 * .5, cHalfZ = cd1 * .5;
            double c2HalfX = cw2 * .5, c2HalfZ = cd2 * .5;
            double cAlong = alongX ? cHalfX : cHalfZ, cAcross = alongX ? cHalfZ : cHalfX;
            double c2Along = alongX ? c2HalfX : c2HalfZ, c2Across = alongX ? c2HalfZ : c2HalfX;

            double t1xVal = centerDx, t1zVal = centerDz;
            double t2xVal = (alongX ? span : 0) + center2Dx, t2zVal = (alongX ? 0 : span) + center2Dz;
            double effSpan = span > 0 ? Math.Abs(alongX ? t2xVal - t1xVal : t2zVal - t1zVal) : 0;
            double halfLong = span > 0 ? Math.Max(wide * 1.6, effSpan * .5 + Math.Max(wide * .95, Math.Max(cAlong, c2Along) + 1.5)) : wide * longer;

            var (tAlong, tAcross) = ThroatDims(round, wide, halfLong, span, cAlong, cAcross);
            var (t2Along, t2Across) = span > 0 ? ThroatDims(false, wide, halfLong, span, c2Along, c2Across) : (tAlong, tAcross);

            double cx = span > 0 ? (t1xVal + t2xVal) * .5 : centerDx;
            double cz = span > 0 ? (t1zVal + t2zVal) * .5 : centerDz;
            double sag = (!round && span == 0) ? wide * (1.0 - Math.Sqrt(Math.Max(.25, 1.0 - Math.Pow(Math.Min(.85, tAcross / wide), 2)))) : 0;
            double hLower = wide * 1.10;
            double yEqVal = ThroatY + hLower;
            double midYVal = ThroatY + wide - sag;

            var e = new SewnBag
            {
                Wide = wide,
                Long = halfLong,
                ThroatLong = tAlong,
                ThroatWide = tAcross,
                CenterX = cx,
                CenterZ = cz,
                Span = span,
                AlongX = alongX,
                Round = round,
                yEq = yEqVal,
                midY = midYVal,
                t1x = t1xVal,
                t1z = t1zVal,
                t2x = t2xVal,
                t2z = t2zVal,
                throatRx = alongX ? tAlong : tAcross,
                throatRz = alongX ? tAcross : tAlong,
                throat2Rx = alongX ? t2Along : t2Across,
                throat2Rz = alongX ? t2Across : t2Along,
                colMinX = (int)Math.Round(t1xVal - (cw1 - 1) * .5),
                colMaxX = (int)Math.Round(t1xVal + (cw1 - 1) * .5),
                colMinZ = (int)Math.Round(t1zVal - (cd1 - 1) * .5),
                colMaxZ = (int)Math.Round(t1zVal + (cd1 - 1) * .5),
                col2MinX = (int)Math.Round(t2xVal - (cw2 - 1) * .5),
                col2MaxX = (int)Math.Round(t2xVal + (cw2 - 1) * .5),
                col2MinZ = (int)Math.Round(t2zVal - (cd2 - 1) * .5),
                col2MaxZ = (int)Math.Round(t2zVal + (cd2 - 1) * .5),
                High = round ? (int)Math.Ceiling(yEqVal + wide) : (int)Math.Ceiling(midYVal + wide)
            };

            int l = (int)Math.Ceiling(e.Long) + 1, w = (int)Math.Ceiling(wide) + 1;
            int minX = (int)Math.Floor(cx - (alongX ? l : w));
            int maxX = (int)Math.Ceiling(cx + (alongX ? l : w));
            int minZ = (int)Math.Floor(cz - (alongX ? w : l));
            int maxZ = (int)Math.Ceiling(cz + (alongX ? w : l));

            int maxCutY = ThroatY;
            var insideCells = new List<int>();
            for (int y = ThroatY; y <= e.High; y++)
                for (int x = minX; x <= maxX; x++)
                    for (int z = minZ; z <= maxZ; z++)
                    {
                        if (!e.In(x, y, z)) continue;
                        bool pX = e.In(x + 1, y, z), mX = e.In(x - 1, y, z);
                        bool pY = e.In(x, y + 1, z), mY = e.In(x, y - 1, z);
                        bool pZ = e.In(x, y, z + 1), mZ = e.In(x, y, z - 1);
                        bool surface = !(pX && mX && pY && mY && pZ && mZ);

                        if (round)
                        {
                            // Open circular throat at y == ThroatY: omit interior flat bottom-cap cells whose only outside face is y-1.
                            bool bottomCap = y == ThroatY && pX && mX && pZ && mZ && pY;
                            if (surface && !bottomCap) e.Skin.Add(new Vec3i(x, y, z));
                            else if (y > ThroatY) insideCells.Add(y);
                        }
                        else
                        {
                            if (surface)
                            {
                                if (e.InLongThroatCut(x, y, z)) { if (y > maxCutY) maxCutY = y; }
                                else e.Skin.Add(new Vec3i(x, y, z));
                            }
                            else insideCells.Add(y);
                        }
                    }

            e.colTopY = Math.Max(ThroatY, maxCutY);
            int airVol = 0;
            for (int i = 0; i < insideCells.Count; i++)
                if (insideCells[i] > maxCutY) airVol++;
            e.Volume = e.Skin.Count + airVol;
            return e;
        }

        /// <summary>The largest single-bay open-throat balloon that so many blocks of cloth are enough for. Null when too few.</summary>
        public static SewnBag From(int cloth, bool stretched, bool alongX, int clusterW = 1, int clusterD = 1, double centerDx = 0, double centerDz = 0)
        {
            double longer = stretched ? 2.2 : 1;
            double cMax = Math.Max(Math.Max(1, clusterW), Math.Max(1, clusterD)) * .5;
            double minWide = stretched ? Math.Max(2.2, (Math.Max(1, alongX ? clusterD : clusterW) * .5 + .65) * 1.15) : Math.Max(2.2, (cMax + .60) * 1.18);
            double low = minWide, high = 40;
            if (cloth < 60) return null;
            var minBag = Of(minWide, longer, alongX, 0, clusterW, clusterD, centerDx, centerDz);
            if (cloth < minBag.Skin.Count) return null;
            for (int i = 0; i < 14; i++)
            {
                double m = (low + high) / 2;
                if (4 * Math.PI * m * m * longer * .95 > cloth * 1.6 || Of(m, longer, alongX, 0, clusterW, clusterD, centerDx, centerDz).Skin.Count > cloth) high = m;
                else low = m;
            }
            var e = Of(low, longer, alongX, 0, clusterW, clusterD, centerDx, centerDz);
            return e.Skin.Count <= cloth && e.Skin.Count >= 20 ? e : minBag;
        }

        /// <summary>Minimum cloth blocks required to sew one long envelope across two rings <paramref name="span"/> blocks apart.</summary>
        public static int MinClothForTwo(int span, int clusterW = 1, int clusterD = 1, double centerDx = 0, double centerDz = 0, int cluster2W = 1, int cluster2D = 1, double center2Dx = 0, double center2Dz = 0, bool alongX = true)
        {
            double cAcrossMax = Math.Max(Math.Max(1, alongX ? clusterD : clusterW), Math.Max(1, alongX ? cluster2D : cluster2W)) * .5;
            double minWide = Math.Max(2.5, (cAcrossMax + .65) * 1.15);
            return Of(minWide, 1, alongX, span, clusterW, clusterD, centerDx, centerDz, cluster2W, cluster2D, center2Dx, center2Dz).Skin.Count;
        }

        /// <summary>The largest two-bay long envelope across two mouths <paramref name="span"/> blocks apart. Null when too little cloth.</summary>
        public static SewnBag FromTwo(int cloth, int span, bool alongX, int clusterW = 1, int clusterD = 1, double centerDx = 0, double centerDz = 0, int cluster2W = 1, int cluster2D = 1, double center2Dx = 0, double center2Dz = 0)
        {
            if (span < MouthEntity.MinSpan || span > MouthEntity.MaxSpan) return null;
            double cAcrossMax = Math.Max(Math.Max(1, alongX ? clusterD : clusterW), Math.Max(1, alongX ? cluster2D : cluster2W)) * .5;
            double minWide = Math.Max(2.5, (cAcrossMax + .65) * 1.15);
            var minBag = Of(minWide, 1, alongX, span, clusterW, clusterD, centerDx, centerDz, cluster2W, cluster2D, center2Dx, center2Dz);
            if (cloth < minBag.Skin.Count) return null;
            double low = minWide, high = 38;
            for (int i = 0; i < 14; i++)
            {
                double m = (low + high) / 2;
                double estLong = Math.Max(m * 1.6, span * .5 + m * .95);
                if (4 * Math.PI * m * estLong * .95 > cloth * 1.6 || Of(m, 1, alongX, span, clusterW, clusterD, centerDx, centerDz, cluster2W, cluster2D, center2Dx, center2Dz).Skin.Count > cloth) high = m;
                else low = m;
            }
            var e = Of(low, 1, alongX, span, clusterW, clusterD, centerDx, centerDz, cluster2W, cluster2D, center2Dx, center2Dz);
            return e.Skin.Count <= cloth ? e : minBag;
        }

        /// <summary>Profile rings for the live inflating cloth preview: starts directly at the wide open throat at y = ThroatY - Rim (zero skinny neck tube).</summary>
        public List<Vec3d> Rings()
        {
            var r = new List<Vec3d>();
            if (Round)
            {
                const int lowerN = 7, upperN = 11;
                double hLower = yEq - ThroatY;
                for (int i = 0; i <= lowerN; i++)
                {
                    double s = (double)i / lowerN;
                    double f = 1.0 - Math.Pow(1.0 - s, 1.65);
                    r.Add(new Vec3d(ThroatLong + (Wide - ThroatLong) * f, ThroatY - Rim + hLower * s, ThroatWide + (Wide - ThroatWide) * f));
                }
                for (int i = 1; i <= upperN; i++)
                {
                    double t = Math.PI * .5 * (1.0 - (double)i / upperN * .985);
                    double rad = Math.Max(.1, Wide * Math.Cos(Math.PI * .5 - t));
                    double y = yEq - Rim + Wide * Math.Sin(Math.PI * .5 - t);
                    r.Add(new Vec3d(rad, y, rad));
                }
            }
            else
            {
                double from = Math.Asin(Math.Clamp(ThroatWide / Wide, .25, .88));
                r.Add(new Vec3d(Math.Max(.5, ThroatLong), ThroatY - Rim, Math.Max(.5, ThroatWide)));
                const int n = 17;
                for (int i = 1; i <= n; i++)
                {
                    double t = from + (Math.PI - .03 - from) * i / n;
                    double y = midY - Rim - Wide * Math.Cos(t);
                    r.Add(new Vec3d(Math.Max(.1, Long * Math.Sin(t)), Math.Max(ThroatY - Rim + .15 * i / n, y), Math.Max(.1, Wide * Math.Sin(t))));
                }
            }
            return r;
        }
    }

    /// <summary>
    /// Procedural mesh builder for the flush multi-burner iron collar rack and taut angled flying wires up to the open balloon throat.
    /// Used identically ashore (via <see cref="MouthEntity.OnTesselation"/>) and aboard in flight (via <see cref="BlockMouth"/> <see cref="IGridParts"/>).
    /// Strictly uses pre-baked textures on <see cref="BlockMouth"/> so chunk tesselation threads never mutate the texture atlas.
    /// </summary>
    internal static class MouthMesh
    {
        static void Box(MeshData m, float x0, float y0, float z0, float x1, float y1, float z1, TextureAtlasPosition tex)
        {
            if (tex == null) return;
            float dx = x1 - x0, dy = y1 - y0, dz = z1 - z0;
            if (dx <= 1e-4f || dy <= 1e-4f || dz <= 1e-4f) return;
            float ux = Math.Min(1f, dx), uy = Math.Min(1f, dy), uz = Math.Min(1f, dz);
            var p = new Vec3f[4];
            var n = new Vec3f[4];
            void F(Vec3f a, Vec3f b, Vec3f c, Vec3f d, Vec3f norm, float u, float v)
            {
                p[0] = a; p[1] = b; p[2] = c; p[3] = d;
                n[0] = n[1] = n[2] = n[3] = norm;
                Skin.Quad(m, p, n, tex, 0, 0, u, v);
            }
            F(new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), new(x0, y1, z0), new(0, 1, 0), ux, uz);
            F(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), new(0, -1, 0), ux, uz);
            F(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(0, 0, 1), ux, uy);
            F(new(x1, y0, z0), new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(0, 0, -1), ux, uy);
            F(new(x1, y0, z1), new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(1, 0, 0), uz, uy);
            F(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), new(-1, 0, 0), uz, uy);
        }

        static void OctRing(MeshData m, float cx, float cz, float y0, float y1, float rOut, float thick, TextureAtlasPosition tex)
        {
            if (tex == null) return;
            const int sides = 8;
            float rIn = Math.Max(.05f, rOut - thick);
            float h = Math.Min(1f, y1 - y0);
            var p = new Vec3f[4];
            var n = new Vec3f[4];
            var up = new Vec3f(0, 1, 0);
            var dn = new Vec3f(0, -1, 0);
            void F(Vec3f a, Vec3f b, Vec3f c, Vec3f d, Vec3f norm, float u, float v)
            {
                p[0] = a; p[1] = b; p[2] = c; p[3] = d;
                n[0] = n[1] = n[2] = n[3] = norm;
                Skin.Quad(m, p, n, tex, 0, 0, u, v);
            }
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * GameMath.TWOPI / sides, a1 = (i + 1) * GameMath.TWOPI / sides, am = (a0 + a1) * .5f;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                var nOut = new Vec3f(MathF.Cos(am), 0, MathF.Sin(am));
                var nIn = new Vec3f(-nOut.X, 0, -nOut.Z);
                Vec3f o0b = new(cx + c0 * rOut, y0, cz + s0 * rOut), o1b = new(cx + c1 * rOut, y0, cz + s1 * rOut);
                Vec3f o0t = new(cx + c0 * rOut, y1, cz + s0 * rOut), o1t = new(cx + c1 * rOut, y1, cz + s1 * rOut);
                Vec3f i0b = new(cx + c0 * rIn, y0, cz + s0 * rIn), i1b = new(cx + c1 * rIn, y0, cz + s1 * rIn);
                Vec3f i0t = new(cx + c0 * rIn, y1, cz + s0 * rIn), i1t = new(cx + c1 * rIn, y1, cz + s1 * rIn);
                float seg = o0b.DistanceTo(o1b);
                // Verified outward winding: (o0b - o1b) x (o0t - o1b) points radially outward (+nOut) in right-handed XZ (x=cos, z=sin).
                F(o1b, o0b, o0t, o1t, nOut, seg, h);
                F(i0b, i1b, i1t, i0t, nIn, seg, h);
                F(i1t, o1t, o0t, i0t, up, thick, seg);
                F(o1b, i1b, i0b, o0b, dn, thick, seg);
            }
        }

        public static MeshData Build(ICoreClientAPI capi, BlockMouth block, BurnerCluster cluster)
        {
            if (capi == null || block == null || !cluster.HasBurner) return null;
            var iron = block.Tex(capi, "iron");
            var dark = block.Tex(capi, "dark");
            var brass = block.Tex(capi, "brass");
            if (iron == null) return null;

            var rack = Skin.Empty(cluster.Burners.Length * 96 + 96);

            // 1. Per-burner flush iron clamp collars descending directly onto every burner's hoop (y=-0.50..-0.41) and top copper coil (y=-0.22..-0.15).
            var burnerSet = new HashSet<(int, int)>();
            foreach (var b in cluster.Burners)
            {
                burnerSet.Add((b.X, b.Z));
                float cx = b.X + .5f, cz = b.Z + .5f;
                // Lower iron hoop clamp gripping the burner hoop flush (zero air gap).
                OctRing(rack, cx, cz, -.47f, -.37f, .435f, .06f, iron);
                // Upper dark-iron heat collar encircling the burner's top copper coil.
                OctRing(rack, cx, cz, -.20f, -.06f, .34f, .055f, dark);
                // 4 corner clamp posts bolting straight down onto the burner's 4 legs.
                foreach (float sx in new[] { -.31f, .31f })
                    foreach (float sz in new[] { -.31f, .31f })
                    {
                        Box(rack, cx + sx - .045f, -.46f, cz + sz - .045f, cx + sx + .045f, .10f, cz + sz + .045f, iron);
                        Skin.Cord(rack, new[]
                        {
                            new Vec3f(cx + sx * 1.15f, -.39f, cz + sz * 1.15f),
                            new Vec3f(cx + sx * 1.32f, .07f, cz + sz * 1.32f)
                        }, iron, .05f, iron: true);
                    }
            }

            // 2. Unified multi-burner gallery perimeter frame + cross-beams + lower tie-rails.
            float x0 = cluster.MinX + .07f, x1 = cluster.MaxX + .93f;
            float z0 = cluster.MinZ + .07f, z1 = cluster.MaxZ + .93f;
            const float beam = .10f, yTop0 = .04f, yTop1 = .14f;
            Box(rack, x0, yTop0, z0, x1, yTop1, z0 + beam, iron);
            Box(rack, x0, yTop0, z1 - beam, x1, yTop1, z1, iron);
            Box(rack, x0, yTop0, z0 + beam, x0 + beam, yTop1, z1 - beam, iron);
            Box(rack, x1 - beam, yTop0, z0 + beam, x1, yTop1, z1 - beam, iron);

            if (cluster.Burners.Length > 1)
            {
                const float tie = .075f, yTie0 = -.44f, yTie1 = -.37f;
                Box(rack, x0 + .02f, yTie0, z0 + .02f, x1 - .02f, yTie1, z0 + .02f + tie, dark);
                Box(rack, x0 + .02f, yTie0, z1 - .02f - tie, x1 - .02f, yTie1, z1 - .02f, dark);
                Box(rack, x0 + .02f, yTie0, z0 + .02f + tie, x0 + .02f + tie, yTie1, z1 - .02f - tie, dark);
                Box(rack, x1 - .02f - tie, yTie0, z0 + .02f + tie, x1 - .02f, yTie1, z1 - .02f - tie, dark);

                // Riveted cross-bars between every adjacent pair of burners in the cluster.
                foreach (var b in cluster.Burners)
                {
                    if (burnerSet.Contains((b.X + 1, b.Z)))
                    {
                        Box(rack, b.X + .95f, yTop0, b.Z + .14f, b.X + 1.05f, yTop1 - .01f, b.Z + .86f, dark);
                        Box(rack, b.X + .96f, yTie0, b.Z + .16f, b.X + 1.04f, yTie1, b.Z + .84f, iron);
                    }
                    if (burnerSet.Contains((b.X, b.Z + 1)))
                    {
                        Box(rack, b.X + .14f, yTop0, b.Z + .95f, b.X + .86f, yTop1 - .01f, b.Z + 1.05f, dark);
                        Box(rack, b.X + .16f, yTie0, b.Z + .96f, b.X + .84f, yTie1, b.Z + 1.04f, iron);
                    }
                }
            }

            // 3. Eight brass shackle lugs evenly distributed around the outer perimeter of the gallery frame.
            float sx0 = x0 + .05f, sx1 = x1 - .05f, sz0 = z0 + .05f, sz1 = z1 - .05f;
            float smx = (sx0 + sx1) * .5f, smz = (sz0 + sz1) * .5f;
            var shackles = new[]
            {
                new Vec3f(sx1, .21f, smz),
                new Vec3f(sx1, .21f, sz1),
                new Vec3f(smx, .21f, sz1),
                new Vec3f(sx0, .21f, sz1),
                new Vec3f(sx0, .21f, smz),
                new Vec3f(sx0, .21f, sz0),
                new Vec3f(smx, .21f, sz0),
                new Vec3f(sx1, .21f, sz0)
            };
            for (int i = 0; i < shackles.Length; i++)
            {
                var sh = shackles[i];
                Box(rack, sh.X - .06f, .13f, sh.Z - .06f, sh.X + .06f, .17f, sh.Z + .06f, iron);
                Box(rack, sh.X - .04f, .17f, sh.Z - .04f, sh.X + .04f, .25f, sh.Z + .04f, brass);
            }

            // Pure flush burner rack + brass shackle lugs (identical ashore and aloft — zero procedural ropes or hoops).
            return rack;
        }
    }

    /// <summary>
    /// A burner-top collar that a whole balloon is sewn to. Spans adjacent burners automatically with a flush iron rack
    /// and brass shackle lugs for player-attached ropes. Two mouths 4-24 blocks apart on the same level share one long envelope.
    /// </summary>
    public sealed class BlockMouth : Block, IGridParts
    {
        static MouthEntity At(IWorldAccessor world, BlockPos pos) => world.BlockAccessor.GetBlockEntity(pos) as MouthEntity;

        internal TextureAtlasPosition Tex(ICoreClientAPI capi, string name)
        {
            if (capi == null || Textures == null) return null;
            if (Textures.TryGetValue(name, out var t) && t?.Baked != null)
                return capi.BlockTextureAtlas.Positions[t.Baked.TextureSubId];
            return capi.BlockTextureAtlas.UnknownTexturePosition;
        }

        internal static void MarkNearbyDirty(IBlockAccessor ba, BlockPos center)
        {
            if (ba == null || center == null) return;
            var p = new BlockPos(0, 0, 0, center.dimension);
            for (int dx = -3; dx <= 3; dx++)
                for (int dz = -3; dz <= 3; dz++)
                {
                    p.Set(center.X + dx, center.Y, center.Z + dz);
                    if (ba.GetChunkAtBlockPos(p) != null && ba.GetBlock(p) is BlockMouth)
                        ba.MarkBlockDirty(p.Copy());
                }
        }

        public override void OnBlockPlaced(IWorldAccessor world, BlockPos blockPos, ItemStack byItemStack = null)
        {
            base.OnBlockPlaced(world, blockPos, byItemStack);
            if (world?.Side == EnumAppSide.Client) MarkNearbyDirty(world.BlockAccessor, blockPos);
        }

        public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
        {
            base.OnBlockRemoved(world, pos);
            if (world?.Side == EnumAppSide.Client) MarkNearbyDirty(world.BlockAccessor, pos);
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (ShipYard.Rests(world.Api)) return false;
            if (At(world, sel.Position) is not { } mouth || !world.Claims.TryAccess(by, sel.Position, EnumBlockAccessFlags.BuildOrBreak)) return false;
            if (by is IServerPlayer sp) mouth.Use(sp);
            return true;
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            if (At(world, pos) is not { } m) return base.GetPlacedBlockInfo(world, pos, by);
            var lead = m.ClusterOwner();
            if (lead.TotalCloth <= 0 && !lead.HasPartner) return base.GetPlacedBlockInfo(world, pos, by);
            var t = new StringBuilder();
            lead.GetBlockInfo(by, t);
            return t.ToString();
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            if (At(world, sel.Position) is not { } m) return Array.Empty<WorldInteraction>();
            m = m.ClusterOwner();
            bool paired = m.FindPartner(out var partner, out bool isPrimary, out _, out _);
            var active = paired && !isPrimary ? partner : m;
            WorldInteraction Help(string what, string key = null, bool cloth = false) => new() { ActionLangCode = "horizonshulls:mouth-help-" + what, MouseButton = EnumMouseButton.Right, HotKeyCode = key, Itemstacks = cloth ? new[] { new ItemStack(world.GetBlock(new AssetLocation("horizonshulls:balloon-plain")), 64) } : null };
            int total = active.TotalCloth;
            return active.State switch
            {
                MouthState.Folded when total == 0 => new[] { Help("sew", null, true) },
                MouthState.Folded when paired => new[] { Help("sew", null, true), Help("fill"), Help("take", "shift") },
                MouthState.Folded => new[] { Help("sew", null, true), Help("fill"), Help("shape", "ctrl"), Help("take", "shift") },
                MouthState.Filling => new[] { Help("stop") },
                _ => new[] { Help("fold", "shift") }
            };
        }

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float share = 1) => base.GetDrops(world, pos, by, share).Concat(At(world, pos)?.Stacks() ?? Enumerable.Empty<ItemStack>()).ToArray();

        bool IGridParts.ReplacesBlock => true;
        bool IGridParts.WholeBody => true;

        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var cluster = BurnerCluster.Find(g, x, y, z);
            if (!cluster.HasBurner)
            {
                yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own("mouth"))?.Translate(x, y, z) };
                yield break;
            }
            if (!cluster.IsRenderLead((dx, dz) => g.GetBlock(x + dx, y, z + dz) is BlockMouth)) yield break;

            var rack = MouthMesh.Build(capi, this, cluster);
            if (rack != null && rack.VerticesCount > 0)
                yield return new GridPart { Mesh = rack.Translate(x, y, z) };
        }
    }

    public enum MouthState { Folded, Filling, Full }

    public sealed class MouthEntity : BlockEntity, IWeighs, IRotatable
    {
        public const int MinSpan = 4, MaxSpan = 24;
        const double Own = 8, PerBlock = .25;
        /// <summary>What was sewn in (or unplaced leftover cloth when Full), colour by colour, in that order.</summary>
        readonly List<(string Colour, int Count)> sewn = new();
        public int Cloth => sewn.Sum(s => s.Count);
        /// <summary>Combined cloth across all mouths on this burner cluster and its paired distant partner (if any).</summary>
        public int TotalCloth
        {
            get
            {
                var owner = ClusterOwner();
                int sum = owner.ClusterMouths().Sum(m => m.Cloth);
                if (owner.FindPartner(out var p, out _, out _, out _))
                    sum += p.ClusterMouths().Sum(m => m.Cloth);
                return sum;
            }
        }
        public bool Stretched { get; private set; }
        public MouthState State { get; private set; }
        /// <summary>For how long it has been filling, in seconds.</summary>
        public double Filled { get; private set; }
        /// <summary>Own weight plus any cloth held in this ring (while Full, sewn holds only unplaced leftover cloth).</summary>
        public double Kg => Own + Cloth * PerBlock;
        /// <summary>A small one takes a quarter of a minute, a very large one more than a minute.</summary>
        public double Takes => GameMath.Clamp(TotalCloth / 35.0, 15, 80);

        /// <summary>Relative offset to locked partner while Filling or Full (survives CastOff -> flight -> LayUp rotation/translation).</summary>
        bool hasLockedPartner;
        int partnerDx, partnerDz;
        bool isSecondaryLocked;
        public BlockPos LockedPartnerPos => hasLockedPartner && Pos != null ? Pos.AddCopy(partnerDx, 0, partnerDz) : null;
        public bool HasPartner => ClusterOwner().FindPartner(out _, out _, out _, out _);
        public BlockPos PartnerPos => ClusterOwner().FindPartner(out var p, out _, out _, out _) ? p.Pos.Copy() : null;
        public bool IsSecondaryLocked => isSecondaryLocked;

        SewnBag made; bool madeValid; (int, bool, bool, int, int, int, int, int, int, int, int, int) madeFor; long ticks; IDisposable shown; double sinks, linger, stands; bool told; BlockPos lastOne; int version, seen = -1; bool wasFull; int tesselatedMeshSig = int.MinValue; float meshScanTimer;
        readonly BlockPos scanProbe = new(0);
        IAtlasPhysicsApi Atlas => Api?.ObjectCache.TryGetValue("atlasphysics.api", out var raw) == true ? raw as IAtlasPhysicsApi : null;
        bool Aboard => Atlas is { } a && a.TryFindAboard(Pos, out _, out _);

        public BurnerCluster Cluster => Api?.World == null || Pos == null ? default : BurnerCluster.Find(Api.World.BlockAccessor, Pos);

        /// <summary>All <see cref="MouthEntity"/> blocks sitting on the same contiguous burner cluster as this one.</summary>
        public List<MouthEntity> ClusterMouths()
        {
            var list = new List<MouthEntity> { this };
            if (Api?.World == null || Pos == null || Aboard) return list;
            var cl = Cluster;
            if (!cl.HasBurner || cl.Burners.Length <= 1) return list;
            var ba = Api.World.BlockAccessor;
            foreach (var b in cl.Burners)
            {
                if (b.X == 0 && b.Z == 0) continue;
                scanProbe.Set(Pos.X + b.X, Pos.Y, Pos.Z + b.Z);
                if (ba.GetChunkAtBlockPos(scanProbe) != null && ba.GetBlockEntity(scanProbe) is MouthEntity other && !other.Aboard)
                    list.Add(other);
            }
            return list;
        }

        /// <summary>
        /// Canonical owner among multiple mouths sitting directly on the same contiguous burner cluster:
        /// prefers any active (Filling/Full) mouth, then the mouth with the most cloth, then smallest (X, Z).
        /// </summary>
        public MouthEntity ClusterOwner()
        {
            var all = ClusterMouths();
            if (all.Count <= 1) return this;
            MouthEntity best = all[0];
            for (int i = 1; i < all.Count; i++)
            {
                var c = all[i];
                bool bestActive = best.State != MouthState.Folded, cActive = c.State != MouthState.Folded;
                if (cActive != bestActive) { if (cActive) best = c; continue; }
                if (c.Cloth != best.Cloth) { if (c.Cloth > best.Cloth) best = c; continue; }
                if (c.Pos.X < best.Pos.X || (c.Pos.X == best.Pos.X && c.Pos.Z < best.Pos.Z)) best = c;
            }
            return best;
        }

        bool SameClusterAs(BlockPos other)
        {
            if (other == null || Pos == null || other.Y != Pos.Y) return false;
            var cl = Cluster;
            if (!cl.HasBurner) return other.Equals(Pos);
            int dx = other.X - Pos.X, dz = other.Z - Pos.Z;
            for (int i = 0; i < cl.Burners.Length; i++)
                if (cl.Burners[i].X == dx && cl.Burners[i].Z == dz) return true;
            return false;
        }

        bool AlongX
        {
            get
            {
                if (Api?.World == null || Pos == null) return true;
                var ba = Api.World.BlockAccessor;
                var atlas = Atlas;
                (int sx, int sz) SpanAt(int dy)
                {
                    int x = 0, z = 0;
                    foreach (var f in BlockFacing.HORIZONTALS)
                    {
                        int n = 0;
                        for (int i = 1; i < 16; i++)
                        {
                            scanProbe.Set(Pos.X + f.Normali.X * i, Pos.Y + dy, Pos.Z + f.Normali.Z * i);
                            if (ba.GetChunkAtBlockPos(scanProbe) == null) break;
                            var blk = ba.GetBlock(scanProbe, BlockLayersAccess.Solid);
                            if (blk == null || blk.Id == 0 || Underfoot.GivesWay(blk) || atlas?.IsLandscape(blk) == true) break;
                            n++;
                        }
                        if (f.Axis == EnumAxis.X) x += n;
                        else z += n;
                    }
                    return (x, z);
                }
                var (spanX, spanZ) = SpanAt(-2);
                if (spanX != spanZ) return spanX > spanZ;
                (spanX, spanZ) = SpanAt(-1);
                if (spanX != spanZ) return spanX > spanZ;
                var cl = Cluster;
                if (cl.HasBurner && cl.WidthX != cl.DepthZ) return cl.WidthX > cl.DepthZ;
                return true;
            }
        }

        void SetLockedPartner(BlockPos target, bool secondary)
        {
            if (target == null) { ClearLockedPartner(); return; }
            hasLockedPartner = true;
            partnerDx = target.X - Pos.X;
            partnerDz = target.Z - Pos.Z;
            isSecondaryLocked = secondary;
        }

        void ClearLockedPartner()
        {
            hasLockedPartner = false;
            partnerDx = 0;
            partnerDz = 0;
            isSecondaryLocked = false;
        }

        bool IsValidOffset(int dx, int dz)
        {
            int ax = Math.Abs(dx), az = Math.Abs(dz);
            return (ax >= MinSpan && ax <= MaxSpan && az == 0) || (az >= MinSpan && az <= MaxSpan && ax == 0);
        }

        /// <summary>
        /// Finds a paired distant partner <see cref="MouthEntity"/> 4..24 blocks away on the same Y level along X or Z.
        /// Adjacent mouths on the same contiguous burner cluster are unified via <see cref="ClusterOwner"/> rather than paired as two bays.
        /// </summary>
        public bool FindPartner(out MouthEntity partner, out bool isPrimary, out int span, out bool alongX)
        {
            partner = null; isPrimary = true; span = 0; alongX = true;
            if (Api?.World == null || Pos == null || Aboard) return false;
            var ba = Api.World.BlockAccessor;

            // If actively Filling or Full as a pair, strictly verify mutual lock and matching state.
            if (hasLockedPartner && IsValidOffset(partnerDx, partnerDz))
            {
                scanProbe.Set(Pos.X + partnerDx, Pos.Y, Pos.Z + partnerDz);
                if (ba.GetChunkAtBlockPos(scanProbe) != null
                    && ba.GetBlockEntity(scanProbe) is MouthEntity lp
                    && !lp.Aboard
                    && lp.State == State
                    && lp.hasLockedPartner
                    && lp.isSecondaryLocked != isSecondaryLocked
                    && lp.Pos.X + lp.partnerDx == Pos.X
                    && lp.Pos.Z + lp.partnerDz == Pos.Z)
                {
                    partner = lp;
                    isPrimary = !isSecondaryLocked;
                    span = Math.Max(Math.Abs(partnerDx), Math.Abs(partnerDz));
                    alongX = partnerDx != 0;
                    return true;
                }
                if (State != MouthState.Folded) return false;
            }
            if (State != MouthState.Folded) return false;
            if (!ReferenceEquals(ClusterOwner(), this)) return false;

            // Folded: discover nearest symmetric Folded cluster owner on the same Y level along ±X / ±Z (4..24 blocks apart).
            var best = NearestFoldedCandidate(ba, Pos);
            if (best == null) return false;
            var back = NearestFoldedCandidate(ba, best.Pos);
            if (back == null || !back.Pos.Equals(Pos)) return false;

            partner = best;
            int ddx = Math.Abs(best.Pos.X - Pos.X), ddz = Math.Abs(best.Pos.Z - Pos.Z);
            span = Math.Max(ddx, ddz);
            alongX = ddx > 0;
            isPrimary = Pos.X < best.Pos.X || (Pos.X == best.Pos.X && Pos.Z < best.Pos.Z);
            return true;
        }

        MouthEntity NearestFoldedCandidate(IBlockAccessor ba, BlockPos origin)
        {
            MouthEntity best = null;
            int bestDist = int.MaxValue;
            foreach (var f in BlockFacing.HORIZONTALS)
            {
                int fx = f.Normali.X, fz = f.Normali.Z;
                for (int d = MinSpan; d <= MaxSpan && d < bestDist; d++)
                {
                    scanProbe.Set(origin.X + fx * d, origin.Y, origin.Z + fz * d);
                    if (ba.GetChunkAtBlockPos(scanProbe) == null) break;
                    if (ba.GetBlockEntity(scanProbe) is not MouthEntity cand) continue;
                    if (cand.Aboard || cand.State != MouthState.Folded) continue;
                    if (!ReferenceEquals(cand.ClusterOwner(), cand)) continue;
                    if (origin.Equals(Pos) && SameClusterAs(cand.Pos)) continue;
                    best = cand;
                    bestDist = d;
                    break;
                }
            }
            return best;
        }

        public SewnBag Shape
        {
            get
            {
                var owner = ClusterOwner();
                if (!ReferenceEquals(owner, this)) return owner.Shape;
                var cl = Cluster;
                int cw = cl.WidthX, cd = cl.DepthZ;
                int cdx2 = (int)Math.Round(cl.CenterDx * 2), cdz2 = (int)Math.Round(cl.CenterDz * 2);

                if (FindPartner(out var partner, out bool isPrimary, out int span, out bool pairAlongX))
                {
                    if (!isPrimary) return partner.Shape;
                    var pcl = partner.Cluster;
                    int pcw = pcl.WidthX, pcd = pcl.DepthZ;
                    int pcdx2 = (int)Math.Round(pcl.CenterDx * 2), pcdz2 = (int)Math.Round(pcl.CenterDz * 2);
                    int total = TotalCloth;
                    var now2 = (total, true, pairAlongX, span, cw, cd, cdx2, cdz2, pcw, pcd, pcdx2, pcdz2);
                    if (!madeValid || madeFor != now2)
                    {
                        madeFor = now2;
                        made = SewnBag.FromTwo(total, span, pairAlongX, cw, cd, cl.CenterDx, cl.CenterDz, pcw, pcd, pcl.CenterDx, pcl.CenterDz);
                        madeValid = true;
                    }
                    return made;
                }
                int clusterTotal = ClusterMouths().Sum(m => m.Cloth);
                var now = (clusterTotal, Stretched, clusterTotal > 0 && Stretched && AlongX, 0, cw, cd, cdx2, cdz2, 1, 1, 0, 0);
                if (!madeValid || madeFor != now)
                {
                    madeFor = now;
                    made = SewnBag.From(now.Item1, now.Item2, !Stretched || now.Item3, cw, cd, cl.CenterDx, cl.CenterDz);
                    madeValid = true;
                }
                return made;
            }
        }

        void Tell(IServerPlayer p, string key, params object[] with) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, with));
        void Sound(string name, float range = 24) => Api.World.PlaySoundAt(new AssetLocation(name), Pos.X + .5, Pos.Y + .5, Pos.Z + .5, null, true, range);
        void Changed() { version++; MarkDirty(true); }
        void InvalidateShape() { made = null; madeValid = false; }

        bool CanAccessBoth(IPlayer by, MouthEntity partner)
        {
            if (by == null) return true;
            foreach (var m in ClusterMouths())
                if (!Api.World.Claims.TryAccess(by, m.Pos, EnumBlockAccessFlags.BuildOrBreak)) return false;
            if (partner != null)
                foreach (var m in partner.ClusterMouths())
                    if (!Api.World.Claims.TryAccess(by, m.Pos, EnumBlockAccessFlags.BuildOrBreak)) return false;
            return true;
        }

        bool AnyClaimOverlaps(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
        {
            var all = Api.World.Claims?.All;
            if (all == null || all.Count == 0) return false;
            for (int i = 0; i < all.Count; i++)
            {
                var areas = all[i].Areas;
                if (areas == null) continue;
                for (int j = 0; j < areas.Count; j++)
                {
                    var a = areas[j];
                    if (a.X1 <= maxX && a.X2 > minX && a.Y1 <= maxY && a.Y2 > minY && a.Z1 <= maxZ && a.Z2 > minZ)
                        return true;
                }
            }
            return false;
        }

        public override void Initialize(ICoreAPI api) { base.Initialize(api); if (ShipYard.Rests(api)) return; ticks = api.Side == EnumAppSide.Server ? RegisterGameTickListener(Tick, 250) : RegisterGameTickListener(Watch, 100); }

        /// <summary>Moves any cloth sewn into sibling mouths on the same burner cluster into this owner (exact 0-block conservation, claim-guarded).</summary>
        void AbsorbClusterCloth(IPlayer by)
        {
            var siblings = ClusterMouths();
            if (siblings.Count <= 1) return;
            bool moved = false;
            foreach (var m in siblings)
            {
                if (ReferenceEquals(m, this) || m.sewn.Count == 0) continue;
                if (by != null && !Api.World.Claims.TryAccess(by, m.Pos, EnumBlockAccessFlags.BuildOrBreak)) continue;
                foreach (var (colour, n) in m.sewn) Sew(colour, n);
                m.sewn.Clear();
                m.InvalidateShape();
                m.Changed();
                moved = true;
            }
            if (moved) { InvalidateShape(); Changed(); }
        }

        /// <summary>Moves any cloth sewn into the secondary ring (and its burner cluster) into this primary ring (exact 0-block conservation, claim-guarded).</summary>
        void AbsorbPartnerCloth(MouthEntity partner, IPlayer by)
        {
            if (partner == null) return;
            if (!CanAccessBoth(by, partner)) return;
            partner.AbsorbClusterCloth(by);
            if (partner.sewn.Count == 0) return;
            foreach (var (colour, n) in partner.sewn) Sew(colour, n);
            partner.sewn.Clear();
            partner.InvalidateShape();
            partner.Changed();
            InvalidateShape();
            Changed();
        }

        // ------------------------------------------------------------ what a hand does to it

        public void Use(IServerPlayer by)
        {
            if (Aboard) { Tell(by, "mouth-aboard"); return; }
            var owner = ClusterOwner();
            if (!ReferenceEquals(owner, this))
            {
                if (!owner.CanAccessBoth(by, null)) return;
                owner.AbsorbClusterCloth(by);
                owner.Use(by);
                return;
            }
            if (FindPartner(out var partner, out bool isPrimary, out _, out _))
            {
                if (!CanAccessBoth(by, partner)) return;
                if (!isPrimary)
                {
                    partner.AbsorbClusterCloth(by);
                    partner.AbsorbPartnerCloth(this, by);
                    partner.Use(by);
                    return;
                }
                AbsorbClusterCloth(by);
                AbsorbPartnerCloth(partner, by);
            }
            else
            {
                if (!CanAccessBoth(by, null)) return;
                AbsorbClusterCloth(by);
            }

            var held = by.InventoryManager.ActiveHotbarSlot; bool shift = by.Entity.Controls.ShiftKey, ctrl = by.Entity.Controls.CtrlKey;
            switch (State)
            {
                case MouthState.Folded:
                    if (held?.Itemstack?.Block is BlockBalloonCloth cloth) { Sew(by, held, cloth.Variant["colour"] ?? "plain"); return; }
                    if (Cloth == 0) { Tell(by, "mouth-empty"); return; }
                    if (shift) { Take(by); return; }
                    if (ctrl)
                    {
                        if (partner != null) return; // two bays always make one long envelope along their span
                        Stretched = !Stretched; InvalidateShape(); Sound("game:sounds/block/cloth"); Changed(); return;
                    }
                    Fill(by); return;
                case MouthState.Filling:
                    CancelFilling(partner); return;
                case MouthState.Full:
                    if (shift) Fold(by); else Tell(by, "mouth-full"); return;
            }
        }

        void CancelFilling(MouthEntity partner)
        {
            State = MouthState.Folded; Filled = 0; ClearLockedPartner(); Changed();
            if (partner != null) { partner.State = MouthState.Folded; partner.Filled = 0; partner.ClearLockedPartner(); partner.Changed(); }
        }

        void Sew(IServerPlayer by, ItemSlot from, string colour)
        {
            int n = from.StackSize; Sew(colour, n); if (by.WorldData.CurrentGameMode != EnumGameMode.Creative) { from.TakeOut(n); from.MarkDirty(); } Sound("game:sounds/block/cloth"); Changed();
        }
        public void Sew(string colour, int n) { if (sewn.Count > 0 && sewn[^1].Colour == colour) sewn[^1] = (colour, sewn[^1].Count + n); else sewn.Add((colour, n)); InvalidateShape(); }

        void Take(IServerPlayer by)
        {
            var (colour, n) = sewn[^1]; int some = Math.Min(64, n); if (n == some) sewn.RemoveAt(sewn.Count - 1); else sewn[^1] = (colour, n - some); InvalidateShape();
            var stack = Of(colour, some); if (by.WorldData.CurrentGameMode != EnumGameMode.Creative && !by.InventoryManager.TryGiveItemstack(stack, true)) Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(.5, .5, .5)); Sound("game:sounds/block/cloth"); Changed();
        }
        ItemStack Of(string colour, int n) => new(Api.World.GetBlock(new AssetLocation("horizonshulls:balloon-" + colour)) ?? Api.World.GetBlock(new AssetLocation("horizonshulls:balloon-plain")), n);
        /// <summary>What falls out of it when it is broken (including any unplaced leftover cloth still in the ring when Full).</summary>
        public IEnumerable<ItemStack> Stacks() { foreach (var (colour, count) in sewn) for (int left = count; left > 0; left -= 64) yield return Of(colour, Math.Min(64, left)); }

        /// <summary>Lights the fire under it (and its paired partner, if any), if there is room for what will stand here.</summary>
        public bool Fill(IServerPlayer by)
        {
            var owner = ClusterOwner();
            if (!ReferenceEquals(owner, this))
            {
                if (!owner.CanAccessBoth(by, null)) return false;
                owner.AbsorbClusterCloth(by);
                return owner.Fill(by);
            }
            if (FindPartner(out var partner, out bool isPrimary, out int span, out bool pairAlongX))
            {
                if (!CanAccessBoth(by, partner)) return false;
                if (!isPrimary)
                {
                    partner.AbsorbClusterCloth(by);
                    partner.AbsorbPartnerCloth(this, by);
                    return partner.Fill(by);
                }
                AbsorbClusterCloth(by);
                AbsorbPartnerCloth(partner, by);
            }
            else
            {
                if (!CanAccessBoth(by, null)) return false;
                AbsorbClusterCloth(by);
            }

            var ba = Api.World.BlockAccessor;
            bool primaryBurner = ba.GetBlock(Pos.DownCopy()) is BlockBurner;
            bool partnerBurner = partner == null || ba.GetBlock(partner.Pos.DownCopy()) is BlockBurner;
            if (!primaryBurner || !partnerBurner)
            {
                Tell(by, partner != null ? "mouth-partner-burner" : "mouth-no-burner");
                return false;
            }

            if (Shape is not { } e)
            {
                if (partner != null)
                {
                    var cl = Cluster; var pcl = partner.Cluster;
                    Tell(by, "mouth-little-two", Cloth, SewnBag.MinClothForTwo(span, cl.WidthX, cl.DepthZ, cl.CenterDx, cl.CenterDz, pcl.WidthX, pcl.DepthZ, pcl.CenterDx, pcl.CenterDz, pairAlongX));
                }
                else Tell(by, "mouth-little", Cloth);
                return false;
            }
            if (InTheWay(e, by) is { } what) { Tell(by, "mouth-no-room", what.Block, what.Up, e.High); return false; }

            State = MouthState.Filling;
            Filled = 0;
            SetLockedPartner(partner?.Pos, false);
            Sound("game:sounds/effect/extinguish");
            Changed();

            if (partner != null)
            {
                partner.State = MouthState.Filling;
                partner.Filled = 0;
                partner.SetLockedPartner(Pos, true);
                partner.Changed();
            }
            return true;
        }

        (string Block, int Up)? InTheWay(SewnBag e, IPlayer by)
        {
            var ba = Api.World.BlockAccessor;
            if (Pos.Y + e.High >= ba.MapSizeY - 1) return (Lang.Get("horizonshulls:mouth-sky"), ba.MapSizeY - Pos.Y);

            int l = (int)Math.Ceiling(e.Long) + 1, w = (int)Math.Ceiling(e.Wide) + 1;
            int minX = Pos.X + (int)Math.Floor(e.CenterX - (e.AlongX ? l : w));
            int maxX = Pos.X + (int)Math.Ceiling(e.CenterX + (e.AlongX ? l : w));
            int minZ = Pos.Z + (int)Math.Floor(e.CenterZ - (e.AlongX ? w : l));
            int maxZ = Pos.Z + (int)Math.Ceiling(e.CenterZ + (e.AlongX ? w : l));
            bool checkClaims = by != null && AnyClaimOverlaps(minX, Pos.Y + 1, minZ, maxX, Pos.Y + e.High, maxZ);

            var p = Pos.Copy();
            foreach (var c in e.Space)
            {
                p.Set(Pos.X + c.X, Pos.Y + c.Y, Pos.Z + c.Z);
                var b = ba.GetBlock(p);
                if (b.Id != 0 && b.Replaceable < 6000) return (b.GetPlacedBlockName(Api.World, p), c.Y);
                if (checkClaims && !Api.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak)) return (Lang.Get("horizonshulls:mouth-land"), c.Y);
            }
            return null;
        }

        void Tick(float dt)
        {
            if (State != MouthState.Filling) return;
            var ba = Api.World.BlockAccessor;
            // Secondary ring follows primary's timer; pause (do not cancel) if primary's chunk isn't loaded yet!
            if (isSecondaryLocked)
            {
                if (!hasLockedPartner || !IsValidOffset(partnerDx, partnerDz))
                { State = MouthState.Folded; Filled = 0; ClearLockedPartner(); Changed(); return; }
                scanProbe.Set(Pos.X + partnerDx, Pos.Y, Pos.Z + partnerDz);
                if (ba.GetChunkAtBlockPos(scanProbe) == null) return;
                if (ba.GetBlockEntity(scanProbe) is not MouthEntity prim || prim.State != MouthState.Filling
                    || !prim.hasLockedPartner || prim.Pos.X + prim.partnerDx != Pos.X || prim.Pos.Z + prim.partnerDz != Pos.Z)
                { State = MouthState.Folded; Filled = 0; ClearLockedPartner(); Changed(); }
                return;
            }

            MouthEntity partner = null;
            if (hasLockedPartner)
            {
                if (!IsValidOffset(partnerDx, partnerDz)) { CancelFilling(null); return; }
                scanProbe.Set(Pos.X + partnerDx, Pos.Y, Pos.Z + partnerDz);
                if (ba.GetChunkAtBlockPos(scanProbe) == null) return; // pause cleanly across chunk boundary reload
                partner = ba.GetBlockEntity(scanProbe) as MouthEntity;
                if (partner == null || partner.Aboard || partner.State != MouthState.Filling
                    || !partner.hasLockedPartner || !partner.isSecondaryLocked
                    || partner.Pos.X + partner.partnerDx != Pos.X || partner.Pos.Z + partner.partnerDz != Pos.Z
                    || ba.GetBlock(partner.Pos.DownCopy()) is not BlockBurner)
                { CancelFilling(partner); return; }
            }

            if (Aboard || ba.GetBlock(Pos.DownCopy()) is not BlockBurner || Shape is not { } e)
            { CancelFilling(partner); return; }

            Filled += dt;
            if (partner != null) partner.Filled = Filled;
            if (Filled < Takes) return;
            if (InTheWay(e, null) is not null) { CancelFilling(partner); return; }
            Stand(e, partner);
        }

        /// <summary>It is full, and from now on it is an open-throated balloon like one built block by block.</summary>
        void Stand(SewnBag e, MouthEntity partner)
        {
            var ba = Api.World.GetBlockAccessorBulkUpdate(true, true);
            var bands = new Queue<(string Colour, int Count)>(sewn);
            var (colour, left) = bands.Dequeue();
            int id = Of(colour, 1).Block.Id;
            double midX = e.CenterX, midZ = e.CenterZ;
            // What was sewn first stands lowest, each colour as a band round it. What is left over stays in the ring.
            foreach (var c in e.Skin.OrderBy(c => c.Y).ThenBy(c => (c.X - midX) * (c.X - midX) + (c.Z - midZ) * (c.Z - midZ)))
            {
                while (left == 0 && bands.Count > 0) { (colour, left) = bands.Dequeue(); id = Of(colour, 1).Block.Id; }
                ba.SetBlock(id, Pos.AddCopy(c.X, c.Y, c.Z));
                left--;
            }
            ba.Commit();
            var rest = new List<(string, int)>();
            if (left > 0) rest.Add((colour, left));
            rest.AddRange(bands);
            sewn.Clear();
            sewn.AddRange(rest);
            State = MouthState.Full;
            Filled = 0;
            Changed();
            foreach (var m in ClusterMouths()) if (!ReferenceEquals(m, this)) m.MarkDirty(true);
            if (partner != null)
            {
                partner.State = MouthState.Full;
                partner.Filled = 0;
                partner.Changed();
                foreach (var m in partner.ClusterMouths()) if (!ReferenceEquals(m, partner)) m.MarkDirty(true);
            }
            Sound("game:sounds/block/cloth", 40);
        }

        /// <summary>Finds overhead <see cref="BlockBalloonCloth"/> rim seeds above a mouth's burner cluster (supporting both open-throat and adjacent contact).</summary>
        static void SeedOverheadCloth(IBlockAccessor ba, BlockPos mouthPos, Queue<BlockPos> into)
        {
            if (ba == null || mouthPos == null) return;
            foreach (var f in BlockFacing.ALLFACES)
            {
                var p = mouthPos.AddCopy(f);
                if (ba.GetBlock(p) is BlockBalloonCloth) into.Enqueue(p);
            }
            var cl = BurnerCluster.Find(ba, mouthPos);
            int x0 = cl.HasBurner ? cl.MinX - 4 : -4, x1 = cl.HasBurner ? cl.MaxX + 4 : 4;
            int z0 = cl.HasBurner ? cl.MinZ - 4 : -4, z1 = cl.HasBurner ? cl.MaxZ + 4 : 4;
            double cx = mouthPos.X + (cl.HasBurner ? cl.CenterDx : 0);
            double cz = mouthPos.Z + (cl.HasBurner ? cl.CenterDz : 0);
            double maxR = Math.Max(cl.WidthX, cl.DepthZ) * .5 + 3.8;
            double maxR2 = maxR * maxR;
            BlockPos best = null;
            int bestY = int.MaxValue;
            double bestD2 = double.MaxValue;
            var probe = new BlockPos(0, 0, 0, mouthPos.dimension);
            var rayProbe = new BlockPos(0, 0, 0, mouthPos.dimension);
            bool ClearLine(int tx, int ty, int tz)
            {
                double sx = cx + .5, sy = mouthPos.Y + .95, sz = cz + .5;
                double ex = tx + .5, ey = ty + .15, ez = tz + .5;
                const int steps = 8;
                for (int s = 1; s < steps; s++)
                {
                    double f = (double)s / steps;
                    int rx = (int)Math.Floor(sx + (ex - sx) * f);
                    int ry = (int)Math.Floor(sy + (ey - sy) * f);
                    int rz = (int)Math.Floor(sz + (ez - sz) * f);
                    if (rx == tx && ry == ty && rz == tz) continue;
                    rayProbe.Set(rx, ry, rz);
                    var blk = ba.GetBlock(rayProbe);
                    if (blk == null || blk.Id == 0 || blk is BlockBalloonCloth or BlockMouth or BlockBurner or BlockRigging) continue;
                    if (blk.CollisionBoxes is { Length: > 0 }) return false;
                }
                return true;
            }
            for (int dy = 1; dy <= 7; dy++)
            {
                if (bestY < int.MaxValue && dy > bestY + 1) break;
                for (int dx = x0; dx <= x1; dx++)
                    for (int dz = z0; dz <= z1; dz++)
                    {
                        probe.Set(mouthPos.X + dx, mouthPos.Y + dy, mouthPos.Z + dz);
                        if (ba.GetBlock(probe) is not BlockBalloonCloth) continue;
                        double d2 = (probe.X - cx) * (probe.X - cx) + (probe.Z - cz) * (probe.Z - cz);
                        if (d2 > maxR2) continue;
                        if (dy < bestY || (dy == bestY && d2 < bestD2))
                        {
                            if (!ClearLine(probe.X, probe.Y, probe.Z)) continue;
                            bestY = dy; bestD2 = d2; best = probe.Copy();
                        }
                    }
            }
            if (best != null) into.Enqueue(best);
        }

        /// <summary>
        /// True when any <see cref="MouthState.Full"/> mouth in <paramref name="blocks"/> has a filled overhead sewn balloon
        /// floating above it that is NOT yet connected to the hull (neither by rigging blocks nor by player-tied ropes).
        /// </summary>
        public static bool HasUnattachedOverhead(IBlockAccessor ba, IReadOnlyList<BlockPos> blocks, IReadOnlyCollection<BlockPos> alreadyTaken = null)
        {
            if (ba == null || blocks == null || blocks.Count == 0) return false;
            var taken = alreadyTaken != null ? new HashSet<BlockPos>(alreadyTaken) : new HashSet<BlockPos>(blocks);
            var q = new Queue<BlockPos>();
            for (int i = 0; i < blocks.Count; i++)
            {
                var p = blocks[i];
                if (ba.GetBlock(p) is not BlockMouth) continue;
                if (ba.GetBlockEntity(p) is not MouthEntity me || me.State != MouthState.Full) continue;
                q.Clear();
                SeedOverheadCloth(ba, p, q);
                while (q.Count > 0)
                {
                    var c = q.Dequeue();
                    if (!taken.Contains(c) && ba.GetBlock(c) is BlockBalloonCloth) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Appends any overhead open-throated sewn balloon cloth belonging to <see cref="MouthState.Full"/> mouths in <paramref name="blocks"/>.
        /// Retained as an explicit helper; normal ships require players to tie real ropes or rigging blocks to the balloon bag.
        /// </summary>
        public static bool TryAttachOverheads(IBlockAccessor ba, List<BlockPos> blocks, BlockPos origin, int maxRadius, int maxBlocks, out string error)
        {
            error = null;
            if (ba == null || blocks == null || blocks.Count == 0 || origin == null) return true;
            var owned = new HashSet<BlockPos>(blocks);
            var q = new Queue<BlockPos>();
            int initialCount = blocks.Count;
            for (int i = 0; i < initialCount; i++)
            {
                var p = blocks[i];
                if (ba.GetBlock(p) is not BlockMouth) continue;
                if (ba.GetBlockEntity(p) is not MouthEntity me || me.State != MouthState.Full) continue;
                SeedOverheadCloth(ba, p, q);
            }
            if (q.Count == 0) return true;

            var seen = new HashSet<BlockPos>(owned);
            var probe = new BlockPos(0, 0, 0, origin.dimension);
            while (q.Count > 0)
            {
                var p = q.Dequeue();
                if (!seen.Add(p)) continue;
                if (ba.GetBlock(p) is not BlockBalloonCloth) continue;
                if (Math.Abs(p.X - origin.X) > maxRadius || Math.Abs(p.Y - origin.Y) > maxRadius || Math.Abs(p.Z - origin.Z) > maxRadius)
                {
                    error = $"Too large to assemble: balloon extends beyond {maxRadius} blocks from the seed.";
                    return false;
                }
                if (blocks.Count >= maxBlocks)
                {
                    error = $"Too many blocks to assemble (limit {maxBlocks}).";
                    return false;
                }
                blocks.Add(p);
                foreach (var d in Balloons.Beside)
                {
                    probe.Set(p.X + d.X, p.Y + d.Y, p.Z + d.Z);
                    if (!seen.Contains(probe) && ba.GetBlock(probe) is BlockBalloonCloth)
                        q.Enqueue(probe.Copy());
                }
            }
            return true;
        }

        /// <summary>Lets the warm air out. All cloth hanging above this bay (and its paired bay, if any) comes back into the primary ring.</summary>
        public bool Fold(IServerPlayer by)
        {
            var owner = ClusterOwner();
            if (!ReferenceEquals(owner, this)) return owner.Fold(by);

            MouthEntity partner = null;
            if (FindPartner(out var foundPartner, out bool isPrimary, out _, out _))
            {
                if (!CanAccessBoth(by, foundPartner)) return false;
                if (!isPrimary) return foundPartner.Fold(by);
                partner = foundPartner;
            }
            else if (hasLockedPartner && IsValidOffset(partnerDx, partnerDz))
            {
                var lp = Api.World.BlockAccessor.GetBlockEntity(LockedPartnerPos) as MouthEntity;
                if (lp != null && !CanAccessBoth(by, lp)) return false;
                if (isSecondaryLocked && lp != null && lp.State == MouthState.Full) return lp.Fold(by);
                if (lp != null && lp.State == MouthState.Full && lp.hasLockedPartner && lp.Pos.X + lp.partnerDx == Pos.X && lp.Pos.Z + lp.partnerDz == Pos.Z)
                    partner = lp;
            }
            else if (!CanAccessBoth(by, null)) return false;

            var ba = Api.World.BlockAccessor;
            var found = new List<(BlockPos At, string Colour)>();
            var seenCells = new HashSet<BlockPos>();
            var next = new Queue<BlockPos>();
            SeedOverheadCloth(ba, Pos, next);
            if (partner != null) SeedOverheadCloth(ba, partner.Pos, next);

            int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue;
            int maxX = int.MinValue, maxY = int.MinValue, maxZ = int.MinValue;
            while (next.Count > 0 && found.Count < 45000)
            {
                var p = next.Dequeue();
                if (!seenCells.Add(p) || ba.GetBlock(p) is not BlockBalloonCloth b) continue;
                found.Add((p, b.Variant["colour"] ?? "plain"));
                if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
                if (p.Z < minZ) minZ = p.Z; if (p.Z > maxZ) maxZ = p.Z;
                foreach (var d in Balloons.Beside) next.Enqueue(p.AddCopy(d.X, d.Y, d.Z));
            }

            if (by != null && found.Count > 0 && AnyClaimOverlaps(minX, minY, minZ, maxX, maxY, maxZ))
            {
                for (int i = 0; i < found.Count; i++)
                    if (!Api.World.Claims.TryAccess(by, found[i].At, EnumBlockAccessFlags.BuildOrBreak))
                        return false;
            }

            var bulk = Api.World.GetBlockAccessorBulkUpdate(true, true);
            foreach (var (p, _) in found) bulk.SetBlock(0, p);
            bulk.Commit();

            var over = sewn.ToList();
            if (partner != null) { over.AddRange(partner.sewn); partner.sewn.Clear(); }
            sewn.Clear();
            foreach (var g in found.OrderBy(q => q.At.Y).GroupBy(q => q.Colour)) Sew(g.Key, g.Count());
            foreach (var (colour, n) in over) { int i = sewn.FindIndex(q => q.Colour == colour); if (i < 0) sewn.Add((colour, n)); else sewn[i] = (colour, sewn[i].Count + n); }

            InvalidateShape();
            State = MouthState.Folded;
            Filled = 0;
            ClearLockedPartner();
            Changed();
            foreach (var m in ClusterMouths()) if (!ReferenceEquals(m, this)) m.MarkDirty(true);
            if (partner != null)
            {
                partner.InvalidateShape();
                partner.State = MouthState.Folded;
                partner.Filled = 0;
                partner.ClearLockedPartner();
                partner.Changed();
                foreach (var m in partner.ClusterMouths()) if (!ReferenceEquals(m, partner)) m.MarkDirty(true);
            }
            Sound("game:sounds/effect/extinguish", 32);
            return true;
        }

        // ------------------------------------------------------------ what it looks like

        static int ComputeMeshSig(BurnerCluster cl, bool isLead)
        {
            int sig = (cl.HasBurner ? 1 : 0) | (isLead ? 2 : 0);
            sig = (sig * 397) ^ (cl.Burners?.Length ?? 0) ^ (cl.MinX * 17) ^ (cl.MinZ * 31) ^ (cl.MaxX * 67) ^ (cl.MaxZ * 131);
            return sig == int.MinValue ? 0 : sig;
        }

        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
        {
            if (Api is not ICoreClientAPI capi || Block is not BlockMouth bm || Pos == null) return false;
            var ba = Api.World.BlockAccessor;
            var cluster = BurnerCluster.Find(ba, Pos);
            var probe = new BlockPos(0, 0, 0, Pos.dimension);
            if (!cluster.HasBurner)
            {
                System.Threading.Volatile.Write(ref tesselatedMeshSig, ComputeMeshSig(cluster, false));
                return false;
            }

            bool isLead = cluster.IsRenderLead((dx, dz) =>
            {
                probe.Set(Pos.X + dx, Pos.Y, Pos.Z + dz);
                return ba.GetChunkAtBlockPos(probe) != null && ba.GetBlock(probe) is BlockMouth;
            });
            System.Threading.Volatile.Write(ref tesselatedMeshSig, ComputeMeshSig(cluster, isLead));
            if (!isLead) return true; // another mouth on the same burner cluster renders the unified rack

            var rack = MouthMesh.Build(capi, bm, cluster);
            if (rack != null && rack.VerticesCount > 0) mesher.AddMeshData(rack);
            return true;
        }

        void Watch(float dt)
        {
            var capi = Api as ICoreClientAPI;
            if (State == MouthState.Filling) { Filled = Math.Min(Filled + dt, Takes); if (Api.World.Rand.NextDouble() < .8) Flame(capi); }
            else if (sinks > 0) sinks = Math.Max(0, sinks - dt / 14);

            var cl = Cluster;
            // Detect delayed cross-chunk burner/mouth arrival on ALL mouths (including secondary bays & non-owner render leads).
            if (!Aboard && Pos != null && (meshScanTimer += dt) >= 1.0f)
            {
                meshScanTimer = 0f;
                int rendered = System.Threading.Volatile.Read(ref tesselatedMeshSig);
                if (rendered != int.MinValue)
                {
                    var ba = Api.World.BlockAccessor;
                    bool isLead = cl.HasBurner && cl.IsRenderLead((dx, dz) =>
                    {
                        scanProbe.Set(Pos.X + dx, Pos.Y, Pos.Z + dz);
                        return ba.GetChunkAtBlockPos(scanProbe) != null && ba.GetBlock(scanProbe) is BlockMouth;
                    });
                    int currentSig = ComputeMeshSig(cl, isLead);
                    if (currentSig != rendered)
                        BlockMouth.MarkNearbyDirty(ba, Pos);
                }
            }

            if (!ReferenceEquals(ClusterOwner(), this)) { Hide(); seen = -1; return; }
            bool paired = FindPartner(out var partner, out bool isPrimary, out int span, out bool pairAlongX);
            if (paired && !isPrimary) { Hide(); seen = -1; return; }

            // The finished balloon takes a moment until it is drawn. So long the cloth that has just been filled stays in its place.
            if (State == MouthState.Filling && Filled > Takes - 1.5 && !told && Shape is { } soon) { told = true; Balloons.Expect(soon.Skin.Select(c => Pos.AddCopy(c.X, c.Y, c.Z))); }
            if (linger > 0 && State == MouthState.Full)
            {
                if (stands == 0 && lastOne != null && Balloons.Drawn(lastOne))
                {
                    stands = .25;
                    BlockMouth.MarkNearbyDirty(Api.World.BlockAccessor, Pos);
                    if (partner != null) BlockMouth.MarkNearbyDirty(Api.World.BlockAccessor, partner.Pos);
                }
                linger -= dt;
                if (linger <= 0 || stands > 0 && (stands -= dt) <= 0) { linger = 0; Hide(); }
            }
            int comboVer = version ^ ((partner?.version ?? 0) * 397) ^ (span * 17) ^ (paired ? 1024 : 0) ^ (pairAlongX ? 2048 : 0)
                ^ ((partner?.Pos.GetHashCode() ?? 0) * 31) ^ (cl.WidthX * 73) ^ (cl.DepthZ * 137) ^ (cl.MinX * 251) ^ (cl.MinZ * 509);
            if (seen != comboVer)
            {
                seen = comboVer;
                if (State == MouthState.Full && shown != null && !wasFull)
                {
                    BlockMouth.MarkNearbyDirty(Api.World.BlockAccessor, Pos);
                    if (partner != null) BlockMouth.MarkNearbyDirty(Api.World.BlockAccessor, partner.Pos);
                    (linger, stands, wasFull) = (12, 0, true);
                    return;
                }
                if (State != MouthState.Full && wasFull)
                {
                    BlockMouth.MarkNearbyDirty(Api.World.BlockAccessor, Pos);
                    if (partner != null) BlockMouth.MarkNearbyDirty(Api.World.BlockAccessor, partner.Pos);
                }
                linger = 0; told = false;
                lastOne = Shape is { } e0 && e0.Skin.Count > 0 ? Pos.AddCopy(e0.Skin[0].X, e0.Skin[0].Y, e0.Skin[0].Z) : null;
                bool away = State == MouthState.Full || TotalCloth < 60 || Aboard || Shape == null;
                if (away) Hide();
                else
                {
                    bool stood = wasFull; Hide(); var e = Shape; sinks = stood ? 1 : 0;
                    shown = Atlas?.ShowBag(new ClothSpec { Texture = Texture(partner), KgPerArea = .12, Leaks = 0 }, Pos.ToVec3d().Add(.5 + e.CenterX, SewnBag.Rim, .5 + e.CenterZ), e.Rings(), e.AlongX ? 0 : GameMath.PIHALF, () => State == MouthState.Filling ? Filled / Takes : linger > 0 ? 1 : sinks, stood);
                }
                wasFull = State == MouthState.Full;
            }
        }
        string Texture(MouthEntity partner = null)
        {
            var all = ClusterMouths().SelectMany(m => m.sewn);
            if (partner != null) all = all.Concat(partner.ClusterMouths().SelectMany(m => m.sewn));
            string most = all.OrderByDescending(s => s.Count).Select(s => s.Colour).FirstOrDefault() ?? "plain";
            return "game:block/cloth/linen/" + (most == "plain" ? "normal1" : most);
        }

        void Flame(ICoreClientAPI capi)
        {
            var cl = Cluster;
            if (cl.HasBurner)
            {
                var b = cl.Burners[Api.World.Rand.Next(cl.Burners.Length)];
                var at = Pos.ToVec3d().Add(b.X, 0, b.Z);
                var p = new SimpleParticleProperties(2, 4, ColorUtil.ToRgba(210, 255, 150, 40), at.AddCopy(.35, -.3, .35), at.AddCopy(.65, .3, .65), new Vec3f(-.1f, 2.0f, -.1f), new Vec3f(.1f, 3.6f, .1f), .6f, -.08f, .15f, .45f, EnumParticleModel.Quad) { VertexFlags = 160 };
                p.SizeEvolve = new EvolvingNatFloat(EnumTransformFunction.LINEAR, -.3f);
                capi.World.SpawnParticles(p);
            }
            else
            {
                var at = Pos.ToVec3d();
                var p = new SimpleParticleProperties(2, 4, ColorUtil.ToRgba(210, 255, 150, 40), at.AddCopy(.35, -.3, .35), at.AddCopy(.65, .2, .65), new Vec3f(-.1f, 1.6f, -.1f), new Vec3f(.1f, 3f, .1f), .5f, -.08f, .15f, .45f, EnumParticleModel.Quad) { VertexFlags = 160 };
                p.SizeEvolve = new EvolvingNatFloat(EnumTransformFunction.LINEAR, -.3f);
                capi.World.SpawnParticles(p);
            }
        }

        void Hide() { shown?.Dispose(); shown = null; }
        public override void OnBlockUnloaded() { Hide(); base.OnBlockUnloaded(); }
        public override void OnBlockRemoved()
        {
            if (Api?.Side == EnumAppSide.Server && State == MouthState.Full && !Aboard && Pos != null)
            {
                var survivor = ClusterMouths()
                    .Where(m => !ReferenceEquals(m, this))
                    .OrderBy(m => m.Pos.X).ThenBy(m => m.Pos.Z)
                    .FirstOrDefault();
                if (survivor != null)
                {
                    survivor.State = MouthState.Full;
                    survivor.Filled = 0;
                    survivor.InvalidateShape();
                    if (hasLockedPartner && IsValidOffset(partnerDx, partnerDz))
                    {
                        var lp = Api.World.BlockAccessor.GetBlockEntity(LockedPartnerPos) as MouthEntity;
                        if (lp != null && lp.State == MouthState.Full && lp.hasLockedPartner && lp.Pos.X + lp.partnerDx == Pos.X && lp.Pos.Z + lp.partnerDz == Pos.Z)
                        {
                            int ndx = lp.Pos.X - survivor.Pos.X, ndz = lp.Pos.Z - survivor.Pos.Z;
                            if (IsValidOffset(ndx, ndz))
                            {
                                survivor.SetLockedPartner(lp.Pos, isSecondaryLocked);
                                lp.SetLockedPartner(survivor.Pos, lp.isSecondaryLocked);
                                lp.InvalidateShape();
                                lp.Changed();
                            }
                            else
                            {
                                survivor.ClearLockedPartner();
                                lp.ClearLockedPartner();
                                lp.InvalidateShape();
                                lp.Changed();
                            }
                        }
                    }
                    survivor.Changed();
                }
            }
            Hide();
            base.OnBlockRemoved();
        }

        public override void GetBlockInfo(IPlayer by, StringBuilder text)
        {
            string N(double v, string f = "0") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
            var owner = ClusterOwner();
            if (!ReferenceEquals(owner, this)) { owner.GetBlockInfo(by, text); return; }
            bool paired = FindPartner(out var partner, out bool isPrimary, out int span, out bool pairAlongX);
            if (paired && !isPrimary) { partner.GetBlockInfo(by, text); return; }

            int total = TotalCloth;
            if (State == MouthState.Full)
            {
                text.AppendLine(Lang.Get("horizonshulls:mouth-stands"));
                text.AppendLine(Lang.Get(ShipYard.RopeWerksActive(Api) ? "horizonshulls:mouth-tie-ropes" : "horizonshulls:mouth-tie-rigging"));
                if (paired) text.AppendLine(Lang.Get("horizonshulls:mouth-pair", span));
                if (total > 0) text.AppendLine(Lang.Get("horizonshulls:mouth-over", total));
                return;
            }
            if (paired) text.AppendLine(Lang.Get("horizonshulls:mouth-pair", span));
            text.AppendLine(Lang.Get("horizonshulls:mouth-holds", total, N(total * PerBlock)));
            if (Shape is not { } e)
            {
                if (paired)
                {
                    var cl = Cluster; var pcl = partner.Cluster;
                    text.AppendLine(Lang.Get("horizonshulls:mouth-little-two", total, SewnBag.MinClothForTwo(span, cl.WidthX, cl.DepthZ, cl.CenterDx, cl.CenterDz, pcl.WidthX, pcl.DepthZ, pcl.CenterDx, pcl.CenterDz, pairAlongX)));
                }
                else text.AppendLine(Lang.Get("horizonshulls:mouth-little", total));
                return;
            }
            var climate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues);
            double outside = climate?.Temperature ?? 15, lifts = e.Volume * Air.LiftPerCube(100, outside, Pos.Y - Api.World.SeaLevel) - e.Skin.Count * PerBlock;
            text.AppendLine(Lang.Get((Stretched || paired) ? "horizonshulls:mouth-long" : "horizonshulls:mouth-round", N(2 * e.Long), N(2 * e.Wide)));
            text.AppendLine(Lang.Get("horizonshulls:mouth-lifts", N(lifts), N(outside)));
            if (State == MouthState.Filling) text.AppendLine(Lang.Get("horizonshulls:mouth-filling", N(100 * Filled / Takes)));
        }

        public void OnTransformed(IWorldAccessor worldAccessor, ITreeAttribute tree, int degreeRotation, Dictionary<int, AssetLocation> oldBlockIdMapping, Dictionary<int, AssetLocation> oldItemIdMapping, EnumAxis? flipAxis)
        {
            if (!tree.GetBool("hasPartner")) return;
            int dx = tree.HasAttribute("partnerDx") ? tree.GetInt("partnerDx") : tree.GetInt("partnerX") - tree.GetInt("posx");
            int dz = tree.HasAttribute("partnerDz") ? tree.GetInt("partnerDz") : tree.GetInt("partnerZ") - tree.GetInt("posz");
            if (flipAxis == EnumAxis.X) dx = -dx;
            if (flipAxis == EnumAxis.Z) dz = -dz;
            int q = GameMath.Mod(degreeRotation / 90, 4);
            for (int i = 0; i < q; i++) (dx, dz) = (-dz, dx);
            tree.SetInt("partnerDx", dx);
            tree.SetInt("partnerDz", dz);
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetString("sewn", string.Join(";", sewn.Select(s => s.Colour + "=" + s.Count)));
            tree.SetBool("stretched", Stretched);
            tree.SetInt("state", (int)State);
            tree.SetDouble("filled", Filled);
            tree.SetInt("version", version);
            tree.SetBool("hasPartner", hasLockedPartner);
            if (hasLockedPartner)
            {
                tree.SetInt("partnerDx", partnerDx);
                tree.SetInt("partnerDz", partnerDz);
                tree.SetBool("isSecondary", isSecondaryLocked);
            }
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
        {
            base.FromTreeAttributes(tree, world);
            sewn.Clear();
            foreach (var s in tree.GetString("sewn", "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var q = s.Split('=');
                if (q.Length == 2 && int.TryParse(q[1], out int n) && n > 0) sewn.Add((q[0], n));
            }
            Stretched = tree.GetBool("stretched");
            State = (MouthState)GameMath.Clamp(tree.GetInt("state"), 0, 2);
            Filled = tree.GetDouble("filled");
            version = tree.GetInt("version");
            if (tree.GetBool("hasPartner"))
            {
                hasLockedPartner = true;
                if (tree.HasAttribute("partnerDx"))
                {
                    partnerDx = tree.GetInt("partnerDx");
                    partnerDz = tree.GetInt("partnerDz");
                }
                else if (Pos != null)
                {
                    partnerDx = tree.GetInt("partnerX") - Pos.X;
                    partnerDz = tree.GetInt("partnerZ") - Pos.Z;
                }
                isSecondaryLocked = tree.GetBool("isSecondary");
            }
            else
            {
                ClearLockedPartner();
            }
            InvalidateShape();
        }
    }
}
