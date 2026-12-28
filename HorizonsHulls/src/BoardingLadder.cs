using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// A ship-owned rail cleat with a rolled rope ladder (#25 Row 4).
    /// Right-click aboard a ship (or on a dock) to lower a climbable rope ladder down to the ground or haul it back up,
    /// using Atlas Core's native <see cref="IRope"/> (<see cref="RopeGrip.Ladder"/>) with zero RopeWerks dependency.
    /// </summary>
    public sealed class BlockBoardingLadder : BlockShipPart
    {
        public override bool ReplacesBlock => false;

        public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
        {
            base.OnBlockRemoved(world, pos);
            if (world.Side == EnumAppSide.Server && world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) && raw is IAtlasPhysicsApi atlas)
                BoardingLadder.StowAshore(pos, atlas);
        }
    }

    /// <summary>Server-side deployment, persistence and cleanup for native ship-owned boarding ladders.</summary>
    public static class BoardingLadder
    {
        public const string Tag = "horizonshulls.ladders";
        public const string Kind = "horizonshulls:boardingladder";
        public const double MinLength = 3.0;
        public const double MaxLength = 32.0;

        public static RopeSpec Spec => new()
        {
            Kind = Kind,
            Texture = "game:block/cloth/reedrope",
            Thickness = 0.08,
            KgPerBlock = 0.45,
            Breaks = 2.0 * 9810.0,
            Stretch = 0.04,
            Grip = RopeGrip.Ladder
        };

        /// <summary>Lowers or hauls up the boarding ladder mounted at <paramref name="cell"/> aboard <paramref name="body"/>.</summary>
        public static bool ToggleAboard(ISubGridBody body, BlockPos cell, IAtlasPhysicsApi atlas, IBlockAccessor ba, out bool deployed, out double length)
        {
            deployed = false;
            length = 0;
            if (body == null || cell == null || atlas == null) return false;

            var map = ReadTag(body);
            var key = (cell.X, cell.Y, cell.Z);
            if (map.TryGetValue(key, out var existingId))
            {
                map.Remove(key);
                if (atlas.GetRope(existingId) != null)
                {
                    atlas.RemoveRope(existingId);
                    WriteTag(body, map);
                    deployed = false;
                    return true;
                }
            }
            var orphan = atlas.Ropes.FirstOrDefault(r => r.Spec.Kind == Kind && r.A.Tie == RopeTie.Body && r.A.BodyId == body.Id && r.A.Cell != null && r.A.Cell.Equals(cell));
            if (orphan != null)
            {
                atlas.RemoveRope(orphan.Id);
                WriteTag(body, map);
                deployed = false;
                return true;
            }

            string code = body.GetBlockCode(cell.X, cell.Y, cell.Z);
            if (code == null || !code.StartsWith("horizonshulls:boardingladder-")) return false;
            var side = BlockFacing.FromCode(code.Substring("horizonshulls:boardingladder-".Length)) ?? BlockFacing.NORTH;

            // Hang just outside the rail on the block's outward face so a player can step straight onto the rungs.
            var localHook = new Vec3d(cell.X + 0.5 + side.Normali.X * 0.56, cell.Y + 0.5, cell.Z + 0.5 + side.Normali.Z * 0.56);
            var worldHook = body.LocalToWorld(localHook);
            length = MeasureDrop(ba, worldHook);
            var endA = RopeEnd.ToBody(body.Id, localHook, cell.Copy());
            endA.Facing = side.Axis == EnumAxis.Z ? 0f : GameMath.PIHALF;

            var rope = atlas.AddRope(Spec, endA, RopeEnd.Loose(), length, length);
            if (rope == null) return false;

            map[key] = rope.Id;
            WriteTag(body, map);
            deployed = true;
            return true;
        }

        /// <summary>Lowers or hauls up a boarding ladder mounted on a dock or quay block in the world.</summary>
        public static bool ToggleAshore(BlockPos pos, Block block, IAtlasPhysicsApi atlas, IBlockAccessor ba, out bool deployed, out double length)
        {
            deployed = false;
            length = 0;
            if (pos == null || block == null || atlas == null) return false;

            var existing = atlas.Ropes.FirstOrDefault(r => r.Spec.Kind == Kind && r.A.Tie == RopeTie.World && r.A.Cell != null && r.A.Cell.Equals(pos));
            if (existing != null)
            {
                atlas.RemoveRope(existing.Id);
                deployed = false;
                return true;
            }

            var side = BlockFacing.FromCode(block.Variant?["side"]) ?? BlockFacing.NORTH;
            var worldHook = new Vec3d(pos.X + 0.5 + side.Normali.X * 0.56, pos.Y + 0.5, pos.Z + 0.5 + side.Normali.Z * 0.56);
            length = MeasureDrop(ba, worldHook);
            var endA = RopeEnd.ToWorld(worldHook, pos.Copy());
            endA.Facing = side.Axis == EnumAxis.Z ? 0f : GameMath.PIHALF;

            var rope = atlas.AddRope(Spec, endA, RopeEnd.Loose(), length, length);
            if (rope == null) return false;
            deployed = true;
            return true;
        }

        public static void StowAshore(BlockPos pos, IAtlasPhysicsApi atlas)
        {
            if (pos == null || atlas == null) return;
            foreach (var r in atlas.Ropes.Where(r => r.Spec.Kind == Kind && r.A.Tie == RopeTie.World && r.A.Cell != null && r.A.Cell.Equals(pos)).ToList())
                atlas.RemoveRope(r.Id);
        }

        /// <summary>Stows any ashore-deployed boarding ladders attached to the given hull blocks before CastOff assembly.</summary>
        public static void StowAshoreOnCells(IEnumerable<BlockPos> cells, IAtlasPhysicsApi atlas)
        {
            if (cells == null || atlas == null) return;
            var set = new HashSet<BlockPos>(cells);
            foreach (var r in atlas.Ropes.Where(r => r.Spec.Kind == Kind && r.A.Tie == RopeTie.World && r.A.Cell != null && set.Contains(r.A.Cell)).ToList())
                atlas.RemoveRope(r.Id);
        }

        /// <summary>Cleans up broken or parted ship boarding-ladder segments so no unremovable loose orphans persist.</summary>
        public static void OnRopeBroke(IRope a, IRope b, IAtlasPhysicsApi atlas, IEnumerable<Ship> ships)
        {
            if (atlas == null) return;
            bool ours = a?.Spec?.Kind == Kind || b?.Spec?.Kind == Kind;
            if (!ours) return;
            if (a != null && a.Spec.Kind == Kind && atlas.GetRope(a.Id) != null) atlas.RemoveRope(a.Id);
            if (b != null && b.Spec.Kind == Kind && atlas.GetRope(b.Id) != null) atlas.RemoveRope(b.Id);
            if (ships != null)
                foreach (var s in ships) Prune(s.Body, atlas);
        }

        /// <summary>Hauls in every deployed ship boarding ladder cleanly (called on LayUp or body teardown).</summary>
        public static void StowAll(ISubGridBody body, IAtlasPhysicsApi atlas)
        {
            if (body == null || atlas == null) return;
            var map = ReadTag(body);
            foreach (var id in map.Values)
                if (atlas.GetRope(id) != null) atlas.RemoveRope(id);
            foreach (var r in atlas.Ropes.Where(r => r.Spec.Kind == Kind && r.A.Tie == RopeTie.Body && r.A.BodyId == body.Id).ToList())
                atlas.RemoveRope(r.Id);
            if (map.Count > 0) body.SetTag(Tag, null);
        }

        /// <summary>Removes any orphaned boarding ladder ropes whose cleat block was removed from the ship.</summary>
        public static void Prune(ISubGridBody body, IAtlasPhysicsApi atlas)
        {
            if (body == null || atlas == null) return;
            // Remove any untracked or loose boarding-ladder orphans attached to missing cleats or floating loose.
            foreach (var r in atlas.Ropes.Where(r => r.Spec.Kind == Kind).ToList())
            {
                if (r.A.Tie == RopeTie.Loose && r.B.Tie == RopeTie.Loose)
                {
                    atlas.RemoveRope(r.Id);
                }
                else if (r.A.Tie == RopeTie.Body && r.A.BodyId == body.Id)
                {
                    string c = r.A.Cell == null ? null : body.GetBlockCode(r.A.Cell.X, r.A.Cell.Y, r.A.Cell.Z);
                    if (c == null || !c.StartsWith("horizonshulls:boardingladder-"))
                        atlas.RemoveRope(r.Id);
                }
            }
            var map = ReadTag(body);
            if (map.Count == 0) return;
            bool changed = false;
            foreach (var kv in map.ToList())
            {
                string code = body.GetBlockCode(kv.Key.X, kv.Key.Y, kv.Key.Z);
                var rope = atlas.GetRope(kv.Value);
                if (code == null || !code.StartsWith("horizonshulls:boardingladder-"))
                {
                    if (rope != null) atlas.RemoveRope(kv.Value);
                    map.Remove(kv.Key);
                    changed = true;
                }
                else if (rope == null)
                {
                    map.Remove(kv.Key);
                    changed = true;
                }
            }
            if (changed) WriteTag(body, map);
        }

        /// <summary>Returns the deployed rope ID for a rail cleat cell aboard a ship, or null if stowed.</summary>
        public static Guid? DeployedRope(ISubGridBody body, BlockPos cell, IAtlasPhysicsApi atlas)
        {
            if (body == null || cell == null || atlas == null) return null;
            var map = ReadTag(body);
            if (map.TryGetValue((cell.X, cell.Y, cell.Z), out var id) && atlas.GetRope(id) != null) return id;
            return null;
        }

        /// <summary>Measures clear vertical drop from <paramref name="hook"/> down to ground or water surface (clamped 3..32 blocks).</summary>
        public static double MeasureDrop(IBlockAccessor ba, Vec3d hook)
        {
            if (ba == null) return 12.0;
            int x = (int)Math.Floor(hook.X), z = (int)Math.Floor(hook.Z);
            int topY = Math.Min(ba.MapSizeY - 1, (int)Math.Floor(hook.Y));
            int botY = Math.Max(1, topY - (int)Math.Ceiling(MaxLength));
            var p = new BlockPos(x, topY, z, 0);
            for (int y = topY; y >= botY; y--)
            {
                p.Y = y;
                var solid = ba.GetBlock(p, BlockLayersAccess.Solid);
                if (solid != null && solid.Id != 0 && solid.GetCollisionBoxes(ba, p) is { Length: > 0 })
                    return Math.Clamp(hook.Y - (y + 1.0) + 0.6, MinLength, MaxLength);
                var fl = ba.GetBlock(p, BlockLayersAccess.Fluid);
                if (fl != null && fl.IsLiquid())
                    return Math.Clamp(hook.Y - (y + fl.LiquidLevel / 8.0) + 0.6, MinLength, MaxLength);
            }
            return MaxLength;
        }

        static Dictionary<(int X, int Y, int Z), Guid> ReadTag(ISubGridBody body)
        {
            var res = new Dictionary<(int, int, int), Guid>();
            if (!body.Tags.TryGetValue(Tag, out var raw) || string.IsNullOrEmpty(raw)) return res;
            foreach (var entry in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = entry.Split('=');
                if (eq.Length != 2 || !Guid.TryParse(eq[1], out var id)) continue;
                var xyz = eq[0].Split(',');
                if (xyz.Length == 3
                    && int.TryParse(xyz[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                    && int.TryParse(xyz[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
                    && int.TryParse(xyz[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int z))
                    res[(x, y, z)] = id;
            }
            return res;
        }

        static void WriteTag(ISubGridBody body, Dictionary<(int X, int Y, int Z), Guid> map)
        {
            if (map.Count == 0) { body.SetTag(Tag, null); return; }
            string s = string.Join(";", map.Select(kv => FormattableString.Invariant($"{kv.Key.X},{kv.Key.Y},{kv.Key.Z}={kv.Value:N}")));
            body.SetTag(Tag, s);
        }
    }
}
