using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    // Lines from the quay, and what lies between the ship and where she goes.
    public sealed partial class Voyage
    {
        // ------------------------------------------------------------ drawn in by lines and winches

        /// <summary>How hard the winches can pull, for each kilogram that has to be moved, in newtons. Enough to hold a balloon in a storm, not enough to push through a wall.</summary>
        const double LinePull = 2.5, TurnPull = 1.2;
        /// <summary>She lies in her place to within this, and is made fast.</summary>
        const double Hand = .12, HandTurn = .04;
        /// <summary>So long nothing may move before the lines are let go: something is in the way.</summary>
        const double GiveUpSec = 15;
        bool settling;
        Vec3d steady = new(), steadyTurn = new();
        double nearest, stuck;
        /// <summary>Where the lines were just let go because something is in the way, until the players there have been told.</summary>
        internal Vec3d LetGoAt;

        /// <summary>So long the lines pull at most, whatever gets nearer and farther meanwhile.</summary>
        const double AtMostSec = 120;
        /// <summary>So far off the quay she is levelled, turned and brought abreast of her place, before she comes in.</summary>
        const double StandOff = 1.5;
        double pulling;
        Vec3d asked;
        bool goingIn;

        void MakeFast() { settling = goingIn = false; asked = null; steady = new Vec3d(); steadyTurn = new Vec3d(); nearest = double.MaxValue; stuck = pulling = 0; }

        IBlockAccessor world;
        /// <summary>The quays that had to let her go because something was in the way. They leave her alone until she has been away or somebody sends her there.</summary>
        readonly List<BlockPos> refused = new();
        internal bool Refuses(BlockPos quay) => refused.Contains(quay);

        /// <summary>The way out from a quay: where its berth points, or square to the ship that lies there while it is not loaded. Null where there is no quay.</summary>
        Vec3d WayOut(BlockPos quay, Vec3d place, double heading)
        {
            if (quay == null || place == null) return null;
            if (world?.GetBlock(quay) is BlockBerth berth) return new Vec3d(berth.Outward.Normali.X, 0, berth.Outward.Normali.Z);
            double x = Math.Sin(heading), z = Math.Cos(heading), side = (place.X - quay.X - .5) * x + (place.Z - quay.Z - .5) * z;
            return Math.Abs(side) < .3 ? null : new Vec3d(side > 0 ? x : -x, 0, side > 0 ? z : -z);
        }

        /// <summary>
        /// Pulls and turns the ship towards her place, and says when she is there. The lines only pull: wind, water, ground and whatever stands in the way act on her as always.
        /// A ship that is not level, or not abreast of her place, is first held off the quay. Otherwise her bow or her keel would catch on its edge.
        /// </summary>
        bool DrawIn(double dt, Vec3d place, AtlasQuatD facing)
        {
            var body = ship.Body; body.IsAnchored = false; body.Wake();
            // Balloons that were made fast with her at another berth, or by a game that was saved on the way in.
            if (pulling == 0) foreach (var b in ship.Balloons) if (b.IsAnchored) { ReleaseRopedBalloons(); break; }
            var way = place - body.Position; var v = body.LinearVelocity; double flat = Math.Sqrt(way.X * way.X + way.Z * way.Z), up = way.Y;
            var turn = QuatNorm(QuatMul(facing, QuatConj(QuatNorm(body.Rotation)))); if (turn.W < 0) turn = new AtlasQuatD(-turn.X, -turn.Y, -turn.Z, -turn.W);
            double sin = Math.Sqrt(turn.X * turn.X + turn.Y * turn.Y + turn.Z * turn.Z), angle = 2 * Math.Atan2(sin, turn.W);
            // One that hangs under balloons keeps swinging a little. It is taken from a bit farther, and given more time.
            bool hangs = ship.Balloons.Count > 0; double hand = hangs ? 2.5 : 1;
            if (flat < Hand * hand && Math.Abs(up) < Hand * hand && angle < HandTurn * hand && v.Length() < .4)
            {
                settling = true; body.LinearVelocity = new Vec3d(); body.AngularVelocity = new Vec3d(); AnchorRopedBalloons(); return true;
            }

            // A ship that hangs under balloons is taken in slowly. The lines hold her balloons as well, as they do on a real airship. If they pulled at the light hull alone, it would swing until one stay carries everything.
            double haste = hangs ? .8 : DrawMoveSpeed, climb = hangs ? .5 : 1.2;
            double wantX, wantZ, rise = GameMath.Clamp(.9 * up, -climb, climb), left;
            if (WayOut(BerthPos, place, BerthHeading) is { } n)
            {
                double off = -(way.X * n.X + way.Z * n.Z), side = way.X * n.Z - way.Z * n.X, loose = goingIn ? 2.5 : 1;
                bool abreast = Math.Abs(side) < .3 * loose && Math.Abs(up) < .3 * loose && angle < .06 * loose;
                if (abreast != goingIn) { goingIn = abreast; nearest = double.MaxValue; stuck = 0; }
                double to = goingIn ? 0 : StandOff + Math.Min(4, body.BoundingRadius * Math.Sin(Math.Min(angle, 1.5))), free = goingIn ? 1 : GameMath.Clamp(off - to + 1, 0, 1);
                double outwards = GameMath.Clamp(.9 * (to - off), -haste, haste), along = GameMath.Clamp(.9 * side, -haste, haste) * free;
                wantX = n.X * outwards + n.Z * along; wantZ = n.Z * outwards - n.X * along; rise *= free; left = Math.Abs(to - off) + Math.Abs(side) + Math.Abs(up) + 2 * angle;
            }
            else
            {
                double fast = Math.Min(haste, .9 * flat); wantX = flat > 1e-6 ? way.X / flat * fast : 0; wantZ = flat > 1e-6 ? way.Z / flat * fast : 0; left = flat + Math.Abs(up) + 2 * angle;
            }

            if (left < nearest - .05) { nearest = left; stuck = 0; } else stuck += dt;
            if (stuck > (hangs ? 2 : 1) * GiveUpSec || (pulling += dt) > AtMostSec) { var quay = BerthPos; if (State == VoyageState.Berthing) Tell("voyage-blocked"); Undock(20); LastError = "berth-blocked"; LetGoAt = body.Position.Clone(); if (quay != null && !refused.Contains(quay)) refused.Add(quay); if (ship.HasSteersman && ship.Flying) ship.Man.Hold(Holds.Place); return false; }

            // The speed that is asked of a hanging ship builds up slowly, from that of hull and balloons together. What the lines have to hold for long, such as the wind, is told from that too. Told from the hull alone, which weighs little and swings, they would keep it swinging.
            var goes = v; if (hangs) { goes = v * body.Moves; double all = body.Moves; foreach (var b in ship.Balloons) { goes += b.LinearVelocity * b.Moves; all += b.Moves; } goes *= 1 / all; }
            asked ??= goes.Clone();            asked = new Vec3d(Eased(asked.X, wantX), Eased(asked.Y, rise), Eased(asked.Z, wantZ));
            double Eased(double now, double want) { double step = !hangs ? 1e9 : (Math.Abs(now) > haste ? 1 : .3) * dt; return now + GameMath.Clamp(want - now, -step, step); }          // one that comes in fast is held back harder, or she would run into the quay
            Vec3d lacks = asked - v, kept = asked - goes;
            // A ship that does not fly may have to be lifted out of the water to lie level with the quay, or pressed down into it.
            double most = body.Moves * LinePull, lift = ship.Flying ? most : Math.Max(most, ship.Mass * 9.81 * 1.3), press = ship.Flying ? most : Math.Max(most, ship.Mass * 9.81 * 10);
            steady = new Vec3d(GameMath.Clamp(steady.X + kept.X * dt * .8, -LinePull, LinePull), GameMath.Clamp(steady.Y + kept.Y * dt * (ship.Flying ? .8 : 16), -press / body.Moves, lift / body.Moves), GameMath.Clamp(steady.Z + kept.Z * dt * .8, -LinePull, LinePull));
            var pull = (lacks * 2 + steady) * body.Moves; double across = Math.Sqrt(pull.X * pull.X + pull.Z * pull.Z), share = across > most ? most / across : 1;
            body.AddForce(new Vec3d(pull.X * share, GameMath.Clamp(pull.Y, -press, lift), pull.Z * share));
            foreach (var b in ship.Balloons)
            {
                var held = (asked - b.LinearVelocity) * 2 + steady; double hard = held.Length(); b.Wake(); b.AddForce(held * (b.Moves * Math.Min(1, LinePull / Math.Max(1e-6, hard))));
            }

            double quick = Math.Min(hangs ? .15 : DrawTurnSpeed, (hangs ? .6 : 1.5) * angle); var axis = sin > 1e-9 ? new Vec3d(turn.X / sin, turn.Y / sin, turn.Z / sin) : new Vec3d();
            var slow = QuatRot(QuatConj(QuatNorm(body.Rotation)), axis * quick - body.AngularVelocity); var heavy = body.Inertia * (ship.Moves / body.Moves);          // a balloon on ropes has to come round too
            steadyTurn = new Vec3d(GameMath.Clamp(steadyTurn.X + slow.X * dt * 2, -TurnPull, TurnPull), GameMath.Clamp(steadyTurn.Y + slow.Y * dt * 2, -TurnPull, TurnPull), GameMath.Clamp(steadyTurn.Z + slow.Z * dt * 2, -TurnPull, TurnPull));
            double light = body.Moves / ship.Moves; double Of(double s, double kept, double i) => GameMath.Clamp(3 * light * s + kept, -TurnPull, TurnPull) * i;
            body.AddTorque(body.DirectionToWorld(new Vec3d(Of(slow.X, steadyTurn.X, heavy.X), Of(slow.Y, steadyTurn.Y, heavy.Y), Of(slow.Z, steadyTurn.Z, heavy.Z))));
            return false;
        }

        // ------------------------------------------------------------ land on the way

        const double LandClear = 3, LookMost = 360, LookNear = 56;
        /// <summary>The keel has to be this high to clear the land ahead, how far away the first land is that is too high for her now, how far the land is known, and where she waits until she is above it.</summary>
        double over = double.NegativeInfinity, tooHigh = double.MaxValue, sight = double.MaxValue, lookIn, forgetIn;
        /// <summary>How high her keel may be below the roof she is under, how high it has to be to clear what is right beside her, and how far down she has come.</summary>
        double under = double.MaxValue, stands = double.NegativeInfinity, lowest = double.MaxValue;
        /// <summary>She has to come down before she goes on.</summary>
        bool sinks;
        /// <summary>
        /// So long she has not moved although her place at the quay is near, and so long she looks all around her because of that.
        /// The end of the way is not looked at, or she would rise in front of every quay and the lines would miss her. When she has caught on its edge from the side or from behind, that edge has to count.
        /// </summary>
        double still, caught; const double StillFor = 8, RiseFor = 45;
        Vec3d wait, home;
        /// <summary>Land that was looked at when it was loaded for her, by chunk. Nothing there yet when it was only asked for.</summary>
        readonly Dictionary<long, ushort[]> land = new();
        readonly BlockPos spot = new(0, 0, 0, 0);

        void ForgetLand() { over = stands = double.NegativeInfinity; tooHigh = sight = under = lowest = double.MaxValue; lookIn = 0; wait = null; sinks = false; still = caught = 0; land.Clear(); roofed.Clear(); }

        /// <summary>She stands before land that is too high or not known yet.</summary>
        public bool Waits => wait != null;
        /// <summary>How much of her speed the engines take off, in blocks a second every second.</summary>
        double Slows => ship.IsHelicopter ? .8 : Math.Min(Steersman.Brakes, .3 * ship.MostThrust / Math.Max(1, ship.Moves));
        /// <summary>As fast as she may go when she has to stand still after so many blocks.</summary>
        double Within(double blocks) { if (blocks > 1e6) return double.MaxValue; double a = Slows, t = Turnabout; return a * (Math.Sqrt(t * t + 2 * Math.Max(0, blocks - 6) / a) - t); }
        /// <summary>How far she still goes before she stands. The propellers need a while until they pull back, and until then she goes on as fast.</summary>
        double Stops(double v) => v * Turnabout + v * v / (2 * Math.Max(.02, Slows));
        double Turnabout => ship.IsHelicopter ? 0 : 5;

        /// <summary>How high the land, the trees and the buildings are in a chunk. Null where that is not known. Then it is asked for.</summary>
        ushort[] Land(IBlockAccessor ba, int cx, int cz)
        {
            if (ba.GetMapChunk(cx, cz)?.RainHeightMap is { } now) return now;
            long key = (long)cx << 32 | (uint)cz; if (land.TryGetValue(key, out var seen)) return seen;
            if (ship.Api is not { } sapi || !ba.IsValidPos(cx * 32, 1, cz * 32)) return null;
            if (land.Count > 400) land.Clear(); land[key] = null;
            sapi.WorldManager.LoadChunkColumnPriority(cx, cz, new ChunkLoadOptions { KeepLoaded = false, OnLoaded = () => { if (sapi.World.BlockAccessor.GetMapChunk(cx, cz)?.RainHeightMap is { } map) land[key] = (ushort[])map.Clone(); } });
            return null;
        }

        /// <summary>What was found under roofs, by place. Looked at again every ten seconds.</summary>
        readonly Dictionary<(int X, int Z, int From), (double Top, double Lid)> roofed = new();

        /// <summary>What she has to clear below a roof when she comes along with her keel so high, and where the roof begins above it. Without a gap at about her own altitude that she fits in, all of it is land. So is a tree, even where there is room under its branches.</summary>
        (double Top, double Lid) Below(IBlockAccessor ba, int x, int z, double keelY, int roof)
        {
            // what lies just under her still counts, or she would sink onto it again
            int from = Math.Max(1, (int)Math.Floor(keelY - LandClear) - 1), room = (int)Math.Ceiling(ship.TopRelKeel) + 1, last = from - 1, far = (int)keelY + room + 16; double top = roof + 1, lid = double.MaxValue;
            if (roofed.TryGetValue((x, z, from), out var known)) return known;
            spot.Set(x, roof, z); var cover = ba.GetBlock(spot); bool tree = cover.BlockMaterial == EnumBlockMaterial.Leaves || cover.Code?.Path.StartsWith("log-grown") == true;
            for (int y = from; y <= roof && !tree; y++)
            {
                spot.Set(x, y, z); if ((y == from || (y & 31) == 0) && ba.GetChunkAtBlockPos(spot) == null) return (roof + 1, double.MaxValue);          // not loaded, and it would look like air
                if (top <= roof && y > far) { lid = y; break; }          // high enough, whatever is above
                if (ba.GetBlock(spot).GetCollisionBoxes(ba, spot) is not { Length: > 0 }) { if (y - last >= room && top > roof) top = last < from ? double.NegativeInfinity : last + 1; }
                else if (top <= roof) { lid = y; break; }
                else if ((last = y) > keelY + LandClear + 1) break;
            }
            return roofed[(x, z, from)] = (top, lid);
        }

        /// <summary>
        /// Looks along the way for land, trees and buildings that reach up to the keel, as far as she needs to stop. Land that is not loaded yet is loaded, and she goes no faster than she can stop within what she knows.
        /// At the place she goes to, what lies below her keel there only has to be below it: whoever chose the place knows what is there. Where she casts off a block of room is enough. A quay counts until she is off it on the side where she will lie, and she keeps her distance above it wherever she comes from.
        /// Under a roof she keeps below it. A roof over her place she comes to from the side, low enough to fit in.
        /// </summary>
        void LookAhead(double dt, IBlockAccessor ba, Vec3d pos, double dx, double dz, double dist, double keelY)
        {
            if ((forgetIn -= dt) < 0) { forgetIn = 10; roofed.Clear(); foreach (var key in land.Where(e => e.Value == null).Select(e => e.Key).ToList()) land.Remove(key); }
            var goes = ship.Body.LinearVelocity; still = TargetBerth != null && dist is > 3 and < 40 && goes.X * goes.X + goes.Z * goes.Z < .06 ? still + dt : 0;
            caught = still > StillFor ? RiseFor : caught - dt;
            if ((lookIn -= dt) > 0) { Judge(pos); return; }
            double room = under; lookIn = .3; over = stands = double.NegativeInfinity; tooHigh = sight = under = double.MaxValue; sinks = false; if (dist < 1e-3) { wait = null; return; }
            var v = ship.Body.LinearVelocity; double far = Math.Min(LookMost, LookNear + Stops(Math.Sqrt(v.X * v.X + v.Z * v.Z)));
            var n = WayOut(TargetBerth, TargetCenter, TargetHeading); bool outside = n != null && OffQuay(pos, n) > 1.5, fits = ship.Balloons.Count == 0; double reach = 0;
            foreach (var r in ship.SwashRotors) reach = Math.Max(reach, Math.Sqrt(r.ForeOffset * r.ForeOffset + r.SideOffset * r.SideOffset) + r.Radius + 1);
            double wide = Math.Min(14, Math.Max(reach, ship.Body.BoundingRadius)), askew = ship.Bearing - Math.Atan2(-dz, dx), beam = Math.Min(14, Math.Max(reach, ship.HullHalfLength * Math.Abs(Math.Sin(askew)) + ship.HullHalfWidth * Math.Abs(Math.Cos(askew)) + 1)), end = Math.Min(far, n == null ? dist - wide - 3 : outside ? dist - wide : Math.Max(dist, caught > 0 ? wide : 0)), ux = dx / dist, uz = dz / dist, close = 2 * wide + 4, nearby = wide + 24;
            double edge = n == null ? 0 : (TargetBerth.X + .5) * n.X + (TargetBerth.Z + .5) * n.Z + 1, low = double.MaxValue, fit = double.MaxValue, roofs = double.NegativeInfinity, pass = double.MaxValue, passAt = double.MaxValue, passTop = double.NegativeInfinity; int lanes = (int)Math.Ceiling(beam);
            for (int k = -lanes; k <= lanes; k++)
            {
                // Block by block around her, or she would catch on a single post. Far ahead every third lane will do.
                double side = beam * k / lanes, last = k % 3 == 0 || Math.Abs(k) == lanes ? end : Math.Min(end, nearby); int lastX = int.MinValue, lastZ = 0; ushort[] map = null;
                for (double s = -wide; s <= last; s++)
                {
                    int x = (int)Math.Floor(pos.X + ux * s - uz * side), z = (int)Math.Floor(pos.Z + uz * s + ux * side); bool off = n == null || (x + .5) * n.X + (z + .5) * n.Z >= edge; if (outside && !off) continue;
                    if (x >> 5 != lastX || z >> 5 != lastZ) { lastX = x >> 5; lastZ = z >> 5; map = Land(ba, lastX, lastZ); }
                    int known = map?[(z & 31) * 32 + (x & 31)] ?? 0; if (known <= 0) { if (s <= 0) continue; sight = Math.Min(sight, Math.Max(0, s - wide)); break; }
                    double top = known + 1; if (top <= over - LandClear && top + 1 <= keelY) continue;
                    bool there = Math.Abs(x - TargetCenter.X) < close && Math.Abs(z - TargetCenter.Z) < close; double at = there && s > wide ? Math.Min(keelY, TargetKeelY) : keelY;
                    if (fits && top > at + 2 && (there || s < nearby) && Below(ba, x, z, at, known) is var gap && gap.Top < top)
                    {
                        double tops = gap.Lid - ship.TopRelKeel;
                        if (keelY <= tops)
                        {
                            if (s <= wide) under = Math.Min(under, tops - .5); else { pass = Math.Min(pass, tops - .5); passAt = Math.Min(passAt, s - wide); passTop = Math.Max(passTop, top + LandClear); }
                            top = gap.Top;
                        }
                        else if (there && s > wide) { low = Math.Min(low, s - wide); fit = Math.Min(fit, tops - .5); roofs = Math.Max(roofs, top + LandClear); continue; }
                    }
                    double clear = there && off && top <= TargetKeelY + (n == null ? 1.5 : CaptureVert - 1) ? .5 : (n == null || off) && home != null && Math.Abs(x - home.X) < close && Math.Abs(z - home.Z) < close ? 1 : LandClear;
                    clear = Math.Max(.3, Math.Min(clear, room - top)); double least = top + GameMath.Clamp(clear - .5, 0, 1);
                    if (top + clear > over) over = top + clear;
                    if (s < wide && least > stands) stands = least;
                    if (s > 0 && least > keelY && s - wide < tooHigh) tooHigh = Math.Max(0, s - wide);
                }
            }
            // Where she drifts, when that is another way than the one she looks along. In still air she comes in by a wide bow, and braking hardly makes it shorter. So she rises above what lies in it.
            double fast = Math.Sqrt(v.X * v.X + v.Z * v.Z);
            if (n == null && !ship.IsHelicopter && fast > 1 && Math.Abs(ux * v.Z - uz * v.X) > .3 * fast)
            {
                double vx = v.X / fast, vz = v.Z / fast, until = Math.Min(LookMost, Stops(fast) + 16);
                for (double side = -wide; side <= wide; side += 3)
                    for (double s = wide; s <= until; s++)
                    {
                        int x = (int)Math.Floor(pos.X + vx * s - vz * side), z = (int)Math.Floor(pos.Z + vz * s + vx * side), high = Land(ba, x >> 5, z >> 5)?[(z & 31) * 32 + (x & 31)] ?? 0; if (high <= 0) break;
                        over = Math.Max(over, high + 1 + LandClear);
                    }
            }
            if (under < double.MaxValue) under = Math.Min(under, pass);
            else if (Math.Max(TargetKeelY, over) > pass)
            {
                // There is room under something ahead, but she has to go higher than that: over it all.
                over = Math.Max(over, passTop); if (keelY < passTop - 2) tooHigh = Math.Min(tooHigh, passAt);
            }
            if (low < double.MaxValue)
            {
                sinks = over <= fit; if (!sinks) over = Math.Max(over, roofs);          // something in between is higher than the way in, so she goes over it all
                if (sinks || keelY < roofs - 2) tooHigh = Math.Min(tooHigh, low);
            }
            Judge(pos);
        }

        /// <summary>The altitude her keel goes to: that of the place she is bound for, above the land in between and below a roof over her.</summary>
        double Keel() => Math.Min(Math.Max(TargetKeelY, over), under);

        /// <summary>She is getting on with climbing over what is in the way, or with coming down to fit in below a roof.</summary>
        bool Gains(double keelY)
        {
            if (wait == null) return false;
            if (sinks) { if (keelY >= lowest - 1) return false; lowest = keelY; return true; }
            if (keelY <= highest + 1) return false; highest = keelY; return true;
        }

        /// <summary>The lines reach her from outside, or past the end of the quay when she lies ahead or astern of her place. They cannot pull her through it.</summary>
        bool CanCatch(Vec3d pos, Vec3d n)
        {
            double off = OffQuay(pos, n), along = Math.Abs((pos.X - TargetCenter.X) * n.Z - (pos.Z - TargetCenter.Z) * n.X);
            return off > 1 || off > -4 && along > ship.Body.BoundingRadius * .7;
        }

        /// <summary>How far outside her place at the quay she is. Negative on the side of the land.</summary>
        double OffQuay(Vec3d pos, Vec3d n) => (pos.X - TargetCenter.X) * n.X + (pos.Z - TargetCenter.Z) * n.Z;

        void Judge(Vec3d pos)
        {
            var v = ship.Body.LinearVelocity; double known = ship.IsHelicopter ? Math.Min(tooHigh, sight) : tooHigh;
            if (known < 1e6 && known < Stops(Math.Sqrt(v.X * v.X + v.Z * v.Z)) + 6) { if (wait == null) { wait = pos.Clone(); ship.Man.ResetDrive(); } }
            else if (wait != null) { wait = null; ship.Man.ResetDrive(); }
        }
    }
}
