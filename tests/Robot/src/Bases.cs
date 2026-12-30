using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>Ships as large as a base: floors, rooms, chests, and a bag that carries it all. What they cost the server, from the first block to a day in the air.</summary>
    public sealed partial class Robot
    {
        /// <summary>Floors of planks with rooms on them, a rail, a helm, a capstan, chests, and above it a bag of the size that it takes. Returns where the capstan stands.</summary>
        BlockPos Base(BlockPos c, int length, int width, int floors, double lift, out int hull, out int cloth, out double bag, int[] flames = null)
        {
            var ba = sapi.World.GetBlockAccessorBulkUpdate(false, false); int plank = h.Id("horizonshulls:plywood-kapok"), wall = plank,          /* a base that flies is built like an aeroplane: of thin light wood */ red = h.Id("horizonshulls:balloon-red"), burner = h.Id("horizonshulls:burner"), n = 0, m = 0; int half = length / 2, side = width / 2;
            void Set(int x, int y, int z, int id) { ba.SetBlock(id, c.AddCopy(x, y, z)); n++; }
            for (int f = 0; f <= floors; f++) for (int x = -half; x <= half; x++) for (int z = -side; z <= side; z++)
            {
                bool stairs = f > 0 && x is >= 2 and <= 4 && z == 1; if (!stairs) Set(x, f * 4, z, plank);
                bool rim = Math.Abs(x) == half || Math.Abs(z) == side; if (f == floors) { if (rim) Set(x, f * 4 + 1, z, plank); continue; }
                if (rim || x % 8 == 0 && z % 4 != 1 || z % 8 == 0 && x % 4 != 1) for (int y = 1; y <= 3; y++) if (!(x is >= -1 and <= 5 && Math.Abs(z) < 3)) Set(x, f * 4 + y, z, wall);
            }
            int deck = floors * 4 + 1; Set(half - 4, deck, -2, h.Id("horizonshulls:helm-east")); var cap = c.AddCopy(half - 2, deck, -2); Set(half - 2, deck, -2, h.Id("horizonshulls:capstan"));          // beside the row of burners
            // the bag: as much air as it takes, three times as long as it is high
            bag = 0; double r = Math.Pow(lift / (4.0 / 3 * Math.PI * 3 * 1.3), 1 / 3.0), a = 3 * r, w = 1.3 * r; int under = deck + 4, mid = under + (int)Math.Ceiling(r) - 1; int burners = lift > 0 ? Math.Max(1, Math.Min((int)(a / 6), (2 * half - 2) / 6 + 1)) : 0;          /* no more than find room on the deck */ flames ??= Enumerable.Range(0, burners).Select(i => i * 6 - (burners - 1) * 3).ToArray();
            bool In(int x, int y, int z) { double p = x / a, q = (y - mid) / r, s = z / w; return p * p + q * q + s * s < 1; }
            if (lift > 0)
            {
                bool Mouth(int x, int y, int z) => y < mid - r * .5 && z == 0 && flames.Any(at => Math.Abs(x - at) <= 1);
                for (int x = -(int)a - 1; x <= a + 1; x++) for (int y = under - 2; y <= mid + r + 1; y++) for (int z = -(int)w - 1; z <= w + 1; z++)
                {
                    if (!In(x, y, z)) continue; bag++;
                    if (In(x + 1, y, z) && In(x - 1, y, z) && In(x, y + 1, z) && In(x, y - 1, z) && In(x, y, z + 1) && In(x, y, z - 1) || Mouth(x, y, z)) continue;
                    ba.SetBlock(red, c.AddCopy(x, y, z)); m++;
                }
                foreach (int x in flames) Set(x, deck, 0, burner);
                int rig = h.Id("horizonshulls:rigging"); for (int x = -half; x <= half; x += 6) foreach (int z in new[] { -side, side }) { int y = deck + 1; while (y < mid && !In(x, y, z)) y++; if (y < mid) for (int k = deck + 1; k < y; k++) Set(x, k, z, rig); }
                // a post in the middle of each end, so that the bag holds on although the ship is narrower
                for (int x = -half / 2; x <= half / 2; x += Math.Max(6, half)) { int y = deck + 1; while (y < mid && !In(x, y, 1)) y++; for (int k = deck + 1; k < y; k++) Set(x, k, 1, rig); }
            }
            ba.Commit(); int chests = 0; for (int x = -half + 2; x < half - 6 && chests < 24; x += 3) for (int z = -side + 1; z < side && chests < 24; z += 5) { var q = c.AddCopy(x, 1, z); if (sapi.World.BlockAccessor.GetBlock(q).Id != 0) continue; sapi.World.BlockAccessor.SetBlock(h.Id("game:chest-east"), q); n++; chests++; }
            hull = n; cloth = m; return cap;
        }

        static List<(IGasBag Bag, Vec3d At, int Burners)> Heated(Ship s) => (List<(IGasBag Bag, Vec3d At, int Burners)>)typeof(Ship).GetMethod("MapBurners", (BindingFlags)62).Invoke(s, null);
        static string Told(Ship s) => string.Join(", ", Heated(s).OrderByDescending(q => q.Bag.Volume).Take(6).Select(q => FormattableString.Invariant($"{q.Bag.Volume:0} m3 at {q.Bag.LocalCentre.X:0},{q.Bag.LocalCentre.Y:0},{q.Bag.LocalCentre.Z:0} with {q.Burners} burners, {q.Bag.Celsius:0.0} degrees"))) + (Heated(s).Count > 6 ? $" and {Heated(s).Count - 6} more" : "");

        /// <summary>A long balloon over a row of burners. The mouths at its ends lie higher than those in the middle, so the hot air stays above them and the lowest cloth hangs in cold air. All the flames still have to heat the one balloon.</summary>
        IEnumerable<double> LongBag()
        {
            Clear(); Room(); Blow(_ => new Vec3d()); yield return .5; var c = new BlockPos(h.O.X + 48, h.Surface + 3, h.O.Z, 0);
            foreach (var (air, flames) in new (double, int[])[] { (18000, new[] { -18, -6, 6, 18 }), (22000, new[] { -12, -6, 0, 6, 12 }) })
            {
                var cap = Base(c, 44, 6, 0, air, out int hull, out int cloth, out double bag, flames); yield return .5;
                if (!atlas.TryAssembleFromWorld("ship", cap, 80, out var b, out string why)) { Check($"long bag of {air:0} m3 becomes a ship", false, $"{why}"); yield break; }
                b.SetTag(Ship.BowTag, "east"); var s = yard.Get(b.Id); Run(.5); int burners = b.GetBlockPositions().Count(p => b.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner"); var main = b.Bags.OrderByDescending(g => g.Volume).First();
                int heats = Heated(s).Where(q => q.Bag == main).Sum(q => q.Burners); Check($"every burner under the long bag of {air:0} m3 heats it", heats == burners && burners > 2, $"{heats} of {burners}, {b.Bags.Count} pieces of cloth in the map; {Told(s)}");
                double y0 = b.Position.Y, sec = 0; s.Climb = 1; while (sec < 240 && b.Position.Y < y0 + 10) { Run(2); sec += 2; if (sec % 20 == 0) yield return .02; }
                Check($"and she rises", b.Position.Y >= y0 + 10, $"{b.Position.Y - y0:0.0} up after {sec:0} s, {b.Mass / 1000:0.0} t, lifts {s.Lift / 1000:0.0} of at most {s.MostLift / 1000:0.0} t, {s.Celsius:0} degrees, outside {b.OutsideCelsius:0}, too heavy {s.TooHeavy}");
                Clear(); yield return .5;
            }
        }

        IEnumerable<double> Bigger(int length, int width, int floors, double lift)
        {
            Clear(); Room(); Blow(_ => new Vec3d(1, 0, .3)); yield return .5; var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var asm = sys.GetType().Assembly; var tick = sys.GetType().GetMethod("OnServerTick", (BindingFlags)62); var ba = sapi.World.BlockAccessor;
            var reg = asm.GetType("AtlasCore.Runtime.AtlasGridRegistry").GetMethod("ForSide", (BindingFlags)62).Invoke(null, new object[] { EnumAppSide.Server }); var conf = reg.GetType().GetProperty("Config", (BindingFlags)62)?.GetValue(reg) ?? reg.GetType().GetField("Config", (BindingFlags)62).GetValue(reg); int cap0 = (int)conf.GetType().GetProperty("MaxBlocksPerGrid").GetValue(conf); conf.GetType().GetProperty("MaxBlocksPerGrid").SetValue(conf, 200000);
            double Ms(Action a) { var w = Stopwatch.StartNew(); a(); return w.Elapsed.TotalMilliseconds; }
            var c = new BlockPos(h.O.X + 48, h.Surface + 4, h.O.Z, 0); BlockPos cap = null; int hull = 0, cloth = 0; double air = 0; double built = Ms(() => cap = Base(c, length, width, floors, lift, out hull, out cloth, out air)); yield return 1;
            string why = null; List<BlockPos> found = null; double scan = Ms(() => atlas.TryScanBuild(cap, 200, out found, out why)); Log($"base of {length} by {width}, {floors} floors: {hull} blocks and {cloth} of cloth round {air:0} of air, built in {built:0} ms; found again {found?.Count} in {scan:0} ms {why}");
            ISubGridBody b = null; double cast = Ms(() => atlas.TryAssembleFromWorld("ship", cap, 200, out b, out why)); Check("it becomes a ship", b != null && b.BlockCount >= hull + cloth, $"{b?.BlockCount} blocks, {b?.Mass / 1000:0} t, the server stands still for {cast:0} ms {why}"); if (b == null) { conf.GetType().GetProperty("MaxBlocksPerGrid").SetValue(conf, cap0); Clear(); yield break; }
            b.SetTag(Ship.BowTag, "east"); Ship s = null; double get = Ms(() => s = yard.Get(b.Id)), first = Ms(() => tick.Invoke(sys, new object[] { .05f })), second = Ms(() => tick.Invoke(sys, new object[] { .05f })); Log($"taking command {get:0} ms, first step {first:0} ms, second {second:0.0} ms, lifts {s.MostLift / 1000:0} t at most"); Log($"bags: {b.Bags.Count} pieces of cloth in the map; {Told(s)}");
            yield return .5; s.Fill(); s.Climb = 1; double up0 = b.Position.Y, sec = 0; for (int k = 0; k < 240 && b.Position.Y < up0 + 14; k++) { for (int i = 0; i < 100; i++) tick.Invoke(sys, new object[] { .05f }); sec += 5; if (k % 10 == 0) Log($"  {sec:0} s: {b.Position.Y - up0:0.0} up, climbing {b.LinearVelocity.Y:0.00}, bag {s.Celsius:0.0} degrees, lifts {s.Lift / 1000:0} of {b.Mass / 1000:0} t, {b.SubmergedBlocks:0} in the water, tilt {Tilt(b):0.0}"); } if (b.Position.Y < up0 + 10) { var hit = new Dictionary<string, int>(); string first3 = ""; foreach (var q in b.GetBlockPositions()) foreach (var (ox, oy, oz) in new[] { (.5, .5, .5), (.5, 1.2, .5), (.5, -.2, .5), (1.2, .5, .5), (-.2, .5, .5), (.5, .5, 1.2), (.5, .5, -.2) }) { var w = b.LocalToWorld(new Vec3d(q.X + ox, q.Y + oy, q.Z + oz)).AsBlockPos; var there = ba.GetBlock(w); if (there.Id == 0 || there.IsLiquid()) continue; string k = $"{there.Code.Path} {(oy > 1 ? "above" : oy < 0 ? "below" : oy == .5 && ox == .5 && oz == .5 ? "inside" : "beside")}"; hit[k] = hit.GetValueOrDefault(k) + 1; if (first3.Length < 160) first3 += $" {w.X - h.O.X},{w.Y - h.Surface},{w.Z - h.O.Z} by {b.GetBlockCode(q.X, q.Y, q.Z).Split(':')[1]}"; } Log($"TOUCHES {string.Join(", ", hit.OrderByDescending(q => q.Value).Take(10).Select(q => $"{q.Value} {q.Key}"))}; at{first3}; other bodies {string.Join(" ", atlas.GetAllBodies().Where(q => q.Id != b.Id).Select(q => q.Name))}, felt {s.TooHeavy}, valve {s.Raise:0.00}, anchored {s.Anchored}"); }
            Check("it rises", b.Position.Y > up0 + 13, $"{b.Position.Y - up0:0.0} up after {sec:0} s"); s.Climb = 0; s.SetRudder(1); for (int i = 0; i < 60; i++) tick.Invoke(sys, new object[] { .05f });
            double ms = Ms(() => { for (int i = 0; i < 100; i++) tick.Invoke(sys, new object[] { .05f }); }) / 100; var parts = new List<string>();
            void Time(string what, int times, Action a) { a(); parts.Add($"{what} {Ms(() => { for (int i = 0; i < times; i++) a(); }) / times:0.00}"); }
            MethodInfo M(string t, string m) => asm.GetType("AtlasCore.Physics." + t).GetMethods((BindingFlags)62).First(x => x.Name == m && x.GetParameters().Length > 1); var land = sys.GetType().GetField("land", (BindingFlags)62).GetValue(sys); var forces = M("Forces", "Apply"); var waveFrame = Activator.CreateInstance(asm.GetType("AtlasCore.Physics.WaveFrame")); var ground = M("GroundContacts", "Solve"); var map = M("HullMap", "Build"); var fields = Array.CreateInstance(typeof(IBuoyancyField), 0); var rot = b.GetType().GetProperty("RotationQuat").GetValue(b); var resolve = M("BodyContacts", "Resolve");
            Time("forces", 30, () => forces.Invoke(null, new object[] { b, sapi.World, land, fields, waveFrame, .0001 })); Time("ground", 30, () => ground.Invoke(null, new object[] { b, sapi.World, land, null, .025 })); Time("machinery", 30, () => s.Work(.0001, sapi)); Time("collision", 30, () => resolve.Invoke(null, new object[] { b, b.Position, rot, sapi.World, land, null }));
            var cells = b.GetType().GetField("voxels", (BindingFlags)62).GetValue(b); Time("hull map", 2, () => map.Invoke(null, new object[] { cells.GetType().GetProperty("Values").GetValue(cells), null })); foreach (var (what, name, args) in new (string, string, object[])[] { ("riders", "CarryRiders", new[] { reg }), ("poses", "BroadcastPoses", new[] { reg }) }) { var part = sys.GetType().GetMethod(name, (BindingFlags)62); Time(what, 30, () => part.Invoke(part.IsStatic ? null : sys, args)); } var live = sys.GetType().GetField("yard", (BindingFlags)62).GetValue(sys); Time("a new block", 3, () => { b.SetBlock(0, 40 + parts.Count, 0, "game:planks-oak-ud"); tick.Invoke(sys, new object[] { .05f }); });
            Log($"each takes, in ms: {string.Join(", ", parts)}");
            {   // sent and saved: small, quick, and nothing is lost
                var store = asm.GetType("AtlasCore.Persistence.AtlasSaveStore"); object dto = null, back = null; byte[] sent = null; double pack = Ms(() => { dto = store.GetMethod("ToSnapshotDto", (BindingFlags)62).Invoke(null, new object[] { b }); using var m = new System.IO.MemoryStream(); ProtoBuf.Serializer.NonGeneric.Serialize(m, dto); sent = m.ToArray(); });
                double open = Ms(() => { using var m = new System.IO.MemoryStream(sent); back = store.GetMethod("FromSnapshotDto", (BindingFlags)62).Invoke(null, new[] { ProtoBuf.Serializer.NonGeneric.Deserialize(dto.GetType(), m), sapi.World }); }); var twin = (ISubGridBody)back;
                bool same = twin.BlockCount == b.BlockCount && Math.Abs(twin.Mass - b.Mass) < 1 && b.GetBlockPositions().All(q => b.GetBlockCode(q.X, q.Y, q.Z) == twin.GetBlockCode(q.X, q.Y, q.Z)) && b.GetBlockPositions().All(q => (b.GetBlockEntityData(q.X, q.Y, q.Z)?.Length ?? 0) == (twin.GetBlockEntityData(q.X, q.Y, q.Z)?.Length ?? 0));
                Check("sent and opened again it is the same ship", same, $"{sent.Length / 1024} KB, packed in {pack:0} ms, opened in {open:0} ms");
            }
            Check("under way it is affordable", ms < 8, $"{ms:0.00} ms a tick of 33, {b.BlockCount} blocks, flying {s.Flying}, {s.Height(ba):0} up, climbing {b.LinearVelocity.Y:0.0}, tilt {Tilt(b):0.0}"); yield return .2;
            var man = Come(b, "villager", b.WorldToLocal(b.LocalToWorld(new Vec3d(0, 0, 0))).AddCopy(0, 0, 0)); man.Die(EnumDespawnReason.Removed);
            double laid = Ms(() => yard.LayUp(null, s)); Log($"back to blocks: {laid:0} ms, {(atlas.GetBody(b.Id) == null ? "done" : "refused")}"); yield return .5; if (atlas.GetBody(b.Id) == null) { double away = Ms(() => { var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false); foreach (var p in found) bulk.SetBlock(0, p); bulk.Commit(); }); }
            conf.GetType().GetProperty("MaxBlocksPerGrid").SetValue(conf, cap0); Clear(); yield return .5;
        }
    }
}
