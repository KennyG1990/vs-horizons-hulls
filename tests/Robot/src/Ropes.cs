using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>Ropes on the server, with numbers that can be worked out on paper.</summary>
    public sealed partial class Robot
    {
        static RopeSpec Flax(double tons = 4) => new() { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = tons * 9810, KgPerBlock = .35, Stretch = .08 };
        BlockPos Stone(int x, int up, int z, string code = "game:rock-granite") { var p = At(x, z).AddCopy(0, up, 0); sapi.World.BlockAccessor.SetBlock(h.Id(code), p); return p; }
        ISubGridBody Crate(int x, int up, int z, int side)
        {
            var b = atlas.CreateBody("crate", At(x, z).ToVec3d().Add(0, up, 0)); for (int i = 0; i < side; i++) for (int j = 0; j < side; j++) for (int k = 0; k < side; k++) b.SetBlock(i, j, k, "game:planks-aged-ud");
            return b;
        }
        static Vec3d Mid(BlockPos p, double y = .5) => new(p.X + .5, p.Y + y, p.Z + .5);

        // a crate on a rope: hangs, swings, stretches, breaks; and what a rope does when its block or its ship goes
        IEnumerable<double> Hanging()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var beam = Stone(40, 20, 0);
            var c = Crate(40, 12, 0, 2); var top = new Vec3d(1, 2, 1); Vec3d knot = Mid(beam, -.02); Place(c, c.Position + (knot.AddCopy(0, -7, 0) - c.LocalToWorld(top))); Vec3d at = c.LocalToWorld(top); double len = knot.DistanceTo(at);
            var r = atlas.AddRope(Flax(12), RopeEnd.ToWorld(knot, beam), RopeEnd.ToBody(c.Id, top, new BlockPos(0, 1, 0, 0)), len, len); yield return .05;
            Run(12); double should = (c.Mass + len * .35) * G, stretched = knot.DistanceTo(c.LocalToWorld(top)) / len - 1, ought = .08 * (c.Mass * G) / (12 * 9810);
            Check("a crate hangs on a rope, and the rope carries exactly its weight", Math.Abs(r.Tension - should) < should * .02 && c.LinearVelocity.Length() < .02, $"{r.Tension:0} N, should be {should:0} N for {c.Mass:0} kg, moving {c.LinearVelocity.Length():0.000}");
            Check("and is longer by what flax gives", Math.Abs(stretched - ought) < .004, $"{stretched * 100:0.00} percent, should be {ought * 100:0.00}");
            // pushed, it swings like a pendulum as long as from the knot to its middle
            c.AddForce(new Vec3d(c.Mass * 30, 0, 0)); double t0 = clock, last = 0; var over = new List<double>(); double mid = knot.X; Run(16, () => { double x = c.Position.X - mid; if (last <= 0 && x > 0) over.Add(clock); last = x; });
            double period = over.Count > 2 ? (over[^1] - over[0]) / (over.Count - 1) : 0, books = 2 * Math.PI * Math.Sqrt((knot.Y - c.Position.Y) / G);
            Check("it swings in the time a pendulum of that length takes", Math.Abs(period - books) < books * .06, $"{period:0.00} s, books say {books:0.00} s"); yield return .05;
            // twice as much rope: it drops by that and no further
            double y0 = c.Position.Y; for (int i = 1; i <= 30; i++) { atlas.SetRopeLength(r.Id, len + i / 10.0, len + 3); Run(.1); } Run(15); Check("let out three blocks, it hangs three blocks lower", Math.Abs(y0 - c.Position.Y - 3) < .15, $"{y0 - c.Position.Y:0.00} lower");
            for (int i = 29; i >= 0; i--) { atlas.SetRopeLength(r.Id, len + i / 10.0, len + 3); Run(.1); } Run(8); yield return .05;
            // a reed rope of half a ton under the same crate
            IRope one = null, two = null; Action<IRope, IRope> heard = (a, b) => (one, two) = (a, b); atlas.RopeBroke += heard;
            atlas.RemoveRope(r.Id); double weigh = c.Mass / 1000; r = atlas.AddRope(Flax(weigh * .8), RopeEnd.ToWorld(knot, beam), RopeEnd.ToBody(c.Id, top, new BlockPos(0, 1, 0, 0)), len, len); double y1 = c.Position.Y; Run(3);
            Check("a rope that bears less than the crate weighs breaks in two, and the crate falls", one != null && two != null && atlas.Ropes.Count == (Math.Min(one.Length, two.Length) < .6 ? 1 : 2) && c.Position.Y < y1 - 3 && Math.Abs(one.Length + two.Length - len) < .1, $"bears {weigh * .8:0.00} t, crate {weigh:0.00} t, pieces {one?.Length:0.0} and {two?.Length:0.0}, crate {y1 - c.Position.Y:0.0} lower");
            atlas.RopeBroke -= heard; Clear(); yield return .05;
            // one end is somewhere else altogether from one step to the next: the ropes tear once each and that is that
            { var one1 = Crate(40, 12, 0, 1); var two2 = Crate(46, 12, 0, 1); one1.IsAnchored = true; for (int k = 0; k < 9; k++) atlas.AddRope(Flax(), RopeEnd.ToBody(one1.Id, new Vec3d(.5, .1 + k * .1, .5), new BlockPos(0, 0, 0, 0)), RopeEnd.ToBody(two2.Id, new Vec3d(.5, .1 + k * .1, .5), new BlockPos(0, 0, 0, 0)), 7, 7); Run(1); int had = atlas.Ropes.Count; Place(two2, two2.Position.AddCopy(80, 0, 30)); two2.IsAnchored = true; int told = 0; Action<IRope, IRope> tears = (x, y) => { if (told++ < 26) Log($"  tears {told}: {x.Length:0.00} [{x.A.Tie} {x.B.Tie}] at {x.PointAt(0).X - h.O.X:0.0} to {x.PointAt(x.Length).X - h.O.X:0.0} and {y.Length:0.00} [{y.A.Tie} {y.B.Tie}] {y.PointAt(0).X - h.O.X:0.0} to {y.PointAt(y.Length).X - h.O.X:0.0}, bore {y.Tension:0} {x.Tension:0}"); }; atlas.RopeBroke += tears; var sw = System.Diagnostics.Stopwatch.StartNew(); Run(10); double ms = sw.Elapsed.TotalMilliseconds / 200; Check("a ship that is suddenly 85 blocks away tears its ropes once each", had == 9 && atlas.Ropes.Count is >= 9 and <= 18, $"{had} ropes became {atlas.Ropes.Count} pieces, a tick took {ms:0.0} ms"); atlas.RopeBroke -= tears; Clear(); yield return .05; }
            // the beam is broken away
            c = Crate(40, 12, 0, 1); IRope off = null; Action<IRope, bool> gone = (a, _) => off = a; atlas.RopeCameOff += gone; r = atlas.AddRope(Flax(), RopeEnd.ToWorld(knot, beam), RopeEnd.ToBody(c.Id, new Vec3d(.5, 1, .5), new BlockPos(0, 0, 0, 0)), len, len); Run(2);
            sapi.World.BlockAccessor.SetBlock(0, beam); Run(2); Check("without the block it was tied to, the knot is gone", off?.Id == r.Id && r.A.Tie == RopeTie.Loose && r.B.Tie == RopeTie.Body, $"ends {r.A.Tie} and {r.B.Tie}"); atlas.RopeCameOff -= gone;
            atlas.RemoveBody(c.Id); Run(1); Check("and without the crate the other one", r.B.Tie == RopeTie.Loose, $"{r.B.Tie}");
            void Bare(string when) { var line = r.GetType().GetProperty("Line", (System.Reflection.BindingFlags)62)?.GetValue(r) ?? r.GetType().GetField("Line", (System.Reflection.BindingFlags)62)?.GetValue(r); object F(string n) => line.GetType().GetField(n, (System.Reflection.BindingFlags)62)?.GetValue(line); double G(object v, string n) => Convert.ToDouble(v.GetType().GetField(n, (System.Reflection.BindingFlags)62)?.GetValue(v) ?? v.GetType().GetProperty(n)?.GetValue(v)); var P = ((Array)F("P")).Cast<object>().Select(v => new Vec3d(G(v, "X"), G(v, "Y"), G(v, "Z"))).ToArray(); var V = ((Array)F("V")).Cast<object>().Select(v => new Vec3d(G(v, "X"), G(v, "Y"), G(v, "Z"))).ToArray(); var mask = (int[])F("mask"); var load = (double[])F("Load"); Log($"  loose rope {when}, length {r.Length:0.00}, asleep {F("Asleep")}, end A {r.A.Tie} B {r.B.Tie}: {string.Join(" ", P.Select((q, k) => FormattableString.Invariant($"[{q.X - h.O.X:0.00} {q.Y - h.O.Y - 1:0.00} {q.Z - h.O.Z:0.00} m{mask[k]} v{V[k].Length():0.00}{(k < load.Length ? $" {load[k]:0}N" : "")}]")))}"); }
            Run(20); Bare("20 s"); Run(20); Bare("40 s");
            Run(1); double low = double.MaxValue, high = double.MinValue; for (double s = 0; s <= r.Length; s += .25) { double y = r.PointAt(s).Y; low = Math.Min(low, y); high = Math.Max(high, y); }
            Check("the loose rope sinks and lies on the bottom of the pool", high < h.O.Y + 1.7 && low > h.O.Y + .9, $"from {low - h.O.Y - 1:0.00} to {high - h.O.Y - 1:0.00} above the bottom"); Clear(); yield return .05;
            // a stay as long as a tall balloon needs: one straight piece, longer than any piece of a rope that bends
            beam = Stone(40, 34, 0); knot = Mid(beam, -.02); c = Crate(40, 14, 0, 2); Place(c, c.Position + (knot.AddCopy(0, -18, 0) - c.LocalToWorld(top)));
            var straight = Flax(12); var stay = atlas.AddRope(new RopeSpec { Kind = straight.Kind, Texture = straight.Texture, Breaks = straight.Breaks, KgPerBlock = straight.KgPerBlock, Stretch = straight.Stretch, Straight = true }, RopeEnd.ToWorld(knot, beam), RopeEnd.ToBody(c.Id, top, new BlockPos(0, 1, 0, 0)), 18, 20, new[] { knot, c.LocalToWorld(top) });
            Run(10); Check("a stay of eighteen blocks can be tied and carries the crate", stay != null && Math.Abs(stay.Tension - c.Mass * G) < c.Mass * G * .03, $"{(stay == null ? "refused" : $"{stay.Tension:0} N")}, crate weighs {c.Mass * G:0} N");
            if (stay != null) { double y2 = c.Position.Y; atlas.TieRope(stay.Id, false, null); Run(1.5); Check("let go at the top, it is an ordinary rope that falls with the crate", !stay.Spec.Straight && c.Position.Y < y2 - 3 && Math.Abs(stay.Length - 18) < .1, $"crate {y2 - c.Position.Y:0.0} lower, {stay.Length:0.0} long"); }
            Clear(); yield return .05;
        }

        // an airship on a rope in the wind: it stays, the rope pulls as hard as the wind; without the rope it is gone
        IEnumerable<double> Mooring()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var s = Flyer(45, h.Surface, 0); Up(s, 12);
            var post = Stone((int)(s.Body.Position.X - h.O.X) + 2, 0, 0, "game:log-placed-oak-ud"); /* rock with nothing round it falls down in this game */ var bow = new Vec3d(s.Bow.Normali.X * 7 + .5, .5, .5); BlockPos cell = null; foreach (var p in s.Body.GetBlockPositions()) if (p.Y == s.Body.GetBlockPositions().Min(q => q.Y) && (cell == null || p.X > cell.X)) cell = p.Copy();
            var ring = new Vec3d(cell.X + .5, cell.Y - .03, cell.Z + .5); double far = Mid(post, 1.03).DistanceTo(s.Body.LocalToWorld(ring)) * 1.25;
            var r = atlas.AddRope(Flax(), RopeEnd.ToWorld(Mid(post, 1.03), post), RopeEnd.ToBody(s.Body.Id, ring, cell), far, far + 10); Blow(_ => new Vec3d(5, 0, 0)); Run(240); double most = 0, away = 0, pull = 0, wind = 0; int n = 0; Run(60, () => { most = Math.Max(most, r.Tension); Vec3d a = Mid(post, 1.03), z = s.Body.LocalToWorld(ring), d = z - a; pull += r.Tension * Math.Sqrt(d.X * d.X + d.Z * d.Z) / d.Length(); wind += Math.Sqrt(Math.Pow(s.Body.Drag.X, 2) + Math.Pow(s.Body.Drag.Z, 2)); n++; away = Math.Max(away, Mid(post).DistanceTo(s.Body.LocalToWorld(ring))); });
            wind /= n;
            Check("a moored airship stays where it is in the wind", away < far * (1 + .08 * r.Strain) + .6 && V(s) < .5, $"rope {r.Length:0.0} blocks, ring {away:0.0} from the post, drifting {V(s):0.00} blocks/s in a wind of 5"); yield return .05;
            Check("and along the ground the rope pulls as hard as the wind", Math.Abs(pull / n - wind) < wind * .15 && r.Strain < .8, $"{pull / n:0} N on average, wind {wind:0} N, {most:0} N at most along the rope, {r.Strain * 100:0} percent of what it bears");
            Check("it is still flying, level", s.Flying && Tilt(s.Body) < 6, $"tilt {Tilt(s.Body):0.0}, {s.Height(sapi.World.BlockAccessor):0.0} up");
            // hauled in, the ship comes closer
            Action<IRope, IRope> snapped = (_, _) => Log($"  parted at {r.Tension:0} N"); Action<IRope, bool> slipped = (q, a) => Log($"  came off at end {(a ? "A" : "B")}, ship {s.Height(sapi.World.BlockAccessor):0.0} up"); atlas.RopeBroke += snapped; atlas.RopeCameOff += slipped;
            Blow(_ => new Vec3d(.4, 0, 0)); Run(120); for (int i = 0; i < 36; i++) { atlas.SetRopeLength(r.Id, far - i / 12.0, far + 10); Run(.1); } Run(15); Check("hauled in three blocks, it comes closer", Mid(post).DistanceTo(s.Body.LocalToWorld(ring)) < far - 2.4, $"ring {Mid(post).DistanceTo(s.Body.LocalToWorld(ring)):0.0} from the post"); yield return .05;
            r.Note = "tied by the robot"; sapi.WorldManager.SaveGame.StoreData("robot.rope", System.Text.Encoding.UTF8.GetBytes(r.Id.ToString())); yield return 1;
        }
        // as a player moors: from the rail, over it and down to a post beside the ship, with the balloon on ropes of its own
        IEnumerable<double> OverTheRail()
        {
            foreach (var (dx, dz) in new[] { (3, 5), (-6, 4), (8, 1), (3, -7) })
            {
                Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface + 1, 0, 1, true); Up(s, 12); var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm"));
                var post = Stone(45 + dx, 1, dz, "game:log-placed-oak-ud"); var foot = Mid(post, 1.04); BlockPos rail = new(hp.X - 2, hp.Y, hp.Z + 2, 0); var knot = new Vec3d(rail.X + .5, rail.Y + 1.04, rail.Z + .1); var top = s.Body.LocalToWorld(knot); 
                // as a hand leads it: over the rail, down beside the ship and to the post
                var way = new[] { top, s.Body.LocalToWorld(new Vec3d(knot.X, knot.Y + .2, rail.Z + 1.3)), s.Body.LocalToWorld(new Vec3d(knot.X, knot.Y - 2.4, rail.Z + 1.3)), foot }; double len = 0; for (int i = 1; i < way.Length; i++) len += way[i].DistanceTo(way[i - 1]);
                var r = atlas.AddRope(Flax(), RopeEnd.ToBody(s.Body.Id, knot, rail), RopeEnd.ToWorld(foot, post), len, 40, way); s.Man.Release(Holds.Place); s.SetSteam(0); s.SetRudder(0); Run(2); Blow(_ => new Vec3d(-3, 0, 0)); Run(150);
                var line = r.GetType().GetProperty("Line").GetValue(r); var load = (double[])line.GetType().GetField("Load").GetValue(line); double path = 0, longest = 0; int n = load.Length; for (int i = 0; i < n; i++) { double d = r.PointAt((i + 1) * r.Length / n).DistanceTo(r.PointAt(i * r.Length / n)); path += d; longest = Math.Max(longest, d * n / r.Length); }
                double now = s.Body.LocalToWorld(knot).DistanceTo(foot), may = len * (1 + .08 * r.Strain) + .05;
                Check($"tied over the rail to a post {dx} ahead and {dz} aside, she stays as near as the rope is long", now < may + .1 && r.B.Tie == RopeTie.World && r.A.Tie == RopeTie.Body, $"knot {now:0.0} from the post on {r.Length:0.0} blocks of rope, along the rope {path:0.0}, longest piece {longest * 100:0} percent, pulls {r.Tension:0} N, at the ship {load[0]:0} N, turned {Heading(s):0}, tilt {Tilt(s.Body):0.0}");
                if (now > may + .1) Log(FormattableStringFactory("  points from the ship: " + string.Join(" ", Enumerable.Range(0, n + 1).Select(i => { var q = s.Body.WorldToLocal(r.PointAt(i * r.Length / n)); return FormattableString.Invariant($"{q.X - hp.X:0.0},{q.Y - hp.Y:0.0},{q.Z - hp.Z:0.0}{(i < n ? $"({load[i]:0})" : "")}"); }))));
                yield return .05;
            }
            Clear();
        }

        // somebody steams off with the rope still tied: slack at first, then tethered, or the rope parts
        IEnumerable<double> Tethered()
        {
            RopeSpec Of(string kind) => ((RopeWerks.ItemCoil)sapi.World.GetItem(new Vintagestory.API.Common.AssetLocation("ropewerks:coil-" + kind))).Spec;
            foreach (var (kind, ropes, steam, long1, gently, holds) in new[] { ("flax", 1, .25, 20.0, false, true), ("flax", 1, 1.0, 20.0, false, true), ("flax", 1, 1.0, 20.0, true, true), ("iron", 1, .3, 20.0, false, true), ("iron", 1, 1.0, 20.0, true, true), ("steel", 1, 1.0, 20.0, true, true), ("flax", 1, 1.0, 55.0, false, true), ("reed", 1, .25, 20.0, false, false) })
            {
                Clear(); Blow(_ => new Vec3d()); var s = Flyer(45, h.Surface + 1, 0, 1, true); Up(s, 12); var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); var spec = Of(kind); var list = new List<IRope>(); var foot = new Vec3d();
                for (int i = 0; i < ropes; i++)
                {
                    int side = i == 0 ? 2 : -2; var post = Stone(45, 1, i == 0 ? 5 : -5, "game:rock-granite"); foot = Mid(post, 1.04); BlockPos rail = new(hp.X - 2, hp.Y, hp.Z + side, 0); var knot = new Vec3d(rail.X + .5, rail.Y + 1.04, rail.Z + .5);
                    list.Add(atlas.AddRope(spec, RopeEnd.ToBody(s.Body.Id, knot, rail), RopeEnd.ToWorld(foot, post), long1, long1, new[] { s.Body.LocalToWorld(knot), s.Body.LocalToWorld(new Vec3d(knot.X, knot.Y - 1, rail.Z + .5 + Math.Sign(side) * .8)), foot }));
                }
                Run(2); bool parted = false; double when = 0; Action<IRope, IRope> snap = (_, _) => { if (!parted) when = clock; parted = true; }; atlas.RopeBroke += snap;
                double t0 = clock, taut = 0, most = 0, fast = 0, far = 0, high = s.Body.Position.Y; var from = s.Body.Position.Clone(); s.SetSteam(gently ? .1 : steam); s.SetRudder(0);
                Run(gently ? 120 : 90, () => { if (parted) return; if (gently && taut > 0 && clock > taut + 12) s.SetSteam(Math.Min(steam, .1 + (clock - taut - 12) / 30)); double pull = list.Max(r => r.Tension); if (taut == 0 && pull > 2000) taut = clock; most = Math.Max(most, pull); if (taut == 0) fast = Math.Max(fast, V(s)); far = Math.Max(far, list.Max(r => r.PointAt(0).DistanceTo(r.PointAt(r.Length)))); });
                double settled = V(s), thrust = s.Thrust; double end = parted ? 0 : list[0].Tension; double circled = 0, was = 0; bool first = true;
                if (!parted && steam < .6) { s.SetRudder(.6); Run(60, () => { if (parted) return; var p = s.Body.Position; double a = Math.Atan2(p.Z - foot.Z, p.X - foot.X); if (!first) circled += Math.Abs(GameMath.AngleRadDistance((float)was, (float)a)); (was, first) = (a, false); far = Math.Max(far, list[0].PointAt(0).DistanceTo(list[0].PointAt(list[0].Length))); most = Math.Max(most, list.Max(r => r.Tension)); }); }
                Check($"{ropes} {kind} of {long1} blocks at {steam * 100:0} percent steam, {(gently ? "taken up gently" : "straight off")}: {(holds ? "holds her" : "parts")}", parted != holds && (parted || far < long1 * (1 + spec.Stretch) + .7), $"slack for {(taut == 0 ? 0 : taut - t0):0.0} s and up to {fast:0.0} blocks/s, at most {most / 9810:0.0} of {spec.Breaks / 9810:0.0} t on one rope, {(parted ? $"parted after {when - t0:0.0} s" : $"never more than {far:0.0} from the post, then {settled:0.00} blocks/s with {thrust / 9810:0.0} t of thrust and {end / 9810:0.0} t on the rope{(steam < .6 ? $"; with the rudder over she went {circled * 57.3:0} degrees round the post in a minute" : "")}")}, tilt {Tilt(s.Body):0}");
                atlas.RopeBroke -= snap; yield return .05;
            }
            Clear();
        }

        IEnumerable<double> StillMoored()
        {
            yield return 1; var id = Guid.Parse(System.Text.Encoding.UTF8.GetString(sapi.WorldManager.SaveGame.GetData("robot.rope"))); var r = atlas.GetRope(id); var b = r == null || r.B.Tie != RopeTie.Body ? null : atlas.GetBody(r.B.BodyId);
            Check("after a restart it is still moored", r != null && b != null && r.A.Tie == RopeTie.World && r.Full - r.Length > 12 && r.Note == "tied by the robot" && r.A.At.DistanceTo(b.LocalToWorld(r.B.At)) < r.Length * 1.05 + .3, $"rope {r?.Length:0.0} of {r?.Full:0.0} blocks, ends {r?.A.Tie} and {r?.B.Tie}, {b?.BlockCount} blocks on it");
            if (b == null) yield break; Blow(_ => new Vec3d(3, 0, 0)); var s = yard.Get(b.Id); var p0 = b.Position.Clone(); atlas.RemoveRope(id); Run(90); Check("cast off, the wind takes it", b.Position.DistanceTo(p0) > 12, $"{b.Position.DistanceTo(p0):0} blocks in a minute and a half"); Clear();
        }

        // ropes meet ships and ground: over a rail, across a deck, off a cliff
        IEnumerable<double> Draped()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var s = Flyer(45, h.Surface, 0); Up(s, 12); var b = s.Body; double y0 = b.Position.Y;
            // tied inside at the rail on one side, thrown over the other: it has to lie across the deck and hang down outside
            var cell = b.GetBlockPositions().Where(p => b.GetBlockCode(p.X, p.Y, p.Z).Contains("horizonshulls:plywood-pine")).OrderBy(p => p.Z).ThenBy(p => Math.Abs(p.X - b.LocalCenterOfMass.X)).ThenByDescending(p => p.Y).First();
            var from = new Vec3d(cell.X + .5, cell.Y + 1.03, cell.Z + .5); double len = b.LocalToWorld(from).Y - h.Surface + 8; var start = b.LocalToWorld(from);
            var way = new List<Vec3d> { start }; for (double q = .5; q < 7; q += .5) way.Add(b.LocalToWorld(from.AddCopy(0, .8, q))); for (double d = .5; d < len - 7; d += .5) way.Add(b.LocalToWorld(from.AddCopy(0, .8 - d, 7)));
            var r = atlas.AddRope(Flax(), RopeEnd.ToBody(b.Id, from, cell), RopeEnd.Loose(), len, len, way); Run(25);
            int inside = 0; double deepest = 0; for (double q = .3; q <= r.Length; q += .1) { var l = b.WorldToLocal(r.PointAt(q)); int x = (int)Math.Floor(l.X), y = (int)Math.Floor(l.Y), z = (int)Math.Floor(l.Z); if (b.GetBlockCode(x, y, z)?.Contains("horizonshulls:plywood-pine") != true) continue; double deep = Math.Min(Math.Min(l.X - x, x + 1 - l.X), Math.Min(Math.Min(l.Y - y, y + 1 - l.Y), Math.Min(l.Z - z, z + 1 - l.Z))); deepest = Math.Max(deepest, deep); if (deep > .2) inside++; }
            var end = r.PointAt(r.Length); Check("a rope across the deck and over the rail stays outside the planks", inside == 0 && end.Y < b.LocalToWorld(from).Y - 3, $"{inside} spots inside, deepest {deepest:0.00}, its end hangs {b.LocalToWorld(from).Y - end.Y:0.0} below the rail"); yield return .05;
            Check("and the ship hardly notices", Math.Abs(b.Position.Y - y0) < .5 && Tilt(b) < 3, $"{b.Position.Y - y0:0.00} higher, tilt {Tilt(b):0.0}");
            // seventy-odd kilos each on a rope at the rail: three people climb, the ship lists a little and the burner carries them
            Clear(); yield return .05;
        }

        // the balloon as a body of its own on twelve ropes
        IEnumerable<double> Balloon()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var f = Flyer(45, h.Surface, 0); Up(f, 12); f.SetSteam(1); Run(150, () => Keep(f)); double whole = f.Speed; Clear(); yield return .1;
            var ba = sapi.World.BlockAccessor; Room(); var c = At(45, 0); int before = 0; ba.WalkBlocks(c.AddCopy(-26, 0, -14), c.AddCopy(26, 34, 14), (b, _, _, _) => { if (b.Id != 0 && !b.IsLiquid()) before++; }); int built = h.Airship(c, 1, 0, true); int ropes = atlas.Ropes.Count; built = -before; ba.WalkBlocks(c.AddCopy(-26, 0, -14), c.AddCopy(26, 34, 14), (b, _, _, _) => { if (b.Id != 0 && !b.IsLiquid()) built++; }); Run(.1);
            bool ok = yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); var bag = s?.Balloons.FirstOrDefault(); Check("casting off takes the balloon on its ropes along", ok && bag != null && s.Body.BlockCount + bag.BlockCount == built && atlas.Ropes.All(r => r.A.Tie == RopeTie.Body && r.B.Tie == RopeTie.Body), $"hull {s?.Body.BlockCount}, balloon {bag?.BlockCount} of {built} blocks, {ropes} ropes"); if (bag == null) yield break;
            Vec3d Rel() => s.Body.WorldToLocal(bag.LocalToWorld(new Vec3d())); double Sway(Vec3d a, Vec3d b) => a.DistanceTo(b); Run(20); var r0 = Rel(); Run(30); Check("at anchor it stands over the ship by itself", Sway(Rel(), r0) < 3 && !s.Flying, $"moved {Sway(Rel(), r0):0.00}, air {s.Celsius:0} degrees, {atlas.Ropes.Max(r => r.Tension):0} N on the tightest rope"); yield return .05;
            s.RaiseAnchor(); Up(s, 12); Run(25, () => Both(s)); double up = s.Height(ba), hull = (s.Body.Mass) * G, sum = Lifted(s, bag);
            Check("it lifts the hull by the ropes", s.Flying && up > 8 && Math.Abs(s.Body.LinearVelocity.Y) < .15, $"{up:0.0} up, moving {s.Body.LinearVelocity.Y:0.00}, tilt {Tilt(s.Body):0.0}");
            Check("and what the ropes pull upwards is the weight of the hull", Math.Abs(sum - hull) < hull * .04, $"{sum:0} N, hull weighs {hull:0} N, tightest rope {atlas.Ropes.Max(r => r.Strain) * 100:0} percent of what it bears"); yield return .05;
            double one = 0; if (whole > 0) one = whole; s.SetSteam(1); double lean = 0, tilt = 0, worst = 0; Run(150, () => { Both(s); lean = Math.Max(lean, Sway(Rel(), r0)); tilt = Math.Max(tilt, Tilt(s.Body)); worst = Math.Max(worst, atlas.Ropes.Max(r => r.Strain)); });
            Check("under full steam it flies as fast as one in a single piece", s.Speed > one * .9 && lean < 2.2 && tilt < 20 && atlas.Ropes.Count == ropes, $"{s.Speed:0.0} blocks/s, in one piece {one:0.0}, balloon at most {lean:0.00} out of place, tilt {tilt:0.0}, {worst * 100:0} percent on the tightest rope"); yield return .05;
            double h0 = Heading(s); s.SetRudder(.5); Run(60, () => { Both(s); lean = Math.Max(lean, Sway(Rel(), r0)); worst = Math.Max(worst, atlas.Ropes.Max(r => r.Strain)); }); double turned = Math.Abs(Diff(Heading(s), h0)), yaw = Math.Abs(Diff(HeadingOf(bag), HeadingOf(s.Body)));
            Check("it turns, and the balloon turns with it", turned > 25 && yaw < 8 && atlas.Ropes.Count == ropes, $"{turned:0} degrees in a minute, balloon {yaw:0.0} degrees behind"); s.SetRudder(0); s.SetSteam(0); Run(120, () => Both(s)); yield return .05;
            // one stay cut: it flies on. All cut: the balloon is gone
            atlas.RemoveRope(atlas.Ropes.First().Id); Run(30, () => Both(s)); Check("with one rope less it still flies", s.Flying && Tilt(s.Body) < 8, $"tilt {Tilt(s.Body):0.0}, tightest {atlas.Ropes.Max(r => r.Strain) * 100:0} percent"); yield return .05;
            // Brake forward way with reverse steam (the streamlined curved hull glides farther in calm air) before descending into the harbour pool.
            s.SetRudder(0); for (int k = 0; k < 25 && V(s) > .35; k++) { s.SetSteam(-.5); Run(1, () => Both(s)); } s.SetSteam(0);
            { var p = s.Body.Position.Clone(); foreach (var b in new List<ISubGridBody>(s.Balloons) { s.Body }) Place(b, b.Position.AddCopy(h.O.X + 45 - p.X, 0, h.O.Z - p.Z)); } Run(20, () => Both(s)); { var p = s.Body.Position.Clone(); foreach (var b in new List<ISubGridBody>(s.Balloons) { s.Body }) Place(b, b.Position.AddCopy(h.O.X + 45 - p.X, 0, h.O.Z - p.Z)); } s.Climb = -1; for (int i = 0; i < 120 && s.Flying; i++) Run(1); s.Climb = 0; { string leans = ""; for (int i = 0; i < 20; i++) { leans += $" {Tilt(s.Body):0}/{s.Celsius:0}"; Run(1); } Log($"  landed at {s.Body.Position.X - h.O.X:0.0} {s.Body.Position.Y - h.Surface:0.0} {s.Body.Position.Z - h.O.Z:0.0}, tilt and air second by second:{leans}"); } double tl = Tilt(s.Body); int left = s.Body.BlockCount + bag.BlockCount; var capAt = s.Body.LocalToWorld(new Vec3d(.5, .5, .5)); bool laid = yard.LayUp(null, s); yield return .3; int back = 0; var cells = new HashSet<BlockPos>();
            ba.WalkBlocks(new BlockPos(h.O.X - 5, h.Surface, h.O.Z - 40, 0), new BlockPos(h.O.X + 125, h.Surface + 40, h.O.Z + 40, 0), (b, x, y, z) => { if (b.Code?.Domain == "horizonshulls" || b.Code?.Path.Contains("axle") == true || b.Code?.Path.Contains("angledgears") == true) back++; });
            Check("landed, both turn back into blocks and the ropes stay tied", laid && atlas.GetAllBodies().Count == 0 && atlas.Ropes.Count == ropes - 1 && atlas.Ropes.All(r => r.A.Tie == RopeTie.World && r.B.Tie == RopeTie.World && Math.Abs(r.A.At.DistanceTo(r.B.At) - r.Length) < .05), $"laid up {laid}, tilt {tl:0.0}, {atlas.GetAllBodies().Count} bodies left, {atlas.Ropes.Count} ropes, {back} ship blocks near by of {left}"); yield return .05;
            if (!laid) yield break; BlockPos cap = null; ba.WalkBlocks(capAt.AsBlockPos.AddCopy(-4, -3, -4), capAt.AsBlockPos.AddCopy(4, 3, 4), (b, x, y, z) => { if (b.Code?.ToString() == "horizonshulls:capstan") cap = new BlockPos(x, y, z, 0); }); ok = cap != null && yard.CastOff(null, cap, out s); Check("and it can be launched again", ok && s.Balloons.Count == 1, $"capstan {cap}, balloons {s?.Balloons.Count}"); if (!ok) yield break;
            s.RaiseAnchor(); var bag2 = s.Balloons[0]; int torn = 0; void Tore(IRope one, IRope two) { if (torn++ < 9) Log($"  TORE {clock:0.00}: strain {one.Strain:0.00} {two.Strain:0.00}, lengths {one.Length:0.00} {two.Length:0.00}, hull at {s.Body.Position.X - h.O.X:0.0} {s.Body.Position.Y - h.Surface:0.0} {s.Body.Position.Z - h.O.Z:0.0} moves {s.Body.LinearVelocity.Length():0.00} tilt {Tilt(s.Body):0.0}, balloon at {bag2.Position.X - h.O.X:0.0} {bag2.Position.Y - h.Surface:0.0} {bag2.Position.Z - h.O.Z:0.0} moves {bag2.LinearVelocity.Length():0.00} tilt {Tilt(bag2):0.0}, air {s.Celsius:0}, lifts {s.Lift:0} of {s.Mass:0} kg"); } atlas.RopeBroke += Tore; double c0 = clock; Log($"  launched at {clock:0.00}: hull {s.Body.Position.X - h.O.X:0.0} {s.Body.Position.Y - h.Surface:0.0} {s.Body.Position.Z - h.O.Z:0.0}, air {s.Celsius:0}, lifts {s.Lift:0} of {s.Mass:0} kg, {string.Join(" ", atlas.Ropes.Select(r => $"{r.Length:0.0}/{r.Tension:0}"))}"); double yc = s.Body.Position.Y; Up(s, 12); atlas.RopeBroke -= Tore; double yb = s.Body.Position.Y; int still = s.Balloons.Count, snapped = atlas.Ropes.Count(); Log($"  after going up {yb - yc:0.0}: balloons {still}, ropes {snapped}, bodies {atlas.GetAllBodies().Count}"); foreach (var r in atlas.Ropes) atlas.RemoveRope(r.Id);
            if (s.Balloons.Count == 0) { Check("the balloon is still there after going up", false, $"balloons {still} before the ropes were cut, ship went up {yb - yc:0.0}, {snapped} ropes before cutting, {atlas.GetAllBodies().Count} bodies, {string.Join(", ", atlas.GetAllBodies().Select(x => $"{x.Position.X - h.O.X:0} {x.Position.Y - h.Surface:0} {x.Position.Z - h.O.Z:0} bags {x.Bags.Count} blocks {x.BlockCount}"))}"); yield break; }
            bag = s.Balloons[0]; double y2 = bag.Position.Y; Run(3); Check("cut all ropes and the ship falls while the balloon leaps up", s.Body.Position.Y < yb - 2 && bag.Position.Y > y2 + 3, $"ship {s.Body.Position.Y - yb:0.0}, balloon {bag.Position.Y - y2:+0.0;-0.0}"); Clear(); yield return .05;
        }
        static double HeadingOf(ISubGridBody b) { var e = b.DirectionToWorld(new Vec3d(1, 0, 0)); return Math.Atan2(-e.Z, e.X) * 180 / Math.PI; }
        double Lifted(Ship s, ISubGridBody bag) { double sum = 0; foreach (var r in atlas.Ropes) { var low = s.Body.LocalToWorld(r.A.BodyId == s.Body.Id ? r.A.At : r.B.At); var top = bag.LocalToWorld(r.A.BodyId == bag.Id ? r.A.At : r.B.At); sum += r.Tension * (top.Y - low.Y) / top.DistanceTo(low); } return sum; }
        BlockPos Find(string start) { BlockPos f = null; sapi.World.BlockAccessor.WalkBlocks(new BlockPos(h.O.X + 12, h.Surface - 1, h.O.Z - 40, 0), new BlockPos(h.O.X + 125, h.Surface + 12, h.O.Z + 40, 0), (b, x, y, z) => { if (b.Code?.ToString().StartsWith(start) == true) f ??= new BlockPos(x, y, z, 0); }); return f; }
        /// <summary>Keeps ship and balloon together over the loaded part of the world.</summary>
        void Both(Ship s)
        {
            var p = s.Body.Position; double x = p.X - h.O.X, z = p.Z - h.O.Z, dx = x > 110 ? -80 : x < 0 ? 80 : 0, dz = z > 40 ? -60 : z < -40 ? 60 : 0; if (dx == 0 && dz == 0) return;
            foreach (var b in new List<ISubGridBody>(s.Balloons) { s.Body }) Place(b, b.Position.AddCopy(dx, 0, dz));
        }

        // what it costs the server
        IEnumerable<double> RopeCost()
        {
            Clear(); Blow(_ => new Vec3d(2, 0, 0)); yield return .1; var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem"); var tick = sys.GetType().GetMethod("OnServerTick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            double Ms(int n) { var t = new List<double>(); for (int i = 0; i < n; i++) { long a = Stopwatch.GetTimestamp(); tick.Invoke(sys, new object[] { .05f }); t.Add(Stopwatch.GetElapsedTime(a).TotalMilliseconds); } t.Sort(); return t[t.Count / 2]; }
            var s = Flyer(45, h.Surface, 0); Up(s, 12); double whole = Ms(200); Clear(); yield return .05;
            s = Flyer(45, h.Surface, 0, 1, true); Up(s, 12); double roped = Ms(200); yield return .05;
            void Parts(string what, bool ship) { const System.Reflection.BindingFlags F = (System.Reflection.BindingFlags)62; var yardOf = sys.GetType().GetField("ropes", F).GetValue(sys); var asm = sys.GetType().Assembly; object land = sys.GetType().GetField("land", F).GetValue(sys); var said = new List<string>(); void T(string n, Action a) { a(); long t0 = Stopwatch.GetTimestamp(); for (int i = 0; i < 60; i++) a(); said.Add($"{n} {Stopwatch.GetElapsedTime(t0).TotalMilliseconds / 60:0.000}"); } var st = yardOf.GetType().GetMethod("Step", F); var stArgs = st.GetParameters().Length == 2 ? new object[] { .0001, null } : new object[] { .0001 }; var prof = (Dictionary<string, double>)yardOf.GetType().GetField("Prof", F)?.GetValue(null); prof?.Clear(); T("ropes a step", () => st.Invoke(yardOf, stArgs)); if (prof != null) said.Add("(" + string.Join(", ", prof.Select(q => $"{q.Key} {q.Value / 61:0.000}")) + ")"); var tell = yardOf.GetType().GetMethod("Tell", F); double tm = 1e6; T("tell", () => tell.Invoke(yardOf, new object[] { tm += .05 }));
                if (ship) foreach (var b in atlas.GetAllBodies()) { var near = Array.CreateInstance(b.GetType(), 1); var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(b.GetType())); foreach (var o in atlas.GetAllBodies()) if (o != b) list.Add(o); object M(string t, string m, params object[] args) => asm.GetType("AtlasCore.Physics." + t).GetMethods(F).First(x => x.Name == m && x.GetParameters().Length == args.Length).Invoke(null, args); var rot = b.GetType().GetProperty("RotationQuat").GetValue(b); var wfType = asm.GetType("AtlasCore.Physics.WaveFrame"); object wf = wfType != null ? Activator.CreateInstance(wfType) : null; T($"[{b.BlockCount} blocks: ground", () => M("GroundContacts", "Solve", b, sapi.World, land, list, .025)); T("collision", () => M("BodyContacts", "Resolve", b, b.Position, rot, sapi.World, land, list)); T("forces", () => { if (wf != null) M("Forces", "Apply", b, sapi.World, land, Array.CreateInstance(typeof(IBuoyancyField), 0), wf, .0001); else M("Forces", "Apply", b, sapi.World, land, Array.CreateInstance(typeof(IBuoyancyField), 0), .0001); }); said[^1] += "]"; }
                Log($"  {what}: {string.Join(", ", said)}"); }
            Parts("balloon on ropes", true); Check("a balloon on ropes costs the server little more than one built in", roped < 9, $"{whole:0.00} ms a tick in one piece, {roped:0.00} on twelve ropes, of 50"); Clear();
            var beam = new List<IRope>(); for (int i = 0; i < 20; i++) { var p = Stone(30 + i, 24, i % 5 * 3 - 6); beam.Add(atlas.AddRope(Flax(), RopeEnd.ToWorld(Mid(p, -.03), p), RopeEnd.Loose(), 30, 30)); } Run(3); double hang = Ms(200); yield return .05; Parts("twenty ropes", false);
            foreach (var r in beam) atlas.TieRope(r.Id, false, RopeEnd.Loose()); Run(40); double lie = Ms(300); Check("twenty long ropes in the wind, and lying about", hang < 9 && lie < 1.5, $"{hang:0.00} ms a tick hanging, {lie:0.00} once they lie still"); Clear();
            // #71 Idea #2 (distant coarse ropes) & Idea #5 (distant high-flying ships at 20 Hz)
            var obsField = sys.GetType().GetField("TestObserverPositions", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var skipProp = sys.GetType().GetProperty("DistantStepsSkipped", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                var beam2 = new List<IRope>(); for (int i = 0; i < 20; i++) { var p = At(30 + i, i % 5 * 3 - 6).AddCopy(0, 24, 0); beam2.Add(atlas.AddRope(Flax(), RopeEnd.ToWorld(Mid(p, -.03), p), RopeEnd.Loose(), 30, 30)); }
                // Also test negative coarse guards: a winch/drum rope and a two-end tied rope must stay fine at distance.
                var pDrum = Stone(52, 24, 0); var rDrum = atlas.AddRope(Flax(), RopeEnd.Loose(), RopeEnd.ToWorld(Mid(pDrum, -.03), pDrum), 30, 30);
                atlas.DriveRope(rDrum.Id, new RopeDrive { Holds = 60, OutAtMost = 60 });
                var pTieA = Stone(54, 24, 0); var pTieB = Stone(54, 1, 0);
                var rTied = atlas.AddRope(Flax(), RopeEnd.ToWorld(Mid(pTieA, -.03), pTieA), RopeEnd.ToWorld(Mid(pTieB, .5), pTieB), 30, 30);
                var ropeMid = At(40, 0).ToVec3d().Add(0, 12, 0);
                obsField?.SetValue(null, (Func<IEnumerable<Vec3d>>)(() => new[] { ropeMid.AddCopy(110, 0, 0) }));
                Run(2);
                int PcsOf(IRope rr) => ((Array)rr.GetType().GetProperty("Line").GetValue(rr).GetType().GetField("P").GetValue(rr.GetType().GetProperty("Line").GetValue(rr))).Length - 1;
                int farPcs = PcsOf(beam2[0]), drumFarPcs = PcsOf(rDrum), tiedFarPcs = PcsOf(rTied);
                // Critical #2 regression: Pack while coarse (17 pcs), Unpack, and normalize/Along to fine piece count without truncating length.
                var ropeType = beam2[0].GetType();
                var packed = ropeType.GetMethod("Pack").Invoke(beam2[0], null);
                var unpacked = (IRope)ropeType.GetMethod("Unpack", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).Invoke(null, new[] { packed });
                var uLine = unpacked.GetType().GetProperty("Line").GetValue(unpacked);
                var uPts = (Array)uLine.GetType().GetField("P").GetValue(uLine);
                int fineN = (int)uLine.GetType().GetMethod("PiecesFor", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).Invoke(null, new object[] { 30.0, false, false });
                var alongInt = ropeType.GetMethod("Along", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public, null, new[] { typeof(IReadOnlyList<>).MakeGenericType(uPts.GetType().GetElementType()), typeof(int) }, null);
                var normPts = (Array)alongInt.Invoke(null, new object[] { uPts, fineN });
                uLine.GetType().GetMethod("Lay").Invoke(uLine, new object[] { normPts });
                double normArc = 0; for (int i = 0; i < fineN; i++) normArc += unpacked.PointAt(i * (unpacked.Length / fineN)).DistanceTo(unpacked.PointAt((i + 1) * (unpacked.Length / fineN)));
                double tipErr = unpacked.PointAt(unpacked.Length).DistanceTo(beam2[0].PointAt(beam2[0].Length));
                // Remove the two guard ropes before timing the 20 coarse hanging ropes apples-to-apples against `hang`.
                atlas.RemoveRope(rDrum.Id); atlas.RemoveRope(rTied.Id);
                double hangFar = Ms(200);
                obsField?.SetValue(null, (Func<IEnumerable<Vec3d>>)(() => new[] { ropeMid.AddCopy(15, 0, 0) }));
                Run(2);
                int nearPcs = PcsOf(beam2[0]);
                Check("distant hanging ropes switch to coarse pieces (> 48 b) and restore fine pieces up close (< 40 b)",
                    farPcs <= 20 && nearPcs > 30 && hangFar < hang * 0.65,
                    $"far {farPcs} pcs ({hangFar:0.00} ms/tick) vs near {nearPcs} pcs ({hang:0.00} ms/tick)");
                Check("drum/winch and two-end tied ropes stay fine at range, and coarse unpack normalizes to full fine length",
                    drumFarPcs > 30 && tiedFarPcs > 30 && normPts.Length == fineN + 1 && normArc > 28.0 && tipErr < 0.05,
                    $"drumFar={drumFarPcs} pcs, tiedFar={tiedFarPcs} pcs, unpackedNorm={normPts.Length - 1} pcs arc={normArc:0.00} b tipErr={tipErr:0.000}");
                Clear();
                // Remove all floating stone anchor blocks at y+24 BEFORE launching the high-flying ship!
                for (int i = 0; i < 20; i++) sapi.World.BlockAccessor.SetBlock(0, At(30 + i, i % 5 * 3 - 6).AddCopy(0, 24, 0));
                sapi.World.BlockAccessor.SetBlock(0, pDrum);
                sapi.World.BlockAccessor.SetBlock(0, pTieA);
                sapi.World.BlockAccessor.SetBlock(0, pTieB);

                // Idea #5: lone high-flying distant airship (> 128 + R from all players) runs at 20 Hz with lower CPU and exact flight parity
                obsField?.SetValue(null, null);
                var sf = Flyer(45, h.Surface, 0); sf.RaiseAnchor(); Up(sf, 24); sf.SetSteam(1.0); sf.SetRudder(0);
                // Warm steam pressure first so both 40 Hz (near) and 20 Hz (far) 10s trials start with identical hot-engine thrust
                Run(15);
                var basePos = sf.Body.Position.Clone(); var baseRot = sf.Body.Rotation;
                sf.Body.SetPose(basePos, baseRot);
                Run(10);
                double spdNear = sf.Speed, distNear = sf.Body.Position.DistanceTo(basePos), altNear = sf.Body.Position.Y;
                double nearShipMs = Ms(200);
                long sk0 = (long)(skipProp?.GetValue(sys) ?? 0L);
                sf.Body.SetPose(basePos, baseRot);
                obsField?.SetValue(null, (Func<IEnumerable<Vec3d>>)(() => new[] { sf.Body.Position.AddCopy(260, 0, 0) }));
                Run(10);
                double spdFar = sf.Speed, distFar = sf.Body.Position.DistanceTo(basePos), altFar = sf.Body.Position.Y;
                double farShipMs = Ms(200);
                long sk1 = (long)(skipProp?.GetValue(sys) ?? 0L);
                obsField?.SetValue(null, (Func<IEnumerable<Vec3d>>)(() => new[] { sf.Body.Position.AddCopy(20, 0, 0) }));
                long sk2a = (long)(skipProp?.GetValue(sys) ?? 0L);
                Run(1);
                long sk2b = (long)(skipProp?.GetValue(sys) ?? 0L);
                Check("a lone high-flying distant airship steps at 20 Hz, saves CPU, matches flight, and reverts to 40 Hz up close",
                    sk1 - sk0 >= 380 && sk2b == sk2a && farShipMs <= nearShipMs * 0.80 && Math.Abs(spdFar - spdNear) < 0.3 && Math.Abs(distFar - distNear) < 1.5 && Math.Abs(altFar - altNear) < 1.0,
                    $"skipped={sk1 - sk0} (near +{sk2b - sk2a}), near={nearShipMs:0.000} ms/tick vs far={farShipMs:0.000} ms/tick, spd={spdNear:0.00}/{spdFar:0.00}, dist={distNear:0.0}/{distFar:0.0}, alt={altNear:0.0}/{altFar:0.0}");

                // Idea #5 negative boundary checks: dry solid terrain (no water!), nearby body, and tethered rope must all block 20 Hz deferral.
                sf.Body.SetPose(basePos, baseRot); sf.SetSteam(0);
                obsField?.SetValue(null, (Func<IEnumerable<Vec3d>>)(() => new[] { sf.Body.Position.AddCopy(260, 0, 0) }));
                // 1) Dry solid stone block 4 blocks beneath the hull (far above water!)
                int dryX = (int)Math.Floor(sf.Body.Position.X), dryY = (int)Math.Floor(sf.Body.Position.Y - 4), dryZ = (int)Math.Floor(sf.Body.Position.Z);
                var dryPos = new BlockPos(dryX, dryY, dryZ, 0);
                sapi.World.BlockAccessor.SetBlock(h.Id("game:rock-granite"), dryPos);
                long skDry0 = (long)(skipProp?.GetValue(sys) ?? 0L);
                Run(1);
                long skDry1 = (long)(skipProp?.GetValue(sys) ?? 0L);
                sapi.World.BlockAccessor.SetBlock(0, dryPos);

                // 2) Tethered rope attached to the distant ship
                sf.Body.SetPose(basePos, baseRot);
                var c0 = sf.Body.GetBlockPositions()[0];
                var tether = atlas.AddRope(Flax(), RopeEnd.ToBody(sf.Body.Id, new Vec3d(c0.X + .5, c0.Y + .5, c0.Z + .5), c0), RopeEnd.Loose(), 10, 10);
                long skRope0 = (long)(skipProp?.GetValue(sys) ?? 0L);
                Run(1);
                long skRope1 = (long)(skipProp?.GetValue(sys) ?? 0L);
                atlas.RemoveRope(tether.Id);

                // 3) Second body nearby (within Near() radius)
                sf.Body.SetPose(basePos, baseRot);
                var nearBody = atlas.CreateBody("near-probe", basePos.AddCopy(6, 0, 0));
                nearBody.SetBlock(0, 0, 0, "game:rock-granite"); nearBody.IsAnchored = true;
                long skNearB0 = (long)(skipProp?.GetValue(sys) ?? 0L);
                Run(1);
                long skNearB1 = (long)(skipProp?.GetValue(sys) ?? 0L);
                atlas.RemoveBody(nearBody.Id);

                Check("Idea #5 deferral stops near dry solid terrain, with a tethered rope, or near another body",
                    skDry1 == skDry0 && skRope1 == skRope0 && skNearB1 == skNearB0,
                    $"drySolid=+{skDry1 - skDry0}, tethered=+{skRope1 - skRope0}, nearBody=+{skNearB1 - skNearB0}");
                Clear();
            }
            finally
            {
                obsField?.SetValue(null, null);
                for (int i = 0; i < 20; i++) sapi.World.BlockAccessor.SetBlock(0, At(30 + i, i % 5 * 3 - 6).AddCopy(0, 24, 0));
                sapi.World.BlockAccessor.SetBlock(0, At(52, 0).AddCopy(0, 24, 0));
                sapi.World.BlockAccessor.SetBlock(0, At(54, 0).AddCopy(0, 24, 0));
                sapi.World.BlockAccessor.SetBlock(0, At(54, 0).AddCopy(0, 1, 0));
            }
        }

        // ---- for the player robot

        void Hand(IServerPlayer p, params (string Code, double Blocks)[] coils)
        {
            p.WorldData.CurrentGameMode = EnumGameMode.Survival; p.WorldData.FreeMove = p.WorldData.NoClip = false; p.BroadcastPlayerData(); var bar = p.InventoryManager.GetHotbarInventory();
            for (int i = 0; i < 10; i++) { bar[i].Itemstack = null; if (i < coils.Length) { bar[i].Itemstack = new ItemStack(sapi.World.GetItem(new AssetLocation("ropewerks", coils[i].Code))); bar[i].Itemstack.Attributes.SetDouble("blocks", coils[i].Blocks); } bar[i].MarkDirty(); }
        }

        /// <summary>A tower on the quay to climb down from, and a post beside it.</summary>
        IEnumerable<double> Tower(IServerPlayer p)
        {
            Clear(); Blow(_ => new Vec3d()); for (int x = -6; x <= -4; x++) for (int z = 10; z <= 12; z++) for (int y = 1; y <= 9; y++) Stone(x, y, z);
            foreach (int y in new[] { 1, 2 }) Stone(-5, y, 19, "game:log-placed-oak-ud"); Hand(p, ("coil-flax", 24), ("ladder-flax", 14));
            p.Entity.TeleportToDouble(h.O.X - 4.5, h.Surface + 10.1, h.O.Z + 11.5); yield return 1; Log($"TOWER READY");
        }

        /// <summary>An airship with its balloon on ropes, parked in a breeze over the far shore, and a post under it. It climbs in still air and in the middle of the shore, so that it is over land when the breeze comes and the rope has land to lie on.</summary>
        IEnumerable<double> Park(IServerPlayer p)
        {
            Clear(); Blow(_ => new Vec3d()); foreach (int y in new[] { 1, 2 }) Stone(110, y, 1, "game:log-placed-oak-ud"); var s = Flyer(107, h.Surface + 1, -4, 1.12, true); /* the balloon of the harbour's own ship: it is hot in this world */ if (s == null) { Log($"FAIL no ship"); yield break; }
            yield return 2; s.Climb = 1; for (int i = 0; i < 160 && s.Height(sapi.World.BlockAccessor) < 7.5; i++) yield return .5; s.Climb = 0; yield return 5; var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); var at = s.Body.LocalToWorld(new Vec3d(hp.X - 1.2, hp.Y + .1, hp.Z + .5));
            // an ordinary ladder on a light post amidships
            var rung = sapi.World.Blocks.First(q => q.Code?.Path.StartsWith("ladder-wood") == true && q.CollisionBoxes?.FirstOrDefault() is { } k && k.Z1 < .1 && k.Z2 < .4);
            for (int y = 0; y < 5; y++) { s.Body.SetBlock(hp.X - 5, hp.Y + y, hp.Z - 1, "horizonshulls:plywood-kapok"); /* five oak logs weigh more than the ship */ s.Body.SetBlock(hp.X - 5, hp.Y + y, hp.Z, rung.Code.ToString()); }
            if (p != null) { Hand(p, ("coil-flax", 40), ("ladder-flax", 30)); p.Entity.TeleportToDouble(at.X, at.Y, at.Z); } s.Man.Hold(Holds.Place); yield return 1; Blow(_ => new Vec3d(-2, 0, 0)); yield return 3; Log($"PARKED {s.Height(sapi.World.BlockAccessor):0.0} up"); parked = s;
            while (atlas.GetBody(s.Body.Id) != null) yield return 1;
        }
        /// <summary>Left alone over a place in a breeze, with a ladder set up on deck: she stays up there.</summary>
        IEnumerable<double> Parked()
        {
            parked = null; var park = Park(null).GetEnumerator(); while (parked == null && park.MoveNext()) yield return park.Current; if (parked == null) yield break; var s = parked; var ba = sapi.World.BlockAccessor; double y0 = s.Body.Position.Y, low = 99, high = -99; var tale = new List<string>();
            for (int i = 0; i < 120; i++)
            {
                yield return .25; double up = s.Height(ba); low = Math.Min(low, up); high = Math.Max(high, up);
                if (i < 24 || i % 12 == 0) tale.Add(FormattableString.Invariant($"{(i + 1) * .25:0.0}s {up:0.0} up, y {s.Body.Position.Y - y0:0.0}, {s.Body.LinearVelocity.Y:0.0} b/s, {s.Celsius:0} degrees, lifts {s.Lift:0} of {s.Body.Mass:0}, flying {s.Flying}, climb {s.Climb}, on {s.Man.On}, balloon {(s.Balloons.Count > 0 ? s.Balloons[0].Position.Y - s.Body.Position.Y : 0):0.0} over her"));
            }
            Check("a ship left over a place stays up there", low > 4, $"between {low:0.0} and {high:0.0} up in half a minute"); foreach (var t in tale) Log(FormattableStringFactory("  " + t)); parked = null; Clear();
        }
        public static Ship parked;

        /// <summary>A ship that came down in a meadow: grass stands up through her deck, and the captain still reaches the capstan.</summary>
        IEnumerable<double> Meadow()
        {
            Clear(); var s = Flyer(30, h.Surface + 20, 0); yield return 2; var b = s.Body; var ba = sapi.World.BlockAccessor;
            // Square on the grid and at rest, so that every tuft stands where it is meant to.
            void Square() { b.LinearVelocity = new Vec3d(); b.AngularVelocity = new Vec3d(); var type = b.GetType(); type.GetProperty("RotationQuat").SetValue(b, type.Assembly.GetType("AtlasCore.Math.QuaternionD").GetMethod("FromAxisAngle").Invoke(null, new object[] { new Vec3d(0, 0, 1), 0.0 })); var o = b.LocalToWorld(new Vec3d()); Place(b, b.Position + new Vec3d(Math.Round(o.X) - o.X, Math.Round(o.Y) - o.Y, Math.Round(o.Z) - o.Z)); }
            Square(); var cap = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan"));
            Vec3d At(double x, double y, double z) => b.LocalToWorld(new Vec3d(cap.X + .5 + x, cap.Y + y, cap.Z + .5 + z)); var grass = sapi.World.GetBlock(new AssetLocation("game:flower-cowparsley-free")); var put = new List<BlockPos>();
            double far = 0; string Seen(Vec3d from, Vec3d to) { BlockSelection bs = null; EntitySelection es = null; sapi.World.RayTraceForSelection(from, to, ref bs, ref es); far = bs == null ? 99 : bs.Position.dimension == 0 && bs.Position.Z < sapi.WorldManager.MapSizeZ ? bs.Position.ToVec3d().Add(bs.HitPosition).DistanceTo(from) : b.LocalToWorld(new Vec3d(cap.X, cap.Y, cap.Z).Add(bs.HitPosition)).DistanceTo(from); return bs == null ? "nothing" : ba.GetBlock(bs.Position).Code.Path; }
            void Grow(Vec3d from, Vec3d to, double a, double z) { for (double t = a; t <= z; t += .05) { var p = (from + (to - from) * t).AsBlockPos; if (ba.GetBlock(p).Id == 0) { ba.SetBlock(grass.Id, p); put.Add(p); } } } void Mow() { foreach (var p in put) ba.SetBlock(0, p); put.Clear(); }
            var (eye, aim) = (At(-2.3, 1.9, .1), At(.2, .5, -.02)); string bare = Seen(eye, aim); double iron = far; Grow(eye, aim, .35, 1); int n = put.Count; string through = Seen(eye, aim);
            Check("in a meadow the captain still reaches the capstan", grass.Id != 0 && n > 0 && bare == "capstan" && through == "capstan", $"without grass {bare}, with {n} tufts through the deck {through}");
            var (off, hull) = (At(0, 4, 7), At(0, -.5, .5)); Mow(); string side = Seen(off, hull); Grow(off, hull, .1, .5); string before = Seen(off, hull); Check("grass in front of a ship still hides her", put.Count > 0 && before == grass.Code.Path && side != grass.Code.Path, $"without grass {side}, with {put.Count} tufts before her {before}"); Mow();
            Grow(eye, aim, .35, 1); atlas.RemoveBody(b.Id); string alone = Seen(eye, aim); Check("and with the ship gone the grass is there to be cut, nearer than the capstan was", alone == grass.Code.Path && far < iron - .1, $"{alone} at {far:0.00}, the capstan at {iron:0.00}; {string.Join(" ", put.Select(p => $"{p.X - eye.X:0.00},{p.Y - eye.Y:0.00},{p.Z - eye.Z:0.00}"))}, a tuft is {grass.SelectionBoxes[0].Y2:0.00} high"); Mow(); Clear();
            // Flowers give way when she turns into blocks. Somebody's carrots do not.
            var crop = sapi.World.GetBlock(new AssetLocation("game:crop-carrot-7")); var row = new List<string>();
            foreach (var plant in new[] { grass, crop })
            {
                s = Flyer(30, h.Surface + 20, 0); yield return 1; b = s.Body; Square(); cap = b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan")); double y0 = b.LocalToWorld(new Vec3d(cap.X, cap.Y, cap.Z)).Y; var near = At(0, .5, 0).AsBlockPos; int low = b.GetBlockPositions().Min(p => p.Y);
                foreach (var p in b.GetBlockPositions().Where(p => p.Y <= low + 1)) { var q = b.LocalToWorld(new Vec3d(p.X + .5, p.Y + .5, p.Z + .5)).AsBlockPos; if (ba.GetBlock(q).Id == 0) { ba.SetBlock(plant.Id, q); put.Add(q); } }
                var stone = h.Id("game:rock-granite"); foreach (var p in b.GetBlockPositions().Where(p => p.Y == low)) ba.SetBlock(stone, b.LocalToWorld(new Vec3d(p.X + .5, p.Y - .5, p.Z + .5)).AsBlockPos);      // she lies on rock, in the flowers
                double over = s.Height(ba); int sown = put.Count; bool laid = yard.LayUp(null, s); BlockPos now = null; ba.WalkBlocks(near.AddCopy(-6, -4, -6), near.AddCopy(6, 4, 6), (k, x, y, z) => { if (k.Code?.Path == "capstan") now = new BlockPos(x, y, z, 0); }); int left = put.Count(p => ba.GetBlock(p).Id == plant.Id); double moved = now == null ? 99 : now.Y - y0;
                if (plant == grass) Check("on flowers she turns into blocks where she lies", sown > 20 && laid && Math.Abs(moved) < .1 && left == 0, $"{over:0.0} above the rock, {sown} flowers in her, turned {laid}, {moved:0.00} up, {left} flowers left"); else Check("carrots are not crushed", sown > 20 && left == sown, $"{over:0.0} above the rock, {sown} carrots, {left} left, turned {laid}, {moved:0.00} up");
                ba.WalkBlocks(near.AddCopy(-48, -12, -30), near.AddCopy(48, 48, 30), (k, x, y, z) => { if (k.Id != 0 && y > h.Surface + 6) ba.SetBlock(0, new BlockPos(x, y, z, 0)); }); put.Clear(); Clear(); yield return .5;
            }
        }
    }
}
