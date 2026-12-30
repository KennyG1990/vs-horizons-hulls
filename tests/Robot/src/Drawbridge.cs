using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>A drawbridge over the pool: a gatehouse, a deck on an axle, a winch over the gate, a far bank. Everything a player does here is done with their hands.</summary>
    public sealed partial class Robot
    {
        const string Boards = "game:planks-walnut-ud", Halves = "game:plankslab-walnut-down-free", Rock = "game:rock-granite", Iron = "game:metalblock-new-plain-iron";
        static readonly string[] NoTail = Array.Empty<string>(), StoneTail = { Rock, Rock }, IronTail = { Boards, Iron };
        /// <summary>One bridge. The axle runs along z through the middle of the blocks at x 0, the deck lies on x 1 to 7, a tail behind the axle on x -1 and below.</summary>
        sealed class Bridge
        {
            public ISubGridBody Deck; public Vec3d Pivot; public int Y; public BlockPos Foot; public readonly List<(BlockPos At, Somebody By)> Winches = new(); public readonly List<IRope> Ropes = new();
            /// <summary>How far it is up, in degrees. 0 lies flat, 90 stands.</summary>
            public double Up { get { var d = Deck.DirectionToWorld(new Vec3d(1, 0, 0)); return Math.Atan2(d.Y, d.X) * 180 / Math.PI; } }
            /// <summary>What its weight turns it down with, in newton metres.</summary>
            public double Down => Deck.Mass * G * (Deck.Position.X - Pivot.X);
            /// <summary>How far from the axle the straight line of a rope passes.</summary>
            public double Arm(IRope r) { Vec3d a = r.PointAt(r.Length * .3), d = r.PointAt(r.Length * .7) - a; return Math.Abs((a.X - Pivot.X) * d.Y - (a.Y - Pivot.Y) * d.X) / Math.Sqrt(d.X * d.X + d.Y * d.Y); }
            public Vec3d End => Deck.LocalToWorld(new Vec3d(8, 0, 2));
        }

        /// <summary>Gatehouse and far bank. The gap is six wide, and the last blocks of the deck lie on a ledge.</summary>
        void Banks(int x, int z, bool pit, string of = Rock)
        {
            var ba = sapi.World.BlockAccessor; int rock = h.Id(of), y = h.Surface + 3;
            void Set(int i, int j, int k, bool solid) { var p = new BlockPos(h.O.X + x + i, y + j, h.O.Z + z + k, 0); ba.SetBlock(solid ? rock : 0, p); if (solid) ba.SetBlock(0, p, BlockLayersAccess.Fluid); }
            for (int i = -7; i <= 13; i++) for (int k = -2; k <= 5; k++) for (int j = -3; j <= 12; j++)
            {
                bool wide = k is < 0 or > 3, solid = i is >= -7 and <= -1 ? j <= 0 || i == -1 && (wide || j >= 5) && j <= 8 : i == 7 ? j <= -1 : i >= 8 && j <= 0;
                if (pit && !wide && (i is -1 or -2) && j is <= 0 and >= -2) solid = false;                        // room for the tail to swing down into
                Set(i, j, k, solid);
            }
        }

        Bridge Span(int x, int z, string boards = Boards, string[] tail = null, bool old = false, double up = 0, double stop = 80)
        {
            tail ??= NoTail; Banks(x, z, tail.Length > 0); int y = h.Surface + 3; var foot = new BlockPos(h.O.X + x, y, h.O.Z + z, 0); var b = atlas.CreateBody("bridge", foot.ToVec3d());
            for (int i = -tail.Length; i <= 7; i++) for (int k = 0; k <= 3; k++) b.SetBlock(i, 0, k, i < 0 ? tail[-i - 1] : i == 0 ? Boards : boards);
            var bridge = new Bridge { Deck = b, Y = y, Foot = foot, Pivot = foot.ToVec3d().Add(.5, .5, 2) };
            Place(b, b.Position + (bridge.Pivot - b.LocalToWorld(new Vec3d(.5, .5, 2)))); if (up != 0) Raise(bridge, up);
            if (old) foreach (double k in new[] { 0.0, 4 }) atlas.TryCreateJoint(new JointSpec { Type = JointType.RevoluteHinge, BodyAId = b.Id, LocalAnchorA = new Vec3d(.5, .5, k), LocalAnchorB = foot.ToVec3d().Add(.5, .5, k), LocalAxisA = new Vec3d(0, 0, 1), Stiffness = 1 }, out _, out _);
            else atlas.TryCreateJoint(new JointSpec { Type = JointType.Axle, BodyAId = b.Id, LocalAnchorA = new Vec3d(.5, .5, 2), LocalAnchorB = bridge.Pivot, LocalAxisA = new Vec3d(0, 0, 1), LocalAxisB = new Vec3d(0, 0, 1), MinLimit = -Math.PI / 2, MaxLimit = stop * Math.PI / 180 }, out _, out _);
            return bridge;
        }

        /// <summary>Turned about its axle by hand, before the test begins.</summary>
        void Raise(Bridge b, double degrees)
        {
            var type = b.Deck.GetType(); var q = type.Assembly.GetType("AtlasCore.Math.QuaternionD").GetMethod("FromAxisAngle").Invoke(null, new object[] { new Vec3d(0, 0, 1), degrees * Math.PI / 180 });
            type.GetProperty("RotationQuat").SetValue(b.Deck, q); Place(b.Deck, b.Deck.Position + (b.Pivot - b.Deck.LocalToWorld(new Vec3d(.5, .5, 2)))); b.Deck.LinearVelocity = new Vec3d(); b.Deck.AngularVelocity = new Vec3d();
        }

        BlockWinch winchBlock;
        /// <summary>A winch on top of the wall over the gate, its chain led down to the outer end of the deck by hand.</summary>
        IRope Chain(Bridge b, int k, string material = "iron", int strands = 1, double slack = .1)
        {
            var ba = sapi.World.BlockAccessor; winchBlock = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-east")); var pos = b.Foot.AddCopy(-1, 9, k); ba.SetBlock(winchBlock.Id, pos); var who = Person("gatekeeper" + k, 990010 + k); who.Body.Pos.SetPos(pos.X - 1, pos.Y, pos.Z + .5);
            who.Slot.Itemstack = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + material))).Roll(20, strands); b.Winches.Add((pos, who)); int n = b.Winches.Count - 1; Click(b, n);
            var r = ((WinchEntity)ba.GetBlockEntity(pos)).Rope; if (r == null) return null; var ring = new Vec3d(7.5, b.Deck.GetBlockCode(7, 0, k).Contains("slab") ? .54 : 1.04, k + .5); var knot = b.Deck.LocalToWorld(ring); var drum = r.PointAt(r.Length); double far = drum.DistanceTo(knot);
            // Led there straight and tight, as by somebody who walked over with the end in their hand.
            var end = r.B; atlas.RemoveRope(r.Id); r = atlas.AddRope(r.Spec, RopeEnd.ToBody(b.Deck.Id, ring, new BlockPos(7, 0, k, 0)), end, far + slack, r.Full, new[] { knot, drum }); r.Note = WinchEntity.Mark; b.Ropes.Add(r); ((WinchEntity)ba.GetBlockEntity(pos)).Brake(true); return r;
        }
        /// <summary>Let down into its chains slowly, so that nothing jerks.</summary>
        void Settle(Bridge b) => Run(3, () => b.Deck.AngularVelocity = b.Deck.AngularVelocity * .3);
        BlockSelection Sel(Bridge b, int n) => new() { Position = b.Winches[n].At, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) };
        void Click(Bridge b, int n) { winchBlock.OnBlockInteractStart(sapi.World, b.Winches[n].By.Player, Sel(b, n)); winchBlock.OnBlockInteractStop(.1f, sapi.World, b.Winches[n].By.Player, Sel(b, n)); }
        bool Braked(Bridge b, int n) => (sapi.World.BlockAccessor.GetBlockEntity(b.Winches[n].At) as WinchEntity)?.Braked == true;
        /// <summary>Everybody at their crank for so long, or until the deck is up far enough.</summary>
        double Wind(Bridge b, double sec, double until = 999, Action each = null)
        {
            for (int n = 0; n < b.Winches.Count; n++) { winchBlock.OnBlockInteractStart(sapi.World, b.Winches[n].By.Player, Sel(b, n)); winchBlock.OnBlockInteractStep(1, sapi.World, b.Winches[n].By.Player, Sel(b, n)); }
            double t = 0; for (; t < sec - 1e-6 && b.Up < until; t += .05) Run(.05, each);
            for (int n = 0; n < b.Winches.Count; n++) winchBlock.OnBlockInteractStop((float)sec, sapi.World, b.Winches[n].By.Player, Sel(b, n));
            return t;
        }
        void Unbuild(Bridge b) { foreach (var (at, _) in b.Winches) sapi.World.BlockAccessor.SetBlock(0, at); Clear(); }
        string Where(Bridge b) { var p = b.Deck.LocalToWorld(new Vec3d(.5, .5, 2)) - b.Pivot; return FormattableString.Invariant($"{b.Up:0.0} degrees up, axle {p.Length():0.000} off, end {b.End.Y - b.Y:0.000} over the ledge, turning {b.Deck.AngularVelocity.Length() * 57.3:0.00} a second"); }

        /// <summary>Milliseconds that one server tick of physics takes, the best of five goes: whatever else the computer is doing only ever makes it longer.</summary>
        double Cost(int ticks) { double best = double.MaxValue; for (int i = 0; i < 5; i++) { var w = Stopwatch.StartNew(); Run(ticks / 100.0); best = Math.Min(best, w.Elapsed.TotalMilliseconds / (ticks / 5)); } return best; }

        /// <summary>For the record: the hinge there was before, made for steering axles, under a drawbridge.</summary>
        IEnumerable<double> OldHinge()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var b = Span(40, 0, old: true, up: 30); Run(5);
            Check("old hinge: lies flat on the far bank", Math.Abs(b.Up) < .5 && Math.Abs(b.End.Y - b.Y) < .05, $"{Where(b)}, {b.Deck.Mass / 1000:0.0} t"); Run(10); Check("old hinge: falls asleep there", b.Deck.IsSleeping, $"{Cost(400):0.000} ms a tick at rest"); Unbuild(b); yield return .05;
            foreach (double up in new[] { 20.0, 50, 80 })
            {
                b = Span(40, 0, Halves, old: true, up: up); var r = Chain(b, 1); Run(4); double u0 = b.Up, pull = 0, hand = 0, off = 0; int n = 0; Run(10, () => { pull += r.Tension; hand += b.Down / b.Arm(r); n++; off = Math.Max(off, (b.Deck.LocalToWorld(new Vec3d(.5, .5, 2)) - b.Pivot).Length()); });
                Check($"old hinge: hung at {up:0} degrees the chain pulls what the weight asks for", Math.Abs(pull / hand - 1) < .03 && Math.Abs(b.Up - u0) < .2, $"{pull / n / 9810:0.00} t, by hand {hand / n / 9810:0.00} t, went {b.Up - u0:0.00} degrees in 10 s, axle up to {off:0.000} off, {Cost(200):0.000} ms a tick"); Unbuild(b); yield return .05;
            }
            b = Span(40, 0, Halves, old: true, up: 30); b.Deck.AngularVelocity = new Vec3d(0, 0, 4); double most = 0; Run(3, () => most = Math.Max(most, b.Up)); Check("old hinge: thrown up, the wall over the gate stops it", most < 93, $"went to {most:0} degrees"); Unbuild(b); yield return .05;
            b = Span(40, 0, Halves, new[] { Iron, Iron }, old: true); Log($"tail {b.Deck.Mass / 1000:0} t, turns it down with {b.Down / 9810:0.0} tm"); double low = 0; Run(6, () => low = Math.Max(low, b.Up)); Check("old hinge: a tail too heavy tips it up, until the tail lies on the bottom of its pit", b.Up > 60 && b.Up < 100, $"{Where(b)}, at most {low:0}"); Unbuild(b); yield return .05;
        }

        static double Num(object o, string name) => Convert.ToDouble(o.GetType().GetProperty(name, (BindingFlags)62)?.GetValue(o) ?? o.GetType().GetField(name, (BindingFlags)62).GetValue(o));
        /// <summary>How long a deck takes to fall from one angle to flat, worked out from nothing but its blocks.</summary>
        double Book(Bridge b, double from)
        {
            double inertia = 0, moment = 0; foreach (var p in b.Deck.GetBlockPositions()) { double dx = p.X, m = b.Deck.GetBlockCode(p.X, p.Y, p.Z) is { } c && c.Contains("slab") ? 300 : 600; inertia += m * (dx * dx + 1 / 6.0); moment += m * G * dx; }
            double a = from * Math.PI / 180, w = 0, t = 0; for (; a > 0 && t < 60; t += .0005) { w += moment * Math.Cos(a) / inertia * .0005; a -= w * .0005; } return t;
        }

        // the deck by itself: falls, lies, sleeps; the chain pulls what the levers ask for; what one crank can raise, and what a counterweight does
        IEnumerable<double> Lowered()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var b = Span(40, 0, up: 60); double t0 = clock, book = Book(b, 60), fast = 0, over = 0, deep = 0; while (b.Up > .3 && clock - t0 < 20) { Run(.05); fast = Math.Max(fast, b.Deck.AngularVelocity.Length() * 7.5); } double took = clock - t0;
            for (int i = 0; i < 80; i++) { Run(.05); over = Math.Max(over, b.Up); deep = Math.Min(deep, b.End.Y - b.Y); }
            Check("let go at 60 degrees it falls as fast as its weight and length say", Math.Abs(took - book) < .15, $"{took:0.00} s, worked out {book:0.00} s, the end came down at {fast:0.0} blocks/s, {b.Deck.BlockCount} blocks, {b.Deck.Mass / 1000:0.0} t"); double a0 = b.Up, shake = 0; Run(10, () => shake = Math.Max(shake, Math.Abs(b.Up - a0)));
            Check("it lies flat across the gap with its end on the far bank, still, and falls asleep", Math.Abs(b.Up) < .2 && Math.Abs(b.End.Y - b.Y) < .02 && b.Deck.IsSleeping && b.Deck.OnGround && shake == 0, $"{Where(b)}, hopped {over:0.0} degrees when it hit, never deeper than {-deep:0.000} in the ledge, asleep {b.Deck.IsSleeping}"); yield return .05;
            for (int k = 0; k <= 3; k++) for (int j = 1; j <= 3; j++) sapi.World.BlockAccessor.SetBlock(0, b.Foot.AddCopy(7, -j, k)); Run(12); Check("the ledge is taken away: it wakes and hangs down into the moat", b.Up < -20, $"{Where(b)}, {b.Deck.SubmergedBlocks:0.0} blocks of it in the water, asleep {b.Deck.IsSleeping}"); Unbuild(b); yield return .05;
            foreach (double up in new[] { 12.0, 20, 50, 79 })
            {
                b = Span(40, 0, Halves, up: up); var r = Chain(b, 1); Settle(b); Run(4); double pull = r.Tension, hand = b.Down / b.Arm(r);
                Check($"hung at {up:0} degrees the chain pulls what the levers ask for", Math.Abs(pull / hand - 1) < .02 && Braked(b, 0) && b.Up > up - 4, $"at {b.Up:0.0} degrees {pull / 9810:0.00} t, worked out {hand / 9810:0.00} t: {b.Down / 9810:0.0} tm on a lever of {b.Arm(r):0.00} blocks"); Unbuild(b); yield return .05;
            }
            b = Span(40, 0, stop: 180); b.Deck.AngularVelocity = new Vec3d(0, 0, 4); double most = 0; Run(2, () => most = Math.Max(most, b.Up)); Check("thrown up, the wall over the gate stops it", most > 80 && most < 90.5, $"went to {most:0.0} degrees, then {Where(b)}"); Unbuild(b); yield return .05;
            // the crank against the weight, from flat, where it is hardest
            foreach (var (name, boards, tail, cranks) in new[] { ("slabs", Halves, NoTail, 1), ("slabs", Halves, new[] { Rock }, 1), ("slabs", Halves, StoneTail, 1), ("slabs", Halves, StoneTail, 2), ("planks", Boards, NoTail, 2), ("planks", Boards, StoneTail, 1), ("planks", Boards, IronTail, 1), ("planks", Boards, IronTail, 2) })
            {
                b = Span(40, 0, boards, tail); var r = Chain(b, cranks == 1 ? 1 : 0); if (cranks == 2) Chain(b, 3); Run(3); double need = b.Down / b.Arm(r) / 9810 / cranks, start = 0; double t = Wind(b, 2, each: () => start = Math.Max(start, r.Tension)) + Wind(b, 300, 79); bool up = b.Up > 78, should = need < 1.1; double u = b.Up; if (up) { Run(20); }
                Check($"{name}, {(tail.Length == 0 ? "no counterweight" : $"{tail.Length} rows of counterweight ({b.Deck.GetBlockCode(-tail.Length, 0, 1).Split(':')[1]})")}, {cranks} crank(s): {(should ? "comes up" : "too heavy")}", up == should && (!up || Math.Abs(b.Up - u) < 1.5), $"{b.Deck.Mass / 1000:0.0} t, each chain needs {need:0.00} t at the start and a crank gives 1.1, pulled {start / 9810:0.00}: {(up ? $"up to {u:0} degrees in {t:0} s, 20 s later {b.Up:0.0}" : $"stayed at {b.Up:0.0} degrees")}");
                Unbuild(b); yield return .05;
            }
            // how heavy is too heavy: a load on the outer end, a little more each time
            double most1 = -1, first = -1, lever = 0, own = 0; for (int kg = 0; kg <= 1500; kg += 50)
            {
                b = Span(40, 0, Halves, StoneTail); var r = Chain(b, 1); Run(2); Vec3d p = r.PointAt(0) - b.Pivot, d = r.PointAt(99) - r.PointAt(0); lever = Math.Abs(p.X * d.Y - p.Y * d.X) / Math.Sqrt(d.X * d.X + d.Y * d.Y); own = b.Down / G; Wind(b, 20, 5, () => b.Deck.AddForce(new Vec3d(0, -kg * G, 0), b.Deck.LocalToWorld(new Vec3d(7.5, .5, 2)))); bool came = b.Up > 4; Unbuild(b); if (came) most1 = kg; else { first = kg; break; }
            }
            double low1 = (own + most1 * 7) / lever / 1000, high1 = (own + first * 7) / lever / 1000; Check("what one crank can raise", most1 >= 0 && low1 > 1 && high1 < 1.9, $"a deck of slabs with stone behind it and {most1:0} kg at its outer end comes up, with {first:0} kg it does not. On a lever of {lever:0.00} blocks that is a pull of {low1:0.00} to {high1:0.00} t, a crank gives 1.1, and more when the balanced deck rocks");
        }

        // the brake at every angle for a minute, then off
        /// <summary>The brake comes off, and the weight of the bridge pulls the chain off the drum. It has to stay tight all the way down.</summary>
        /// <summary>A bridge whose winch has a windmill on its shaft: out of gear it comes down slowly by its own weight, in gear the mill pulls it up again. Twice, and once stopped half way.</summary>
        IEnumerable<double> Milled()
        {
            Clear(); Blow(_ => new Vec3d()); Gale(.6); yield return .1; var ba = sapi.World.BlockAccessor;
            foreach (var (what, boards, tail) in new[] { ("a light bridge with a counterweight", Halves, StoneTail), ("a heavy one with a counterweight of iron", Boards, IronTail), ("a light one without", Halves, NoTail) })
            {
                var b = Span(40, 0, boards, tail, up: 78); var r = Chain(b, 1); var w = b.Winches[0].At; var who = b.Winches[0].By; ba.SetBlock(h.Id("game:windmillrotor-wood-north"), w.AddCopy(0, 0, -6)); string why = ""; var axle = sapi.World.GetBlock(new AssetLocation("game:woodenaxle-ns")); bool put = true; for (int z = -5; z < 0; z++) put &= axle.TryPlaceBlock(sapi.World, who.Player, new ItemStack(axle), new BlockSelection { Position = w.AddCopy(0, 0, z), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref why); yield return .5;
                var len = typeof(Vintagestory.GameContent.Mechanics.BEBehaviorWindmillRotor).GetField("sailLength", (System.Reflection.BindingFlags)62); var rotor = ba.GetBlockEntity(w.AddCopy(0, 0, -6))?.GetBehavior<Vintagestory.GameContent.Mechanics.BEBehaviorWindmillRotor>(); void Sails() { if (rotor != null) len.SetValue(rotor, 4); } Sails(); var winch = ba.GetBlockEntity(w) as WinchEntity; ((BlockWinch)ba.GetBlock(w)).tryConnect(sapi.World, who.Player, w, WinchPower.End((BlockWinch)ba.GetBlock(w))); ((BlockWinch)ba.GetBlock(w)).tryConnect(sapi.World, who.Player, w, WinchPower.End((BlockWinch)ba.GetBlock(w)).Opposite); yield return 1;
                Check($"{what}: the windmill is on the winch", rotor != null && winch?.Power is { Joined: true }, $"axle {put} {why}, rotor {rotor != null}, joined {winch?.Power?.Joined}"); if (winch?.Power is not { Joined: true }) { Unbuild(b); continue; }
                void Lever(bool shift) { who.Body.Controls.Sneak = who.Body.Controls.ShiftKey = shift; Click(b, 0); who.Body.Controls.Sneak = who.Body.Controls.ShiftKey = false; }
                // Real time here, for the mill turns with the game's own clock.
                for (int k = 0; k < 2; k++)
                {
                    double t = 0, fast = 0, sag = 0, from = b.Up; Lever(true); bool loose = !winch.Braked && !winch.Winding; var log = new System.Text.StringBuilder(); while (b.Up > .5 && t < 25) { if ((int)(t * 10 + .5) % 10 == 0) log.Append($" {b.Up:0}/{r.Length:0.0}/{Sags(r):0.00}/{r.Tension / 1000:0.0}"); yield return .1; t += .1; fast = Math.Max(fast, b.Deck.AngularVelocity.Length() * 7.5); if (t > .3 && b.Up > 2) sag = Math.Max(sag, Sags(r)); } double down = t; yield return 2; double lies = r.Length; Log($"{what}: degrees/out/sag/kN every second:{log}");
                    Check($"{what}: out of gear it comes down slowly by itself, and the chain follows it", loose && b.Up < .5 && down is > 4 and < 18 && fast < 2.6 && sag < (tail == NoTail ? .1 : 1.2), $"from {from:0} degrees in {down:0.0} s, its end never faster than {fast:0.0} blocks/s, chain {sag:0.00} off the straight line, {lies:0.0} out");
                    // Six tons on one chain are all a winch can hold, and so all it pulls. It does not tear anything over that.
                    if (tail == NoTail) { Click(b, 0); Click(b, 0); t = 0; while (winch.Winding && t < 30) { Sails(); yield return .5; t += .5; } Check($"{what}: too heavy for one chain, so the winch locks and nothing tears", winch.Gear == 0 && atlas.Ropes.Contains(r), $"after {t:0} s, pulls {r.Tension / 9810:0.0} t"); break; }
                    if (k == 1) { yield return 3; Check($"{what}: and then the chain stays where it is", Math.Abs(r.Length - lies) < .3, $"{lies:0.0}, then {r.Length:0.0}"); }
                    Click(b, 0); bool still = winch.Gear == 0; Click(b, 0); bool geared = still && winch.Gear == 1; t = 0; double turns = 0; while (winch.Winding && t < 90) { Sails(); yield return .5; t += .5; turns = Math.Max(turns, winch.Power.Turns); } Check($"{what}: in gear the mill pulls it up again, and the brake goes on by itself", geared && b.Up > 74 && winch.Gear == 0 && r.Tension < 80000 /* the mill stops at three quarters of the 98 that the chain bears, and the bridge still has some way on */, $"in {t:0} s to {b.Up:0} degrees at up to {turns:0} turns a minute, brake {winch.Braked}, bears {r.Tension / 9810:0.0} t");
                }
                if (tail != NoTail) { Lever(true); while (b.Up > 40) yield return .05; Lever(false); yield return 1; double at = b.Up; yield return 3; Check($"{what}: a click stops it half way", winch.Braked && Math.Abs(b.Up - at) < 4 && at > 25, $"at {at:0} degrees, still {b.Up:0} three seconds later, brake {winch.Braked}"); }
                for (int z = -6; z < 0; z++) ba.SetBlock(0, w.AddCopy(0, 0, z)); Unbuild(b); yield return .2;
            }
            gale = double.NaN;
        }
        IEnumerable<double> Creeping()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; foreach (double up in new[] { 60.0, 79 })
            {
                var b = Span(40, 0, Halves, up: up); var r = Chain(b, 1); Settle(b); Run(4); Click(b, 0); var said = new List<string>(); for (int i = 0; i < 24; i++) { Run(i < 12 ? .25 : 2); said.Add(FormattableString.Invariant($"{r.Length:0.0}/{r.Tension:0}/{r.Running:0.00}/{b.Up:0}")); }
                Log(FormattableStringFactory($"CREEP {up:0}: chain out / pull / running / degrees: " + string.Join(" ", said) + $" asleep {b.Deck.IsSleeping}, winch at {b.Winches[0].At.Y - b.Y} up, holds {(typeof(WinchEntity).GetField("free", (System.Reflection.BindingFlags)62).GetValue(sapi.World.BlockAccessor.GetBlockEntity(b.Winches[0].At)) as RopeDrive)?.HoldsPerBlock:0.0} a block")); Unbuild(b); yield return .05;
            }
        }
        IEnumerable<double> Unwinding()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            foreach (double up in new[] { 30.0, 60, 79 })
            {
                var b = Span(40, 0, Boards, NoTail, up: up); var ropes = new[] { Chain(b, 0), Chain(b, 3) }; Settle(b); Run(4); var said = new List<string>(); double t = 0, sag = 0, least = 1e9, most = 0; foreach (var w in b.Winches.Select((_, i) => i)) Click(b, w);
                while (b.Up > 3 && t < 12) { Run(.05); t += .05; double s = ropes.Max(Sags); if (t > .1) { sag = Math.Max(sag, s); least = Math.Min(least, ropes.Min(r => r.Tension)); most = Math.Max(most, ropes.Max(r => r.Tension)); } if (said.Count < 40 && Math.Abs(t / .4 - Math.Round(t / .4)) < .01) said.Add(FormattableString.Invariant($"{t:0.0}s {b.Up:0} deg sag {s:0.00} pull {ropes[0].Tension:0}")); }
                Log(FormattableStringFactory("  " + string.Join(" | ", said))); Check($"from {up:0} degrees the chain comes off the drum tight", sag < .35 && b.Up <= 3, $"down in {t:0.0} s, hangs through {sag:0.00} blocks at most, pulls {least:0} to {most:0} N"); Unbuild(b); yield return .05;
            }
        }
        /// <summary>How far a rope is off the straight line between its ends, at most.</summary>
        static double Sags(IRope r) { Vec3d a = r.PointAt(0), d = r.PointAt(r.Length) - a; double far = d.Length(), most = 0; for (int i = 1; i < 24; i++) { var p = r.PointAt(r.Length * i / 24) - a; double on = (p.X * d.X + p.Y * d.Y + p.Z * d.Z) / far; most = Math.Max(most, Math.Sqrt(Math.Max(0, p.X * p.X + p.Y * p.Y + p.Z * p.Z - on * on))); } return most; }

        IEnumerable<double> Braking()
        {
            Clear(); Blow(_ => new Vec3d(2, 0, 1)); yield return .1;
            foreach (double up in new[] { 15.0, 30, 60, 79 })
            {
                var b = Span(40, 0, Halves, up: up); var r = Chain(b, 1); Settle(b); Run(4); double u0 = b.Up, l0 = r.Length, off = 0; Run(60, () => off = Math.Max(off, Math.Abs(b.Up - u0))); bool slept = b.Deck.IsSleeping;
                Check($"the brake holds it at {up:0} degrees for a minute", off < .1 && Math.Abs(r.Length - l0) < .001, $"never more than {off:0.000} degrees off, chain {r.Length - l0:0.0000} longer, bears {r.Tension / 9810:0.00} t, asleep {slept}"); yield return .05;
                double t0 = clock, fast = 0, deep = 0, hop = 0; Click(b, 0); bool down = false; Run(40, () => { fast = Math.Max(fast, b.Deck.AngularVelocity.Length() * 7.5); deep = Math.Min(deep, b.End.Y - b.Y); if (!down && b.Up < .3) { down = true; t0 = clock - t0; } else if (down) hop = Math.Max(hop, b.Up); });
                Check($"brake off at {up:0} degrees: it falls onto the far bank and stays there", down && Math.Abs(b.Up) < .2 && deep > -.05 && b.Deck.IsSleeping && atlas.Ropes.Contains(r), $"down after {t0:0.0} s, end at {fast:0.0} blocks/s, never deeper than {-deep:0.000}, hopped {hop:0.0} degrees, now {Where(b)}, chain {r.Length:0.0} out");
                Unbuild(b); yield return .05;
            }
            // half way down somebody pulls the brake again; and let down gently, with Shift and the crank
            { var b = Span(40, 0, Halves, StoneTail, up: 80); var r = Chain(b, 1); Settle(b); Run(4); Click(b, 0); while (b.Up > 45) Run(.05); double fast = b.Deck.AngularVelocity.Length() * 7.5; Click(b, 0); double most = 0; Run(12, () => most = Math.Max(most, r.Tension)); Run(20); double at = b.Up; Run(10);
                Check("the brake catches it half way down", at > 20 && Math.Abs(b.Up - at) < .5, $"braked at 45 degrees with its end at {fast:0.0} blocks/s, hangs at {at:0.0}, jerk {most / 9810:0.0} t"); yield return .05;
                b.Winches[0].By.Body.Controls.Sneak = b.Winches[0].By.Body.Controls.ShiftKey = true; double t0 = clock, quick = 0; for (int i = 0; i < 400 && b.Up > .1; i++) { winchBlock.OnBlockInteractStart(sapi.World, b.Winches[0].By.Player, Sel(b, 0)); winchBlock.OnBlockInteractStep(1, sapi.World, b.Winches[0].By.Player, Sel(b, 0)); Run(.1, () => quick = Math.Max(quick, b.Deck.AngularVelocity.Length() * 7.5)); }
                winchBlock.OnBlockInteractStop(9, sapi.World, b.Winches[0].By.Player, Sel(b, 0)); Check("with Shift and the crank it is let down gently", b.Up < .1 && quick < 3 && r.Length < 14 && Braked(b, 0), $"down after {clock - t0:0.0} s, end never faster than {quick:0.0} blocks/s, {r.Length:0.0} blocks of chain out, brake on {Braked(b, 0)}"); Unbuild(b); }
            Blow(_ => new Vec3d());
        }

        /// <summary>The same in the game's own time, for when somebody walks about. True when the deck has got there.</summary>
        IEnumerable<double> WindLive(Bridge b, double until, double sec, Action each = null)
        {
            for (int n = 0; n < b.Winches.Count; n++) winchBlock.OnBlockInteractStart(sapi.World, b.Winches[n].By.Player, Sel(b, n));
            for (double t0 = sapi.World.ElapsedMilliseconds; b.Up < until && sapi.World.ElapsedMilliseconds - t0 < sec * 1000;) { for (int n = 0; n < b.Winches.Count; n++) winchBlock.OnBlockInteractStep(1, sapi.World, b.Winches[n].By.Player, Sel(b, n)); each?.Invoke(); yield return .05; }
            for (int n = 0; n < b.Winches.Count; n++) winchBlock.OnBlockInteractStop(9, sapi.World, b.Winches[n].By.Player, Sel(b, n));
        }

        /// <summary>Walks straight on, as a player holding the forward key.</summary>
        IEnumerable<double> Stride(EntityAgent e, Vec3d to, double most, Action each = null)
        {
            for (double t0 = sapi.World.ElapsedMilliseconds; sapi.World.ElapsedMilliseconds - t0 < most * 1000;)
            {
                var d = to - e.Pos.XYZ; d.Y = 0; double far = d.Length(); if (far < .3) break; e.Pos.Yaw = (float)Math.Atan2(d.X, d.Z); e.Controls.Forward = true; e.Controls.WalkVector.Set(d.X / far * .03, 0, d.Z / far * .03); each?.Invoke(); yield return .05;
            }
            e.Controls.Forward = false; e.Controls.WalkVector.Set(0, 0, 0);
        }

        // people and animals on it
        IEnumerable<double> Crossing()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var b = Span(40, 0, Boards, IronTail); var r = Chain(b, 0, slack: 1); Chain(b, 3, slack: 1); Run(8); double floor = b.Y + 1; Vec3d W(double x, double z) => b.Foot.ToVec3d().Add(x, 1.02, z); Vec3d L(Entity e) => b.Deck.WorldToLocal(e.Pos.XYZ);
            var folk = new List<EntityAgent>(); foreach (var (code, z) in new[] { ("villager", 1.6), ("pig-", 2.4), ("deer-moose-", 2.0) })
            {
                var e = Come(b.Deck, code, new Vec3d(-4.5, 1, z)); folk.Add(e); yield return .5; double low = 99, on = 0; foreach (var w in Stride(e, W(10.5, z), 14, () => { low = Math.Min(low, e.Pos.Y); if (atlas.Aboard(e)?.Id == b.Deck.Id) on++; })) yield return w;
                Check($"{e.Code.Path} walks over the lowered bridge", Math.Abs(e.Pos.X - W(10.5, 0).X) < .5 && low > floor - .1 && on > 10, $"got {e.Pos.X - b.Foot.X:0.0} of 10.5 far, feet never below {low - floor:0.00} of the road, {on:0} looks at them on the deck, weighs {(e is EntityHumanoid ? 80 : e.Properties.Weight):0} kg, deck asleep {b.Deck.IsSleeping}");
                foreach (var w in Stride(e, W(3 + folk.Count, z), 12)) yield return w;
            }
            // raised with all of them on it
            var man = folk[0]; double had = r.Tension; var fell = new Dictionary<EntityAgent, double>(); var slid = folk.ToDictionary(e => e, e => 0.0); var was = folk.ToDictionary(e => e, e => L(e)); double steep = 0, said = 0; var trail = new List<string>(); foreach (var e in folk) Log($"{e.Code.Path} stands at {L(e).X:0.0} {L(e).Y:0.00} {L(e).Z:0.0}");
            void Watch() { steep = Math.Max(steep, b.Up); if (b.Up > said) { said = b.Up + 4; var l = L(man); trail.Add(FormattableString.Invariant($"{b.Up:0}:{l.X:0.0},{l.Y:0.0}")); } foreach (var e in folk) { var l = L(e); if (!fell.ContainsKey(e) && (l.Y < .8 || atlas.Aboard(e)?.Id != b.Deck.Id)) fell[e] = b.Up; if (!fell.ContainsKey(e) && b.Up < 35) slid[e] = Math.Max(slid[e], Math.Abs(l.X - was[e].X)); } }
            foreach (var w in WindLive(b, 35, 60, Watch)) yield return w; for (int i = 0; i < 40; i++) { Watch(); yield return .05; }
            Check("raised to 35 degrees with a villager, a pig and a moose on it: nobody falls through", b.Up > 33 && fell.Count == 0, $"{b.Up:0.0} degrees, {string.Join(", ", folk.Select(e => FormattableString.Invariant($"{e.Code.Path} at {L(e).X:0.0} {L(e).Y:0.00} (went {slid[e]:0.0} along the deck)")))}");
            // and all the way
            foreach (var w in WindLive(b, 79, 80, Watch)) yield return w; for (int i = 0; i < 40; i++) yield return .05;
            Log(FormattableStringFactory("where the villager was: " + string.Join(" ", trail)));
            Check("raised all the way they slide down it into the gatehouse, where the tail has left its pit open", b.Up > 78 && folk.All(e => fell.GetValueOrDefault(e) > 40 && e.Pos.X < b.Foot.X + 1.6 && e.Pos.Y > floor - 3.1 && e.Pos.Y < floor + 1), $"{b.Up:0.0} degrees, {string.Join(", ", folk.Select(e => FormattableString.Invariant($"{e.Code.Path} left the deck at {fell.GetValueOrDefault(e, -1):0} degrees, is at {e.Pos.X - b.Foot.X:0.0} {e.Pos.Y - floor:0.0} {e.Pos.Z - b.Foot.Z:0.0}")))}");
            foreach (var e in folk) e.Die(EnumDespawnReason.Removed); Unbuild(b); yield return .3;

            // their weight on a deck that hangs in its chain
            b = Span(40, 0, Halves, StoneTail, up: 15); r = Chain(b, 1); Settle(b); Run(5); double before = r.Tension; bool slept = b.Deck.IsSleeping; folk.Clear(); foreach (var (code, x, z) in new[] { ("villager", 5.5, 1.0), ("villager", 6.5, 3.0), ("deer-moose-", 6.0, 2.0) }) folk.Add(Come(b.Deck, code, new Vec3d(x, .5, z))); yield return 2.5; double pulls = 0; for (int i = 0; i < 40; i++) { yield return .05; pulls += r.Tension / 40; }
            double kgm = folk.Sum(e => (e is EntityHumanoid ? 80 : e.Properties.Weight) * (e.Pos.X - b.Pivot.X)), more = (pulls - before) / 9810, book = kgm / b.Arm(r) / 1000; Check("two people and a moose on a hanging deck: the chain feels them", slept && Math.Abs(more - book) < book * .1 + .005, $"{before / 9810:0.000} t before, {pulls / 9810:0.000} t with them, {more:0.000} more, worked out {book:0.000} for {folk.Sum(e => e is EntityHumanoid ? 80 : e.Properties.Weight):0} kg");
            foreach (var e in folk) e.Die(EnumDespawnReason.Removed); Unbuild(b); yield return .3;
            // somebody down on the ledge when it comes down on them
            b = Span(40, 0, Halves, up: 80); var under = Come(b.Deck, "villager", new Vec3d(2, 1, 2)); { var q = b.Foot.ToVec3d().Add(7.5, .02, 2); under.Pos.SetPos(q.X, q.Y, q.Z); } float hp = under.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>()?.Health ?? 0; for (int i = 0; i < 100; i++) yield return .05;
            Log($"somebody on the ledge under the falling deck: deck {b.Up:0.0} degrees, they are at {under.Pos.X - b.Foot.X:0.0} {under.Pos.Y - b.Y:0.00} {under.Pos.Z - b.Foot.Z:0.0} (the deck is .5 thick), aboard {atlas.Aboard(under)?.Id == b.Deck.Id}, health {hp:0.0} then, {under.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>()?.Health:0.0} now"); under.Die(EnumDespawnReason.Removed); Unbuild(b); yield return .05;
        }

        // the chain is cut while the bridge is up; and what all of it costs
        IEnumerable<double> CutAndCost()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            foreach (var (name, boards, tail, up) in new[] { ("without a counterweight, half up", Halves, NoTail, 40.0), ("without a counterweight, all the way up", Halves, NoTail, 79), ("with a counterweight, all the way up", Halves, StoneTail, 79) })
            {
                var b = Span(40, 0, boards, tail, up: up); var r = Chain(b, 1); Settle(b); Run(16); bool slept = b.Deck.IsSleeping; double t0 = clock, fast = 0, down = 0, deep = 0; int pieces = 0; var two = atlas.PartRope(r.Id, r.Length / 2);
                Run(60, () => { fast = Math.Max(fast, b.Deck.AngularVelocity.Length() * 7.5); deep = Math.Min(deep, b.End.Y - b.Y); if (down == 0 && b.Up < .3) down = clock - t0; }); pieces = atlas.Ropes.Count;
                Check($"chain cut {name}: it comes down, and nothing worse", slept && down > 0 && Math.Abs(b.Up) < .1 && deep > -.05 && b.Deck.IsSleeping && pieces == 2, $"woke from its sleep, down after {down:0.0} s, end at {fast:0.0} blocks/s, never deeper than {-deep:0.000}, {pieces} pieces of chain, {Where(b)}, asleep {b.Deck.IsSleeping}"); Unbuild(b); yield return .05;
            }
            // from here on only the clock counts
            Run(5); Cost(400); double empty = Cost(2000); var box = Crate(30, 3, -12, 3); Run(20); double crate = Cost(2000); Clear(); var d = Span(40, 0, Boards, IronTail); Chain(d, 0, slack: 1); Chain(d, 3, slack: 1); Run(20); double lying = Cost(2000); bool a1 = d.Deck.IsSleeping; Wind(d, 6); double moving = 0; { for (int n = 0; n < 2; n++) { winchBlock.OnBlockInteractStart(sapi.World, d.Winches[n].By.Player, Sel(d, n)); winchBlock.OnBlockInteractStep(1, sapi.World, d.Winches[n].By.Player, Sel(d, n)); } double from = d.Up; moving = Cost(200); Log($"timed between {from:0} and {d.Up:0} degrees"); }
            Wind(d, 200, 79); Run(10); double up2 = Cost(2000); bool a2 = d.Deck.IsSleeping; for (int n = 0; n < 2; n++) Click(d, n); Run(.4); double falling = Cost(30); double at = d.Up;
            Check("asleep it costs as little as a crate that lies about, lying and standing", a1 && a2 && lying - crate < .02 && up2 - crate < .02, $"a tick of physics takes {empty:0.000} ms with nothing there, {crate:0.000} with a sleeping crate, {lying:0.000} with the bridge down, {up2:0.000} with it up");
            Check("and little while it moves", moving < 1.5, $"{moving:0.00} ms with two people at their cranks and two chains, {falling:0.00} ms while it falls (at {at:0} degrees), of 50 a tick has"); Unbuild(d); yield return .05;
            d = Span(40, 0, Boards, up: 78); double bare = Cost(20); Log($"a falling deck without any chain: {bare:0.00} ms"); Unbuild(d);
        }

        // two bridges, one down and one up, through a restart of the server
        IEnumerable<double> BeforeBridges()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var a = Span(30, -12, Boards, IronTail); Chain(a, 1, slack: 1); var b = Span(60, 6, Halves, StoneTail, up: 70); Chain(b, 1); Settle(b); Run(20); Click(a, 0); Run(5); Click(a, 0); yield return .5; Run(10); yield return .5;
            sapi.WorldManager.SaveGame.StoreData("robot.bridges", System.Text.Encoding.UTF8.GetBytes(string.Join(" ", new[] { a, b }.Select(q => FormattableString.Invariant($"{q.Deck.Id} {q.Up:R} {q.Foot.X} {q.Foot.Y} {q.Foot.Z} {q.Ropes[0].Id} {q.Ropes[0].Length:R}"))))); Log($"BEFORE RESTART one lies at {a.Up:0.000}, one stands at {b.Up:0.000} degrees, asleep {a.Deck.IsSleeping} {b.Deck.IsSleeping}");
        }
        IEnumerable<double> AfterBridges()
        {
            var said = System.Text.Encoding.UTF8.GetString(sapi.WorldManager.SaveGame.GetData("robot.bridges")).Split(' '); double N(int i) => double.Parse(said[i], System.Globalization.CultureInfo.InvariantCulture); yield return 3; winchBlock = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-east"));
            foreach (int k in new[] { 0, 7 })
            {
                string name = k == 0 ? "lowered" : "raised"; if (atlas.GetBody(Guid.Parse(said[k])) is not { } deck) { Check($"the {name} bridge is there after a restart", false, $"it is gone, {atlas.GetAllBodies().Count} bodies"); continue; }
                var foot = new BlockPos((int)N(k + 2), (int)N(k + 3), (int)N(k + 4), 0); var b = new Bridge { Deck = deck, Foot = foot, Y = foot.Y, Pivot = foot.ToVec3d().Add(.5, .5, 2) }; var r = atlas.GetRope(Guid.Parse(said[k + 5])); b.Ropes.Add(r); b.Winches.Add((foot.AddCopy(-1, 9, 1), Person("gatekeeper", 990020)));
                Check($"the {name} bridge is as it was after a restart", Math.Abs(b.Up - N(k + 1)) < .01 && r != null && Math.Abs(r.Length - N(k + 6)) < .01 && Braked(b, 0) && atlas.GetAllJoints().Count == 2, $"{b.Up:0.000} degrees, was {N(k + 1):0.000}, chain {r?.Length:0.00} was {N(k + 6):0.00}, brake on {Braked(b, 0)}, {atlas.GetAllJoints().Count} axles, asleep {deck.IsSleeping}, {Where(b)}"); if (r == null) continue;
                if (k == 0) { double t = Wind(b, 120, 30); Check("and it can be raised again", b.Up >= 30, $"{b.Up:0} degrees after {t:0} s"); } else { Click(b, 0); double t0 = clock; while (b.Up > .1 && clock - t0 < 60) Run(.05); Run(4); Check("and it comes down when the brake is let off", Math.Abs(b.Up) < .1, $"{Where(b)} after {clock - t0 - 4:0.0} s"); }
                yield return .05;
            }
            Clear();
        }

        // as a player builds one: hinge beams, planks, a winch, a chain. Nothing here calls the physics, only blocks are placed and handles are turned
        IEnumerable<double> ByHand()
        {
            int snapped = 0; Action<IRope, IRope> snap = (_, _) => snapped++; atlas.RopeBroke += snap; Clear(); Blow(_ => new Vec3d()); yield return .1; var ba = sapi.World.BlockAccessor; const string Wall = "game:stonebricks-granite"; var foot = new BlockPos(h.O.X + 40, h.Surface + 3, h.O.Z, 0); BlockPos P(int i, int j, int k) => foot.AddCopy(i, j, k); string Code(int i, int j, int k) => ba.GetBlock(P(i, j, k)).Code.ToString(); int Count(string code) { int c = 0; ba.WalkBlocks(P(-7, -3, -2), P(13, 12, 5), (q, _, _, _) => { if (q.Code?.ToString() == code) c++; }); return c; }
            void Build(string[] tail, string boards = Boards, int beams = 4)
            {
                Banks(40, 0, tail.Length > 0, Wall); for (int k = 0; k < beams; k++) ba.SetBlock(h.Id("ropewerks:hinge-east"), P(0, 0, k)); foreach (int k in new[] { -1, 4 }) ba.SetBlock(h.Id(Wall), P(0, 0, k));
                for (int i = 1; i <= 7; i++) for (int k = 0; k < 4; k++) ba.SetBlock(h.Id(boards), P(i, 0, k)); for (int i = 0; i < tail.Length; i++) for (int k = 0; k < 4; k++) ba.SetBlock(h.Id(tail[i]), P(-1 - i, 0, k));
            }
            // A winch as in the other tests, only that the free end is tied to a plank of the world.
            Bridge Rig(int k, string material = "iron")
            {
                var b = new Bridge { Foot = foot, Y = foot.Y, Pivot = foot.ToVec3d().Add(.5, .5, 2) }; winchBlock = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-east")); var pos = P(-1, 9, k); ba.SetBlock(winchBlock.Id, pos); var who = Person("builder" + k, 990030 + k); who.Body.Pos.SetPos(pos.X - 1, pos.Y, pos.Z + .5);
                who.Slot.Itemstack = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + material))).Roll(20); b.Winches.Add((pos, who)); Click(b, 0); var r = ((WinchEntity)ba.GetBlockEntity(pos)).Rope; var end = r.B; var drum = r.PointAt(99); atlas.RemoveRope(r.Id); var knot = P(7, 0, k).ToVec3d().Add(.5, 1.04, .5);
                r = atlas.AddRope(r.Spec, RopeEnd.ToWorld(knot, P(7, 0, k)), end, knot.DistanceTo(drum) + .5, r.Full, new[] { knot, drum }); r.Note = WinchEntity.Mark; b.Ropes.Add(r); ((WinchEntity)ba.GetBlockEntity(pos)).Brake(true); return b;
            }
            bool Loose(Bridge b) { if (atlas.GetAllBodies().FirstOrDefault(q => q.Name == "bridge") is { } d) { b.Deck = d; return true; } b.Deck = null; return false; }
            IEnumerable<double> Hoist(Bridge b, double until, double sec)
            {
                winchBlock.OnBlockInteractStart(sapi.World, b.Winches[0].By.Player, Sel(b, 0)); for (double t0 = sapi.World.ElapsedMilliseconds; sapi.World.ElapsedMilliseconds - t0 < sec * 1000 && !(Loose(b) && b.Up > until);) { winchBlock.OnBlockInteractStep(1, sapi.World, b.Winches[0].By.Player, Sel(b, 0)); if (Loose(b)) Run(.45); yield return .05; }
                winchBlock.OnBlockInteractStop(9, sapi.World, b.Winches[0].By.Player, Sel(b, 0));
            }
            Build(IronTail); ba.SetBlock(h.Id("game:chest-east"), P(3, 1, 0)); h.Fill(P(3, 1, 0), ("game:ingot-copper", 7)); var bridge = Rig(1); int walls = Count(Wall), planks = Count(Boards); yield return 1.5;
            Check("built, it is nothing but blocks", !Loose(bridge) && Code(0, 0, 0) == "ropewerks:hinge-east", $"{planks} planks, 4 hinge beams, {atlas.GetAllBodies().Count} bodies, chain pulls {bridge.Ropes[0].Tension / 9.81:0} kg");
            // who finds their own way: the game's path finder, over blocks
            EntityAgent Guest(double x) { var type = sapi.World.EntityTypes.First(t => t.Code.Path.StartsWith("villager")); var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type); e.Pos.SetPos(foot.X + x, foot.Y + 1.05, foot.Z + 2.5); e.PositionBeforeFalling.Set(e.Pos.X, e.Pos.Y, e.Pos.Z); e.AlwaysActive = true; sapi.World.SpawnEntity(e); if (legs == 0) legs = sapi.Event.RegisterGameTickListener(Walk, 20); crew.Add(e); var tasks = e.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>().TaskManager; tasks.StopTasks(); foreach (var t in tasks.AllTasks.ToArray()) tasks.RemoveTask(t); return e; }
            IEnumerable<double> Go(EntityAgent e, double x, double sec) { told = "nothing"; var way = e.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>().PathTraverser; way.NavigateTo_Async(foot.ToVec3d().Add(x, 1, 2.5), .025f, .4f, () => told = "there", () => told = "stuck", () => told = "no way"); for (double t = 0; t < sec && told == "nothing"; t += .05) yield return .05; way.Stop(); }
            var man = Guest(-4.5); yield return 1; foreach (var w in Go(man, 10.5, 20)) yield return w; Check("a villager finds the way across by themselves", told == "there" && man.Pos.X - foot.X > 9.5, $"{told}, at {man.Pos.X - foot.X:0.0} of 10.5");
            foreach (var w in Hoist(bridge, 79, 60)) yield return w; bool up = Loose(bridge); if (!up) { Check("the crank pulls it loose and lifts it", false, $"still blocks, chain pulls {bridge.Ropes[0].Tension / 9.81:0} kg, {bridge.Winches[0].By.Told.LastOrDefault()}"); yield break; }
            Check("the crank pulls it loose and lifts it, counterweight and all, and leaves the walls alone", bridge.Up > 78 && Count(Wall) == walls && Count(Boards) == 0 && Code(7, 0, 1) == "game:air" && bridge.Deck.BlockCount == planks + 4 + 4 + 1, $"{bridge.Up:0} degrees up with {bridge.Deck.BlockCount} blocks and {bridge.Deck.Mass / 1000:0.0} t, {walls - Count(Wall)} blocks of wall gone, {Count(Boards)} planks left behind");
            foreach (var w in Go(man, -4.5, 4)) yield return w; Check("now there is no way across", told is "no way" or "stuck" or "nothing" && man.Pos.X - foot.X > 7, $"{told}, at {man.Pos.X - foot.X:0.0}"); Run(20); double held = bridge.Up; Run(60); Check("it stays up on the brake", Loose(bridge) && Math.Abs(bridge.Up - held) < .01 && bridge.Deck.IsSleeping, $"{bridge.Up:0.00} degrees");
            Click(bridge, 0); double t1 = clock; while (Loose(bridge) && bridge.Up > .1 && clock - t1 < 60) Run(.05); double took = clock - t1; Run(25); for (int i = 0; i < 100 && Loose(bridge); i++) yield return .1; bool fast = !Loose(bridge); var hold = Hold(ba, P(3, 1, 0));
            Check("brake off it comes down, and is blocks again as it was", fast && Count(Wall) == walls && Count(Boards) == planks && Count(Iron) == 4 && Code(0, 0, 3) == "ropewerks:hinge-east" && Count("game:chest-east") == 1 && Robot.Count(hold, "game:ingot-copper") == 7 && bridge.Ropes[0].A.Tie == RopeTie.World, $"down in {took:0.0} s, {atlas.GetAllBodies().Count} bodies, {Count(Boards)} of {planks} planks, {Robot.Count(hold, "game:ingot-copper")} of 7 copper in the chest, chain tied to the {bridge.Ropes[0].A.Tie}, {(fast ? "" : Where(bridge))}");
            foreach (var w in Go(man, -4.5, 20)) yield return w; Check("and the villager walks home over it", told == "there" && man.Pos.X - foot.X < -3.5, $"{told}, at {man.Pos.X - foot.X:0.0}"); man.Die(EnumDespawnReason.Removed);
            if (fast) { Click(bridge, 0); foreach (var w in Hoist(bridge, 40, 60)) yield return w; Check("it comes up a second time", Loose(bridge) && bridge.Up > 39, $"{(Loose(bridge) ? $"{bridge.Up:0} degrees" : "still blocks")}, {bridge.Ropes[0].Length:0.0} blocks of chain out"); }
            // a wall that holds the axle is broken away
            if (Loose(bridge)) { ba.SetBlock(0, P(0, 0, 4)); yield return .8; Run(6); Check("without the wall at its end the axle comes out", atlas.GetAllJoints().Count == 0 && bridge.Deck != null, $"{atlas.GetAllJoints().Count} axles, deck {bridge.Deck?.Position.Y - foot.Y:0.0} blocks from where the axle was"); }
            Unbuild(bridge); yield return .3;
            // how long the server stands still while 45 blocks change into a body and back
            { Build(IronTail); var list = new List<BlockPos>(); for (int i = -2; i <= 7; i++) for (int k = 0; k < 4; k++) list.Add(P(i, 0, k)); double make = 0, lay = 0; for (int i = 0; i < 5; i++) { var w = Stopwatch.StartNew(); var d = atlas.Assemble("bridge", list); make = w.Elapsed.TotalMilliseconds; d.IsAnchored = true; yield return .3; w.Restart(); bool ok = atlas.SetDown(d.Id); lay = w.Elapsed.TotalMilliseconds; if (!ok) { Log($"FAIL not set down"); break; } yield return .3; } Log($"{list.Count} blocks become a body in {make:0.0} ms and blocks again in {lay:0.0} ms"); Clear(); }
            // what is not a bridge stays what it is
            Build(NoTail, beams: 3); bridge = Rig(1); foreach (var w in Hoist(bridge, 5, 4)) yield return w; Check("a row that ends in the air does not turn", !Loose(bridge), $"chain pulled {bridge.Ropes[0].Tension / 9.81:0} kg, {atlas.GetAllBodies().Count} bodies"); Unbuild(bridge); yield return .3;
            Build(NoTail); bridge = Rig(1); walls = Count(Wall); foreach (var w in Hoist(bridge, 5, 6)) yield return w; bool came = Loose(bridge); Check("without room below, the gatehouse floor is no counterweight, and 17 t are too much for one crank", came && bridge.Up < 1 && Count(Wall) == walls && bridge.Winches[0].By.Told.Contains("ropewerks-winch-too-heavy"), $"{(came ? $"{bridge.Deck.BlockCount} blocks, {bridge.Deck.Mass / 1000:0.0} t, {bridge.Up:0.0} degrees" : "still blocks")}, {walls - Count(Wall)} blocks of floor gone, told {bridge.Winches[0].By.Told.LastOrDefault()}");
            Click(bridge, 0); Run(20); for (int i = 0; i < 100 && Loose(bridge); i++) yield return .1; Check("and let go it is blocks again", !Loose(bridge), $"{atlas.GetAllBodies().Count} bodies"); Unbuild(bridge); atlas.RopeBroke -= snap; Check("no chain broke in all of this", snapped == 0, $"{snapped}"); yield return .1;
        }

        // ------------------------------------------------------------ #9: drawbridge in the air (level stop & inter-mod API)

        /// <summary>Builds a skyport drawbridge 20 blocks above ground with no far bank, level-stopped hinge row, counterweight pit, and winch+chain.</summary>
        (BlockPos Hinge, BlockPos Winch, BlockPos Foot) BuildAirBridge(int ox, int oz, int heightAboveSurface = 22)
        {
            var ba = sapi.World.BlockAccessor;
            int wall = h.Id("game:stonebricks-granite"), board = h.Id(Halves), hingeId = h.Id("ropewerks:hinge-east");
            var foot = new BlockPos(h.O.X + ox, h.Surface + heightAboveSurface, h.O.Z + oz, 0);
            BlockPos P(int i, int j, int k) => foot.AddCopy(i, j, k);
            // Clear air around the skyport pier and 20-block drop beneath the span.
            for (int i = -6; i <= 12; i++) for (int k = -2; k <= 5; k++) for (int j = -4; j <= 11; j++) ba.SetBlock(0, P(i, j, k));
            // Skyport pier behind the hinge (x = -5..-1) with solid sub-floor under x = -5..-3 so only the 2-row counterweight pit (x = -1..-2) swings,
            // plus solid cheeks flanking the hinge row (k = -1, 4).
            for (int i = -5; i <= -1; i++) for (int k = -1; k <= 4; k++)
            {
                bool cheek = k is -1 or 4;
                if (cheek || i <= -3) { ba.SetBlock(wall, P(i, 0, k)); if (i <= -3) ba.SetBlock(wall, P(i, -1, k)); }
                if (i == -1)
                {
                    for (int j = 1; j <= 8; j++) if (cheek || j >= 5) ba.SetBlock(wall, P(i, j, k));
                }
            }
            foreach (int k in new[] { -1, 4 }) ba.SetBlock(wall, P(0, 0, k));
            // Hinge row at x = 0, k = 0..3; deck slabs x = 1..7, k = 0..3; stonebrick counterweight tail x = -1..-2, k = 0..3 (built masonry, not natural rock-*).
            for (int k = 0; k < 4; k++) ba.SetBlock(hingeId, P(0, 0, k));
            for (int i = 1; i <= 7; i++) for (int k = 0; k < 4; k++) ba.SetBlock(board, P(i, 0, k));
            for (int i = 1; i <= 2; i++) for (int k = 0; k < 4; k++) ba.SetBlock(wall, P(-i, 0, k));

            // Winch above the gatehouse with iron chain tied to outer deck edge (7, 0, 1).
            var wPos = P(-1, 9, 1);
            winchBlock = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-east"));
            ba.SetBlock(winchBlock.Id, wPos);
            var who = Person("skykeeper", 990070);
            who.Body.Pos.SetPos(wPos.X - 1, wPos.Y, wPos.Z + .5);
            who.Slot.Itemstack = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-iron"))).Roll(20);
            var sel = new BlockSelection { Position = wPos, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) };
            winchBlock.OnBlockInteractStart(sapi.World, who.Player, sel);
            winchBlock.OnBlockInteractStop(.1f, sapi.World, who.Player, sel);
            var winch = (WinchEntity)ba.GetBlockEntity(wPos);
            var r = winch.Rope; var end = r.B; var drum = r.PointAt(99); atlas.RemoveRope(r.Id);
            var knot = P(7, 0, 1).ToVec3d().Add(.5, .54, .5);
            r = atlas.AddRope(r.Spec, RopeEnd.ToWorld(knot, P(7, 0, 1)), end, knot.DistanceTo(drum) + .2, r.Full, new[] { knot, drum });
            r.Note = WinchEntity.Mark; winch.Brake(true);
            return (P(0, 0, 1), wPos, foot);
        }

        /// <summary>From RopeWerks 0.1.0-rc.10 on a winch without a shaft waits for somebody at its crank. This villager stays where they are put, on the wall beside the winch.</summary>
        EntityAgent Keeper(BlockPos winch) => ComeWorld("villager", winch.ToVec3d().Add(.5, 0, 1.5));

        /// <summary>dr10: drawbridge 20 blocks up in the air — level stop, API-only open/shut/state from hinge and winch, 5 walkers cross, ship bump does not move or push.</summary>
        IEnumerable<double> AirBridge()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); yield return .2;
            var ba = sapi.World.BlockAccessor;
            var openFn = sapi.ObjectCache.TryGetValue("ropewerks.bridge.open", out var oRaw) ? oRaw as System.Func<BlockPos, string> : null;
            var shutFn = sapi.ObjectCache.TryGetValue("ropewerks.bridge.shut", out var sRaw) ? sRaw as System.Func<BlockPos, string> : null;
            var stateFn = sapi.ObjectCache.TryGetValue("ropewerks.bridge.state", out var stRaw) ? stRaw as System.Func<BlockPos, string[]> : null;
            var stopFn = sapi.ObjectCache.TryGetValue("ropewerks.bridge.stop", out var spRaw) ? spRaw as System.Func<BlockPos, bool, string> : null;
            Check("inter-mod bridge API is registered in ObjectCache without mod references", openFn != null && shutFn != null && stateFn != null && stopFn != null,
                $"open={openFn != null}, shut={shutFn != null}, state={stateFn != null}, stop={stopFn != null}");
            if (openFn == null || shutFn == null || stateFn == null || stopFn == null) yield break;

            var (hinge, winchPos, foot) = BuildAirBridge(40, 0, 22);
            yield return .3;
            // Verify BlockHinge player interaction: held block passes through for normal building, empty hand toggles & syncs LevelStop across row.
            var hingeBlk = (BlockHinge)ba.GetBlock(hinge);
            var builder = Person("hinge-builder", 990071);
            builder.Body.Pos.SetPos(hinge.X - 1, hinge.Y, hinge.Z + .5);
            var hSel = new BlockSelection { Position = hinge, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) };
            builder.Slot.Itemstack = new ItemStack(sapi.World.GetBlock(new AssetLocation(Halves)));
            bool heldHandled = hingeBlk.OnBlockInteractStart(sapi.World, builder.Player, hSel);
            bool stillOffAfterHeld = (ba.GetBlockEntity(hinge) as HingeEntity)?.LevelStop == false;
            builder.Slot.Itemstack = null;
            bool emptyHandled = hingeBlk.OnBlockInteractStart(sapi.World, builder.Player, hSel);
            bool onAfterEmpty = Enumerable.Range(0, 4).All(k => (ba.GetBlockEntity(foot.AddCopy(0, 0, k)) as HingeEntity)?.LevelStop == true);
            Check("BlockHinge passes through when holding a block and toggles row level stop with empty hand",
                !heldHandled && stillOffAfterHeld && emptyHandled && onAfterEmpty,
                $"heldHandled={heldHandled}, stillOff={stillOffAfterHeld}, emptyHandled={emptyHandled}, rowOn={onAfterEmpty}");

            // Confirm API stop idempotently sets stop and initial state is down from both hinge and winch.
            string stopErr = stopFn(hinge, true);
            bool allStopped = Enumerable.Range(0, 4).All(k => (ba.GetBlockEntity(foot.AddCopy(0, 0, k)) as HingeEntity)?.LevelStop == true);
            var st0 = stateFn(hinge);
            var stW0 = stateFn(winchPos);
            Check("level stop syncs across hinge row and initial state is down from both hinge and winch", stopErr == null && allStopped && st0[0] == "down" && stW0[0] == "down",
                $"stopErr='{stopErr}', allStopped={allStopped}, hinge={st0[0]}, winch={stW0[0]}");

            // Shut (raise) via API ONLY using the hinge position. No windmill, but somebody at the crank.
            var keeper = Keeper(winchPos); yield return .5;
            string shutErr = shutFn(hinge);
            yield return .6;
            var stRaising = stateFn(hinge);
            double t = 0;
            while (stateFn(hinge)[0] == "moving" && t < 160) { yield return .25; t += .25; }
            var stUp = stateFn(hinge);
            var stUpW = stateFn(winchPos);
            var bodyUp = atlas.GetAllBodies().FirstOrDefault(b => b.Name == "bridge");
            double degUp = bodyUp == null ? 0 : Math.Atan2(bodyUp.DirectionToWorld(new Vec3d(1, 0, 0)).Y, bodyUp.DirectionToWorld(new Vec3d(1, 0, 0)).X) * GameMath.RAD2DEG;
            Check("API shut raises air bridge with a villager at the crank and reports moving -> up from hinge & winch",
                shutErr == null && stRaising[0] == "moving" && stUp[0] == "up" && stUpW[0] == "up" && degUp >= 72,
                $"shutErr='{shutErr}', raising={stRaising[0]}/{stRaising[1]}, up={stUp[0]}/{stUp[1]}/{stUpW[0]}, villager {keeper.Pos.DistanceTo(winchPos.ToVec3d().Add(.5, .5, .5)):0.0} from the winch, angle={degUp:0.0} deg in {t:0.0} s");

            // Negative: changing stop while raised (via world hinge pos OR berth pos OR empty-hand click on berth) is rejected cleanly.
            var berthHinge = bodyUp != null ? atlas.LivePos(bodyUp.Id, 0, 0, 0) : null;
            string stopWhileUp = stopFn(hinge, false);
            string stopBerth = berthHinge != null ? stopFn(berthHinge, false) : "missing";
            bool berthStopStillOn = berthHinge != null && (ba.GetBlockEntity(berthHinge) as HingeEntity)?.LevelStop == true;
            if (berthHinge != null)
                hingeBlk.OnBlockInteractStart(sapi.World, builder.Player, new BlockSelection { Position = berthHinge, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5) });
            bool berthUnchangedAfterClick = berthHinge != null && (ba.GetBlockEntity(berthHinge) as HingeEntity)?.LevelStop == true;
            Check("level stop cannot be changed while bridge is raised (API world, API berth, and player berth click)",
                stopWhileUp != null && stopBerth != null && berthStopStillOn && berthUnchangedAfterClick,
                $"worldErr='{stopWhileUp}', berthErr='{stopBerth}', intact={berthUnchangedAfterClick}");

            // Open (lower) via API ONLY using the hinge position (world block is currently AIR!).
            string openErr = openFn(hinge);
            yield return .4;
            var stLower = stateFn(hinge);
            t = 0; double lowestDeg = 99;
            while ((stateFn(hinge)[0] == "moving" || atlas.GetAllBodies().Any(b => b.Name == "bridge")) && t < 60)
            {
                if (atlas.GetAllBodies().FirstOrDefault(b => b.Name == "bridge") is { } db)
                {
                    double d = Math.Atan2(db.DirectionToWorld(new Vec3d(1, 0, 0)).Y, db.DirectionToWorld(new Vec3d(1, 0, 0)).X) * GameMath.RAD2DEG;
                    lowestDeg = Math.Min(lowestDeg, d);
                }
                yield return .1; t += .1;
            }
            var stDown = stateFn(hinge);
            bool blocksBack = !atlas.GetAllBodies().Any(b => b.Name == "bridge") && ba.GetBlock(foot.AddCopy(7, 0, 1)).Id != 0 && (ba.GetBlockEntity(hinge) as HingeEntity)?.LevelStop == true;
            Check("20 blocks up with open sky below: API open lowers to level (never dips below 0) and restores solid blocks",
                openErr == null && stLower[0] == "moving" && stDown[0] == "down" && lowestDeg >= -0.5 && blocksBack,
                $"openErr='{openErr}', lowering={stLower[0]}, end={stDown[0]}, lowest={lowestDeg:0.00} deg, blocksBack={blocksBack} in {t:0.0} s");

            // Five walkers cross the cantilevered air bridge (20 blocks up!).
            var walkers = new List<EntityAgent>();
            int crossed = 0; double lowestFoot = 999;
            for (int w = 0; w < 5; w++)
            {
                var type = sapi.World.EntityTypes.First(et => et.Code.Path.StartsWith("villager"));
                var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type);
                double z = foot.Z + 0.7 + (w % 3) * 1.1;
                e.Pos.SetPos(foot.X - 3.5, foot.Y + 1.05, z);
                e.PositionBeforeFalling.Set(e.Pos.X, e.Pos.Y, e.Pos.Z);
                e.AlwaysActive = true; sapi.World.SpawnEntity(e);
                if (legs == 0) legs = sapi.Event.RegisterGameTickListener(Walk, 20);
                crew.Add(e);
                var tasks = e.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>().TaskManager;
                tasks.StopTasks(); foreach (var tk in tasks.AllTasks.ToArray()) tasks.RemoveTask(tk);
                walkers.Add(e);
            }
            yield return .4;
            foreach (var e in walkers)
            {
                var target = new Vec3d(foot.X + 7.2, foot.Y + 0.55, e.Pos.Z);
                foreach (var w in Stride(e, target, 12, () => lowestFoot = Math.Min(lowestFoot, e.Pos.Y))) yield return w;
                if (e.Pos.X >= foot.X + 6.3 && e.Pos.Y >= foot.Y + 0.3) crossed++;
            }
            foreach (var e in walkers) e.Die(EnumDespawnReason.Removed);
            Check("five walkers cross the level-stopped air bridge 20 blocks up without falling", crossed == 5 && lowestFoot >= foot.Y + 0.35,
                $"{crossed}/5 crossed, lowest foot {lowestFoot - foot.Y:0.00} above hinge Y");

            // Real ship contact test: hovering ship (gravity counteracted via upward force so Y stays exactly aligned with the deck!)
            // bumps into (a) solid world-block bridge tip AND (b) both half-slab and full-plank sleeping level-stopped Axle bridges.
            // Bridge must never move or wake, and ship must stop smoothly without bouncing/pushing away.
            double shipY = foot.Y + 0.5;
            var testShip = atlas.CreateBody("touch-ship", new Vec3d(foot.X + 9.75, shipY, foot.Z + 2.0));
            for (int sx = 0; sx < 3; sx++) for (int sy = 0; sy < 2; sy++) for (int sz = 0; sz < 3; sz++) testShip.SetBlock(sx, sy, sz, "horizonshulls:planking-oak");
            Place(testShip, new Vec3d(foot.X + 9.75, foot.Y + 0.95, foot.Z + 2.0)); // X_min = foot.X + 8.25, Y_min = foot.Y - 0.05 (spans [foot.Y-0.05, foot.Y+1.95])
            testShip.LinearVelocity = new Vec3d(-0.6, 0, 0);
            double minWorldX = 1e9, maxReboundWorldVx = -1e9;
            Run(1.5, () =>
            {
                testShip.AddForce(new Vec3d(0, testShip.Mass * G, 0));
                testShip.LinearVelocity = new Vec3d(testShip.LinearVelocity.X, 0, 0);
                minWorldX = Math.Min(minWorldX, testShip.Position.X - 1.5);
                maxReboundWorldVx = Math.Max(maxReboundWorldVx, testShip.LinearVelocity.X);
            });
            bool madeWorldContact = minWorldX <= foot.X + 8.05 && testShip.Position.X - 1.5 >= foot.X + 7.80 && maxReboundWorldVx < 0.25;
            bool stillBlocksAfterTouch = !atlas.GetAllBodies().Any(b => b.Name == "bridge") && ba.GetBlock(foot.AddCopy(7, 0, 1)).Id != 0;
            atlas.RemoveBody(testShip.Id);

            bool axleCasesOk = true;
            string axleSummary = "";
            foreach (var (kind, blkCode) in new[] { ("slab", Halves), ("full", Boards) })
            {
                var axleDeck = atlas.CreateBody("axle-air-" + kind, foot.ToVec3d());
                for (int i = 0; i <= 7; i++) for (int k = 0; k < 4; k++) axleDeck.SetBlock(i, 0, k, blkCode);
                var piv = foot.ToVec3d().Add(.5, .5, 2);
                Place(axleDeck, axleDeck.Position + (piv - axleDeck.LocalToWorld(new Vec3d(.5, .5, 2))));
                atlas.TryCreateJoint(new JointSpec { Type = JointType.Axle, BodyAId = axleDeck.Id, LocalAnchorA = new Vec3d(.5, .5, 2), LocalAnchorB = piv, LocalAxisA = new Vec3d(0, 0, 1), LocalAxisB = new Vec3d(0, 0, 1), MinLimit = 0, MaxLimit = 80 * GameMath.DEG2RAD }, out var airAxle, out _);
                Run(6);
                double a0 = airAxle.CurrentAngleRad;
                bool sleptBefore = axleDeck.IsSleeping;
                var bumper = atlas.CreateBody("bumper-" + kind, new Vec3d(foot.X + 9.75, foot.Y + 0.95, foot.Z + 2.0));
                for (int sx = 0; sx < 3; sx++) for (int sy = 0; sy < 2; sy++) for (int sz = 0; sz < 3; sz++) bumper.SetBlock(sx, sy, sz, "horizonshulls:planking-oak");
                Place(bumper, new Vec3d(foot.X + 9.75, foot.Y + 0.95, foot.Z + 2.0));
                bumper.LinearVelocity = new Vec3d(-0.6, 0, 0);
                double minBumpX = 1e9, maxBumpVx = -1e9;
                Run(1.5, () =>
                {
                    bumper.AddForce(new Vec3d(0, bumper.Mass * G, 0));
                    bumper.LinearVelocity = new Vec3d(bumper.LinearVelocity.X, 0, 0);
                    minBumpX = Math.Min(minBumpX, bumper.Position.X - 1.5);
                    maxBumpVx = Math.Max(maxBumpVx, bumper.LinearVelocity.X);
                });
                double aDelta = Math.Abs(airAxle.CurrentAngleRad - a0) * GameMath.RAD2DEG;
                bool axleSleeping = axleDeck.IsSleeping;
                bool hitOk = minBumpX <= foot.X + 8.05 && bumper.Position.X - 1.5 >= foot.X + 7.80 && maxBumpVx < 0.25 && sleptBefore && axleSleeping && aDelta < 0.05;
                axleCasesOk &= hitOk;
                axleSummary += $" {kind}(minX={minBumpX - foot.X:0.00},endX={bumper.Position.X - 1.5 - foot.X:0.00},rebound={maxBumpVx:0.00},dAng={aDelta:0.000},sleep={sleptBefore}/{axleSleeping})";
                atlas.RemoveBody(bumper.Id);
                atlas.RemoveBody(axleDeck.Id);
            }
            Check("lowered air bridge (world blocks, slab Axle, full-plank Axle) is not moved/woken by real ship contact and does not push her",
                stillBlocksAfterTouch && madeWorldContact && axleCasesOk,
                $"world(intact={stillBlocksAfterTouch},minX={minWorldX - foot.X:0.00},rebound={maxReboundWorldVx:0.00}){axleSummary}");

            // Negative cases: empty air AND a standalone non-bridge winch must be rejected consistently by open/shut/state.
            var stNone = stateFn(foot.AddCopy(0, -15, 0));
            var loneWinchPos = foot.AddCopy(-4, 1, 1);
            ba.SetBlock(winchBlock.Id, loneWinchPos);
            var lwSel = new BlockSelection { Position = loneWinchPos, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) };
            builder.Slot.Itemstack = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax"))).Roll(12);
            winchBlock.OnBlockInteractStart(sapi.World, builder.Player, lwSel);
            winchBlock.OnBlockInteractStop(.1f, sapi.World, builder.Player, lwSel);
            var lwState = stateFn(loneWinchPos);
            string lwOpen = openFn(loneWinchPos), lwShut = shutFn(loneWinchPos);
            bool lwStillBraked = (ba.GetBlockEntity(loneWinchPos) as WinchEntity)?.Braked == true;
            ba.SetBlock(0, loneWinchPos);
            Check("API rejects empty positions and non-bridge winches consistently across open/shut/state",
                stNone[0] == "none" && lwState[0] == "none" && lwOpen != null && lwShut != null && lwStillBraked,
                $"air={stNone[0]}, lone={lwState[0]}, open='{lwOpen}', shut='{lwShut}', braked={lwStillBraked}");

            // Negative case: too-heavy bridge (temporarily remove counterweight) reports stuck/'too heavy', then API open clears AutoStuck.
            for (int i = 1; i <= 2; i++) for (int k = 0; k < 4; k++) ba.SetBlock(0, foot.AddCopy(-i, 0, k));
            shutFn(hinge);
            t = 0;
            while (stateFn(hinge)[0] == "moving" && t < 15) { yield return .25; t += .25; }
            var stHeavy = stateFn(hinge);
            string clearErr = openFn(hinge);
            yield return .5;
            while (atlas.GetAllBodies().Any(b => b.Name == "bridge") && t < 35) { yield return .25; t += .25; }
            var stCleared = stateFn(hinge);
            int wallId = h.Id("game:stonebricks-granite");
            for (int i = 1; i <= 2; i++) for (int k = 0; k < 4; k++) ba.SetBlock(wallId, foot.AddCopy(-i, 0, k));
            Check("too-heavy bridge reports stuck/too heavy via API and open clears stuck state",
                stHeavy[0] == "stuck" && stHeavy[1] == "too heavy" && clearErr == null && stCleared[0] == "down",
                $"heavy={stHeavy[0]}/{stHeavy[1]}, afterOpen={stCleared[0]}/{stCleared[1]}");

            // Windmill-driven bridge API check: attach a windmill rotor + shaft to the winch, verify API shut/open work with mechanical power, and nobody at the crank.
            keeper.Die(EnumDespawnReason.Removed);
            Gale(.6);
            string whyW = "";
            ba.SetBlock(h.Id("game:windmillrotor-wood-north"), winchPos.AddCopy(0, 0, -6));
            var axleBlk = sapi.World.GetBlock(new AssetLocation("game:woodenaxle-ns"));
            for (int z = -5; z < 0; z++) axleBlk.TryPlaceBlock(sapi.World, builder.Player, new ItemStack(axleBlk), new BlockSelection { Position = winchPos.AddCopy(0, 0, z), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref whyW);
            var wBlk = (BlockWinch)ba.GetBlock(winchPos);
            wBlk.tryConnect(sapi.World, builder.Player, winchPos, WinchPower.End(wBlk));
            wBlk.tryConnect(sapi.World, builder.Player, winchPos, WinchPower.End(wBlk).Opposite);
            var rotor = ba.GetBlockEntity(winchPos.AddCopy(0, 0, -6))?.GetBehavior<Vintagestory.GameContent.Mechanics.BEBehaviorWindmillRotor>();
            var sailField = typeof(Vintagestory.GameContent.Mechanics.BEBehaviorWindmillRotor).GetField("sailLength", (BindingFlags)62);
            // The mill turns before the order, as it does for a player. One that starts from rest is checked by RopeWerks itself (vs-ropewerks#27).
            IEnumerable<double> Mill(double sec) { for (double w = 0; w < sec; w += .5) { if (rotor != null) sailField?.SetValue(rotor, 4); yield return .5; } }
            double TurnsNow() => (ba.GetBlockEntity(winchPos) as WinchEntity)?.Power?.Turns ?? 0;
            foreach (var w in Mill(2)) yield return w; foreach (var w in Steady(TurnsNow, Mill)) yield return w; double turned = TurnsNow();
            string shutMill = shutFn(winchPos);
            t = 0;
            while (stateFn(winchPos)[0] == "moving" && t < 90) { if (rotor != null) sailField?.SetValue(rotor, 4); yield return .25; t += .25; }
            var stMillUp = stateFn(winchPos);
            string openMill = openFn(winchPos);
            double tDown = 0;
            while ((stateFn(winchPos)[0] == "moving" || atlas.GetAllBodies().Any(b => b.Name == "bridge")) && tDown < 60) { yield return .25; tDown += .25; }
            var stMillDown = stateFn(winchPos);
            gale = double.NaN;
            for (int z = -6; z < 0; z++) ba.SetBlock(0, winchPos.AddCopy(0, 0, z));
            Check("API shut & open work on a windmill-driven air bridge via winch position",
                turned > 5 && shutMill == null && stMillUp[0] == "up" && openMill == null && stMillDown[0] == "down",
                $"{turned:0.0} turns a minute before the order, shut='{shutMill}', up={stMillUp[0]}/{stMillUp[1]} in {t:0.0} s, open='{openMill}', down={stMillDown[0]}/{stMillDown[1]} in {tDown:0.0} s");

            // Clean up.
            ba.SetBlock(0, winchPos);
            Clear();
            for (int i = -6; i <= 12; i++) for (int k = -2; k <= 5; k++) for (int j = -4; j <= 11; j++) ba.SetBlock(0, foot.AddCopy(i, j, k));
            yield return .1;
        }

        /// <summary>dr11 / dr11b: restart the server halfway while an API-ordered air bridge is raising AND with a second sleeping level-stopped Axle bridge (verifying Axle.Held reload + Doze order).</summary>
        IEnumerable<double> BeforeAirRestart()
        {
            Clear(); Calm(); Blow(_ => new Vec3d()); yield return .2;
            var shutFn = sapi.ObjectCache["ropewerks.bridge.shut"] as System.Func<BlockPos, string>;
            var stopFn = sapi.ObjectCache["ropewerks.bridge.stop"] as System.Func<BlockPos, bool, string>;
            var (hinge, winchPos, foot) = BuildAirBridge(40, 0, 22);
            yield return .3;
            stopFn(hinge, true);
            Keeper(winchPos); yield return .5;
            shutFn(hinge);
            // Second sleeping level-stopped Axle bridge in open sky to verify Axle.Held limit-stop restoration across restart.
            var foot2 = new BlockPos(h.O.X + 40, h.Surface + 22, h.O.Z + 18, 0);
            var sleptBridge = atlas.CreateBody("air-slept", foot2.ToVec3d());
            for (int i = 0; i <= 7; i++) for (int k = 0; k < 4; k++) sleptBridge.SetBlock(i, 0, k, Halves);
            var piv2 = foot2.ToVec3d().Add(.5, .5, 2);
            Place(sleptBridge, sleptBridge.Position + (piv2 - sleptBridge.LocalToWorld(new Vec3d(.5, .5, 2))));
            atlas.TryCreateJoint(new JointSpec { Type = JointType.Axle, BodyAId = sleptBridge.Id, LocalAnchorA = new Vec3d(.5, .5, 2), LocalAnchorB = piv2, LocalAxisA = new Vec3d(0, 0, 1), LocalAxisB = new Vec3d(0, 0, 1), MinLimit = 0, MaxLimit = 80 * GameMath.DEG2RAD }, out _, out _);
            Run(6);
            // Wait until the API-ordered bridge is roughly halfway up (25-55 degrees) and save right in the middle of motion!
            double t = 0, deg = 0;
            while (t < 80)
            {
                if (atlas.GetAllBodies().FirstOrDefault(b => b.Name == "bridge") is { } db)
                {
                    deg = Math.Atan2(db.DirectionToWorld(new Vec3d(1, 0, 0)).Y, db.DirectionToWorld(new Vec3d(1, 0, 0)).X) * GameMath.RAD2DEG;
                    if (deg >= 32) break;
                }
                yield return .15; t += .15;
            }
            sapi.WorldManager.SaveGame.StoreData("robot.airbridge", System.Text.Encoding.UTF8.GetBytes($"{hinge.X} {hinge.Y} {hinge.Z} {winchPos.X} {winchPos.Y} {winchPos.Z} {deg:R} {sleptBridge.Id}"));
            Log($"BEFORE AIR RESTART bridge at {deg:0.0} deg, autoOrder={((WinchEntity)sapi.World.BlockAccessor.GetBlockEntity(winchPos))?.AutoOrder}, sleptBridge.IsSleeping={sleptBridge.IsSleeping}");
            yield return .2;
        }

        IEnumerable<double> AfterAirRestart()
        {
            var raw = sapi.WorldManager.SaveGame.GetData("robot.airbridge");
            if (raw == null) { Check("saved air bridge state exists", false, $"missing"); yield break; }
            var p = System.Text.Encoding.UTF8.GetString(raw).Split(' ');
            var hinge = new BlockPos(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), 0);
            var winchPos = new BlockPos(int.Parse(p[3]), int.Parse(p[4]), int.Parse(p[5]), 0);
            double savedDeg = double.Parse(p[6], System.Globalization.CultureInfo.InvariantCulture);
            var sleptId = Guid.Parse(p[7]);
            var openFn = sapi.ObjectCache["ropewerks.bridge.open"] as System.Func<BlockPos, string>;
            var stateFn = sapi.ObjectCache["ropewerks.bridge.state"] as System.Func<BlockPos, string[]>;
            // After the start the villager has a mind of their own again and may walk away. Another one takes over the crank.
            foreach (var e in sapi.World.GetEntitiesAround(winchPos.ToVec3d(), 12, 12, e => e.Code.Path.StartsWith("villager"))) e.Die(EnumDespawnReason.Removed);
            var keeper = Keeper(winchPos); yield return 2.5;
            var sleptBody = atlas.GetBody(sleptId);
            var sleptAxle = sleptBody == null ? null : atlas.GetAllJoints().FirstOrDefault(j => j.BodyAId == sleptId && j.Type == JointType.Axle);
            double sleptDeg = sleptAxle?.CurrentAngleRad * GameMath.RAD2DEG ?? -99;
            Check("sleeping level-stopped Axle bridge in open sky stays asleep at 0 deg after restart (Axle.Held limit stop)",
                sleptBody != null && sleptBody.IsSleeping && Math.Abs(sleptDeg) < 0.2,
                $"present={sleptBody != null}, sleeping={sleptBody?.IsSleeping}, angle={sleptDeg:0.00} deg");
            if (sleptBody != null) atlas.RemoveBody(sleptId);

            // Without calling shut again, the persisted AutoOrder resumes and finishes raising to 'up'!
            double t = 0;
            while (stateFn(hinge)[0] == "moving" && t < 160) { yield return .25; t += .25; }
            var stUp = stateFn(hinge);
            Check("after a restart halfway up, the air bridge automatically finishes raising to 'up'", savedDeg >= 20 && stUp[0] == "up",
                $"saved at {savedDeg:0.0} deg, resumed to {stUp[0]}/{stUp[1]} in {t:0.0} s");

            // Now lower back to level via API after restart and verify LevelStop survived and it becomes blocks!
            openFn(hinge);
            t = 0;
            while ((stateFn(hinge)[0] == "moving" || atlas.GetAllBodies().Any(b => b.Name == "bridge")) && t < 60) { yield return .2; t += .2; }
            var stDown = stateFn(hinge);
            bool back = !atlas.GetAllBodies().Any(b => b.Name == "bridge") && (sapi.World.BlockAccessor.GetBlockEntity(hinge) as HingeEntity)?.LevelStop == true;
            Check("after restart, API open lowers it to level stop and restores solid blocks", stDown[0] == "down" && back,
                $"state={stDown[0]}/{stDown[1]}, blocksRestored={back} in {t:0.0} s");

            keeper.Die(EnumDespawnReason.Removed);
            sapi.World.BlockAccessor.SetBlock(0, winchPos);
            Clear();
            yield return .1;
        }
    }
}
