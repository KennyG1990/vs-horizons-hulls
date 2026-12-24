using System;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>Client side: right-clicking parts of a moving ship, holding the helm, and the line of text that says what you can do.</summary>
    public sealed class HelmClient : ModSystem
    {
        ICoreClientAPI capi;
        IAtlasPhysicsApi atlas;
        IClientNetworkChannel net;
        ShipHud hud;
        HelmStatus status = new();
        int rudder, climb;
        bool wasUp, wasDown, back;
        bool freshPress;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
        public override double ExecuteOrder() => 0.6;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) return;
            net = api.Network.GetChannel("horizonshulls");
            net.SetMessageHandler<HelmStatus>(m => status = m);
            api.Input.InWorldAction += OnAction;
            api.Event.MouseDown += e => { if (e.Button == EnumMouseButton.Right) freshPress = true; };
            api.Event.RegisterGameTickListener(Tick, 50);
            api.Event.LevelFinalize += () => hud = new ShipHud(capi);
        }

        string Name(string hotkey) => capi.Input.GetHotKeyByCode(hotkey).CurrentMapping.ToString();
        bool Held(string hotkey) => capi.Input.KeyboardKeyState[capi.Input.GetHotKeyByCode(hotkey).CurrentMapping.KeyCode];

        SubGridRaycastHit Aimed()
        {
            var e = capi.World.Player.Entity;
            var eye = e.Pos.XYZ.Add(0, e.LocalEyePos.Y, 0);
            var look = e.Pos.GetViewVector();
            double range = capi.World.Player.WorldData.PickingRange;
            if (capi.World.Player.CurrentBlockSelection is { } sel) range = Math.Min(range, sel.FullPosition.DistanceTo(eye));
            var hit = atlas.RaycastSubGrids(eye, new Vec3d(look.X, look.Y, look.Z), range);
            return hit != null && Code(hit).StartsWith("horizonshulls:") ? hit : null;
        }

        static string Code(SubGridRaycastHit hit) => hit.Body.GetBlockCode(hit.LocalPos.X, hit.LocalPos.Y, hit.LocalPos.Z) ?? "";

        void OnAction(EnumEntityAction action, bool on, ref EnumHandling handled)
        {
            if (!on) return;
            if (status.Steering && action is (EnumEntityAction.Forward or EnumEntityAction.Backward or EnumEntityAction.Left or EnumEntityAction.Right or EnumEntityAction.Jump or EnumEntityAction.Sneak))
            {
                handled = EnumHandling.PreventDefault;          // the helmsman stands still; the keys work the ship instead
                return;
            }
            if (action != EnumEntityAction.InWorldRightMouseDown) return;
            bool fresh = freshPress;                            // holding the button down keeps firing; one press is one use
            freshPress = false;
            if (status.Steering)
            {
                handled = EnumHandling.PreventDefault;
                if (fresh) { net.SendPacket(new HelmInput { LetGo = true }); status.Steering = false; }
                return;
            }
            if (Aimed() is not { } hit || !Code(hit).StartsWith("horizonshulls:helm") && !Code(hit).StartsWith("horizonshulls:sail") && !Code(hit).StartsWith("horizonshulls:capstan")) return;
            handled = EnumHandling.PreventDefault;
            if (!fresh) return;
            net.SendPacket(new UsePart { Ship = hit.Body.Id.ToString(), X = hit.LocalPos.X, Y = hit.LocalPos.Y, Z = hit.LocalPos.Z, Sneak = Held("sneak") || capi.World.Player.Entity.Controls.Sneak });
            capi.World.Player.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
        }

        string L(string key, params object[] a) => Lang.Get("horizonshulls:" + key, a);

        string Dials()
        {
            var s = status; var line = new System.Collections.Generic.List<string>();
            string text = L(s.CanFly ? "hud-keys-air" : "hud-keys", Name("walkleft"), Name("walkright"), Name("walkforward"), Name("walkbackward"), Name("jump"), Name("sneak"), L(s.HasEngine ? "engine-power" : "sail-power")) + "\n";
            if (s.HasEngine) line.Add(L("hud-engine", (s.Throttle * 100).ToString("0"), s.Turns.ToString("0")));
            else if (s.HasSails) line.Add(L("hud-sails", L(s.Sails > .75 ? "full" : s.Sails > .1 ? "half" : "furled")));
            line.Add(L("hud-speed", s.Speed.ToString("0.0")));
            if (s.HasEngine) line.Add(L("hud-push", s.Thrust.ToString("0"), s.Drag.ToString("0")));
            line.Add(L("hud-wind", s.Wind.ToString("0.0"), L(s.WindAlong > .5 ? "wind-astern" : s.WindAlong < -.5 ? "wind-ahead" : "wind-abeam")));
            if (s.Anchored) line.Add(L("hud-anchored"));
            if (!s.HasRudder) line.Add(L("hud-norudder"));
            text += string.Join("   ·   ", line);
            if (!s.CanFly) return text;
            text += "\n" + (s.MostLift < s.Weight ? L("hud-heavy", s.Weight.ToString("0.0"), s.MostLift.ToString("0.0"))
                : L("hud-air", s.Weight.ToString("0.0"), s.Lift.ToString("0.0"), s.Celsius.ToString("0"), s.Height.ToString("0"), s.Climb.ToString("+0.0;-0.0;0.0")));
            return text;
        }

        public string HudText => hud?.Shown ?? "";
        public HelmStatus Status => status;

        void Tick(float dt)
        {
            if (hud == null) return;
            if (status.Steering)
            {
                int r = (Held("walkleft") ? 1 : 0) - (Held("walkright") ? 1 : 0);
                bool up = Held("walkforward"), down = Held("walkbackward");
                int notch = up && !wasUp ? 1 : down && !wasDown ? -1 : 0;
                // Without an engine the last press back, with the sails already furled, puts out the oars.
                bool b = down && !status.HasEngine && (back || (!wasDown && status.Sails < 0.01));
                if (b && !back) notch = 0;
                int c = !status.CanFly ? 0 : (Held("jump") ? 1 : 0) - (Held("sneak") ? 1 : 0);
                if (r != rudder || notch != 0 || b != back || c != climb) net.SendPacket(new HelmInput { Rudder = r, Notch = notch, Back = b, Climb = c });
                (back, climb) = (b, c);
                (rudder, wasUp, wasDown) = (r, up, down);
                hud.Show(Dials());
                return;
            }
            rudder = 0;
            back = false;
            climb = 0;
            hud.Show(Aimed() is { } hit ? Lang.Get("horizonshulls:aboard-" + Code(hit).Substring(14).Split('-')[0]) : "");
        }
    }

    public sealed class ShipHud : HudElement
    {
        string shown = "";
        public ShipHud(ICoreClientAPI capi) : base(capi)
        {
            var text = ElementBounds.Fixed(0, 0, 900, 78);
            var box = ElementBounds.Fixed(EnumDialogArea.CenterBottom, 0, -130, 900, 78);
            SingleComposer = capi.Gui.CreateCompo("horizonshulls-hud", box)
                .AddDynamicText("", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center).WithStroke(new double[] { 0, 0, 0, 0.8 }, 2), text, "line").Compose();
        }
        public override bool Focusable => false;
        public override bool ShouldReceiveKeyboardEvents() => false;
        public override bool ShouldReceiveMouseEvents() => false;
        public void Show(string s)
        {
            if (s == shown) return;
            shown = s;
            SingleComposer.GetDynamicText("line").SetNewText(s);
            if (s == "") TryClose(); else if (!IsOpened()) TryOpen(false);
        }
        public string Shown => shown;
    }
}
