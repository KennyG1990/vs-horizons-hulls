using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AtlasCore.Api;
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
        public const string BowTag = "horizonshulls.bow", FlyingTag = "horizonshulls.flying", AnchorTag = "horizonshulls.anchor", SetTag = "horizonshulls.set";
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
        double steam, hold = double.NaN, bias, landing, brace, capstan, lastClimb, felt, resist, unsaved, clock;
        int asked;
        string set = "";
        public readonly Steersman Man;
        readonly Dictionary<string, (double Speed, double Angle)> shafts = new();
        (Vec3d At, double Rope)? anchor;

        // What it is made of.
        long version = -1;
        public Shafts Drive { get; private set; } = new();
        List<BlockPos> burners = new(), rudders = new();
        List<(BlockPos At, double Share)> sails = new();
        BlockPos capstanAt;
        double length = 10;
        int low;
        /// <summary>From the middle of its weight down to its lowest plank.</summary>
        public double Keel => Body.LocalCenterOfMass.Y - low;
        public double Low => low;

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
            var bags = new List<IGasBag>(Body.Bags); double mass = Body.Mass;
            foreach (var b in balloons) { bags.AddRange(b.Bags); mass += b.Mass; }
            (Bags, Mass) = (bags, mass);
        }

        public Ship(ISubGridBody body, BlockFacing bow, IAtlasPhysicsApi atlas)
        {
            (Body, Bow, this.atlas) = (body, bow, atlas);
            LookUp(1);
            Flying = body.Tags.ContainsKey(FlyingTag);
            if (body.Tags.TryGetValue(AnchorTag, out var a) && a.Split(';') is { Length: 4 } n)
            {
                double N(int i) => double.Parse(n[i], CultureInfo.InvariantCulture);
                anchor = (new Vec3d(N(0), N(1), N(2)), N(3));
            }
            Man = new Steersman(this);
            Look(); version = -1;          // wings are measured from the live blocks, which only the first step can reach
            if (body.Tags.TryGetValue(SetTag, out set)) Recall(set);
        }

        /// <summary>Rudder, steam and holds survive a restart: the ship flies on as it was set.</summary>
        void Recall(string s)
        {
            var n = s.Split(';').Select(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : double.NaN).ToArray();
            if (n.Length < 8) return;
            double? Maybe(double d) => double.IsNaN(d) ? null : d;
            (Steer, Throttle, Trim, hold) = (n[0], n[1], n[2], n[3]);
            Rudder = Steer * RudderMost;
            (Man.Heading, Man.Speed) = (Maybe(n[4]), Maybe(n[5]));
            if (!double.IsNaN(n[6])) Man.Place = new Vec3d(n[6], 0, n[7]);
        }

        void Remember(double dt)
        {
            if ((unsaved += dt) < 2) return;
            unsaved = 0;
            var now = string.Join(";", new[] { Man.On.HasFlag(Holds.Heading) || Man.Place != null ? 0 : Steer, Man.Place != null ? 0 : Man.Speed != null ? Math.Round(Throttle, 1) : Throttle, Trim, hold, Man.Heading ?? double.NaN, Man.Speed ?? double.NaN, Man.Place?.X ?? double.NaN, Man.Place?.Z ?? double.NaN }
                .Select(d => d.ToString("0.###", CultureInfo.InvariantCulture)));
            if (now == set) return;
            set = now;
            Body.SetTag(SetTag, now);
        }

        public static double Wrap(double a) => GameMath.Mod(a + Math.PI, GameMath.TWOPI) - Math.PI;

        public static Ship From(ISubGridBody body, IAtlasPhysicsApi atlas) =>
            body.Tags.TryGetValue(BowTag, out var code) && BlockFacing.FromCode(code) is { } bow ? new Ship(body, bow, atlas) : null;

        public bool HasEngine => Drive.All.Any(s => s.Propellers.Count > 0 || s.Rotors.Any(r => r.Side.IsHorizontal));
        public bool HasRudder => rudders.Count > 0;
        public bool HasSails => sails.Count > 0;
        public double Canvas => sails.Count == 0 ? 0 : sails.Average(s => s.Share);
        /// <summary>It has a balloon and something to heat it with.</summary>
        public bool Balloon => burners.Count > 0 && Bags.Count > 0;
        public bool CanFly => Balloon || HasRotors;
        public bool Anchored => anchor != null;
        /// <summary>Length of the anchor rope that is out, in blocks.</summary>
        public double AnchorRope => anchor?.Rope ?? 0;
        public double Lift => Bags.Sum(b => b.LiftKg);
        /// <summary>What a push has to get going: the ship, its balloons and all the air in and around them.</summary>
        public double Moves { get { double kg = Body.Moves; foreach (var b in balloons) kg += b.Moves; return kg; } }
        /// <summary>What its propellers push with when the ship stands still and the valve is wide open, in newtons.</summary>
        public double MostThrust { get { double f = 0, D = PropellerSize, rho = Body.SubmergedBlocks > 0 && !Flying ? 1000 : Body.AirDensity; foreach (var s in Drive.All) if (s.Engines.Count > 0 && s.Propellers.Count > 0) { double n = Math.Min(Fastest / GameMath.TWOPI, Math.Pow(s.Engines.Count * EnginePower / (s.Propellers.Count * .085 * rho * Math.Pow(D, 5)), 1 / 3.0)); f += s.Propellers.Count * .13 * rho * n * n * Math.Pow(D, 4); } return f; } }
        /// <summary>How fast the rudders, hard over, can change the turn right now, in radians a second each second.</summary>
        public double TurnPower
        {
            get
            {
                double arm = 0; foreach (var p in rudders) { double dx = p.X + .5 - Body.LocalCenterOfMass.X, dz = p.Z + .5 - Body.LocalCenterOfMass.Z; arm += Math.Abs(dx * Bow.Normali.X + dz * Bow.Normali.Z); }
                double part = Body.SubmergedBlocks > 0 && !Flying ? 1000.0 / Blade.Length : Body.AirDensity, turns = Body.Inertia.Y; foreach (var b in balloons) turns += b.Inertia.Y; return .5 * part * RudderArea * RudderFlow * RudderFlow * 1.2 * arm / Math.Max(1, turns);
            }
        }
        public double MostLift => Bags.Sum(b => b.MostLiftKg);
        /// <summary>How much warmer than the air around the burners can keep the balloon.</summary>
        public double Warmer => Bags.Count == 0 ? 0 : BurnerPower * burners.Count / Math.Max(1, Bags.Sum(b => b.LossPerDegree));
        public double Celsius => Bags.Count == 0 ? Body.OutsideCelsius : Bags.Max(b => double.IsNaN(b.Celsius) ? 0 : b.Celsius);
        Vec3d AllDrag { get { var d = Body.Drag; foreach (var b in balloons) d = d + b.Drag; return d; } }
        public double Drag { get { var f = Forward; var d = AllDrag; return -(d.X * f.X + d.Y * f.Y + d.Z * f.Z); } }
        public double ShaftSpeed => shafts.Count == 0 ? 0 : shafts.Values.Max(s => Math.Abs(s.Speed));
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
        public bool HasBoard { get; private set; }
        /// <summary>The height it keeps, measured at the keel, or not a number while it climbs, sinks or lies still.</summary>
        public double HeldHeight => Flying ? hold : double.NaN;
        /// <summary>How warm the air in the bag has to be to carry the ship.</summary>
        public double NeedsCelsius { get { double per = Bags.Sum(b => b.LiftPerDegreeKg); return per < 1 ? 0 : Celsius + (Mass - Lift) / per; } }

        /// <summary>A hand on a control takes it back from the clockwork, and only that one. Says what it was doing.</summary>
        public Holds SetRudder(double share) { Steer = GameMath.Clamp(share, -1, 1); return Man.Release(Holds.Heading | Holds.Place); }
        public Holds SetSteam(double share) { Throttle = GameMath.Clamp(share, -.5, 1); Body.Wake(); return Man.Release(Holds.Speed | Holds.Place); }

        void Look()
        {
            if (version == Body.BlocksVersion) return;
            version = Body.BlocksVersion;
            var cells = Body.GetBlockPositions();
            Drive = Shafts.Find(cells, Body.GetBlockCode);
            burners = new(); rudders = new(); sails = new(); capstanAt = null; HasSteersman = HasBoard = false; var roots = new List<BlockPos>(); var smooth = new HashSet<(int X, int Y, int Z)>();
            int lo = int.MaxValue, hi = int.MinValue;
            low = cells.Count == 0 ? 0 : cells.Min(p => p.Y);
            foreach (var p in cells)
            {
                int along = Bow.Axis == EnumAxis.X ? p.X : p.Z;
                lo = Math.Min(lo, along); hi = Math.Max(hi, along);
                string c = Body.GetBlockCode(p.X, p.Y, p.Z);
                if (c == null || !c.StartsWith("horizonshulls:")) continue;
                if (c.StartsWith("horizonshulls:burner")) burners.Add(p);
                else if (c.StartsWith("horizonshulls:rudder")) rudders.Add(p);
                else if (c.StartsWith("horizonshulls:sail-")) sails.Add((p, c.Contains("-full-") ? 1 : c.Contains("-half-") ? .5 : 0));
                else if (c.StartsWith("horizonshulls:capstan")) capstanAt = p;
                else if (c.StartsWith("horizonshulls:steersman")) HasSteersman = true;
                else if (c.StartsWith("horizonshulls:instruments")) HasBoard = true;
                else if (c.StartsWith("horizonshulls:wingroot-")) { roots.Add(p); smooth.Add((p.X, p.Y, p.Z)); }
                else if (c.StartsWith("horizonshulls:stubwing-") || c.StartsWith("horizonshulls:nacelle-")) smooth.Add((p.X, p.Y, p.Z));
            }
            Wings(roots); foreach (var m in wings) foreach (var c in m.Cells) smooth.Add((m.At.X + c.X, m.At.Y + c.Y, m.At.Z + c.Z)); Body.SetOwnWind(smooth);          // wings and nacelles are smooth: the wind on them is worked out by their shape
            if (!HasSteersman) Man.Release(Holds.Heading | Holds.Speed | Holds.Place);
            length = Math.Max(1, hi - lo + 1);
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
        public void Work(double dt, ICoreServerAPI api)
        {
            this.api = api; rotorClock += dt; Carry(dt);
            Look();
            LookUp(dt);
            var fwd = Forward;
            var v = Body.LinearVelocity;
            Speed = v.X * fwd.X + v.Y * fwd.Y + v.Z * fwd.Z;
            WindSpeed = Body.Wind.Length();
            WindAlong = WindSpeed < .01 ? 0 : (Body.Wind.X * fwd.X + Body.Wind.Z * fwd.Z) / WindSpeed;

            Man.Work(dt);
            Rudder += GameMath.Clamp(Steer * RudderMost - Rudder, -1.1 * dt, 1.1 * dt);
            Heat(dt, api.World.BlockAccessor);
            var wash = Engines(dt, api.World.BlockAccessor);
            bool resting = Body.IsSleeping && Row == 0 && !Back && Throttle == 0;
            if (!resting)
            {
                Rudders(wash, api.World.BlockAccessor);
                Oars();
            }
            Wind(dt, fwd);
            Glide(dt, api.World.BlockAccessor);
            Anchor(dt);

            Remember(dt);

            Body.SetSignal("rudder", Rudder);
            Body.SetSignal("flame", Flame);
            Body.SetSignal("vent", Vent);
            Body.SetSignal("steam", Drive.All.Count == 0 ? 0 : .15 + .85 * Math.Abs(steam));
            if (Man.On != Holds.None) clock += dt * (.8 + 3 * Math.Abs(Steer * RudderMost - Rudder));
            Body.SetSignal("clock", clock % (GameMath.TWOPI * 100));
            Body.SetSignal("brace", brace);
            Body.SetSignal("capstan", capstan);
            double fill = Bags.Count == 0 ? 0 : GameMath.Clamp((Celsius - Body.OutsideCelsius) / 60, 0, 1);
            Body.SetSignal("fill", fill);
            foreach (var b in balloons) b.SetSignal("fill", fill);
        }

        bool UnderWater(Vec3d p, IBlockAccessor ba) => Body.SubmergedBlocks > 0 && ba.GetBlock(new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z), 0), BlockLayersAccess.Fluid).IsLiquid();

        // ------------------------------------------------------------ hot air

        /// <summary>
        /// The burner's governor. All it can do is open the gas valve or the vent at the top of the bag. It works out how warm the air would have to be
        /// for the ship to climb, sink or stay level, and gets there as fast as the flame and the vent allow. Too much weight or thin air, and it can't.
        /// </summary>
        void Heat(double dt, IBlockAccessor ba)
        {
            Flame = Vent = 0;
            if (!Balloon) { if (HasRotors) Hover(dt, ba); else if (Flying) SetFlying(false); return; }
            if (!Flying) Aloft(dt);
            double rise = Climb != 0 ? 0 : Trim;                                       // a steady climb or sink that somebody set
            TooHeavy = (Climb > 0 || rise > 0) && MostLift + MostRaised < Mass * 1.01;
            if (!Flying && (Climb > 0 || rise > 0) && !TooHeavy) SetFlying(true);

            double degrees; double warms = Bags.Sum(b => b.JoulesPerDegree), leaks = Bags.Sum(b => b.LossWatts), per = Math.Max(.1, Bags.Sum(b => b.LiftPerDegreeKg));
            if (Flying)
            {
                Body.Wake();
                // A balloon answers late: many tonnes of air have to get going, and warming it takes much longer than letting it out. So the governor asks for a speed that grows with the way still to go,
                // looks at the speed it will have once the flame or the flap has taken today's push away again, and works out which warmth makes up the difference. What pulls on the ship and is not aboard, a load on a rope or people, it feels.
                double y = Body.Position.Y - Keel, vy = Body.LinearVelocity.Y, want, drag = AllDrag.Y, moves = Moves, known = (Lift + Raised + Winged - Mass) * G + drag;     // measured at the keel: the middle of the weight moves with every crate
                if (Math.Abs(vy) > .3) resist += (Math.Abs(drag) / (vy * vy) - resist) * Math.Min(1, 2 * dt);
                felt += (GameMath.Clamp((vy - lastClimb) / dt * moves - known, -Mass * G, Mass * G) - felt) * Math.Min(1, dt); lastClimb = vy;
                if (Climb != 0) { hold = double.NaN; asked = Climb; want = Climb > 0 ? 2 : -2; }
                else
                {
                    if (rise != 0) hold = double.NaN;
                    else if (double.IsNaN(hold))
                    {
                        // Level off where the climb runs out by itself. Let go before the ship is off the ground, and it still lifts off, to three blocks up.
                        hold = y + vy * 11; double air = Height(ba);
                        if (air < 1.5 && asked > 0) hold = y + 3 - air;
                        else if (air < .5 && asked < 0) { SetFlying(false); return; }
                    }
                    want = rise != 0 ? rise : GameMath.Clamp((hold - y) * .12, -1.2, 1.2);
                }
                double up = Math.Max(1e-4, (BurnerPower * burners.Count - leaks) / warms * per * G / moves), down = Math.Max(1e-4, (Opening * (Celsius - Body.OutsideCelsius) + leaks / warms) * per * G / moves);      // how quickly the push can grow, either way
                double now = (known + felt) / moves, lacks = want - vy - now * Math.Abs(now) / (2 * (now < 0 ? up : down)), push = Math.Sign(lacks) * Math.Min(.2, Math.Min(Math.Sqrt(1.6 * (lacks > 0 ? up : down) * Math.Abs(lacks)), .8 * Math.Abs(lacks)));
                if (Climb == 0 && Math.Abs(want - vy) < .5) bias = GameMath.Clamp(bias + (want - vy) * dt * .004, -.02, .02);
                double lift = Mass - Raised - Winged + ((push + bias) * moves + resist * want * Math.Abs(want) - felt) / G;
                degrees = (lift - Lift) / per;
                bool ground = Body.OnGround || Body.SubmergedBlocks > 2;
                landing = (Climb < 0 || rise < 0) && ground ? landing + dt : 0;
                if (landing > .6) { SetFlying(false); Trim = 0; }
            }
            else degrees = Bags.Max(b => b.Celsius) > Body.OutsideCelsius + 3 ? -100 : 0;            // landed: let the hot air out and sit firmly
            if (!Flying && balloons.Count > 0) return;

            double watts = warms * degrees + (Flying ? leaks : 0);
            Flame = GameMath.Clamp(watts / (BurnerPower * burners.Count), 0, 1);
            if (degrees < -.15) Vent = GameMath.Clamp(-degrees / 3, 0, 1);
            foreach (var bag in Bags)
            {
                double share = bag.JoulesPerDegree / warms;
                if (Flame > 0) bag.AddHeat(BurnerPower * burners.Count * Flame * share * dt);
                if (Vent > 0) bag.Vent(Opening * Vent * dt);
            }
        }

        /// <summary>A balloon on ropes has to hold itself up over a ship that lies still. A small flame does it: the air in it carries the cloth, and just keeps the ropes tight.</summary>
        void Aloft(double dt)
        {
            foreach (var b in balloons)
                foreach (var bag in b.Bags)
                {
                    if (double.IsNaN(bag.Celsius)) continue;
                    double part = bag.Volume / b.Bags.Sum(x => x.Volume), degrees = (b.Mass * 1.25 * part - bag.LiftKg) / Math.Max(.1, bag.LiftPerDegreeKg);
                    if (degrees < -.5) { bag.Vent(Opening * GameMath.Clamp(-degrees / 8, 0, 1) * dt); Vent = 1; continue; }
                    // The crew fills it before they cast off, so the first time it is warm at once.
                    double watts = bag.JoulesPerDegree * degrees / .5 + bag.LossWatts, most = filling ? double.MaxValue : BurnerPower * burners.Count * part;
                    bag.AddHeat(filling ? bag.JoulesPerDegree * Math.Max(0, degrees) : GameMath.Clamp(watts, 0, most) * dt);
                    Flame = Math.Max(Flame, filling ? .3 : GameMath.Clamp(watts / most, 0, 1));
                }
            if (filling && balloons.Any(b => b.Bags.Any(g => !double.IsNaN(g.Celsius)))) filling = --fillFor > 0;
        }
        bool filling; int fillFor;
        /// <summary>Just cast off: the balloons on its ropes are full of warm air already.</summary>
        public void Fill() => (filling, fillFor) = (true, 20);

        void SetFlying(bool on)
        {
            Flying = on;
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
            // In the air the second half of the steam comes on slowly. She hangs from her balloon like a lamp, and a sudden full pull swings her nose up twice as far as a steady one.
            double open = Flying && Math.Abs(steam) >= .5 && Math.Abs(Throttle) > Math.Abs(steam) ? .05 : .6; steam += GameMath.Clamp(Throttle - steam, -open * dt, open * dt);
            Thrust = Raised = Shakes = 0; Level(dt);
            const double D = PropellerSize;
            foreach (var shaft in Drive.All)
            {
                shafts.TryGetValue(shaft.Key, out var s);
                double w = s.Speed, load = 0, swung = 0;
                foreach (var (at, side, hand) in shaft.Propellers)
                {
                    double pace = Math.Abs(hand), turns = w * pace / GameMath.TWOPI * D;          // tip travel per turn times turns, blocks per second
                    var hub = Body.LocalToWorld(Middle(at)); var ahead = Body.DirectionToWorld(new Vec3d(side.Normali.X, side.Normali.Y, side.Normali.Z));
                    bool wet = UnderWater(hub, ba); double rho = wet ? 1000 : Body.AirDensity;
                    var u = Body.VelocityAt(hub) - (wet ? new Vec3d() : Body.Wind);
                    double inflow = u.X * ahead.X + u.Y * ahead.Y + u.Z * ahead.Z;
                    // Thrust and torque of a real two- to three-bladed propeller: less thrust the faster it already moves through the air.
                    double thrust = .13 * rho * D * D * Math.Abs(turns) * (turns - inflow / 1.25);
                    double torque = .085 * rho * D * D * D / GameMath.TWOPI * (turns * Math.Abs(turns) - inflow * Math.Abs(inflow) / (1.35 * 1.35) * (turns >= 0 ? 1 : -1));
                    load += torque * pace; swung += PropellerInertia * pace * pace;
                    if (Math.Abs(thrust) > 5)
                    {
                        Body.AddForce(ahead * thrust, hub);
                        Body.AddTorque(ahead * (-Math.Sign(hand) * torque));                     // whatever turns the air one way is itself pushed the other way
                        Thrust += thrust * (ahead.X * Forward.X + ahead.Y * Forward.Y + ahead.Z * Forward.Z);
                        double push = inflow * Math.Abs(inflow) + 2 * thrust / (rho * Math.PI * D * D / 4), stream = Math.Sign(push) * Math.Sqrt(Math.Abs(push)) - inflow;
                        wash.Add((hub, ahead * -1, stream));
                    }
                }
                foreach (var r in shaft.Rotors) Turn(r.At, r.Side, r.Hand, w, s.Angle, dt, ba, wash, ref load, ref swung);
                double engines = 0, valve = shaft.Lifts ? Raise : steam;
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
            return wash;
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
                bool wet = UnderWater(at, ba);
                var flow = (wet ? new Vec3d() : Body.Wind) - Body.VelocityAt(at);
                foreach (var (hub, aft, stream) in wash)
                {
                    var d = at - hub; double behind = d.X * aft.X + d.Y * aft.Y + d.Z * aft.Z;
                    if (behind > 0 && behind < 5 && d.LengthSq() - behind * behind < 2.2 * 2.2) flow = flow + aft * (stream * .85);
                }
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
                // The blade is three blocks tall. On a boat only its foot is in the water, and that is where the push is.
                foreach (double up in Blade)
                {
                    var part = Body.LocalToWorld(new Vec3d(p.X + .5 + aftL.X * .5, p.Y + up, p.Z + .5 + aftL.Z * .5)); bool under = UnderWater(part, ba); var past = (under ? new Vec3d() : Body.Wind) - Body.VelocityAt(part);
                    double speed = past.Length(); if (speed < .02) continue;
                    Body.AddForce(n * (.5 * (under ? 1000 : Body.AirDensity) * RudderArea / Blade.Length * speed * speed * Board((past.X * n.X + past.Y * n.Y + past.Z * n.Z) / speed)), part);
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
            Body.SetTag(AnchorTag, null);
            Body.Wake();
        }

        void Anchor(double dt)
        {
            if (anchor is not { } a) { capstan *= Math.Exp(-dt); return; }
            capstan = Math.Min(12, capstan + 9 * dt);
            var from = Hawse; var pull = a.At - from; double dist = pull.Length(), over = dist - a.Rope;
            if (over <= 0 || dist < .01) return;
            pull = pull * (1 / dist);
            var v = Body.VelocityAt(from);
            double leaving = -(v.X * pull.X + v.Y * pull.Y + v.Z * pull.Z), heavy = Body.Moves, force = heavy * (3 * over + 2 * leaving);          // it has to stop the air in and around a balloon as well
            if (force > 1) Body.AddForce(pull * Math.Min(force, Math.Max(Mass * 8, heavy * 2.5)), from);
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
