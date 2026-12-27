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
    /// <summary>The shape of a balloon that is sewn in one piece: a hose up from the burner, and on top of it a ball, or something longer. Everything is counted from the block of the mouth.</summary>
    public sealed class SewnBag
    {
        public const int Hose = 4;
        /// <summary>So high in its block the cloth hangs on the ring, which sits right on the burner.</summary>
        public const double Rim = .22;
        /// <summary>Half its length, and half its width and height.</summary>
        public double Long { get; private init; }
        public double Wide { get; private init; }
        double Middle => Hose + .5 + Wide;
        public bool AlongX { get; private init; }
        public List<Vec3i> Skin { get; } = new();
        /// <summary>All the room it takes up, skin and air.</summary>
        public IEnumerable<Vec3i> Space { get { int l = (int)Math.Ceiling(Long), w = (int)Math.Ceiling(Wide), rx = AlongX ? l : w, rz = AlongX ? w : l; for (int y = 1; y < Hose; y++) yield return new Vec3i(0, y, 0); for (int y = Hose; y <= High; y++) for (int x = -rx; x <= rx; x++) for (int z = -rz; z <= rz; z++) if (In(x, y, z)) yield return new Vec3i(x, y, z); } }
        public int Volume { get; private set; }
        public int High => (int)Math.Ceiling(Middle + Wide);

        bool In(int x, int y, int z) { double a = (AlongX ? x : z) / Long, b = (y + .5 - Middle) / Wide, c = (AlongX ? z : x) / Wide; return a * a + b * b + c * c < 1; }

        static SewnBag Of(double wide, double longer, bool alongX, bool all)
        {
            var e = new SewnBag { Wide = wide, Long = wide * longer, AlongX = alongX }; int l = (int)Math.Ceiling(e.Long), w = (int)Math.Ceiling(wide), rx = alongX ? l : w, rz = alongX ? w : l; int n = 0;
            for (int y = Hose; y <= e.High; y++) for (int x = -rx; x <= rx; x++) for (int z = -rz; z <= rz; z++)
            {
                if (!e.In(x, y, z)) continue; n++;
                if (!(e.In(x + 1, y, z) && e.In(x - 1, y, z) && e.In(x, y + 1, z) && e.In(x, y - 1, z) && e.In(x, y, z + 1) && e.In(x, y, z - 1))) e.Skin.Add(new Vec3i(x, y, z));
            }
            int low = e.Skin.Count == 0 ? Hose + 1 : e.Skin.Where(c => c.X == 0 && c.Z == 0).Select(c => c.Y).DefaultIfEmpty(Hose + 1).Min(); for (int y = 1; y < low; y++) e.Skin.Add(new Vec3i(0, y, 0)); e.Volume = n + low - 1; return e;
        }

        /// <summary>The largest one that so many blocks of cloth are enough for. Null when they are too few for anything that would lift.</summary>
        public static SewnBag From(int cloth, bool stretched, bool alongX)
        {
            double longer = stretched ? 2.2 : 1, low = 2.5, high = 40; if (cloth < 60) return null;
            for (int i = 0; i < 12; i++) { double m = (low + high) / 2; if (4 * Math.PI * m * m * longer * .95 > cloth * 1.6 || Of(m, longer, alongX, false).Skin.Count > cloth) high = m; else low = m; }
            var e = Of(low, longer, alongX, true); return e.Skin.Count <= cloth ? e : null;
        }

        /// <summary>The same as rings, for cloth that is filled: how far each reaches along, how high it is, how far across.</summary>
        public List<Vec3d> Rings()
        {
            const double up = .75 - Rim; var r = new List<Vec3d> { new(.42, 0, .42), new(.42, .9, .42), new(.42, 1.4 + up, .42), new(.42, 2.8 + up, .42), new(.5, Hose + up, .5) }; double from = Math.Asin(Math.Min(.9, 1 / Wide)); const int n = 17;
            for (int i = 0; i <= n; i++) { double t = from + (Math.PI - .03 - from) * i / n; r.Add(new Vec3d(Math.Max(.1, Long * Math.Sin(t)), Middle + up - Wide * Math.Cos(t), Math.Max(.1, Wide * Math.Sin(t)))); }
            return r;
        }
    }

    /// <summary>A ring over the burner that a whole balloon is sewn to. Cloth goes in by the stack, and the fire does the rest.</summary>
    public sealed class BlockMouth : Block
    {
        static MouthEntity At(IWorldAccessor world, BlockPos pos) => world.BlockAccessor.GetBlockEntity(pos) as MouthEntity;

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (At(world, sel.Position) is not { } mouth || !world.Claims.TryAccess(by, sel.Position, EnumBlockAccessFlags.BuildOrBreak)) return false; if (by is IServerPlayer sp) mouth.Use(sp); return true;
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by) { if (At(world, pos) is not { Cloth: > 0 } m) return base.GetPlacedBlockInfo(world, pos, by); var t = new StringBuilder(); m.GetBlockInfo(by, t); return t.ToString(); }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by)
        {
            if (At(world, sel.Position) is not { } m) return Array.Empty<WorldInteraction>(); WorldInteraction Help(string what, string key = null, bool cloth = false) => new() { ActionLangCode = "horizonshulls:mouth-help-" + what, MouseButton = EnumMouseButton.Right, HotKeyCode = key, Itemstacks = cloth ? new[] { new ItemStack(world.GetBlock(new AssetLocation("horizonshulls:balloon-plain")), 64) } : null };
            return m.State switch { MouthState.Folded when m.Cloth == 0 => new[] { Help("sew", null, true) }, MouthState.Folded => new[] { Help("sew", null, true), Help("fill"), Help("shape", "ctrl"), Help("take", "shift") }, MouthState.Filling => new[] { Help("stop") }, _ => new[] { Help("fold", "shift") } };
        }

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float share = 1) => base.GetDrops(world, pos, by, share).Concat(At(world, pos)?.Stacks() ?? Enumerable.Empty<ItemStack>()).ToArray();
    }

    public enum MouthState { Folded, Filling, Full }

    public sealed class MouthEntity : BlockEntity, IWeighs
    {
        const double Own = 8, PerBlock = .25;
        /// <summary>What was sewn in, colour by colour, in that order.</summary>
        readonly List<(string Colour, int Count)> sewn = new();
        public int Cloth => sewn.Sum(s => s.Count);
        public bool Stretched { get; private set; }
        public MouthState State { get; private set; }
        /// <summary>For how long it has been filling, in seconds.</summary>
        public double Filled { get; private set; }
        public double Kg => Own + (State == MouthState.Full ? 0 : Cloth * PerBlock);
        /// <summary>A small one takes a quarter of a minute, a very large one more than a minute.</summary>
        public double Takes => GameMath.Clamp(Cloth / 35.0, 15, 80);

        SewnBag made; (int, bool, bool) madeFor; long ticks; IDisposable shown; double sinks, linger, stands; bool told; BlockPos lastOne; int version, seen = -1; bool wasFull;
        IAtlasPhysicsApi Atlas => Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
        bool Aboard => Atlas is { } a && a.TryFindAboard(Pos, out _, out _);
        bool AlongX { get { foreach (var f in BlockFacing.HORIZONTALS) { int n = 0; for (int i = 1; i < 12 && Api.World.BlockAccessor.GetBlock(Pos.AddCopy(f.Normali.X * i, -2, f.Normali.Z * i)).Id != 0; i++) n++; if (f.Axis == EnumAxis.X && n >= 4) return true; if (f.Axis == EnumAxis.Z && n >= 4) return false; } return true; } }
        public SewnBag Shape { get { var now = (Cloth, Stretched, Cloth > 0 && Stretched && AlongX); if (made == null || madeFor != now) { madeFor = now; made = SewnBag.From(now.Item1, now.Item2, !Stretched || now.Item3); } return made; } }

        void Tell(IServerPlayer p, string key, params object[] with) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, with));
        void Sound(string name, float range = 24) => Api.World.PlaySoundAt(new AssetLocation(name), Pos.X + .5, Pos.Y + .5, Pos.Z + .5, null, true, range);
        void Changed() { version++; MarkDirty(true); }

        public override void Initialize(ICoreAPI api) { base.Initialize(api); ticks = api.Side == EnumAppSide.Server ? RegisterGameTickListener(Tick, 250) : RegisterGameTickListener(Watch, 100); }

        // ------------------------------------------------------------ what a hand does to it

        public void Use(IServerPlayer by)
        {
            if (Aboard) { Tell(by, "mouth-aboard"); return; }
            var held = by.InventoryManager.ActiveHotbarSlot; bool shift = by.Entity.Controls.ShiftKey, ctrl = by.Entity.Controls.CtrlKey;
            switch (State)
            {
                case MouthState.Folded:
                    if (held?.Itemstack?.Block is BlockBalloonCloth cloth) { Sew(by, held, cloth.Variant["colour"] ?? "plain"); return; }
                    if (Cloth == 0) { Tell(by, "mouth-empty"); return; }
                    if (shift) { Take(by); return; }
                    if (ctrl) { Stretched = !Stretched; made = null; Sound("game:sounds/block/cloth"); Changed(); return; }
                    Fill(by); return;
                case MouthState.Filling: State = MouthState.Folded; Filled = 0; Changed(); return;
                case MouthState.Full: if (shift) Fold(by); else Tell(by, "mouth-full"); return;
            }
        }

        void Sew(IServerPlayer by, ItemSlot from, string colour)
        {
            int n = from.StackSize; Sew(colour, n); if (by.WorldData.CurrentGameMode != EnumGameMode.Creative) { from.TakeOut(n); from.MarkDirty(); } Sound("game:sounds/block/cloth"); Changed();
        }
        public void Sew(string colour, int n) { if (sewn.Count > 0 && sewn[^1].Colour == colour) sewn[^1] = (colour, sewn[^1].Count + n); else sewn.Add((colour, n)); made = null; }

        void Take(IServerPlayer by)
        {
            var (colour, n) = sewn[^1]; int some = Math.Min(64, n); if (n == some) sewn.RemoveAt(sewn.Count - 1); else sewn[^1] = (colour, n - some); made = null;
            var stack = Of(colour, some); if (by.WorldData.CurrentGameMode != EnumGameMode.Creative && !by.InventoryManager.TryGiveItemstack(stack, true)) Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(.5, .5, .5)); Sound("game:sounds/block/cloth"); Changed();
        }
        ItemStack Of(string colour, int n) => new(Api.World.GetBlock(new AssetLocation("horizonshulls:balloon-" + colour)) ?? Api.World.GetBlock(new AssetLocation("horizonshulls:balloon-plain")), n);
        /// <summary>What falls out of it when it is broken. Of a balloon that stands, the cloth stands on by itself.</summary>
        public IEnumerable<ItemStack> Stacks() { if (State == MouthState.Full) yield break; foreach (var (colour, count) in sewn) for (int left = count; left > 0; left -= 64) yield return Of(colour, Math.Min(64, left)); }

        /// <summary>Lights the fire under it, if there is one, and if there is room for what will stand here.</summary>
        public bool Fill(IServerPlayer by)
        {
            var ba = Api.World.BlockAccessor; if (ba.GetBlock(Pos.DownCopy()) is not BlockBurner) { Tell(by, "mouth-no-burner"); return false; }
            if (Shape is not { } e) { Tell(by, "mouth-little", Cloth); return false; }
            if (InTheWay(e, by) is { } what) { Tell(by, "mouth-no-room", what.Block, what.Up, e.High); return false; }
            State = MouthState.Filling; Filled = 0; Sound("game:sounds/effect/extinguish"); Changed(); return true;
        }

        (string Block, int Up)? InTheWay(SewnBag e, IPlayer by)
        {
            var ba = Api.World.BlockAccessor; if (Pos.Y + e.High >= ba.MapSizeY - 1) return (Lang.Get("horizonshulls:mouth-sky"), ba.MapSizeY - Pos.Y); int k = 0;
            var p = Pos.Copy(); foreach (var c in e.Space)
            {
                p.Set(Pos.X + c.X, Pos.Y + c.Y, Pos.Z + c.Z); var b = ba.GetBlock(p); if (b.Id != 0 && b.Replaceable < 6000) return (b.GetPlacedBlockName(Api.World, p), c.Y); if (by != null && k++ % 40 == 0 && !Api.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak)) return (Lang.Get("horizonshulls:mouth-land"), c.Y);
            }
            return null;
        }

        void Tick(float dt)
        {
            if (State != MouthState.Filling) return; if (Aboard || Api.World.BlockAccessor.GetBlock(Pos.DownCopy()) is not BlockBurner || Shape is not { } e) { State = MouthState.Folded; Filled = 0; Changed(); return; }
            Filled += dt; if (Filled < Takes) return; if (InTheWay(e, null) is not null) { State = MouthState.Folded; Filled = 0; Changed(); return; } Stand(e);
        }

        /// <summary>It is full, and from now on it is a balloon like one that was built block by block.</summary>
        void Stand(SewnBag e)
        {
            var ba = Api.World.GetBlockAccessorBulkUpdate(true, true); var bands = new Queue<(string Colour, int Count)>(sewn); var (colour, left) = bands.Dequeue(); int id = Of(colour, 1).Block.Id;
            // What was sewn first stands lowest, each colour as a band round it. What is left over stays in the ring.
            foreach (var c in e.Skin.OrderBy(c => c.Y).ThenBy(c => c.X * c.X + c.Z * c.Z)) { while (left == 0 && bands.Count > 0) { (colour, left) = bands.Dequeue(); id = Of(colour, 1).Block.Id; } ba.SetBlock(id, Pos.AddCopy(c.X, c.Y, c.Z)); left--; }
            ba.Commit(); var rest = new List<(string, int)>(); if (left > 0) rest.Add((colour, left)); rest.AddRange(bands); sewn.Clear(); sewn.AddRange(rest); State = MouthState.Full; Filled = 0; Changed(); Sound("game:sounds/block/cloth", 40);
        }

        /// <summary>Lets the warm air out. All cloth that hangs together with it comes back into the ring, and what has been torn off is missing.</summary>
        public void Fold(IServerPlayer by)
        {
            var ba = Api.World.BlockAccessor; var found = new List<(BlockPos At, string Colour)>(); var seen = new HashSet<BlockPos>(); var next = new Queue<BlockPos>(); foreach (var f in BlockFacing.ALLFACES) next.Enqueue(Pos.AddCopy(f));
            while (next.Count > 0 && found.Count < 30000) { var p = next.Dequeue(); if (!seen.Add(p) || ba.GetBlock(p) is not BlockBalloonCloth b) continue; found.Add((p, b.Variant["colour"] ?? "plain")); foreach (var d in Balloons.Beside) next.Enqueue(p.AddCopy(d.X, d.Y, d.Z)); }
            var bulk = Api.World.GetBlockAccessorBulkUpdate(true, true); foreach (var (p, _) in found) bulk.SetBlock(0, p); bulk.Commit(); var over = sewn.ToList(); sewn.Clear(); foreach (var g in found.OrderBy(q => q.At.Y).GroupBy(q => q.Colour)) Sew(g.Key, g.Count()); foreach (var (colour, n) in over) { int i = sewn.FindIndex(q => q.Colour == colour); if (i < 0) sewn.Add((colour, n)); else sewn[i] = (colour, sewn[i].Count + n); }
            made = null; State = MouthState.Folded; Filled = 0; Changed(); Sound("game:sounds/effect/extinguish", 32);
        }

        // ------------------------------------------------------------ what it looks like

        void Watch(float dt)
        {
            var capi = Api as ICoreClientAPI; if (State == MouthState.Filling) { Filled = Math.Min(Filled + dt, Takes); if (Api.World.Rand.NextDouble() < .8) Flame(capi); } else if (sinks > 0) sinks = Math.Max(0, sinks - dt / 14);
            // The finished balloon takes a moment until it is drawn. So long the cloth that has just been filled stays in its place.
            if (State == MouthState.Filling && Filled > Takes - 1.5 && !told && Shape is { } soon) { told = true; Balloons.Expect(soon.Skin.Select(c => Pos.AddCopy(c.X, c.Y, c.Z))); }
            if (linger > 0 && State == MouthState.Full) { if (stands == 0 && lastOne != null && Balloons.Drawn(lastOne)) stands = .25; linger -= dt; if (linger <= 0 || stands > 0 && (stands -= dt) <= 0) { linger = 0; Hide(); } }
            if (seen != version)
            {
                seen = version; if (State == MouthState.Full && shown != null && !wasFull) { (linger, stands, wasFull) = (12, 0, true); return; } linger = 0; told = false; lastOne = Shape is { } e0 ? Pos.AddCopy(e0.Skin[0].X, e0.Skin[0].Y, e0.Skin[0].Z) : null; bool away = State == MouthState.Full || Cloth < 60 || Aboard || Shape == null; if (away) Hide(); else { bool stood = wasFull; Hide(); var e = Shape; sinks = stood ? 1 : 0; shown = Atlas?.ShowBag(new ClothSpec { Texture = Texture(), KgPerArea = .12, Leaks = 0 }, Pos.ToVec3d().Add(.5, SewnBag.Rim, .5), e.Rings(), e.AlongX ? 0 : GameMath.PIHALF, () => State == MouthState.Filling ? Filled / Takes : linger > 0 ? 1 : sinks, stood); }
                wasFull = State == MouthState.Full;
            }
        }
        string Texture() { string most = sewn.OrderByDescending(s => s.Count).First().Colour; return "game:block/cloth/linen/" + (most == "plain" ? "normal1" : most); }

        void Flame(ICoreClientAPI capi)
        {
            var at = Pos.ToVec3d(); var p = new SimpleParticleProperties(2, 4, ColorUtil.ToRgba(210, 255, 150, 40), at.AddCopy(.35, -.3, .35), at.AddCopy(.65, .2, .65), new Vec3f(-.1f, 1.6f, -.1f), new Vec3f(.1f, 3f, .1f), .5f, -.08f, .15f, .45f, EnumParticleModel.Quad) { VertexFlags = 160 }; p.SizeEvolve = new EvolvingNatFloat(EnumTransformFunction.LINEAR, -.3f); capi.World.SpawnParticles(p);
        }

        void Hide() { shown?.Dispose(); shown = null; }
        public override void OnBlockUnloaded() { Hide(); base.OnBlockUnloaded(); }
        public override void OnBlockRemoved() { Hide(); base.OnBlockRemoved(); }

        public override void GetBlockInfo(IPlayer by, StringBuilder text)
        {
            string N(double v, string f = "0") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture); if (State == MouthState.Full) { text.AppendLine(Lang.Get("horizonshulls:mouth-stands")); if (Cloth > 0) text.AppendLine(Lang.Get("horizonshulls:mouth-over", Cloth)); return; }
            text.AppendLine(Lang.Get("horizonshulls:mouth-holds", Cloth, N(Cloth * PerBlock))); if (Shape is not { } e) { text.AppendLine(Lang.Get("horizonshulls:mouth-little", Cloth)); return; }
            var climate = Api.World.BlockAccessor.GetClimateAt(Pos, EnumGetClimateMode.NowValues); double outside = climate?.Temperature ?? 15, lifts = e.Volume * Air.LiftPerCube(100, outside, Pos.Y - Api.World.SeaLevel) - e.Skin.Count * PerBlock;
            text.AppendLine(Lang.Get(Stretched ? "horizonshulls:mouth-long" : "horizonshulls:mouth-round", N(2 * e.Long), N(2 * e.Wide))); text.AppendLine(Lang.Get("horizonshulls:mouth-lifts", N(lifts), N(outside))); if (State == MouthState.Filling) text.AppendLine(Lang.Get("horizonshulls:mouth-filling", N(100 * Filled / Takes)));
        }

        public override void ToTreeAttributes(ITreeAttribute tree) { base.ToTreeAttributes(tree); tree.SetString("sewn", string.Join(";", sewn.Select(s => s.Colour + "=" + s.Count))); tree.SetBool("stretched", Stretched); tree.SetInt("state", (int)State); tree.SetDouble("filled", Filled); tree.SetInt("version", version); }
        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
        {
            base.FromTreeAttributes(tree, world); sewn.Clear(); foreach (var s in tree.GetString("sewn", "").Split(';', StringSplitOptions.RemoveEmptyEntries)) { var q = s.Split('='); if (q.Length == 2 && int.TryParse(q[1], out int n) && n > 0) sewn.Add((q[0], n)); }
            Stretched = tree.GetBool("stretched"); State = (MouthState)GameMath.Clamp(tree.GetInt("state"), 0, 2); Filled = tree.GetDouble("filled"); version = tree.GetInt("version"); made = null;
        }
    }
}
