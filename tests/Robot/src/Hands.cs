using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HarmonyLib;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Plays like a person: only looks around and presses the same keys and mouse buttons, through the game's own input handlers.</summary>
    public sealed partial class Hands : ModSystem
    {
        ICoreClientAPI capi; IAtlasPhysicsApi mine; IAtlasPhysicsApi atlas => Robot.Atlas ?? mine;     // what this player sees, and what the server knows (on a server elsewhere, only the first)
        HelmClient helm; object game; MethodInfo down, up, mouse;
        IEnumerator<double> run; double wait; readonly HashSet<string> held = new();
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
        public override double ExecuteOrder() => 1;
        void Log(FormattableString s) => capi.Logger.Notification("[hands] " + FormattableString.Invariant(s));
        void Check(string name, bool ok, FormattableString what) => capi.Logger.Notification($"[hands] {(ok ? "PASS" : "FAIL")} {name}: " + FormattableString.Invariant(what));

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api; mine = api.ObjectCache["atlasphysics.api"] as IAtlasPhysicsApi; helm = api.ModLoader.GetModSystem<HelmClient>();
            game = api.World; var t = game.GetType(); down = t.GetMethod("OnKeyDown", new[] { typeof(KeyEvent) }); up = t.GetMethod("OnKeyUp", new[] { typeof(KeyEvent) });
            mouse = t.GetMethod("UpdateMouseButtonState", new[] { typeof(EnumMouseButton), typeof(bool) });
            api.Event.RegisterGameTickListener(dt =>
            {
                if (run != null) Centre();
                if (run == null || (wait -= dt) > 0) return;
                try { if (run.MoveNext()) wait = run.Current; else { run = null; Log($"DONE"); } }
                catch (Exception e) { capi.Logger.Notification("[hands] FAIL exception " + e); run = null; Log($"DONE"); }
            }, 10);
            // The dev editor without a window switches clicks into the world off. The normal game leaves them on, so switch them back on here.
            api.Event.InGameError += (_, code, text) => { if (run != null) Log($"the game says: {code} {text}"); };
            eye.Capi = api; api.Event.RegisterRenderer(eye, EnumRenderStage.Opaque, "hullsrobot-eye");
            me = this; var clicks = AccessTools.TypeByName("Vintagestory.Client.NoObf.SystemMouseInWorldInteractions"); harmony = new Harmony("hullsrobot");
            foreach (var name in new[] { "OnFinalizeFrame", "OnGameTick" }) harmony.Patch(AccessTools.Method(clicks, name), prefix: new HarmonyMethod(typeof(Hands), nameof(ClicksReachTheWorld)));
            harmony.Patch(AccessTools.Method("Vintagestory.Client.NoObf.SystemPlayerControl:OnGameTick"), postfix: new HarmonyMethod(typeof(Hands), nameof(KeysReachThePlayer)));
            api.ChatCommands.Create("hands").WithArgs(api.ChatCommands.Parsers.Word("part")).HandleWith(a =>
            {
                capi.Settings.Bool["immersiveMouseMode"] = true; capi.Input.MouseWorldInteractAnyway = true;
                run = ((string)a[0] == "craft" ? Crafts() : (string)a[0] == "keeps" ? Keeps() : (string)a[0] == "crew" ? Crew() : (string)a[0] == "ropes" ? Ropes() : (string)a[0] == "cloth" ? Clothed() : (string)a[0] == "fill" ? Fills() : (string)a[0] == "sewer" ? Duo(true) : (string)a[0] == "onlooker" ? Duo(false) : (string)a[0] == "hang" ? Hangs() : (string)a[0] == "rappel" ? Rappel() : (string)a[0] == "build" ? Build() : (string)a[0] == "show" ? Show() : (string)a[0] == "tour" ? Tour() : (string)a[0] == "film" ? Film() : (string)a[0] == "course" ? Course() : (string)a[0] == "owner" ? Between(true) : (string)a[0] == "stranger" ? Between(false) : (string)a[0] == "captain" ? Captain() : (string)a[0] == "mate" ? Mate() : (string)a[0] == "work" ? Work() : (string)a[0] == "door" ? Door() : (string)a[0] == "look" ? LookOver() : (string)a[0] == "wood" ? Lot() : (string)a[0] == "gate" ? Gate() : (string)a[0] == "guide" ? Guide() : (string)a[0] == "smooth" ? Smooth() : (string)a[0] == "gauges" ? Gauges() : (string)a[0] == "dest" ? Dest() : (string)a[0] == "sizes" ? Sizes() : (string)a[0] == "zoo" ? Zoo() : (string)a[0] == "whirl" ? Whirled() : Sail()).GetEnumerator(); wait = 0;
                return TextCommandResult.Success("ok");
            });
        }

        /// <summary>What the eye sees: where a spot on the ship is drawn, measured from the camera, every frame. Standing still on a moving ship it should not move at all.</summary>
        sealed class Eye : IRenderer
        {
            public Func<Vec3d> Spot; public Func<double> Turn; public readonly List<(double X, double Y, double Z, double Dt)> Seen = new(); public ICoreClientAPI Capi;
            public double RenderOrder => 0.46; public int RenderRange => 999; public void Dispose() { }
            public void OnRenderFrame(float dt, EnumRenderStage stage)
            {
                if (Spot == null) return; var p = Spot(); var c = Capi.World.Player.Entity.CameraPos; double x = p.X - c.X, z = p.Z - c.Z, t = Turn();
                Seen.Add((x * Math.Cos(t) - z * Math.Sin(t), p.Y - c.Y, x * Math.Sin(t) + z * Math.Cos(t), dt));      // in the ship's own directions, so turning does not count as jitter
            }
        }
        readonly Eye eye = new();
        void Watch(ISubGridBody b, BlockPos p) { eye.Seen.Clear(); eye.Turn = () => Heading(mine.GetBody(b.Id) ?? b) * GameMath.DEG2RAD; eye.Spot = () => World(mine.GetBody(b.Id) ?? b, p, 0, 0, 0); }
        /// <summary>Largest jump from one frame to the next, and the typical one, in thousandths of a block.</summary>
        (double Worst, double Typical, int Frames, double Fps) Jitter()
        {
            eye.Spot = null; var s = eye.Seen; var d = new List<double>();
            for (int i = 1; i < s.Count; i++) d.Add(1000 * Math.Sqrt(Math.Pow(s[i].X - s[i - 1].X, 2) + Math.Pow(s[i].Y - s[i - 1].Y, 2) + Math.Pow(s[i].Z - s[i - 1].Z, 2)));
            if (d.Count == 0) return (-1, -1, 0, 0); d.Sort(); var k = Enumerable.Range(1, s.Count - 1); Log($"by direction: along {k.Average(i => Math.Abs(s[i].X - s[i - 1].X)) * 1000:0.0}, up {k.Average(i => Math.Abs(s[i].Y - s[i - 1].Y)) * 1000:0.0}, across {k.Average(i => Math.Abs(s[i].Z - s[i - 1].Z)) * 1000:0.0}"); return (d[(int)(d.Count * 0.98)], d.Average(), d.Count, s.Count / s.Sum(q => q.Dt));
        }

        static Hands me; Harmony harmony;
        /// <summary>The game ignores the keys for jumping, sneaking and sprinting unless it holds the mouse, which the headless window never does.</summary>
        static void KeysReachThePlayer()
        {
            if (me?.run == null || me.Me.MountedOn != null) return; var c = me.Me.Controls;
            c.Jump = me.held.Contains("jump") && me.Me.PrevFrameCanStandUp; c.Sneak = me.held.Contains("sneak"); c.Sprint = me.held.Contains("sprint");
        }
        static void ClicksReachTheWorld() { if (me?.run == null) return; me.Centre(); me.capi.Input.MouseWorldInteractAnyway = true; }
        public override void Dispose() { harmony?.UnpatchAll("hullsrobot"); me = null; }

        /// <summary>The headless window never grabs the mouse, so the pointer has to rest on the crosshair for clicks to go where the player looks.</summary>
        bool aside;          // out of the way of dials that explain themselves when they are pointed at
        void Centre()
        {
            foreach (var (name, v) in new[] { ("MouseCurrentX", aside ? 3 : capi.Render.FrameWidth / 2), ("MouseCurrentY", aside ? 3 : capi.Render.FrameHeight / 2) })
            {
                var t = game.GetType(); var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                if (t.GetField(name, flags) is { } f) f.SetValue(game, v); else t.GetProperty(name, flags)?.SetValue(game, v);
            }
        }

        EntityPlayer Me => capi.World.Player.Entity;
        void Key(string hotkey, bool press)
        {
            if (press == held.Contains(hotkey)) return;
            if (press) held.Add(hotkey); else held.Remove(hotkey);
            (press ? down : up).Invoke(game, new object[] { new KeyEvent { KeyCode = capi.Input.GetHotKeyByCode(hotkey).CurrentMapping.KeyCode } });
        }
        void Mouse(bool press) => mouse.Invoke(game, new object[] { EnumMouseButton.Right, press });
        void Look(Vec3d at)
        {
            var eye = Me.Pos.XYZ.Add(0, Me.LocalEyePos.Y, 0); double dx = at.X - eye.X, dy = at.Y - eye.Y, dz = at.Z - eye.Z;
            float yaw = (float)Math.Atan2(dx, dz), pitch = (float)(Math.PI - Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)));
            Me.Pos.Yaw = yaw; Me.Pos.Pitch = pitch; capi.Input.MouseYaw = yaw; capi.Input.MousePitch = pitch;
        }
        IEnumerable<double> Walk(Func<Vec3d> to, bool jump = false, double near = 0.3)
        {
            for (int i = 0; i < 250; i++)
            {
                var t = to(); double dx = t.X - Me.Pos.X, dz = t.Z - Me.Pos.Z;
                if (Math.Sqrt(dx * dx + dz * dz) < near) break;
                Look(new Vec3d(t.X, Me.Pos.Y + Me.LocalEyePos.Y - 0.3, t.Z)); Key("walkforward", true); Key("sprint", jump); Key("jump", jump);
                yield return 0.02;
            }
            Key("walkforward", false); Key("jump", false); Key("sprint", false); yield return 0.4;
        }
        IEnumerable<double> Click(double hold = 0.12) { Mouse(true); yield return hold; Mouse(false); yield return 0.6; }
        /// <summary>Holds the key until the steam valve stands where it should, as a hand on a lever does.</summary>
        IEnumerable<double> Valve(double to)
        {
            string key = helm.Status.Throttle < to ? "walkforward" : "walkbackward"; bool more = helm.Status.Throttle < to; double t = 0;
            Key(key, true); while ((more ? helm.Status.Throttle < to - .03 : helm.Status.Throttle > to + .03) && t < 9) { yield return .02; t += .02; }
            Key(key, false); yield return .5;
            if (to == 0 && Math.Abs(helm.Status.Throttle) > .001) for (int i = 0; i < 4 && Math.Abs(helm.Status.Throttle) > .001; i++) foreach (var w in Tap(helm.Status.Throttle > 0 ? "walkbackward" : "walkforward")) yield return w;
        }
        IEnumerable<double> Middle() { Key("walkleft", true); Key("walkright", true); yield return .2; Key("walkleft", false); Key("walkright", false); yield return .5; }
        IEnumerable<double> Tap(string key) { Key(key, true); yield return 0.12; Key(key, false); yield return 0.4; }
        /// <summary>A picture of the world alone, as after pressing F4; the ones that are about the text on screen keep it.</summary>
        IEnumerable<double> Shot(string n, bool text = false) { var f = game.GetType().GetField("ShouldRender2DOverlays"); f.SetValue(game, text); yield return .3; Log($"SHOT {n}"); yield return 1.6; f.SetValue(game, true); }

        ISubGridBody Body() => atlas.GetAllBodies().Where(b => !b.Tags.ContainsKey(Ship.BalloonTag)).OrderBy(b => b.Position.SquareDistanceTo(Me.Pos.XYZ)).FirstOrDefault();      // the ship, not a balloon above it
        BlockPos Part(ISubGridBody b, string name) => b.GetBlockPositions().First(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:" + name));
        Vec3d World(ISubGridBody b, BlockPos p, double x, double y, double z) => (mine.GetBody(b.Id) ?? b).LocalToWorld(new Vec3d(p.X + 0.5 + x, p.Y + y, p.Z + 0.5 + z));
        Vec3d Aboard(ISubGridBody b) => (mine.GetBody(b.Id) ?? b).WorldToLocal(Me.Pos.XYZ);
        BlockPos FindBlock(string start, int r = 20) { BlockPos f = null; var c = Me.Pos.AsBlockPos; capi.World.BlockAccessor.WalkBlocks(c.AddCopy(-r, -4, -r), c.AddCopy(r, 9, r), (b, x, y, z) => { if (b.Code != null && b.Code.ToString().StartsWith(start)) f = new BlockPos(x, y, z, 0); }); return f; }
        static double Heading(ISubGridBody b) { var a = b.LocalToWorld(new Vec3d(0, 0, 0)); var e = b.LocalToWorld(new Vec3d(1, 0, 0)); return Math.Atan2(a.Z - e.Z, e.X - a.X) * GameMath.RAD2DEG; }

        string Hud() => helm.HudText.Replace("\n", " | ");
        IEnumerable<double> Sail()
        {
            double w0 = 0; while ((FindBlock("horizonshulls:capstan", 24) == null || FindBlock("horizonshulls:engine", 24) == null) && w0 < 40) { yield return 0.5; w0 += 0.5; }
            yield return 4; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) { Log($"closing {gn}"); g.TryClose(); }
            var engine = FindBlock("horizonshulls:engine", 24); var cap = engine.AddCopy(9, 0, 0); var wheel = engine.AddCopy(6, 0, 0); if (capi.World.BlockAccessor.GetBlock(cap).Code.Path != "capstan" || !capi.World.BlockAccessor.GetBlock(wheel).Code.Path.StartsWith("helm")) { Log($"FAIL the ship is not laid out as planned"); yield break; }
            Check("an airship lies at the jetty", cap != null && wheel != null, $"waited {w0:0.0}s, standing at {Me.Pos.X:0.0},{Me.Pos.Y:0.0},{Me.Pos.Z:0.0}, capstan {cap}, helm {wheel}");
            Vec3d Rel(double x, double z) => wheel.ToVec3d().Add(x - 3 + .5, 0, z + .5);         // places as in the plan of the ship: helm at 3, capstan at 6
            Look(Rel(0, 0).Add(0, 5, 0)); foreach (var w in Shot("1-airship-at-the-jetty")) yield return w;
            foreach (var w in Walk(() => Rel(-6, 4.6))) yield return w; Look(Rel(-6, 0).Add(0, 3, 0)); foreach (var w in Shot("2-stern-in-blocks")) yield return w;
            foreach (var w in Walk(() => Rel(-3, 4.9))) yield return w; foreach (var w in Walk(() => Rel(1, 4.9))) yield return w; foreach (var w in Walk(() => Rel(1, 0.8), true)) yield return w; foreach (var w in Walk(() => Rel(4.4, 0.6))) yield return w;
            Check("jumps aboard and walks to the capstan", Math.Abs(Me.Pos.Y - cap.Y) < 0.1 && Rel(4.4, .6).DistanceTo(Me.Pos.XYZ) < .8, $"feet {Me.Pos.Y - cap.Y:0.00} from deck level, {Rel(4.4, .6).DistanceTo(Me.Pos.XYZ):0.0} from the spot");
            Look(cap.ToVec3d().Add(0.5, 0.6, 0.5)); yield return 0.3; Log($"aiming at {capi.World.Player.CurrentBlockSelection?.Block?.Code}, hint '{Hud()}'"); foreach (var w in Click(0.5)) yield return w;           // a slow press must not also raise the anchor
            yield return 1.5; var b = Body();
            Check("right-clicking the capstan launches the ship, at anchor", b != null && atlas.GetAllBodies().Sum(q => q.BlockCount) > 300 && !capi.World.BlockAccessor.GetBlock(wheel).Code.Path.StartsWith("helm") && b.Tags.ContainsKey(Ship.AnchorTag), $"{b?.BlockCount} blocks afloat, anchor {b?.Tags.ContainsKey(Ship.AnchorTag)}"); if (b == null) yield break;
            var l0 = Aboard(b); yield return 4; var l1 = Aboard(b);
            Check("the player stays on deck and dry", l0.DistanceTo(l1) < 0.1 && !Me.Swimming && !Me.FeetInLiquid, $"slid {l0.DistanceTo(l1):0.00}, swimming {Me.Swimming}, feet wet {Me.FeetInLiquid}");
            var hp = Part(b, "helm"); var cp = Part(b, "capstan"); Look(World(b, hp, -9, -.6, .5)); foreach (var w in Shot("3-deck-afloat")) yield return w;
            Look(World(b, cp, 0, 0.6, 0)); yield return .3; foreach (var w in Click()) yield return w; yield return 1; Check("and again raises the anchor", !b.Tags.ContainsKey(Ship.AnchorTag), $"anchor {b.Tags.ContainsKey(Ship.AnchorTag)}");
            foreach (var w in Walk(() => World(b, hp, -.9, 0, 0.9))) yield return w; foreach (var w in Walk(() => World(b, hp, -1, 0, 0), false, 0.2)) yield return w;
            Look(World(b, hp, 0, 0.8, 0)); yield return 0.4; Check("the helm says what it does", helm.HudText.Contains("take the helm"), $"'{helm.HudText}'");
            foreach (var w in Click()) yield return w; yield return 0.4; Check("right-clicking takes the helm", helm.Status.Steering, $"'{Hud()}'");
            Look(World(b, hp, 3, 0.2, 0)); foreach (var w in Shot("4-at-the-helm", true)) yield return w;

            var rest = Aboard(b); double t = 0; Key("jump", true); yield return 2; Look(World(b, hp, -3, 3, .6)); foreach (var w in Shot("5-burner")) yield return w; Look(World(b, hp, 8, 1, 0));
            while (helm.Status.Height < 9 && t < 30) { yield return .1; t += .1; } Key("jump", false); yield return 4; l1 = Aboard(b);
            Check("holding Space heats the balloon and it lifts off with the helmsman aboard", helm.Status.Flying && helm.Status.Height > 7 && rest.DistanceTo(l1) < 0.2 && helm.Status.Steering, $"{helm.Status.Height:0.0} up after {t + 3.6:0.0}s, slid {rest.DistanceTo(l1):0.00}, '{Hud()}'");
            Look(World(b, hp, 9, -2.5, 4)); foreach (var w in Shot("6-in-the-air")) yield return w;
            var start = b.Position.Clone(); foreach (var w in Valve(1)) yield return w; yield return 6; l1 = Aboard(b);
            Check("W opens the steam valve and the propeller drives it forward", helm.Status.Throttle > .9 && helm.Status.Speed > 3 && helm.Status.Thrust > 10 && rest.DistanceTo(l1) < .2, $"{helm.Status.Speed:0.0} blocks/s, flew {start.DistanceTo(b.Position):0.0}, slid {rest.DistanceTo(l1):0.00}, '{Hud()}'");
            Watch(b, hp); yield return 4; var j = Jitter(); Check("the ship stands still before the eye while it flies straight", j.Worst < 4, $"worst jump {j.Worst:0.0}, typical {j.Typical:0.0} thousandths of a block a frame, {j.Frames} frames at {j.Fps:0} a second, {helm.Status.Speed:0.0} blocks/s");
            Look(World(b, hp, -7, 2.5, 0.2)); foreach (var w in Shot("7-engine-and-propeller")) yield return w; Look(World(b, hp, 9, .5, 0));
            double h0 = Heading(b), y0 = Me.Pos.Yaw; Key("walkleft", true); yield return .5; Watch(b, hp); yield return 2.5; j = Jitter(); double wheelAt = (mine.GetBody(b.Id) ?? b).GetSignal("rudder"); foreach (var w in Shot("8-wheel-turned")) yield return w; Key("walkleft", false);
            Check("and while it turns", j.Worst < 4, $"worst jump {j.Worst:0.0}, typical {j.Typical:0.0} thousandths of a block a frame, {j.Frames} frames"); yield return 1.5; double turned = GameMath.Mod(Heading(b) - h0 + 540, 360) - 180, view = GameMath.Mod((Me.Pos.Yaw - y0) * GameMath.RAD2DEG + 540, 360) - 180; l1 = Aboard(b);
            Check("holding A turns wheel, rudder and ship to port, and the view with them", turned > 20 && Math.Abs(turned - view) < 6 && wheelAt > .5 && rest.DistanceTo(l1) < 0.2, $"ship {turned:0}, view {view:0} degrees, rudder {wheelAt * 57.3:0}, slid {rest.DistanceTo(l1):0.00}");
            Check("the rudder stays where it was left", helm.Status.Rudder > .99, $"{helm.Status.Rudder * 35:0} degrees 1.5 s after letting go"); foreach (var w in Middle()) yield return w; Check("A and D together bring it back to the middle", helm.Status.Rudder == 0, $"{helm.Status.Rudder * 35:0} degrees");
            foreach (var w in Valve(0)) yield return w; double v0 = helm.Status.Speed; yield return 5;
            Check("S shuts the engine and it glides on, slowing down", helm.Status.Throttle == 0 && helm.Status.Speed < v0, $"{v0:0.0} then {helm.Status.Speed:0.0} blocks/s, {helm.Status.Height:0.0} up, wind {helm.Status.Wind:0.0}");
            foreach (var w in Click()) yield return w; Check("right-click lets go of the helm", !helm.Status.Steering && helm.HudText.IndexOf("lets go") < 0, $"'{Hud()}'");
            Look(World(b, hp, -5, -11, 7)); foreach (var w in Shot("9-shadow-over-the-side")) yield return w;
            double yy = b.Position.Y; foreach (var w in Walk(() => World(b, hp, -.9, 0, 1))) yield return w; foreach (var w in Walk(() => World(b, hp, 1.2, 0, .7))) yield return w;
            Check("walks the deck in the air while nobody steers", World(b, hp, 1.2, 0, .7).DistanceTo(Me.Pos.XYZ) < 0.6 && Math.Abs(b.Position.Y - yy) < 0.6, $"{World(b, hp, 1.2, 0, .7).DistanceTo(Me.Pos.XYZ):0.00} from the spot, ship moved {b.Position.Y - yy:0.00} up or down");
            foreach (var w in Walk(() => World(b, hp, -.9, 0, .9))) yield return w; foreach (var w in Walk(() => World(b, hp, -1, 0, 0), false, 0.2)) yield return w;
            Look(World(b, hp, 0, 0.8, 0)); yield return 0.3; foreach (var w in Click()) yield return w; Key("sneak", true); t = 0; while ((helm.Status.Flying || t < 1) && t < 45) { yield return 0.1; t += 0.1; } Key("sneak", false); yield return 4;
            Check("holding Shift lets hot air out and brings it down", !helm.Status.Flying && !Me.Swimming, $"in {t:0.0}s, '{Hud()}'");
            Look(World(b, hp, 9, .5, 3)); foreach (var w in Shot("10-landed")) yield return w; foreach (var w in Click()) yield return w;
            foreach (var w in Walk(() => World(b, hp, -.9, 0, 1))) yield return w; foreach (var w in Walk(() => World(b, hp, 1.4, 0, .6))) yield return w;
            for (int i = 0; i < 40 && b.LinearVelocity.Length() > .5; i++) yield return .5;
            Key("sneak", true); yield return 0.3; Look(World(b, cp, 0, 0.6, 0)); yield return .2; Log($"about to click: {Me.BlockSelection?.Block?.Code} at {Me.BlockSelection?.Position}, sneaking {Me.Controls.Sneak}, holding {Me.RightHandItemSlot?.Itemstack?.Collectible?.Code}, steering {helm.Status.Steering}"); foreach (var w in Click()) yield return w; Key("sneak", false); yield return 1.5;
            var again = FindBlock("horizonshulls:capstan"); var feet = capi.World.BlockAccessor.GetBlock(Me.Pos.AsBlockPos);
            Check("sneak and click turns it back into blocks", atlas.GetAllBodies().Count == 0 && again != null && feet.SideSolid[BlockFacing.UP.Index] == false && !Me.Swimming, $"capstan at {again}, standing in {feet.Code}, {atlas.GetAllBodies().Count} ships left, moving {b.LinearVelocity.Length():0.0}, {(again == null ? 99 : Me.Pos.DistanceTo(again.ToVec3d().Add(0.5, 0, 0.5))):0.0} from the capstan");
            foreach (var w in Shot("11-blocks-again")) yield return w;
            if (again != null) for (int y = 1; y >= -2; y--) for (int z = -4; z <= 4; z++)
                {
                    var row = string.Join(" ", Enumerable.Range(-4, 9).Select(x => { var k = capi.World.BlockAccessor.GetBlock(again.AddCopy(x, y, z)); return k.Id == 0 ? "." : k.Code.Path.Length > 9 ? k.Code.Path[..9] : k.Code.Path; }));
                    Log($"cells y {again.Y + y} z {again.Z + z}: {row}");
                }
            yield return 4; foreach (var w in Shot("11b-a-moment-later")) yield return w;
        }

        /// <summary>Looks at a ship that hangs at anchor with everything running, from the ground, for the eye to judge.</summary>
        IEnumerable<double> Show()
        {
            yield return 22; var b = Body(); if (b == null) { Log($"FAIL no ship to look at"); yield break; }
            Vec3d Mid(double x, double y, double z) => (mine.GetBody(b.Id) ?? b).LocalToWorld((mine.GetBody(b.Id) ?? b).LocalCenterOfMass.AddCopy(x, y, z));
            foreach (var (name, x, z, up) in new[] { ("a-side", 0.0, -24.0, 5.0), ("b-quarter", -17.0, 13.0, 4.0), ("c-below", 4.0, 5.0, 3.0), ("d-bow", 24.0, 9.0, 4.0), ("e-from-above", -20.0, 20.0, -4.0) })
            {
                var spot = Mid(x, 0, z); capi.SendChatMessage(FormattableString.Invariant($"/tp ={spot.X:0.0} {b.Position.Y + (name == "c-below" ? -7 : name == "e-from-above" ? 16 : 1):0.0} ={spot.Z:0.0}")); yield return 1.6; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; Look(Mid(0, up, 0)); foreach (var w in Shot(name)) yield return w;
            }
            // where the sun throws the ship's shadow, looked at from close by
            var sun = capi.World.Calendar.SunPositionNormalized; var top = Mid(0, 6, 0); int floor = capi.World.BlockAccessor.GetTerrainMapheightAt(top.AsBlockPos); double far = (top.Y - floor - 1) / Math.Max(.2, sun.Y);
            var dark = new Vec3d(top.X - sun.X * far, floor + 1, top.Z - sun.Z * far); int land = capi.World.BlockAccessor.GetTerrainMapheightAt(dark.AsBlockPos); Log($"sun {sun.X:0.00} {sun.Y:0.00} {sun.Z:0.00}, shadow should lie at {dark}, floor {land}, quality {capi.Settings.Int["shadowMapQuality"]}");
            capi.SendChatMessage(FormattableString.Invariant($"/tp ={dark.X - 9:0.0} {Math.Max(land, floor) + 16:0.0} ={dark.Z - 9:0.0}")); yield return 1.6; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; Look(dark); foreach (var w in Shot("f-shadow")) yield return w;
            Watch(b, Part(b, "helm")); yield return .1; eye.Spot = null;
        }

        IEnumerable<double> Build()
        {
            Me.Controls.IsFlying = capi.World.Player.WorldData.FreeMove = false; yield return 2;          // the part before may have left us flying
            var bar = capi.World.Player.InventoryManager; var o = Me.Pos.AsBlockPos; double z = o.Z + 0.5; int top = o.Y; Vec3d R(double x, double y, double dz) => new(o.X + 2 + x, top + y, z + dz);     // raft from x 3 to 11, the quay ends at 1
            // only what stands on the raft; the finished airship lies close by and has the same parts
            BlockPos Mine(string start, int r = 14) { BlockPos f = null; capi.World.BlockAccessor.WalkBlocks(new BlockPos(o.X, o.Y - 2, o.Z - 3, 0), new BlockPos(o.X + 16, o.Y + 8, o.Z + 3, 0), (k, x, y, zz) => { if (k.Code != null && k.Code.ToString().StartsWith(start)) f = new BlockPos(x, y, zz, 0); }); return f; }
            IEnumerable<double> Put(int slot, Vec3d at) { bar.ActiveHotbarSlotNumber = slot; yield return 0.4; Look(at); yield return 0.3; foreach (var w in Click()) yield return w; }
            bool Has(string code, int r = 14) => Mine(code, r) != null;
            foreach (var w in Walk(() => R(4, 0, 0), true)) yield return w; foreach (var w in Walk(() => R(3.6, 0, 0))) yield return w;
            Log($"building from {o}: I stand at {Me.Pos.X - o.X - 2:0.0},{Me.Pos.Y - top:0.0},{Me.Pos.Z - z:0.0}, on {capi.World.BlockAccessor.GetBlock(Me.Pos.AsBlockPos.DownCopy()).Code}, flying {Me.Controls.IsFlying}, wet {Me.FeetInLiquid}, holding {string.Join(" ", Enumerable.Range(0, 9).Select(i => bar.GetHotbarInventory()[i].Itemstack?.Collectible.Code.Path ?? "-"))}");
            foreach (var w in Put(3, R(5.5, 0, 0))) yield return w; Check("a steam engine can be placed", Has("horizonshulls:engine-east"), $"{(Mine("horizonshulls:engine", 14) is { } e ? capi.World.BlockAccessor.GetBlock(e).Code : "none")}");
            foreach (var w in Walk(() => R(3.6, 0, 1))) yield return w; foreach (var w in Put(4, R(5.03, .55, .1))) yield return w; Check("an axle connects to it by itself", Has("game:woodenaxle-we"), $"{(Mine("game:woodenaxle", 14) is { } a1 ? capi.World.BlockAccessor.GetBlock(a1).Code : "none")}");
            foreach (var w in Walk(() => R(6, 0, 1))) yield return w; foreach (var w in Walk(() => R(6, 0, 0))) yield return w; foreach (var w in Put(0, R(7.5, 0, 0))) yield return w;
            var hp = Mine("horizonshulls:helm", 14); Check("the helm can be placed and its bow is where you look", hp != null && capi.World.BlockAccessor.GetBlock(hp).Variant["side"] == "east", $"{(hp == null ? "none" : capi.World.BlockAccessor.GetBlock(hp).Code)} at {hp}");
            foreach (var w in Put(1, R(8.5, 0, .3))) yield return w; if (!Has("horizonshulls:burner")) { foreach (var w in Walk(() => R(7, 0, 1.1))) yield return w; foreach (var w in Put(1, R(8.5, 0, 0))) yield return w; } Check("the burner can be placed", Has("horizonshulls:burner"), $"at {Mine("horizonshulls:burner", 14)}");
            foreach (var w in Walk(() => R(6.5, 0, 1.1))) yield return w; foreach (var w in Walk(() => R(9.2, 0, 1))) yield return w; foreach (var w in Put(2, R(10.5, 0, 0))) yield return w; var cp = Mine("horizonshulls:capstan", 14); Check("the capstan can be placed", cp != null, $"at {cp}");
            foreach (var w in Walk(() => R(6.5, 0, 1.1))) yield return w; foreach (var w in Walk(() => R(4.4, 0, 1))) yield return w; foreach (var w in Walk(() => R(3.4, 0, .9))) yield return w; foreach (var w in Walk(() => R(.2, 0, 0), true)) yield return w;
            foreach (var w in Put(4, R(4.03, .55, 0))) yield return w; foreach (var w in Put(5, R(3.03, .55, 0))) yield return w;
            var pr = Mine("horizonshulls:propeller", 14); Check("the propeller goes on the end of the shaft", pr != null && capi.World.BlockAccessor.GetBlock(pr).Variant["side"] == "east", $"{(pr == null ? "none" : capi.World.BlockAccessor.GetBlock(pr).Code)} at {pr}"); Look(R(7, 3, 0)); foreach (var w in Shot("12-own-airship")) yield return w; if (cp == null || hp == null) yield break;
            foreach (var w in Walk(() => R(-1, 0, 1.6))) yield return w; foreach (var w in Walk(() => R(4.6, 0, 1), true)) yield return w; foreach (var w in Walk(() => R(6.5, 0, 1.1))) yield return w; foreach (var w in Walk(() => R(9.2, 0, 1))) yield return w;
            bar.ActiveHotbarSlotNumber = 8; yield return 0.3; Look(cp.ToVec3d().Add(0.5, 0.6, 0.5)); yield return 0.3; foreach (var w in Click()) yield return w; yield return 1.5;
            var b = Body(); Check("a hand-built airship can be launched", b != null, $"{b?.BlockCount} blocks"); if (b == null) yield break; Look(World(b, Part(b, "capstan"), 0, .6, 0)); yield return .3; foreach (var w in Click()) yield return w;
            var h = Part(b, "helm"); foreach (var w in Walk(() => World(b, h, -.8, 0, 1))) yield return w; foreach (var w in Walk(() => World(b, h, -0.9, 0, 0.3), false, 0.25)) yield return w;
            Look(World(b, h, 0, 0.8, 0)); yield return 0.3; foreach (var w in Click()) yield return w; var p0 = b.Position.Clone(); double h0 = Heading(b), t = 0; Key("jump", true); while (helm.Status.Height < 8 && t < 25) { yield return .1; t += .1; } Key("jump", false); foreach (var w in Valve(.6)) yield return w; yield return 6;
            Check("and flies, bow first", helm.Status.Flying && b.Position.Y - p0.Y > 6 && helm.Status.Speed > 2, $"{b.Position.Y - p0.Y:0.0} up after {t:0.0}s, {helm.Status.Speed:0.0} blocks/s, '{Hud()}'");
            Look(World(b, h, 9, .5, 2)); foreach (var w in Shot("13-own-airship-flying")) yield return w;
        }
    }
}
