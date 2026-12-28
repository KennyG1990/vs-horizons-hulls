using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>
    /// Draws a balloon that is still being built as the bag it will be. The moment the cloth can hold hot air, its blocks turn into one round bag,
    /// so a builder sees that it is closed, and nothing changes shape when the ship is launched.
    /// </summary>
    public sealed class Balloons : ModSystem
    {
        sealed class Sewn { public List<(BlockPos At, Block Block)> Cloth; public ISubGridBody Model; public HashSet<BlockPos> InBag; }

        static readonly ConcurrentQueue<BlockPos> drawn = new();
        static readonly ConcurrentDictionary<BlockPos, bool> lookedLike = new();        // how each block of cloth was drawn last: true when a bag stood in for it
        static volatile HashSet<BlockPos> hidden = new(), expected = new(); static long till;
        /// <summary>Here a balloon will stand in a moment, all of it at once. Its blocks are never shown, only the finished bag.</summary>
        public static void Expect(IEnumerable<BlockPos> cloth) { till = System.Environment.TickCount64 + 20000; expected = new HashSet<BlockPos>(cloth); }
        /// <summary>Is this block of cloth part of a bag that is drawn?</summary>
        public static bool Drawn(BlockPos p) => hidden.Contains(p);
        readonly List<Sewn> bags = new();
        ICoreClientAPI capi; IAtlasPhysicsApi atlas; long listener; int looks;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            if (ShipYard.Rests(api)) return;
            capi = api; atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) return;
            listener = api.Event.RegisterGameTickListener(_ => Look(), 100);
            api.Event.LeaveWorld += Forget;
        }

        /// <summary>Called while a chunk is being drawn, on another thread: notes the cloth, and says whether a bag stands in for it.</summary>
        public static bool Seen(BlockPos p)
        {
            bool stands = hidden.Contains(p), inBag = stands || expected.Contains(p);
            if (!lookedLike.TryGetValue(p, out bool was) || was != inBag) lookedLike[p.Copy()] = inBag;
            if (!stands) drawn.Enqueue(p.Copy());
            return inBag;
        }

        void Look()
        {
            var ba = capi.World.BlockAccessor; if (expected.Count > 0 && (System.Environment.TickCount64 > till || expected.All(hidden.Contains))) { var late = expected.Where(p => !hidden.Contains(p)).ToList(); expected = new(); Again(late); }
            foreach (var s in bags.ToList())
            {
                if (!s.Cloth.All(c => ba.GetBlock(c.At).Id == c.Block.Id)) Drop(s);
            }
            // The game sometimes drops a wish to draw a chunk again while it is busy with that chunk. Ask until every block looks the way it should.
            if (++looks % 5 == 0)
            {
                var wrong = new List<BlockPos>(); var bagged = hidden;
                foreach (var (p, was) in lookedLike) if (ba.GetBlock(p) is not BlockBalloonCloth) lookedLike.TryRemove(p, out _); else if (was != (bagged.Contains(p) || expected.Contains(p))) wrong.Add(p);
                Again(wrong);
            }
            var done = new HashSet<BlockPos>();
            while (drawn.TryDequeue(out var p))
            {
                if (done.Contains(p) || hidden.Contains(p) || ba.GetBlock(p) is not BlockBalloonCloth) continue;
                var cloth = Together(ba, p); foreach (var c in cloth) done.Add(c.At);
                if (cloth.Count < 5) continue;
                // Cloth sewn onto a bag that is already drawn: take that one away and work it out again.
                var places = cloth.Select(c => c.At).ToHashSet(); var old = bags.Where(b => places.Contains(b.Cloth[0].At)).ToList();
                if (old.Count == 1 && old[0].Cloth.Count == cloth.Count) continue;
                foreach (var b in old) Drop(b);
                var model = atlas.Model(cloth); if (model == null) continue;
                var o = cloth[0].At; var inBag = new HashSet<BlockPos>();
                foreach (var bag in model.Bags) foreach (var (x, y, z) in bag.Space) { var q = o.AddCopy(x, y, z); if (ba.GetBlock(q) is BlockBalloonCloth) inBag.Add(q); }
                if (inBag.Count == 0) continue;
                bags.Add(new Sewn { Cloth = cloth, Model = model, InBag = inBag });
                atlas.ShowModel(model, true);
                Redraw(inBag);
            }
        }

        void Drop(Sewn s) { bags.Remove(s); atlas.ShowModel(s.Model, false); Redraw(s.InBag); }

        void Redraw(HashSet<BlockPos> cloth)
        {
            hidden = new HashSet<BlockPos>(bags.SelectMany(b => b.InBag));
            Again(cloth);
        }

        void Again(IEnumerable<BlockPos> blocks)
        {
            foreach (var one in blocks.GroupBy(p => (p.X >> 5, p.Y >> 5, p.Z >> 5))) capi.World.BlockAccessor.MarkBlockDirty(one.First());
        }

        internal static readonly Vec3i[] Beside = (from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 } from z in new[] { -1, 0, 1 } where x * x + y * y + z * z is 1 or 2 select new Vec3i(x, y, z)).ToArray();

        /// <summary>All the cloth sewn together with this block, along sides and edges, as it is when a ship is launched.</summary>
        static List<(BlockPos At, Block Block)> Together(IBlockAccessor ba, BlockPos from)
        {
            var found = new List<(BlockPos, Block)>(); var seen = new HashSet<BlockPos> { from }; var next = new Queue<BlockPos>(); next.Enqueue(from);
            while (next.Count > 0 && found.Count < 6000)
            {
                var p = next.Dequeue();
                if (ba.GetBlock(p) is not BlockBalloonCloth b) continue;
                found.Add((p, b));
                foreach (var d in Beside) { var q = p.AddCopy(d.X, d.Y, d.Z); if (seen.Add(q)) next.Enqueue(q); }
            }
            return found;
        }

        void Forget() { foreach (var s in bags) atlas?.ShowModel(s.Model, false); bags.Clear(); hidden = new(); lookedLike.Clear(); while (drawn.TryDequeue(out _)) { } }
        public override void Dispose() { if (capi != null) { capi.Event.UnregisterGameTickListener(listener); Forget(); } }
    }
}
