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
using Vintagestory.GameContent;

namespace HorizonsHulls
{
    /// <summary>Hinged trailing-edge control surface role bound to a <see cref="BlockWingRoot"/>.</summary>
    public enum WingRole
    {
        Fixed = 0,
        Aileron = 1,
        Elevator = 2,
        Flap = 3,
        Elevon = 4,
        Rudder = 5
    }

    /// <summary>Stores a <see cref="BlockWingRoot"/>'s hinged control-surface role across CastOff, LayUp, and world reloads.</summary>
    public sealed class WingRootEntity : BlockEntity
    {
        public WingRole Role { get; private set; } = WingRole.Fixed;

        public static WingRole Sanitize(WingRole role, bool vertical) => vertical
            ? (role == WingRole.Rudder ? WingRole.Rudder : WingRole.Fixed)
            : (role is WingRole.Aileron or WingRole.Elevator or WingRole.Flap or WingRole.Elevon ? role : WingRole.Fixed);

        public static WingRole NextRole(WingRole current, bool vertical) => vertical
            ? (current == WingRole.Fixed ? WingRole.Rudder : WingRole.Fixed)
            : current switch
            {
                WingRole.Fixed => WingRole.Aileron,
                WingRole.Aileron => WingRole.Elevator,
                WingRole.Elevator => WingRole.Flap,
                WingRole.Flap => WingRole.Elevon,
                _ => WingRole.Fixed
            };

        public WingRole SetRole(WingRole role, bool vertical)
        {
            Role = Sanitize(role, vertical);
            MarkDirty(true);
            return Role;
        }

        public WingRole CycleRole(bool vertical) => SetRole(NextRole(Role, vertical), vertical);

        public static WingRole RoleOf(byte[] nbt, bool vertical)
        {
            if (nbt == null || nbt.Length == 0) return WingRole.Fixed;
            try
            {
                var tree = new TreeAttribute();
                tree.FromBytes(nbt);
                return Sanitize((WingRole)tree.GetInt("wingRole", 0), vertical);
            }
            catch { return WingRole.Fixed; }
        }

        public byte[] ExportNbt()
        {
            var tree = new TreeAttribute();
            ToTreeAttributes(tree);
            return tree.ToBytes();
        }

        static WingRole ClampRaw(int raw) => raw is >= (int)WingRole.Fixed and <= (int)WingRole.Rudder ? (WingRole)raw : WingRole.Fixed;

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            if (Block is BlockWingRoot wr) Role = Sanitize(Role, wr.Out.IsVertical);
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetInt("wingRole", (int)Role);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            var raw = ClampRaw(tree.GetInt("wingRole", 0));
            var wr = Block as BlockWingRoot ?? (Pos != null ? worldForResolving?.BlockAccessor?.GetBlock(Pos) as BlockWingRoot : null);
            Role = wr != null ? Sanitize(raw, wr.Out.IsVertical) : raw;
        }
    }

    /// <summary>
    /// Where a wing is fixed to a hull. Whoever builds blocks out from it, in whatever shape they like, has built a wing: it is measured strip by strip and carries what a wing of that shape carries.
    /// It knows two ways: where the ship is going, and to which side the wing stands out. Standing up or down it is a fin or a keel.
    /// Right-clicking sets a hinged trailing-edge control surface role (aileron, elevator, flap, elevon, or rudder).
    /// </summary>
    public sealed class BlockWingRoot : Block, IGridParts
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

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api) || blockSel?.Position == null) return false;
            var atlas = world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas != null && atlas.TryFindAboard(blockSel.Position, out _, out _))
            {
                if (byPlayer is IServerPlayer sp) world.Api.ModLoader.GetModSystem<ShipYard>()?.UseWingRootAboard(sp, blockSel.Position, byPlayer.Entity?.Controls.Sneak == true);
                return true;
            }
            // Ashore, let players holding a placeable block attach wing blocks onto the root without cycling the role.
            if (byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block != null) return false;
            if (world.Side != EnumAppSide.Server) return true;
            if (byPlayer != null && !world.Claims.TryAccess(byPlayer, blockSel.Position, EnumBlockAccessFlags.Use)) return false;
            var be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as WingRootEntity;
            if (be == null)
            {
                world.BlockAccessor.SpawnBlockEntity(EntityClass, blockSel.Position);
                be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as WingRootEntity;
            }
            if (be == null) return false;
            var role = be.CycleRole(Out.IsVertical);
            world.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), blockSel.Position.X + 0.5, blockSel.Position.Y + 0.5, blockSel.Position.Z + 0.5, null, true, 16);
            if (byPlayer is IServerPlayer serverPlayer)
                serverPlayer.SendIngameError("horizonshulls-wing-role", Lang.GetL(serverPlayer.LanguageCode, "horizonshulls:wing-role-set", Lang.GetL(serverPlayer.LanguageCode, "horizonshulls:wing-role-" + role.ToString().ToLowerInvariant())));
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[] { new WorldInteraction { ActionLangCode = "horizonshulls:use-wingroot", MouseButton = EnumMouseButton.Right } };
        }

        public bool ReplacesBlock => false;
        public IEnumerable<GridPart> CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            bool vertical = Out.IsVertical;
            string way = Variant["way"] ?? "right";
            float ry = Ahead.Code switch { "east" => 270, "south" => 180, "west" => 90, _ => 0 };
            var mesh = Moving.Shape(capi, this, Moving.Own("wingroot-tab"), ry, way);
            if (mesh == null) yield break;

            // Consistent right-hand hinge axis across all variants:
            // - Horizontal (left/right): Ahead.GetCW() so +angle rotates trailing edge DOWN (-Y, matching +deflect in WingShape.Push).
            // - Vertical (up/down): Moving.Up so -angle rotates trailing edge toward -Lifts (matching +deflect in WingShape.Push).
            var hingeAxis = vertical ? Moving.Up : Moving.Dir(Ahead.GetCW());
            var aft = Ahead.Opposite.Normali;
            float px = x + 0.5f + aft.X * 0.34f, py = y + 0.5f, pz = z + 0.5f + aft.Z * 0.34f;
            var axisArr = new[] { hingeAxis.X, hingeAxis.Y, hingeAxis.Z };
            Vec3i outN = Out.Normali, liftN = Lifts.Normali;

            WingRole role = WingRootEntity.RoleOf(g.Body.GetBlockEntityData(x, y, z), vertical);
            long nextPoll = 0;
            long seenVer = -1;
            double elevSign = 1.0, ailSign = 1.0, rudSign = 1.0;

            yield return new GridPart
            {
                Mesh = mesh.Translate(x, y, z),
                Hidden = role == WingRole.Fixed,
                Update = (p, body, dt) =>
                {
                    long now = capi.ElapsedMilliseconds;
                    if (now >= nextPoll)
                    {
                        nextPoll = now + 250;
                        var livePos = Live.Atlas?.LivePos(body.Id, x, y, z);
                        if (livePos != null && capi.World.BlockAccessor.GetBlockEntity(livePos) is WingRootEntity be)
                            role = WingRootEntity.Sanitize(be.Role, vertical);
                        else if (body.GetBlockEntityData(x, y, z) is { Length: > 0 } nbt)
                            role = WingRootEntity.RoleOf(nbt, vertical);
                    }
                    if (role == WingRole.Fixed) { p.Hidden = true; return; }
                    p.Hidden = false;

                    long bv = body.BlocksVersion;
                    if (bv != seenVer)
                    {
                        seenVer = bv;
                        var bow = (body.Tags.TryGetValue(Ship.BowTag, out var bowCode) ? BlockFacing.FromCode(bowCode) : null) ?? Ahead;
                        var com = body.LocalCenterOfMass;
                        double mx = x + 0.5 + outN.X * 1.5, mz = z + 0.5 + outN.Z * 1.5;
                        double bowArm = (mx - com.X) * bow.Normali.X + (mz - com.Z) * bow.Normali.Z;
                        double portX = bow.Normali.Z, portZ = -bow.Normali.X;
                        double portArm = (mx - com.X) * portX + (mz - com.Z) * portZ;
                        double liftsPort = liftN.X * portX + liftN.Z * portZ;
                        elevSign = bowArm < 0 ? -1.0 : 1.0;
                        ailSign = portArm >= 0 ? -1.0 : 1.0;
                        rudSign = (bowArm < 0 ? -1.0 : 1.0) * (liftsPort >= 0 ? 1.0 : -1.0);
                    }

                    double deflect = role switch
                    {
                        WingRole.Elevator => elevSign * body.GetSignal("elev"),
                        WingRole.Aileron => ailSign * body.GetSignal("ail"),
                        WingRole.Flap => body.GetSignal("flap"),
                        WingRole.Elevon => GameMath.Clamp(elevSign * body.GetSignal("elev") + ailSign * body.GetSignal("ail"), -0.45, 0.45),
                        WingRole.Rudder => rudSign * body.GetSignal("rudder"),
                        _ => 0
                    };
                    double angle = vertical ? -deflect : deflect;
                    Mat4f.Identity(p.Matrix);
                    Mat4f.Translate(p.Matrix, p.Matrix, px, py, pz);
                    Mat4f.Rotate(p.Matrix, p.Matrix, (float)angle, axisArr);
                    Mat4f.Translate(p.Matrix, p.Matrix, -px, -py, -pz);
                }
            };
        }

        /// <summary>The wing that is built onto it, piece by piece: everything that hangs together out from its far side, as far as a wing may reach.</summary>
        public List<(Vec3i At, BladeShape.Piece Piece)> Pieces(IBlockAccessor ba, BlockPos root, IAtlasPhysicsApi atlas)
        {
            Vec3i o = Out.Normali, f = Ahead.Normali, u = Lifts.Normali; var made = new List<(Vec3i, BladeShape.Piece)>(); var seen = new HashSet<(int, int, int)>(); var todo = new Queue<(int R, int T, int A)>(); todo.Enqueue((1, 0, 0));
            while (todo.TryDequeue(out var c))
            {
                if (c.R < 1 || c.R > Longest || Math.Abs(c.T) > Wide || Math.Abs(c.A) > Deep || !seen.Add(c)) continue; var at = new Vec3i(o.X * c.R + f.X * c.T + u.X * c.A, o.Y * c.R + f.Y * c.T + u.Y * c.A, o.Z * c.R + f.Z * c.T + u.Z * c.A); var pos = root.AddCopy(at.X, at.Y, at.Z); var b = ba.GetBlock(pos);
                if (b.Id == 0 || b is BlockWingRoot or BlockHub or BlockOnShaft or BlockLandingGear || b.GetCollisionBoxes(ba, pos) is not { Length: > 0 } boxes || atlas?.IsLandscape(b) == true) continue; var be = ba.GetBlockEntity(pos); static int Cell(float v) => Math.Clamp((int)Math.Round(v * 16), 0, 16);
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
            string L(string key, params object[] a) => Lang.Get("horizonshulls:" + key, a);
            var role = (world.BlockAccessor.GetBlockEntity(pos) as WingRootEntity)?.Role ?? WingRole.Fixed;
            text.AppendLine(L("wing-role-info", L("wing-role-" + role.ToString().ToLowerInvariant())));
            var w = looked.Wing; if (w.Strips.Count == 0) return text + L("wing-none") + "\n" + base.GetPlacedBlockInfo(world, pos, by); var mid = w.Strips[w.Strips.Count / 2]; var s = mid.Fore; const double fast = 10; bool fin = Out.IsVertical; var (lift, drag) = w.Level(fast, 1.225, fin ? 5 * GameMath.DEG2RAD : 0); string Deg(double r) { string t = (r * GameMath.RAD2DEG).ToString("0"); return t == "-0" ? "0" : t; }
            text.AppendLine(L(Out.IsVertical ? "wing-fin" : "wing-is", w.Span.ToString("0.0"), (w.Area / Math.Max(.1, w.Span)).ToString("0.0"), w.Kg.ToString("0"))); text.AppendLine(L("wing-shape", (s.Thick * 100).ToString("0"), (s.Curve * 100).ToString("0"), Deg(s.Pitch)));
            text.AppendLine(L(Out.IsVertical ? "wing-pushes" : "wing-carries", fast.ToString("0"), (lift / 9.81).ToString("0"), (drag / 9.81).ToString("0"))); if (w.Bears < 1e11) text.AppendLine(L("wing-bears", (w.Bears / 9.81).ToString("#,0"))); return text.ToString();
        }
    }

    public sealed partial class Ship
    {
        sealed class Mount
        {
            public BlockPos At;
            public BlockWingRoot Root;
            public WingShape Shape;
            public List<Vec3i> Cells;
            public WingRole Role;
            public double Wash;
            public double MeanCl;
            public double[] Rises;
            public Vec3d LocalMid;
            public double ElevSign, AilSign, RudSign;
        }
        List<Mount> wings = new(); readonly Dictionary<(BlockPos, string), (int Seen, WingShape Shape)> measured = new();
        readonly List<(int Src, int Dst, double Coeff)> mutualPairs = new();
        static readonly Vec3d UnitX = new(1, 0, 0), UnitY = new(0, 1, 0), UnitZ = new(0, 0, 1);

        /// <summary>What all wings together carry right now, in kilograms, total wing aerodynamic drag in newtons, and how many wings there are.</summary>
        public double Winged { get; private set; }
        public double WingDrag { get; private set; }
        public int WingCount => wings.Count;
        /// <summary>True when the craft carries at least one horizontal lifting wing (excluding vertical keels, tail fins, and submarine diving planes).</summary>
        public bool HasWings => !HasBallast && wings.Any(w => !w.Root.Out.IsVertical);
        public bool HasFlaps => wings.Any(w => w.Role == WingRole.Flap);
        public bool WingCraft => HasWings && !Balloon && !HasRotors;
        /// <summary>Deployed trailing-edge flaps fraction in [0..1] (0%, 50%, 100%).</summary>
        public double Flaps { get; private set; }
        public void SetFlaps(double share) { Flaps = GameMath.Clamp(double.IsFinite(share) ? share : 0, 0, 1); Body.Wake(); }
        /// <summary>Current smoothly slewed control surface deflections in radians.</summary>
        public double ElevDeflect { get; private set; }
        public double AilDeflect { get; private set; }
        public double FlapDeflect { get; private set; }
        /// <summary>Wings that broke, and at which block. The yard makes something of them.</summary>
        public readonly List<(BlockPos Root, List<Vec3i> Cells)> Broken = new();
        /// <summary>A wing creaks before it breaks.</summary>
        public Vec3d Creaking;

        /// <summary>Finds the wings after something aboard has changed. One that is as it was is not measured again.</summary>
        void Wings(List<BlockPos> roots)
        {
            wings = new(); mutualPairs.Clear(); if (api == null || roots.Count == 0) return; var ba = api.World.BlockAccessor;
            var com = Body.LocalCenterOfMass;
            Vec3i portAxis = new(Bow.Normali.Z, 0, -Bow.Normali.X);
            foreach (var at in roots)
            {
                if (atlas.LivePos(Body.Id, at.X, at.Y, at.Z) is not { } pos || ba.GetBlock(pos) is not BlockWingRoot root) continue;
                var made = root.Pieces(ba, pos, atlas);
                var h = new HashCode();
                foreach (var (p, q) in made) { h.Add(p.X); h.Add(p.Y); h.Add(p.Z); foreach (var b in q.Boxes) foreach (int n in b) h.Add(n); h.Add(q.Density); }
                int now = h.ToHashCode(); var key = (at, root.Code.Path);
                if (!measured.TryGetValue(key, out var had) || had.Seen != now) measured[key] = had = (now, root.Measure(made.Select(p => p.Piece)));
                if (had.Shape.Strips.Count == 0) continue;

                var nbt = Body.GetBlockEntityData(at.X, at.Y, at.Z);
                var role = nbt is { Length: > 0 }
                    ? WingRootEntity.RoleOf(nbt, root.Out.IsVertical)
                    : (ba.GetBlockEntity(pos) is WingRootEntity be ? WingRootEntity.Sanitize(be.Role, root.Out.IsVertical) : WingRole.Fixed);
                if (role == WingRole.Fixed && ba.GetBlockEntity(pos) is WingRootEntity liveBe && liveBe.Role != WingRole.Fixed)
                    role = WingRootEntity.Sanitize(liveBe.Role, root.Out.IsVertical);

                Vec3i o = root.Out.Normali, f = root.Ahead.Normali, u = root.Lifts.Normali;
                var mid = Middle(at);
                var w = had.Shape;
                var localMid = new Vec3d(mid.X + o.X * w.MidOut + f.X * w.MidAhead + u.X * w.MidUp, mid.Y + o.Y * w.MidOut + f.Y * w.MidAhead + u.Y * w.MidUp, mid.Z + o.Z * w.MidOut + f.Z * w.MidAhead + u.Z * w.MidUp);
                double bowArm = (localMid.X - com.X) * Bow.Normali.X + (localMid.Z - com.Z) * Bow.Normali.Z;
                double portArm = (localMid.X - com.X) * portAxis.X + (localMid.Z - com.Z) * portAxis.Z;
                double liftsPort = u.X * portAxis.X + u.Z * portAxis.Z;

                wings.Add(new Mount
                {
                    At = at,
                    Root = root,
                    Shape = w,
                    Cells = made.Select(p => p.At).ToList(),
                    Role = role,
                    Rises = new double[w.Strips.Count],
                    LocalMid = localMid,
                    ElevSign = bowArm < 0 ? -1.0 : 1.0,
                    AilSign = portArm >= 0 ? -1.0 : 1.0,
                    RudSign = (bowArm < 0 ? -1.0 : 1.0) * (liftsPort >= 0 ? 1.0 : -1.0)
                });
            }
            RebuildMutualWash();
        }

        void RebuildMutualWash()
        {
            mutualPairs.Clear();
            int n = wings.Count;
            if (n < 2) return;
            var nodes = new WingShape.WingNode[n];
            var unitWash = new double[n];
            for (int i = 0; i < n; i++)
            {
                var m = wings[i];
                Vec3i o = m.Root.Out.Normali, f = m.Root.Ahead.Normali, u = m.Root.Lifts.Normali;
                nodes[i] = new WingShape.WingNode(m.LocalMid.X, m.LocalMid.Y, m.LocalMid.Z, f.X, f.Y, f.Z, u.X, u.Y, u.Z, o.X, o.Y, o.Z, m.Shape.Span, m.Shape.Area, 0);
            }
            for (int src = 0; src < n; src++)
            {
                var orig = nodes[src];
                nodes[src] = orig with { MeanCl = 1.0 };
                WingShape.ComputeMutualWash(nodes, unitWash);
                nodes[src] = orig;
                for (int dst = 0; dst < n; dst++)
                    if (dst != src && Math.Abs(unitWash[dst]) > 1e-6)
                        mutualPairs.Add((src, dst, unitWash[dst]));
            }
        }

        /// <summary>What the air, or the water, does to every wing in this moment, including hinged control surfaces and wing-to-wing mutual wash.</summary>
        void Glide(double dt, IBlockAccessor ba)
        {
            const double MaxElev = 22 * GameMath.DEG2RAD, MaxAil = 20 * GameMath.DEG2RAD, MaxFlap = 26 * GameMath.DEG2RAD, MaxRud = 25 * GameMath.DEG2RAD;
            double wantElev = CanDive && Math.Abs(subPlaneCmd) > 1e-4 ? subPlaneCmd : GameMath.Clamp(Climb * 0.36 + Trim * 0.14, -MaxElev, MaxElev);
            double wantAil = GameMath.Clamp(Steer * MaxAil, -MaxAil, MaxAil);
            double wantFlap = Flaps * MaxFlap;
            ElevDeflect += GameMath.Clamp(wantElev - ElevDeflect, -2.8 * dt, 2.8 * dt);
            AilDeflect += GameMath.Clamp(wantAil - AilDeflect, -2.8 * dt, 2.8 * dt);
            FlapDeflect += GameMath.Clamp(wantFlap - FlapDeflect, -1.2 * dt, 1.2 * dt);

            Winged = 0; WingDrag = 0; Creaking = null;
            int nWings = wings.Count;
            if (nWings == 0 || Body.IsSleeping) return;

            Span<double> mutual = nWings <= 16 ? stackalloc double[nWings] : new double[nWings];
            if (mutualPairs.Count > 0)
            {
                for (int i = 0; i < nWings; i++) mutual[i] = 0;
                for (int k = 0; k < mutualPairs.Count; k++)
                {
                    var pair = mutualPairs[k];
                    double cl = wings[pair.Src].MeanCl;
                    if (double.IsFinite(cl) && Math.Abs(cl) >= 1e-4)
                        mutual[pair.Dst] += cl * pair.Coeff;
                }
                for (int i = 0; i < nWings; i++) mutual[i] = Math.Clamp(mutual[i], -0.35, 0.35);
            }

            // Compute body basis vectors and kinematics ONCE per ship to eliminate all per-strip Vec3d heap allocations.
            var pos = Body.Position;
            var com = Body.LocalCenterOfMass;
            var lv = Body.LinearVelocity;
            var av = Body.AngularVelocity;
            var wind = Body.Wind;
            var bx = Body.DirectionToWorld(UnitX);
            var by = Body.DirectionToWorld(UnitY);
            var bz = Body.DirectionToWorld(UnitZ);
            double fwdX = bx.X * Bow.Normali.X + bz.X * Bow.Normali.Z;
            double fwdY = bx.Y * Bow.Normali.X + bz.Y * Bow.Normali.Z;
            double fwdZ = bx.Z * Bow.Normali.X + bz.Z * Bow.Normali.Z;
            bool anySubmerged = Body.SubmergedBlocks > 0;
            double airDensity = Body.AirDensity;
            double moves = Math.Max(1, Moves);
            double sumFx = 0, sumFy = 0, sumFz = 0, sumTx = 0, sumTy = 0, sumTz = 0;
            double wingDrag = 0;

            for (int wi = 0; wi < nWings; wi++)
            {
                var m = wings[wi];
                Vec3i o = m.Root.Out.Normali, f = m.Root.Ahead.Normali, u = m.Root.Lifts.Normali;
                double ax = bx.X * f.X + by.X * f.Y + bz.X * f.Z, ay = bx.Y * f.X + by.Y * f.Y + bz.Y * f.Z, az = bx.Z * f.X + by.Z * f.Y + bz.Z * f.Z;
                double ux = bx.X * u.X + by.X * u.Y + bz.X * u.Z, uy = bx.Y * u.X + by.Y * u.Y + bz.Y * u.Z, uz = bx.Z * u.X + by.Z * u.Y + bz.Z * u.Z;
                double outX = bx.X * o.X + by.X * o.Y + bz.X * o.Z, outY = bx.Y * o.X + by.Y * o.Y + bz.Y * o.Z, outZ = bx.Z * o.X + by.Z * o.Y + bz.Z * o.Z;
                double dlx = m.At.X + 0.5 - com.X, dly = m.At.Y + 0.5 - com.Y, dlz = m.At.Z + 0.5 - com.Z;
                double orx = bx.X * dlx + by.X * dly + bz.X * dlz;
                double ory = bx.Y * dlx + by.Y * dly + bz.Y * dlz;
                double orz = bx.Z * dlx + by.Z * dly + bz.Z * dlz;
                var w = m.Shape;
                bool wet = anySubmerged && UnderWater(new Vec3d(pos.X + orx + outX * w.MidOut + ax * w.MidAhead + ux * w.MidUp, pos.Y + ory + outY * w.MidOut + ay * w.MidAhead + uy * w.MidUp, pos.Z + orz + outZ * w.MidOut + az * w.MidAhead + uz * w.MidUp), ba);
                double rho = wet ? 1000 : airDensity, lifts = 0, pushes = 0;
                double deflect = m.Role switch
                {
                    WingRole.Elevator => m.ElevSign * ElevDeflect,
                    WingRole.Aileron => m.AilSign * AilDeflect,
                    WingRole.Flap => FlapDeflect,
                    WingRole.Elevon => GameMath.Clamp(m.ElevSign * ElevDeflect + m.AilSign * AilDeflect, -0.45, 0.45),
                    WingRole.Rudder => GameMath.Clamp(m.RudSign * Rudder, -MaxRud, MaxRud),
                    _ => 0
                };
                double totalWash = m.Wash + mutual[wi];
                double wx = wet ? 0 : wind.X, wy = wet ? 0 : wind.Y, wz = wet ? 0 : wind.Z;
                double stiffBase = 3 * rho * w.Area * dt / moves;
                WingShape.PrepareDeflection(deflect, 0.28, out double aShift, out double cShift, out double extraCd);
                var strips = w.Strips;
                for (int i = 0; i < strips.Count; i++)
                {
                    var s = strips[i];
                    double rx = orx + outX * s.Out + ax * s.Ahead + ux * s.Up;
                    double ry = ory + outY * s.Out + ay * s.Ahead + uy * s.Up;
                    double rz = orz + outZ * s.Out + az * s.Ahead + uz * s.Up;
                    double vx = lv.X + (av.Y * rz - av.Z * ry) - wx;
                    double vy = lv.Y + (av.Z * rx - av.X * rz) - wy;
                    double vz = lv.Z + (av.X * ry - av.Y * rx) - wz;
                    double along = vx * ax + vy * ay + vz * az, rises = vx * ux + vy * uy + vz * uz;
                    // Water is so heavy that a large fin would throw a light hull back and forth from one step to the next. So it answers a little late, as real water does.
                    m.Rises[i] += (rises - m.Rises[i]) / (1 + stiffBase * Math.Abs(along));
                    var (x, y, cl) = WingShape.PushPrepared(s, along, m.Rises[i], totalWash, rho, aShift, cShift, extraCd);
                    lifts += cl * s.Area; pushes += y;
                    if (Math.Abs(x) + Math.Abs(y) < .5) continue;
                    double fx = ax * x + ux * y, fy = ay * x + uy * y, fz = az * x + uz * y;
                    sumFx += fx; sumFy += fy; sumFz += fz;
                    sumTx += ry * fz - rz * fy; sumTy += rz * fx - rx * fz; sumTz += rx * fy - ry * fx;
                    Winged += fy / G;
                    wingDrag -= fx * fwdX + fy * fwdY + fz * fwdZ;
                }
                double meanCl = lifts / Math.Max(.01, w.Area);
                m.MeanCl = meanCl;
                m.Wash += (w.Downwash(meanCl) - m.Wash) * Math.Min(1, 4 * dt);
                double load = Math.Abs(pushes) / w.Bears; if (load > .75) Creaking = new Vec3d(pos.X + orx, pos.Y + ory, pos.Z + orz);
                if (load >= 1) Broken.Add((m.At, m.Cells.Where(c => c.X * o.X + c.Y * o.Y + c.Z * o.Z >= Math.Max(1, w.BreaksAt)).ToList()));
            }
            WingDrag = wingDrag;
            if (sumFx != 0 || sumFy != 0 || sumFz != 0) Body.AddForce(new Vec3d(sumFx, sumFy, sumFz));
            if (sumTx != 0 || sumTy != 0 || sumTz != 0) Body.AddTorque(new Vec3d(sumTx, sumTy, sumTz));
            if (Broken.Count > 0)
            {
                wings.RemoveAll(m => Broken.Any(b => b.Root.Equals(m.At)));
                RebuildMutualWash();
            }
        }
    }
}
