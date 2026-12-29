using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Ships built from their plans, one block after the other, as a villager would. And what another mod hears when it asks whether they are ready.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> Planned()
        {
            var ba = sapi.World.BlockAccessor; var ready = sapi.ObjectCache["horizonshulls.ready"] as System.Func<BlockPos, string, string[]>;
            var allPlans = ShipPlan.All(sapi);
            var plan = allPlans.FirstOrDefault(p => p.Code == "horizonshulls:small-sailing-boat");
            var airPlan = allPlans.FirstOrDefault(p => p.Code == "horizonshulls:small-airship");
            Check("the plan of the small sailing boat is there", plan != null && ready != null, $"{allPlans.Count} plans"); if (plan == null || ready == null) yield break;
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
                Check("sails before the wind and answers her helm", fast > .8 && turned is > 20 and < 150 && lean < 12, $"up to {fast:0.0} blocks/s in a wind of 9, {turned:0.0} degrees to port in 10 s and never faster than {most:0} a second, leans {lean:0.0} at most"); yield return .1;
            }
            Clear(); yield return .1;

            // --- Part 2 (#24): Compact villager-buildable flying airship plan ---
            Check("the plan of the small airship is there with balloons, ropes and site",
                airPlan != null && airPlan.BalloonsFor(0).Count == 1 && airPlan.RopesFor(0).Count == 8 && airPlan.Site is { Ground: true } && !string.IsNullOrEmpty(airPlan.Site.Support) && airPlan.ClearanceFor(0).HasValue,
                $"found={airPlan != null}, balloons={airPlan?.BalloonsFor(0).Count}, ropes={airPlan?.RopesFor(0).Count}, ground={airPlan?.Site?.Ground}");
            if (airPlan == null) yield break;

            var airParts = airPlan.Parts();
            var airMats = airPlan.Materials("birch");
            Check("small airship is compact (< 65 placed blocks), includes sewn cloth and flax rope in Materials, and substitutes wood cleanly",
                airParts.Values.Sum() is >= 40 and <= 65
                && airMats.GetValueOrDefault("horizonshulls:balloon-plain") == 1450
                && airMats.GetValueOrDefault("ropewerks:coil-flax") > 40
                && airPlan.Blocks(sapi.World, 1, "birch").All(b => sapi.World.GetBlock(b.Block) != null),
                $"placed={airParts.Values.Sum()}, cloth={airMats.GetValueOrDefault("horizonshulls:balloon-plain")}, flaxLen={airMats.GetValueOrDefault("ropewerks:coil-flax")}");

            var mouthTick = typeof(MouthEntity).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Instance);
            (int Tied, int DirectHits) TiePlanRopes(BlockPos cap, ShipPlan p, int turn)
            {
                int tied = 0, direct = 0;
                var spec = new RopeSpec { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = 4 * 9810, KgPerBlock = .35, Straight = true };
                foreach (var r in p.RopesFor(turn))
                {
                    var low = cap.AddCopy(r.From.X, r.From.Y, r.From.Z);
                    var hint = cap.AddCopy(r.To.X, r.To.Y, r.To.Z);
                    BlockPos top = null;
                    if (r.Target == "balloon")
                    {
                        if (ba.GetBlock(hint) is BlockBalloonCloth) { top = hint; direct++; }
                        else
                        {
                            double bestD2 = double.MaxValue;
                            for (int dx = -4; dx <= 4; dx++)
                                for (int dy = -5; dy <= 8; dy++)
                                    for (int dz = -4; dz <= 4; dz++)
                                    {
                                        var cand = hint.AddCopy(dx, dy, dz);
                                        if (ba.GetBlock(cand) is not BlockBalloonCloth) continue;
                                        double d2 = dx * dx + dy * dy + dz * dz;
                                        if (d2 < bestD2) { bestD2 = d2; top = cand; }
                                    }
                        }
                    }
                    else top = hint;
                    if (top == null) continue;
                    Vec3d a = low.ToVec3d().Add(.5, 1.03, .5), b = top.ToVec3d().Add(.5, -.03, .5);
                    double len = r.Length > 0 ? r.Length : a.DistanceTo(b);
                    if (atlas.AddRope(spec, RopeEnd.ToWorld(a, low), RopeEnd.ToWorld(b, top), len, len, new[] { a, b }) != null) tied++;
                }
                return (tied, direct);
            }

            // Flat dry-land build pad strictly inside Harbour's loaded chunk columns ([O.X - 40 .. O.X + PoolL + 60], [O.Z - 60 .. O.Z + 60])
            int padX = h.O.X + HullsHarbour.Harbour.PoolL + 28, padZ = h.O.Z + 12;
            int groundY = h.Surface;
            void PreparePad()
            {
                for (int x = padX - 22; x <= padX + 22; x++)
                    for (int z = padZ - 22; z <= padZ + 22; z++)
                    {
                        ba.SetBlock(h.Id("game:soil-medium-none"), new BlockPos(x, groundY, z, 0));
                        for (int y = groundY + 1; y <= groundY + 28; y++)
                            if (ba.GetBlock(new BlockPos(x, y, z, 0)).Id != 0) ba.SetBlock(0, new BlockPos(x, y, z, 0));
                    }
            }

            for (int turn = 0; turn < 4; turn++)
            {
                Clear(); Room(); PreparePad(); Blow(_ => new Vec3d());
                var blocks = airPlan.Blocks(sapi.World, turn);
                string Side() => new[] { "east", "south", "west", "north" }[turn];
                string Why(BlockPos p) => ready(p, "en")?[0] ?? "ready";
                // Place keel directly on flat natural ground (groundY + 1)
                var c = new BlockPos(padX, groundY + 1 - blocks.Min(b => b.At.Y), padZ, 0);
                foreach (var (at, code) in blocks) ba.SetBlock(sapi.World.GetBlock(code).Id, c.AddCopy(at.X, at.Y, at.Z));

                // On turn=1 (south), surround the keel with natural tallgrass and snow layers to verify MouthEntity.AlongX ignores vegetation/snow and aligns N-S properly!
                if (turn == 1)
                {
                    int grassId = sapi.World.GetBlock(new AssetLocation("game:tallgrass-medium-free"))?.Id ?? 0;
                    int snowId = sapi.World.GetBlock(new AssetLocation("game:snowlayer-2"))?.Id ?? 0;
                    for (int gx = -12; gx <= 12; gx++)
                        for (int gz = -12; gz <= 12; gz++)
                        {
                            var gp = new BlockPos(padX + gx, groundY + 1, padZ + gz, 0);
                            if (ba.GetBlock(gp).Id == 0) ba.SetBlock((gx + gz) % 2 == 0 ? grassId : snowId, gp);
                        }
                }

                // Before balloon is inflated: refused ashore (not-in-water)
                string beforeBalloon = Why(c);
                bool castBeforeBalloon = yard.CastOff(null, c, out _);

                // Sew and inflate the planned balloon onto the mouth block
                var bal = airPlan.BalloonsFor(turn)[0];
                var mouthPos = c.AddCopy(bal.At.X, bal.At.Y, bal.At.Z);
                var mouth = ba.GetBlockEntity(mouthPos) as MouthEntity;
                bool alongOk = false, clearanceOk = false;
                if (mouth != null)
                {
                    mouth.Sew(bal.Colour, bal.Cloth);
                    typeof(MouthEntity).GetProperty("Stretched").SetValue(mouth, bal.Stretched);
                    var shape = mouth.Shape;
                    alongOk = shape != null && shape.AlongX == (turn % 2 == 0);
                    var clr = airPlan.ClearanceFor(turn);
                    if (shape != null && clr.HasValue)
                    {
                        var (cMin, cMax) = clr.Value;
                        bool InClr(int rx, int ry, int rz) => rx >= cMin.X && rx <= cMax.X && ry >= cMin.Y && ry <= cMax.Y && rz >= cMin.Z && rz <= cMax.Z;
                        clearanceOk = blocks.All(b => InClr(b.At.X, b.At.Y, b.At.Z))
                            && shape.Space.All(sp => InClr(bal.At.X + sp.X, bal.At.Y + sp.Y, bal.At.Z + sp.Z))
                            && shape.Skin.All(sk => InClr(bal.At.X + sk.X, bal.At.Y + sk.Y, bal.At.Z + sk.Z));
                    }
                    mouth.Fill(null);
                    for (double t = 0; t < mouth.Takes + 0.5; t += 0.25) mouthTick.Invoke(mouth, new object[] { 0.25f });
                }

                // Inflated balloon without stay ropes MUST be refused with balloon-untied!
                string untied = Why(c);
                bool castUntied = yard.CastOff(null, c, out _);

                // Negative support check on turn 0: a touching non-landscape scaffold block gets absorbed if built touching the hull,
                // whereas a 1-block gap stays separate (matching site.support guidance).
                bool supportVerified = true;
                if (turn == 0)
                {
                    var touchPos = c.AddCopy(0, 0, -1);
                    if (ba.GetBlock(touchPos).Id == 0)
                    {
                        ba.SetBlock(h.Id("game:planks-oak-ud"), touchPos);
                        atlas.TryScanBuild(c, 64, out var withTouch, out _);
                        ba.SetBlock(0, touchPos);
                        atlas.TryScanBuild(c, 64, out var withoutTouch, out _);
                        supportVerified = withTouch != null && withoutTouch != null && withTouch.Count == withoutTouch.Count + 1;
                    }
                }

                // Tie all 8 named flax stay ropes from the plan (verifying direct skin hits too!)
                var (tied, directHits) = TiePlanRopes(c, airPlan, turn);
                string afterRopes = Why(c);
                bool off = yard.CastOff(null, c, out var s);
                var f = s?.Forward; var bow = bows[turn];
                double bowDot = f != null ? f.X * bow.X + f.Z * bow.Z : -1;
                Check($"small airship built on dry land facing {Side()} refuses early, ties 8 plan ropes and casts off",
                    beforeBalloon == "not-in-water" && !castBeforeBalloon
                    && untied == "balloon-untied" && !castUntied
                    && alongOk && clearanceOk && supportVerified && tied == 8 && directHits == 8 && afterRopes == "ready" && off && s != null
                    && s.Body.BlockCount == blocks.Count && s.Balloons.Count == 1 && s.Bags.Count == 1
                    && bowDot > .99 && s.HasEngine && s.HasRudder,
                    $"before={beforeBalloon}, untied={untied}, alongOk={alongOk}, clrOk={clearanceOk}, supportOk={supportVerified}, tied={tied}(direct={directHits}), after={afterRopes}, off={off}, blocks={s?.Body.BlockCount}/{blocks.Count}, bal={s?.Balloons.Count}, bags={s?.Bags.Count}, dot={bowDot:0.00}, eng={s?.HasEngine}, rud={s?.HasRudder}");

                if (off && s != null && turn == 0)
                {
                    s.RaiseAnchor();
                    Warm(s, .96);
                    double y0 = s.Body.Position.Y;
                    double climbSec = Up(s, 22);
                    double climbed = s.Body.Position.Y - y0;
                    double holdTarget = s.Body.Position.Y;
                    double maxDrift = 0, holdTilt = 0;
                    // Hold height for 10 simulated minutes (600 s) with zero control input
                    for (int m = 0; m < 10; m++)
                    {
                        Run(60, () => { maxDrift = Math.Max(maxDrift, Math.Abs(s.Body.Position.Y - holdTarget)); holdTilt = Math.Max(holdTilt, Tilt(s.Body)); });
                        yield return .02;
                    }
                    double afterHoldY = s.Body.Position.Y - y0;
                    // Cruise propulsion & rudder authority check aloft
                    s.Throttle = 0.35;
                    double airFast = 0, cruiseTilt = 0, maxPitch = 0, maxRoll = 0;
                    Run(40, () =>
                    {
                        airFast = Math.Max(airFast, s.Speed);
                        cruiseTilt = Math.Max(cruiseTilt, Tilt(s.Body));
                        maxPitch = Math.Max(maxPitch, Math.Abs(Pitch(s)));
                        maxRoll = Math.Max(maxRoll, Math.Abs(Math.Asin(GameMath.Clamp(Up(s.Body, 0, 0, 1), -1, 1)) * 180 / Math.PI));
                    });
                    double h0 = Heading(s), last = h0, turned = 0;
                    s.SetRudder(1);
                    Run(20, () =>
                    {
                        double now = Heading(s); turned += Diff(now, last); last = now;
                        cruiseTilt = Math.Max(cruiseTilt, Tilt(s.Body));
                        maxPitch = Math.Max(maxPitch, Math.Abs(Pitch(s)));
                        maxRoll = Math.Max(maxRoll, Math.Abs(Math.Asin(GameMath.Clamp(Up(s.Body, 0, 0, 1), -1, 1)) * 180 / Math.PI));
                    });
                    Check("small airship rises 20+ blocks, holds height for 10 minutes, flies and answers her rudder",
                        climbed >= 20.0 && afterHoldY >= 19.0 && maxDrift < 2.5 && holdTilt < 5.0 && airFast > 1.8 && turned > 15.0 && cruiseTilt < 14.0,
                        $"climbed {climbed:0.0} b in {climbSec:0}s, after 10 min {afterHoldY:0.0} b (maxDrift {maxDrift:0.00} b, holdTilt {holdTilt:0.0}), speed {airFast:0.0} b/s, turned {turned:0} deg, cruiseTilt {cruiseTilt:0.0} (p={maxPitch:0.0}, r={maxRoll:0.0}), lift {s.MostLift:0}/{s.Mass:0} kg");
                }
                yield return .1;
            }
            Clear(); PreparePad(); yield return .1;
        }
    }
}
