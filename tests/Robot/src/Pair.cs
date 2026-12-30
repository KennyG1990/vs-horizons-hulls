using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Two players on one airship, each in their own game: the captain steers, the mate stands, walks and jumps. Then they change places.</summary>
    public sealed partial class Hands
    {
        EntityPlayer Other => capi.World.AllOnlinePlayers.Select(p => p.Entity).FirstOrDefault(e => e != null && e.EntityId != Me.EntityId);
        ISubGridBody Vessel => mine.GetAllBodies().Where(b => !b.Tags.ContainsKey(Ship.BalloonTag)).OrderByDescending(b => b.BlockCount).FirstOrDefault(b => b.GetBlockPositions().Any(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm")));      // a balloon comes a moment before the word that it is one
        double Sea; double High(ISubGridBody b) => b.Position.Y - Sea;
        BlockPos wheelCell; Guid wheelOf;
        /// <summary>On the deck: within the hull, seen from the helm, and no higher than a jump.</summary>
        bool On(ISubGridBody b, Entity e) { if (wheelOf != b.Id) (wheelOf, wheelCell) = (b.Id, Part(b, "helm")); var l = b.WorldToLocal(e.Pos.XYZ); double x = l.X - wheelCell.X, z = l.Z - wheelCell.Z - .5; return x > -11 && x < 6 && Math.Abs(z) < 2.6 && l.Y > wheelCell.Y - .3 && l.Y < wheelCell.Y + 3; }

        /// <summary>Every frame: the ship before my eyes, the other player on the deck, and how evenly the ship moves through the world. Thousandths of a block.</summary>
        sealed class Meter : IRenderer
        {
            public Hands H; public ISubGridBody B; public BlockPos Spot; public Vec3d Eye0, Other0, Ship0, Vel0, Me0;
            public readonly List<double> Eye = new(), Mate = new(), World = new(), Dt = new(); public double Speed, Turn, Drift, OtherDrift, Lean; public string Slid = ""; public Vec3d MeStart, OtherStart;
            public double RenderOrder => 0.46; public int RenderRange => 999; public void Dispose() { }
            public void Start(ISubGridBody b, BlockPos spot) { Eye.Clear(); Mate.Clear(); World.Clear(); Dt.Clear(); Eye0 = Other0 = Ship0 = MeStart = OtherStart = null; Speed = Turn = Drift = OtherDrift = Lean = 0; Slid = ""; Spot = spot; B = b; }
            public void OnRenderFrame(float dt, EnumRenderStage stage)
            {
                if (B == null) return; var b = H.mine.GetBody(B.Id); if (b == null) { B = null; return; }
                var c = H.capi.World.Player.Entity.CameraPos;
                var eye = b.WorldToLocal(c); var at = b.Position.Clone(); var v = b.LinearVelocity.Clone(); var me = b.WorldToLocal(H.Me.Pos.XYZ);
                if (Eye0 != null) { Eye.Add(1000 * eye.DistanceTo(Eye0)); World.Add(1000 * Math.Sqrt(Sq(at.X - Ship0.X - (v.X + Vel0.X) / 2 * dt) + Sq(at.Y - Ship0.Y - (v.Y + Vel0.Y) / 2 * dt) + Sq(at.Z - Ship0.Z - (v.Z + Vel0.Z) / 2 * dt))); Dt.Add(dt); }
                if (World.Count > 0 && World[^1] > 60) H.Log($"the ship jumps {World[^1] / 1000:0.00} blocks through the world: frame {dt * 1000:0} ms, before that {(Dt.Count > 1 ? Dt[^2] * 1000 : 0):0} ms, {Vel0.Length():0.0} then {v.Length():0.0} blocks/s");
                (Eye0, Ship0, Vel0) = (eye, at, v); MeStart ??= me; double was = Drift; Drift = Math.Max(Drift, me.DistanceTo(MeStart)); double lean = Math.Acos(GameMath.Clamp(b.DirectionToWorld(new Vec3d(0, 1, 0)).Y, -1, 1)) * GameMath.RAD2DEG; Lean = Math.Max(Lean, lean);
                if ((int)(Drift / .5) > (int)(was / .5) && Slid.Length < 400) Slid += $" {Drift:0.0} at {lean:0} degrees, {v.Length():0.0} blocks/s, on the ground {H.Me.OnGround}, at {me.X - Spot.X:0.0},{me.Y - Spot.Y:0.0},{me.Z - Spot.Z:0.0};";
                if (H.Other is { } o) { var l = b.WorldToLocal(o.Pos.XYZ); if (Other0 != null) Mate.Add(1000 * l.DistanceTo(Other0)); Other0 = l; OtherStart ??= l; OtherDrift = Math.Max(OtherDrift, l.DistanceTo(OtherStart)); }
                Speed = Math.Max(Speed, v.Length()); Turn = Math.Max(Turn, Math.Abs(b.AngularVelocity.Y) * GameMath.RAD2DEG);
            }
            static double Sq(double v) => v * v;
            public static double Most(List<double> l) => l.Count == 0 ? -1 : l.OrderBy(q => q).ElementAt((int)(l.Count * .98));
            public static double Mean(List<double> l) => l.Count == 0 ? -1 : l.Average();
        }
        Meter meter;
        void Measure(ISubGridBody b) { if (meter == null) { meter = new Meter { H = this }; capi.Event.RegisterRenderer(meter, EnumRenderStage.Opaque, "hullsrobot-meter"); } meter.Start(b, Part(b, "helm")); }
        void Read(string when, bool otherStands)
        {
            var m = meter; m.B = null; FormattableString about = $"{m.Eye.Count} frames at {1 / Math.Max(1e-3, Meter.Mean(m.Dt)):0} a second, longest {1000 * (m.Dt.Count == 0 ? 0 : m.Dt.Max()):0} ms, {m.Speed:0.0} blocks/s, turning {m.Turn:0} degrees/s"; var tail = FormattableString.Invariant(about);
            Check($"{when}: the ship stands still before my eyes", m.Eye.Count > 10 && Meter.Most(m.Eye) < 4, $"worst jump {Meter.Most(m.Eye):0.0}, typical {Meter.Mean(m.Eye):0.0}, single largest {(m.Eye.Count == 0 ? 0 : m.Eye.Max()):0.0}; {tail}");
            Check($"{when}: I do not slide", m.Drift < .15, $"{m.Drift:0.000} blocks, the deck leans {m.Lean:0} degrees at most;{m.Slid}");
            if (otherStands) Check($"{when}: the other player stands still on the deck", m.Mate.Count > 10 && Meter.Most(m.Mate) < 4 && m.OtherDrift < .15, $"worst jump {Meter.Most(m.Mate):0.0}, typical {Meter.Mean(m.Mate):0.0}, drifted {m.OtherDrift:0.000} blocks");
            Log($"{when}: the ship's way through the world is off by {Meter.Most(m.World):0.0} at worst, {Meter.Mean(m.World):0.0} typically, single largest {(m.World.Count == 0 ? 0 : m.World.Max()):0.0}");
        }
        IEnumerable<double> Until(Func<bool> what, double most, string name) { double t = 0; while (!what() && t < most) { yield return .1; t += .1; } if (!what()) { Check(name, false, $"not after {most:0} s"); } else Log($"{name}, after {t:0.0} s"); }
        readonly HashSet<string> heard = new(); bool listening;
        /// <summary>The two agree on what comes next by chat, as people would.</summary>
        void Say(string cue) => capi.SendChatMessage("cue " + cue);
        IEnumerable<double> Hear(string cue, double most = 90) => Until(() => heard.Contains(cue), most, "hears '" + cue + "'");
        IEnumerable<double> Ready()
        {
            if (!listening) { listening = true; capi.Event.ChatMessage += (_, m, _, _) => { int i = m.IndexOf("cue "); if (i >= 0) heard.Add(m[(i + 4)..].Trim()); }; }
            foreach (var w in Until(() => FindBlock("horizonshulls:capstan", 24) != null && Other != null, 60, "the ship and the other player are in sight")) yield return w;
            yield return 5; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var n && (n.Contains("Chat") || n.Contains("Map") || n.Contains("Tutorial") || n.Contains("Help") || n.Contains("Character"))) { Log($"closing {n}"); g.TryClose(); }
            Sea = Me.Pos.Y;
        }

        /// <summary>Where everybody is, in the places of the ship's plan: helm at 3, capstan at 6, port side negative.</summary>
        void Where(ISubGridBody body, BlockPos hp, string s)
        {
            var b = mine.GetBody(body.Id); string Of(Entity e) { if (e == null) return "nowhere"; var l = b.WorldToLocal(e.Pos.XYZ); return FormattableString.Invariant($"{l.X - hp.X + 2.5:0.0},{l.Z - hp.Z - .5:0.0}, {l.Y - hp.Y:0.00} above the deck"); }
            Log($"{s}: I am at {Of(Me)}, on ground {Me.OnGround}, wet {Me.FeetInLiquid}; the other at {Of(Other)}; looking at '{Hud()}'");
        }

        IEnumerable<double> Captain()
        {
            foreach (var w in Ready()) yield return w; var wheel = FindBlock("horizonshulls:engine", 24).AddCopy(6, 0, 0); var cap = wheel.AddCopy(3, 0, 0); Vec3d Rel(double x, double z) => wheel.ToVec3d().Add(x - 3 + .5, 0, z + .5);
            foreach (var w in Until(() => Other.Pos.DistanceTo(Rel(-1.4, -1)) < 1, 60, "the mate is aboard")) yield return w;
            foreach (var (x, z, j) in new[] { (-3.0, 4.9, false), (1.0, 4.9, false), (1.0, .8, true), (4.4, .6, false) }) foreach (var w in Walk(() => Rel(x, z), j)) yield return w;
            Look(cap.ToVec3d().Add(.5, .6, .5)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => Vessel != null, 5, "the ship is launched")) yield return w; var b = Vessel; if (b == null) yield break;
            Sea = b.Position.Y; var hp = Part(b, "helm"); var cp = Part(b, "capstan");
            var l0 = Aboard(b); yield return 4; Check("both are aboard after the launch", On(mine.GetBody(b.Id), Me) && On(mine.GetBody(b.Id), Other) && l0.DistanceTo(Aboard(b)) < .1, $"slid {l0.DistanceTo(Aboard(b)):0.00}: {Aboard(b).X - l0.X:0.00} along, {Aboard(b).Y - l0.Y:0.00} up, {Aboard(b).Z - l0.Z:0.00} across"); Where(b, hp, "launched");
            foreach (var w in Walk(() => World(b, hp, 1.4, 0, .6))) yield return w; Look(World(b, cp, 0, .6, 0)); yield return .3; Where(b, hp, "at the capstan"); foreach (var w in Click()) yield return w; yield return 1;
            foreach (var w in Walk(() => World(b, hp, 1.4, 0, 1.1))) yield return w; foreach (var w in Walk(() => World(b, hp, -.9, 0, 1.1))) yield return w; Where(b, hp, "beside the helm"); foreach (var w in Walk(() => World(b, hp, -1, 0, 0), false, .2)) yield return w; Where(b, hp, "behind the helm");
            Look(World(b, hp, 0, .8, 0)); yield return .4; foreach (var w in Click()) yield return w; yield return .8; Check("the captain takes the helm", helm.Status.Steering && !helm.Status.Anchored, $"'{Hud()}'");
            Look(World(b, hp, 8, 1, 0)); Measure(b); Key("jump", true); foreach (var w in Until(() => helm.Status.Height > 24, 170, "the ship is 24 blocks up, well above the hills")) yield return w; Key("jump", false); Read("lifting off", false);
            foreach (var w in Valve(1)) yield return w; yield return 2; Measure(b); yield return 5; Read("flying straight", true);
            Look(World(b, hp, -3, 1, -1)); foreach (var w in Shot("captain-sees-mate")) yield return w; Look(World(b, hp, 8, 1, 0));
            System.Threading.Thread.Sleep(2500); yield return 2; Check("the captain still has the helm after my game hung for 2.5 seconds", helm.Status.Steering, $"'{Hud()}'");
            Say("your turn"); foreach (var w in Hear("I walk")) yield return w; Measure(b); foreach (var w in Hear("walked")) yield return w; meter.B = null;
            Check("the captain sees the mate walk evenly", Meter.Most(meter.Mate) > 20 && Meter.Most(meter.Mate) < 400 && meter.OtherDrift > 2, $"worst {Meter.Most(meter.Mate):0} a frame, typically {Meter.Mean(meter.Mate):0}, single largest {meter.Mate.Max():0}, {meter.OtherDrift:0.0} blocks away from the start"); Measure(b); yield return .5; Say("freeze"); foreach (var w in Hear("thawed", 20)) yield return w; Read("while the mate's game hangs", true);
            double h0 = Heading(mine.GetBody(b.Id)); Key("walkleft", true); yield return .7; Measure(b); yield return 5; Read("turning", true); Key("walkleft", false); yield return 2; double turned = GameMath.Mod(Heading(mine.GetBody(b.Id)) - h0 + 540, 360) - 180; Check("the ship answers the helm", turned > 4, $"turned {turned:0} degrees");
            Key("walkleft", true); Say("cargo"); foreach (var w in Hear("lid up")) yield return w; var chest = Any(b, "game:chest"); yield return .5; Check("the captain sees the lid go up", Moving(Be(b, chest)).Contains("lidopen"), $"moving '{string.Join(",", Moving(Be(b, chest)))}'"); Look(World(b, chest, 0, .5, 0)); foreach (var w in Shot("captain-sees-chest-open")) yield return w; Look(World(b, hp, 8, 1, 0)); Say("seen");
            foreach (var w in Hear("stowed")) yield return w; yield return 1; Check("and down again", Moving(Be(b, chest)).Length == 0, $"moving '{string.Join(",", Moving(Be(b, chest)))}'");
            foreach (var w in Hear("built")) yield return w; yield return 1; Check("the captain sees the mate's block", At(b, hp.AddCopy(-4, 0, 1)) == "game:rock-granite", $"'{At(b, hp.AddCopy(-4, 0, 1))}'"); foreach (var w in Hear("broken")) yield return w; yield return 1; Check("and sees it go", At(b, hp.AddCopy(-4, 0, 1)) == "", $"'{At(b, hp.AddCopy(-4, 0, 1))}'"); foreach (var w in Middle()) yield return w; yield return 1;
            foreach (var w in Valve(0)) yield return w; yield return 1; foreach (var w in Click()) yield return w; yield return .5; Check("the captain lets go", !helm.Status.Steering, $"'{Hud()}'");
            foreach (var w in Walk(() => World(b, hp, -.9, 0, 1.1))) yield return w; foreach (var w in Walk(() => World(b, hp, -3.3, 0, 1), false, .2)) yield return w; Look(World(b, chest, 0, .5, 0)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => Windows() != "", 4, "the captain opens the chest too")) yield return w; yield return 1;
            Check("the captain finds the mate's ingots in it", In((Be(b, chest) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory, "ingot") == 3 && Windows() != "", $"windows '{Windows()}', {In((Be(b, chest) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory, "ingot")} ingots"); foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("BlockEntity")) g.TryClose(); yield return .5;
            foreach (var w in Walk(() => World(b, hp, 1.5, 0, 1.1))) yield return w; Look(World(b, hp, -1, 1, 0));
            // the mate goes over the side on a rope
            Say("ropes"); foreach (var w in Hear("rope out")) yield return w; yield return .5; var line = mine.Ropes.FirstOrDefault(q => !q.Spec.Straight && q.A.Tie == RopeTie.Body && q.B.Tie == RopeTie.Loose); Check("the captain sees the mate's rope hang from the rail", line?.A.Tie == RopeTie.Body && line.B.Tie == RopeTie.Loose && line.PointAt(line.Length).Y < World(b, hp, 0, 0, 0).Y - 5, $"{mine.Ropes.Count} ropes, ends {line?.A.Tie} and {line?.B.Tie}, it hangs {World(b, hp, 0, 0, 0).Y - line?.PointAt(line.Length).Y:0.0} below the deck");
            foreach (var w in Hear("I hang")) yield return w; yield return .6; double off = 0, low = 99, was = double.NaN, step = 0; long since = capi.ElapsedMilliseconds, looked = since; for (int i = 0; i < 160 && line != null && capi.ElapsedMilliseconds - since < 2500; i++) { yield return .02; if (mine.GetRope(line.Id) is not { } l) break; var o = Other.Pos.XYZ.Add(0, 1.1, 0); double near = 9; for (double s = 0; s <= l.Length; s += .1) near = Math.Min(near, l.PointAt(s).DistanceTo(o)); off = Math.Max(off, near); double y = World(b, hp, 0, 0, 0).Y - Other.Pos.Y; low = Math.Min(low, y); long tick = capi.ElapsedMilliseconds; if (!double.IsNaN(was)) step = Math.Max(step, Math.Abs(y - was) - 2.5 * (tick - looked) / 1000); (was, looked) = (y, tick); }
            Check("the captain sees the mate hang on it, still and in reach of it", off < 1 && low > 1 && step < .06, $"at most {off:0.00} from the rope, {low:0.0} below the deck, jumped {step:0.000} at most beyond what swinging does"); foreach (var w in Hear("aboard again")) yield return w; yield return .5; Check("and sees the mate back on deck", On(mine.GetBody(b.Id), Other), $"at {(mine.GetBody(b.Id) ?? b).WorldToLocal(Other.Pos.XYZ)}");
            // nobody else has the captain's helm until the captain opens the ship to them
            Over.Open(b.Id.ToString("N")); foreach (var w in Until(() => Over.Window?.IsOpened() == true, 5, "the captain looks the ship over")) yield return w; var seen = Over.Window; string me = capi.World.Player.PlayerName;
            Check("the overview says whose ship she is, and her owner has the switch", seen?.Report is { Switches: true, Everybody: false } r0 && r0.Owner == me, $"owner '{seen?.Report?.Owner}', I am '{me}', switch {seen?.Report?.Switches}, open {seen?.Report?.Everybody}");
            foreach (var w in Shot("captain-owns-her")) yield return w; seen?.Everybody(true); foreach (var w in Until(() => seen?.Report?.Everybody == true, 5, "the captain opens the ship to everybody")) yield return w; foreach (var w in Shot("captain-opened-her")) yield return w; seen?.TryClose(); yield return .5;
            Say("helm is free"); foreach (var w in Hear("I turn")) yield return w; Measure(b); yield return 4; Read("with the mate at the helm", true); foreach (var w in Shot("captain-sees-mate-at-the-helm")) yield return w;
            // the captain reads along at the instrument board
            var dials = Part(b, "instruments"); Look(World(b, dials, 0, .6, 0)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => helm.Status.Watching && helm.Board.IsOpened(), 4, "the captain reads the gauges")) yield return w;
            foreach (var w in Until(() => heard.Any(c => c.StartsWith("rudder ")), 30, "the mate says where the rudder is")) yield return w; string says = heard.FirstOrDefault(c => c.StartsWith("rudder ")) ?? "rudder ?"; Check("both see the same rudder", says == $"rudder {Math.Round(helm.Status.Rudder * 35)}", $"the mate says '{says}', I read {helm.Status.Rudder * 35:0}"); foreach (var w in Shot("captain-reads-the-gauges", true)) yield return w; Say("rudder read");
            foreach (var w in Until(() => heard.Any(c => c.StartsWith("held ")), 30, "the mate says what is held")) yield return w; says = heard.FirstOrDefault(c => c.StartsWith("held ")) ?? "held ?"; yield return .5; Check("both see the same hold", says == $"held {Math.Round(helm.Status.HeldHeading)}" && (helm.Status.On & Holds.Heading) != 0, $"the mate says '{says}', I read {helm.Status.HeldHeading:0}, on {helm.Status.On}"); Say("heading read");
            Look(World(b, dials, 0, .6, 0)); yield return .2; foreach (var w in Click()) yield return w; foreach (var w in Until(() => !helm.Status.Watching && !helm.Board.IsOpened(), 4, "the gauges are put away")) yield return w; Check("and puts them away again", !helm.Status.Watching && !helm.Board.IsOpened(), $"watching {helm.Status.Watching}"); Look(World(b, hp, -1, 1, 0));
            Measure(b); foreach (var w in Hear("down")) yield return w; Read("coming down", false); yield return 2; Check("the captain still stands on deck", On(mine.GetBody(b.Id), Me), $"at {Aboard(b)}"); Where(b, hp, "landed");
            foreach (var w in Walk(() => World(b, hp, 1.4, 0, .6))) yield return w; EmptyHand(); foreach (var w in Until(() => { var v = mine.GetBody(b.Id).LinearVelocity; return v.Length() < .1 && mine.GetBody(b.Id).AngularVelocity.Length() < .02; }, 40, "the ship lies still")) yield return w; for (int k = 0; k < 6; k++) { Look(World(b, cp, 0, .6, 0)); yield return .1; } Where(b, hp, "about to drop the anchor"); foreach (var w in Click()) yield return w; Check("the captain's click reached the capstan", Hud().Contains("anchor"), $"'{Hud()}'"); 
            foreach (var w in Hear("chest open", 60)) yield return w; Key("sneak", true); yield return .6; Say("back to blocks"); yield return .5; Look(World(b, cp, 0, .6, 0)); yield return .3; { var q = capi.World.Player.CurrentBlockSelection; var there = World(b, cp, 0, .5, 0).AsBlockPos; Log($"aiming at {(q == null ? "nothing" : capi.World.BlockAccessor.GetBlock(q.Position).Code.ToString())}, in the capstan's place on the ground stands {capi.World.BlockAccessor.GetBlock(there).Code}, under it {capi.World.BlockAccessor.GetBlock(there.DownCopy()).Code}, in my hand {Me.Player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible.Code}"); } Where(b, hp, $"laying up, anchored {mine.GetBody(b.Id)?.IsAnchored}, sneaking {Me.Controls.Sneak}, {mine.GetBody(b.Id)?.LinearVelocity.Length():0.00} blocks/s"); foreach (var w in Click()) yield return w;
            for (int again = 0; again < 3 && Vessel != null; again++) { for (int k = 0; k < 40 && Vessel != null; k++) yield return .05; if (Vessel == null) break; var eye = Me.Pos.XYZ.Add(0, Me.LocalEyePos.Y, 0); var hit = mine.RaycastSubGrids(eye, World(b, cp, 0, .6, 0).Sub(eye).Normalize(), 6); Log($"the capstan did not hear me: aimed at '{Hud()}', {eye.DistanceTo(World(b, cp, 0, .6, 0)):0.0} away, a line to it meets {(hit == null ? "nothing" : hit.ToString())}, windows {string.Join(",", capi.Gui.OpenedGuis.Select(g => g.GetType().Name))}"); Look(World(b, cp, 0, .6, 0)); yield return .4; Where(b, hp, "once more"); foreach (var w in Click()) yield return w; } foreach (var w in Until(() => Vessel == null, 5, "the ship is blocks again")) yield return w; Key("sneak", false); if (Vessel != null) Where(b, hp, $"not laid up, anchored {mine.GetBody(b.Id)?.IsAnchored}, {mine.GetBody(b.Id)?.LinearVelocity.Length():0.00} blocks/s"); yield return 3; Check("the captain stands on the planks", !Me.Swimming && capi.World.BlockAccessor.GetBlock(Me.Pos.AsBlockPos.DownCopy()).Code.Path is { } under && (under.StartsWith("planking") || under.StartsWith("plywood")), $"on {capi.World.BlockAccessor.GetBlock(Me.Pos.AsBlockPos.DownCopy()).Code}");
        }

        /// <summary>With a block in the hand, a click that misses sets the block. Nobody works a capstan that way.</summary>
        void EmptyHand() { var bar = capi.World.Player.InventoryManager.GetHotbarInventory(); for (int i = 0; i < 10; i++) if (bar[i].Empty) { Pick(i); return; } Log($"no empty slot"); }

        IEnumerable<double> Mate()
        {
            foreach (var w in Ready()) yield return w; var start = FindBlock("horizonshulls:engine", 24)?.AddCopy(6, 0, 0); if (start == null) { Log($"FAIL no ship"); yield break; } Vec3d Rel(double x, double z) => start.ToVec3d().Add(x - 3 + .5, 0, z + .5);
            foreach (var (x, z, j) in new[] { (-3.0, 4.9, false), (1.0, 4.9, false), (1.0, .8, true), (1.0, -1.0, false), (-1.4, -1.0, false) }) foreach (var w in Walk(() => Rel(x, z), j)) yield return w;
            var stood = Me.Pos.XYZ; var trail = new List<string>(); double tl = 0; while (Vessel == null && tl < 60) { yield return .01; tl += .01; if (Me.Pos.XYZ.DistanceTo(stood) > .004 && trail.Count < 12) { var q = Me.Pos.XYZ - stood; trail.Add(FormattableString.Invariant($"{q.X:0.00},{q.Y:0.00},{q.Z:0.00}")); } }
            Log($"before the ship appears I move by {string.Join(" ", trail)}"); var b = Vessel; if (b == null) yield break; var hp = Part(b, "helm"); var l0 = Aboard(b); yield return 3; Where(b, hp, "launched");
            Vec3d D(double x, double z) => World(b, hp, x - 3, 0, z);                                      // places on the moving deck
            Check("the mate stays aboard when the captain launches", On(mine.GetBody(b.Id), Me) && !Me.Swimming && !Me.FeetInLiquid && l0.DistanceTo(Aboard(b)) < .1, $"slid {l0.DistanceTo(Aboard(b)):0.00}: {Aboard(b).X - l0.X:0.00} along, {Aboard(b).Y - l0.Y:0.00} up, {Aboard(b).Z - l0.Z:0.00} across"); Sea = b.Position.Y; Look(D(8, 1));
            foreach (var w in Until(() => High(mine.GetBody(b.Id)) > .6, 150, "the ship lifts off")) yield return w; Measure(b); foreach (var w in Until(() => High(mine.GetBody(b.Id)) > 8, 100, "the ship is eight blocks up")) yield return w; Read("lifting off", false);
            foreach (var w in Until(() => mine.GetBody(b.Id).LinearVelocity.Length() > 3.5, 90, "the ship is under way")) yield return w; yield return 1; Measure(b); yield return 5; Read("flying straight", true);
            Look(D(2, 0).Add(0, 1.2, 0)); foreach (var w in Shot("mate-sees-captain")) yield return w; foreach (var w in Hear("your turn")) yield return w;
            l0 = Aboard(b); double top = 0, push = 0; Key("jump", true); for (int i = 0; i < 40; i++) { if (i == 8) Key("jump", false); yield return .04; top = Math.Max(top, Aboard(b).Y - l0.Y); push = Math.Max(push, Me.Pos.Motion.Y); if (i == 4) Log($"jump key held: jump control {Me.Controls.Jump}, may stand up {Me.PrevFrameCanStandUp}, on ground {Me.OnGround}, mouse taken {capi.Input.MouseGrabbed}, windows open {string.Join(",", capi.Gui.OpenedGuis.Select(g => g.GetType().Name + (g.PrefersUngrabbedMouse ? "!" : "")))}"); } var l1 = Aboard(b);
            Check("a jump in flight lands where it began", top > .5 && l0.DistanceTo(l1) < .2, $"{top:0.0} up, pushed off with {push:0.000}, {l0.DistanceTo(l1):0.00} away, at {mine.GetBody(b.Id).LinearVelocity.Length():0.0} blocks/s");
            Say("I walk"); Measure(b); foreach (var (x, z) in new[] { (1.0, -1.0), (1.0, 1.0), (-1.4, 1.0), (1.0, 1.0), (1.0, -1.0), (-1.4, -1.0) }) foreach (var w in Walk(() => D(x, z))) yield return w;
            meter.B = null; Check("the meter sees me walk", Meter.Most(meter.Eye) > 20 && meter.Drift > 2, $"worst {Meter.Most(meter.Eye):0} a frame, {meter.Drift:0.0} blocks away from the start"); Check("the mate walks round the deck in flight", D(-1.4, -1).DistanceTo(Me.Pos.XYZ) < .5, $"{D(-1.4, -1).DistanceTo(Me.Pos.XYZ):0.00} from the spot"); Look(D(8, 1)); yield return 1;
            Say("walked"); foreach (var w in Hear("freeze")) yield return w; Measure(b); yield return .3; System.Threading.Thread.Sleep(2500); yield return 3; Say("thawed"); Read("after my game hung for 2.5 seconds", true); Where(b, hp, "thawed");
            foreach (var w in Until(() => Math.Abs(mine.GetBody(b.Id).AngularVelocity.Y) > .05, 60, "the captain turns the ship")) yield return w; yield return .6; Measure(b); yield return 4; Read("turning", true);
            foreach (var w in Hear("cargo")) yield return w; foreach (var (x, z) in new[] { (-1.4, 1.0), (-3.3, 1.0) }) foreach (var w in Walk(() => D(x, z), false, .2)) yield return w; var chest = Any(b, "game:chest"); Hold("ingot"); Look(World(b, chest, 0, .5, 0)); yield return .3; var aim = Aim(); foreach (var w in Click()) yield return w; foreach (var w in Until(() => Windows() != "", 4, "the chest opens")) yield return w; yield return .6;
            Check("the mate opens the chest while the ship turns", Windows() != "" && Moving(Be(b, chest)).Contains("lidopen"), $"aimed at {aim}, windows '{Windows()}', moving '{string.Join(",", Moving(Be(b, chest)))}'"); Say("lid up"); foreach (var w in Hear("seen", 20)) yield return w; Check("and it stays open", Windows() != "", $"windows '{Windows()}'"); var hold = (Be(b, chest) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory; ShiftClick(capi.World.Player.InventoryManager.ActiveHotbarSlot); yield return 1.2;
            Check("a stack goes in", Has("ingot") == 0 && In(hold, "ingot") == 3 && In(hold, "rope") == 7, $"{Has("ingot")} in hand, {In(hold, "ingot")} ingots and {In(hold, "rope")} rope in the chest"); foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("BlockEntity")) g.TryClose(); yield return .8; Say("stowed");
            Hold("rock"); var spot = hp.AddCopy(-4, 0, 1); foreach (var w in Walk(() => D(.9, 1), false, .2)) yield return w; Look(World(b, spot, 0, 0, 0)); yield return .3; aim = Aim(); foreach (var w in Click()) yield return w; foreach (var w in Until(() => At(b, spot) != "", 4, "the block is there")) yield return w; Check("the mate sets a block in flight", At(b, spot) == "game:rock-granite", $"aimed at {aim}, '{At(b, spot)}'"); Say("built"); yield return 2.5;
            Look(World(b, spot, 0, .5, 0)); yield return .3; LeftMouse(true); foreach (var w in Until(() => At(b, spot) == "", 6, "the block is gone")) { yield return w; Look(World(b, spot, 0, .5, 0)); } LeftMouse(false); yield return 1; Check("and breaks it off", At(b, spot) == "", $"'{At(b, spot)}'"); Say("broken"); foreach (var w in Walk(() => D(1, -1))) yield return w; Look(D(9, -1));
            foreach (var w in Hear("ropes")) yield return w; touch.Forced = true; int stays = mine.Ropes.Count;
            foreach (var w in Walk(() => D(-.9, -.3), false, .2)) yield return w; foreach (var w in Walk(() => D(-2, -.9), false, .2)) yield return w; Pick(2); yield return .4; Look(World(b, hp, -2, 1, -2.1)); yield return .4; foreach (var w in Click()) yield return w; yield return .6; var rope = mine.Ropes.FirstOrDefault(q => q.B.Tie == RopeTie.Hand); Check("the mate ties a rope to the rail", rope?.A.Tie == RopeTie.Body, $"{stays} ropes before, {mine.Ropes.Count} now, holding {InHand?.Collectible.Code}");
            if (rope != null)
            {
                var id = rope.Id; Look(World(b, hp, -2, 0, -9)); yield return .3; foreach (var w in Press(.8)) yield return w; yield return 3; Say("rope out"); Pick(8); yield return 1; foreach (var w in PressOn(() => mine.GetRope(id).PointAt(.03), .1)) yield return w; bool on = mine.Climbing != null; Look(D(-2, 0).Add(0, -3, 0)); foreach (var w in Hold("walkbackward", 1.6)) yield return w; Say("I hang"); foreach (var w in Shot("mate-on-the-rope")) yield return w; yield return 4;
                Check("the mate goes over the side on it", on && mine.Climbing?.Id == id && Me.Pos.Y < World(b, hp, 0, 0, 0).Y - 1, $"took hold {on}, still on it {mine.Climbing != null}, {World(b, hp, 0, 0, 0).Y - Me.Pos.Y:0.0} below the deck"); foreach (var w in Hold("walkforward", 9, () => { Look(D(-2, 0).Add(0, 1, 0)); return mine.Climbing == null; })) yield return w; yield return .6;
                Check("and climbs back onto the deck", mine.Climbing == null && On(mine.GetBody(b.Id), Me), $"at {Aboard(b)}"); Say("aboard again"); foreach (var w in Walk(() => D(-2, -.9), false, .2)) yield return w; Ctrl(true); foreach (var w in PressOn(() => mine.GetRope(id)?.PointAt(0) ?? World(b, hp, -2, 1, -2), .12)) yield return w; Ctrl(false); yield return .5; Check("and coils it up", mine.Ropes.Count == stays && Has("coil") == 1, $"{mine.Ropes.Count} ropes, {Has("coil")} coil in the bags"); foreach (var w in Walk(() => D(-.9, -.3), false, .2)) yield return w;
            }
            else foreach (var c in new[] { "rope out", "I hang", "aboard again" }) Say(c);
            foreach (var w in Hear("helm is free")) yield return w;
            foreach (var w in Walk(() => D(1, -1))) yield return w; foreach (var w in Walk(() => D(2, -.2), false, .25)) yield return w; Look(World(b, hp, 0, .8, 0)); yield return .4; foreach (var w in Click()) yield return w; yield return .8;
            Check("the mate takes the helm", helm.Status.Steering, $"'{Hud()}'"); Look(D(9, 0)); foreach (var w in Valve(1)) yield return w; yield return 5; Key("walkright", true); yield return .5; Say("I turn"); Measure(b); yield return 5; Read("steering", true); Key("walkright", false); yield return 1;
            Say($"rudder {Math.Round(helm.Status.Rudder * 35)}"); foreach (var w in Hear("rudder read")) yield return w; foreach (var w in Middle()) yield return w; helm.Window.Click("heading"); yield return 1; Check("the mate has the clockwork hold the heading", (helm.Status.On & Holds.Heading) != 0, $"on {helm.Status.On}"); Say($"held {Math.Round(helm.Status.HeldHeading)}"); foreach (var w in Hear("heading read")) yield return w;
            foreach (var w in Valve(0)) yield return w; Key("sneak", true); foreach (var w in Until(() => !helm.Status.Flying, 60, "the mate brings it down")) yield return w; Key("sneak", false); yield return 5; Say("down");
            Check("the mate still stands on deck", On(mine.GetBody(b.Id), Me), $"at {Aboard(b)}"); foreach (var w in Click()) yield return w; foreach (var (x, z) in new[] { (1.0, -1.0), (1.0, 1.0), (-1.4, 1.0), (-3.3, 1.0) }) foreach (var w in Walk(() => D(x, z), false, .2)) yield return w; Look(World(b, chest, 0, .5, 0)); yield return .3; foreach (var w in Click()) yield return w; foreach (var w in Until(() => Windows() != "", 4, "the chest opens again")) yield return w; hold = (Be(b, chest) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory; Say("chest open");
            foreach (var w in Hear("back to blocks", 70)) yield return w;
            double y0 = Me.Pos.Y, low = y0; for (double t = 0; t < 6; t += .01) { yield return .01; low = Math.Min(low, Me.Pos.Y); }
            Check("the mate stays on the planks while the ship turns into blocks", Vessel == null && y0 - low < .1 && !Me.Swimming && capi.World.BlockAccessor.GetBlock(Me.Pos.AsBlockPos.DownCopy()).Code.Path is { } under && (under.StartsWith("planking") || under.StartsWith("plywood")), $"sank {y0 - low:0.00}, on {capi.World.BlockAccessor.GetBlock(Me.Pos.AsBlockPos.DownCopy()).Code}");
            string still = Windows(); if (hold?.FirstOrDefault(q => q.Itemstack?.Collectible.Code.Path.StartsWith("ingot") == true) is { } old) ShiftClick(old); yield return 1.5; var ashore = FindBlock("game:chest", 12); var there = ashore == null ? null : (capi.World.BlockAccessor.GetBlockEntity(ashore) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory;
            Check("the open chest closes by itself and nothing is doubled", still == "" && ashore != null && In(there, "ingot") == 3 && In(there, "rope") == 7, $"windows '{still}', in the chest ashore {In(there, "ingot")} ingots and {In(there, "rope")} rope, in my hands {Has("ingot")}"); if (ashore == null) yield break;
            Look(ashore.ToVec3d().Add(.5, .5, .5)); yield return .3; foreach (var w in Click()) yield return w; yield return 1.5; there = (capi.World.BlockAccessor.GetBlockEntity(ashore) as Vintagestory.GameContent.BlockEntityContainer)?.Inventory; if (there?.FirstOrDefault(q => q.Itemstack?.Collectible.Code.Path.StartsWith("ingot") == true) is { } mineAgain) ShiftClick(mineAgain); yield return 1.5; int bag = Has("ingot");
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name.Contains("BlockEntity")) g.TryClose(); yield return .5; Check("and ashore the same three come out", bag == 3 && In(there, "ingot") == 0, $"{bag} in hand, {In(there, "ingot")} in the chest");
        }
    }
}
