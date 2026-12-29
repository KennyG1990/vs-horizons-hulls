using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls.Overview
{
    /// <summary>Finds everything that weighs on a ship or holds it up. One way in for a ship under way, one for blocks that are not a ship yet.</summary>
    public static class Gather
    {
        public const int Reach = 64;            // as far as a hull may stretch from its capstan

        // ------------------------------------------------------------ under way

        public static Balance Of(IAtlasPhysicsApi atlas, Ship ship)
        {
            var hull = ship.Body; var t = new Tackle(); var number = new Dictionary<Guid, int> { [hull.Id] = -1 }; var ropes = atlas.Ropes;
            foreach (var b in ship.Balloons) { number[b.Id] = t.Parts.Count; t.Parts.Add(new RigPart(b, hull)); } t.Balloons = t.Parts.Count;
            // What hangs from her: free, and from nothing else, it weighs what it weighs, however it swings. Resting on something it counts with what it really pulls.
            static bool Leads(RopeEnd e, Guid to) => e.Tie == RopeTie.Body && e.BodyId == to;
            // Hoist ropes leading from the hull to a free end that may carry a lifting hook with sling legs.
            var hullHooks = new Dictionary<(Guid RopeId, bool EndB), (IRope Parent, RopeEnd HullEnd)>();
            foreach (var r in ropes)
            {
                if (Leads(r.A, hull.Id) && r.B.Tie == RopeTie.Loose) hullHooks[(r.Id, true)] = (r, r.A);
                else if (Leads(r.B, hull.Id) && r.A.Tie == RopeTie.Loose) hullHooks[(r.Id, false)] = (r, r.B);
            }
            bool LeadsHullOrHook(RopeEnd e, out (IRope Parent, RopeEnd HullEnd) hook)
            {
                hook = default;
                if (Leads(e, hull.Id)) return true;
                return e.Tie == RopeTie.Hook && hullHooks.TryGetValue((e.HookRopeId, e.HookEndB), out hook);
            }
            // Direct-slung bodies (tied directly to the hull or a hull-mounted BlockHook).
            foreach (var r in ropes) foreach (var (here, there) in new[] { (r.A, r.B), (r.B, r.A) })
            {
                if (!Leads(here, hull.Id) || there.Tie != RopeTie.Body || number.ContainsKey(there.BodyId) || atlas.GetBody(there.BodyId) is not { IsAnchored: false, OnGround: false, SubmergedBlocks: <= 0 } other || other.Bags.Count > 0) continue;
                if (ropes.Any(q => Leads(q.A, other.Id) && q.B.Tie != RopeTie.Loose && !Leads(q.B, hull.Id) || Leads(q.B, other.Id) && q.A.Tie != RopeTie.Loose && !Leads(q.A, hull.Id))) continue;
                number[other.Id] = t.Parts.Count; t.Parts.Add(new RigPart(other, hull));
                foreach (var (kg, local) in atlas.RidersOn(other.Id)) t.Loads.Add((kg, t.Parts[number[other.Id]].Into(local)));
            }
            // Hook-slung bodies (hanging via 1..4 sling ropes from a hoist rope's lifting hook below the hull).
            var accountedHoists = new HashSet<Guid>();
            var accountedSlings = new HashSet<Guid>();
            var hookBodies = new HashSet<Guid>();
            foreach (var r in ropes) foreach (var (here, there) in new[] { (r.A, r.B), (r.B, r.A) })
            {
                if (here.Tie != RopeTie.Hook || !hullHooks.TryGetValue((here.HookRopeId, here.HookEndB), out var hk)) continue;
                if (there.Tie != RopeTie.Body || number.ContainsKey(there.BodyId) || hookBodies.Contains(there.BodyId)) continue;
                if (atlas.GetBody(there.BodyId) is not { IsAnchored: false, OnGround: false, SubmergedBlocks: <= 0 } other || other.Bags.Count > 0) continue;
                // Only count full static weight when every non-loose rope on the load leads back to this hull / its hooks.
                if (ropes.Any(q => (Leads(q.A, other.Id) && q.B.Tie != RopeTie.Loose && !LeadsHullOrHook(q.B, out _)) || (Leads(q.B, other.Id) && q.A.Tie != RopeTie.Loose && !LeadsHullOrHook(q.A, out _)))) continue;
                hookBodies.Add(other.Id);
                double loadKg = other.Mass + atlas.RidersOn(other.Id).Sum(x => x.Kg);
                var atHull = hk.HullEnd.At;
                t.Loads.Add((loadKg, atHull));
                if (accountedHoists.Add(hk.Parent.Id))
                    t.Loads.Add((hk.Parent.Length * hk.Parent.Spec.KgPerBlock + 25.0, atHull));
                foreach (var q in ropes)
                {
                    if ((Leads(q.A, other.Id) && LeadsHullOrHook(q.B, out var hk2)) || (Leads(q.B, other.Id) && LeadsHullOrHook(q.A, out hk2)))
                    {
                        var qAt = hk2.Parent != null ? hk2.HullEnd.At : (Leads(q.A, hull.Id) ? q.A.At : q.B.At);
                        if (accountedSlings.Add(q.Id)) t.Loads.Add((q.Length * q.Spec.KgPerBlock, qAt));
                        if (hk2.Parent != null && accountedHoists.Add(hk2.Parent.Id))
                            t.Loads.Add((hk2.Parent.Length * hk2.Parent.Spec.KgPerBlock + 25.0, hk2.HullEnd.At));
                    }
                }
            }
            Vec3d In(RopeEnd e, int n) => n < 0 ? e.At : t.Parts[n].Into(e.At);
            foreach (var r in ropes)
            {
                if (accountedHoists.Contains(r.Id) || accountedSlings.Contains(r.Id)) continue;
                int Of(RopeEnd e) => e.Tie == RopeTie.Body && number.TryGetValue(e.BodyId, out int n) ? n : -2; int a = Of(r.A), b = Of(r.B); double half = r.Length * r.Spec.KgPerBlock * .5;
                if (a >= -1 && b >= -1) { t.Loads.Add((half, In(r.A, a))); t.Loads.Add((half, In(r.B, b))); if (a != b) t.Ropes.Add(new RigRope { A = a, B = b, AtA = r.A.At, AtB = r.B.At, Length = r.Length, Spec = r.Spec }); continue; }        // each end carries half of the rope itself
                if (a < -1 && b < -1) continue; var (own, far, n, end) = a >= -1 ? (r.A, r.B, a, 0.0) : (r.B, r.A, b, 1.0);
                if (far.Tie == RopeTie.World || far.Tie == RopeTie.Body && atlas.GetBody(far.BodyId) is { IsAnchored: true }) t.Moored = true; else if (Down(r, end) is > .5 and var kg) t.Loads.Add((kg, In(own, n)));
            }
            foreach (var (kg, local) in atlas.RidersOn(hull.Id)) t.Loads.Add((kg, local));
            return new Balance(hull, ship.Bow, t, ship.Flying, ship.Carrying.Select(c => (c.Kg, Middle(c.At))).ToList());
        }

        static Vec3d Middle(BlockPos p) => new(p.X + .5, p.Y + .5, p.Z + .5);

        /// <summary>What a rope pulls straight down with at this end, in kilograms.</summary>
        static double Down(IRope r, double end)
        {
            var knot = r.PointAt(end * r.Length); var next = r.PointAt(end > 0 ? r.Length - Math.Min(.5, r.Length) : Math.Min(.5, r.Length)); double len = knot.DistanceTo(next); return len < .01 ? 0 : Math.Max(0, r.Tension / Air.Gravity * (knot.Y - next.Y) / len);
        }

        // ------------------------------------------------------------ still blocks

        /// <summary>A build as it stands in the world, noted down. Everything in it is its own: the sums may be done on any thread.</summary>
        public sealed class Build
        {
            /// <summary>The place of its cell 0 0 0.</summary>
            public BlockPos Origin, Capstan; public BlockFacing Bow = BlockFacing.EAST;
            public List<BlockPos> Blocks; internal Blueprint Hull; internal readonly List<(Blueprint Print, List<BlockPos> Blocks, Vec3d From)> Balloons = new(); internal readonly Tackle Tackle = new(); internal double Sea; internal List<(double Kg, Vec3d At)> Rotors; internal HeliLayout HeliLayout; internal double HeliTorqueImbalance;
            public IEnumerable<BlockPos> BalloonSeeds => Balloons.Select(b => b.Blocks[0]);
            Balance done;

            public Balance Weigh()
            {
                lock (Balloons)
                {
                    if (done != null) return done; foreach (var (print, _, from) in Balloons) Tackle.Parts.Add(new RigPart(print.Make(), from)); Tackle.Balloons = Balloons.Count;
                    return done = new Balance(Hull.Make(), Bow, Tackle, false, Rotors);
                }
            }
        }

        /// <summary>Server only, on the main thread: it reads the world. Null, and why, when there is nothing or too much.</summary>
        public static Build Take(ICoreServerAPI api, IAtlasPhysicsApi atlas, BlockPos seed, out string why)
        {
            if (!atlas.TryScanBuild(seed, Reach, out var blocks, out why)) return null;
            var ba = api.World.BlockAccessor;
            var build = new Build { Origin = blocks[0].Copy(), Sea = api.World.SeaLevel, Blocks = blocks, Hull = new Blueprint(api.World, blocks) };
            foreach (var p in blocks) { var b = ba.GetBlock(p); if (b.Code.Domain != "horizonshulls") continue; if (b.Code.Path == "capstan") build.Capstan = p; else if (b.Code.Path.StartsWith("helm-")) build.Bow = BlockFacing.FromCode(b.Variant["side"]) ?? build.Bow; }
            var own = blocks.ToHashSet(); var probe = new BlockPos(0); string Code(int x, int y, int z) { probe.Set(x, y, z); if (!own.Contains(probe)) return null; var b = ba.GetBlock(probe); return b.Code.Domain == "horizonshulls" || b.Code.PathStartsWith("woodenaxle") || b.Code.PathStartsWith("angledgears") ? b.Code.ToString() : null; }
            IEnumerable<BlockPos> Belts(int x, int y, int z)
            {
                probe.Set(x, y, z);
                if (ba.GetBlockEntity(probe) is not BlockEntityPulley be) yield break;
                var snap = be.SnapshotLinks();
                for (int i = 0; i < snap.Length; i++) yield return new BlockPos(x + snap[i].X, y + snap[i].Y, z + snap[i].Z, 0);
            }
            byte[] BeData(int x, int y, int z)
            {
                probe.Set(x, y, z);
                return ba.GetBlockEntity(probe) is BlockEntityRevGear rg ? rg.ExportNbt() : null;
            }
            var drive = Shafts.Find(blocks, Code, Belts, BeData);
            var hInfo = Ship.InspectHeliLayout(drive, build.Bow);
            build.HeliLayout = hInfo.Layout;
            build.HeliTorqueImbalance = hInfo.NetTorqueImbalance;
            build.Rotors = Ship.Carriers(drive, p => ba.GetBlockEntity(p) as HubEntity, Air.Density(ba.GetClimateAt(build.Origin, EnumGetClimateMode.NowValues)?.Temperature ?? 15, build.Origin.Y - build.Sea)).Select(c => (c.Kg, Middle(c.At) - build.Origin.ToVec3d())).ToList();
            var o = build.Origin.ToVec3d(); var on = new Dictionary<BlockPos, int>(); foreach (var p in blocks) on[p] = -1;
            foreach (var cloth in Follow(atlas, ba, blocks)) { foreach (var p in cloth) on[p] = build.Balloons.Count; build.Balloons.Add((new Blueprint(api.World, cloth), cloth, cloth[0].ToVec3d() - o)); }
            foreach (var r in atlas.Ropes)
            {
                if (r.A.Tie != RopeTie.World || r.B.Tie != RopeTie.World || r.A.Cell == null || r.B.Cell == null || !on.TryGetValue(r.A.Cell, out int a) || !on.TryGetValue(r.B.Cell, out int b)) continue;
                double half = r.Length * r.Spec.KgPerBlock * .5; build.Tackle.Loads.Add((half, r.A.At - o)); build.Tackle.Loads.Add((half, r.B.At - o));
                Vec3d Own(RopeEnd e, int n) => n < 0 ? e.At - o : e.At - o - build.Balloons[n].From; if (a != b) build.Tackle.Ropes.Add(new RigRope { A = a, B = b, AtA = Own(r.A, a), AtB = Own(r.B, b), Length = r.Length, Spec = r.Spec });
            }
            return build;
        }

        /// <summary>Ropes that lead from a hull to something sewn from cloth lead to its balloons, and from those perhaps to more. The same rule as casting off. Works on either side.</summary>
        public static List<List<BlockPos>> Follow(IAtlasPhysicsApi atlas, IBlockAccessor ba, IReadOnlyList<BlockPos> hull)
        {
            var found = new List<List<BlockPos>>(); var taken = new HashSet<BlockPos>(hull); var ropes = atlas.Ropes;
            for (bool more = true; more;)
            {
                more = false;
                foreach (var r in ropes) foreach (var (here, there) in new[] { (r.A, r.B), (r.B, r.A) })
                {
                    if (here.Tie != RopeTie.World || there.Tie != RopeTie.World || here.Cell == null || there.Cell == null || !taken.Contains(here.Cell) || taken.Contains(there.Cell)) continue;
                    if (!atlas.TryScanBuild(there.Cell, Reach, out var up, out _) || !up.Any(p => ba.GetBlock(p).Attributes?["atlasCloth"].AsBool(false) == true)) continue;
                    found.Add(up); foreach (var p in up) taken.Add(p); more = true;
                }
            }
            return found;
        }
    }
}
