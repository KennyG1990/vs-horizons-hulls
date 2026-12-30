using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using AtlasCore.Api;

namespace HorizonsHulls
{
    /// <summary>
    /// The bags of a body in which hot air stays. Atlas Core lists every piece of cloth as a bag. Of a long balloon with several mouths the hot air fills only what lies above the highest of them, and the stepped cloth
    /// of the belly below that comes out as dozens of bags of their own, a few blocks of cloth each and no air. No flame may be wasted on those, and they lift nothing.
    /// </summary>
    static class HotAir
    {
        static readonly ConditionalWeakTable<object, IReadOnlyList<IGasBag>> known = new();          // a body gets a new list whenever its shape is worked out again

        public static IReadOnlyList<IGasBag> Of(ISubGridBody body)
        {
            var all = body.Bags;
            if (all.Count == 0) return all;
            if (known.TryGetValue(all, out var airy)) return airy;
            airy = all.Where(bag => Holds(body, bag)).ToArray();
            known.AddOrUpdate(all, airy);
            return airy;
        }

        /// <summary>There is a place in it without a block. The places with air come first in the list, so for a real bag this is quick.</summary>
        static bool Holds(ISubGridBody body, IGasBag bag)
        {
            foreach (var (x, y, z) in bag.Space) if (body.GetBlockCode(x, y, z) == null) return true;
            return false;
        }

        /// <summary>The one with the most room in it.</summary>
        public static IGasBag Largest(ISubGridBody body)
        {
            IGasBag most = null;
            foreach (var bag in Of(body)) if (most == null || bag.Volume > most.Volume) most = bag;
            return most;
        }
    }
}
