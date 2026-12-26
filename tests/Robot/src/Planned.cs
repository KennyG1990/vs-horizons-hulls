using System;
using System.Collections.Generic;
using System.Linq;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>A ship built from her plan, one block after the other, as a villager would. And what another mod hears when it asks whether she is ready.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> Planned()
        {
            var ba = sapi.World.BlockAccessor; var ready = sapi.ObjectCache["horizonshulls.ready"] as System.Func<BlockPos, string, string[]>; var plan = ShipPlan.All(sapi).FirstOrDefault(p => p.Code == "horizonshulls:small-sailing-boat");
            Check("the plan of the small sailing boat is there", plan != null && ready != null, $"{ShipPlan.All(sapi).Count} plans"); if (plan == null || ready == null) yield break;
            var parts = plan.Parts(); Log(FormattableStringFactory("  takes " + string.Join(", ", parts.Select(p => $"{p.Value} {p.Key}"))));
            Check("it takes 70 planking, 6 logs, a sail, a helm, a capstan and a rudder", parts.Count == 6 && parts["horizonshulls:planking-oak"] == 70 && parts["game:log-placed-oak-ud"] == 6 && parts.Where(p => !p.Key.Contains("oak")).All(p => p.Value == 1), $"{parts.Values.Sum()} blocks");
            Check("and of birch it takes birch", plan.Parts("birch").Keys.Count(k => k.Contains("birch")) == 2 && plan.Blocks(sapi.World, 1, "birch").All(b => sapi.World.GetBlock(b.Block) != null), $"{string.Join(" ", plan.Parts("birch").Keys.Where(k => k.Contains("birch")))}");
            var bows = new[] { new Vec3d(1, 0, 0), new Vec3d(0, 0, 1), new Vec3d(-1, 0, 0), new Vec3d(0, 0, -1) };
            for (int turn = 0; turn < 4; turn++)
            {
                Clear(); var blocks = plan.Blocks(sapi.World, turn); string Why(BlockPos p) => ready(p, "en")?[0] ?? "ready"; string Side() => new[] { "east", "south", "west", "north" }[turn];
                void Build(BlockPos cap, IEnumerable<(Vec3i At, AssetLocation Block)> what) { foreach (var (at, code) in what) ba.SetBlock(sapi.World.GetBlock(code).Id, cap.AddCopy(at.X, at.Y, at.Z)); }
                bool Is((Vec3i At, AssetLocation Block) b, string code) => b.Block.Path.StartsWith(code);
                // ashore first: complete, and still she must not go
                var land = new BlockPos(h.O.X + HullsHarbour.Harbour.PoolL + 14, h.Surface + 2, h.O.Z + 12, 0); string dry = "";
                if (turn == 0) { Build(land, blocks); dry = Why(land); bool went = yard.CastOff(null, land, out _); foreach (var (at, _) in blocks) ba.SetBlock(0, land.AddCopy(at.X, at.Y, at.Z)); Check("ashore she is refused, and asking says why", dry == "not-in-water" && !went && ready(land, "en")[0] == "no-capstan", $"{dry}, cast off {went}, and with nothing there {ready(land, "en")[0]}: {ready(land, "en")[1]}"); }
                var c = At(45, 0).AddCopy(0, -blocks.Min(b => b.At.Y) - plan.Water, 0); string none = Why(c);
                Build(c, blocks.Where(b => !Is(b, "helm"))); string helmless = Why(c); bool early = yard.CastOff(null, c, out _); Build(c, blocks.Where(b => Is(b, "helm"))); string done = Why(c);
                Check($"built with her bow {Side()}, asking says what is missing until nothing is", none == "no-capstan" && helmless == "no-helm" && !early && done == "ready", $"before the first plank {none}, without a helm {helmless}, at the end {done}");
                bool off = yard.CastOff(null, c, out var s); if (!off) { Check("casts off", false, $"{Why(c)}"); continue; }
                var f = s.Forward; var bow = bows[turn]; s.RaiseAnchor(); Blow(_ => new Vec3d()); Run(6);
                Check("she casts off whole and floats upright, looking the right way", s.Body.BlockCount == blocks.Count && f.X * bow.X + f.Z * bow.Z > .99 && Tilt(s.Body) < 3 && s.HasSails && s.HasRudder, $"{s.Body.BlockCount} of {blocks.Count} blocks, bow {f.X:0.0} {f.Z:0.0}, tilt {Tilt(s.Body):0.0}, {s.Body.Mass:0} kg");
                // a fair breeze, and always open water around her: near a bank she is moved back to the other side of the pool
                void Open(Ship q) { var p = q.Body.Position; double x = p.X - h.O.X - 45, z = p.Z - h.O.Z; if (Math.Abs(x) > 13 || Math.Abs(z) > 13) Place(q.Body, p.AddCopy(Math.Abs(x) > 13 ? -26 * Math.Sign(x) : 0, 0, Math.Abs(z) > 13 ? -26 * Math.Sign(z) : 0)); }
                Blow(_ => new Vec3d(bow.X * 9, 0, bow.Z * 9)); Sails(s, "full"); double fast = 0; Run(40, () => { Open(s); fast = Math.Max(fast, s.Speed); }); double most = 0, h0 = Heading(s), last = h0, turned = 0, lean = Tilt(s.Body); s.SetRudder(1); Run(10, () => { Open(s); double now = Heading(s), d = Diff(now, last); last = now; turned += d; most = Math.Max(most, Math.Abs(d) * 20); lean = Math.Max(lean, Tilt(s.Body)); });
                Check("sails before the wind and answers her helm", fast > .8 && turned is > 20 and < 150 && lean < 12, $"up to {fast:0.0} blocks/s in a wind of 9, {turned:0} degrees to port in 10 s and never faster than {most:0} a second, leans {lean:0.0} at most"); yield return .1;
            }
            Clear(); yield return .1;
        }
    }
}
