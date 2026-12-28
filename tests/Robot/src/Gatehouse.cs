using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace HullsRobot
{
    /// <summary>A drawbridge with a windmill on its winch, for a player to work by hand: the lever, the brake screw, and what they look like.</summary>
    public sealed partial class Robot
    {
        internal static ISubGridBody deck; internal static BlockPos far; internal static Guid loose;
        IEnumerable<double> Gatehouse()
        {
            tour = null; fresh = null; deck = null; Clear(); Calm(); Blow(_ => new Vec3d()); Gale(.6); yield return .5; var ba = sapi.World.BlockAccessor; var b = Span(40, 0, Halves, StoneTail, up: 78); var r = Chain(b, 1); var w = b.Winches[0].At; var who = b.Winches[0].By; string why = "";
            ba.SetBlock(h.Id("game:windmillrotor-wood-north"), w.AddCopy(0, 0, -6)); var axle = sapi.World.GetBlock(new AssetLocation("game:woodenaxle-ns")); for (int z = -5; z < 0; z++) axle.TryPlaceBlock(sapi.World, who.Player, new ItemStack(axle), new BlockSelection { Position = w.AddCopy(0, 0, z), Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 0, .5) }, ref why); yield return .5;
            var rotor = ba.GetBlockEntity(w.AddCopy(0, 0, -6))?.GetBehavior<BEBehaviorWindmillRotor>(); var len = typeof(BEBehaviorWindmillRotor).GetField("sailLength", (System.Reflection.BindingFlags)62); var block = (BlockWinch)ba.GetBlock(w); block.tryConnect(sapi.World, who.Player, w, WinchPower.End(block)); block.tryConnect(sapi.World, who.Player, w, WinchPower.End(block).Opposite);
            // a second one on the grass, with a loose end to run off with
            far = At(-34, 30).UpCopy(); while (ba.GetBlock(far).Id != 0) far.Up(); while (ba.GetBlock(far.DownCopy()).Id == 0) far.Down(); ba.SetBlock(block.Id, far); var hand = Person("spinner", 990031); hand.Body.Pos.SetPos(far.X - 1, far.Y, far.Z + .5); hand.Slot.Itemstack = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax"))).Roll(30); var fs = new BlockSelection { Position = far, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) }; block.OnBlockInteractStart(sapi.World, hand.Player, fs); block.OnBlockInteractStop(.1f, sapi.World, hand.Player, fs); loose = (ba.GetBlockEntity(far) as WinchEntity)?.Rope?.Id ?? default;
            // somewhere to stand behind it
            for (int x = -3; x <= -1; x++) for (int z = -1; z <= 1; z++) ba.SetBlock(h.Id("game:planks-aged-ud"), w.AddCopy(x, -1, z)); fresh = w; deck = b.Deck; tour = new List<(string, Vec3d, Vec3d)>(); for (double t = 0; t < 260; t += .5) { if (rotor != null) len.SetValue(rotor, 4); yield return .5; }
            gale = double.NaN;
        }
    }

    public sealed partial class Robot
    {
        /// <summary>Down on ten different spots, made blocks, launched again, up again: the balloon has to come along every time.</summary>
        IEnumerable<double> Relaunched()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; Room(); var c = At(45, 0); h.Airship(c, 1, 0, true); int ropes = atlas.Ropes.Count; bool ok = yard.CastOff(null, c.AddCopy(6, 1, 0), out var s); s.RaiseAnchor(); Up(s, 12); int went = 0;
            var spots = new (string What, double X, double Z)[] { ("water", 45, 0), ("water, by the jetty", 24, 9), ("across the rim of the pool", 55, -24.5), ("on the rim, bow at the cliff", 87, -26), ("on the rim, bow over the cliff", 89, -26), ("balanced on the wall", 80.7, -26.5), ("along the cliff", 88, -27), ("under the cliff, on land", 97, -30), ("on land", 60, -38), ("on land, across the rim", 60, 25), ("far bank", 100, 8) };
            foreach (var (what, x, z) in spots)
            {
                if (s.Balloons.Count == 0 || Tilt(s.Body) > 25) { Clear(); yield return .1; Room(); h.Airship(c, 1, 0, true); yard.CastOff(null, c.AddCopy(6, 1, 0), out s); s.RaiseAnchor(); Up(s, 12); } var bag = s.Balloons[0];
                { var p = s.Body.Position.Clone(); foreach (var b in new List<ISubGridBody>(s.Balloons) { s.Body }) { Place(b, b.Position.AddCopy(h.O.X + x - p.X, h.Surface + 22 - p.Y, h.O.Z + z - p.Z)); b.LinearVelocity = new Vec3d(); } } Run(5); s.Climb = -1; for (int i = 0; i < 160 && s.Flying; i++) Run(1); s.Climb = 0; Run(20); int had = s.Body.BlockCount; string lies = $"{had} blocks, {s.Body.Mass:0} kg, lay at {s.Body.Position.X - h.O.X:0.0} {s.Body.Position.Y - h.Surface:0.0} {s.Body.Position.Z - h.O.Z:0.0} turned {HeadingOf(s.Body):0} tilt {Tilt(s.Body):0.0}, balloon {s.Balloons.FirstOrDefault()?.Position.SubCopy(s.Body.Position):0.0}";
                var at = s.Body.LocalToWorld(new Vec3d(.5, .5, .5)); var told = Person("mooring hand", 990051); bool laid = yard.LayUp(told.Player, s); yield return .2; if (!laid) { Log($"  {what}: cannot be laid up there, {lies}, told {told.Told.LastOrDefault()}"); if (Tilt(s.Body) < 25 && s.Balloons.Count == 1) Up(s, 12); continue; }
                BlockPos cap = null; ba.WalkBlocks(at.AsBlockPos.AddCopy(-9, -5, -9), at.AsBlockPos.AddCopy(9, 5, 9), (b, bx, by, bz) => { if (b.Code?.ToString() == "horizonshulls:capstan") cap = new BlockPos(bx, by, bz, 0); }); int tied = atlas.Ropes.Count(r => r.A.Tie == RopeTie.World && r.B.Tie == RopeTie.World); ok = cap != null && yard.CastOff(null, cap, out s); if (!ok || s.Balloons.Count != 1) { Check($"{what}: launched again with its balloon", false, $"launched {ok}, capstan {cap}, balloons {s?.Balloons.Count}, {tied} of {ropes} ropes tied to blocks, now {string.Join(" ", atlas.Ropes.Select(r => $"{r.A.Tie}-{r.B.Tie}"))}, {lies}"); yield break; }
                int torn = 0; bag = s.Balloons[0]; void Tore(IRope one, IRope two) { if (torn++ < 2) Log($"  TORE: strain {one.Strain:0.00} {two.Strain:0.00}, lengths {one.Length:0.00} {two.Length:0.00}, hull at {s.Body.Position.X - h.O.X:0.0} {s.Body.Position.Y - h.Surface:0.0} {s.Body.Position.Z - h.O.Z:0.0} moves {s.Body.LinearVelocity.Length():0.00} tilt {Tilt(s.Body):0.0}, balloon at {bag.Position.X - h.O.X:0.0} {bag.Position.Y - h.Surface:0.0} {bag.Position.Z - h.O.Z:0.0} moves {bag.LinearVelocity.Length():0.00} tilt {Tilt(bag):0.0}, air {s.Celsius:0}, lifts {s.Lift:0} of {s.Mass:0} kg"); } atlas.RopeBroke += Tore;
                s.RaiseAnchor(); double y0 = s.Body.Position.Y; Up(s, 12); int longer = 0; for (; longer < 120 && s.Balloons.Count == 1 && s.Height(ba) <= 8; longer++) { s.Climb = 1; Run(1); } s.Climb = 0;      /* she may have slid off the rim first, or hang over the cliff: then it takes her longer */ atlas.RopeBroke -= Tore; lies = $"now {s.Body.BlockCount} blocks, {s.Body.Mass:0} kg, was " + lies; bool good = s.Balloons.Count == 1 && torn == 0 && s.Height(ba) > 8 && s.Body.BlockCount == had; /* off a rim she may slide down first, and climb from there */ if (what.StartsWith("balanced")) { Log($"  {what}: {torn} ropes torn, {s.Height(ba):0.0} up, {lies}"); if (s.Balloons.Count == 0) { Clear(); yield return .1; Room(); h.Airship(c, 1, 0, true); yard.CastOff(null, c.AddCopy(6, 1, 0), out s); s.RaiseAnchor(); Up(s, 12); } continue; } Check($"{what}: down, blocks, launched and up again", good, $"{torn} ropes torn, {s.Body.Position.Y - y0:0.0} higher, {s.Height(ba):0.0} above what is below, {longer} s longer, balloons {s.Balloons.Count}, {lies}"); if (!good && s.Balloons.Count == 0) { Clear(); yield return .1; Room(); h.Airship(c, 1, 0, true); yard.CastOff(null, c.AddCopy(6, 1, 0), out s); s.RaiseAnchor(); Up(s, 12); } went++; yield return .05;
            }
            // Dedicated #39 regression: a boat moored flush against a wooden jetty lays up with a block of water between them and never takes the jetty along.
            Clear(); yield return .1;
            {
                var jetty = new List<BlockPos>();
                int jx0 = h.O.X + 40, jx1 = h.O.X + 58, jz = h.O.Z - 4;
                int planks = h.Id("game:planks-aged-ud"), post = h.Id("game:log-placed-oak-ud");
                // Launch the boat in open water first so building the boat never overlaps the jetty.
                var boat = Launch(50, -14, 6, out int builtCount); Run(8);
                for (int x = jx0; x <= jx1; x++)
                {
                    var top = new BlockPos(x, h.Surface + 1, jz, 0); ba.SetBlock(planks, top); jetty.Add(top);
                    if ((x - jx0) % 4 == 0) for (int y = h.Surface - 2; y <= h.Surface; y++) { var p = new BlockPos(x, y, jz, 0); ba.SetBlock(post, p); jetty.Add(p); }
                }
                int maxZ = boat.Body.GetBlockPositions().Max(p => p.Z);
                var maxZWorld = boat.Body.LocalToWorld(new Vec3d(0, 0, maxZ + 1));
                double flushDz = (jz - 0.05) - maxZWorld.Z;
                Place(boat.Body, boat.Body.Position.AddCopy(0, 0, flushDz));
                boat.Body.LinearVelocity = new Vec3d(); boat.Body.AngularVelocity = new Vec3d();
                int beforeCount = boat.Body.BlockCount;
                var hand = Person("jetty-hand", 990052);
                bool laidFlush = yard.LayUp(hand.Player, boat); yield return .2;
                BlockPos capFlush = null;
                ba.WalkBlocks(new BlockPos(jx0 - 5, h.Surface - 2, jz - 16, 0), new BlockPos(jx1 + 5, h.Surface + 6, jz + 2, 0), (b, bx, by, bz) => { if (b.Code?.ToString() == "horizonshulls:capstan") capFlush = new BlockPos(bx, by, bz, 0); });
                HorizonsHulls.Ship afterBoat = null;
                bool relaunchedFlush = laidFlush && capFlush != null && yard.CastOff(null, capFlush, out afterBoat);
                int jettyLeft = jetty.Count(p => ba.GetBlock(p).Id != 0);
                Check("flush against a wooden jetty: lays up clear and never takes the jetty along", laidFlush && relaunchedFlush && afterBoat.Body.BlockCount == beforeCount && jettyLeft == jetty.Count,
                    $"laid={laidFlush}, relaunched={relaunchedFlush}, blocks {beforeCount}->{afterBoat?.Body.BlockCount}, jetty {jettyLeft}/{jetty.Count}");
                Clear();
                foreach (var p in jetty) ba.SetBlock(0, p);
                yield return .1;
            }
            // #39 edge 1: sewn-to-sewn edge-diagonal boat (planking next to planking on a diagonal edge must clear outerEdge).
            {
                int plankId = h.Id("horizonshulls:planking-oak");
                var boat = Launch(50, -14, 6, out _); Run(8);
                int maxZ = boat.Body.GetBlockPositions().Max(p => p.Z);
                int minY = boat.Body.GetBlockPositions().Min(p => p.Y);
                var edgeWorld = boat.Body.LocalToWorld(new Vec3d(0, minY, maxZ + 1));
                int ez = (int)Math.Floor(edgeWorld.Z) + 1, ey = (int)Math.Floor(edgeWorld.Y) - 1;
                var neighbor = new List<BlockPos>();
                for (int x = h.O.X + 44; x <= h.O.X + 56; x++) { var p = new BlockPos(x, ey, ez, 0); ba.SetBlock(plankId, p); neighbor.Add(p); }
                // Position the boat's outer bottom planking edge diagonally adjacent to `neighbor`.
                double dzDiag = (ez - 0.15) - boat.Body.LocalToWorld(new Vec3d(0, 0, maxZ + 1)).Z;
                Place(boat.Body, boat.Body.Position.AddCopy(0, 0, dzDiag));
                boat.Body.LinearVelocity = new Vec3d(); boat.Body.AngularVelocity = new Vec3d();
                int before = boat.Body.BlockCount;
                bool laid = yard.LayUp(null, boat); yield return .2;
                BlockPos cap = null;
                ba.WalkBlocks(new BlockPos(h.O.X + 35, h.Surface - 2, ez - 16, 0), new BlockPos(h.O.X + 65, h.Surface + 6, ez + 4, 0), (b, bx, by, bz) => { if (b.Code?.ToString() == "horizonshulls:capstan") cap = new BlockPos(bx, by, bz, 0); });
                HorizonsHulls.Ship after = null;
                bool rel = laid && cap != null && yard.CastOff(null, cap, out after);
                int intact = neighbor.Count(p => ba.GetBlock(p).Id == plankId);
                Check("sewn-to-sewn diagonal hull edge: lays up clear without fusing to neighbor planking", laid && rel && after.Body.BlockCount == before && intact == neighbor.Count,
                    $"laid={laid}, rel={rel}, blocks {before}->{after?.Body.BlockCount}, neighbor {intact}/{neighbor.Count}");
                Clear();
                foreach (var p in neighbor) ba.SetBlock(0, p);
                yield return .1;
            }
            // #39 edge 2: land-claim boundary — jetty on +Z and another player's protected claim on -Z must never shift into the claim.
            {
                int planks = h.Id("game:planks-aged-ud");
                var boat = Launch(50, -14, 6, out _); Run(8);
                int maxZ = boat.Body.GetBlockPositions().Max(p => p.Z);
                int minZ = boat.Body.GetBlockPositions().Min(p => p.Z);
                int jz = h.O.Z - 4;
                var jetty = new List<BlockPos>();
                for (int x = h.O.X + 40; x <= h.O.X + 58; x++) { var p = new BlockPos(x, h.Surface + 1, jz, 0); ba.SetBlock(planks, p); jetty.Add(p); }
                Place(boat.Body, boat.Body.Position.AddCopy(0, 0, (jz - 0.05) - boat.Body.LocalToWorld(new Vec3d(0, 0, maxZ + 1)).Z));
                boat.Body.LinearVelocity = new Vec3d(); boat.Body.AngularVelocity = new Vec3d();
                int boatMinZWorld = (int)Math.Floor(boat.Body.LocalToWorld(new Vec3d(0, 0, minZ)).Z);
                int boatMaxZWorld = (int)Math.Floor(boat.Body.LocalToWorld(new Vec3d(0, 0, maxZ)).Z);
                var claimBox = new Cuboidi(h.O.X + 36, h.Surface - 4, boatMinZWorld - 6, h.O.X + 64, h.Surface + 8, boatMinZWorld);
                var upperClaimBox = new Cuboidi(h.O.X + 36, h.Surface - 4, boatMaxZWorld + 2, h.O.X + 64, h.Surface + 8, boatMaxZWorld + 6);
                var claim = new LandClaim { OwnedByPlayerUid = "other-harbour-master", LastKnownOwnerName = "Stranger", Description = "Protected", ProtectionLevel = 1, Areas = new List<Cuboidi> { claimBox, upperClaimBox } };
                sapi.World.Claims.Add(claim);
                var visitor = Person("visitor-hand", 990053);
                bool laid = yard.LayUp(visitor.Player, boat); yield return .2;
                int insideClaim = 0;
                foreach (var cb in new[] { claimBox, upperClaimBox })
                    ba.WalkBlocks(new BlockPos(cb.X1, cb.Y1, cb.Z1, 0), new BlockPos(cb.X2 - 1, cb.Y2 - 1, cb.Z2 - 1, 0), (b, _, _, _) => { if (b.Code?.Domain == "horizonshulls") insideClaim++; });
                Check("claim-protected side (+Z and -Z boundaries): LayUp succeeds outside claims and never places blocks inside another player's claim", laid && insideClaim == 0,
                    $"laid={laid}, shipBlocksInsideClaim={insideClaim}");
                sapi.World.Claims.Remove(claim);
                Clear();
                ba.WalkBlocks(new BlockPos(h.O.X + 36, h.Surface - 2, jz - 20, 0), new BlockPos(h.O.X + 64, h.Surface + 6, jz + 4, 0), (b, bx, by, bz) => { if (b.Code?.Domain == "horizonshulls") ba.SetBlock(0, new BlockPos(bx, by, bz, 0)); });
                foreach (var p in jetty) ba.SetBlock(0, p);
                yield return .1;
            }
            // #39 edge 3: narrow wooden slip — non-flying boat surrounded on both sides stays in water (dy == 0), never lifted out of water into unlaunchable hovering.
            {
                int planks = h.Id("game:planks-aged-ud");
                var boat = Launch(50, -14, 5, out _); Run(8);
                int minZ = boat.Body.GetBlockPositions().Min(p => p.Z), maxZ = boat.Body.GetBlockPositions().Max(p => p.Z);
                int minY = boat.Body.GetBlockPositions().Min(p => p.Y);
                int keelBefore = (int)Math.Floor(boat.Body.LocalToWorld(new Vec3d(0, minY + .5, 0)).Y);
                int zSouth = (int)Math.Floor(boat.Body.LocalToWorld(new Vec3d(0, 0, maxZ + 1)).Z);
                int zNorth = (int)Math.Floor(boat.Body.LocalToWorld(new Vec3d(0, 0, minZ)).Z) - 1;
                var slip = new List<BlockPos>();
                for (int x = h.O.X + 42; x <= h.O.X + 58; x++)
                    foreach (int z in new[] { zNorth, zSouth })
                        for (int y = h.Surface; y <= h.Surface + 1; y++)
                        {
                            var p = new BlockPos(x, y, z, 0);
                            if (ba.GetBlock(p).Id == 0) { ba.SetBlock(planks, p); slip.Add(p); }
                        }
                boat.Body.LinearVelocity = new Vec3d(); boat.Body.AngularVelocity = new Vec3d();
                bool laid = yard.LayUp(null, boat); yield return .2;
                int keelAfter = int.MaxValue;
                ba.WalkBlocks(new BlockPos(h.O.X + 40, h.Surface - 3, zNorth - 2, 0), new BlockPos(h.O.X + 60, h.Surface + 6, zSouth + 2, 0), (b, bx, by, bz) => { if (b.Code?.Path.StartsWith("planking-") == true && by < keelAfter) keelAfter = by; });
                bool stayedInWater = laid && keelAfter <= keelBefore && ba.GetBlock(new BlockPos(h.O.X + 50, keelAfter - 1, (zNorth + zSouth) / 2, 0), BlockLayersAccess.Fluid).IsLiquid();
                Check("narrow wooden boat slip: stays at dy = 0 in the water rather than hovering out of water", stayedInWater,
                    $"laid={laid}, keelY {keelBefore}->{keelAfter}");
                Clear();
                ba.WalkBlocks(new BlockPos(h.O.X + 40, h.Surface - 3, zNorth - 2, 0), new BlockPos(h.O.X + 60, h.Surface + 6, zSouth + 2, 0), (b, bx, by, bz) => { if (b.Code?.Domain == "horizonshulls") ba.SetBlock(0, new BlockPos(bx, by, bz, 0)); });
                foreach (var p in slip) ba.SetBlock(0, p);
                yield return .1;
            }
            // #39 edge 4: 2,200+ block airship LayUp performance stays <= 50 ms on a server tick.
            {
                Clear(); Room(); yield return .1;
                var bigOrigin = new BlockPos(h.O.X + 45, h.Surface, h.O.Z, 0);
                h.Airship(bigOrigin, 1.35, 0, false);
                var cap0 = bigOrigin.AddCopy(6, 1, 0);
                bool cast = yard.CastOff(null, cap0, out var big);
                if (cast)
                {
                    big.RaiseAnchor(); Run(2);
                    big.Body.LinearVelocity = new Vec3d(); big.Body.AngularVelocity = new Vec3d();
                    int blocks = big.Body.BlockCount;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    bool laidBig = yard.LayUp(null, big);
                    double ms = sw.Elapsed.TotalMilliseconds;
                    Check("2,200+ block ship LayUp shift search stays within 50 ms server tick budget", laidBig && blocks >= 2200 && ms <= 50.0,
                        $"laid={laidBig}, blocks={blocks}, took={ms:0.0} ms");
                }
                else Check("2,200+ block ship launches for LayUp timing", false, $"CastOff failed");
                Clear();
                ba.WalkBlocks(new BlockPos(h.O.X + 10, h.Surface - 4, h.O.Z - 26, 0), new BlockPos(h.O.X + 85, h.Surface + 42, h.O.Z + 26, 0), (b, bx, by, bz) => { if (b.Code?.Domain == "horizonshulls" || b.Code?.Path.StartsWith("woodenaxle") == true || b.Code?.Path.StartsWith("angledgears") == true) ba.SetBlock(0, new BlockPos(bx, by, bz, 0)); });
                yield return .1;
            }
            Clear();
        }

        /// <summary>Altitude above ground beside a rock: the middle of the ship has thirty blocks of air below it, its side has two.</summary>
        IEnumerable<double> NearRocks()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .2; var ba = sapi.World.BlockAccessor; var s = Flyer(45, h.Surface + 1, 0); Up(s, 30); s.Body.IsAnchored = true; yield return .5; double middle = s.Height(ba), flat = s.Clearance(ba); Check("over open water both ways of measuring agree", Math.Abs(middle - flat) < .6 && middle > 20, $"below the middle {middle:0.0}, under the whole ship {flat:0.0}");
            // a rock as thin as a mast, under the side of the balloon, then under the bow of the hull, both ending two blocks below
            foreach (var (what, body) in new[] { ("the side of the balloon", s.Balloons.FirstOrDefault() ?? s.Body), ("the bow", s.Body) })
            {
                var cells = body.GetBlockPositions(); bool bag = what.Contains("balloon"); int z1 = cells.Max(p => p.Z), x1 = cells.Where(p => p.Y == cells.Min(q => q.Y)).Max(p => p.X); var edge = bag ? cells.Where(p => p.Z >= z1 - 2).OrderBy(p => p.Y).First() : cells.Where(p => p.X == x1).OrderBy(p => p.Y).First(); var at = body.LocalToWorld(new Vec3d(edge.X + .5, edge.Y, edge.Z + .5)); int top = (int)Math.Floor(at.Y) - 3, foot = h.Surface + 1; var put = new List<BlockPos>();
                for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) for (int y = foot; y <= top; y++) { var p = new BlockPos((int)Math.Floor(at.X) + x, y, (int)Math.Floor(at.Z) + z, 0); ba.SetBlock(h.Id("game:rock-granite"), p); put.Add(p); }
                yield return .3; double mid = s.Height(ba), agl = s.Clearance(ba), real = at.Y - (top + 1); var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 1000; i++) s.Clearance(ba); double us = watch.Elapsed.TotalMilliseconds; Check($"a rock under {what}: AGL is what is left there", Math.Abs(agl - real) < 1.5 && agl < 4 && (mid > 20 || !bag), $"AGL {agl:0.0}, really {real:0.0}, below the middle {mid:0.0}; one reading takes {us:0} millionths of a second"); foreach (var p in put) ba.SetBlock(0, p); yield return .2;
            }
        }

        /// <summary>The bridge of the harbour that newcomers get: blocks to begin with, up by the mill, down by its weight, and blocks again.</summary>
        IEnumerable<double> HarbourGate()
        {
            Clear(); Blow(_ => new Vec3d()); Gale(.6); yield return .5; var ba = sapi.World.BlockAccessor; var who = Person("guest", 990041); var f = new BlockPos(h.O.X + 10, h.Surface + 3, h.O.Z - 19, 0); h.Gate(f, who.Player); yield return 2;
            var w = f.AddCopy(-1, 9, 1); var winch = ba.GetBlockEntity(w) as WinchEntity; var r = winch?.Rope; Check("the harbour's bridge stands there as blocks, its chain on the winch, the windmill on the shaft", r != null && winch.Power is { Joined: true } && winch.Gear == 0 && ba.GetBlock(f.AddCopy(7, 0, 1)).Id != 0 && atlas.GetAllBodies().Count == 0, $"winch {winch != null}, chain {r?.Length:0.0} of {r?.Full:0.0}, joined {winch?.Power?.Joined}, {winch?.Power?.Turns:0} turns, bodies {atlas.GetAllBodies().Count}"); if (r == null) yield break;
            void Click(bool shift) { who.Body.Pos.SetPos(w.X - 1, w.Y, w.Z + .5); who.Body.Controls.ShiftKey = shift; var sel = new BlockSelection { Position = w, Face = BlockFacing.EAST, HitPosition = new Vec3d(1, .5, .5) }; var b = (BlockWinch)ba.GetBlock(w); b.OnBlockInteractStart(sapi.World, who.Player, sel); b.OnBlockInteractStop(.1f, sapi.World, who.Player, sel); who.Body.Controls.ShiftKey = false; }
            double Up() => atlas.GetAllBodies().FirstOrDefault(q => q.Name == "bridge") is { } d && d.DirectionToWorld(new Vec3d(1, 0, 0)) is var e ? Math.Atan2(e.Y, e.X) * GameMath.RAD2DEG : 0;
            for (int round = 1; round <= 2; round++)
            {
                double t = 0; Click(false); bool reels = winch.Gear == 1; while (winch.Gear == 1 && t < 60) { yield return .5; t += .5; } Check($"round {round}: a click, and the mill pulls it up", reels && Up() > 74 && winch.Gear == 0, $"in {t:0} s to {Up():0} degrees, {winch.Power.Turns:0} turns"); yield return 1;
                Click(true); t = 0; while (Up() > .5 && t < 30) { yield return .25; t += .25; } double down = t; while (atlas.GetAllBodies().Count > 0 && t < 60) { yield return .5; t += .5; } Check($"round {round}: Shift and a click, it comes down and is blocks again", down is > 4 and < 20 && atlas.GetAllBodies().Count == 0 && ba.GetBlock(f.AddCopy(7, 0, 1)).Id != 0, $"down in {down:0.0} s, blocks after {t:0} s"); if (winch.Gear != 0) Click(false); yield return .5;
            }
            atlas.RemoveRope(winch.Rope?.Id ?? default); for (int i = -14; i <= 13; i++) for (int k = -6; k <= 5; k++) for (int j = -2; j <= 14; j++) if (ba.GetBlock(f.AddCopy(i, j, k)).Id != 0) ba.SetBlock(0, f.AddCopy(i, j, k)); gale = double.NaN; yield return .2;
        }
    }

    public sealed partial class Hands
    {
        /// <summary>The beginner's guide on the front page, step by step, as somebody would who has never played: on foot, from the quay up to the winch, the bridge up and down, and then the ship.</summary>
        IEnumerable<double> Guide()
        {
            double w0 = 0; while (FindBlock("horizonshulls:engine", 24) == null && w0 < 40) { yield return .5; w0 += .5; } yield return 4; foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            var engine = FindBlock("horizonshulls:engine", 24); Check("a world named Harbour has the harbour in it", engine != null, $"{capi.World.SavegameIdentifier}"); if (engine == null) yield break;
            // the engine stands at x 8 of the harbour, one above the water, on its centre line
            Vec3d Q(double x, double y, double z) => engine.ToVec3d().Add(x - 8, y - 1, z); Look(Q(20, 6, 0)); foreach (var w in Shot("k0-first-sight", true)) yield return w; double floor = Me.Pos.Y; foreach (var w in Walk(() => Q(-4.5, 0, 4))) yield return w; foreach (var w in Walk(() => Q(-5, 0, -18.5))) yield return w; foreach (var w in Shot("k1-the-gate", true)) yield return w;
            foreach (var w in Walk(() => Q(7.4, 0, -18.5))) yield return w; Check("the half steps can be walked up", Me.Pos.Y - floor > 2.8, $"{Me.Pos.Y - floor:0.0} blocks up"); foreach (var w in Walk(() => Q(7.2, 0, -15.5), false, .2)) yield return w;
            string Here() => $" {Me.Pos.X - engine.X + 8:0.0},{Me.Pos.Y - floor:0.0},{Me.Pos.Z - engine.Z:0.0}"; Look(Q(9, 6, -15.5)); yield return .3; foreach (var w in Shot("k1b-the-ladder", true)) yield return w; Look(Q(9, 6, -15.5)); string trail = Here(); Key("walkforward", true); double t = 0; while (Me.Pos.Y - floor < 10.9 && t < 15) { yield return .1; t += .1; if ((int)(t * 10 + .5) % 10 == 0) trail += Here(); } Log($"on the ladder: {trail}, ladder {capi.World.BlockAccessor.GetBlock(Q(8.5, 5, -15.5).AsBlockPos).Code}"); yield return .2; Key("walkforward", false); Check("the ladder leads up to the winch", Me.Pos.Y - floor > 10.8, $"{Me.Pos.Y - floor:0.0} blocks up after {t:0.0} s"); foreach (var w in Walk(() => Q(6.8, 0, -15.5), false, .3)) yield return w; foreach (var w in Walk(() => Q(6.8, 0, -19.4), false, .3)) yield return w; foreach (var w in Walk(() => Q(7.7, 0, -19.4), false, .25)) yield return w;
            BlockPos p = null; for (int x = -4; x <= 4; x++) for (int y = -2; y <= 2; y++) for (int z = -4; z <= 4; z++) { var q = Me.Pos.AsBlockPos.AddCopy(x, y, z); if (capi.World.BlockAccessor.GetBlock(q).Code?.Path.StartsWith("winch") == true) p = q; } Check("the winch is within reach", p != null, $"{(p == null ? "none" : $"{p.ToVec3d().Add(.5, .5, .5).DistanceTo(Me.Pos.XYZ):0.0} blocks away")}"); if (p == null) yield break; WinchEntity W() => capi.World.BlockAccessor.GetBlockEntity(p) as WinchEntity;
            Vec3d drum = p.ToVec3d().Add(.4, .88, .6), screw = p.ToVec3d().Add(.5, .92, .13); Look(drum); yield return .5; foreach (var w in Shot("k2-at-the-winch", true)) yield return w; capi.SendChatMessage("/weather setw strongbreeze"); yield return 4; Look(drum); yield return .3; foreach (var w in Click()) yield return w; yield return 1.5; Check("a click, and the mill winds in", W().Gear == 1, $"lever {W().Gear}, shaft {W().Power?.Turns:0.0} turns a minute"); t = 0; double l0 = W().Rope?.Length ?? 0; while (W().Gear == 1 && t < 150) { yield return .5; t += .5; } Check("the bridge comes up and the winch locks by itself", W().Gear == 0 && W().Rope?.Length < 4, $"after {t:0} s, chain {l0:0.0} to {W().Rope?.Length:0.0}"); foreach (var w in Shot("k3-up", true)) yield return w;
            Look(drum); yield return .3; Key("sneak", true); yield return .2; foreach (var w in Click()) yield return w; Key("sneak", false); yield return 1.5;
            // from outside: the winch from close by, and the bridge half way down
            var stood = Me.Pos.XYZ.Clone(); IEnumerable<double> From(Vec3d eye, Vec3d at, string name) { capi.SendChatMessage(FormattableString.Invariant($"/tp ={eye.X:0.0} {eye.Y - 1.6:0.0} ={eye.Z:0.0}")); yield return .3; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; yield return .5; Look(at); yield return .4; Look(at); foreach (var w in Shot(name)) yield return w; }
            foreach (var w in From(Q(21.5, 8.5, -7), Q(12.5, 7, -19), "p1-bridge-half-way")) yield return w; foreach (var w in From(p.ToVec3d().Add(2.6, 1.7, 2.3), p.ToVec3d().Add(.5, .5, .4), "p2-winch")) yield return w; Me.Controls.IsFlying = false; capi.World.Player.WorldData.FreeMove = false; capi.SendChatMessage(FormattableString.Invariant($"/tp ={stood.X:0.0} {stood.Y + .1:0.0} ={stood.Z:0.0}")); yield return 1.5; t = 8; while ((W().Rope?.Length ?? 99) < 11 && t < 40) { yield return .5; t += .5; } Check("Shift and a click, and it comes down", W().Rope?.Length > 11, $"after {t:0} s"); Look(screw); yield return .4; int n = W().Notch; foreach (var w in Click()) yield return w; yield return .6; Check("a click on the screw", W().Notch == n + 1, $"{n} to {W().Notch}");
            // no wind: by hand
            yield return 3; Look(drum); yield return .3; if (W().Gear != 0) { foreach (var w in Click()) yield return w; yield return .8; } double l1 = W().Rope?.Length ?? 0; Look(drum); foreach (var w in Press(8)) yield return w; Check("held down, one cranks it by hand", W().Rope?.Length < l1 - .5, $"{l1:0.0} to {W().Rope?.Length:0.0}"); capi.SendChatMessage("/weather setw lightbreeze");
            capi.SendChatMessage(FormattableString.Invariant($"/tp ={Q(-1.5, 0, 5).X:0.0} {floor + .1:0.0} ={Q(-1.5, 0, 5).Z:0.0}")); yield return 3; foreach (var w in TakeOff(15)) yield return w; Check("and the ship flies", flown != null && helm.Status.Height > 8, $"AGL {helm.Status.Height:0.0}"); Log($"weighs {helm.Status.Weight * 1000:0} kg, lift {helm.Status.Lift * 1000:0} of at most {helm.Status.MostLift * 1000:0} kg, {helm.Status.Outside:0} degrees outside"); foreach (var w in Shot("k5-flying", true)) yield return w; foreach (var w in Tap("walkforward")) yield return w; Hold(true); yield return 0; void Hold(bool on) => Key("walkforward", on); yield return 3; Hold(false); yield return 12; foreach (var w in Shot("k6-under-steam", true)) yield return w; Check("under steam it moves", helm.Status.Speed > 1.5, $"{helm.Status.Speed:0.0} blocks a second");
        }

        /// <summary>What a player sees of themselves, looking down.</summary>
        IEnumerable<double> Down() { var q = Me.Pos.XYZ.Clone(); capi.SendChatMessage(FormattableString.Invariant($"/tp ={Robot.far.X - 6:0.0} {Robot.far.Y} ={Robot.far.Z + 6:0.0}")); yield return 2; Look(Me.Pos.XYZ.Add(1.8, .9, 0)); yield return .4; foreach (var w in Shot("w0-my-own-feet", true)) yield return w; capi.SendChatMessage(FormattableString.Invariant($"/tp ={q.X:0.0} {q.Y:0.0} ={q.Z:0.0}")); yield return 2; }

        IEnumerable<double> Gate()
        {
            double t = 0; capi.SendChatMessage("/robot gate"); while (Robot.tour == null && t < 60) { yield return .5; t += .5; } if (Robot.tour == null) { Log($"FAIL nothing was put up"); yield break; }
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            var p = Robot.fresh; capi.SendChatMessage(FormattableString.Invariant($"/tp ={p.X - 1.3:0.0} {p.Y} ={p.Z + .5:0.0}")); yield return 3; capi.World.Player.InventoryManager.ActiveHotbarSlotNumber = 9; WinchEntity W() => capi.World.BlockAccessor.GetBlockEntity(p) as WinchEntity; if (W() == null) { Check("there is a winch", false, $"{capi.World.BlockAccessor.GetBlock(p).Code}"); yield break; }
            foreach (var w in Down()) yield return w;
            // It looks east. The screw is on its north post, the lever on the south one.
            Vec3d knob = p.ToVec3d().Add(.5, .92, .13), body = p.ToVec3d().Add(.5, .88, .6), lever = p.ToVec3d().Add(.5, .9, .7); string Aimed() => $"box {capi.World.Player.CurrentBlockSelection?.SelectionBoxIndex} of {capi.World.Player.CurrentBlockSelection?.Block?.Code}"; double Up() => Math.Asin(Math.Clamp(Robot.deck.LocalToWorld(new Vec3d(7.5, .5, 1.5)).SubCopy(Robot.deck.LocalToWorld(new Vec3d(.5, .5, 1.5))).Y / 7, -1, 1)) * GameMath.RAD2DEG;
            Look(knob); yield return .5; int n0 = W().Notch; Check("the brake screw can be aimed at", capi.World.Player.CurrentBlockSelection?.SelectionBoxIndex == BlockWinch.Screw, $"{Aimed()}"); foreach (var w in Shot("w1-locked-screw-in-the-middle", true)) yield return w;
            Look(knob); yield return .3; foreach (var w in Click()) yield return w; yield return .6; int n1 = W().Notch; foreach (var w in Click()) yield return w; yield return .6; int n2 = W().Notch; Check("each click on the screw is a notch", n0 == 2 && n1 == 3 && n2 == 4, $"{n0}, {n1}, {n2}"); foreach (var w in Shot("w2-screw-open", true)) yield return w;
            Key("sneak", true); yield return .3; Look(knob); foreach (var _ in new int[2]) { foreach (var w in Click()) yield return w; yield return .6; } Key("sneak", false); yield return .3; Check("with Shift it goes back", W().Notch == 2, $"{W().Notch}");
            Look(lever); yield return .4; Log($"aimed at {Aimed()}"); double u0 = Up(); Key("sneak", true); yield return .3; foreach (var w in Click()) yield return w; Key("sneak", false); yield return 1; Check("Shift and a click release it", W().Gear == -1, $"lever {W().Gear}, {Aimed()}"); foreach (var w in Shot("w3-releasing", true)) yield return w; yield return 3; foreach (var w in Shot("w4-half-way-down", true)) yield return w;
            t = 0; while (Up() > 1 && t < 25) { yield return .25; t += .25; } Check("the bridge comes down slowly", Up() < 1.5, $"from {u0:0} to {Up():0.0} degrees"); yield return 1; Look(lever); yield return .3; foreach (var w in Click()) yield return w; yield return .8; int locked = W().Gear; Look(lever); foreach (var w in Click()) yield return w; yield return 1; Check("a click locks it, another one lets the mill reel in", locked == 0 && W().Gear == 1, $"lever {locked}, then {W().Gear}"); foreach (var w in Shot("w5-reeling-in", true)) yield return w;
            t = 0; while (W().Gear == 1 && t < 60) { yield return .5; t += .5; } Check("the mill pulls it up, and it locks itself", W().Gear == 0 && Up() > 70, $"after {t:0} s, {Up():0} degrees, lever {W().Gear}"); foreach (var w in Shot("w6-up-and-locked", true)) yield return w;
            capi.SendChatMessage(FormattableString.Invariant($"/tp ={p.X - 9:0.0} {p.Y + 3} ={p.Z + 12:0.0}")); yield return .4; Me.Controls.IsFlying = true; capi.World.Player.WorldData.FreeMove = true; yield return 2; Look(p.ToVec3d().Add(4, -4, 0)); yield return .5; foreach (var w in Shot("w7-from-afar")) yield return w;
            // off with the end of a rope, at a run, though the brake screw is tight
            var f = Robot.far; Me.Controls.IsFlying = false; capi.World.Player.WorldData.FreeMove = false; capi.SendChatMessage(FormattableString.Invariant($"/tp ={f.X + 2.2:0.0} {f.Y} ={f.Z + 1.6:0.0}")); yield return 3; touch.Forced = true; yield return 12; { long f0 = capi.World.ElapsedMilliseconds; int n = 0; while (capi.World.ElapsedMilliseconds - f0 < 2000) { yield return .001; n++; } Log($"{n / 2.0:0} pictures a second here"); } WinchEntity F() => capi.World.BlockAccessor.GetBlockEntity(f) as WinchEntity; var r = F()?.Rope; Check("a second winch, on the grass", r != null, $"{capi.World.BlockAccessor.GetBlock(f).Code}"); if (r == null) yield break;
            // the screw from behind, the loose end from the front
            foreach (var w in Walk(() => f.ToVec3d().Add(-1.2, 0, 1.8), false, .25)) yield return w; foreach (var w in Walk(() => f.ToVec3d().Add(-1.2, 0, .5), false, .25)) yield return w; Key("sneak", true); yield return .2; Look(f.ToVec3d().Add(.5, .92, .13)); yield return .3; for (int i = 0; i < 2; i++) { foreach (var w in Click()) yield return w; yield return .6; } Key("sneak", false); yield return .5; Look(f.ToVec3d().Add(.4, .88, .6)); yield return .4; string steps = $"{Aimed()}, hand {capi.World.Player.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible.Code}, shift {Me.Controls.ShiftKey} {Me.Controls.Sneak}, lever {F().Gear}"; Mouse(true); for (int i = 0; i < 2; i++) { yield return .06; steps += $" {F().Gear}"; } Mouse(false); for (int i = 0; i < 8; i++) { yield return .1; steps += $" {F().Gear}"; } Log($"the click on the lever: {steps}"); Check("screw tight and on release", F().Notch == 0 && F().Gear == -1, $"notch {F().Notch}, lever {F().Gear}");
            foreach (var w in Walk(() => f.ToVec3d().Add(-1.2, 0, 1.8), false, .25)) yield return w; foreach (var w in Walk(() => f.ToVec3d().Add(2.4, 0, 1.8), false, .25)) yield return w; foreach (var w in Walk(() => f.ToVec3d().Add(2.4, 0, .6), false, .25)) yield return w; Look(F().Rope.PointAt(0)); yield return .5; Log($"at the loose end: '{touch?.Hint?.Replace("\n", " | ")}', {F().Rope.Length:0.0} out, end {F().Rope.PointAt(0).Sub(f.ToVec3d()):0.00}"); foreach (var w in Shot("w8a-the-loose-end", true)) yield return w; Look(F().Rope.PointAt(0)); yield return .3; foreach (var w in Click()) yield return w; yield return .6; bool got = F().Rope.A.Tie == RopeTie.Hand; Check("a click takes the loose end", got, $"end {F().Rope.A.Tie}, lever {F().Gear}, notch {F().Notch}");
            double l0 = F().Rope.Length, s0 = capi.World.ElapsedMilliseconds; Key("sprint", true); foreach (var w in Walk(() => f.ToVec3d().Add(20, 0, 2))) yield return w; Key("sprint", false); double sec = (capi.World.ElapsedMilliseconds - s0) / 1000; Check("whoever runs with it is not held back", F().Rope.A.Tie == RopeTie.Hand && F().Rope.Length > 15 && sec < 9, $"{F().Rope.Length - l0:0.0} blocks in {sec:0.0} s, end {F().Rope.A.Tie}"); Look(f.ToVec3d().Add(.5, .5, .5)); foreach (var w in Shot("w8-the-end-in-my-hand", true)) yield return w;
        }
    }
}
