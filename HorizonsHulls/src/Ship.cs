using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Physics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>
    /// The machinery of a ship. It never sets a speed or a height: engines turn shafts, propellers push air, burners heat the air in the bag, sails and rudders
    /// deflect the wind, an anchor pulls on its rope. Weight, lift, buoyancy and drag are Atlas Core's. What the ship then does follows from all of them together.
    /// </summary>
    public sealed partial class Ship
    {
        /// <summary>On a balloon that is a body of its own and carries a ship on ropes.</summary>
        public const string BalloonTag = "horizonshulls.balloon";
        /// <summary>On a balloon: how many blocks along, up and across from the capstan it was built.</summary>
        public const string OverTag = "horizonshulls.over";
        public const string BowTag = "horizonshulls.bow", FlyingTag = "horizonshulls.flying", AnchorTag = "horizonshulls.anchor", SetTag = "horizonshulls.set", BerthTag = "horizonshulls.berth", VoyageTag = "horizonshulls.voyage", NavTag = "horizonshulls.nav";
        const double G = 9.81;
        const double EnginePower = 112e3, EngineTorque = 1200, Flywheel = 8, Fastest = 115;      // the steam engine that flew an aeroplane in 1933: 150 horsepower, 218 kg with boiler and condensers, some 250 with water and pumps. Up to a thousand turns a minute
        const double Opening = .05;                                                  // the flap at the top of the bag lets a twentieth of the hot air out every second
        const double BurnerPower = 3e6;                                              // like a real balloon burner with both valves open
        const double PropellerSize = 3, PropellerInertia = 26;
        const double RudderArea = 3.6, SailArea = 18;
        /// <summary>The middle of each third of a rudder, over the floor of its block.</summary>
        static readonly double[] Blade = { -.4, .5, 1.4 };
        /// <summary>Hard over: 35 degrees.</summary>
        public const double RudderMost = 35 * Math.PI / 180;

        public readonly ISubGridBody Body;
        public readonly BlockFacing Bow;
        public string Helmsman;
        public BlockPos Helm;

        // What the helmsman set. It stays set, whoever leaves the helm.
        public double Steer;                    // where the wheel stands: 1 hard to port, -1 hard to starboard
        public double Trim;                     // climbs or sinks steadily, blocks a second
        // What the helmsman does as long as a key is held.
        public int Row;                         // 1 port, -1 starboard: turns a boat that lies still
        public int Climb;                       // 1 up, -1 down
        public bool Back;                       // the crew pushes the ship backwards with long oars
        public double Throttle;                 // -0.5 to 1

        // What it is doing.
        public bool Flying { get; private set; }
        public bool TooHeavy { get; private set; }
        public double Speed, Thrust, Flame, Vent, Rudder, WindAlong, WindSpeed;
        bool easy;          // the altitude she holds is the one she was carried on to when the climb key was let go: she comes to it gently, or she would overshoot it and fall back
        double steam, hold = double.NaN, bias, landing, brace, capstan, lastClimb, felt, resist, unsaved, clock, wheelSpin;
        int asked;
        string set = "";
        public readonly Steersman Man;
        public readonly Voyage Trip;
        public readonly ShipAlarm Alarm;
        readonly Dictionary<string, (double Speed, double Angle)> shafts = new();
        (Vec3d At, double Rope)? anchor;

        // What it is made of.
        long version = -1;
        public Shafts Drive { get; private set; } = new();
        List<BlockPos> burners = new(), rudders = new(), beaconCells = new();
        List<(BlockPos At, double Share)> sails = new();
        BlockPos capstanAt, helmCell, alarmCell, receiverCell;
        public Guid NavBeaconId { get; private set; }
        public bool NavVorMode { get; private set; }
        public double NavCourseDeg { get; private set; }
        public string NavLastName { get; internal set; } = "";
        public bool NavLastPublic { get; internal set; } = true;
        public string NavLastOwnerUid { get; internal set; } = "";
        public List<int> NavLastGroupUids { get; } = new();
        public bool HasReceiver => receiverCell != null;
        public BlockPos ReceiverCell => receiverCell;
        public IReadOnlyList<BlockPos> BeaconCells => beaconCells;
        double length = 10, hullWidth = 5, topRelKeel = 4;
        int low;
        /// <summary>From the middle of its weight down to its lowest plank.</summary>
        public double Keel => Body.LocalCenterOfMass.Y - low;
        public double Low => low;
        public double HullHalfLength => length * 0.5;
        public double HullHalfWidth => hullWidth * 0.5;
        public double HullHalfSpan => Math.Max(length, hullWidth) * 0.5;
        public double TopRelKeel => topRelKeel;
        /// <summary>Local deck walking height (feet Y of capstan/helm).</summary>
        public int DeckY => (capstanAt ?? helmCell)?.Y ?? (low + 1);
        public bool Berthed => Trip.ActiveBerth;
        /// <summary>Maximum holding force of one iron-and-stone capstan anchor (2,000 kN ~ 200 t pull).</summary>
        public const double CapstanHoldNewtons = 2_000_000;
        /// <summary>True when wind or thrust exceeds what this ship's single capstan anchor can hold.</summary>
        public bool AnchorDragging { get; private set; }
        double anchorDragTime;
        internal double HoldHeight { get => hold; set { hold = heliAltHold = value; easy = false; } }          // a helicopter keeps its own
        internal void EnsureFlying() { if (!Flying) SetFlying(true); }
        internal void PrepareZeroJoltRelease() { hold = Body.Position.Y - Keel; easy = false; landing = bias = felt = 0; lastClimb = 0; asked = 0; eased = 0; }

        // ------------------------------------------------------------ what carries it

        readonly IAtlasPhysicsApi atlas;
        List<ISubGridBody> balloons = new();
        double lookUp;
        /// <summary>The balloons that hang above it on ropes. They are bodies of their own.</summary>
        public IReadOnlyList<ISubGridBody> Balloons => balloons;
        /// <summary>Every bag of hot air that carries it, sewn into the ship or on ropes.</summary>
        public List<IGasBag> Bags { get; private set; } = new();
        /// <summary>What the hot air has to carry: the ship and the cloth of its balloons.</summary>
        public double Mass { get; private set; }

        /// <summary>Follows the ropes up: a balloon tied to the ship, or to a balloon that is.</summary>
        void LookUp(double dt)
        {
            if ((lookUp -= dt) <= 0)
            {
                lookUp = .25;
                var found = new List<ISubGridBody>(); var near = new Queue<Guid>(); near.Enqueue(Body.Id); var ropes = atlas.Ropes;
                while (near.TryDequeue(out var from))
                    foreach (var r in ropes)
                    {
                        if (r.A.Tie != RopeTie.Body || r.B.Tie != RopeTie.Body) continue;
                        var other = r.A.BodyId == from ? r.B.BodyId : r.B.BodyId == from ? r.A.BodyId : Guid.Empty;
                        if (other == Guid.Empty || other == Body.Id || found.Exists(b => b.Id == other) || atlas.GetBody(other) is not { } b || b.Bags.Count == 0 || b.Tags.ContainsKey(BowTag)) continue;
                        found.Add(b); near.Enqueue(other);
                    }
                balloons = found;
            }
            var bags = new List<IGasBag>(HotAir.Of(Body)); double mass = Body.Mass;
            foreach (var b in balloons) { bags.AddRange(HotAir.Of(b)); mass += b.Mass; }
            foreach (var (kg, _) in atlas.RidersOn(Body.Id)) mass += kg;
            (Bags, Mass) = (bags, mass);
        }

        public Ship(ISubGridBody body, BlockFacing bow, IAtlasPhysicsApi atlas, ICoreServerAPI api = null)
        {
            (Body, Bow, this.atlas, this.api) = (body, bow, atlas, api);
            LookUp(1);
            Flying = body.Tags.ContainsKey(FlyingTag);
            if (body.Tags.TryGetValue(AnchorTag, out var a) && a.Split(';') is { Length: 4 } n)
            {
                double N(int i) => double.Parse(n[i], CultureInfo.InvariantCulture);
                anchor = (new Vec3d(N(0), N(1), N(2)), N(3));
            }
            Man = new Steersman(this);
            Trip = new Voyage(this);
            Alarm = new ShipAlarm(this);
            Look(); version = -1;          // wings are measured from the live blocks, which only the first step can reach
            if (body.Tags.TryGetValue(SetTag, out set)) Recall(set);
            if (body.Tags.TryGetValue(TurnsTag, out var turned)) RecallTurns(turned);
            if (body.Tags.TryGetValue(BerthTag, out var br)) Trip.RestoreBerthTag(br);
            if (body.Tags.TryGetValue(VoyageTag, out var vg)) Trip.RestoreVoyageTag(vg);
            if (!Trip.Running && !(Trip.ActiveBerth && !Trip.Clamped) && body.Tags.ContainsKey("atlas.keepChunks")) body.SetTag("atlas.keepChunks", null);
            if (body.Tags.TryGetValue(NavTag, out var nv)) RestoreNavTag(nv);
            if (body.Tags.TryGetValue(WearTag, out var wr)) RestoreWearTag(wr);
            RestoreHeliTags();
            if (Trip.ActiveBerth && Flying) PrepareZeroJoltRelease();
        }

        public void SetNav(Guid beaconId, bool vorMode, double courseDeg, string lastName = null, bool? lastPublic = null, string lastOwnerUid = null, IReadOnlyCollection<int> lastGroups = null)
        {
            NavBeaconId = beaconId;
            NavVorMode = vorMode;
            NavCourseDeg = double.IsFinite(courseDeg) ? GameMath.Mod(courseDeg, 360.0) : 0.0;
            if (beaconId == Guid.Empty)
            {
                NavLastName = "";
                NavLastPublic = true;
                NavLastOwnerUid = "";
                NavLastGroupUids.Clear();
            }
            else
            {
                if (lastName != null) NavLastName = lastName;
                if (lastPublic.HasValue) NavLastPublic = lastPublic.Value;
                if (lastOwnerUid != null) NavLastOwnerUid = lastOwnerUid;
                if (lastGroups != null)
                {
                    NavLastGroupUids.Clear();
                    foreach (int g in lastGroups) if (g != 0 && !NavLastGroupUids.Contains(g)) NavLastGroupUids.Add(g);
                }
            }
            if (beaconId == Guid.Empty && !vorMode && NavCourseDeg == 0)
                Body.SetTag(NavTag, null);
            else
            {
                string gstr = NavLastGroupUids.Count == 0 ? "" : string.Join(",", NavLastGroupUids);
                string ownerClean = (NavLastOwnerUid ?? "").Replace(";", "");
                string nameClean = (NavLastName ?? "").Replace(";", "");
                Body.SetTag(NavTag, string.Create(CultureInfo.InvariantCulture, $"{(beaconId == Guid.Empty ? "" : beaconId.ToString("N"))};{(vorMode ? 1 : 0)};{NavCourseDeg:0.#};{nameClean};{(NavLastPublic ? 1 : 0)};{ownerClean};{gstr}"));
            }
        }

        internal void UpdateNavCache(string name, bool isPublic, string ownerUid, IReadOnlyCollection<int> groupUids)
        {
            NavLastName = name ?? "";
            NavLastPublic = isPublic;
            NavLastOwnerUid = ownerUid ?? "";
            NavLastGroupUids.Clear();
            if (groupUids != null)
                foreach (int g in groupUids) if (g != 0 && !NavLastGroupUids.Contains(g)) NavLastGroupUids.Add(g);
        }

        void RestoreNavTag(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            var p = s.Split(';');
            if (p.Length < 3) return;
            NavBeaconId = Guid.TryParse(p[0], out var id) ? id : Guid.Empty;
            NavVorMode = p[1] == "1";
            NavCourseDeg = double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double c) && double.IsFinite(c) ? GameMath.Mod(c, 360.0) : 0.0;
            if (p.Length >= 4) NavLastName = p[3] ?? "";
            if (p.Length >= 5) NavLastPublic = p[4] != "0";
            if (p.Length >= 6) NavLastOwnerUid = p[5] ?? "";
            NavLastGroupUids.Clear();
            if (p.Length >= 7 && !string.IsNullOrEmpty(p[6]))
            {
                foreach (string part in p[6].Split(','))
                    if (int.TryParse(part, out int gid) && gid != 0 && !NavLastGroupUids.Contains(gid)) NavLastGroupUids.Add(gid);
            }
        }

        /// <summary>Rudder, steam and holds survive a restart: the ship flies on as it was set.</summary>
        void Recall(string s)
        {
            var n = s.Split(';').Select(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : double.NaN).ToArray();
            if (n.Length < 8) return;
            double? Maybe(double d) => double.IsFinite(d) ? d : null;
            double Safe(double d, double lo, double hi) => double.IsFinite(d) ? GameMath.Clamp(d, lo, hi) : 0;
            (Steer, Throttle, Trim, hold) = (Safe(n[0], -1, 1), Safe(n[1], -.5, 1), Safe(n[2], -1.5, 1.5), double.IsFinite(n[3]) ? n[3] : double.NaN);
            if (n.Length >= 9) Flaps = Safe(n[8], 0, 1);
            if (n.Length >= 10 && double.IsFinite(n[9])) { holdDepth = Math.Max(0, n[9]); Submerged = true; }
            Rudder = Steer * RudderMost;
            (Man.Heading, Man.Speed) = (Maybe(n[4]), Maybe(n[5]));
            if (double.IsFinite(n[6]) && double.IsFinite(n[7])) Man.Place = new Vec3d(n[6], 0, n[7]);
        }

        void Remember(double dt)
        {
            if ((unsaved += dt) < 2) return;
            unsaved = 0;
            if (HasBallast) FlushTankNbt();
            RememberTurns();
            var now = string.Join(";", new[] { Man.On.HasFlag(Holds.Heading) || Man.Place != null ? 0 : Steer, Man.Place != null ? 0 : Man.Speed != null ? Math.Round(Throttle, 1) : Throttle, Trim, hold, Man.Heading ?? double.NaN, Man.Speed ?? double.NaN, Man.Place?.X ?? double.NaN, Man.Place?.Z ?? double.NaN, Flaps, holdDepth }
                .Select(d => d.ToString("0.###", CultureInfo.InvariantCulture)));
            if (now == set) return;
            set = now;
            Body.SetTag(SetTag, now);
        }

        /// <summary>How fast each shaft turns, so that a helicopter in the air goes on flying after a restart and does not drop until her rotor is up to speed. Written down again only when it has changed by a twentieth of the most.</summary>
        void RememberTurns()
        {
            if (shafts.Count == 0 && turnsSaved.Count == 0) return;
            if (shafts.Count > Drive.All.Count) foreach (string gone in shafts.Keys.Where(k => Drive.All.All(s => s.Key != k)).ToList()) shafts.Remove(gone);          // a shaft that was taken out does not turn on
            bool same = shafts.Count == turnsSaved.Count; if (same) foreach (var (k, s) in shafts) if (!turnsSaved.TryGetValue(k, out double was) || Math.Abs(was - s.Speed) > Fastest / 20 || was != 0 && s.Speed == 0) { same = false; break; }
            if (same) return;
            turnsSaved.Clear(); foreach (var (k, s) in shafts) turnsSaved[k] = s.Speed;
            Body.SetTag(TurnsTag, shafts.Values.All(s => s.Speed == 0) ? null : string.Join(";", shafts.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Key}={s.Value.Speed:0.#}"))));
        }
        void RecallTurns(string s)
        {
            foreach (string part in s.Split(';'))
            {
                int at = part.LastIndexOf('='); if (at < 1 || !double.TryParse(part.AsSpan(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double w) || !double.IsFinite(w)) continue;
                shafts[part[..at]] = (GameMath.Clamp(w, -Fastest, Fastest), 0); turnsSaved[part[..at]] = w;
            }
        }
        readonly Dictionary<string, double> turnsSaved = new();
        public const string TurnsTag = "horizonshulls.turns";

        public static double Wrap(double a) => GameMath.Mod(a + Math.PI, GameMath.TWOPI) - Math.PI;

        public static Ship From(ISubGridBody body, IAtlasPhysicsApi atlas, ICoreServerAPI api = null) =>
            body.Tags.TryGetValue(BowTag, out var code) && BlockFacing.FromCode(code) is { } bow ? new Ship(body, bow, atlas, api) : null;

        public bool HasEngine => Drive.All.Any(s => s.Propellers.Count > 0 || s.Rotors.Any(r => r.Side.IsHorizontal && !s.TailHubs.Contains(r.At)));
        public bool HasRudder => rudders.Count > 0;
        public bool HasSails => sails.Count > 0;
        public double Canvas => sails.Count == 0 ? 0 : sails.Average(s => s.Share);
        /// <summary>It has a balloon and something to heat it with.</summary>
        public bool Balloon => burners.Count > 0 && Bags.Count > 0;
        public bool CanFly => Balloon || HasRotors || HasWings;
        public bool Anchored => anchor != null;
        /// <summary>Length of the anchor rope that is out, in blocks.</summary>
        public double AnchorRope => anchor?.Rope ?? 0;
        public double Lift => Bags.Sum(b => b.LiftKg);
        /// <summary>What a push has to get going: the ship, its balloons and all the air in and around them.</summary>
        public double Moves { get { double kg = Body.Moves; foreach (var b in balloons) kg += b.Moves; return kg; } }
        /// <summary>What its propellers and horizontal rotors push with when the ship stands still and the valve is wide open, in newtons.</summary>
        public double MostThrust
        {
            get
            {
                double f = 0, D = PropellerSize, rho = Body.SubmergedBlocks > 0 && !Flying ? 1000 : Body.AirDensity;
                foreach (var s in Drive.All)
                {
                    if (s.Engines.Count == 0) continue;
                    if (s.Propellers.Count > 0)
                    {
                        double n = Math.Min(Fastest / GameMath.TWOPI, Math.Pow(s.Engines.Count * EnginePower / (s.Propellers.Count * .085 * rho * Math.Pow(D, 5)), 1 / 3.0));
                        f += s.Propellers.Count * .13 * rho * n * n * Math.Pow(D, 4);
                    }
                    else if (api != null && !s.Lifts && s.Rotors.Any(r => r.Side.IsHorizontal))
                    {
                        var set = s.Rotors.Where(r => r.Side.IsHorizontal).Select(r => (Shape: Hub(r.At).Hub?.Shape, r.Hand)).Where(r => r.Shape is { Radius: > 0 }).ToList();
                        if (set.Count == 0) continue;
                        double lo = 0, hi = Fastest;
                        for (int i = 0; i < 20; i++)
                        {
                            double w = (lo + hi) * 0.5;
                            double takes = set.Sum(r => r.Shape.At(w * r.Hand, 0, 0, Body.AirDensity).Torque * r.Hand);
                            double gives = s.Paces.Sum(p => p * Math.Min(EngineTorque, EnginePower / Math.Max(1, w * p))) - 12 - 6 * s.Gears;
                            if (takes < gives) lo = w; else hi = w;
                        }
                        foreach (var r in set) f += Math.Abs(r.Shape.At(lo * r.Hand, 0, 0, Body.AirDensity).Thrust);
                    }
                }
                return f;
            }
        }
        /// <summary>How fast the rudders, hard over, can change the turn right now, in radians a second each second.</summary>
        public double TurnPower => RudderBite * RudderFlow * RudderFlow;
        /// <summary>The same in a stream of one block a second.</summary>
        internal double RudderBite { get { double part = Body.SubmergedBlocks > 0 && !Flying ? 1000.0 / Blade.Length : Body.AirDensity; return .5 * part * RudderArea * 1.2 * RudderArms / Math.Max(1, YawInertia); } }
        /// <summary>What turns her with the rudder also pushes her aside, by so many blocks a second each second for every radian a second each second.</summary>
        internal double RudderShove => rudders.Count == 0 ? 0 : YawInertia * rudders.Count / Math.Max(1, RudderArms * Moves);
        double RudderArms { get { double arm = 0; foreach (var p in rudders) { double dx = p.X + .5 - Body.LocalCenterOfMass.X, dz = p.Z + .5 - Body.LocalCenterOfMass.Z; arm += Math.Abs(dx * Bow.Normali.X + dz * Bow.Normali.Z); } return arm; } }
        double YawInertia { get { double turns = Body.Inertia.Y; foreach (var b in balloons) turns += b.Inertia.Y; return turns; } }
        /// <summary>
        /// How she swings under her balloon when she nods: the square of the turns in a second, in radians, and how many degrees a push of one newton for each kilogram that moves leans her back. Her weight hangs under the middle of the
        /// lift and draws her upright, and all that moves has to turn along: a small ship swings once in 22 seconds, the largest once in 70. A steersman who reckons with the wrong time pushes her when he means to calm her.
        /// Balloons on ropes are bodies of their own, and there the numbers of the robot's ship have to do.
        /// </summary>
        internal (double Swings, double Leans) Rocking
        {
            get
            {
                double all = 0, middle = 0, screws = 0; int n = 0; if (balloons.Count == 0) foreach (var b in Bags) { all += b.Volume; middle += b.Volume * b.LocalCentre.Y; }
                foreach (var shaft in Drive.All)
                {
                    foreach (var p in shaft.Propellers) { screws += p.At.Y + .5; n++; }
                    foreach (var r in shaft.Rotors) if (r.Side.IsHorizontal && !shaft.TailHubs.Contains(r.At)) { screws += r.At.Y + .5; n++; }
                }
                if (all < 1 || n == 0) return (.0824, GameMath.RAD2DEG / 9.81 * Moves / Math.Max(1, Mass));
                double upright = Mass * 9.81 * Math.Max(.5, middle / all - Body.WeightAt.Y), turns = Math.Max(1, Bow.Axis == EnumAxis.X ? Body.Inertia.Z : Body.Inertia.X);
                return (GameMath.Clamp(upright / turns, .002, .4), GameMath.Clamp(.78 * GameMath.RAD2DEG * Moves * (Body.LocalCenterOfMass.Y - screws / n) / upright, -600, 600));
            }
        }
        /// <summary>How fast her bow comes up, in radians a second.</summary>
        internal double Nodding { get { var side = Body.DirectionToWorld(new Vec3d(-Bow.Normali.Z, 0, Bow.Normali.X)); var w = Body.AngularVelocity; return w.X * side.X + w.Y * side.Y + w.Z * side.Z; } }
        public double MostLift => Bags.Sum(b => b.MostLiftKg);
        /// <summary>How much warmer than the air around the burners can keep the balloon.</summary>
        public double Warmer => Bags.Count == 0 ? 0 : BurnerPower * burners.Count / Math.Max(1, Bags.Sum(b => b.LossPerDegree));
        public double Celsius => Bags.Count == 0 ? Body.OutsideCelsius : Bags.Max(b => double.IsNaN(b.Celsius) ? 0 : b.Celsius);
        internal Vec3d AllDrag { get { var d = Body.Drag; foreach (var b in balloons) d = d + b.Drag; return d; } }
        public double Drag { get { var f = Forward; var d = AllDrag; return -(d.X * f.X + d.Y * f.Y + d.Z * f.Z) + WingDrag; } }
        public double ShaftSpeed => shafts.Count == 0 ? 0 : shafts.Values.Max(s => Math.Abs(s.Speed));
        /// <summary>Angular speed (rad/s) at a specific block face driven by this ship's mechanical shafts, or 0 if not coupled to a spinning shaft.</summary>
        public double ShaftSpeedAt(int x, int y, int z, BlockFacing port)
        {
            if (port == null || Drive == null) return 0;
            var sh = Drive.At(x, y, z, port, out double spin);
            if (sh == null || !shafts.TryGetValue(sh.Key, out var st)) return 0;
            return Math.Abs(st.Speed * spin);
        }
        public Vec3d Forward => Body.DirectionToWorld(new Vec3d(Bow.Normali.X, 0, Bow.Normali.Z));
        /// <summary>Where the bow points, in radians towards port from east.</summary>
        public double Bearing { get { var f = Forward; return Math.Atan2(-f.Z, f.X); } }
        /// <summary>
        /// How fast it turns about its own mast, in radians a second towards port. With the nose up a ship that only rolls would seem to turn as well, and a helmsman who answers that with the rudder rolls it more and more.
        /// </summary>
        public double Turning { get { var up = Body.DirectionToWorld(new Vec3d(0, 1, 0)); var w = Body.AngularVelocity; return w.X * up.X + w.Y * up.Y + w.Z * up.Z; } }
        /// <summary>What all its engines together can turn, in newton metres.</summary>
        public double EnginePull { get { int n = 0; foreach (var s in Drive.All) n += s.Engines.Count; return n * EngineTorque; } }
        /// <summary>Speed through the air. With the wind behind it a ship covers more ground than this.</summary>
        public double Airspeed { get { var f = Forward; var v = Body.LinearVelocity - Body.Wind; return v.X * f.X + v.Y * f.Y + v.Z * f.Z; } }
        /// <summary>How fast air or water streams past the rudder towards the stern. Below nothing it comes from behind, and the rudder works the other way round.</summary>
        public double RudderFlow { get; private set; }
        public bool HasSteersman { get; private set; }
        /// <summary>When somebody last asked at the helm where she can go.</summary>
        internal long LastAsked = -1000;
        public bool HasBoard { get; private set; }
        public bool HasAlarm => alarmCell != null;
        public Vec3d AlarmWorldPos => alarmCell != null ? Body.LocalToWorld(Middle(alarmCell)) : Body.Position;
        internal int PropulsionCount => Drive.All.Sum(s => s.Propellers.Count + s.Rotors.Count);
        /// <summary>The height it keeps, measured at the keel, or not a number while it climbs, sinks or lies still.</summary>
        public double HeldHeight => Flying ? hold : double.NaN;
        /// <summary>How warm the air in the bag has to be to carry the ship.</summary>
        public double NeedsCelsius { get { double per = Bags.Sum(b => b.LiftPerDegreeKg); return per < 1 ? 0 : Celsius + (Mass - Lift) / per; } }

        /// <summary>A hand on a control takes it back from the clockwork, and only that one. Says what it was doing.</summary>
        public Holds SetRudder(double share) { Trip.CancelVoyage(); Steer = GameMath.Clamp(share, -1, 1); return Man.Release(Holds.Heading | Holds.Place); }
        public Holds SetSteam(double share) { Trip.CancelVoyage(); if (Berthed && Math.Abs(share) > .02) Trip.Undock(); Throttle = GameMath.Clamp(share, -.5, 1); Body.Wake(); return Man.Release(Holds.Speed | Holds.Place); }

        void Look()
        {
            if (version == Body.BlocksVersion) return;
            version = Body.BlocksVersion;
            var cells = Body.GetBlockPositions();
            Drive = Shafts.Find(cells, Body.GetBlockCode, BeltsAt, Body.GetBlockEntityData);
            burners = new(); rudders = new(); sails = new(); beaconCells = new(); capstanAt = helmCell = alarmCell = receiverCell = null; HasSteersman = HasBoard = false; var roots = new List<BlockPos>(); var smooth = new HashSet<(int X, int Y, int Z)>();
            var tanks = new List<BlockPos>(); var pumps = new List<(BlockPos, BlockFacing)>();
            var slings = new List<BlockPos>(); bool foundSkids = false;
            int lo = int.MaxValue, hi = int.MinValue, alo = int.MaxValue, ahi = int.MinValue, yHi = int.MinValue;
            low = cells.Count == 0 ? 0 : cells.Min(p => p.Y);
            foreach (var p in cells)
            {
                int along = Bow.Axis == EnumAxis.X ? p.X : p.Z;
                int across = Bow.Axis == EnumAxis.X ? p.Z : p.X;
                lo = Math.Min(lo, along); hi = Math.Max(hi, along);
                alo = Math.Min(alo, across); ahi = Math.Max(ahi, across);
                if (p.Y > yHi) yHi = p.Y;
                string c = Body.GetBlockCode(p.X, p.Y, p.Z);
                if (c == null || !c.StartsWith("horizonshulls:")) continue;
                if (c.StartsWith("horizonshulls:burner")) burners.Add(p);
                else if (c.StartsWith("horizonshulls:rudder")) rudders.Add(p);
                else if (c.StartsWith("horizonshulls:sail-")) sails.Add((p, c.Contains("-full-") ? 1 : c.Contains("-half-") ? .5 : 0));
                else if (c.StartsWith("horizonshulls:capstan")) capstanAt = p;
                else if (c.StartsWith("horizonshulls:helm-")) helmCell = p;
                else if (c.StartsWith("horizonshulls:steersman")) HasSteersman = true;
                else if (c.StartsWith("horizonshulls:instruments")) HasBoard = true;
                else if (c.StartsWith("horizonshulls:alarmbell")) alarmCell = p;
                else if (c.StartsWith("horizonshulls:receiver")) receiverCell = p;
                else if (c == "horizonshulls:beacon") beaconCells.Add(p);
                else if (c.StartsWith("horizonshulls:wingroot-")) { roots.Add(p); smooth.Add((p.X, p.Y, p.Z)); }
                else if (c == "horizonshulls:ballasttank") tanks.Add(p);
                else if (c.StartsWith("horizonshulls:ballastpump-")) pumps.Add((p, BlockFacing.FromCode(c.Substring(c.LastIndexOf('-') + 1)) ?? BlockFacing.NORTH));
                else if (c.StartsWith("horizonshulls:stubwing-") || c.StartsWith("horizonshulls:nacelle-")) smooth.Add((p.X, p.Y, p.Z));
                else if (c.StartsWith("horizonshulls:skid-")) foundSkids = true;
                else if (c == "horizonshulls:slinghook") slings.Add(p);
            }
            RefreshSubmarine(tanks, pumps);
            RefreshHelicopter(slings, foundSkids);
            Wings(roots); foreach (var m in wings) foreach (var c in m.Cells) smooth.Add((m.At.X + c.X, m.At.Y + c.Y, m.At.Z + c.Z)); Body.SetOwnWind(smooth);          // wings and nacelles are smooth: the wind on them is worked out by their shape
            if (!HasSteersman) Man.Release(Holds.Heading | Holds.Speed | Holds.Place);
            BoardingLadder.Prune(Body, atlas);
            if (bagBounds.Count > 0 || bagKeep.Count > 0)
            {
                var liveBags = new HashSet<IGasBag>(Body.Bags);
                foreach (var b in balloons) foreach (var g in b.Bags) liveBags.Add(g);
                foreach (var k in bagBounds.Keys.Where(k => !liveBags.Contains(k)).ToList()) bagBounds.Remove(k);
                foreach (var k in bagKeep.Keys.Where(k => !liveBags.Contains(k)).ToList()) bagKeep.Remove(k);
            }
            length = cells.Count == 0 ? 1 : Math.Max(1, hi - lo + 1);
            hullWidth = cells.Count == 0 ? 1 : Math.Max(1, ahi - alo + 1);
            topRelKeel = cells.Count == 0 ? 2 : Math.Max(2, yHi + 1 - low);
        }

        internal void RefreshDrive() => version = -1;
        long revGearVer;
        internal void BumpRevGearSignal() => Body.SetSignal("revgear_ver", ++revGearVer);

        IEnumerable<BlockPos> BeltsAt(int x, int y, int z)
        {
            var links = BlockEntityPulley.LinksFromBytes(Body.GetBlockEntityData(x, y, z));
            for (int i = 0; i < links.Count; i++) yield return new BlockPos(x + links[i].X, y + links[i].Y, z + links[i].Z, 0);
        }

        public IEnumerable<BlockPos> Sails => sails.Select(s => s.At).ToList();
        public void SetSail(BlockPos p, string state)
        {
            string side = Body.GetBlockCode(p.X, p.Y, p.Z).Split('-')[2];
            Body.SetBlock(p.X, p.Y, p.Z, $"horizonshulls:sail-{state}-{side}");
        }

        static Vec3d Middle(BlockPos p) => new(p.X + .5, p.Y + .5, p.Z + .5);

        // ------------------------------------------------------------ one step of 25 milliseconds

        ICoreServerAPI api;
        internal ICoreServerAPI Api => api;
        public void Work(double dt, ICoreServerAPI api, System.Func<BlockPos, (bool Exists, bool Busy)> checkBerth = null)
        {
            this.api = api; rotorClock += dt; Carry(dt);
            Look();
            LookUp(dt);
            var fwd = Forward;
            var v = Body.LinearVelocity;
            Speed = v.X * fwd.X + v.Y * fwd.Y + v.Z * fwd.Z;
            WindSpeed = Body.Wind.Length();
            WindAlong = WindSpeed < .01 ? 0 : (Body.Wind.X * fwd.X + Body.Wind.Z * fwd.Z) / WindSpeed;

            Trip.StepBerth(dt, api.World.BlockAccessor);
            if (!Trip.ActiveBerth)
            {
                if (Trip.Running) Trip.StepVoyage(dt, api.World.BlockAccessor, checkBerth);
                else Man.Work(dt);
            }
            Rudder += GameMath.Clamp(Steer * RudderMost - Rudder, -1.1 * dt, 1.1 * dt);
            Heat(dt, api.World.BlockAccessor);
            Strain(dt);
            var wash = Engines(dt, api.World.BlockAccessor);
            bool resting = Body.IsSleeping && Row == 0 && !Back && Throttle == 0;
            if (!resting)
            {
                Rudders(wash, api.World.BlockAccessor);
                Oars();
            }
            Wind(dt, fwd);
            SubmarineStep(dt, api.World.BlockAccessor);
            StepHullDamage(dt, api.World.BlockAccessor);
            Glide(dt, api.World.BlockAccessor);
            Anchor(dt);

            Remember(dt);

            Body.SetSignal("rudder", Rudder);
            Body.SetSignal("elev", ElevDeflect);
            Body.SetSignal("ail", AilDeflect);
            Body.SetSignal("flap", FlapDeflect);
            if (Body.OnGround && Math.Abs(Speed) > 0.05) wheelSpin = (wheelSpin + Speed * dt * 2.2) % (GameMath.TWOPI * 100);
            Body.SetSignal("wheelspin", wheelSpin);
            bool draftBrake = Body.Tags.TryGetValue(DraftSystem.DraftBrakeTag, out var db) && db == "1";
            bool wheelBrake = draftBrake || (Body.OnGround && (Anchored || (WingCraft && (Throttle < -0.05 || (Math.Abs(Throttle) < 0.02 && Math.Abs(Speed) < 1.5)))));
            Body.SetSignal("brake", wheelBrake ? 1 : 0);
            Body.SetSignal("flame", Flame);
            Body.SetSignal("vent", Vent);
            Body.SetSignal("steam", Drive.All.Count == 0 ? 0 : .15 + .85 * Math.Abs(steam));
            if (Man.On != Holds.None) clock += dt * (.8 + 3 * Math.Abs(Steer * RudderMost - Rudder));
            Body.SetSignal("clock", clock % (GameMath.TWOPI * 100));
            Body.SetSignal("brace", brace);
            Body.SetSignal("capstan", capstan);
            double fill = Bags.Count == 0 ? 0 : GameMath.Clamp((Celsius - Body.OutsideCelsius) / 60, 0, 1);
            Body.SetSignal("fill", fill);
            foreach (var b in balloons)
            {
                var air = HotAir.Of(b); double bFill = air.Count == 0 ? 0 : GameMath.Clamp((air.Max(g => double.IsNaN(g.Celsius) ? b.OutsideCelsius : g.Celsius) - b.OutsideCelsius) / 60, 0, 1);
                b.SetSignal("fill", bFill);
            }
        }

        readonly BlockPos surfProbe = new(0);

        double WaterSurfaceAt(Vec3d p, IBlockAccessor ba)
        {
            if (Body.SubmergedBlocks <= 0) return double.NegativeInfinity;
            int bx = (int)Math.Floor(p.X), bz = (int)Math.Floor(p.Z);
            if (double.IsFinite(Body.WaterSurfaceY))
            {
                int sy = GameMath.Clamp((int)Math.Floor(Body.WaterSurfaceY - 0.05), 1, ba.MapSizeY - 1);
                surfProbe.Set(bx, sy, bz);
                var sf = ba.GetBlock(surfProbe, BlockLayersAccess.Fluid);
                if (sf != null && sf.IsLiquid())
                {
                    double wh = 0.0;
                    if (atlas != null && Math.Abs(p.Y - Body.WaterSurfaceY) <= 5.0 && ba.GetRainMapHeightAt(bx, bz) <= sy + 1)
                        wh = atlas.WaveHeightAt(p.X, p.Z);
                    return Body.WaterSurfaceY + wh;
                }
            }
            int by = GameMath.Clamp((int)Math.Floor(p.Y), 1, ba.MapSizeY - 1);
            surfProbe.Set(bx, by, bz);
            var f = ba.GetBlock(surfProbe, BlockLayersAccess.Fluid);
            if (f == null || !f.IsLiquid()) return double.NegativeInfinity;
            int topY = by;
            for (int step = 0; step < 4 && topY + 1 < ba.MapSizeY; step++)
            {
                surfProbe.Set(bx, topY + 1, bz);
                var above = ba.GetBlock(surfProbe, BlockLayersAccess.Fluid);
                if (above != null && above.IsLiquid()) { topY++; f = above; }
                else break;
            }
            if (topY > by) return topY + (f.LiquidLevel > 0 ? f.LiquidLevel / 8.0 : 1.0);
            return topY + (f.LiquidLevel > 0 ? f.LiquidLevel / 8.0 : 1.0);
        }

        bool UnderWater(Vec3d p, IBlockAccessor ba)
        {
            double surf = WaterSurfaceAt(p, ba);
            return double.IsFinite(surf) && p.Y < surf;
        }

        // ------------------------------------------------------------ hot air

        readonly Dictionary<IGasBag, (long Ver, double MinX, double MaxX, double MinZ, double MaxZ, double MinY)> bagBounds = new();
        readonly Dictionary<IGasBag, double> bagKeep = new();

        (double MinX, double MaxX, double MinZ, double MaxZ, double MinY) BoundsOf(IGasBag bag, ISubGridBody owner, Vec3d localOnShip)
        {
            if (owner != Body)
            {
                double r = Math.Max(3.0, owner.BoundingRadius);
                return (localOnShip.X - r, localOnShip.X + r, localOnShip.Z - r, localOnShip.Z + r, localOnShip.Y - r);
            }
            if (bagBounds.TryGetValue(bag, out var cached) && cached.Ver == Body.BlocksVersion)
                return (cached.MinX, cached.MaxX, cached.MinZ, cached.MaxZ, cached.MinY);
            double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue, y0 = double.MaxValue;
            foreach (var (x, y, z) in bag.Space)
            {
                if (x < x0) x0 = x; if (x + 1 > x1) x1 = x + 1;
                if (z < z0) z0 = z; if (z + 1 > z1) z1 = z + 1;
                if (y < y0) y0 = y;
            }
            if (x0 > x1) (x0, x1, z0, z1, y0) = (localOnShip.X - 2, localOnShip.X + 2, localOnShip.Z - 2, localOnShip.Z + 2, localOnShip.Y - 2);
            bagBounds[bag] = (Body.BlocksVersion, x0, x1, z0, z1, y0);
            return (x0, x1, z0, z1, y0);
        }

        readonly Dictionary<BlockPos, IGasBag> above = new();
        (object Bags, long Version) aboveFor = (null, -1);

        /// <summary>For each burner the first bag of the ship's own that lies straight above it. A burner under the end of a long bag is far from the middle of that bag, so the middle says nothing.</summary>
        Dictionary<BlockPos, IGasBag> Above(IReadOnlyList<IGasBag> own)
        {
            if (ReferenceEquals(aboveFor.Bags, own) && aboveFor.Version == Body.BlocksVersion) return above;
            aboveFor = (own, Body.BlocksVersion); above.Clear();
            var columns = burners.ToLookup(p => (p.X, p.Z)); var lowest = new Dictionary<BlockPos, int>();
            foreach (var bag in own)
                foreach (var (x, y, z) in bag.Space)
                    foreach (var p in columns[(x, z)])
                        if (y > p.Y && (!lowest.TryGetValue(p, out int best) || y < best)) (lowest[p], above[p]) = (y, bag);
            return above;
        }

        /// <summary>Maps each balloon bag to the burners sitting below it. Single-balloon ships map every burner to that bag.</summary>
        List<(IGasBag Bag, Vec3d LocalOnShip, int Burners)> MapBurners()
        {
            var list = new List<(IGasBag Bag, ISubGridBody Owner, Vec3d Local, (double MinX, double MaxX, double MinZ, double MaxZ, double MinY) Box)>(Bags.Count);
            var own = HotAir.Of(Body);
            foreach (var bag in own)
            {
                var loc = bag.LocalCentre;
                list.Add((bag, Body, loc, BoundsOf(bag, Body, loc)));
            }
            foreach (var b in balloons)
                foreach (var bag in HotAir.Of(b))
                {
                    Vec3d loc = Body.WorldToLocal(b.LocalToWorld(bag.LocalCentre));
                    // For burner mapping, use the balloon's rigged OverTag footprint when present so a 70-block roped balloon swaying in a gust never loses its burner.
                    Vec3d matchLoc = loc;
                    if (b.Tags.TryGetValue(OverTag, out var over) && over.Split(';') is { Length: 3 } o &&
                        int.TryParse(o[0], out int bx) && int.TryParse(o[1], out int up) && int.TryParse(o[2], out int bz))
                        matchLoc = new Vec3d(bx + bag.LocalCentre.X, up + bag.LocalCentre.Y, bz + bag.LocalCentre.Z);
                    list.Add((bag, b, matchLoc, BoundsOf(bag, b, matchLoc)));
                }
            var counts = new int[list.Count];
            if (list.Count == 1) counts[0] = burners.Count;
            else if (list.Count > 1)
            {
                var straight = Above(own);
                foreach (var p in burners)
                {
                    if (straight.TryGetValue(p, out var hit)) { counts[list.FindIndex(e => e.Bag == hit)]++; continue; }
                    double px = p.X + .5, pz = p.Z + .5;
                    int best = -1; double bestScore = double.MaxValue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var e = list[i];
                        if (e.Local.Y <= p.Y - 1.0) continue;
                        double ox = px < e.Box.MinX ? e.Box.MinX - px : px > e.Box.MaxX ? px - e.Box.MaxX : 0;
                        double oz = pz < e.Box.MinZ ? e.Box.MinZ - pz : pz > e.Box.MaxZ ? pz - e.Box.MaxZ : 0;
                        double outDist = Math.Sqrt(ox * ox + oz * oz);
                        if (outDist > 4.5) continue;
                        double dx = px - e.Local.X, dz = pz - e.Local.Z;
                        double hDist = Math.Sqrt(dx * dx + dz * dz);
                        double score = (outDist <= 2.0 ? 0 : 100 + outDist * 20) + hDist + Math.Max(0, e.Box.MinY - p.Y) * 0.08;
                        if (score < bestScore) { bestScore = score; best = i; }
                    }
                    if (best >= 0) counts[best]++;
                }
            }
            var result = new List<(IGasBag, Vec3d, int)>(list.Count);
            for (int i = 0; i < list.Count; i++) result.Add((list[i].Bag, list[i].Local, counts[i]));
            return result;
        }

        /// <summary>
        /// How hard her propellers push her up, in newtons. They hang far below the balloon, so they tip her while they push: ahead her bow goes up, astern it goes down, and both times a part of the push points up.
        /// It is gone as soon as the engine stops. Whoever has let out hot air for all of it falls then, and few burners cannot make it good any more.
        /// </summary>
        internal double PushedUp { get; private set; }
        const double MadeGood = 3;          // seconds: so much of it she lets out hot air for as the burners put back in this time
        /// <summary>
        /// How much of the steam that is asked for the engines get. Two engines on one burner push her up harder than she can make good, and she would climb for as long as they run.
        /// So while she keeps her altitude they are eased bit by bit, until she comes back to it. On a voyage the steersman has the valve.
        /// </summary>
        public double Eased { get; private set; } = 1;
        internal double Steam => Throttle * (Flying && Balloon ? Eased : 1);

        double landLook, land = 200;          // how much air there is under her, looked up twice a second while she sinks

        const double PushedKeeps = .5;          // while her engine pushes, or on a voyage: what lifts her a little then can be gone in the next moment
        (double Up, double Fades, double Want) governs;          // what the governor went by in the last moment, for whoever looks into it

        /// <summary>
        /// The fastest a balloon may sink and still come to a stand within so much air. The burners add their push only bit by bit (up), sinking takes some of it away again (fades, for each block),
        /// and the air that holds her up while she sinks no longer does when she is slow (slows). A share of what the burners give stays in reserve (keeps): past the point where sinking takes away
        /// more than they add, nothing stops her any more.
        /// </summary>
        static double MostSink(double room, double up, double fades, double slows, double most, double keeps)
        {
            bool Stops(double v) { double left = up - fades * v; return left > keeps * up && 1.7 * v * Math.Sqrt(v / left) + slows * v * v * v / left <= room; }
            if (Stops(most)) return most;
            double low = 0, high = most; for (int i = 0; i < 14; i++) { double v = (low + high) / 2; if (Stops(v)) low = v; else high = v; }
            return low;
        }

        /// <summary>
        /// The burner's governor. Each burner heats the balloon above it. When a ship has several heated balloons, differential heat keeps her level
        /// under off-center loads while total heat still tracks climb, sink, or held altitude.
        /// </summary>
        void Heat(double dt, IBlockAccessor ba)
        {
            Flame = Vent = 0;
            if (!Balloon)
            {
                if (HasRotors) Hover(dt, ba);
                else if (HasWings)
                {
                    // Fixed-wing craft transitions naturally between ground roll and airborne flight based on real lift & altitude.
                    if (!Flying && !Body.OnGround && Body.SubmergedBlocks < 1 && Height(ba) > 1.5) SetFlying(true);
                    else if (Flying && Body.OnGround && Math.Abs(Speed) < 2.5) SetFlying(false);
                }
                else if (Flying) SetFlying(false);
                return;
            }
            if (filling) FillUp(dt);
            if (!Flying) { Aloft(dt); bagKeep.Clear(); }
            var mapped = MapBurners();
            var heated = mapped.Where(m => m.Burners > 0).ToList();
            int heatedBurners = heated.Sum(m => m.Burners);
            double heatedMostLift = heated.Sum(m => m.Bag.MostLiftKg);

            double rise = Climb != 0 ? 0 : Trim;                                       // a steady climb or sink that somebody set
            TooHeavy = (Climb > 0 || rise > 0) && heatedMostLift + MostRaised < Mass * 1.01;
            if (!Flying && (Climb > 0 || rise > 0) && !TooHeavy && heatedBurners > 0) SetFlying(true);
            if (heated.Count == 0 || heatedBurners == 0)
            {
                if (!Flying && balloons.Count == 0)
                    foreach (var m in mapped) if (m.Bag.Celsius > Body.OutsideCelsius + 3) { m.Bag.Vent(Opening * dt); Vent = 1; }
                return;
            }

            double degrees;
            double warms = heated.Sum(m => m.Bag.JoulesPerDegree), leaks = heated.Sum(m => m.Bag.LossWatts), per = Math.Max(.1, heated.Sum(m => m.Bag.LiftPerDegreeKg));
            if (Flying && Trip.ActiveBerth)
            {
                // Berthed in the air: maintain exact neutral buoyancy for current ship+cargo+rider mass so release has zero jolt even after restart (#36).
                hold = Body.Position.Y - Keel; easy = false;
                felt = bias = lastClimb = landing = 0;
                double needLift = Mass - Raised - Winged;
                degrees = (needLift - Lift) / per;
            }
            else if (Flying)
            {
                Body.Wake();
                double y = Body.Position.Y - Keel, vy = Body.LinearVelocity.Y, want, drag = AllDrag.Y, moves = Moves, known = (Lift + Raised + Winged - Mass) * G + drag + PushedUp + Tethers(dt);
                if (Math.Abs(vy) > .3) resist += (Math.Abs(drag) / (vy * vy) - resist) * Math.Min(1, 2 * dt);
                double pull = Math.Max(Mass, MostLift) * G;          // a load on the hook may weigh more than she does herself
                felt += (GameMath.Clamp((vy - lastClimb) / dt * moves - known, -pull, pull) - felt) * Math.Min(1, dt); lastClimb = vy;
                double heavy = moves + Math.Max(0, -felt / G - .1 * Mass);          // what hangs on her has to be set moving as well
                double up = Math.Max(1e-4, (BurnerPower * heatedBurners - leaks) / warms * per * G / heavy), down = Math.Max(1e-4, (Opening * (Celsius - Body.OutsideCelsius) + leaks / warms) * per * G / heavy);
                // Lower down it is warmer, and the same hot air lifts less: that much push is gone with every block she sinks.
                double cold = 273.15 + Body.OutsideCelsius, fades = Math.Max(0, heated.Sum(m => m.Bag.LiftPerDegreeKg * (m.Bag.Celsius + 273.15) * (m.Bag.Celsius + 273.15)) / (cold * cold) * Air.Cooler - heated.Sum(m => m.Bag.LiftKg) * Air.Metres / 8400) * G / heavy;
                if (!(fades > 0)) fades = 0;          // also before the air in her bags is known
                landLook -= dt; land += vy * dt;
                double Land() { if (landLook <= 0) (landLook, land) = (.5, Clearance(ba)); return land; }
                if (Climb != 0) { hold = double.NaN; bias = 0; asked = Climb; want = Climb > 0 ? 2 : -2; }          // what she learned while holding is wrong as soon as she moves, and slow burners need minutes to unlearn it
                else
                {
                    if (rise != 0) { hold = double.NaN; bias = 0; }
                    else if (double.IsNaN(hold))
                    {
                        hold = y + vy * GameMath.Clamp(.47 * Math.Sqrt(Math.Abs(vy) / up), 12, 40); easy = true;          // where she comes to rest by herself: further on when the burners are slow for what they carry
                        double air = Height(ba);
                        if (vy < 0 && Land() > 3) hold = Math.Max(hold, y - Land() + 2);          // let go while sinking, she stops over the ground and not in it
                        if (air < 1.5 && asked > 0) { hold = y + 3 - air; easy = false; }
                        else if (air < .5 && asked < 0) { SetFlying(false); return; }
                    }
                    want = rise != 0 ? rise : GameMath.Clamp((hold - y) * Math.Min(easy ? .08 : .12, (easy ? .7 : 1.05) * Math.Sqrt(up)), -1.2, 1.2);          // burners that are slow for what they carry must not be hurried, or she swings about her altitude
                }
                if (want < 0)
                {
                    // Only as fast as her burners can still stop her: over the ground, and at the altitude she is to hold. Whoever sinks on purpose comes down the last four blocks at a walk and touches down softly, but never faster than she could stop: past the edge of a hill the ground is far down again.
                    bool lands = Climb != 0 || rise != 0; double keeps = Trip.Running || Math.Abs(Throttle) > .05 ? PushedKeeps : .3, room = lands ? Land() : Math.Min(Land() - 1, y - hold + 1);
                    want = Math.Max(want, -Math.Max(lands && Land() < 4 ? GameMath.Clamp((1 - keeps) * up / Math.Max(1e-9, fades), .05, .5) : .05, MostSink(room, up, fades, resist / heavy, -want, keeps)));
                }
                governs = (up, fades, want);
                double borrowed = Math.Max(0, PushedUp - MadeGood * up * heavy); gives = up * heavy / G;
                if (Trip.Running || Math.Abs(Throttle) < .1) Eased = 1;
                else if (Climb == 0 && rise == 0) Eased = GameMath.Clamp(Eased + (borrowed > 0 && y + 10 * vy > hold + 3 ? -.05 : borrowed <= 0 && y < hold + 1 ? .002 : 0) * dt, .3, 1);
                double left = Math.Max(.1 * up, up - fades * Math.Max(0, Math.Max(-vy, -want)));          // what the burners add in a second while she sinks
                double now = (known + felt - borrowed) / moves, lacks = want - vy - now * Math.Abs(now) / (2 * (now < 0 ? left : down)), push = Math.Sign(lacks) * Math.Min(.2, Math.Min(Math.Sqrt(1.6 * (lacks > 0 ? left : down) * Math.Abs(lacks)), .8 * Math.Abs(lacks)));
                double small = Math.Min(.02, 3 * up); if (Climb == 0 && Math.Abs(want - vy) < .5) bias = GameMath.Clamp(bias + (want - vy) * dt * .004, -small, small);          // never more than the burners give in three seconds
                double lift = Mass - Raised - Winged + ((push + bias) * heavy + resist * want * Math.Abs(want) - felt - (PushedUp - borrowed)) / G;
                degrees = (lift - Lift) / per;
                bool ground = Body.OnGround || Body.SubmergedBlocks > Math.Min(2, Mass / 2000);          // on water when it carries half of her: a light ship never sinks in two blocks deep
                landing = (Climb < 0 || rise < 0) && ground ? landing + dt : 0;
                if (landing > .6) { SetFlying(false); Trim = 0; }
            }
            else degrees = heated.Max(m => m.Bag.Celsius) > Body.OutsideCelsius + 3 ? -100 : 0;            // landed: let the hot air out and sit firmly
            if (!Flying && balloons.Count > 0) return;

            if (heated.Count == 1)
            {
                var (bag, _, nb) = heated[0];
                double watts = bag.JoulesPerDegree * degrees + (Flying ? bag.LossWatts : 0);
                Flame = GameMath.Clamp(watts / (BurnerPower * nb), 0, 1);
                if (degrees < -.15) Vent = GameMath.Clamp(-degrees / 3, 0, 1);
                if (Flame > 0) { double addJ = BurnerPower * nb * Flame * dt; bag.AddHeat(addJ); TotalBalloonThermalJoules += addJ; }
                if (Vent > 0) bag.Vent(Opening * Vent * dt);
                if (!Flying)
                    foreach (var m in mapped) if (m.Burners == 0 && m.Bag.Celsius > Body.OutsideCelsius + 3) m.Bag.Vent(Opening * dt);
                return;
            }

            // Multiple heated balloons: solve zero-sum static CoM-balancing trim (exact horizontal equilibrium with zero phase-lag pendulum pumping)
            // plus a gentle slow integral trim for external unmodeled loads (riders or hanging cargo).
            // Subtract any residual lift still carried by unheated warm bags so heated bags do not overshoot target altitude.
            double heatedLift = heated.Sum(m => m.Bag.LiftKg);
            double totalLiftWant = Math.Max(0, heatedLift + degrees * per);
            double totalMost = Math.Max(1.0, heatedMostLift);
            var wants = new double[heated.Count];
            for (int i = 0; i < heated.Count; i++) wants[i] = totalLiftWant * (heated[i].Bag.MostLiftKg / totalMost);
            if (Flying && !Trip.ActiveBerth)
            {
                // True center of gravity in ship-local coordinates: solid hull blocks (WeightAt), riders aboard, and any roped balloons' own mass.
                // (Body.LocalCenterOfMass includes ~10x virtual balloon air mass Along, which does not experience gravity.)
                double wMass = Body.Mass;
                double wx = Body.WeightAt.X * wMass, wz = Body.WeightAt.Z * wMass;
                foreach (var (rkg, rloc) in atlas.RidersOn(Body.Id)) { wMass += rkg; wx += rloc.X * rkg; wz += rloc.Z * rkg; }
                foreach (var b in balloons)
                {
                    Vec3d bl = Body.WorldToLocal(b.LocalToWorld(b.WeightAt));
                    if (b.Tags.TryGetValue(OverTag, out var over) && over.Split(';') is { Length: 3 } o &&
                        int.TryParse(o[0], out int bx) && int.TryParse(o[1], out int up) && int.TryParse(o[2], out int bz))
                        bl = new Vec3d(bx + b.WeightAt.X, up + b.WeightAt.Y, bz + b.WeightAt.Z);
                    wMass += b.Mass; wx += bl.X * b.Mass; wz += bl.Z * b.Mass;
                }
                double cgX = wx / Math.Max(1.0, wMass), cgZ = wz / Math.Max(1.0, wMass);

                int k = heated.Count;
                var dx = new double[k]; var dz = new double[k];
                double mx = 0, mz = 0, tx = 0, tz = 0;
                for (int i = 0; i < k; i++)
                {
                    var (bag, loc, _) = heated[i];
                    dx[i] = loc.X - cgX;
                    dz[i] = loc.Z - cgZ;
                    mx += bag.MostLiftKg * dx[i];
                    mz += bag.MostLiftKg * dz[i];
                    tx += wants[i] * dx[i];
                    tz += wants[i] * dz[i];
                }
                mx /= totalMost; mz /= totalMost;
                double sxx = 0, szz = 0, sxz = 0;
                for (int i = 0; i < k; i++)
                {
                    double m = heated[i].Bag.MostLiftKg, ux = dx[i] - mx, uz = dz[i] - mz;
                    sxx += m * ux * ux; szz += m * uz * uz; sxz += m * ux * uz;
                }
                double reg = 1e-2 * totalMost;
                double a11 = sxx + reg, a22 = szz + reg, a12 = sxz;
                double det = a11 * a22 - a12 * a12;
                double ax = 0, az = 0;
                if (Math.Abs(det) > 1e-6)
                {
                    ax = (-tx * a22 + tz * a12) / det;
                    az = (-tz * a11 + tx * a12) / det;
                }

                // Very slow zero-sum integral trim for external unmodeled loads (e.g. hanging cargo on a rope).
                var keepAdj = new double[k];
                double kSum = 0;
                for (int i = 0; i < k; i++)
                {
                    var (bag, _, _) = heated[i];
                    var arm = Body.DirectionToWorld(new Vec3d(dx[i], 0, dz[i]));
                    double far = Math.Sqrt(arm.X * arm.X + arm.Y * arm.Y + arm.Z * arm.Z);
                    double lowTilt = far > 1.0 ? -arm.Y / far : 0;
                    bagKeep.TryGetValue(bag, out double kept);
                    if (Math.Abs(kept) < .10 || Math.Sign(lowTilt) != Math.Sign(kept))
                        kept = GameMath.Clamp(kept + lowTilt * dt * .012, -.10, .10);
                    bagKeep[bag] = kept;
                    keepAdj[i] = kept;
                    kSum += kept * bag.MostLiftKg;
                }
                double kMean = kSum / totalMost;

                double wantSum = 0;
                for (int i = 0; i < k; i++)
                {
                    var bag = heated[i].Bag;
                    double ux = dx[i] - mx, uz = dz[i] - mz;
                    double trimFrac = Math.Clamp(ax * ux + az * uz + (keepAdj[i] - kMean), -.45, .45);
                    double ceilLift = bag.MostLiftKg * 1.02;
                    double floorLift = Climb > 0 ? Math.Min(ceilLift, wants[i] * 0.55) : 0;
                    wants[i] = Math.Clamp(wants[i] + trimFrac * bag.MostLiftKg, floorLift, ceilLift);
                    wantSum += wants[i];
                }
                if (Math.Abs(totalLiftWant - wantSum) > 1.0)
                {
                    double rem = totalLiftWant - wantSum;
                    double capSum = 0;
                    for (int i = 0; i < k; i++)
                        capSum += rem > 0 ? Math.Max(0, heated[i].Bag.MostLiftKg * 1.02 - wants[i]) : Math.Max(0, wants[i]);
                    if (capSum > 1.0)
                    {
                        double frac = Math.Min(1.0, Math.Abs(rem) / capSum);
                        for (int i = 0; i < k; i++)
                            wants[i] += rem > 0 ? frac * Math.Max(0, heated[i].Bag.MostLiftKg * 1.02 - wants[i]) : -frac * Math.Max(0, wants[i]);
                    }
                }
            }
            // Synchronize heating rates across multiple bags so lighter or smaller balloons don't outrun heavier ones and tip the ship during takeoff/climb.
            double slowTime = 1.0;
            if (Flying)
            {
                for (int i = 0; i < heated.Count; i++)
                {
                    var (bag, _, nb) = heated[i];
                    if (bag.Celsius >= bag.MaxCelsius - 0.5) continue;
                    double d = (wants[i] - bag.LiftKg) / Math.Max(.1, bag.LiftPerDegreeKg);
                    if (d > 0.5)
                    {
                        double maxRate = Math.Max(1e3, BurnerPower * nb - bag.LossWatts);
                        double needSec = bag.JoulesPerDegree * d / maxRate;
                        if (needSec > slowTime) slowTime = needSec;
                    }
                }
            }
            for (int i = 0; i < heated.Count; i++)
            {
                var (bag, _, nb) = heated[i];
                double degI;
                if (!Flying) degI = bag.Celsius > Body.OutsideCelsius + 3 ? -100 : 0;
                else degI = (wants[i] - bag.LiftKg) / Math.Max(.1, bag.LiftPerDegreeKg);
                double wattsI = (degI > 0 ? bag.JoulesPerDegree * degI / slowTime : bag.JoulesPerDegree * degI) + (Flying ? bag.LossWatts : 0);
                double flameI = GameMath.Clamp(wattsI / (BurnerPower * nb), 0, 1);
                double ventI = degI < -.15 ? GameMath.Clamp(-degI / 3, 0, 1) : 0;
                if (flameI > 0) { double addJ = BurnerPower * nb * flameI * dt; bag.AddHeat(addJ); TotalBalloonThermalJoules += addJ; }
                if (ventI > 0) bag.Vent(Opening * ventI * dt);
                if (flameI > Flame) Flame = flameI;
                if (ventI > Vent) Vent = ventI;
            }
            if (!Flying)
                foreach (var m in mapped) if (m.Burners == 0 && m.Bag.Celsius > Body.OutsideCelsius + 3) m.Bag.Vent(Opening * dt);
        }

        /// <summary>A balloon on ropes has to hold itself up over a ship that lies still. A small flame does it: the air in it carries the cloth, and just keeps the ropes tight.</summary>
        void Aloft(double dt)
        {
            foreach (var b in balloons)
                foreach (var bag in HotAir.Of(b))
                {
                    if (double.IsNaN(bag.Celsius)) continue;
                    double part = bag.Volume / HotAir.Of(b).Sum(x => x.Volume), degrees = (b.Mass * 1.25 * part - bag.LiftKg) / Math.Max(.1, bag.LiftPerDegreeKg);
                    if (degrees < -.5) { bag.Vent(Opening * GameMath.Clamp(-degrees / 8, 0, 1) * dt); Vent = 1; continue; }
                    double watts = bag.JoulesPerDegree * degrees / .5 + bag.LossWatts, most = BurnerPower * burners.Count * part;
                    bag.AddHeat(GameMath.Clamp(watts, 0, most) * dt);
                    Flame = Math.Max(Flame, filling ? .3 : GameMath.Clamp(watts / most, 0, 1));
                }
        }

        /// <summary>
        /// The crew fills the balloons on ropes before they cast off, so the first time they are warm at once. What the air in one of them is like is only known a moment later, and not for all of them in the same one.
        /// So it goes on until each of them has been filled, also when the pilot climbs already: a cold balloon falls out of the sky and turns the hull over.
        /// </summary>
        void FillUp(double dt)
        {
            bool all = balloons.Count >= fillAll;
            foreach (var b in balloons)
                foreach (var bag in HotAir.Of(b))
                {
                    if (double.IsNaN(bag.Celsius)) { all = false; continue; }
                    double degrees = (b.Mass * 1.25 * bag.Volume / HotAir.Of(b).Sum(x => x.Volume) - bag.LiftKg) / Math.Max(.1, bag.LiftPerDegreeKg);
                    if (degrees > 0) bag.AddHeat(bag.JoulesPerDegree * degrees);
                }
            if (all ? --fillFor <= 0 : (fillWait -= dt) <= 0) filling = false;
        }
        bool filling; int fillFor, fillAll; double fillWait;
        /// <summary>Just cast off: the balloons on its ropes are full of warm air already.</summary>
        public void Fill() => Fill(balloons.Count);
        /// <summary>The same with so many balloons, also when not all of them have been found yet.</summary>
        internal void Fill(int tied) => (filling, fillFor, fillAll, fillWait) = (true, 20, tied, 15);

        /// <summary>
        /// The burners give all they have, she sinks all the same, and the air carries no more of her from one moment to the next: it has grown too warm or too thin around her, or she is too heavy.
        /// Whoever comes to rest after a descent does not count. With few burners that takes long, but she is carried a little better all the time.
        /// </summary>
        public bool Overcome { get; private set; }
        /// <summary>It has begun, and nobody has been told yet.</summary>
        internal bool OvercomeNews;
        double strained, began, gives;          // for how long the flame has been full, what the air carried then, and what the burners alone would add to it in a second
        void Strain(double dt)
        {
            double vy = Body.LinearVelocity.Y, carries = Lift + Raised + Winged;
            bool full = Flying && Balloon && !Body.OnGround;
            if (Overcome) { if (!full || Flame < .9 || vy > -.1) { Overcome = OvercomeNews = false; strained = 0; } return; }
            if (!full || Flame < .97 || vy > -.15 || strained == 0) { began = carries; strained = full && Flame >= .97 && vy <= -.15 ? dt : 0; return; }
            if ((strained += dt) < 4) return;
            // Coming to rest, three tenths of what the burners give are left over at least. In a front there is nothing left.
            if (carries - began < .1 * gives * strained) Overcome = OvercomeNews = true;
            strained = 0;
        }

        void SetFlying(bool on)
        {
            Flying = on; Eased = 1;
            landing = bias = felt = 0;
            asked = 0;
            lastClimb = Body.LinearVelocity.Y;
            hold = double.NaN;
            Body.SetTag(FlyingTag, on ? "1" : null);
            Body.Wake();
        }

        // ------------------------------------------------------------ steam engine, shafts and propellers

        /// <summary>Returns the stream of air behind every propeller: a rudder in it works even when the ship stands still.</summary>
        List<(Vec3d At, Vec3d Aft, double Speed)> Engines(double dt, IBlockAccessor ba)
        {
            var wash = new List<(Vec3d, Vec3d, double)>();
            // In the air a balloon ship swings like a pendulum, so the second half of the steam comes on slowly; winged planes get crisp throttle.
            double open = Flying && Balloon && Math.Abs(steam) >= .5 && Math.Abs(Steam) > Math.Abs(steam) ? .05 : .6; steam += GameMath.Clamp(Steam - steam, -open * dt, open * dt);
            Thrust = PushedUp = Raised = Shakes = 0; Level(dt);
            if (IsHelicopter) BeginHeliTick(dt, ba);
            foreach (var shaft in Drive.All)
            {
                if (shaft.HasSwash && StepHeliShaft(shaft, dt, ba, wash)) continue;
                shafts.TryGetValue(shaft.Key, out var s);
                double w = s.Speed, load = 0, swung = 0;
                foreach (var (at, side, hand) in shaft.Propellers) Propel(at, side, hand, w, ba, wash, ref load, ref swung);
                foreach (var r in shaft.Rotors) Turn(r.At, r.Side, r.Hand, w, s.Angle, dt, ba, wash, ref load, ref swung);
                load += PumpLoad(shaft, w);
                double engines = 0, valve = shaft.Lifts && !shaft.HasSwash ? Raise : shaft.PumpsOnly ? Math.Abs(pumpDemand) : steam;
                foreach (double pace in shaft.Paces) engines += valve * pace * Math.Min(EngineTorque, EnginePower / Math.Max(1, Math.Abs(w) * pace));
                double rub = (valve == 0 ? 60 : 12) + 6 * shaft.Gears, inertia = Flywheel * shaft.Engines.Count + swung;
                w += (engines - load) / inertia * dt;
                double slow = rub / inertia * dt;
                w = Math.Abs(w) <= slow ? 0 : w - Math.Sign(w) * slow;
                w = GameMath.Clamp(w, -Fastest, Fastest);                                        // the governor shuts the valve before a shaft without a load flies apart
                double angle = s.Angle + w * dt;
                if (w == 0 && Math.Abs(angle) > 6000) angle %= GameMath.TWOPI;
                shafts[shaft.Key] = (w, angle);
                Body.SetSignal(shaft.Key, angle);
            }
            if (IsHelicopter) EndHeliTick(dt);
            return wash;
        }

        /// <summary>One propeller for one moment: what it pushes, and what it takes from the shaft. Bite is how far its blades are turned in their roots: 1 as they are made, 0 edge on to the stream, below nothing to push backwards.</summary>
        void Propel(BlockPos at, BlockFacing side, double hand, double w, IBlockAccessor ba, List<(Vec3d At, Vec3d Aft, double Speed)> wash, ref double load, ref double swung, double bite = 1)
        {
            const double D = PropellerSize;
            double pace = Math.Abs(hand), turns = w * pace / GameMath.TWOPI * D;          // tip travel per turn times turns, blocks per second
            var hub = Body.LocalToWorld(Middle(at)); var ahead = Body.DirectionToWorld(new Vec3d(side.Normali.X, side.Normali.Y, side.Normali.Z));
            bool wet = UnderWater(hub, ba); double rho = wet ? 1000 : Body.AirDensity;
            var u = Body.VelocityAt(hub) - (wet ? new Vec3d() : Body.Wind);
            double inflow = u.X * ahead.X + u.Y * ahead.Y + u.Z * ahead.Z;
            // Thrust and torque of a real two- to three-bladed propeller: less thrust the faster it already moves through the air.
            double thrust = .13 * rho * D * D * Math.Abs(turns) * (turns * bite - inflow / 1.25 * Math.Abs(bite));
            double torque = .085 * rho * D * D * D / GameMath.TWOPI * (turns * Math.Abs(turns) * (.1 + .9 * bite * bite) - inflow * Math.Abs(inflow) / (1.35 * 1.35) * bite * (turns >= 0 ? 1 : -1));
            load += torque * pace; swung += PropellerInertia * pace * pace;
            if (Math.Abs(thrust) > 5 || bite != 1)
            {
                Body.AddForce(ahead * thrust, hub);
                Body.AddTorque(ahead * (-Math.Sign(hand) * torque));                     // whatever turns the air one way is itself pushed the other way
                Thrust += thrust * (ahead.X * Forward.X + ahead.Y * Forward.Y + ahead.Z * Forward.Z); PushedUp += thrust * ahead.Y;
                double push = inflow * Math.Abs(inflow) + 2 * thrust / (rho * Math.PI * D * D / 4), stream = Math.Sign(push) * Math.Sqrt(Math.Abs(push)) - inflow;
                wash.Add((hub, ahead * -1, stream));
            }
        }

        // ------------------------------------------------------------ rudders, oars, sails, anchor

        /// <summary>How hard a flat board is pushed square to itself, for the angle it makes with the flow: rises steeply, then stalls.</summary>
        static double Board(double sin) => Math.Min(1.2, 3.0 * Math.Abs(sin)) * Math.Sign(sin);

        void Rudders(List<(Vec3d At, Vec3d Aft, double Speed)> wash, IBlockAccessor ba)
        {
            RudderFlow = 0;
            foreach (var p in rudders)
            {
                string code = Body.GetBlockCode(p.X, p.Y, p.Z);
                var side = BlockFacing.FromCode(code.Substring(code.LastIndexOf('-') + 1)).Normali;
                Vec3d aftL = new(-side.X, 0, -side.Z), portL = new(side.Z, 0, -side.X);
                var at = Body.LocalToWorld(new Vec3d(p.X + .5 + aftL.X * .5, p.Y + .5, p.Z + .5 + aftL.Z * .5));
                double surf = WaterSurfaceAt(at, ba);
                bool wet = double.IsFinite(surf) && at.Y < surf;
                var washAdd = new Vec3d();
                foreach (var (hub, aft, stream) in wash)
                {
                    var d = at - hub; double behind = d.X * aft.X + d.Y * aft.Y + d.Z * aft.Z;
                    if (behind > 0 && behind < 5 && d.LengthSq() - behind * behind < 2.2 * 2.2) washAdd = washAdd + aft * (stream * .85);
                }
                var flow = (wet ? new Vec3d() : Body.Wind) - Body.VelocityAt(at) + washAdd;
                var back = Body.DirectionToWorld(aftL);
                RudderFlow += (flow.X * back.X + flow.Y * back.Y + flow.Z * back.Z) / rudders.Count;
                double sin = Math.Sin(Rudder), cos = Math.Cos(Rudder);
                var n = Body.DirectionToWorld(new Vec3d(portL.X * cos - aftL.X * sin, 0, portL.Z * cos - aftL.Z * sin));
                if (Body.SubmergedBlocks == 0)
                {
                    double speed = flow.Length(); if (speed < .02) continue;
                    Body.AddForce(n * (.5 * Body.AirDensity * RudderArea * speed * speed * Board((flow.X * n.X + flow.Y * n.Y + flow.Z * n.Z) / speed)), at);
                    continue;
                }
                // The blade is three blocks tall (-0.94..+1.94 matching rudder.json). Integrate each third's actual submerged fraction against the continuous water/wave surface so shallow curved-keel hulls and wave crests keep smooth rudder authority.
                const double SliceH = 0.96;
                foreach (double up in Blade)
                {
                    var part = Body.LocalToWorld(new Vec3d(p.X + .5 + aftL.X * .5, p.Y + up, p.Z + .5 + aftL.Z * .5));
                    double wetFrac = double.IsFinite(surf) ? GameMath.Clamp((surf - (part.Y - SliceH * .5)) / SliceH, 0.0, 1.0) : 0.0;
                    double partArea = RudderArea / Blade.Length;
                    if (wetFrac > 1e-3)
                    {
                        var pastW = new Vec3d() - Body.VelocityAt(part) + washAdd;
                        double spW = pastW.Length();
                        if (spW >= .02) Body.AddForce(n * (.5 * 1000 * partArea * wetFrac * spW * spW * Board((pastW.X * n.X + pastW.Y * n.Y + pastW.Z * n.Z) / spW)), part);
                    }
                    if (wetFrac < 1.0 - 1e-3)
                    {
                        var pastA = Body.Wind - Body.VelocityAt(part) + washAdd;
                        double spA = pastA.Length();
                        if (spA >= .02) Body.AddForce(n * (.5 * Body.AirDensity * partArea * (1.0 - wetFrac) * spA * spA * Board((pastA.X * n.X + pastA.Y * n.Y + pastA.Z * n.Z) / spA)), part);
                    }
                }
            }
        }

        /// <summary>Two people with long oars: enough to creep away from a quay or to turn a boat that lies still.</summary>
        void Oars()
        {
            if (Body.SubmergedBlocks < 2) return;
            var f = Forward;
            if (Back) Body.AddForce(new Vec3d(f.X, 0, f.Z) * -2500);
            if (Row != 0 && Math.Abs(Speed) < 2 && Math.Abs(Body.AngularVelocity.Y) < .25) Body.AddTorque(new Vec3d(0, Row * 1200 * length / 2, 0));
            else if (Row == 0 && Throttle == 0) Body.AddTorque(new Vec3d(0, -GameMath.Clamp(Body.AngularVelocity.Y * 20, -1, 1) * 1200 * length / 2, 0));     // held still in the water they stop a turn
        }

        void Wind(double dt, Vec3d fwd)
        {
            if (sails.Count == 0 || Canvas == 0) return;
            var port = Body.DirectionToWorld(new Vec3d(Bow.Normali.Z, 0, -Bow.Normali.X));
            double best = double.MinValue, turnTo = 0;
            Vec3d Push(Vec3d wind, double b, double area)
            {
                var n = fwd * Math.Cos(b) + port * Math.Sin(b);
                double w = wind.Length();
                return w < .02 ? new Vec3d() : n * (.5 * Body.AirDensity * area * w * w * Board((wind.X * n.X + wind.Y * n.Y + wind.Z * n.Z) / w));
            }
            var over = Body.Wind - Body.LinearVelocity;
            for (int a = -60; a <= 60; a += 10)                                        // the crew turns the yards to whatever pulls best
            {
                var f = Push(over, a * GameMath.DEG2RAD, 1);
                double ahead = f.X * fwd.X + f.Y * fwd.Y + f.Z * fwd.Z;
                if (ahead > best + 1e-6) (best, turnTo) = (ahead, a * GameMath.DEG2RAD);
            }
            brace += GameMath.Clamp(turnTo - brace, -.5 * dt, .5 * dt);
            if (Body.OnGround && Speed < .05) return;                                  // on dry land they let the sails flap
            foreach (var (p, share) in sails)
            {
                if (share == 0) continue;
                var at = Body.LocalToWorld(new Vec3d(p.X + .5, p.Y - 1.2 * share, p.Z + .5));
                var f = Push(Body.Wind - Body.VelocityAt(at), brace, SailArea * share);
                if (f.LengthSq() > 25) Body.AddForce(f, at);
            }
        }

        public Vec3d Hawse => Body.LocalToWorld(capstanAt == null ? Body.LocalCenterOfMass : new Vec3d(capstanAt.X + .5, capstanAt.Y, capstanAt.Z + .5));

        /// <summary>Lets the anchor fall straight down to the ground, or to the bottom of the water.</summary>
        public bool DropAnchor(IBlockAccessor ba, double longest)
        {
            var from = Hawse;
            var set = new BlockPos((int)Math.Floor(from.X), 0, (int)Math.Floor(from.Z), 0);
            for (int y = (int)Math.Floor(from.Y); y > from.Y - longest && y > 0; y--)
            {
                set.Y = y;
                var b = ba.GetBlock(set, BlockLayersAccess.Solid);
                if (b.CollisionBoxes is not { Length: > 0 }) continue;
                double rope = from.Y - (y + 1) + 1.5;
                anchor = (new Vec3d(from.X, y + 1, from.Z), rope);
                Body.SetTag(AnchorTag, string.Join(";", new[] { from.X, y + 1, from.Z, rope }.Select(n => n.ToString("0.###", CultureInfo.InvariantCulture))));
                Body.Wake();
                return true;
            }
            return false;
        }

        public void RaiseAnchor()
        {
            anchor = null;
            AnchorDragging = false;
            anchorDragTime = 0;
            Body.SetTag(AnchorTag, null);
            Body.Wake();
        }

        double anchorPulls, tethers, tetherLook; readonly List<IRope> tied = new();

        /// <summary>
        /// How hard the anchor and ropes to the land pull her up or down, in newtons, evened out over a second. The burners must not take that for a load on the hook:
        /// they would heat against it, and she would shoot up as soon as she is cast off.
        /// </summary>
        double Tethers(double dt)
        {
            if ((tetherLook -= dt) <= 0)
            {
                tetherLook = 1; tied.Clear();
                foreach (var r in atlas.Ropes)
                {
                    // Every point it is fixed to is the land or she herself. A ship that lies fast in her berth is as good as land. Where it ends at another body it carries a load.
                    bool land = false, own = false, other = false;
                    void Look(RopeEnd e) { if (Fast(e)) land = true; else if (Ours(e)) own = true; else other = true; }
                    Look(r.A); Look(r.B); foreach (var g in r.Guides) Look(g.At);
                    if (land && own && !other) tied.Add(r);
                }
            }
            double pulls = anchorPulls;
            foreach (var r in tied)
            {
                if (r.Tension < 1) continue;
                if (r.Guides.Count == 0)
                {
                    // Which way it leaves the knot: a slack rope hangs down from it first.
                    bool a = !Fast(r.A); Pull(r, r.PointAt(a ? 0 : r.Length), r.PointAt(a ? Math.Min(r.Length, .75) : Math.Max(0, r.Length - .75))); continue;
                }
                var last = r.A;
                for (int i = 0; i <= r.Guides.Count; i++) { var next = i < r.Guides.Count ? r.Guides[i].At : r.B; if (Fast(last) != Fast(next)) { var (own, land) = Fast(last) ? (next, last) : (last, next); Pull(r, Where(own), land.Tie == RopeTie.World ? land.At : Where(land)); } last = next; }
            }
            tethers += (pulls - tethers) * Math.Min(1, dt); return tethers;

            bool Fast(RopeEnd e) => e.Tie == RopeTie.World || e.Tie == RopeTie.Body && !Mine(e) && atlas.GetBody(e.BodyId)?.IsAnchored == true;
            bool Mine(RopeEnd e) => e.Tie == RopeTie.Body && (e.BodyId == Body.Id || balloons.Any(b => b.Id == e.BodyId));
            bool Ours(RopeEnd e) => Mine(e) || e.Tie == RopeTie.Hook && atlas.Ropes.FirstOrDefault(q => q.Id == e.HookRopeId) is { } hoist && (Mine(hoist.A) || Mine(hoist.B));
            Vec3d Where(RopeEnd e) => e.Tie == RopeTie.Body && e.At != null ? atlas.GetBody(e.BodyId)?.LocalToWorld(e.At) : null;
            void Pull(IRope r, Vec3d from, Vec3d to) { if (from == null || to == null) return; double far = from.DistanceTo(to); if (far > .01) pulls += r.Tension * (to.Y - from.Y) / far; }
        }

        void Anchor(double dt)
        {
            if (anchor is not { } a) { anchorPulls = 0; capstan *= Math.Exp(-dt); AnchorDragging = false; anchorDragTime = 0; return; }
            capstan = Math.Min(12, capstan + 9 * dt);
            var from = Hawse; var pull = a.At - from; double dist = pull.Length(), over = dist - a.Rope;
            if (over <= 0 || dist < .01) { anchorPulls = 0; anchorDragTime = Math.Max(0, anchorDragTime - dt * 2); if (anchorDragTime <= 0) AnchorDragging = false; return; }
            pull = pull * (1 / dist);
            var v = Body.VelocityAt(from);
            // Scale against full Moves (hull + balloons + virtual added air mass) so large airships & floating bases hold accurately.
            double leaving = -(v.X * pull.X + v.Y * pull.Y + v.Z * pull.Z), heavy = Moves, force = heavy * (3 * over + 2 * leaving);
            anchorPulls = 0; double maxHold = Math.Min(CapstanHoldNewtons, Math.Max(Mass * 8, heavy * 2.5));
            if (force > maxHold && over > 1.5)
            {
                anchorDragTime += dt;
                if (anchorDragTime >= 0.5) AnchorDragging = true;
            }
            else
            {
                anchorDragTime = Math.Max(0, anchorDragTime - dt * 2);
                if (anchorDragTime <= 0) AnchorDragging = false;
            }
            if (force > 1) { force = Math.Min(force, maxHold); anchorPulls = pull.Y * force; Body.AddForce(pull * force, from); }
        }

        /// <summary>Air between the underside and the ground or water below it, up to 200 blocks.</summary>
        /// <summary>
        /// Altitude above ground level, AGL: the least air left between any part of the ship, the balloon included, and the land, trees or water right below that part.
        /// Beside a mountain that is what matters, not what lies under the middle of the ship.
        /// </summary>
        public double Clearance(IBlockAccessor ba)
        {
            double least = Height(ba);
            foreach (var body in balloons.Prepend(Body))
            {
                if (!feet.TryGetValue(body.Id, out var f) || f.Version != body.BlocksVersion) feet[body.Id] = f = (body.BlocksVersion, Feet(body), Under(body));
                foreach (var foot in f.At) least = Math.Min(least, Below(ba, body.LocalToWorld(foot)));
                // A thin rock under the edge of the balloon as well: every other block that the ship covers, against the game's map of the land. Looking up a column there costs next to nothing.
                foreach (var spot in f.All) { var p = body.LocalToWorld(spot); double air = p.Y - 1 - ba.GetRainMapHeightAt((int)Math.Floor(p.X), (int)Math.Floor(p.Z)); if (air > -1 && air < least) least = Math.Max(0, air); }
            }
            return least;
        }
        readonly Dictionary<Guid, (long Version, Vec3d[] At, Vec3d[] All)> feet = new();

        /// <summary>The lowest block of every other column that the ship covers.</summary>
        static Vec3d[] Under(ISubGridBody body)
        {
            var low = new Dictionary<(int, int), int>(); foreach (var p in body.GetBlockPositions()) if (((p.X + p.Z) & 1) == 0 && (!low.TryGetValue((p.X, p.Z), out int y) || p.Y < y)) low[(p.X, p.Z)] = p.Y;
            return low.Select(q => new Vec3d(q.Key.Item1 + .5, q.Value, q.Key.Item2 + .5)).ToArray();
        }

        /// <summary>The lowest block in each of five by three fields that the ship covers, seen from above.</summary>
        static Vec3d[] Feet(ISubGridBody body)
        {
            var cells = body.GetBlockPositions(); if (cells.Count == 0) return Array.Empty<Vec3d>(); int x0 = int.MaxValue, x1 = int.MinValue, z0 = x0, z1 = x1; foreach (var p in cells) { x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z); }
            int wide = x1 - x0 + 1, deep = z1 - z0 + 1, nx = wide >= deep ? 5 : 3, nz = 8 - nx; var low = new BlockPos[nx * nz]; double mx = (x0 + x1) / 2.0, mz = (z0 + z1) / 2.0;
            foreach (var p in cells) { int i = (p.X - x0) * nx / wide * nz + (p.Z - z0) * nz / deep; var o = low[i]; if (o == null || p.Y < o.Y || p.Y == o.Y && Math.Abs(p.X - mx) + Math.Abs(p.Z - mz) > Math.Abs(o.X - mx) + Math.Abs(o.Z - mz)) low[i] = p; }
            return low.Where(p => p != null).Select(p => new Vec3d(p.X + .5, p.Y, p.Z + .5)).ToArray();
        }

        /// <summary>How much air there is below a spot. The first blocks it looks at one by one, so that treetops count. Further down it takes the game's own map of the land.</summary>
        static double Below(IBlockAccessor ba, Vec3d p)
        {
            var bp = new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y - .05), (int)Math.Floor(p.Z), 0); int top = ba.GetRainMapHeightAt(bp.X, bp.Z);
            for (int d = 0; d < 200 && bp.Y > 0; d++, bp.Y--)
            {
                if (d >= 24 && bp.Y > top) { bp.Y = top; if (top <= 0) break; }
                if (ba.GetBlock(bp, BlockLayersAccess.MostSolid).CollisionBoxes is { Length: > 0 } || ba.GetBlock(bp, BlockLayersAccess.Fluid).IsLiquid()) return Math.Max(0, p.Y - (bp.Y + 1));
            }
            return 200;
        }

        /// <summary>The air below the middle of the keel.</summary>
        public double Height(IBlockAccessor ba)
        {
            var com = Body.LocalCenterOfMass;
            var keel = Body.LocalToWorld(new Vec3d(com.X, low, com.Z));
            var bp = new BlockPos((int)Math.Floor(keel.X), (int)Math.Floor(keel.Y - 0.05), (int)Math.Floor(keel.Z), 0);
            for (int d = 0; d < 200 && bp.Y > 0; d++, bp.Y--)
            {
                var b = ba.GetBlock(bp, BlockLayersAccess.MostSolid);
                if (b.CollisionBoxes is { Length: > 0 } || ba.GetBlock(bp, BlockLayersAccess.Fluid).IsLiquid()) return Math.Max(0, keel.Y - (bp.Y + 1));
            }
            return 200;
        }
    }
}
