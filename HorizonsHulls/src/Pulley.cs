using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AtlasCore.Api;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace HorizonsHulls
{
    /// <summary>Packet sent when a player right-clicks a pulley aboard a ship (or ashore) while holding a drive belt.</summary>
    [ProtoContract]
    public sealed class BeltClick
    {
        [ProtoMember(1)] public string Ship;
        [ProtoMember(2)] public int X;
        [ProtoMember(3)] public int Y;
        [ProtoMember(4)] public int Z;
        [ProtoMember(5)] public int Dim;
        [ProtoMember(6)] public bool Sneak;
        [ProtoMember(7)] public bool Cancel;
    }

    /// <summary>
    /// A grooved belt pulley mounted on a shaft (small radius 1, large radius 2).
    /// Two parallel co-planar pulleys linked by a leather drive belt carry engine power across an open gap up to 16 blocks,
    /// scaling speed by r_driver / r_driven (so a large pulley driving a small one turns twice as fast with half the torque).
    /// </summary>
    public sealed class BlockPulley : BlockAlong, IGridParts
    {
        public const double MaxSpan = 16.0;
        TextureAtlasPosition beltTex;

        public bool IsLarge => Code?.Path?.StartsWith("pulley-large-") == true;
        public double Radius => IsLarge ? 2.0 : 1.0;

        public static bool IsPulley(string code) => code != null && (code.StartsWith("horizonshulls:pulley-small-") || code.StartsWith("horizonshulls:pulley-large-"));
        public static double RadiusOf(string code) => code != null && code.StartsWith("horizonshulls:pulley-large-") ? 2.0 : 1.0;
        public static BlockFacing SideOf(string code) => code == null ? null : BlockFacing.FromCode(code.Substring(code.LastIndexOf('-') + 1));

        /// <summary>Thread-safe baked atlas lookup for the leather/rope belt texture (declared in pulley.json so chunk tesselation never mutates the atlas).</summary>
        internal TextureAtlasPosition BeltTex(ICoreClientAPI capi)
        {
            if (beltTex != null) return beltTex;
            if (capi == null) return null;
            if (Textures != null && Textures.TryGetValue("belt", out var t) && t?.Baked != null)
                return beltTex = capi.BlockTextureAtlas.Positions[t.Baked.TextureSubId];
            return capi.BlockTextureAtlas.UnknownTexturePosition;
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer by)
        {
            var hit = Hooked(world, pos, new[] { Side, Side.Opposite });
            int belts = (world.BlockAccessor.GetBlockEntity(pos) as BlockEntityPulley)?.LinkCount ?? 0;
            string size = Lang.Get(IsLarge ? "horizonshulls:pulley-large-size" : "horizonshulls:pulley-small-size");
            string head = Lang.Get("horizonshulls:pulley-info", size, FaceText(Side), FaceText(Side.Opposite));
            string shaft = hit.Count > 0 ? Lang.Get("horizonshulls:shaft-hooked", FacesText(hit)) : Lang.Get("horizonshulls:shaft-none");
            string beltLine = belts > 0 ? Lang.Get("horizonshulls:pulley-belts", belts) : Lang.Get("horizonshulls:pulley-nobelt");
            return head + "\n" + shaft + "\n" + beltLine;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel)
        {
            if (ShipYard.Rests(world.Api) || sel?.Position == null || by == null) return false;
            var held = by.InventoryManager?.ActiveHotbarSlot?.Itemstack;
            if (held?.Collectible is ItemBelt) return true;
            if (by.Entity?.Controls.Sneak == true && held == null)
            {
                if (world.Side == EnumAppSide.Server && by is IServerPlayer sp)
                {
                    var sys = world.Api.ModLoader.GetModSystem<BeltSystem>();
                    if (world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) && raw is IAtlasPhysicsApi atlas && atlas.TryFindAboard(sel.Position, out var body, out var cell))
                        sys?.UnlinkAt(sp, body, cell);
                    else
                        sys?.UnlinkAt(sp, null, sel.Position);
                }
                return true;
            }
            return base.OnBlockInteractStart(world, by, sel);
        }

        public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1f)
        {
            if (!ShipYard.Rests(world.Api) && world.Side == EnumAppSide.Server)
            {
                bool drop = byPlayer != null && byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative;
                var sp = drop ? byPlayer as IServerPlayer : null;
                if (world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) && raw is IAtlasPhysicsApi atlas && atlas.TryFindAboard(pos, out var body, out var cell))
                    BlockEntityPulley.BreakLinksAboard(body, cell, world, sp, dropBelts: drop);
                else
                    BlockEntityPulley.BreakLinksInWorld(world, pos, dropBelts: drop, giveTo: sp);
            }
            base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
        }

        public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
        {
            // Link cleanup only — never drop belts on programmatic SetBlock(0), CastOff, LayUp, or Creative breaks (survival refunds run in OnBlockBroken).
            if (!ShipYard.Rests(world.Api) && world.Side == EnumAppSide.Server)
            {
                if (world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) && raw is IAtlasPhysicsApi atlas && atlas.TryFindAboard(pos, out var body, out var cell))
                    BlockEntityPulley.BreakLinksAboard(body, cell, world, null, dropBelts: false);
                else
                    BlockEntityPulley.BreakLinksInWorld(world, pos, dropBelts: false);
            }
            base.OnBlockRemoved(world, pos);
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[]
            {
                new WorldInteraction { ActionLangCode = "horizonshulls:pulley-help-belt", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "horizonshulls:pulley-help-unbelt", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift", RequireFreeHand = true }
            };
        }

        bool IGridParts.ReplacesBlock => true;

        IEnumerable<GridPart> IGridParts.CreateParts(ICoreClientAPI capi, IGridView g, int x, int y, int z)
        {
            var (rx, ry) = Turned(Side);
            string shapeName = IsLarge ? "pulley-large" : "pulley-small";
            yield return new GridPart { Mesh = Moving.Shape(capi, this, Moving.Own(shapeName), ry, "base", rx)?.Translate(x, y, z) };
            yield return Moving.Turning(Moving.Shape(capi, this, Moving.Own(shapeName), ry, "turn", rx), x, y, z, Moving.Centre, Moving.Dir(Side), Moving.Angle(g, x, y, z, Side));

            if (g.Body == null) yield break;

            // Live-updating belt part: tracks in-flight belt linking/breaking via BlockEntityPulley.ClientVersion and BlocksVersion.
            long seenPv = -1, seenBv = -1, nextPoll = 0;
            ulong seenSig = 0;
            bool hasBuilt = false;
            var beltPart = new GridPart();
            beltPart.Renew = () =>
            {
                long pv = BlockEntityPulley.ClientVersion;
                long bv = g.Body.BlocksVersion;
                long now = capi.ElapsedMilliseconds;
                if (hasBuilt && pv == seenPv && bv == seenBv && now < nextPoll) return null;
                seenPv = pv; seenBv = bv; nextPoll = now + 250;

                var links = BlockEntityPulley.LiveLinks(capi, g.Body, x, y, z);
                ulong sig = 14695981039346656037UL;
                int forwardCount = 0;
                for (int i = 0; i < links.Count; i++)
                {
                    var d = links[i];
                    if (!IsForward(d)) continue;
                    string qc = g.Body.GetBlockCode(x + d.X, y + d.Y, z + d.Z);
                    if (!IsPulley(qc)) continue;
                    forwardCount++;
                    sig = (sig ^ (ulong)(uint)(d.X + 64)) * 1099511628211UL;
                    sig = (sig ^ (ulong)(uint)(d.Y + 64)) * 1099511628211UL;
                    sig = (sig ^ (ulong)(uint)(d.Z + 64)) * 1099511628211UL;
                    sig = (sig ^ (RadiusOf(qc) > 1.5 ? 2UL : 1UL)) * 1099511628211UL;
                }
                if (hasBuilt && sig == seenSig) return null;
                hasBuilt = true;
                seenSig = sig;
                if (forwardCount == 0) return new MeshData(0, 0);

                MeshData combined = null;
                var a = new Vec3d(x + .5, y + .5, z + .5);
                for (int i = 0; i < links.Count; i++)
                {
                    var d = links[i];
                    if (!IsForward(d)) continue;
                    int qx = x + d.X, qy = y + d.Y, qz = z + d.Z;
                    string qc = g.Body.GetBlockCode(qx, qy, qz);
                    if (!IsPulley(qc)) continue;
                    var seg = BuildBeltMesh(capi, this, a, new Vec3d(qx + .5, qy + .5, qz + .5), Side, Radius, RadiusOf(qc));
                    if (seg == null || seg.VerticesCount == 0) continue;
                    if (combined == null) combined = seg; else combined.AddMeshData(seg);
                }
                return combined ?? new MeshData(0, 0);
            };
            yield return beltPart;
        }

        internal static bool IsForward(Vec3i d) => d.X > 0 || (d.X == 0 && (d.Y > 0 || (d.Y == 0 && d.Z > 0)));

        /// <summary>Builds a 3D double-run leather belt mesh with proper TextureIds and tiled UVs spanning two parallel co-planar pulleys.</summary>
        internal static MeshData BuildBeltMesh(ICoreClientAPI capi, BlockPulley block, Vec3d a, Vec3d b, BlockFacing axisFace, double rA, double rB)
        {
            var span = b - a;
            double dist = span.Length();
            if (dist < .5 || dist > MaxSpan + 1) return null;
            var axis = new Vec3d(Math.Abs(axisFace.Normali.X), Math.Abs(axisFace.Normali.Y), Math.Abs(axisFace.Normali.Z));
            var dir = span * (1.0 / dist);
            // Perpendicular vector in the pulley plane (cross product of axis and span direction).
            var perp = new Vec3d(axis.Y * dir.Z - axis.Z * dir.Y, axis.Z * dir.X - axis.X * dir.Z, axis.X * dir.Y - axis.Y * dir.X);
            double plen = perp.Length();
            if (plen < 1e-4) return null;
            perp = perp * (1.0 / plen);

            double radA = rA > 1.5 ? 0.425 : 0.225;
            double radB = rB > 1.5 ? 0.425 : 0.225;
            double halfW = 0.09, halfT = 0.032;

            var tex = block?.BeltTex(capi);
            if (tex == null) return null;
            int approxSegs = Math.Max(1, (int)Math.Ceiling(dist));
            var mesh = Skin.Empty(approxSegs * 8);
            var nAxis = new Vec3f((float)axis.X, (float)axis.Y, (float)axis.Z);
            var nAxisNeg = new Vec3f((float)-axis.X, (float)-axis.Y, (float)-axis.Z);
            var pBuf = new Vec3f[4];
            var nBuf = new Vec3f[4];

            void AddRun(Vec3d p0, Vec3d p1)
            {
                var r = p1 - p0; double rl = r.Length(); if (rl < .05) return;
                var rDir = r * (1.0 / rl);
                var nOut = new Vec3d(axis.Y * rDir.Z - axis.Z * rDir.Y, axis.Z * rDir.X - axis.X * rDir.Z, axis.X * rDir.Y - axis.Y * rDir.X);
                double nl = nOut.Length(); if (nl < 1e-4) return;
                nOut = nOut * (1.0 / nl);
                var wa = axis * halfW;
                var ta = nOut * halfT;
                var nfOut = new Vec3f((float)nOut.X, (float)nOut.Y, (float)nOut.Z);
                var nfIn = new Vec3f((float)-nOut.X, (float)-nOut.Y, (float)-nOut.Z);

                int segs = Math.Max(1, (int)Math.Ceiling(rl));
                float vTile = (float)Math.Min(1.0, rl / segs);
                for (int s = 0; s < segs; s++)
                {
                    var s0 = p0 + r * (s / (double)segs);
                    var s1 = p0 + r * ((s + 1) / (double)segs);
                    var c = new[]
                    {
                        V(s0 - wa - ta), V(s0 + wa - ta), V(s0 + wa + ta), V(s0 - wa + ta),
                        V(s1 - wa - ta), V(s1 + wa - ta), V(s1 + wa + ta), V(s1 - wa + ta)
                    };
                    void Face(int i0, int i1, int i2, int i3, Vec3f norm, float uSpan)
                    {
                        pBuf[0] = c[i0]; pBuf[1] = c[i1]; pBuf[2] = c[i2]; pBuf[3] = c[i3];
                        nBuf[0] = nBuf[1] = nBuf[2] = nBuf[3] = norm;
                        Skin.Quad(mesh, pBuf, nBuf, tex, 0f, 0f, uSpan, vTile);
                    }
                    // Verified right-handed outward winding: (p1-p0) x (p2-p0) matches norm for all 4 faces.
                    Face(3, 2, 6, 7, nfOut, 0.25f);
                    Face(0, 4, 5, 1, nfIn, 0.25f);
                    Face(1, 5, 6, 2, nAxis, 0.12f);
                    Face(0, 3, 7, 4, nAxisNeg, 0.12f);
                }
            }

            static Vec3f V(Vec3d d) => new((float)d.X, (float)d.Y, (float)d.Z);
            AddRun(a + perp * radA, b + perp * radB);
            AddRun(a - perp * radA, b - perp * radB);
            return mesh;
        }
    }

    /// <summary>Persists relative belt-link offsets on a pulley block across world save/load, CastOff, and rotated LayUp.</summary>
    public sealed class BlockEntityPulley : BlockEntity, IRotatable
    {
        public const string AttrKey = "beltLinks";
        internal static event Action<Guid> BeltsChanged;
        static long clientVersion;
        /// <summary>Monotonic counter incremented whenever any client pulley BlockEntity receives changed belt links.</summary>
        public static long ClientVersion => Interlocked.Read(ref clientVersion);

        readonly object linkGate = new();
        public readonly List<Vec3i> Links = new();
        public int LinkCount { get { lock (linkGate) return Links.Count; } }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            lock (linkGate) WriteLinks(tree, Links);
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
        {
            base.FromTreeAttributes(tree, worldAccessForResolve);
            var incoming = new List<Vec3i>();
            ReadLinks(tree, incoming);
            bool changed;
            lock (linkGate)
            {
                changed = incoming.Count != Links.Count;
                if (!changed)
                {
                    for (int i = 0; i < incoming.Count; i++)
                        if (!incoming[i].Equals(Links[i])) { changed = true; break; }
                }
                if (changed)
                {
                    Links.Clear();
                    Links.AddRange(incoming);
                }
            }
            if (changed && (worldAccessForResolve?.Side == EnumAppSide.Client || Api is ICoreClientAPI))
            {
                Interlocked.Increment(ref clientVersion);
                if (Api != null && Pos != null && Pos.dimension == 0) MarkDirty(true);
            }
        }

        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
        {
            if (Api is not ICoreClientAPI capi || Block is not BlockPulley bp) return false;
            Vec3i[] snap;
            lock (linkGate) snap = Links.Count == 0 ? null : Links.ToArray();
            if (snap == null) return false;
            var ba = Api.World.BlockAccessor;
            var origin = new Vec3d(.5, .5, .5);
            for (int i = 0; i < snap.Length; i++)
            {
                var d = snap[i];
                if (!BlockPulley.IsForward(d)) continue;
                var otherPos = Pos.AddCopy(d.X, d.Y, d.Z);
                double rB = ba.GetBlock(otherPos) is BlockPulley op ? op.Radius : 1.0;
                var mesh = BlockPulley.BuildBeltMesh(capi, bp, origin, new Vec3d(d.X + .5, d.Y + .5, d.Z + .5), bp.Side, bp.Radius, rB);
                if (mesh != null && mesh.VerticesCount > 0) mesher.AddMeshData(mesh);
            }
            return false;
        }

        public void OnTransformed(IWorldAccessor worldAccessor, ITreeAttribute tree, int degreeRotation,
            Dictionary<int, AssetLocation> oldBlockIdMapping, Dictionary<int, AssetLocation> oldItemIdMapping, EnumAxis? flipAxis)
        {
            var list = new List<Vec3i>();
            ReadLinks(tree, list);
            int turns = GameMath.Mod(degreeRotation / 90, 4);
            if ((turns != 0 || flipAxis != null) && list.Count > 0)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    int x = list[i].X, y = list[i].Y, z = list[i].Z;
                    if (flipAxis == EnumAxis.X) x = -x;
                    else if (flipAxis == EnumAxis.Y) y = -y;
                    else if (flipAxis == EnumAxis.Z) z = -z;
                    for (int t = 0; t < turns; t++) (x, z) = (-z, x);
                    list[i] = new Vec3i(x, y, z);
                }
                WriteLinks(tree, list);
            }
        }

        public static void WriteLinks(ITreeAttribute tree, IReadOnlyList<Vec3i> links)
        {
            if (links == null || links.Count == 0) { tree.RemoveAttribute(AttrKey); return; }
            var arr = new int[links.Count * 3];
            for (int i = 0; i < links.Count; i++)
            {
                arr[i * 3] = links[i].X;
                arr[i * 3 + 1] = links[i].Y;
                arr[i * 3 + 2] = links[i].Z;
            }
            tree[AttrKey] = new IntArrayAttribute(arr);
        }

        public static void ReadLinks(ITreeAttribute tree, List<Vec3i> into)
        {
            into.Clear();
            if (tree?[AttrKey] is not IntArrayAttribute attr || attr.value == null) return;
            var a = attr.value;
            for (int i = 0; i + 2 < a.Length; i += 3)
                if (a[i] != 0 || a[i + 1] != 0 || a[i + 2] != 0)
                    into.Add(new Vec3i(a[i], a[i + 1], a[i + 2]));
        }

        public static List<Vec3i> LinksFromBytes(byte[] nbt)
        {
            var list = new List<Vec3i>();
            if (nbt == null || nbt.Length == 0) return list;
            try
            {
                var tree = new TreeAttribute();
                tree.FromBytes(nbt);
                ReadLinks(tree, list);
            }
            catch { }
            return list;
        }

        /// <summary>Client-side live belt links: prefers the live berth BlockEntity so in-flight belt edits appear immediately.</summary>
        public static IReadOnlyList<Vec3i> LiveLinks(ICoreClientAPI capi, ISubGridBody body, int x, int y, int z)
        {
            if (capi != null && body != null && Live.Atlas?.LivePos(body.Id, x, y, z) is { } livePos &&
                capi.World.BlockAccessor.GetBlockEntity(livePos) is BlockEntityPulley be)
            {
                lock (be.linkGate) return be.Links.ToArray();
            }
            return LinksFromBytes(body?.GetBlockEntityData(x, y, z));
        }

        static byte[] WithLinks(byte[] nbt, IReadOnlyList<Vec3i> links)
        {
            var tree = new TreeAttribute();
            if (nbt != null && nbt.Length > 0) try { tree.FromBytes(nbt); } catch { }
            WriteLinks(tree, links);
            return tree.ToBytes();
        }

        public static bool AddLink(List<Vec3i> links, Vec3i delta)
        {
            if (links.Any(v => v.X == delta.X && v.Y == delta.Y && v.Z == delta.Z)) return false;
            links.Add(delta);
            return true;
        }

        public static bool RemoveLink(List<Vec3i> links, Vec3i delta) =>
            links.RemoveAll(v => v.X == delta.X && v.Y == delta.Y && v.Z == delta.Z) > 0;

        /// <summary>Snapshots links safely for validation checks before unlinking.</summary>
        internal Vec3i[] SnapshotLinks() { lock (linkGate) return Links.ToArray(); }

        public static int BreakLinksInWorld(IWorldAccessor world, BlockPos pos, bool dropBelts, IServerPlayer giveTo = null)
        {
            var ba = world?.BlockAccessor;
            if (ba?.GetBlockEntity(pos) is not BlockEntityPulley be) return 0;
            Vec3i[] old;
            lock (be.linkGate)
            {
                if (be.Links.Count == 0) return 0;
                old = be.Links.ToArray();
                be.Links.Clear();
            }
            be.MarkDirty(true);
            int removed = 0, refunded = 0;
            foreach (var d in old)
            {
                var otherPos = pos.AddCopy(d.X, d.Y, d.Z);
                removed++;
                // Only refund belts when the partner chunk is loaded and the reciprocal link is cleared, preventing cross-chunk belt duplication.
                if (ba.GetChunkAtBlockPos(otherPos) == null) continue;
                if (ba.GetBlockEntity(otherPos) is BlockEntityPulley other)
                {
                    bool cleared;
                    lock (other.linkGate) cleared = RemoveLink(other.Links, new Vec3i(-d.X, -d.Y, -d.Z));
                    if (cleared) { other.MarkDirty(true); refunded++; }
                }
            }
            if (dropBelts && refunded > 0 && (giveTo == null || giveTo.WorldData.CurrentGameMode != EnumGameMode.Creative) && world.GetItem(new AssetLocation("horizonshulls:belt")) is { } beltItem)
            {
                var stack = new ItemStack(beltItem, refunded);
                if (giveTo == null || !giveTo.InventoryManager.TryGiveItemstack(stack, true))
                    world.SpawnItemEntity(stack, pos.ToVec3d().Add(.5, .5, .5));
            }
            return removed;
        }

        public static int BreakLinksAboard(ISubGridBody body, BlockPos cell, IWorldAccessor world, IServerPlayer giveTo = null, bool dropBelts = true)
        {
            if (body == null || cell == null) return 0;
            var links = LinksFromBytes(body.GetBlockEntityData(cell.X, cell.Y, cell.Z));
            if (links.Count == 0) return 0;
            body.SetBlockEntityData(cell.X, cell.Y, cell.Z, WithLinks(body.GetBlockEntityData(cell.X, cell.Y, cell.Z), Array.Empty<Vec3i>()));
            int removed = 0;
            foreach (var d in links)
            {
                int ox = cell.X + d.X, oy = cell.Y + d.Y, oz = cell.Z + d.Z;
                if (BlockPulley.IsPulley(body.GetBlockCode(ox, oy, oz)))
                {
                    var ol = LinksFromBytes(body.GetBlockEntityData(ox, oy, oz));
                    RemoveLink(ol, new Vec3i(-d.X, -d.Y, -d.Z));
                    body.SetBlockEntityData(ox, oy, oz, WithLinks(body.GetBlockEntityData(ox, oy, oz), ol));
                }
                removed++;
            }
            if (removed > 0) BeltsChanged?.Invoke(body.Id);
            if (dropBelts && removed > 0 && (giveTo == null || giveTo.WorldData.CurrentGameMode != EnumGameMode.Creative) && world?.GetItem(new AssetLocation("horizonshulls:belt")) is { } beltItem)
            {
                var stack = new ItemStack(beltItem, removed);
                if (giveTo == null || !giveTo.InventoryManager.TryGiveItemstack(stack, true))
                    world.SpawnItemEntity(stack, body.LocalToWorld(new Vec3d(cell.X + .5, cell.Y + .5, cell.Z + .5)));
            }
            return removed;
        }

        /// <summary>Links two pulleys aboard a moving SubGridBody directly (also usable from server tests).</summary>
        public static bool LinkAboard(ISubGridBody body, BlockPos a, BlockPos b, out string reason)
        {
            reason = null;
            if (body == null || a == null || b == null || a.Equals(b)) { reason = "belt-same"; return false; }
            string ca = body.GetBlockCode(a.X, a.Y, a.Z), cb = body.GetBlockCode(b.X, b.Y, b.Z);
            if (!BlockPulley.IsPulley(ca) || !BlockPulley.IsPulley(cb)) { reason = "belt-not-pulley"; return false; }
            var fa = BlockPulley.SideOf(ca); var fb = BlockPulley.SideOf(cb);
            if (fa == null || fb == null || fa.Axis != fb.Axis) { reason = "belt-axis"; return false; }
            int dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            int alongAxis = dx * fa.Normali.X + dy * fa.Normali.Y + dz * fa.Normali.Z;
            if (alongAxis != 0) { reason = "belt-plane"; return false; }
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dist < 0.99 || dist > BlockPulley.MaxSpan + 0.01) { reason = "belt-span"; return false; }
            if (SpanBlocked(dist, t =>
            {
                int cx = (int)Math.Floor(a.X + .5 + dx * t), cy = (int)Math.Floor(a.Y + .5 + dy * t), cz = (int)Math.Floor(a.Z + .5 + dz * t);
                if ((cx == a.X && cy == a.Y && cz == a.Z) || (cx == b.X && cy == b.Y && cz == b.Z)) return false;
                string code = body.GetBlockCode(cx, cy, cz);
                return code != null && code != "game:air" && !code.StartsWith("horizonshulls:rigging");
            })) { reason = "belt-blocked"; return false; }

            var la = LinksFromBytes(body.GetBlockEntityData(a.X, a.Y, a.Z));
            var lb = LinksFromBytes(body.GetBlockEntityData(b.X, b.Y, b.Z));
            if (!AddLink(la, new Vec3i(dx, dy, dz))) { reason = "belt-already"; return false; }
            AddLink(lb, new Vec3i(-dx, -dy, -dz));
            body.SetBlockEntityData(a.X, a.Y, a.Z, WithLinks(body.GetBlockEntityData(a.X, a.Y, a.Z), la));
            body.SetBlockEntityData(b.X, b.Y, b.Z, WithLinks(body.GetBlockEntityData(b.X, b.Y, b.Z), lb));
            BeltsChanged?.Invoke(body.Id);
            return true;
        }

        /// <summary>Links two pulleys placed in the world (also usable from server tests).</summary>
        public static bool LinkInWorld(IWorldAccessor world, BlockPos a, BlockPos b, out string reason)
        {
            reason = null;
            if (world == null || a == null || b == null || a.Equals(b) || a.dimension != b.dimension) { reason = "belt-same"; return false; }
            var ba = world.BlockAccessor;
            if (ba.GetChunkAtBlockPos(a) == null || ba.GetChunkAtBlockPos(b) == null) { reason = "belt-not-pulley"; return false; }
            if (ba.GetBlock(a) is not BlockPulley pa || ba.GetBlock(b) is not BlockPulley pb) { reason = "belt-not-pulley"; return false; }
            if (pa.Side.Axis != pb.Side.Axis) { reason = "belt-axis"; return false; }
            int dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            int alongAxis = dx * pa.Side.Normali.X + dy * pa.Side.Normali.Y + dz * pa.Side.Normali.Z;
            if (alongAxis != 0) { reason = "belt-plane"; return false; }
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dist < 0.99 || dist > BlockPulley.MaxSpan + 0.01) { reason = "belt-span"; return false; }
            var probe = new BlockPos(0, 0, 0, a.dimension);
            if (SpanBlocked(dist, t =>
            {
                int cx = (int)Math.Floor(a.X + .5 + dx * t), cy = (int)Math.Floor(a.Y + .5 + dy * t), cz = (int)Math.Floor(a.Z + .5 + dz * t);
                if ((cx == a.X && cy == a.Y && cz == a.Z) || (cx == b.X && cy == b.Y && cz == b.Z)) return false;
                probe.Set(cx, cy, cz);
                var blk = ba.GetBlock(probe, BlockLayersAccess.Solid);
                return blk != null && blk.Id != 0 && blk.GetCollisionBoxes(ba, probe) is { Length: > 0 };
            })) { reason = "belt-blocked"; return false; }

            if (ba.GetBlockEntity(a) is not BlockEntityPulley bea || ba.GetBlockEntity(b) is not BlockEntityPulley beb) { reason = "belt-not-pulley"; return false; }
            lock (bea.linkGate) { if (!AddLink(bea.Links, new Vec3i(dx, dy, dz))) { reason = "belt-already"; return false; } }
            lock (beb.linkGate) { AddLink(beb.Links, new Vec3i(-dx, -dy, -dz)); }
            bea.MarkDirty(true); beb.MarkDirty(true);
            return true;
        }

        static bool SpanBlocked(double dist, System.Func<double, bool> blockedAt)
        {
            int steps = Math.Max(4, (int)Math.Ceiling(dist * 4));
            for (int i = 1; i < steps; i++)
                if (blockedAt((double)i / steps)) return true;
            return false;
        }
    }

    /// <summary>Leather drive belt item: right-click two parallel co-planar pulleys to link them across a gap.</summary>
    public sealed class ItemBelt : Item
    {
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent by, BlockSelection sel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (ShipYard.Rests(api) || !firstEvent) return;
            if (sel == null && !by.Controls.Sneak) { base.OnHeldInteractStart(slot, by, sel, entitySel, firstEvent, ref handling); return; }
            handling = EnumHandHandling.PreventDefault;
            if (api is ICoreClientAPI)
                api.ModLoader.GetModSystem<BeltSystem>()?.Click(sel, by.Controls.Sneak);
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot) => ShipYard.Rests(api) ? base.GetHeldInteractionHelp(inSlot) : new[]
        {
            new WorldInteraction { ActionLangCode = "horizonshulls:belt-help-link", MouseButton = EnumMouseButton.Right },
            new WorldInteraction { ActionLangCode = "horizonshulls:belt-help-clear", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift" }
        }.Append(base.GetHeldInteractionHelp(inSlot));
    }

    /// <summary>Handles drive-belt linking and unlinking on land and aboard moving ships.</summary>
    public sealed class BeltSystem : ModSystem
    {
        ICoreClientAPI capi; ICoreServerAPI sapi; IClientNetworkChannel net;
        readonly Dictionary<string, (Guid? ShipId, BlockPos At, long Ms)> pending = new();

        IAtlasPhysicsApi Atlas => (capi ?? (ICoreAPI)sapi)?.ObjectCache.TryGetValue("atlasphysics.api", out var raw) == true ? raw as IAtlasPhysicsApi : null;
        static INetworkChannel Register(INetworkChannel ch) => ch.RegisterMessageType<BeltClick>();

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            var ch = (IServerNetworkChannel)Register(api.Network.RegisterChannel("horizonshulls.belt"));
            if (ShipYard.Rests(api)) return;
            ch.SetMessageHandler<BeltClick>(OnClick);
            api.Event.PlayerDisconnect += p => pending.Remove(p.PlayerUID);
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            net = (IClientNetworkChannel)Register(api.Network.RegisterChannel("horizonshulls.belt"));
        }

        public void Click(BlockSelection sel, bool sneak)
        {
            if (net == null) return;
            if (sneak) { net.SendPacket(new BeltClick { Cancel = true, Sneak = true }); return; }
            if (sel == null) return;
            if (Atlas != null && Atlas.TryFindAboard(sel.Position, out var body, out var cell))
                net.SendPacket(new BeltClick { Ship = body.Id.ToString("N"), X = cell.X, Y = cell.Y, Z = cell.Z });
            else
                net.SendPacket(new BeltClick { X = sel.Position.X, Y = sel.Position.Y, Z = sel.Position.Z, Dim = sel.Position.dimension });
        }

        void Tell(IServerPlayer p, string key, params object[] args) => p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode, "horizonshulls:" + key, args));
        void Sound(Vec3d at) => sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/ropestretch"), at.X, at.Y, at.Z, null, true, 20);

        Vec3d LocalPosAboard(IServerPlayer by, ISubGridBody body) =>
            Atlas.WhereAboard(by.Entity.EntityId, body.Id) ?? body.WorldToLocal(Atlas.PosInWorld(by.Entity).XYZ);

        internal void HandleClick(IServerPlayer by, BeltClick m) => OnClick(by, m);
        ShipYard Yard => sapi.ModLoader.GetModSystem<ShipYard>();

        void OnClick(IServerPlayer by, BeltClick m)
        {
            if (ShipYard.Rests(sapi) || by?.Entity == null || !by.Entity.Alive || m == null || Atlas == null) return;
            if (m.Cancel || m.Sneak) { pending.Remove(by.PlayerUID); return; }
            var slot = by.InventoryManager?.ActiveHotbarSlot;
            if (slot?.Itemstack?.Collectible is not ItemBelt) return;

            Guid? shipId = null;
            if (!string.IsNullOrEmpty(m.Ship))
            {
                if (!Guid.TryParse(m.Ship, out var sid)) return;
                shipId = sid;
            }

            double maxReach = by.WorldData.PickingRange + 3.5;
            BlockPos at;
            Vec3d worldAt;
            if (shipId is { } id)
            {
                var body = Atlas.GetBody(id);
                if (body == null) return;
                var cellMid = new Vec3d(m.X + .5, m.Y + .5, m.Z + .5);
                if (LocalPosAboard(by, body).DistanceTo(cellMid) > maxReach) return;
                if (!BlockPulley.IsPulley(body.GetBlockCode(m.X, m.Y, m.Z)) || !Yard.Handles(by, body)) return;
                at = new BlockPos(m.X, m.Y, m.Z, 0);
                worldAt = body.LocalToWorld(cellMid);
            }
            else
            {
                // Ashore clicks must target the main world (dim 0) and pass reach check before any chunk/block/claim lookup.
                if (m.Dim != 0) return;
                worldAt = new Vec3d(m.X + .5, m.Y + .5, m.Z + .5);
                if (worldAt.DistanceTo(Atlas.PosInWorld(by.Entity).XYZ) > maxReach) return;
                at = new BlockPos(m.X, m.Y, m.Z, 0);
                var ba = sapi.World.BlockAccessor;
                if (ba.GetChunkAtBlockPos(at) == null) return;
                if (ba.GetBlock(at) is not BlockPulley) return;
                if (!sapi.World.Claims.TryAccess(by, at, EnumBlockAccessFlags.BuildOrBreak)) return;
            }

            long now = sapi.World.ElapsedMilliseconds;
            if (!pending.TryGetValue(by.PlayerUID, out var prev) || now - prev.Ms > 30000 || prev.ShipId != shipId)
            {
                pending[by.PlayerUID] = (shipId, at, now);
                Tell(by, "belt-first");
                Sound(worldAt);
                return;
            }
            pending.Remove(by.PlayerUID);
            if (prev.At.Equals(at)) { Tell(by, "belt-same"); return; }

            bool ok; string why;
            if (shipId is { } bid && Atlas.GetBody(bid) is { } shipBody)
                ok = BlockEntityPulley.LinkAboard(shipBody, prev.At, at, out why);
            else
            {
                if (prev.At.dimension != 0 || sapi.World.BlockAccessor.GetChunkAtBlockPos(prev.At) == null) return;
                if (!sapi.World.Claims.TryAccess(by, prev.At, EnumBlockAccessFlags.BuildOrBreak)) return;
                ok = BlockEntityPulley.LinkInWorld(sapi.World, prev.At, at, out why);
            }
            if (!ok) { Tell(by, why ?? "belt-blocked"); return; }
            if (by.WorldData.CurrentGameMode != EnumGameMode.Creative) { slot.TakeOut(1); slot.MarkDirty(); }
            Sound(worldAt);
            Tell(by, "belt-linked");
        }

        public void UnlinkAt(IServerPlayer by, ISubGridBody body, BlockPos pos)
        {
            if (ShipYard.Rests(sapi) || by?.Entity == null || !by.Entity.Alive || pos == null || Atlas == null) return;
            double maxReach = by.WorldData.PickingRange + 3.5;
            if (body != null)
            {
                var cellMid = new Vec3d(pos.X + .5, pos.Y + .5, pos.Z + .5);
                if (LocalPosAboard(by, body).DistanceTo(cellMid) > maxReach || !Yard.Handles(by, body)) return;
                bool drop = by.WorldData.CurrentGameMode != EnumGameMode.Creative;
                int n = BlockEntityPulley.BreakLinksAboard(body, pos, sapi.World, drop ? by : null, dropBelts: drop);
                if (n > 0) Sound(body.LocalToWorld(cellMid));
            }
            else
            {
                if (pos.dimension != 0) return;
                var worldAt = pos.ToVec3d().Add(.5, .5, .5);
                if (worldAt.DistanceTo(Atlas.PosInWorld(by.Entity).XYZ) > maxReach) return;
                var ba = sapi.World.BlockAccessor;
                if (ba.GetChunkAtBlockPos(pos) == null) return;
                if (!sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.BuildOrBreak)) return;
                if (ba.GetBlockEntity(pos) is not BlockEntityPulley be) return;
                // Refuse unlinking if any linked partner is unloaded (prevents duplication) or inside another player's claim.
                foreach (var d in be.SnapshotLinks())
                {
                    var otherPos = pos.AddCopy(d.X, d.Y, d.Z);
                    if (ba.GetChunkAtBlockPos(otherPos) == null) return;
                    if (!sapi.World.Claims.TryAccess(by, otherPos, EnumBlockAccessFlags.BuildOrBreak)) return;
                }
                bool drop = by.WorldData.CurrentGameMode != EnumGameMode.Creative;
                int n = BlockEntityPulley.BreakLinksInWorld(sapi.World, pos, dropBelts: drop, giveTo: drop ? by : null);
                if (n > 0) Sound(worldAt);
            }
        }
    }
}
