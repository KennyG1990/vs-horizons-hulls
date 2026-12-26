using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HorizonsHulls
{
    /// <summary>
    /// Where a wing is fixed to a hull. Whoever builds blocks out from it, in whatever shape they like, has built a wing: it is measured strip by strip and carries what a wing of that shape carries.
    /// It knows two ways: where the ship is going, and to which side the wing stands out. Standing up or down it is a fin or a keel.
    /// </summary>
    public sealed class BlockWingRoot : Block
    {
        public const int Longest = 16, Wide = 3, Deep = 1;
        public BlockFacing Ahead => BlockFacing.FromCode(Variant["ahead"]) ?? BlockFacing.NORTH;
        public BlockFacing Out => Variant["way"] switch { "left" => Ahead.GetCCW(), "up" => BlockFacing.UP, "down" => BlockFacing.DOWN, _ => Ahead.GetCW() };
        /// <summary>The side it lifts to when its leading edge stands higher.</summary>
        public BlockFacing Lifts => Out.IsVertical ? Ahead.GetCW() : BlockFacing.UP;

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false; var look = by?.Entity?.Pos.GetViewVector() ?? new Vec3f(0, 0, -1); double Along(BlockFacing f) => f.Normali.X * look.X + f.Normali.Z * look.Z;
            var ahead = BlockFacing.HORIZONTALS.Where(h => sel.Face.IsVertical || h.Axis != sel.Face.Axis).OrderByDescending(Along).First(); string way = sel.Face.IsVertical ? sel.Face.Code : sel.Face == ahead.GetCW() ? "right" : "left";
            if (world.GetBlock(CodeWithVariants(new[] { "ahead", "way" }, new[] { ahead.Code, way })) is not { } b) { failure = "__ignore__"; return false; } world.BlockAccessor.SetBlock(b.Id, sel.Position, stack); return true;
        }
        public override AssetLocation GetRotatedBlockCode(int angle) => CodeWithVariant("ahead", BlockAlong.Swung(Ahead, GameMath.Mod(angle / 90, 4)).Code);
        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) => new[] { OnPickBlock(world, pos) };
        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariants(new[] { "ahead", "way" }, new[] { "north", "right" })) ?? this);

        /// <summary>The wing that is built onto it, piece by piece: everything that hangs together out from its far side, as far as a wing may reach.</summary>
        public List<(Vec3i At, BladeShape.Piece Piece)> Pieces(IBlockAccessor ba, BlockPos root, IAtlasPhysicsApi atlas)
        {
            Vec3i o = Out.Normali, f = Ahead.Normali, u = Lifts.Normali; var made = new List<(Vec3i, BladeShape.Piece)>(); var seen = new HashSet<(int, int, int)>(); var todo = new Queue<(int R, int T, int A)>(); todo.Enqueue((1, 0, 0));
            while (todo.TryDequeue(out var c))
            {
                if (c.R < 1 || c.R > Longest || Math.Abs(c.T) > Wide || Math.Abs(c.A) > Deep || !seen.Add(c)) continue; var at = new Vec3i(o.X * c.R + f.X * c.T + u.X * c.A, o.Y * c.R + f.Y * c.T + u.Y * c.A, o.Z * c.R + f.Z * c.T + u.Z * c.A); var pos = root.AddCopy(at.X, at.Y, at.Z); var b = ba.GetBlock(pos);
                if (b.Id == 0 || b is BlockWingRoot or BlockHub or BlockOnShaft || b.GetCollisionBoxes(ba, pos) is not { Length: > 0 } boxes || atlas?.IsLandscape(b) == true) continue; var be = ba.GetBlockEntity(pos); static int Cell(float v) => Math.Clamp((int)Math.Round(v * 16), 0, 16);
                var cut = boxes.Select(q => new[] { Cell(q.X1), Cell(q.Y1), Cell(q.Z1), Cell(q.X2), Cell(q.Y2), Cell(q.Z2) }).ToArray(); double v = cut.Sum(q => (q[3] - q[0]) * (q[4] - q[1]) * (q[5] - q[2]) / 4096.0), kg = Weights.Of(be) ?? Weights.Of(b, boxes);
                made.Add((at, new(at.X, at.Y, at.Z, cut, kg / Math.Max(1e-6, v), Weights.Strength(be) ?? Matter.Strength(b)))); foreach (var (dr, dt, da) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) }) todo.Enqueue((c.R + dr, c.T + dt, c.A + da));
            }
            return made;
        }

        public WingShape Measure(IEnumerable<BladeShape.Piece> pieces) { static (int, int, int) N(BlockFacing f) => (f.Normali.X, f.Normali.Y, f.Normali.Z); return WingShape.Measure(pieces.ToList(), N(Out), N(Ahead), N(Lifts)); }

        // One wing is looked at at a time, and it is measured again when it may have changed.
        static (BlockPos At, long When, WingShape Wing) looked;
        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var text = new StringBuilder(); long now = world.ElapsedMilliseconds; if (looked.At == null || !looked.At.Equals(pos) || now - looked.When > 1500 || now < looked.When) looked = (pos.Copy(), now, Measure(Pieces(world.BlockAccessor, pos, world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null).Select(p => p.Piece)));
            string L(string key, params object[] a) => Lang.Get("horizonshulls:" + key, a); var w = looked.Wing; if (w.Strips.Count == 0) return L("wing-none") + "\n" + base.GetPlacedBlockInfo(world, pos, by); var mid = w.Strips[w.Strips.Count / 2]; var s = mid.Fore; const double fast = 10; bool fin = Out.IsVertical; var (lift, drag) = w.Level(fast, 1.225, fin ? 5 * GameMath.DEG2RAD : 0); string Deg(double r) { string t = (r * GameMath.RAD2DEG).ToString("0"); return t == "-0" ? "0" : t; }
            text.AppendLine(L(Out.IsVertical ? "wing-fin" : "wing-is", w.Span.ToString("0.0"), (w.Area / Math.Max(.1, w.Span)).ToString("0.0"), w.Kg.ToString("0"))); text.AppendLine(L("wing-shape", (s.Thick * 100).ToString("0"), (s.Curve * 100).ToString("0"), Deg(s.Pitch)));
            text.AppendLine(L(Out.IsVertical ? "wing-pushes" : "wing-carries", fast.ToString("0"), (lift / 9.81).ToString("0"), (drag / 9.81).ToString("0"))); if (w.Bears < 1e11) text.AppendLine(L("wing-bears", (w.Bears / 9.81).ToString("#,0"))); return text.ToString();
        }
    }

    public sealed partial class Ship
    {
        sealed class Mount { public BlockPos At; public BlockWingRoot Root; public WingShape Shape; public List<Vec3i> Cells; public double Wash; public double[] Rises; public bool Creaks; }
        List<Mount> wings = new(); readonly Dictionary<(BlockPos, string), (int Seen, WingShape Shape)> measured = new();
        /// <summary>What all wings together carry right now, in kilograms, and how many there are.</summary>
        public double Winged { get; private set; }
        public int WingCount => wings.Count;
        /// <summary>Wings that broke, and at which block. The yard makes something of them.</summary>
        public readonly List<(BlockPos Root, List<Vec3i> Cells)> Broken = new();
        /// <summary>A wing creaks before it breaks.</summary>
        public Vec3d Creaking;

        /// <summary>Finds the wings after something aboard has changed. One that is as it was is not measured again.</summary>
        void Wings(List<BlockPos> roots)
        {
            wings = new(); if (api == null || roots.Count == 0) return; var ba = api.World.BlockAccessor;
            foreach (var at in roots)
            {
                if (atlas.LivePos(Body.Id, at.X, at.Y, at.Z) is not { } pos || ba.GetBlock(pos) is not BlockWingRoot root) continue; var made = root.Pieces(ba, pos, atlas); var h = new HashCode(); foreach (var (p, q) in made) { h.Add(p.X); h.Add(p.Y); h.Add(p.Z); foreach (var b in q.Boxes) foreach (int n in b) h.Add(n); h.Add(q.Density); } int now = h.ToHashCode(); var key = (at, root.Code.Path);
                if (!measured.TryGetValue(key, out var had) || had.Seen != now) measured[key] = had = (now, root.Measure(made.Select(p => p.Piece))); if (had.Shape.Strips.Count > 0) wings.Add(new Mount { At = at, Root = root, Shape = had.Shape, Cells = made.Select(p => p.At).ToList(), Rises = new double[had.Shape.Strips.Count] });
            }
        }

        /// <summary>What the air, or the water, does to every wing in this moment.</summary>
        void Glide(double dt, IBlockAccessor ba)
        {
            Winged = 0; Creaking = null; if (wings.Count == 0 || Body.IsSleeping) return;
            foreach (var m in wings)
            {
                Vec3i o = m.Root.Out.Normali, f = m.Root.Ahead.Normali, u = m.Root.Lifts.Normali; var ahead = Body.DirectionToWorld(new Vec3d(f.X, f.Y, f.Z)); var up = Body.DirectionToWorld(new Vec3d(u.X, u.Y, u.Z)); var mid = Middle(m.At); var w = m.Shape;
                Vec3d Local(double r, double t, double a) => new(mid.X + o.X * r + f.X * t + u.X * a, mid.Y + o.Y * r + f.Y * t + u.Y * a, mid.Z + o.Z * r + f.Z * t + u.Z * a); bool wet = UnderWater(Body.LocalToWorld(Local(w.MidOut, w.MidAhead, w.MidUp)), ba); double rho = wet ? 1000 : Body.AirDensity, lifts = 0, pushes = 0;
                for (int i = 0; i < w.Strips.Count; i++)
                {
                    var s = w.Strips[i]; var p = Body.LocalToWorld(Local(s.Out, s.Ahead, s.Up)); var v = Body.VelocityAt(p) - (wet ? new Vec3d() : Body.Wind); double along = v.X * ahead.X + v.Y * ahead.Y + v.Z * ahead.Z, rises = v.X * up.X + v.Y * up.Y + v.Z * up.Z;
                    // Water is so heavy that a large fin would throw a light hull back and forth from one step to the next. So it answers a little late, as real water does.
                    double stiff = 3 * rho * Math.Abs(along) * w.Area * dt / Math.Max(1, Moves); m.Rises[i] += (rises - m.Rises[i]) / (1 + stiff); var (x, y, cl) = WingShape.Push(s, along, m.Rises[i], m.Wash, rho); lifts += cl * s.Area; pushes += y; if (Math.Abs(x) + Math.Abs(y) < .5) continue;
                    var force = ahead * x + up * y; Body.AddForce(force, p); Winged += force.Y / G;
                }
                m.Wash += (w.Downwash(lifts / Math.Max(.01, w.Area)) - m.Wash) * Math.Min(1, 4 * dt); double load = Math.Abs(pushes) / w.Bears; if (load > .75) Creaking = Body.LocalToWorld(mid);
                if (load >= 1) Broken.Add((m.At, m.Cells.Where(c => c.X * o.X + c.Y * o.Y + c.Z * o.Z >= Math.Max(1, w.BreaksAt)).ToList()));
            }
            if (Broken.Count > 0) wings.RemoveAll(m => Broken.Any(b => b.Root.Equals(m.At)));
        }
    }
}
