using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>A winch, worked as a player works it: a coil goes on, a stone falls with the chain, the brake catches it, the crank brings it back. On land and aboard.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> Winching()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1; var ba = sapi.World.BlockAccessor; ItemCoil Coil(string m) => (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m)); var ropes = sapi.ModLoader.GetModSystem<RopeSystem>(); var deed = typeof(RopeSystem).GetMethod("Do", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (bool aboard in new[] { false, true })
            {
                string where = aboard ? "aboard" : "on land"; var who = Person("winchman", 990003); BlockPos pos; Ship s = null; ISubGridBody b = null;
                if (!aboard) { pos = Stone(40, 34, 0).UpCopy(); }
                else { s = Flyer(45, h.Surface + 1, 0); Up(s, 14); b = s.Body; b.IsAnchored = true;          // a ship this light would go down with the stone
                     var hp = b.GetBlockPositions().First(q => b.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm")); b.SetBlock(hp.X - 1, hp.Y, hp.Z + 3, "horizonshulls:planking-oak"); b.SetBlock(hp.X - 1, hp.Y, hp.Z + 4, "horizonshulls:planking-oak"); pos = atlas.LivePos(b.Id, hp.X - 1, hp.Y + 1, hp.Z + 4); yield return .3; }
                var block = (BlockWinch)sapi.World.GetBlock(new AssetLocation("ropewerks:winch-south")); ba.SetBlock(block.Id, pos); yield return .3; WinchEntity W() => ba.GetBlockEntity(pos) as WinchEntity; if (W() == null) { Check($"a winch stands {where}", false, $"{ba.GetBlock(pos).Code}"); continue; }
                var sel = new BlockSelection { Position = pos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }; void Click() { block.OnBlockInteractStart(sapi.World, who.Player, sel); block.OnBlockInteractStop(.1f, sapi.World, who.Player, sel); } void Hold(double sec) { block.OnBlockInteractStart(sapi.World, who.Player, sel); block.OnBlockInteractStep(1, sapi.World, who.Player, sel); Run(sec); block.OnBlockInteractStop((float)sec, sapi.World, who.Player, sel); }
                { var at = aboard ? b.LocalToWorld(new Vec3d(0, 2, 0)) : pos.ToVec3d(); who.Body.Pos.SetPos(at.X, at.Y, at.Z); }
                who.Slot.Itemstack = Coil("iron").Roll(40); Click(); var r = W().Rope; Check($"a coil goes onto a winch {where}", r != null && who.Slot.Empty && r.Length < .8 && Math.Abs(r.Full - 40) < 1e-6 && W().Braked && RopeSystem.OnWinch(r), $"{r?.Length:0.0} of {r?.Full:0.0} blocks out, {who.Told.LastOrDefault()}"); if (r == null) continue;
                // a stone hangs on the end, and falls when the brake comes off
                atlas.SetRopeLength(r.Id, 1.6, r.Full); Run(1);          // enough chain to reach the ring: hooked on too short it would jerk, or tear
                var stone = atlas.CreateBody("stone", r.PointAt(0)); stone.SetBlock(0, 0, 0, "game:rock-granite"); var ring = new Vec3d(.5, 1, .5); Place(stone, stone.Position + (r.PointAt(0) - stone.LocalToWorld(ring)) + new Vec3d(0, -.3, aboard ? .6 : .6)); atlas.TieRope(r.Id, false, RopeEnd.ToBody(stone.Id, ring, new BlockPos(0, 0, 0, 0))); Run(5); double hung = r.Length, y0 = stone.Position.Y; double tons = stone.Mass / 1000;
                // the brake screw, notch by notch: how fast it comes down with that, and each time the lever catches it again
                var knob = new BlockSelection { Position = pos, Face = BlockFacing.UP, HitPosition = new Vec3d(.1, .9, .5), SelectionBoxIndex = BlockWinch.Screw }; void Screw(bool tighter) { who.Body.Controls.ShiftKey = tighter; block.OnBlockInteractStart(sapi.World, who.Player, knob); block.OnBlockInteractStop(.1f, sapi.World, who.Player, knob); who.Body.Controls.ShiftKey = false; }
                int began = W().Notch; for (int i = 0; i < 6; i++) Screw(true); int least = W().Notch; Check($"{where} the brake screw goes notch by notch and stops at its end", began == 2 && least == 0 && W().Braked, $"began at {began}, tight {least}, still locked {W().Braked}");
                foreach (var (notch, drop) in new[] { (0, 2.0), (1, 3.0), (2, 6.0), (3, 9.0), (4, 9.0) })
                {
                    while (W().Notch < notch) Screw(false); double lets = WinchEntity.Lets[notch], from = stone.Position.Y; Click(); bool goes = W().Gear == -1; double t0 = clock, fast = 0; for (int i = 0; i < 400 && from - stone.Position.Y < drop; i++) { Run(.05); fast = Math.Max(fast, r.Running); } double took = clock - t0, book = Math.Sqrt(2 * drop / G); Click(); double top = 0; Run(6, () => top = Math.Max(top, r.Tension)); double out1 = r.Length; Run(3);
                    bool pace = double.IsFinite(lets) ? took > drop / lets * .97 && took < drop / lets + 2.2 && fast < lets * 1.1 : took < book * 1.25 && fast > 5;
                    Check($"{where}, screw at {notch + 1} of 5: {(double.IsFinite(lets) ? $"the stone comes down at {lets:0.0}" : "nothing holds the stone back")}, and the lever catches it", hung < 3 && goes && pace && atlas.Ropes.Contains(r) && Math.Abs(r.Length - out1) < .05 && r.Length < 35 && W().Gear == 0, $"{tons:0.0} t, {drop:0} blocks in {took:0.0} s (in free fall {book:0.0}), {fast:0.0} blocks/s, jerk {top / 9810:0.0} of 10 t, hangs at {r.Length:0.0}");
                    if (notch < 4) for (double at = r.Length; at > hung; at -= .1) { atlas.SetRopeLength(r.Id, Math.Max(hung, at - .1), r.Full); Run(.05); } Run(4);
                }
                // two and a half tons are too much for one crank
                double out2 = r.Length; Hold(4); double heavy = out2 - r.Length; atlas.RemoveBody(stone.Id); Run(.2); var light = atlas.CreateBody("bucket", r.PointAt(0)); light.SetBlock(0, 0, 0, "game:planks-aged-ud"); Place(light, light.Position + (r.PointAt(0) - light.LocalToWorld(ring))); atlas.TieRope(r.Id, false, RopeEnd.ToBody(light.Id, ring, new BlockPos(0, 0, 0, 0))); Run(4); double l0 = r.Length; Hold(8);
                Check($"{where} one crank lifts {light.Mass:0} kg and not {tons:0.0} t", Math.Abs(heavy) < .1 && l0 - r.Length > .6 && who.Told.Contains("ropewerks-winch-too-heavy") && W().Braked, $"the stone came up {heavy:0.00}, the other came up {l0 - r.Length:0.0} blocks in 8 s, then braked {W().Braked}");
                // cut below the winch: what is on the drum stays there
                double full = r.Full; var two = atlas.PartRope(r.Id, 2); var on = W().Rope; Check($"{where} a cut chain stays on the drum", two != null && on != null && on.Id == two[1].Id && !RopeSystem.OnWinch(two[0]) && Math.Abs(on.Full - (full - 2)) < 1e-6, $"{on?.Length:0.0} of {on?.Full:0.0} on the winch, the piece below is {two?[0].Length:0.0}"); yield return .2;
                who.Body.Entity(true); block.OnBlockInteractStart(sapi.World, who.Player, sel); who.Body.Entity(false); Check($"{where} Ctrl and a click takes the coil off", W().Rope == null && Math.Abs(ItemCoil.LengthOf(who.Slot.Itemstack) - (full - 2)) < .06, $"{ItemCoil.LengthOf(who.Slot.Itemstack):0.0} blocks in the hand");
                // broken with something on it: the rope is not lost
                Click(); r = W().Rope; if (r == null) { Check($"{where} the coil goes on again", false, $"{who.Told.LastOrDefault()}"); continue; } double had = r.Full, reach = 1.6; atlas.SetRopeLength(r.Id, reach, had); Run(1); Place(light, light.Position + (r.PointAt(0) - light.LocalToWorld(ring)) + new Vec3d(0, -.2, .6)); atlas.TieRope(r.Id, false, RopeEnd.ToBody(light.Id, ring, new BlockPos(0, 0, 0, 0))); Run(4); string snapped = $", pulled {r.Tension:0} before with {r.Length:0.0} out"; bool snaps = false; void Snap(IRope one, IRope two) { snaps = true; snapped += $", snapped at {one.Length:0.0} of {one.Length + two.Length:0.0} with {one.Strain:0.0} and {two.Strain:0.0} of what it bears"; } atlas.RopeBroke += Snap; W().OnBlockBroken(null); ba.SetBlock(0, pos); for (int i = 0; i < 20; i++) { Run(.05); if (i < 6 && !snaps) snapped += $", pull {string.Join(" ", new[] { atlas.GetRope(r.Id)?.Tension ?? -1 }.Select(x => x.ToString("0")))}"; } atlas.RopeBroke -= Snap; Check($"{where} a broken winch lets all of its chain go, and loses none", atlas.GetRope(r.Id) is { } fell && fell.B.Tie == RopeTie.Loose && Math.Abs(fell.Length - had) < 1e-6 && !RopeSystem.OnWinch(fell), $"{atlas.GetRope(r.Id)?.Length:0.0} of {had:0.0} blocks, end {atlas.GetRope(r.Id)?.B.Tie}{snapped}");
                if (!aboard) { ba.SetBlock(0, pos.DownCopy()); } Clear(); yield return .3;
            }
        }
    }
    internal static class Keys { public static void Entity(this EntityPlayer e, bool ctrl) => e.Controls.CtrlKey = ctrl; }
}
