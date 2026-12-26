using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HullsRobot
{
    /// <summary>In the real game: a villager on their round and a wolf about a flying airship, seen by somebody aboard. And the player takes a stair without jumping.</summary>
    public sealed partial class Hands
    {
        /// <summary>Looks when everything is where it is going to be drawn. Between two ticks people and ship are moved one after the other.</summary>
        sealed class Frame : IRenderer { public Action<float> Each; public double RenderOrder => .5; public int RenderRange => 999; public void OnRenderFrame(float dt, EnumRenderStage stage) => Each(dt); public void Dispose() { } }

        IEnumerable<double> Crew()
        {
            foreach (var w in Until(() => Robot.crewed != null && mine.GetBody(Robot.crewed.Body.Id) is { } v && On(v, Me), 80, "I stand on the ship")) yield return w; if (Robot.crewed == null) yield break; var b = mine.GetBody(Robot.crewed.Body.Id); var hp = Robot.helm;
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var n && (n.Contains("Chat") || n.Contains("Map") || n.Contains("Tutorial") || n.Contains("Help") || n.Contains("Character"))) g.TryClose();
            Me.Controls.IsFlying = capi.World.Player.WorldData.FreeMove = false; yield return 1;
            foreach (var w in Walk(() => World(b, hp, -.9, 0, -1), false, .2)) yield return w; double y0 = Aboard(b).Y, high = 0, jump = 0, last = y0; long ear = capi.Event.RegisterGameTickListener(_ => { double y = Aboard(b).Y; high = Math.Max(high, y); jump = Math.Max(jump, y - last); last = y; }, 0);
            foreach (var w in Walk(() => World(b, hp, -3, 1, -1), false, .2)) yield return w; yield return .3; double up = Aboard(b).Y - y0; capi.Event.UnregisterGameTickListener(ear);
            Check("I walk up a stair aboard without jumping, and smoothly", Math.Abs(up - 1) < .1 && jump < .3 && high - y0 < 1.15, $"{up:0.00} up, never more than {jump:0.00} in one frame");

            Entity Find(string code) => capi.World.LoadedEntities.Values.Where(e => e.Code.Path.StartsWith(code) && e.Alive).OrderBy(e => e.Pos.DistanceTo(Me.Pos)).FirstOrDefault();
            var man = Find("villager"); var wolf = Find("wolf"); Check("the crew is there", man != null && wolf != null, $"{man?.Code} {wolf?.Code}"); if (man == null || wolf == null) yield break;
            Vec3d At(Entity e) { var q = mine.GetBody(b.Id).WorldToLocal(e.Pos.XYZ); return new Vec3d(q.X - hp.X - .5, q.Y - hp.Y, q.Z - hp.Z - .5); }
            var was = new Dictionary<Entity, Vec3d>(); var worst = new Dictionary<Entity, double> { [man] = 0, [wolf] = 0 }; var walked = new Dictionary<Entity, double> { [man] = 0, [wolf] = 0 }; double low = 9, top = -9; int frames = 0, big = 0; double slow = 0; var away = new Dictionary<Entity, double>(); Entity Real(Entity e) => capi.World.GetEntityById(e.EntityId) ?? e; var sudden = new List<string>(); long t0 = Now;
            var frame = new Frame { Each = dt => { if (mine.GetBody(b.Id) == null) return; frames++; slow = Math.Max(slow, dt); double may = .05 + Math.Max(dt, .016) * 7; foreach (var known in new[] { man, wolf }) { var e = capi.World.GetEntityById(known.EntityId); if (e == null) { away[known] = away.GetValueOrDefault(known) + dt; was.Remove(known); continue; } var q = At(e); e = known; if (was.TryGetValue(e, out var o)) { double d = q.DistanceTo(o); worst[e] = Math.Max(worst[e], d - may); walked[e] += d; if (d > may) { big++; if (sudden.Count < 60) sudden.Add(FormattableString.Invariant($"{(e == man ? "man" : "wolf")} {(Now - t0) / 1000.0:0.00}s in {dt * 1000:0} ms {o.X:0.0},{o.Y:0.0},{o.Z:0.0} by {q.X - o.X:0.00},{q.Y - o.Y:0.00},{q.Z - o.Z:0.00}")); } } was[e] = q; low = Math.Min(low, q.Y); if (e == man) top = Math.Max(top, q.Y); } } }; capi.Event.RegisterRenderer(frame, EnumRenderStage.Opaque, "hullsrobot-crew");
            bool open = false, door = false, ladder = false, nest = false; int rounds = 0; bool aft = false; string trail = ""; long told = 0;
            while (Now - t0 < 75000)
            {
                var q = At(Real(man)); Look(Real(man).Pos.XYZ.Add(0, 1, 0)); if (Now - told > 1500) { told = Now; trail += FormattableString.Invariant($" {q.X:0.0},{q.Y:0.0},{q.Z:0.0}"); }
                bool now = Be(b, hp.AddCopy(-4, 0, 1))?.GetBehavior<BEBehaviorDoor>()?.Opened == true; open |= now; if (q.X < -4 && !aft) { aft = true; rounds++; } if (q.X > -2) aft = false;
                if (now && !door) { door = true; foreach (var w in Shot("w1-door")) yield return w; }
                if (q.Y > 1.5 && q.Y < 3 && !ladder) { ladder = true; foreach (var w in Shot("w2-ladder")) yield return w; }
                if (q.Y > 3.8 && !nest) { nest = true; foreach (var w in Shot("w3-nest")) yield return w; }
                yield return .03;
            }
            capi.Event.UnregisterRenderer(frame, EnumRenderStage.Opaque); Look(Real(wolf).Pos.XYZ.Add(0, .5, 0)); yield return .3; foreach (var w in Shot("w4-wolf")) yield return w; Log($"the villager's round:{trail}"); if (sudden.Count > 0) Log($"sudden: {string.Join(" | ", sudden)}");
            Check("a villager goes their round: door, ladder, crow's nest and back", open && top > 3.8 && rounds >= 2, $"{rounds} rounds, up to {top:0.0}, door used {open}, walked {walked[man]:0} blocks");
            Check("the wolf walks about too", walked[wolf] > 3, $"{walked[wolf]:0.0} blocks in 75 s");
            Check("nobody falls through or off", low > -.2 && Math.Abs(At(Real(wolf)).Z) < 3 && Math.Abs(At(Real(man)).Z) < 3, $"never lower than {low:0.00} from the deck, at the end {At(Real(man)).Z:0.0} and {At(Real(wolf)).Z:0.0} aside");
            Check("nor vanishes from sight", away.Values.Sum() < .1, $"the villager was gone for {away.GetValueOrDefault(man):0.00} s, the wolf for {away.GetValueOrDefault(wolf):0.00} s");
            Check("and they move smoothly on the turning ship", worst[man] < .2 && worst[wolf] < .2 && big < frames / 100, $"{big} of {frames} frames with more than seven blocks a second, the worst by {Math.Max(worst[man], worst[wolf]):0.00} too far, longest frame {slow * 1000:0} ms, ship at {mine.GetBody(b.Id).LinearVelocity.Length():0.0} blocks/s");
        }
    }
}
