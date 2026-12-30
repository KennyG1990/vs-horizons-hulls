using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// Horizons &amp; Hulls #25: Complete without RopeWerks.
        /// Verifies native boarding ladders (deploy/drop-clamp/haul/break-prune/LayUp-stow/ashore-toggle/ashore-break),
        /// scaled capstan anchor across boat, airship, and floating base + AnchorDragging overload detection,
        /// and mooring berth operation with zero RopeWerks dependency.
        /// </summary>
        IEnumerable<double> StandaloneNoRope()
        {
            Clear(); Calm();
            var ba = sapi.World.BlockAccessor;
            bool rwLoaded = sapi.ModLoader.IsModEnabled("ropewerks");
            int ladderId = h.Id("horizonshulls:boardingladder-south");
            int berthId = h.Id("horizonshulls:berth-south");
            Check("boarding ladder and berth blocks registered without RopeWerks dependency",
                ladderId > 0 && berthId > 0,
                $"ladderId={ladderId}, berthId={berthId}, ropewerksLoaded={rwLoaded}");

            // 1. Capstan anchor on a small boat in 4 m/s wind.
            Blow(_ => new Vec3d(4, 0, 0));
            var boat = Launch(30, -8, 6, out _);
            yield return .5;
            bool boatDrop = boat.DropAnchor(ba, 32);
            var bp0 = boat.Body.Position.Clone();
            double boatMaxDrift = 0;
            bool boatDragged = false;
            for (int i = 0; i < 40; i++)
            {
                Run(.5);
                boatMaxDrift = Math.Max(boatMaxDrift, boat.Body.Position.DistanceTo(bp0));
                if (boat.AnchorDragging) boatDragged = true;
                if (i % 10 == 0) yield return .02;
            }
            Check("capstan anchor holds a boat steadily in 4 m/s wind",
                boatDrop && boat.Anchored && !boatDragged && boatMaxDrift < 8.0,
                $"drop={boatDrop}, drift={boatMaxDrift:0.00}, dragged={boatDragged}, v={V(boat):0.00}");

            // 2. Boarding ladder LayUp stow on boat: place ladder on boat rail, deploy, then LayUp -> rope stowed & block restored.
            var boatCap = boat.Body.GetBlockPositions().First(p => boat.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan"));
            var bCell = boatCap.AddCopy(-2, 0, 2);
            boat.Body.SetBlock(bCell.X, bCell.Y, bCell.Z, "horizonshulls:boardingladder-south");
            Run(.1);
            bool bDepOk = BoardingLadder.ToggleAboard(boat.Body, bCell, atlas, ba, out bool bDeployed, out double bLen);
            var bRopeId = BoardingLadder.DeployedRope(boat.Body, bCell, atlas);
            boat.RaiseAnchor();
            Calm();
            boat.Body.LinearVelocity = new Vec3d();
            boat.Body.AngularVelocity = new Vec3d();
            bool laidUp = yard.LayUp(null, boat);
            yield return .3;
            bool stowedOnLayUp = bRopeId != null && atlas.GetRope(bRopeId.Value) == null && atlas.Ropes.All(r => r.Spec.Kind != BoardingLadder.Kind);
            Check("boarding ladder deploys on boat and stows cleanly on LayUp",
                bDepOk && bDeployed && bRopeId != null && bLen >= BoardingLadder.MinLength && laidUp && stowedOnLayUp,
                $"dep={bDeployed}, len={bLen:0.0}, laidUp={laidUp}, stowed={stowedOnLayUp}, ropesLeft={atlas.Ropes.Count}");
            Clear();

            // 3. Airship aloft: boarding ladder deploy, gravity settle, high-altitude clamp, haul, and block-break prune.
            var s = Flyer(45, h.Surface, 0);
            yield return .5;
            Up(s, 11);
            s.Body.LinearVelocity = new Vec3d();
            s.Body.AngularVelocity = new Vec3d();
            var cap = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan"));
            var rail = cap.AddCopy(-3, 0, 2);
            s.Body.SetBlock(rail.X, rail.Y, rail.Z, "horizonshulls:boardingladder-south");
            Run(.1);

            bool depOk = BoardingLadder.ToggleAboard(s.Body, rail, atlas, ba, out bool deployed, out double dropLen);
            var ropeId = BoardingLadder.DeployedRope(s.Body, rail, atlas);
            var rope = ropeId.HasValue ? atlas.GetRope(ropeId.Value) : null;
            for (int i = 0; i < 60; i++) { Run(.1); if (i % 15 == 0) yield return .02; }
            double footY = rope != null ? rope.PointAt(rope.Length).Y : 999;
            double topY = rope != null ? rope.PointAt(0).Y : 0;
            bool tagHas = s.Body.Tags.TryGetValue(BoardingLadder.Tag, out var tagVal) && !string.IsNullOrEmpty(tagVal);
            Check("airship boarding ladder deploys with RopeGrip.Ladder and hangs down",
                depOk && deployed && rope != null && rope.Spec.Grip == RopeGrip.Ladder && rope.A.Tie == RopeTie.Body && rope.B.Tie == RopeTie.Loose
                && dropLen > 8.0 && dropLen < 20.0 && topY - footY > 5.0 && tagHas,
                $"len={dropLen:0.0}, topY={topY:0.0}, footY={footY:0.0}, grip={rope?.Spec.Grip}, tag={tagHas}");

            // Haul back up.
            bool haulOk = BoardingLadder.ToggleAboard(s.Body, rail, atlas, ba, out bool stillDep, out _);
            bool goneAfterHaul = ropeId.HasValue && atlas.GetRope(ropeId.Value) == null && BoardingLadder.DeployedRope(s.Body, rail, atlas) == null
                && !s.Body.Tags.ContainsKey(BoardingLadder.Tag);
            Check("second toggle hauls up boarding ladder and clears tag",
                haulOk && !stillDep && goneAfterHaul,
                $"haulOk={haulOk}, deployed={stillDep}, gone={goneAfterHaul}");

            // High-altitude clamp (MaxLength = 32) and low-drop clamp (MinLength = 3).
            double highDrop = BoardingLadder.MeasureDrop(ba, new Vec3d(h.O.X + 45, h.Surface + 60, h.O.Z));
            double lowDrop = BoardingLadder.MeasureDrop(ba, new Vec3d(h.O.X + 45, h.Surface + 1.2, h.O.Z));
            Check("boarding ladder length clamps to [3, 32] blocks",
                Math.Abs(highDrop - BoardingLadder.MaxLength) < 1e-6 && Math.Abs(lowDrop - BoardingLadder.MinLength) < 1e-6,
                $"highDrop={highDrop:0.0}, lowDrop={lowDrop:0.0}");

            // Block-break prune: deploy, remove block from ship, tick -> orphan rope pruned.
            BoardingLadder.ToggleAboard(s.Body, rail, atlas, ba, out bool dep2, out _);
            var id2 = BoardingLadder.DeployedRope(s.Body, rail, atlas);
            s.Body.SetBlock(rail.X, rail.Y, rail.Z, "game:air");
            Run(.2);
            bool pruned = dep2 && id2.HasValue && atlas.GetRope(id2.Value) == null && !s.Body.Tags.ContainsKey(BoardingLadder.Tag);
            Check("removing boarding ladder block prunes deployed rope automatically",
                pruned,
                $"dep2={dep2}, ropeStillExists={id2.HasValue && atlas.GetRope(id2.Value) != null}, hasTag={s.Body.Tags.ContainsKey(BoardingLadder.Tag)}");

            // 4. Airship capstan anchor holds in 4 m/s wind, and flags AnchorDragging when overloaded.
            Blow(_ => new Vec3d(4, 0, 0));
            bool airDrop = s.DropAnchor(ba, 40);
            var ap0 = s.Body.Position.Clone();
            double airDrift = 0;
            bool airDragNormal = false;
            for (int i = 0; i < 60; i++)
            {
                Run(.5);
                airDrift = Math.Max(airDrift, s.Body.Position.DistanceTo(ap0));
                if (s.AnchorDragging) airDragNormal = true;
                if (i % 15 == 0) yield return .02;
            }
            Check("airship capstan anchor holds aloft in 4 m/s wind without dragging",
                airDrop && s.Anchored && !airDragNormal && airDrift < 12.0,
                $"drop={airDrop}, drift={airDrift:0.00}, dragged={airDragNormal}");

            // Overload the anchor past its holding limit with a 30 m/s hurricane so AnchorDragging triggers genuinely.
            Blow(_ => new Vec3d(30, 0, 0));
            bool triggeredDrag = false;
            double maxHoldKN = Math.Min(Ship.CapstanHoldNewtons, Math.Max(s.Mass * 8, s.Moves * 2.5)) / 1000.0;
            for (int i = 0; i < 240; i++)
            {
                Run(.1);
                if (s.AnchorDragging) { triggeredDrag = true; break; }
                if (i % 40 == 39) yield return .02;
            }
            s.RaiseAnchor();
            bool clearedDrag = !s.AnchorDragging && !s.Anchored;
            Check("overloaded capstan anchor sets AnchorDragging and RaiseAnchor clears it",
                triggeredDrag && clearedDrag,
                $"triggered={triggeredDrag}, cleared={clearedDrag}, maxHoldKN={maxHoldKN:0}");

            // 5. Ashore boarding ladder: toggle on quay, toggle off, toggle on then break block -> OnBlockRemoved stows rope.
            var quayPos = new BlockPos(h.O.X - 6, h.Surface + 5, h.O.Z + 8, 0);
            ba.SetBlock(ladderId, quayPos);
            var ashoreBlk = ba.GetBlock(quayPos);
            bool a1 = BoardingLadder.ToggleAshore(quayPos, ashoreBlk, atlas, ba, out bool aDep1, out double aLen1);
            int worldRopesAfterDeploy = atlas.Ropes.Count(r => r.Spec.Kind == BoardingLadder.Kind && r.A.Tie == RopeTie.World && r.A.Cell != null && r.A.Cell.Equals(quayPos));
            bool a2 = BoardingLadder.ToggleAshore(quayPos, ashoreBlk, atlas, ba, out bool aDep2, out _);
            int worldRopesAfterStow = atlas.Ropes.Count(r => r.Spec.Kind == BoardingLadder.Kind && r.A.Tie == RopeTie.World && r.A.Cell != null && r.A.Cell.Equals(quayPos));
            BoardingLadder.ToggleAshore(quayPos, ashoreBlk, atlas, ba, out bool aDep3, out _);
            ba.SetBlock(0, quayPos);
            int worldRopesAfterBreak = atlas.Ropes.Count(r => r.Spec.Kind == BoardingLadder.Kind && r.A.Tie == RopeTie.World && r.A.Cell != null && r.A.Cell.Equals(quayPos));
            Check("ashore boarding ladder deploys, stows, and cleans up on block removal",
                a1 && aDep1 && aLen1 >= BoardingLadder.MinLength && worldRopesAfterDeploy == 1
                && a2 && !aDep2 && worldRopesAfterStow == 0
                && aDep3 && worldRopesAfterBreak == 0,
                $"deploy={worldRopesAfterDeploy}, stow={worldRopesAfterStow}, afterBreak={worldRopesAfterBreak}, len={aLen1:0.0}");

            // 5b. CastOff with an ashore-deployed boarding ladder on the hull stows it cleanly before assembly (no orphan rope).
            Clear();
            var castBoatPos = At(30, -8);
            h.Boat(castBoatPos, 5);
            var cleatAshore = castBoatPos.AddCopy(0, 1, 2);
            ba.SetBlock(ladderId, cleatAshore);
            BoardingLadder.ToggleAshore(cleatAshore, ba.GetBlock(cleatAshore), atlas, ba, out bool depBeforeCast, out _);
            int beforeCastRopes = atlas.Ropes.Count(r => r.Spec.Kind == BoardingLadder.Kind);
            bool castOk2 = yard.CastOff(null, castBoatPos.AddCopy(3, 1, 0), out var castShip2);
            int afterCastRopes = atlas.Ropes.Count(r => r.Spec.Kind == BoardingLadder.Kind);
            Check("CastOff stows ashore-deployed boarding ladder on hull before assembly without orphaning",
                depBeforeCast && beforeCastRopes == 1 && castOk2 && castShip2 != null && afterCastRopes == 0,
                $"before={beforeCastRopes}, cast={castOk2}, after={afterCastRopes}");

            // 5c. RopeWerks coexistence: knife cannot cut boarding ladder, OnRopeBroke clears broken segments, and RopeWerksActive respects villagers.off.
            var capC = castShip2.Body.GetBlockPositions().First(p => castShip2.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan"));
            var railC = capC.AddCopy(-2, 0, 2);
            castShip2.Body.SetBlock(railC.X, railC.Y, railC.Z, "horizonshulls:boardingladder-south");
            Run(.1);
            BoardingLadder.ToggleAboard(castShip2.Body, railC, atlas, ba, out bool depC, out _);
            var idC = BoardingLadder.DeployedRope(castShip2.Body, railC, atlas);
            var ropeC = idC.HasValue ? atlas.GetRope(idC.Value) : null;
            bool knifeBlocked = true;
            if (rwLoaded && ropeC != null)
            {
                var cutter = Person("ladder-cutter", 990310);
                var knife = sapi.World.GetItem(new AssetLocation("game:knife-generic-copper"));
                cutter.Slot.Itemstack = new ItemStack(knife, 1);
                knifeBlocked = !RopeWerks.RopeSystem.Cuts(cutter.Player, ropeC);
            }
            if (ropeC != null)
            {
                var parted = atlas.PartRope(ropeC.Id, ropeC.Length * 0.5);
                if (parted is { Length: 2 })
                    BoardingLadder.OnRopeBroke(parted[0], parted[1], atlas, new[] { castShip2 });
            }
            int orphansAfterBreak = atlas.Ropes.Count(r => r.Spec.Kind == BoardingLadder.Kind);
            bool tagClearedAfterBreak = !castShip2.Body.Tags.ContainsKey(BoardingLadder.Tag);
            bool activeDefault = ShipYard.RopeWerksActive(sapi) == rwLoaded;
            object prevOff = sapi.ObjectCache.TryGetValue("villagers.off", out var rawOff) ? rawOff : null;
            sapi.ObjectCache["villagers.off"] = new[] { "ropewerks" };
            bool inactiveWhenOff = !ShipYard.RopeWerksActive(sapi);
            if (prevOff != null) sapi.ObjectCache["villagers.off"] = prevOff; else sapi.ObjectCache.Remove("villagers.off");
            Check("boarding ladder blocks knife-cutting, cleans up broken segments, and honors villagers.off switch",
                depC && knifeBlocked && orphansAfterBreak == 0 && tagClearedAfterBreak && activeDefault && inactiveWhenOff,
                $"knifeBlocked={knifeBlocked}, orphans={orphansAfterBreak}, tagCleared={tagClearedAfterBreak}, activeDefault={activeDefault}, inactiveWhenOff={inactiveWhenOff}");

            // 6. Genuine >= 50 t floating base capstan anchor holds aloft in 4 m/s wind + WatchHelms large-ship drag warning & 8s rate-limit.
            Clear(); Room();
            Blow(_ => new Vec3d(4, 0, 0));
            var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
            var asm = sys.GetType().Assembly;
            var reg = asm.GetType("AtlasCore.Runtime.AtlasGridRegistry").GetMethod("ForSide", (BindingFlags)62).Invoke(null, new object[] { EnumAppSide.Server });
            var conf = reg.GetType().GetProperty("Config", (BindingFlags)62)?.GetValue(reg) ?? reg.GetType().GetField("Config", (BindingFlags)62).GetValue(reg);
            int cap0 = (int)conf.GetType().GetProperty("MaxBlocksPerGrid").GetValue(conf);
            conf.GetType().GetProperty("MaxBlocksPerGrid").SetValue(conf, 200000);
            try
            {
                var bc = new BlockPos(h.O.X + 48, h.Surface + 4, h.O.Z, 0);
                var baseCap = Base(bc, 44, 20, 2, 220000, out _, out _, out _);
                yield return .5;
                if (atlas.TryAssembleFromWorld("ship", baseCap, 200, out var baseBody, out var why) && baseBody != null)
                {
                    baseBody.SetTag(Ship.BowTag, "east");
                    // Load balanced iron ballast blocks onto the deck so the floating base truly exceeds 50 tonnes!
                    int ironPlaced = 0;
                    for (int ix = -16; ix <= 16 && baseBody.Mass < 52000; ix += 8)
                    {
                        baseBody.SetBlock(ix, 1, -2, "game:metalblock-new-plain-iron");
                        ironPlaced++;
                        if (baseBody.Mass >= 52000) break;
                        baseBody.SetBlock(ix, 1, 2, "game:metalblock-new-plain-iron");
                        ironPlaced++;
                    }
                    var bs = yard.Get(baseBody.Id);
                    bs.Fill();
                    Warm(bs, 1.04);
                    bs.Climb = 1;
                    for (int k = 0; k < 400 && bs.Height(ba) < 8; k++)
                    {
                        Run(1);
                        if (k % 10 == 0) yield return .02;
                    }
                    bs.Climb = 0;
                    Run(4);
                    double aloft = bs.Height(ba), least = aloft; bool baseDrop = bs.DropAnchor(ba, 40);
                    var bPos0 = baseBody.Position.Clone();
                    double baseDrift = 0;
                    bool baseDrag = false;
                    for (int i = 0; i < 40; i++)
                    {
                        Run(.5);
                        baseDrift = Math.Max(baseDrift, baseBody.Position.DistanceTo(bPos0));
                        if (bs.AnchorDragging) baseDrag = true;
                        least = Math.Min(least, bs.Height(ba));
                        if (i % 10 == 0) yield return .02;
                    }
                    Check("floating base (>= 50 t) capstan anchor holds aloft in 4 m/s wind",
                        baseBody.Mass >= 50000 && aloft > 4 && least > .5 && baseDrop && bs.Anchored && !baseDrag && baseDrift < 12.0,
                        $"mass={bs.Mass / 1000:0.0} t (iron={ironPlaced}), moves={bs.Moves / 1000:0.0} t, {aloft:0.0} blocks up, {least:0.0} at least at anchor, drop={baseDrop}, drift={baseDrift:0.00}, dragged={baseDrag}");

                    // Verify NotifyAnchorDrag reaches a player on a large base > 36 blocks from center and rate-limits to 8 s.
                    // At 45 blocks a second the capstan still holds her, as it should. This storm is more than it can hold, and it blows her towards the middle of the loaded land.
                    Blow(_ => new Vec3d(-80, 0, 0));
                    for (int i = 0; i < 200 && !bs.AnchorDragging; i++)
                    {
                        Run(.1);
                        if (tell && i % 20 == 0) Log($"A {i * .1:0} s: {baseBody.Position.DistanceTo(bPos0):0.0} from where she lay, moves {baseBody.LinearVelocity.X:0.0} {baseBody.LinearVelocity.Y:0.0} {baseBody.LinearVelocity.Z:0.0}, drag {baseBody.Drag.X / 1000:0} kN, {bs.Moves / 1000:0} t to be moved, keel {bs.Height(ba):0.0} over the ground");
                        if (i % 40 == 39) yield return .02;
                    }
                    var watcher = Person("base-watcher", 990311);
                    // Stand 40 blocks from ship center (within BoundingRadius + 16, outside legacy 36 m cutoff).
                    watcher.Body.Pos.SetPos(baseBody.Position.X + 40, baseBody.Position.Y, baseBody.Position.Z);
                    var notify = typeof(ShipYard).GetMethod("NotifyAnchorDrag", BindingFlags.NonPublic | BindingFlags.Instance);
                    bool w1 = (bool)notify.Invoke(yard, new object[] { bs, 100000L, new[] { watcher.Player } });
                    bool w2 = (bool)notify.Invoke(yard, new object[] { bs, 104000L, new[] { watcher.Player } });
                    bool w3 = (bool)notify.Invoke(yard, new object[] { bs, 109000L, new[] { watcher.Player } });
                    int dragMsgs = watcher.Told.Count(t => t.Contains("anchor-drags"));
                    Check("WatchHelms notifies players on large floating bases of anchor drag with 8s rate-limit",
                        bs.AnchorDragging && w1 && !w2 && w3 && dragMsgs == 2,
                        $"dragging={bs.AnchorDragging}, w1={w1}, w2={w2}, w3={w3}, msgs={dragMsgs}, rad={baseBody.BoundingRadius:0.0}");
                    bs.RaiseAnchor();
                }
                else
                {
                    Check("floating base (>= 50 t) capstan anchor holds aloft in 4 m/s wind", false, $"assemble failed: {why}");
                }
            }
            finally
            {
                conf.GetType().GetProperty("MaxBlocksPerGrid").SetValue(conf, cap0);
            }

            Blow(null); Clear();
        }

        IEnumerable<double> BeforeNoRopeRestart()
        {
            Clear(); Calm();
            var ba = sapi.World.BlockAccessor;
            var s = Flyer(45, h.Surface, 0);
            yield return .5;
            Up(s, 10);
            s.DropAnchor(ba, 40);
            var cap = s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:capstan"));
            var rail = cap.AddCopy(-3, 0, 2);
            s.Body.SetBlock(rail.X, rail.Y, rail.Z, "horizonshulls:boardingladder-south");
            Run(.1);
            BoardingLadder.ToggleAboard(s.Body, rail, atlas, ba, out bool dep, out double len);
            var id = BoardingLadder.DeployedRope(s.Body, rail, atlas);
            Run(1);
            sapi.WorldManager.SaveGame.StoreData("hulls.ladder.id", id.HasValue ? id.Value.ToByteArray() : Array.Empty<byte>());
            sapi.WorldManager.SaveGame.StoreData("hulls.ladder.cell", System.Text.Encoding.UTF8.GetBytes($"{rail.X},{rail.Y},{rail.Z}"));
            Log($"BEFORE NOROPE RESTART dep={dep} len={len:0.0} id={id}");
            yield return .1;
        }

        IEnumerable<double> AfterNoRopeRestart()
        {
            Calm();
            yield return 2;
            var ba = sapi.World.BlockAccessor;
            var idBytes = sapi.WorldManager.SaveGame.GetData("hulls.ladder.id");
            var expectedId = idBytes is { Length: 16 } ? new Guid(idBytes) : Guid.Empty;
            var parts = System.Text.Encoding.UTF8.GetString(sapi.WorldManager.SaveGame.GetData("hulls.ladder.cell") ?? Array.Empty<byte>()).Split(',');
            var cell = parts.Length == 3 ? new BlockPos(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), 0) : null;
            var body = atlas.GetAllBodies().FirstOrDefault();
            var s = body == null ? null : yard.Get(body.Id);
            var restoredId = body != null && cell != null ? BoardingLadder.DeployedRope(body, cell, atlas) : null;
            var rope = restoredId.HasValue ? atlas.GetRope(restoredId.Value) : null;
            bool okRestore = s != null && expectedId != Guid.Empty && restoredId == expectedId && rope != null && rope.Spec.Grip == RopeGrip.Ladder && s.Anchored;
            Check("deployed boarding ladder and capstan anchor survive server restart",
                okRestore,
                $"expected={expectedId}, restored={restoredId}, rope={rope != null}, anchored={s?.Anchored}");
            if (body != null && cell != null)
            {
                bool haulOk = BoardingLadder.ToggleAboard(body, cell, atlas, ba, out bool depAfter, out _);
                Check("boarding ladder hauls up cleanly after server restart",
                    haulOk && !depAfter && atlas.GetRope(expectedId) == null && !body.Tags.ContainsKey(BoardingLadder.Tag),
                    $"haulOk={haulOk}, depAfter={depAfter}, ropeGone={atlas.GetRope(expectedId) == null}");
            }
            Clear();
        }
    }
}
