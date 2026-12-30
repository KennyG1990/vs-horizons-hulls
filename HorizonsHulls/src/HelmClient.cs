using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>What this player likes to see. Kept in the game's own folder for mod settings.</summary>
    public sealed class HelmSettings
    {
        /// <summary>0 all six dials, 1 speed and altitude only, 2 none.</summary>
        public int Gauges;
        /// <summary>Altitude counts from the ground below (AGL) and not from the sea (MSL).</summary>
        public bool AboveGround;
        public int? X, Y;
        public bool Told;
    }

    /// <summary>Client side: right-clicking parts of a moving ship, holding the helm, and what the player sees there.</summary>
    public sealed class HelmClient : ModSystem
    {
        const string SettingsFile = "horizonshulls-client.json";
        ICoreClientAPI capi;
        IAtlasPhysicsApi atlas;
        IClientNetworkChannel net;
        ShipHud hud;
        GaugeBoard board;
        HelmWindow window;
        BeaconDialog beaconDialog;
        ReceiverDialog receiverDialog;
        DestinationDialog destinations;
        HelmStatus status = new();
        DraftStatus draftStatus = new();
        HelmSettings settings = new();
        Lever wheel, valve;
        int climb, row, draftSteer;
        float heliPitch, heliRoll, heliPedal;
        bool wasUp, wasDown, back, atHelm, wasDraftUp, wasDraftDown, wasDraftBrake, wasTrim;
        bool freshPress;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
        public override double ExecuteOrder() => 0.6;

        public override void StartClientSide(ICoreClientAPI api)
        {
            if (ShipYard.Rests(api)) return;
            capi = api;
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) return;
            try { settings = api.LoadModConfig<HelmSettings>(SettingsFile) ?? settings; } catch (Exception e) { api.Logger.Warning("[horizonshulls] could not read " + SettingsFile + ": " + e.Message); }
            net = api.Network.GetChannel("horizonshulls");
            net.SetMessageHandler<HelmStatus>(m => { if (m.Ship != status.Ship) Outlook.Forget(); status = m; if (m.CanFly && Body is { } b) Outlook.Read(capi.ElapsedMilliseconds / 1000.0, m.Outside, b.Position.Y); });
            net.SetMessageHandler<DraftStatus>(m => draftStatus = m ?? new DraftStatus());
            net.SetMessageHandler<OpenBeaconUi>(m => beaconDialog?.Show(m));
            net.SetMessageHandler<OpenReceiverUi>(m => receiverDialog?.Show(m));
            net.SetMessageHandler<OpenDestinations>(m => destinations?.Show(m));
            api.Input.InWorldAction += OnAction;
            api.Event.MouseDown += e => { if (e.Button == EnumMouseButton.Right) freshPress = true; };
            api.Event.RegisterGameTickListener(Tick, 20);
            GaugeArt.RegisterIcons(api);
            api.Event.LevelFinalize += () =>
            {
                hud = new ShipHud(capi);
                board = new GaugeBoard(capi, this);
                window = new HelmWindow(capi, this);
                beaconDialog = new BeaconDialog(capi, net);
                receiverDialog = new ReceiverDialog(capi, net);
                destinations = new DestinationDialog(capi, this);
                // The key that picks a tool's mode picks the ship's holds while you have the helm. Everywhere else it does what it always did.
                var key = capi.Input.GetHotKeyByCode("toolmodeselect");
                var usual = key?.Handler;
                if (key != null) capi.Input.SetHotKeyHandler("toolmodeselect", k =>
                {
                    if (!status.Steering) return usual?.Invoke(k) ?? false;
                    window.Toggle();
                    return true;
                });
                // Suppress vanilla hotkeys bound to Q / E (dropitem, inventorydialog, or any remapped Q/E hotkey) while steering a helicopter so roll cyclic never drops items or opens inventory mid-flight.
                foreach (var hk in capi.Input.HotKeys.Values.ToList())
                {
                    if (hk == null || hk.Code == "toolmodeselect") continue;
                    int kc = hk.CurrentMapping?.KeyCode ?? -1;
                    if (hk.Code is "dropitem" or "inventorydialog" || kc == (int)GlKeys.Q || kc == (int)GlKeys.E)
                    {
                        var prev = hk.Handler;
                        string code = hk.Code;
                        capi.Input.SetHotKeyHandler(code, k =>
                        {
                            if (status.Steering && status.IsHelicopter) return true;
                            return prev?.Invoke(k) ?? false;
                        });
                    }
                }
            };
        }

        public override void Dispose() { board?.Dispose(); beaconDialog?.Dispose(); receiverDialog?.Dispose(); destinations?.Dispose(); base.Dispose(); }

        internal string Name(string hotkey) => capi.Input.GetHotKeyByCode(hotkey).CurrentMapping.ToString();
        bool Held(string hotkey) => capi.Input.KeyboardKeyState[capi.Input.GetHotKeyByCode(hotkey).CurrentMapping.KeyCode];

        CanvasSystem canvasSystem; CanvasSystem canvas => canvasSystem ??= capi.ModLoader.GetModSystem<CanvasSystem>();
        /// <summary>The part of a ship that the crosshair is on.</summary>
        (ISubGridBody Body, BlockPos Cell, string Code)? Aimed()
        {
            if (!atlas.TryFindAboard(capi.World.Player.CurrentBlockSelection?.Position, out var body, out var cell)) return null;
            string code = body.GetBlockCode(cell.X, cell.Y, cell.Z);
            return code?.StartsWith("horizonshulls:") == true ? (body, cell, code) : null;
        }

        static readonly string[] usable = { "helm", "sail", "capstan", "steersman", "instruments", "boardingladder", "alarmbell", "receiver", "beacon", "wingroot", "ballastpump", "hatch", "driverseat", "revgear", "slinghook" };

        /// <summary>A click on a part that still stands in the world. Whether Shift is held is decided here, where the key is.</summary>
        public void UseAshore(BlockPos pos)
        {
            if (net == null || atlas != null && atlas.TryFindAboard(pos, out _, out _)) return;
            net.SendPacket(new UsePart { X = pos.X, Y = pos.InternalY, Z = pos.Z, Sneak = Held("sneak") || capi.World.Player.Entity.Controls.Sneak });
        }

        void OnAction(EnumEntityAction action, bool on, ref EnumHandling handled)
        {
            if (!on) return;
            if ((status.Steering || draftStatus.Driving) && action is (EnumEntityAction.Forward or EnumEntityAction.Backward or EnumEntityAction.Left or EnumEntityAction.Right or EnumEntityAction.Jump or EnumEntityAction.Sneak))
            {
                handled = EnumHandling.PreventDefault;          // the helmsman or driver stands still; the keys work the ship or team instead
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
            if (draftStatus.Driving)
            {
                handled = EnumHandling.PreventDefault;
                if (fresh) { net.SendPacket(new DraftInput { LetGo = true }); draftStatus.Driving = false; }
                return;
            }
            // Empty-hand Sneak + right-click on a harnessed animal unharnesses it cleanly (defer to owning mod if tagged with another harness item).
            if (fresh && capi.World.Player.InventoryManager.ActiveHotbarSlot?.Empty == true && (Held("sneak") || capi.World.Player.Entity.Controls.Sneak)
                && capi.World.Player.CurrentEntitySelection?.Entity is { Alive: true } ent && ent.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed))
            {
                string hItem = ent.WatchedAttributes.GetString(DraftSystem.AttrHarnessItem, "");
                if (string.IsNullOrEmpty(hItem) || string.Equals(hItem, "horizonshulls:harness", StringComparison.OrdinalIgnoreCase))
                {
                    handled = EnumHandling.PreventDefault;
                    net.SendPacket(new DraftInput { UnharnessEntityId = ent.EntityId });
                    capi.World.Player.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
                    return;
                }
            }
            if (Aimed() is { } hit)
            {
                string heldCode = capi.World.Player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible?.Code?.ToString();
                bool hitchTool = hit.Code.StartsWith("horizonshulls:driverseat-")
                    && heldCode != null && (heldCode.StartsWith("ropewerks:coil-") || heldCode == "horizonshulls:harness");
                if (!hitchTool && (usable.Any(u => hit.Code.StartsWith("horizonshulls:" + u))
                    || (hit.Code.StartsWith("horizonshulls:pulley-") && capi.World.Player.InventoryManager.ActiveHotbarSlot?.Empty == true && (Held("sneak") || capi.World.Player.Entity.Controls.Sneak))))
                {
                    handled = EnumHandling.PreventDefault;
                    if (!fresh) return;
                    net.SendPacket(new UsePart { Ship = hit.Body.Id.ToString(), X = hit.Cell.X, Y = hit.Cell.Y, Z = hit.Cell.Z, Sneak = Held("sneak") || capi.World.Player.Entity.Controls.Sneak });
                    capi.World.Player.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
                    return;
                }
            }
            // Standalone ship boarding-ladder grab & climb when RopeWerks is absent or switched off (#25).
            if (fresh && !ShipYard.RopeWerksActive(capi) && TryGrabShipLadder())
                handled = EnumHandling.PreventDefault;
        }

        /// <summary>True when the crosshair targets a boarding-ladder cleat block (aboard or ashore), so clicks always toggle/haul the cleat.</summary>
        bool AimingBoardingLadderCleat()
        {
            var sel = capi.World.Player?.CurrentBlockSelection;
            if (sel?.Position == null) return false;
            if (atlas != null && atlas.TryFindAboard(sel.Position, out var body, out var cell))
                return body.GetBlockCode(cell.X, cell.Y, cell.Z)?.StartsWith("horizonshulls:boardingladder-") == true;
            return capi.World.BlockAccessor.GetBlock(sel.Position)?.Code?.Path?.StartsWith("boardingladder-") == true;
        }

        /// <summary>Finds a climbable ship boarding rope ladder in the crosshair when RopeWerks is inactive.</summary>
        internal (IRope Rope, double Along)? AimedShipLadder()
        {
            var me = capi.World.Player?.Entity;
            if (me == null || !me.Alive || atlas == null || atlas.Climbing != null || ShipYard.RopeWerksActive(capi)) return null;
            if (AimingBoardingLadderCleat()) return null;
            var eye = me.Pos.XYZ.AddCopy(me.LocalEyePos.X, me.LocalEyePos.Y, me.LocalEyePos.Z);
            var view = me.Pos.GetViewVector();
            var look = new Vec3d(view.X, view.Y, view.Z);
            double reach = Math.Min(6.0, capi.World.Player.WorldData.PickingRange + 0.5);
            double wall = reach;
            if (me.BlockSelection is { } b)
            {
                var hitWorld = b.HitPosition is { } hp
                    ? (atlas.TryFindAboard(b.Position, out var ship, out var c)
                        ? ship.LocalToWorld(new Vec3d(c.X + hp.X, c.Y + hp.Y, c.Z + hp.Z))
                        : new Vec3d(b.Position.X + hp.X, b.Position.InternalY + hp.Y, b.Position.Z + hp.Z))
                    : b.Position.ToVec3d().Add(0.5, 0.5, 0.5);
                wall = hitWorld.DistanceTo(eye);
            }

            IRope bestRope = null;
            double bestAlong = 0, bestScore = 1.0;
            foreach (var r in atlas.Ropes)
            {
                if (r.Spec.Grip != RopeGrip.Ladder || r.Spec.Straight || r.Length <= 0.2) continue;
                if (!r.Nearest(eye, look, reach, out double s, out double away, out double beside)) continue;
                if (r.Spec.Kind == BoardingLadder.Kind && s < 0.55) continue;          // near end A is the rail cleat
                double wide = 0.28 + away * 0.025;
                if (s < 0.3 || s > r.Length - 0.3) wide = Math.Max(wide, 0.22);
                if (beside > wide || away > wall + 0.35 || beside / wide >= bestScore) continue;
                bestScore = beside / wide;
                bestRope = r;
                bestAlong = s;
            }
            return bestRope != null ? (bestRope, bestAlong) : null;
        }

        /// <summary>Raycasts native ship boarding rope ladders (Atlas Core IRope with RopeGrip.Ladder) when RopeWerks is absent.</summary>
        bool TryGrabShipLadder()
        {
            if (AimedShipLadder() is not { } found) return false;
            if (atlas.GrabRope(found.Rope.Id, found.Along)) return true;

            bool flat = Math.Abs(found.Rope.PointAt(Math.Min(found.Rope.Length, found.Along + 1)).Y - found.Rope.PointAt(Math.Max(0, found.Along - 1)).Y) < 0.5;
            string key = flat ? "ladder-lies-flat" : "ladder-no-room";
            capi.TriggerIngameError(this, "horizonshulls-" + key, L(key));
            return true;
        }

        internal static string L(string key, params object[] a) => Lang.Get("horizonshulls:" + key, a);
        static string Num(double v, string f = "0.0") { string s = v.ToString(f, GlobalConstants.DefaultCultureInfo); return s.Trim('0', '.', '-') == "" ? s.TrimStart('-') : s; }

        /// <summary>The numbers in words, for ships without an instrument board.</summary>
        string Dials()
        {
            var s = status; var line = new List<string>();
            string text = Keys(s) + "\n";
            if (s.HasEngine) line.Add(L("hud-engine", Num(s.Throttle * 100, "0"), Num(s.Turns, "0")));
            else if (s.HasSails) line.Add(L("hud-sails", L(s.Sails > .75 ? "full" : s.Sails > .1 ? "half" : "furled")));
            if (s.HasRudder) line.Add(L("hud-rudder", RudderText(s.Rudder)));
            line.Add(L("hud-speed", Num(s.Speed)));
            line.Add(L("hud-wind", Num(s.Wind), L(s.WindAlong > .5 ? "wind-astern" : s.WindAlong < -.5 ? "wind-ahead" : "wind-abeam")));
            if (s.Voyaging) line.Add(VoyageLine(s));
            else if (s.Berthed) line.Add(L("hud-berthed"));
            else if (s.Anchored) line.Add(L("hud-anchored"));
            if (!s.HasRudder && !s.IsHelicopter) line.Add(L("hud-norudder"));
            string nav = NavLine(s);
            if (!string.IsNullOrEmpty(nav)) line.Add(nav);
            text += string.Join("   ·   ", line);
            if (!s.CanFly)
            {
                if (!s.CanDive) return text;
                string limit = s.CrushDepth > 0 ? "   ·   " + L("hud-sub-crush", Num(s.CrushDepth, "0")) : "";
                return text + "\n" + L("hud-sub", Num(s.Depth, "0.0"), Num(s.BallastShare * 100, "0"), Num(s.CabinAir * 100, "0")) + limit;
            }
            string rotors = s.MostRotors > 0 ? "\n" + L(s.Shakes > .3 ? "hud-shakes" : "hud-rotors", Num(s.Rotors), Num(s.MostRotors), Num(s.Shakes * 100, "0")) : "";
            if (!s.HasBalloon && s.MostRotors <= 0 && s.HasWings)
            {
                string fl = s.HasFlaps ? "   ·   " + L("hud-flaps", Num(s.Flaps * 100, "0")) : "";
                return text + "\n" + L("hud-air-wings", Num(s.Weight), Num(s.Lift), Num(Settings.AboveGround || Body == null ? s.Height : s.KeelAt(Body) - capi.World.SeaLevel, "0"), L(Settings.AboveGround || Body == null ? "unit-agl" : "unit-msl"), s.Climb.ToString("+0.0;-0.0;0.0")) + fl;
            }
            if (!s.HasBalloon && s.IsHelicopter)
            {
                string layoutKey = s.HeliLayout switch { 1 => "heli-layout-single", 2 => "heli-layout-chinook", 3 => "heli-layout-coaxial", _ => "heli-layout-multi" };
                string modeTag = L(s.HeliManual ? "heli-mode-short-manual" : "heli-mode-short-assist");
                string slingTag = s.HasSling ? "   ·   " + L(s.SlingAttached ? "hud-sling-on" : "hud-sling-off") : "";
                string vrsTag = s.VrsWarning ? "   ·   " + L("hud-heli-vrs") : "";
                string heliLine = L("hud-heli", L(layoutKey), Num(s.RotorRpmPct, "0"), Num(s.TorquePct, "0"), modeTag) + slingTag + vrsTag;
                return text + "\n" + heliLine + rotors + "\n" + (s.MostLift < s.Weight ? L("hud-heavy-rotors", Num(s.Weight), Num(s.MostLift)) : L("hud-air-rotors", Num(s.Weight), Num(Settings.AboveGround || Body == null ? s.Height : s.KeelAt(Body) - capi.World.SeaLevel, "0"), L(Settings.AboveGround || Body == null ? "unit-agl" : "unit-msl"), s.Climb.ToString("+0.0;-0.0;0.0")));
            }
            if (!s.HasBalloon) return text + rotors + "\n" + (s.MostLift < s.Weight ? L("hud-heavy-rotors", Num(s.Weight), Num(s.MostLift)) : L("hud-air-rotors", Num(s.Weight), Num(Settings.AboveGround || Body == null ? s.Height : s.KeelAt(Body) - capi.World.SeaLevel, "0"), L(Settings.AboveGround || Body == null ? "unit-agl" : "unit-msl"), s.Climb.ToString("+0.0;-0.0;0.0")));
            return text + rotors + "\n" + (s.MostLift < s.Weight ? L("hud-heavy", Num(s.Weight), Num(s.MostLift), Num(s.Outside, "0"))
                : L("hud-air", Num(s.Weight), Num(s.Lift), Num(s.Celsius, "0"), Num(Settings.AboveGround || Body == null ? s.Height : s.KeelAt(Body) - capi.World.SeaLevel, "0"), s.Climb.ToString("+0.0;-0.0;0.0"), L(Settings.AboveGround || Body == null ? "unit-agl" : "unit-msl"), Num(Highest(s), "0"), L("unit-msl"), Num(s.Outside, "0"), Num(s.MostLift)));
        }

        /// <summary>How far above the sea the balloon can just carry the ship when it is as hot as it gets. Up there the air is thinner. Rounded to ten blocks, since the weather has a say in it too.</summary>
        double Highest(HelmStatus s) => Body == null || s.Weight <= 0 ? 0 : Math.Round(Math.Max(0, s.KeelAt(Body) - capi.World.SeaLevel + AtlasCore.Physics.Air.Climbs(s.MostLift / s.Weight, s.Outside, 120, Body.Position.Y, capi.World.BlockAccessor.MapSizeY, s.Warmer)) / 10) * 10;

        string Keys(HelmStatus s) => s.IsHelicopter
            ? Together(L("hud-keys-heli", Name("jump"), Name("sneak"), Name("walkforward"), Name("walkbackward"), "Q", "E", Name("walkleft"), Name("walkright"), Name("toolmodeselect")))
            : Together(L(s.CanFly ? "hud-keys-air" : s.CanDive ? "hud-keys-sub" : "hud-keys", Name("walkleft"), Name("walkright"), Name("walkforward"), Name("walkbackward"), Name("jump"), Name("sneak"), L(s.HasEngine ? "engine-power" : "sail-power"), Name("toolmodeselect")));
        /// <summary>Where the line is too long for the screen it breaks between two keys, not within one.</summary>
        static string Together(string line) => string.Join("\u00a0\u00a0\u00a0·   ", line.Split("   ·   ").Select(part => part.Replace(' ', '\u00a0')));

        internal static string RudderText(double share)
        {
            double d = Math.Round(share * Ship.RudderMost * GameMath.RAD2DEG);
            return d == 0 ? L("rudder-middle") : L(d > 0 ? "rudder-port" : "rudder-starboard", Math.Abs(d));
        }

        public string HudText => hud?.Shown ?? "";
        public HelmStatus Status => status;
        /// <summary>The weather on her way, from what the helm has read since somebody stands there.</summary>
        public Outlook Outlook { get; } = new();
        public GaugeBoard Board => board;
        public HelmWindow Window => window;
        public DestinationDialog Destinations => destinations;
        public HelmSettings Settings => settings;
        internal void Save() => capi.StoreModConfig(settings, SettingsFile);
        internal ISubGridBody Body => Guid.TryParse(status.Ship, out var id) ? atlas.GetBody(id) : null;

        // ------------------------------------------------------------ hands on the controls

        /// <summary>
        /// A control that stays where it is left. A tap moves it one step, holding the key moves it on slowly, and in the middle it stops for a moment
        /// so that you can find it without looking.
        /// </summary>
        struct Lever
        {
            const double Wait = .3;
            public double At; int way; double held;
            public bool Move(int dir, double dt, double step, double sweep, double least)
            {
                if (dir == 0) { way = 0; return false; }
                double was = At;
                if (dir != way)
                {
                    (way, held) = (dir, 0);
                    double k = At / step;
                    At = (dir > 0 ? Math.Floor(k + .01) + 1 : Math.Ceiling(k - .01) - 1) * step;
                }
                else if ((held += dt) > Wait) At += dir * sweep * dt;
                At = GameMath.Clamp(At, least, 1);
                if (was * At < 0 || was != 0 && Math.Abs(At) < 1e-6) { At = 0; held = -.1; }
                return At != was;
            }
        }

        internal void Send(HelmInput m) { m.Climb = climb; m.Row = row; m.Back = back; m.CyclicPitch = heliPitch; m.CyclicRoll = heliRoll; m.Pedal = heliPedal; net.SendPacket(m); }
        internal void Order(SetOut m) { m.ShipId = status.Ship; net.SendPacket(m); }
        internal static string Called(string name) => string.IsNullOrEmpty(name) ? L("berth-nameless") : name;
        static string VoyageLine(HelmStatus s) => s.VoyageTo == null ? L("hud-voyage-on", Num(s.VoyageLeft, "0")) : L("hud-voyage", s.VoyageTo, Num(s.VoyageLeft, "0"));          // another mod may have sent her
        internal void Amidships() { wheel.At = 0; Send(new HelmInput { SetRudder = true }); }

        void Tick(float dt)
        {
            if (hud == null) return;
            bool dials = status.HasBoard && settings.Gauges < 2 && Body != null;
            board.Want(status.Steering && dials || status.Watching && dials);
            if (status.Steering)
            {
                if (!atHelm) { atHelm = true; wheel = new Lever { At = status.Rudder }; valve = new Lever { At = status.Throttle }; Tell(); }
                // What the clockwork moved is where the hand finds it.
                if (status.Voyaging || (status.On & (Holds.Heading | Holds.Place)) != 0) wheel.At = status.Rudder;
                if (status.Voyaging || (status.On & (Holds.Speed | Holds.Place)) != 0) valve.At = status.Throttle;
                var m = new HelmInput();
                bool left = Held("walkleft"), right = Held("walkright"), up = Held("walkforward"), down = Held("walkbackward");
                bool changed;
                if (status.IsHelicopter)
                {
                    bool rollL = capi.Input.KeyboardKeyState[(int)GlKeys.Q], rollR = capi.Input.KeyboardKeyState[(int)GlKeys.E];
                    bool ctrl = capi.Input.KeyboardKeyState[(int)GlKeys.ControlLeft] || capi.Input.KeyboardKeyState[(int)GlKeys.ControlRight];
                    float cp = (up ? 1f : 0f) - (down ? 1f : 0f);
                    float cr = (rollR ? 1f : 0f) - (rollL ? 1f : 0f);
                    float pd = (left ? 1f : 0f) - (right ? 1f : 0f);
                    int c = (Held("jump") ? 1 : 0) - (Held("sneak") ? 1 : 0);
                    bool trimNow = ctrl && status.HeliManual && (cp != 0 || cr != 0);
                    m.CaptureTrim = trimNow && !wasTrim;
                    changed = cp != heliPitch || cr != heliRoll || pd != heliPedal || c != climb || m.CaptureTrim;
                    (heliPitch, heliRoll, heliPedal, climb, row, back, wasUp, wasDown, wasTrim) = (cp, cr, pd, c, 0, false, up, down, trimNow);
                }
                else
                {
                    if (left && right) { m.SetRudder = wheel.At != 0 || (status.On & (Holds.Heading | Holds.Place)) != 0; wheel.At = 0; wheel.Move(0, dt, 1, 1, -1); }
                    else m.SetRudder = wheel.Move((left ? 1 : 0) - (right ? 1 : 0), dt, 5 * GameMath.DEG2RAD / Ship.RudderMost, .5, -1);
                    m.Rudder = (float)wheel.At;
                    bool b = false;
                    if (status.HasEngine)
                    {
                        m.SetSteam = valve.Move((up ? 1 : 0) - (down ? 1 : 0), dt, .05, .25, -.5);
                        m.Steam = (float)valve.At;
                    }
                    else
                    {
                        m.Sail = up && !wasUp ? 1 : down && !wasDown ? -1 : 0;
                        // Without an engine the last press back, with the sails already furled, puts out the oars.
                        b = down && (back || !wasDown && status.Sails < 0.01);
                        if (b && !back) m.Sail = 0;
                    }
                    int c = !(status.CanFly || status.CanDive) ? 0 : (Held("jump") ? 1 : 0) - (Held("sneak") ? 1 : 0), r = (left ? 1 : 0) - (right ? 1 : 0);
                    changed = m.SetRudder || m.SetSteam || m.Sail != 0 || b != back || c != climb || r != row;
                    (back, climb, row, wasUp, wasDown, heliPitch, heliRoll, heliPedal, wasTrim) = (b, c, r, up, down, 0, 0, 0, false);
                }
                if (changed) Send(m);
                string alarmLine = "";
                if (!dials && status.AlarmLevel > 0 && !string.IsNullOrEmpty(status.AlarmText))
                {
                    string bodyText = status.AlarmSilenced ? L("alarm-muted-tag", status.AlarmText) : status.AlarmText;
                    string prefixKey = status.AlarmLevel >= 3 ? "alarm-prefix-danger" : status.AlarmLevel == 2 ? "alarm-prefix-caution" : "alarm-prefix-notice";
                    alarmLine = L(prefixKey, bodyText) + "\n";
                }
                string navDrop = status.HasReceiver && status.NavState >= (int)BeaconSignalState.Unpowered ? NavLine(status) + "\n" : "";
                hud.Show(dials ? navDrop + (status.Voyaging ? VoyageLine(status) + "\n" : status.Berthed ? L("hud-berthed") + "\n" : status.Anchored ? L("hud-anchored") + "\n" : "") + Keys(status) : alarmLine + Dials(), dials, dials ? board.Takes : 0);
                return;
            }
            atHelm = back = wasTrim = false;
            climb = row = 0;
            heliPitch = heliRoll = heliPedal = 0;
            if (window.IsOpened()) window.TryClose();
            if (destinations.IsOpened()) destinations.TryClose();
            if (draftStatus.Driving)
            {
                bool up = Held("walkforward"), down = Held("walkbackward"), left = Held("walkleft"), right = Held("walkright"), brake = Held("sneak");
                int paceStep = up && !wasDraftUp ? 1 : down && !wasDraftDown ? -1 : 0;
                int steer = (left ? 1 : 0) - (right ? 1 : 0);
                bool toggleBrake = brake && !wasDraftBrake;
                if (paceStep != 0 || steer != draftSteer || toggleBrake)
                    net.SendPacket(new DraftInput { PaceStep = paceStep, SteerDir = steer, ToggleBrake = toggleBrake });
                (wasDraftUp, wasDraftDown, wasDraftBrake, draftSteer) = (up, down, brake, steer);
                string keys = Together(L("hud-keys-draft", Name("walkforward"), Name("walkbackward"), Name("walkleft"), Name("walkright"), Name("sneak")));
                string paceName = L("draft-pace-" + GameMath.Clamp(draftStatus.Pace, 0, 3));
                string line = L("hud-draft", paceName, draftStatus.TeamCount, Num(draftStatus.MinStamina * 100, "0"), Num(draftStatus.Speed), Num(draftStatus.PullKg, "0"));
                if (draftStatus.Braked) line += "   ·   " + L("hud-draft-braked");
                if (draftStatus.BlockedGap) line += "   ·   " + L("hud-draft-gap");
                hud.Show(keys + "\n" + line, false, 0);
                return;
            }
            wasDraftUp = wasDraftDown = wasDraftBrake = false;
            draftSteer = 0;
            string hint = Aimed() is { } hit ? Lang.GetIfExists("horizonshulls:aboard-" + hit.Code.Substring(14).Split('-')[0]) ?? "" : canvas?.Hint ?? "";
            if (!ShipYard.RopeWerksActive(capi))
            {
                if (atlas.Climbing != null) hint = L("ladder-hint-climbing");
                else if (string.IsNullOrEmpty(hint) && AimedShipLadder() != null) hint = L("ladder-hint-grab");
            }
            hud.Show(hint, false, 0);
        }

        /// <summary>One line at the very first helm: where to find what the keys and dials do. It never comes back.</summary>
        void Tell()
        {
            if (settings.Told) return;
            settings.Told = true;
            Save();
            capi.TriggerIngameDiscovery(this, "horizonshulls-helm", L("first-helm", Name("toolmodeselect"), Name("handbook")));
        }

        public static string NavLine(HelmStatus s)
        {
            if (s == null || !s.HasReceiver || s.NavState == (int)BeaconSignalState.None) return "";
            string name = string.IsNullOrEmpty(s.NavName) ? "Beacon" : s.NavName;
            return (BeaconSignalState)s.NavState switch
            {
                BeaconSignalState.Locked when !s.NavVorMode => L("hud-nav-simple", name, Num(Math.Round(s.NavBearing) % 360, "0"), Num(s.NavDistance, "0")),
                BeaconSignalState.Locked => L("hud-nav-vor", name, Num(Math.Round(s.NavCourse) % 360, "0"), s.NavToFrom > 0 ? L("nav-to") : s.NavToFrom < 0 ? L("nav-from") : "--", Num(s.NavDistance, "0")),
                BeaconSignalState.Unpowered => L("nav-lost-unpowered", name),
                BeaconSignalState.OutOfRange => L("nav-lost-range", name),
                BeaconSignalState.Private => string.IsNullOrEmpty(s.NavName) ? L("nav-lost-private-anon") : L("nav-lost-private", name),
                BeaconSignalState.Removed => L("nav-lost-removed", name),
                _ => ""
            };
        }
    }

    public sealed class ShipHud : HudElement
    {
        string shown = "";
        bool low;
        double wide = 900;
        public ShipHud(ICoreClientAPI capi) : base(capi) => Build();
        void Build()
        {
            var text = ElementBounds.Fixed(0, 0, wide, 96);
            var box = ElementBounds.Fixed(EnumDialogArea.CenterBottom, 0, low && wide > 800 ? -92 : -148, wide, 96);
            SingleComposer?.Dispose();
            SingleComposer = capi.Gui.CreateCompo("horizonshulls-hud", box)
                .AddDynamicText("", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center).WithStroke(new double[] { 0, 0, 0, 0.8 }, 2), text, "line").Compose();
        }
        public override bool Focusable => false;
        public override bool ShouldReceiveKeyboardEvents() => false;
        public override bool ShouldReceiveMouseEvents() => false;
        public void Show(string s, bool down, double taken)
        {
            double room = GameMath.Clamp(capi.Render.FrameWidth / RuntimeEnv.GUIScale - 2 * taken - 20, 300, 900);
            if (s == shown && down == low && Math.Abs(room - wide) < 1) return;
            if (down != low || Math.Abs(room - wide) >= 1) { (low, wide) = (down, room); Build(); }
            shown = s;
            SingleComposer.GetDynamicText("line").SetNewText(s);
            if (s == "") TryClose(); else if (!IsOpened()) TryOpen(false);
        }
        public string Shown => shown;
    }
}
