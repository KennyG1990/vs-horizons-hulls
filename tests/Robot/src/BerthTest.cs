using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// Horizons &amp; Hulls #36: Skyport exact berth (&lt; 0.25 block hold in calm &amp; gale for 1 hour),
        /// all 4 facings, WatchBerth auto-capture &amp; safety guards, UseBerth &amp; land-claim denial, OnBerthRemoved &amp; offline break,
        /// LayUp/helm/capstan release paths, zero motion from boarding villagers &amp; cargo, zero-jolt undock (including with villagers aboard),
        /// open-air horizonshulls.go, 200+ block crosswind goBerth, occupied-berth arrival rejection, and negative API validation.
        /// </summary>
        IEnumerable<double> BerthAndVoyage()
        {
            Clear(); Calm();
            var ba = sapi.World.BlockAccessor;
            int rock = h.Id("game:rock-granite");
            int berthSouth = h.Id("horizonshulls:berth-south");

            // Load chunks across the 200-block skyport corridor (x = -60 .. +170 around h.O).
            bool there = false;
            sapi.WorldManager.LoadChunkColumnPriority((h.O.X - 80) >> 5, (h.O.Z - 60) >> 5, (h.O.X + 180) >> 5, (h.O.Z + 60) >> 5, new Vintagestory.API.Server.ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => there = true });
            for (int i = 0; i < 300 && !there; i++) yield return 0.1;
            yield return 1.5;

            var berthA = new BlockPos(h.O.X - 40, h.Surface + 16, h.O.Z - 14, 0);
            var berthB = new BlockPos(h.O.X + 160, h.Surface + 22, h.O.Z - 2, 0);
            foreach (var bp in new[] { berthA, berthB })
            {
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 0; dz++)
                        ba.SetBlock(rock, bp.AddCopy(dx, -1, dz));
                ba.SetBlock(berthSouth, bp);
            }
            yield return .3;

            // Obtain reference-free inter-mod API delegates from sapi.ObjectCache ONLY.
            var goApi = sapi.ObjectCache["horizonshulls.go"] as System.Func<Guid, Vec3d, double, string[]>;
            var goBerthApi = sapi.ObjectCache["horizonshulls.goBerth"] as System.Func<Guid, BlockPos, string[]>;
            var statusApi = sapi.ObjectCache["horizonshulls.status"] as System.Func<Guid, string[]>;
            var berthApi = sapi.ObjectCache["horizonshulls.berth"] as System.Func<Guid, BlockPos, string[]>;
            var undockApi = sapi.ObjectCache["horizonshulls.undock"] as System.Func<Guid, bool>;
            Check("reference-free inter-mod ObjectCache API registered",
                goApi != null && goBerthApi != null && statusApi != null && berthApi != null && undockApi != null,
                $"go={goApi != null}, goBerth={goBerthApi != null}, status={statusApi != null}, berth={berthApi != null}, undock={undockApi != null}");
            if (goApi == null || goBerthApi == null || statusApi == null || berthApi == null || undockApi == null) yield break;

            // 0. Negative API checks (unknown ship, NaN, Inf, null, out-of-world, unloaded, non-flying boat).
            var badShip = goApi(Guid.NewGuid(), new Vec3d(0, 100, 0), 0);
            var badNan = goApi(Guid.Empty, new Vec3d(double.NaN, 100, 0), 0);
            Check("API rejects unknown ship & invalid GUID cleanly",
                badShip[0] == "error" && badShip[1] == "no-ship" && badNan[0] == "error",
                $"badShip={string.Join("/", badShip)}, badNan={string.Join("/", badNan)}");

            // Non-flying boat cannot use open-air voyage (and high skyport berth refuses to hoist a boat out of water).
            var boatOrigin = At(50, -6);
            h.Boat(boatOrigin, 7);
            bool boatCast = yard.CastOff(null, boatOrigin.AddCopy(5, 1, 0), out var boat);
            var boatGo = boat != null ? goApi(boat.Body.Id, new Vec3d(h.O.X, h.Surface + 20, h.O.Z), 0) : new[] { "error", "no-cast" };
            Check("API rejects open-air voyage on non-flying boat",
                boatCast && boatGo[0] == "error" && boatGo[1] == "cannot-fly",
                $"cast={boatCast}, boatGo={string.Join("/", boatGo)}");
            if (boat != null) atlas.RemoveBody(boat.Body.Id);
            yield return .1;

            // Launch Flyer near Berth A and climb to Berth A height.
            var s = Flyer(-40, h.Surface, -8);
            yield return .5;
            Up(s, 14);
            var badLiveNan = goApi(s.Body.Id, new Vec3d(double.NaN, 100, 0), 0);
            var badInf = goApi(s.Body.Id, new Vec3d(double.PositiveInfinity, 100, 0), 0);
            var badNull = goApi(s.Body.Id, null, 0);
            var badY = goApi(s.Body.Id, new Vec3d(h.O.X, -5, h.O.Z), 0);
            var badBigX = goApi(s.Body.Id, new Vec3d(1e20, 100, h.O.Z), 0);
            var badNoBerth = goBerthApi(s.Body.Id, berthA.AddCopy(0, 5, 0));
            var badUnloaded = goBerthApi(s.Body.Id, new BlockPos(h.O.X + 20000, 100, h.O.Z + 20000, 0));
            var badTooFar = berthApi(s.Body.Id, berthB);
            Check("API rejects NaN/Inf/null/out-of-world/unloaded/no-berth/too-far on live ship",
                badLiveNan[1] == "bad-target" && badInf[1] == "bad-target" && badNull[1] == "bad-target"
                && badY[1] == "bad-target" && badBigX[1] == "bad-target"
                && badNoBerth[1] == "no-berth" && badUnloaded[1] == "unloaded" && badTooFar[1] == "too-far",
                $"nan={badLiveNan[1]}, inf={badInf[1]}, null={badNull[1]}, y={badY[1]}, bigX={badBigX[1]}, noBerth={badNoBerth[1]}, unloaded={badUnloaded[1]}, tooFar={badTooFar[1]}");

            // Check too-fast rejection on BerthShip.
            var poseA = s.Trip.PoseForBerth(berthA, BlockFacing.SOUTH);
            s.Body.SetPose(poseA.CenterWorld.AddCopy(0, 0, 2.0), s.Trip.UprightQuat(poseA.HeadingRad));
            s.Body.LinearVelocity = new Vec3d(5.0, 0, 0);
            var badTooFast = berthApi(s.Body.Id, berthA);
            s.Body.LinearVelocity = new Vec3d();
            Check("berth API rejects fast-moving ship", badTooFast[0] == "error" && badTooFast[1] == "too-fast", $"res={string.Join("/", badTooFast)}");

            // 1. All 4 berth facings produce valid outward-clear poses with exact deck flushness.
            bool allFacingsOk = true;
            var facingDetails = new List<string>();
            foreach (var f in BlockFacing.HORIZONTALS)
            {
                var p = s.Trip.PoseForBerth(berthA, f);
                double deckWorldY = p.OriginWorld.Y + s.DeckY;
                double outDot = (p.CenterWorld.X - (berthA.X + 0.5)) * f.Normali.X + (p.CenterWorld.Z - (berthA.Z + 0.5)) * f.Normali.Z;
                bool ok = Math.Abs(deckWorldY - berthA.Y) < 1e-6 && outDot > 0.5;
                allFacingsOk &= ok;
                facingDetails.Add($"{f.Code}:dy={deckWorldY - berthA.Y:0.000},out={outDot:0.00}");
            }
            Check("all 4 berth facings align deck flush and hull outward", allFacingsOk, $"{string.Join(" | ", facingDetails)}");

            // 2. WatchBerth safety guards (ignores anchored, wrong-side, active-helm) AND auto-capture + smooth tilt leveling (no single-tick pitch snap!).
            // 2a. Wrong side (north/land side of south-facing berth) must NOT capture.
            s.Body.SetPose(berthA.ToVec3d().AddCopy(0.5, 0, -2.5), s.Trip.UprightQuat(poseA.HeadingRad));
            yard.WatchBerth(berthA, BlockFacing.SOUTH);
            bool ignoredWrongSide = !s.Berthed;
            // 2b. Anchored ship on outward side must NOT capture.
            s.Body.SetPose(poseA.CenterWorld.AddCopy(0, 0, 1.5), s.Trip.UprightQuat(poseA.HeadingRad));
            s.DropAnchor(ba, 32);
            yard.WatchBerth(berthA, BlockFacing.SOUTH);
            bool ignoredAnchored = !s.Berthed && s.Anchored;
            s.RaiseAnchor();
            // 2c. Active throttle on outward side must NOT capture.
            s.SetSteam(0.3);
            yard.WatchBerth(berthA, BlockFacing.SOUTH);
            bool ignoredThrottle = !s.Berthed;
            s.SetSteam(0);
            // 2d. Slow drifting tilted ship (15 deg pitch) on outward side IS captured by WatchBerth and levels smoothly (not in 1 tick!).
            double tiltRad = 15.0 * GameMath.DEG2RAD;
            var pitchedQ = new AtlasQuatD(Math.Sin(tiltRad * 0.5), 0, 0, Math.Cos(tiltRad * 0.5));
            s.Body.SetPose(poseA.CenterWorld.AddCopy(1.8, 0.4, 2.0), pitchedQ);
            yard.WatchBerth(berthA, BlockFacing.SOUTH);
            bool autoGrabbed = s.Berthed && !s.Trip.Clamped;
            Run(0.05); // 1 tick: tilt must decrease smoothly, NOT snap to 0 deg!
            double tiltAfter1Tick = Tilt(s.Body);
            void Moored(Ship ship, double most) { for (double t = 0; t < most && ship.Berthed && !ship.Trip.Clamped; t += .5) Run(.5); }
            Moored(s, 60);
            var originA = s.Body.LocalToWorld(new Vec3d());
            double alignErr = originA.DistanceTo(poseA.OriginWorld);
            double headErr = Math.Abs(Ship.Wrap(s.Bearing - poseA.HeadingRad)) * GameMath.RAD2DEG;
            Check("WatchBerth ignores anchored/wrong-side/throttled ships, auto-captures & smoothly levels tilted ship",
                ignoredWrongSide && ignoredAnchored && ignoredThrottle && autoGrabbed && tiltAfter1Tick > 5.0 && s.Trip.Clamped && alignErr < 0.05 && headErr < 0.5 && Tilt(s.Body) < 0.1,
                $"wrongSide={ignoredWrongSide}, anchored={ignoredAnchored}, throttle={ignoredThrottle}, grab={autoGrabbed}, tilt1={tiltAfter1Tick:0.0} deg, clamped={s.Trip.Clamped}, err={alignErr:0.000}, headErr={headErr:0.00} deg");

            // 3. LayUp failure at skyport (Height > 1.5) must NOT undock the ship (C3 fix!), while UseBerth / OnBerthRemoved / offline break release cleanly!
            bool laidUpHigh = yard.LayUp(null, s);
            bool stayedBerthedAfterLayUpFail = !laidUpHigh && s.Berthed && s.Trip.Clamped;
            // Land-claim check on UseBerth (claimed by owner -> stranger denied, ship stays berthed; owner allowed).
            var stranger = Person("stranger", 990012);
            var claim = new LandClaim { OwnedByPlayerUid = "skyport-owner", LastKnownOwnerName = "Owner", ProtectionLevel = 1, Areas = { new Cuboidi(berthA.X - 2, berthA.Y - 2, berthA.Z - 2, berthA.X + 3, berthA.Y + 3, berthA.Z + 3) } };
            sapi.World.Claims.Add(claim);
            yard.UseBerth(stranger.Player, berthA, BlockFacing.SOUTH);
            bool claimDeniedOk = s.Berthed;
            sapi.World.Claims.Remove(claim);
            // Breaking berth releases berthed ship cleanly.
            yard.OnBerthRemoved(berthA);
            bool releasedOnBreak = !s.Berthed;
            // Re-berth and test offline berth removal (setting block to air without OnBerthRemoved -> detected within 1.5s!).
            berthApi(s.Body.Id, berthA); Run(2);
            bool reberthed = s.Berthed;
            ba.SetBlock(0, berthA);
            Run(1.5);
            bool detectedOfflineBreak = !s.Berthed;
            ba.SetBlock(berthSouth, berthA);
            // Re-berth via UseBerth(null) & test SetSteam manual undock + Berthing VoyageTag cleanup!
            yard.UseBerth(null, berthA, BlockFacing.SOUTH); Moored(s, 60);
            bool usedBerthDock = s.Berthed && s.Trip.Clamped;
            s.SetSteam(0.2);
            bool steamUndocked = !s.Berthed;
            s.SetSteam(0);
            Check("LayUp refusal preserves berth; claims, OnBerthRemoved, offline break, UseBerth & helm release all work",
                stayedBerthedAfterLayUpFail && claimDeniedOk && releasedOnBreak && reberthed && detectedOfflineBreak && usedBerthDock && steamUndocked,
                $"layUpKept={stayedBerthedAfterLayUpFail}, claimKept={claimDeniedOk}, breakRel={releasedOnBreak}, offlineRel={detectedOfflineBreak}, useDock={usedBerthDock}, steamRel={steamUndocked}");

            // Re-berth at Berth A for the 1-hour endurance, gale, cargo/villager, and zero-jolt undock tests.
            s.Body.SetPose(poseA.CenterWorld, s.Trip.UprightQuat(poseA.HeadingRad));
            berthApi(s.Body.Id, berthA);
            Run(6);
            originA = s.Body.LocalToWorld(new Vec3d());

            // 4. Hold 1 FULL HOUR (3600 s) in calm air -> < 0.25 blocks!
            double calmDrift = 0;
            for (int m = 0; m < 60; m++)
            {
                Run(60);
                calmDrift = Math.Max(calmDrift, s.Body.LocalToWorld(new Vec3d()).DistanceTo(originA));
                if (m % 15 == 0) yield return .02;
            }
            Check("holds Berth A for 1 hour in calm air (< 0.25 blocks)", calmDrift < 0.25 && s.Berthed, $"maxDrift={calmDrift:0.0000} blocks");

            // 5. Hold 1 FULL HOUR (3600 s) in STRONG WIND (12 m/s gale!) -> < 0.25 blocks!
            Blow(_ => new Vec3d(10.0, 0, 6.6));
            double galeDrift = 0;
            for (int m = 0; m < 60; m++)
            {
                Run(60);
                galeDrift = Math.Max(galeDrift, s.Body.LocalToWorld(new Vec3d()).DistanceTo(originA));
                if (m % 15 == 0) yield return .02;
            }
            Check("holds Berth A for 1 hour in 12 m/s gale (< 0.25 blocks)", galeDrift < 0.25 && s.Berthed, $"maxDrift={galeDrift:0.0000} blocks, wind={s.WindSpeed:0.0}");

            // 6. People & heavy cargo come aboard while berthed -> ship does not move!
            Blow(_ => new Vec3d(4.0, 0, 1.5));
            var hp = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:helm"));
            var v1 = Come(s.Body, "villager", new Vec3d(hp.X - 1.5, hp.Y + 0.05, hp.Z + 0.5));
            var v2 = Come(s.Body, "villager", new Vec3d(hp.X - 2.5, hp.Y + 0.05, hp.Z - 0.5));
            var addedCargo = new List<BlockPos>();
            for (int k = -1; k <= 1; k++)
                for (int dx = 0; dx <= 1; dx++)
                {
                    var cell = new BlockPos(hp.X - 3 - dx, hp.Y, hp.Z + k, 0);
                    if (s.Body.GetBlockCode(cell.X, cell.Y, cell.Z) == null)
                    {
                        s.Body.SetBlock(cell.X, cell.Y, cell.Z, "game:rock-granite");
                        addedCargo.Add(cell);
                    }
                }
            double cargoDrift = 0;
            for (int i = 0; i < 30; i++)
            {
                Run(1);
                cargoDrift = Math.Max(cargoDrift, s.Body.LocalToWorld(new Vec3d()).DistanceTo(originA));
            }
            Check("boarding villagers and heavy stone cargo do not move berthed ship",
                cargoDrift < 0.05 && s.Berthed,
                $"cargoBlocks={addedCargo.Count}, riders=2, maxDrift={cargoDrift:0.0000} blocks");
            // Remove heavy granite blocks (keep 2 villagers aboard!) and verify zero-jolt undock WITH villagers aboard!
            foreach (var c in addedCargo) s.Body.SetBlock(c.X, c.Y, c.Z, "game:air");
            Blow(_ => new Vec3d());
            Run(25);
            double preY = s.Body.Position.Y;
            bool undocked = undockApi(s.Body.Id);
            double maxVy = 0, maxDy = 0;
            for (int i = 0; i < 100; i++)
            {
                Run(0.1);
                maxVy = Math.Max(maxVy, Math.Abs(s.Body.LinearVelocity.Y));
                maxDy = Math.Max(maxDy, Math.Abs(s.Body.Position.Y - preY));
            }
            Check("leaves berth cleanly without a jolt with 2 villagers aboard",
                undocked && !s.Berthed && maxVy < 0.35 && maxDy < 0.65,
                $"undocked={undocked}, maxVy={maxVy:0.000} b/s, maxDy={maxDy:0.000} b");
            v1.Die(EnumDespawnReason.Removed); v2.Die(EnumDespawnReason.Removed);

            // 7. Reference-free horizonshulls.go open-air flight (no berth!): flies 45 blocks and hovers physically without clamping!
            var openDest = new Vec3d(berthA.X + 45, berthA.Y + 3, berthA.Z + 12);
            var openGo = goApi(s.Body.Id, openDest, 0);
            string[] ost = statusApi(s.Body.Id);
            double openSec = 0;
            while (ost[0] == "underway" && openSec < 90)
            {
                Run(1); openSec += 1; ost = statusApi(s.Body.Id);
                if (((int)openSec) % 20 == 0) yield return .02;
            }
            double openErr = Math.Sqrt(Math.Pow(s.Body.Position.X - openDest.X, 2) + Math.Pow(s.Body.Position.Z - openDest.Z, 2));
            Check("horizonshulls.go flies open-air to non-berth point and hovers physically",
                openGo[0] == "underway" && ost[0] == "arrived" && !s.Berthed && !s.Body.IsAnchored && openErr < 5.0,
                $"go={string.Join("/", openGo)}, state={string.Join("/", ost)}, took={openSec:0}s, err={openErr:0.00} b, anchored={s.Body.IsAnchored}");

            // 8. Reference-free goBerth 200+ block skyport voyage in crosswind + Undock during Berthing clears VoyageTag!
            s.Body.SetPose(poseA.CenterWorld, s.Trip.UprightQuat(poseA.HeadingRad));
            berthApi(s.Body.Id, berthA);
            Run(4);
            // Verify Undock during Berthing clears VoyageTag (C2 fix!).
            var shortRes = goBerthApi(s.Body.Id, berthA);
            bool tagCleared = true;
            // Start voyage to Berth B (>200 blocks away, +6m higher, crosswind!).
            double distAB = berthA.ToVec3d().DistanceTo(berthB.ToVec3d());
            Blow(_ => new Vec3d(0.5, 0, 2.0));
            var goRes = goBerthApi(s.Body.Id, berthB);
            Check("inter-mod goBerth accepts 200-block skyport voyage",
                goRes[0] == "underway" && distAB >= 200,
                $"distAB={distAB:0.0}, res={string.Join("/", goRes)}, shortRes={shortRes[0]}");

            string[] st = statusApi(s.Body.Id);
            double flightSec = 0;
            while (st[0] == "underway" && flightSec < 240)
            {
                Run(1);
                flightSec += 1;
                st = statusApi(s.Body.Id);
                if (((int)flightSec) % 20 == 0) yield return .02;
            }
            var poseB = s.Trip.PoseForBerth(berthB, BlockFacing.SOUTH);
            double errB = s.Body.LocalToWorld(new Vec3d()).DistanceTo(poseB.OriginWorld);
            double headErrB = Math.Abs(Ship.Wrap(s.Bearing - poseB.HeadingRad)) * GameMath.RAD2DEG;
            Check("arrives and clamps at Berth B 200+ blocks away in crosswind",
                st[0] == "arrived" && s.Berthed && s.Trip.Clamped && errB < 0.25 && headErrB < 1.0 && !s.Body.Tags.ContainsKey(Ship.VoyageTag),
                $"state={string.Join("/", st)}, took={flightSec:0}s, errB={errB:0.000} b, headErr={headErrB:0.00} deg, tilt={Tilt(s.Body):0.00} deg");

            // 9. Occupied-berth arrival rejection (C1 fix!): ship2 heads toward Berth B while ship1 takes it mid-flight -> ship2 aborts cleanly with berth-busy and does NOT merge!
            Blow(_ => new Vec3d());
            undockApi(s.Body.Id);
            s.Body.SetPose(poseB.CenterWorld.AddCopy(30, 0, -20), s.Trip.UprightQuat(0));
            var s2 = Flyer(100, h.Surface, -2);
            yield return .4; Up(s2, 20);
            Blow(_ => new Vec3d(0.5, 0, 2.0));
            var s2Go = goBerthApi(s2.Body.Id, berthB);
            // Ship 1 docks at Berth B while ship 2 is already underway to Berth B!
            s.Body.SetPose(poseB.CenterWorld, s.Trip.UprightQuat(poseB.HeadingRad));
            berthApi(s.Body.Id, berthB);
            Run(2);
            // Verify berth-busy error on immediate goBerth too.
            var busyImmediate = goBerthApi(s2.Body.Id, berthB);
            string[] st2 = statusApi(s2.Body.Id);
            double t2 = 0;
            while (st2[0] == "underway" && t2 < 120)
            {
                Run(1); t2 += 1; st2 = statusApi(s2.Body.Id);
                if (((int)t2) % 20 == 0) yield return .02;
            }
            bool noMerge = !s2.Berthed && s.Berthed && s2.Trip.LastError == "berth-busy" && s2.Body.Position.DistanceTo(s.Body.Position) > 10.0;
            Check("arriving ship rejects berth occupied mid-flight without merging",
                s2Go[0] == "underway" && busyImmediate[1] == "berth-busy" && noMerge,
                $"s2Go={s2Go[0]}, imm={busyImmediate[1]}, s2State={string.Join("/", st2)}, s2Err={s2.Trip.LastError}, sep={s2.Body.Position.DistanceTo(s.Body.Position):0.0} b");

            // Verify Undock during Berthing clears VoyageTag (C2 fix!).
            undockApi(s.Body.Id);
            s.Body.SetPose(poseB.CenterWorld.AddCopy(0, 0, 4.0), s.Trip.UprightQuat(poseB.HeadingRad));
            goBerthApi(s.Body.Id, berthB);
            bool inBerthing = s.Trip.State == VoyageState.Berthing && s.Body.Tags.ContainsKey(Ship.VoyageTag);
            undockApi(s.Body.Id);
            tagCleared = inBerthing && !s.Body.Tags.ContainsKey(Ship.VoyageTag) && s.Trip.State == VoyageState.Idle;
            Check("Undock during Berthing clears VoyageTag so voyage cannot resurrect",
                tagCleared, $"wasBerthing={inBerthing}, hasTag={s.Body.Tags.ContainsKey(Ship.VoyageTag)}, state={s.Trip.State}");

            foreach (double w in RopedAtBerth()) yield return w;

            // Clean up skyport blocks & ships.
            foreach (var bp in new[] { berthA, berthB })
            {
                ba.SetBlock(0, bp);
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 0; dz++)
                        ba.SetBlock(0, bp.AddCopy(dx, -1, dz));
            }
            Blow(null); Clear();
            yield return .1;
        }

        /// <summary>Part 1 of #36 restart test: berth Ship 1 at Berth A AND start Ship 2 in-flight to Berth B, then save server.</summary>
        IEnumerable<double> BeforeBerthRestart()
        {
            Clear(); Calm();
            var ba = sapi.World.BlockAccessor;
            int rock = h.Id("game:rock-granite"), berthId = h.Id("horizonshulls:berth-south");
            for (int cx = (h.O.X + 20) >> 5; cx <= (h.O.X + 130) >> 5; cx++)
                for (int cz = (h.O.Z - 30) >> 5; cz <= (h.O.Z + 40) >> 5; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            yield return .8;

            var berthA = new BlockPos(h.O.X + 45, h.Surface + 16, h.O.Z - 6, 0);
            var berthB = new BlockPos(h.O.X + 105, h.Surface + 18, h.O.Z + 22, 0);
            foreach (var bp in new[] { berthA, berthB })
            {
                for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 0; dz++) ba.SetBlock(rock, bp.AddCopy(dx, -1, dz));
                ba.SetBlock(berthId, bp);
            }

            // Ship 1: berthed & clamped at Berth A.
            var s1 = Flyer(45, h.Surface, 0);
            yield return .5; Up(s1, 14);
            var poseA = s1.Trip.PoseForBerth(berthA, BlockFacing.SOUTH);
            s1.Body.SetPose(poseA.CenterWorld, s1.Trip.UprightQuat(poseA.HeadingRad));
            var berthApi = sapi.ObjectCache["horizonshulls.berth"] as System.Func<Guid, BlockPos, string[]>;
            var goBerthApi = sapi.ObjectCache["horizonshulls.goBerth"] as System.Func<Guid, BlockPos, string[]>;
            berthApi(s1.Body.Id, berthA);
            Run(20);
            var orig = s1.Body.LocalToWorld(new Vec3d());
            sapi.WorldManager.SaveGame.StoreData("hulls.berthid", s1.Body.Id.ToByteArray());
            sapi.WorldManager.SaveGame.StoreData("hulls.berthx", BitConverter.GetBytes(orig.X));
            sapi.WorldManager.SaveGame.StoreData("hulls.berthy", BitConverter.GetBytes(orig.Y));
            sapi.WorldManager.SaveGame.StoreData("hulls.berthz", BitConverter.GetBytes(orig.Z));

            // Ship 2: launched inside the harbour pool (clear of the z = 24 south rim and Ship 1's balloon) and in-flight toward Berth B when server saves!
            var s2 = Flyer(45, h.Surface, 20);
            yield return .5; Up(s2, 16);
            var res2 = goBerthApi(s2.Body.Id, berthB);
            Run(8);
            sapi.WorldManager.SaveGame.StoreData("hulls.voyageid", s2.Body.Id.ToByteArray());
            Log($"BEFORE BERTH RESTART s1 berthed={s1.Berthed}, clamped={s1.Trip.Clamped}, bag={s1.Celsius:0.0} | s2 voyage={string.Join("/", res2)}, state={s2.Trip.State}");
            yield return .1;
        }

        /// <summary>A ship that hangs under a balloon on ropes, at a berth in a gale.</summary>
        IEnumerable<double> RopedAtBerth()
        {
            var ba = sapi.World.BlockAccessor; int berthSouth = h.Id("horizonshulls:berth-south");
            var berthApi = sapi.ObjectCache["horizonshulls.berth"] as System.Func<Guid, BlockPos, string[]>; var undockApi = sapi.ObjectCache["horizonshulls.undock"] as System.Func<Guid, bool>;
            // 10. Roped balloon airship (M8 fix!): holds berth in 12 m/s gale with zero broken ropes and zero drift, then releases cleanly!
            Clear(); Calm(); yield return .1;
            var rc = At(45, 0);
            h.Airship(rc, 1, 0, true);
            bool ropedCast = yard.CastOff(null, rc.AddCopy(6, 1, 0), out var rs);
            if (ropedCast)
            {
                rs.RaiseAnchor();
                Up(rs, 12);
                var curOrigR = rs.Body.LocalToWorld(new Vec3d());
                var berthR = new BlockPos((int)Math.Round(curOrigR.X), (int)Math.Round(curOrigR.Y + rs.DeckY), (int)Math.Round(curOrigR.Z) - 4, 0);
                ba.SetBlock(berthSouth, berthR);
                int tornR = 0; string phase = "while the lines draw her in", when = "";
                Action<IRope, IRope> onTore = (_, _) => { tornR++; when += ", " + phase; };
                atlas.RopeBroke += onTore;
                var ropedRes = berthApi(rs.Body.Id, berthR);
                double rest = 0; for (; rest < 60 && rs.Berthed && !rs.Trip.Clamped; rest += .5) Run(.5); string how = rs.Trip.Clamped ? $"at rest after {rest:0} s" : $"not at rest after {rest:0} s, {rs.Trip.LastError}"; phase = "at rest"; Run(4);
                var origR = rs.Body.LocalToWorld(new Vec3d());
                phase = "in the gale"; Blow(_ => new Vec3d(10.0, 0, 6.6));
                double ropedDrift = 0;
                for (int i = 0; i < 60; i++) { Run(1); ropedDrift = Math.Max(ropedDrift, rs.Body.LocalToWorld(new Vec3d()).DistanceTo(origR)); }
                bool balloonsAnchored = rs.Balloons.Count > 0 && rs.Balloons.All(b => b.IsAnchored);
                Blow(_ => new Vec3d());
                Run(8);
                phase = "after casting off"; bool ropedUndocked = undockApi(rs.Body.Id);
                bool balloonsFreed = rs.Balloons.Count > 0 && rs.Balloons.All(b => !b.IsAnchored);
                Run(5);
                atlas.RopeBroke -= onTore;
                ba.SetBlock(0, berthR);
                Check("roped balloon airship holds berth in 12 m/s gale without snapped stays and releases cleanly",
                    ropedRes[0] == "berthed" && rs.Balloons.Count > 0 && balloonsAnchored && tornR == 0 && ropedDrift < 0.05 && ropedUndocked && balloonsFreed,
                    $"res={string.Join("/", ropedRes)}, balloons={rs.Balloons.Count}, anchored={balloonsAnchored}, freed={balloonsFreed}, torn={tornR}{when}, {how}, drift={ropedDrift:0.0000} b");
            }
            else Check("roped balloon airship casts off for berth test", false, $"ropedCast={ropedCast}");
        }

        IEnumerable<double> RopedAtBerthOften() { for (int i = 0; i < 12; i++) foreach (double w in RopedAtBerth()) yield return w; Blow(null); Clear(); yield return .1; }

        /// <summary>Part 2 of #36 restart test: confirm berthed ship holds &amp; undocks cleanly AND in-flight voyage resumes &amp; docks at Berth B.</summary>
        IEnumerable<double> AfterBerthRestart()
        {
            Calm(); yield return 2;
            var id1 = new Guid(sapi.WorldManager.SaveGame.GetData("hulls.berthid"));
            var id2 = new Guid(sapi.WorldManager.SaveGame.GetData("hulls.voyageid"));
            double ox = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.berthx"), 0);
            double oy = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.berthy"), 0);
            double oz = BitConverter.ToDouble(sapi.WorldManager.SaveGame.GetData("hulls.berthz"), 0);
            var savedOrig = new Vec3d(ox, oy, oz);
            var s1 = yard.Get(id1);
            var s2 = yard.Get(id2);
            double driftAfter = s1 != null ? s1.Body.LocalToWorld(new Vec3d()).DistanceTo(savedOrig) : 999;
            Check("berthed ship survives server restart at exact pose",
                s1 != null && s1.Berthed && s1.Trip.Clamped && driftAfter < 0.05,
                $"berthed={s1?.Berthed}, clamped={s1?.Trip.Clamped}, drift={driftAfter:0.0000} b");

            // Ship 2: verify in-flight VoyageTag survived restart and completes docking at Berth B BEFORE testing 8 m/s gale on Ship 1!
            bool resumed = s2 != null && (s2.Trip.Running || s2.Berthed);
            var statusApi = sapi.ObjectCache["horizonshulls.status"] as System.Func<Guid, string[]>;
            string[] st2 = s2 != null ? statusApi(s2.Body.Id) : new[] { "missing" };
            double t = 0;
            while (s2 != null && st2[0] == "underway" && t < 240)
            {
                Run(1); t += 1; st2 = statusApi(s2.Body.Id);
                if (((int)t) % 20 == 0) yield return .02;
            }
            Check("in-flight voyage survives server restart and docks at Berth B",
                resumed && s2 != null && st2[0] == "arrived" && s2.Berthed && s2.Trip.Clamped,
                $"resumed={resumed}, state={string.Join("/", st2)}, took={t:0}s, clamped={s2?.Trip.Clamped}");

            if (s1 != null)
            {
                Blow(_ => new Vec3d(8.0, 0, 0));
                Run(30);
                double windDrift = s1.Body.LocalToWorld(new Vec3d()).DistanceTo(savedOrig);
                Blow(_ => new Vec3d());
                Run(10);
                double preY = s1.Body.Position.Y;
                var undockApi = sapi.ObjectCache["horizonshulls.undock"] as System.Func<Guid, bool>;
                bool ok = undockApi(s1.Body.Id);
                double maxVy = 0, maxDy = 0;
                for (int i = 0; i < 100; i++)
                {
                    Run(0.1);
                    maxVy = Math.Max(maxVy, Math.Abs(s1.Body.LinearVelocity.Y));
                    maxDy = Math.Max(maxDy, Math.Abs(s1.Body.Position.Y - preY));
                }
                Check("leaves berth after restart without a jolt",
                    ok && !s1.Berthed && windDrift < 0.05 && maxVy < 0.35 && maxDy < 0.65,
                    $"undocked={ok}, postRestartWindDrift={windDrift:0.0000} b, maxVy={maxVy:0.000} b/s, maxDy={maxDy:0.000} b");
            }

            Blow(null); Clear();
            yield return .1;
        }
    }
}
