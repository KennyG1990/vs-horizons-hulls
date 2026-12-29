using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    public sealed partial class Robot
    {
        /// <summary>
        /// End-to-end live dedicated-server suite for Better Ropes &amp; Chains (vs-ropewerks#8 + Atlas Core RopeGuide/Turns/KnotFactor):
        /// 2:1 gun tackle, 4:1 double tackle, pulley break cleanup, capstan turns (0 vs 3, no hauling cheat, reed snap, UX),
        /// knotted (0.65) vs eye-spliced (0.95) breaking load &amp; field cut, land claims, and active 4:1 tick cost.
        /// </summary>
        IEnumerable<double> BetterRopes()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            var rs = sapi.ModLoader.GetModSystem<RopeSystem>();
            var doMethod = typeof(RopeSystem).GetMethod("Do", BindingFlags.Instance | BindingFlags.NonPublic);
            void SendDeed(IServerPlayer p, RopeDeed d) => doMethod.Invoke(rs, new object[] { p, d });
            var who = Person("rigger", 990088);
            var stranger = Person("stranger", 990089);

            int plankId = (sapi.World.GetBlock(new AssetLocation("game:planks-aged-ud")) ?? sapi.World.GetBlock(new AssetLocation("game:planks-oak-hor"))).Id;
            int logId = (sapi.World.GetBlock(new AssetLocation("game:log-placed-oak-ud")) ?? sapi.World.GetBlock(new AssetLocation("game:log-grown-oak-ud"))).Id;
            int stoneId = sapi.World.GetBlock(new AssetLocation("game:rock-granite")).Id;
            int ringUpId = sapi.World.GetBlock(new AssetLocation("ropewerks:ring-up")).Id;
            int pulleyUpId = sapi.World.GetBlock(new AssetLocation("ropewerks:pulley-up")).Id;
            int pulleyDownId = sapi.World.GetBlock(new AssetLocation("ropewerks:pulley-down")).Id;
            int winchId = sapi.World.GetBlock(new AssetLocation("ropewerks:winch-north")).Id;
            var flaxItem = sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) as ItemCoil;
            var reedItem = sapi.World.GetItem(new AssetLocation("ropewerks:coil-reed")) as ItemCoil;
            var ironItem = sapi.World.GetItem(new AssetLocation("ropewerks:coil-iron")) as ItemCoil;

            BlockPos BasePos(int dx, int dy, int dz) => new(h.O.X + dx, h.Surface + dy, h.O.Z + dz, 0);
            void Wipe(int x0, int x1, int y0, int y1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                            ba.SetBlock(0, BasePos(x, y, z));
            }
            double TailTensionOf(IRope r)
            {
                var lineObj = r.GetType().GetProperty("Line", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(r);
                if (lineObj == null) return r.Tension;
                var prop = lineObj.GetType().GetProperty("TailTension", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                return prop != null ? (double)prop.GetValue(lineObj) : r.Tension;
            }

            // Build solid flat test pad at x=50..66, z=20..36 so loads rest cleanly on solid ground.
            int padX = 56, padZ = 28;
            for (int x = padX - 8; x <= padX + 8; x++)
                for (int z = padZ - 8; z <= padZ + 8; z++)
                {
                    ba.SetBlock(stoneId, BasePos(x, 0, z));
                    for (int y = 1; y <= 14; y++) ba.SetBlock(0, BasePos(x, y, z));
                }
            yield return .05;

            // ------------------------------------------------------------ 1. 2:1 Gun Tackle (1,845 kg load lifted by 1,100 kg hand winch) + auto-settle
            {
                // Overhead gantry at y=9: dead-end beam at (padX, 9, padZ), winch at (padX, 9, padZ+1).
                var beamPos = BasePos(padX, 9, padZ);
                var winchPos = BasePos(padX, 9, padZ + 1);
                ba.SetBlock(stoneId, beamPos);
                ba.SetBlock(stoneId, BasePos(padX, 8, padZ + 1));
                ba.SetBlock(winchId, winchPos);
                var winch = ba.GetBlockEntity(winchPos) as WinchEntity;

                // 4 oak plank blocks (4 * 500 = 2,000 kg) + ring-up (25 kg) + pulley-up (20 kg) = ~2,045 kg (> 1,100 kg hand winch crank!).
                var load0 = BasePos(padX - 1, 1, padZ);
                var load1 = BasePos(padX, 1, padZ);
                var load2 = BasePos(padX + 1, 1, padZ);
                var load3 = BasePos(padX, 1, padZ + 1);
                var ringPos = BasePos(padX - 1, 2, padZ);
                var pulPos = BasePos(padX, 2, padZ);
                ba.SetBlock(plankId, load0); ba.SetBlock(plankId, load1); ba.SetBlock(plankId, load2); ba.SetBlock(plankId, load3);
                ba.SetBlock(ringUpId, ringPos);
                ba.SetBlock(pulleyUpId, pulPos);

                // 1a. Negative control: 1:1 direct winch tie to the ring CANNOT lift 2,045 kg on a 1,100 kg crank.
                who.Told.Clear();
                who.Slot.Itemstack = flaxItem.Roll(30, 1, true);
                winch.PutOn(who.Player, who.Slot, flaxItem);
                var directRope = winch.Rope;
                winch.Brake(false);
                who.Body.Pos.SetPos(winchPos.X + 0.5, winchPos.Y, winchPos.Z + 1.5);
                SendDeed(who.Player, new RopeDeed { Rope = directRope.Id.ToString("N"), What = RopeAct.TakeEnd, EndB = false });
                who.Body.Pos.SetPos(ringPos.X + 0.5, ringPos.Y + 0.5, ringPos.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = ringPos, Face = BlockFacing.UP, HitPosition = new Vec3d(0.5, 0.5, 0.5) });
                for (int i = 0; i < 40; i++) { winch.Hold(who.Player, false); Run(0.2); if (i % 5 == 0) yield return 0.05; }
                winch.LetGo();
                bool directStayedDown = atlas.GetAllBodies().Count == 0 && ba.GetBlock(load1).Id == plankId;
                foreach (var rr in atlas.Ropes.ToList()) atlas.RemoveRope(rr.Id);
                who.Slot.Itemstack = null;
                yield return .05;

                // 1b. Positive: 2:1 gun tackle (winch -> reeve through pulley-up on load -> dead-end on beam).
                who.Told.Clear();
                who.Slot.Itemstack = flaxItem.Roll(35, 1, true);
                winch.PutOn(who.Player, who.Slot, flaxItem);
                var tackle = winch.Rope;
                winch.Brake(false);
                who.Body.Pos.SetPos(winchPos.X + 0.5, winchPos.Y, winchPos.Z + 1.5);
                SendDeed(who.Player, new RopeDeed { Rope = tackle.Id.ToString("N"), What = RopeAct.TakeEnd, EndB = false });
                // Right-click BlockPulley (normal RMB, tiePulleyBecket=false) -> reeves and keeps coil in hand!
                who.Body.Pos.SetPos(pulPos.X + 0.5, pulPos.Y + 0.5, pulPos.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = pulPos, Face = BlockFacing.UP, HitPosition = new Vec3d(0.5, 0.5, 0.5) });
                bool reevedInHand = tackle.Guides.Count == 1 && ItemCoil.RopeOf(who.Slot.Itemstack) == tackle.Id;
                string diag1 = $"g={tackle.Guides.Count},slot={ItemCoil.RopeOf(who.Slot.Itemstack) == tackle.Id},aTie={tackle.A.Tie},blk={ba.GetBlock(pulPos)?.GetType().Name},told={string.Join(",", who.Told)}";
                // Tie dead-end A onto overhead beam.
                who.Body.Pos.SetPos(beamPos.X + 0.5, beamPos.Y - 1.0, beamPos.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = beamPos, Face = BlockFacing.DOWN, HitPosition = new Vec3d(0.5, 0.0, 0.5) });
                // Crank the SAME 1,100 kg (700 W) hand winch (~57 s sim time to lift 2,045 kg 2 blocks at 700 W).
                double y0 = load1.Y + 0.5;
                double maxLift = 0, hoistTailKg = 0;
                ISubGridBody liftedBody = null;
                for (int i = 0; i < 200; i++)
                {
                    winch.Hold(who.Player, false);
                    Run(0.35);
                    if (i % 4 == 0) yield return 0.05; // let RingEntity 200ms game tick listener run
                    liftedBody ??= atlas.GetAllBodies().FirstOrDefault(b => b.Tags.ContainsKey("atlasLoose"));
                    if (liftedBody != null)
                    {
                        double lift = liftedBody.Position.Y - y0;
                        if (lift > maxLift) { maxLift = lift; hoistTailKg = TailTensionOf(tackle) / 9.81; }
                        if (maxLift > 2.0) break;
                    }
                }
                winch.LetGo();
                bool migratedToBody = liftedBody != null && tackle.Guides.Count == 1 && tackle.Guides[0].At.Tie == RopeTie.Body && tackle.Guides[0].At.BodyId == liftedBody.Id;
                double loadMassKg = liftedBody?.Mass ?? 2045.0;
                bool ratioRight = hoistTailKg > loadMassKg * 0.44 && hoistTailKg < loadMassKg * 0.62;
                Check("2:1 gun tackle lifts 2,045 kg on a 1,100 kg hand winch (1:1 failed) with ~50% winch tension & pulley migration",
                    directStayedDown && reevedInHand && migratedToBody && maxLift > 1.5 && ratioRight,
                    $"directDown={directStayedDown}, reevedInHand={reevedInHand}({diag1}), migrated={migratedToBody}, lift={maxLift:0.00}b, mass={loadMassKg:0}kg, winchTail={hoistTailKg:0}kg");

                // 1c. Release winch -> load lowers back to pad and auto-settles with BlockPulley intact & Guide migrated back to World.
                winch.Set(2); // 1.2 b/s controlled release
                winch.Brake(false);
                bool settledBack = false;
                for (int i = 0; i < 90 && !settledBack; i++)
                {
                    Run(0.15);
                    if (i % 5 == 0) yield return 0.05;
                    settledBack = atlas.GetAllBodies().Count == 0;
                }
                bool pulleyBack = settledBack && tackle.Guides.Count == 1 && tackle.Guides[0].At.Tie == RopeTie.World
                    && tackle.Guides[0].At.Cell != null && ba.GetBlock(tackle.Guides[0].At.Cell) is BlockPulley;
                Check("2:1 ringed load auto-settles back to world blocks with BlockPulley intact and RopeGuide migrated to World",
                    pulleyBack,
                    $"settled={settledBack}, guides={tackle.Guides.Count}, tie={(tackle.Guides.Count > 0 ? tackle.Guides[0].At.Tie.ToString() : "none")}, cell={tackle.Guides.FirstOrDefault()?.At.Cell}");

                Clear();
                Wipe(padX - 4, padX + 4, 1, 11, padZ - 4, padZ + 4);
                yield return .05;
            }

            // ------------------------------------------------------------ 2. 4:1 Double Tackle (~3,085 kg lifted by 1,100 kg hand winch) + Pulley Break Cleanup
            {
                var beamL = BasePos(padX - 1, 10, padZ);
                var beamC = BasePos(padX, 10, padZ);
                var fixedPulPos = BasePos(padX, 9, padZ);
                var winchSupport = BasePos(padX + 1, 9, padZ + 1);
                var winchPos = BasePos(padX + 1, 10, padZ + 1);
                ba.SetBlock(stoneId, beamL);
                ba.SetBlock(stoneId, beamC);
                ba.SetBlock(pulleyDownId, fixedPulPos);
                ba.SetBlock(stoneId, winchSupport);
                ba.SetBlock(winchId, winchPos);
                var winch = ba.GetBlockEntity(winchPos) as WinchEntity;

                // 4 oak logs (~3,020 kg) + 1 ring (25 kg) + 2 pulleys (40 kg) = ~3,085 kg (~2.8x the 1,100 kg hand winch crank!).
                var cells4 = new List<BlockPos>();
                for (int i = -1; i <= 2; i++)
                {
                    var p = BasePos(padX + i, 1, padZ);
                    ba.SetBlock(logId, p);
                    cells4.Add(p);
                }
                var r4 = BasePos(padX - 1, 2, padZ);
                var p4a = BasePos(padX, 2, padZ);
                var p4b = BasePos(padX + 1, 2, padZ);
                ba.SetBlock(ringUpId, r4); ba.SetBlock(pulleyUpId, p4a); ba.SetBlock(pulleyUpId, p4b);
                cells4.Add(r4); cells4.Add(p4a); cells4.Add(p4b);

                // Assemble directly into a loose body to test pure 4:1 tackle physics + high-mass lift cleanly.
                var body4 = atlas.Assemble("tackle4", cells4, new Dictionary<string, string> { ["atlasLoose"] = "1", ["atlasSimple"] = "1" });
                double y0 = body4.Position.Y, mass4 = body4.Mass;

                who.Slot.Itemstack = flaxItem.Roll(60, 1, true);
                winch.PutOn(who.Player, who.Slot, flaxItem);
                var r4Line = winch.Rope;
                // A(beamL) -> G0(p4a on body4) -> G1(fixedPulPos on beamC) -> G2(p4b on body4) -> B(winch).
                var localP4a = new Vec3d(p4a.X - cells4[0].X + 0.5, p4a.Y - cells4[0].Y + 0.58, p4a.Z - cells4[0].Z + 0.5);
                var localP4b = new Vec3d(p4b.X - cells4[0].X + 0.5, p4b.Y - cells4[0].Y + 0.58, p4b.Z - cells4[0].Z + 0.5);
                var beamLPt = new Vec3d(beamL.X + 0.5, beamL.Y - 0.08, beamL.Z + 0.5);
                var fixedPulPt = new Vec3d(fixedPulPos.X + 0.5, fixedPulPos.Y + 0.42, fixedPulPos.Z + 0.5);
                var wP4a = body4.LocalToWorld(localP4a);
                var wP4b = body4.LocalToWorld(localP4b);
                var wWinch = r4Line.B.At;
                double exact4Len = beamLPt.DistanceTo(wP4a) + wP4a.DistanceTo(fixedPulPt) + fixedPulPt.DistanceTo(wP4b) + wP4b.DistanceTo(wWinch);
                atlas.TieRope(r4Line.Id, false, RopeEnd.ToWorld(beamLPt, beamL));
                atlas.AddRopeGuide(r4Line.Id, new RopeGuide { At = RopeEnd.ToBody(body4.Id, localP4a, new BlockPos(p4a.X - cells4[0].X, p4a.Y - cells4[0].Y, p4a.Z - cells4[0].Z, 0)), Friction = PulleyOps.SheaveFriction, Turns = 0 });
                atlas.AddRopeGuide(r4Line.Id, new RopeGuide { At = RopeEnd.ToWorld(fixedPulPt, fixedPulPos), Friction = PulleyOps.SheaveFriction, Turns = 0 });
                atlas.AddRopeGuide(r4Line.Id, new RopeGuide { At = RopeEnd.ToBody(body4.Id, localP4b, new BlockPos(p4b.X - cells4[0].X, p4b.Y - cells4[0].Y, p4b.Z - cells4[0].Z, 0)), Friction = PulleyOps.SheaveFriction, Turns = 0 });
                atlas.SetRopeLength(r4Line.Id, exact4Len + 0.1, 60.0);

                // 700 W human hand crank lifting ~3,085 kg 1.7 blocks requires ~74 s of sim time (< 50 ms wall clock via Run).
                double maxLift4 = 0, tailKg4 = 0;
                for (int i = 0; i < 240; i++)
                {
                    winch.Hold(who.Player, false);
                    Run(0.5);
                    double lift = body4.Position.Y - y0;
                    if (lift > maxLift4) { maxLift4 = lift; tailKg4 = TailTensionOf(r4Line) / 9.81; }
                    if (maxLift4 > 1.7) break;
                }
                winch.LetGo();
                if (tailKg4 <= 0) tailKg4 = TailTensionOf(r4Line) / 9.81;
                bool ratio4Ok = tailKg4 > mass4 * 0.21 && tailKg4 < mass4 * 0.34;
                Check("4:1 double tackle lifts ~3,085 kg on a 1,100 kg hand winch with ~25% winch tension",
                    maxLift4 > 1.5 && ratio4Ok,
                    $"mass={mass4:0}kg, lift={maxLift4:0.00}b, len={r4Line.Length:0.0}/{exact4Len:0.0}, winchTail={tailKg4:0}kg ({tailKg4 / mass4 * 100:0.0}%)");

                // 2b. Performance check on active 4:1 double tackle (< 80 us/tick p10 via Toil.Now).
                var sys = sapi.ModLoader.Systems.First(m => m.GetType().Name == "AtlasPhysicsModSystem");
                var yardObj = sys.GetType().GetField("ropes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sys);
                var stepMi = yardObj.GetType().GetMethod("Step", BindingFlags.Public | BindingFlags.Instance);
                Action<double> stepFn = stepMi.GetParameters().Length == 2
                    ? ((Action<double, IReadOnlySet<Guid>>)Delegate.CreateDelegate(typeof(Action<double, IReadOnlySet<Guid>>), yardObj, stepMi)) is var fn2 ? (dt => fn2(dt, null)) : null
                    : (Action<double>)Delegate.CreateDelegate(typeof(Action<double>), yardObj, stepMi);
                body4.Wake();
                for (int round = 0; round < 4; round++)
                {
                    for (int w = 0; w < 400; w++) { body4.Wake(); stepFn(0.025); stepFn(0.025); }
                    yield return 0.05;
                }
                var times = new double[200];
                for (int k = 0; k < times.Length; k++)
                {
                    body4.Wake();
                    double t0 = Toil.Now;
                    stepFn(0.025); stepFn(0.025);
                    times[k] = (Toil.Now - t0) * 1000.0;
                }
                Array.Sort(times);
                double p10Us = times[times.Length / 10];
                Check("active 4:1 double tackle server cost stays < 80 us/tick p10",
                    p10Us < 80.0,
                    $"active4x1 p10={p10Us:0.0} us/tick (median={times[times.Length / 2]:0.0} us)");

                // 2c. Breaking fixed overhead pulley block cleanly removes its RopeGuide without crashing.
                ba.SetBlock(0, fixedPulPos);
                Run(0.5);
                bool guideDropped = r4Line.Guides.Count == 2 && double.IsFinite(body4.Position.Y);
                Check("breaking a pulley block cleanly drops its RopeGuide via RopeYard.Check",
                    guideDropped,
                    $"guidesAfterBreak={r4Line.Guides.Count}, bodyY={body4.Position.Y:0.00}");

                Clear();
                Wipe(padX - 4, padX + 4, 1, 11, padZ - 4, padZ + 4);
                yield return .05;
            }

            // ------------------------------------------------------------ 3. Capstan Turns Around a Post (0 vs 3 turns, lower, no haul cheat, reed snap, UX)
            {
                var postPos = BasePos(padX, 11, padZ);
                var tailPos = BasePos(padX + 4, 11, padZ);
                ba.SetBlock(stoneId, postPos);
                ba.SetBlock(stoneId, tailPos);

                ISubGridBody Make2800KgLoad(int startY)
                {
                    var cs = new List<BlockPos>();
                    for (int i = 0; i < 4; i++)
                    {
                        var p = BasePos(padX + (i % 2), startY + (i / 2), padZ);
                        ba.SetBlock(logId, p);
                        cs.Add(p);
                    }
                    return atlas.Assemble("capload", cs, new Dictionary<string, string> { ["atlasLoose"] = "1", ["atlasSimple"] = "1" });
                }

                var postPt = new Vec3d(postPos.X + 0.5, postPos.Y + 0.5, postPos.Z + 0.5);
                var tailPt = new Vec3d(tailPos.X + 0.5, tailPos.Y + 0.5, tailPos.Z + 0.5);
                // Use 2-strand laid flax (~7.2 t line) for the ~3.0 t capstan load so realistic 1.4x dynamic catch stays safely under breaking load.
                var flax2Spec = flaxItem.SpecOf(flaxItem.Roll(20, 2, true));

                // 3a. 0 turns + 700 N tail brake -> drops immediately.
                var b0 = Make2800KgLoad(6);
                double y0a = b0.Position.Y;
                var endA0 = RopeEnd.ToBody(b0.Id, new Vec3d(0.5, 2.0, 0.5), new BlockPos(0, 1, 0, 0));
                endA0.KnotFactor = 0.95;
                var endB0 = RopeEnd.ToWorld(tailPt, tailPos);
                double len0Exact = b0.LocalToWorld(endA0.At).DistanceTo(postPt) + postPt.DistanceTo(tailPt);
                var r0 = atlas.AddRope(flax2Spec, endA0, endB0, len0Exact, 20.0);
                atlas.AddRopeGuide(r0.Id, new RopeGuide { At = RopeEnd.ToWorld(postPt, postPos), Friction = 0.04, Turns = 0 });
                atlas.DriveRope(r0.Id, new RopeDrive { Holds = 700, OutAtMost = 6.0 });
                Run(1.5);
                double drop0 = y0a - b0.Position.Y;
                Clear();
                Wipe(padX - 2, padX + 2, 1, 10, padZ - 2, padZ + 2);

                // 3b. 3 capstan turns (mu=0.22 -> ~63.2x) + 700 N tail brake -> holds ~3,020 kg dead still!
                var b3 = Make2800KgLoad(6);
                double y0b = b3.Position.Y, mass3 = b3.Mass;
                var endA3 = RopeEnd.ToBody(b3.Id, new Vec3d(0.5, 2.0, 0.5), new BlockPos(0, 1, 0, 0));
                endA3.KnotFactor = 0.95;
                var endB3 = RopeEnd.ToWorld(tailPt, tailPos);
                double len3Exact = b3.LocalToWorld(endA3.At).DistanceTo(postPt) + postPt.DistanceTo(tailPt);
                var r3 = atlas.AddRope(flax2Spec, endA3, endB3, len3Exact, 20.0);
                atlas.AddRopeGuide(r3.Id, new RopeGuide { At = RopeEnd.ToWorld(postPt, postPos), Friction = 0.22, Turns = 3 });
                atlas.DriveRope(r3.Id, new RopeDrive { Holds = 700, OutAtMost = 6.0 });
                Run(1.0);
                double ySettled3 = b3.Position.Y;
                Run(1.0);
                double drop3 = y0b - b3.Position.Y;
                double steadyDrift3 = Math.Abs(ySettled3 - b3.Position.Y);
                double tailKg3 = TailTensionOf(r3) / 9.81;
                double loadKg3 = r3.Tension / 9.81;

                // 3c. Lower smoothly by easing tail brake below 45 kgf (200 N, OutAtMost = 0.8 b/s).
                double yBeforeLower = b3.Position.Y;
                atlas.DriveRope(r3.Id, new RopeDrive { Holds = 200, OutAtMost = 0.8 });
                Run(1.5);
                double lowered = yBeforeLower - b3.Position.Y;

                // 3d. Hauling in against 3 capstan turns with 10.8 kN crank MUST NOT lift the 3,020 kg load (and must not spike/snap!).
                double yBeforeHaul = b3.Position.Y;
                atlas.DriveRope(r3.Id, new RopeDrive { Holds = 60, OutAtMost = 0, Pulls = WinchEntity.Crank, InAtMost = 0.9, Power = 700 });
                Run(1.5);
                double hauledUp = b3.Position.Y - yBeforeHaul;
                bool intactAfterHaul = atlas.GetRope(r3.Id) != null;

                Check("capstan 3 turns holds ~3,020 kg on 700 N tail (<100 kgf, <0.05 b drift), lowers smoothly, and blocks hauling lift cheat (0 turns dropped)",
                    drop0 > 3.5 && drop3 < 0.75 && steadyDrift3 < 0.05 && tailKg3 < 100.0 && loadKg3 > mass3 * 0.85 && lowered > 0.6 && hauledUp < 0.08 && intactAfterHaul,
                    $"drop0={drop0:0.00}b, drop3={drop3:0.00}b(drift={steadyDrift3:0.000}b), tail={tailKg3:0.0}kg, load={loadKg3:0}kg, lowered={lowered:0.00}b, hauledUp={hauledUp:0.00}b, intact={intactAfterHaul}");

                // 3e. Reed rope (0.5 t) with 3 capstan turns under 2,800 kg STILL SNAPS on the load side!
                Clear();
                Wipe(padX - 2, padX + 2, 1, 10, padZ - 2, padZ + 2);
                var bReed = Make2800KgLoad(6);
                var endAR = RopeEnd.ToBody(bReed.Id, new Vec3d(0.5, 2.0, 0.5), new BlockPos(0, 1, 0, 0));
                var rReed = atlas.AddRope(reedItem.Spec, endAR, RopeEnd.ToWorld(new Vec3d(tailPos.X + 0.5, tailPos.Y + 0.5, tailPos.Z + 0.5), tailPos), 8.0, 20.0);
                atlas.AddRopeGuide(rReed.Id, new RopeGuide { At = RopeEnd.ToWorld(new Vec3d(postPos.X + 0.5, postPos.Y + 0.5, postPos.Z + 0.5), postPos), Friction = 0.22, Turns = 3 });
                atlas.DriveRope(rReed.Id, new RopeDrive { Holds = 700, OutAtMost = 6.0 });
                bool reedSnapped = false;
                void OnSnap(IRope a, IRope b) { if (a.Id == rReed.Id) reedSnapped = true; }
                atlas.RopeBroke += OnSnap;
                Run(1.0);
                atlas.RopeBroke -= OnSnap;
                Check("reed rope (0.5 t) still snaps on the load side even with 3 capstan turns",
                    reedSnapped,
                    $"reedSnapped={reedSnapped}");

                // 3f. Survival UX: WrapPost (1->3->4, refuse 5), WrapTurn/UnwrapTurn, LetOut refused at 0 turns / allowed at 3 turns, HaulIn refused at 3 turns.
                Clear();
                Wipe(padX - 2, padX + 2, 1, 10, padZ - 2, padZ + 2);
                var bUx = Make2800KgLoad(6);
                who.Body.Pos.SetPos(postPos.X + 0.5, postPos.Y, postPos.Z + 1.5);
                var uxEndA = RopeEnd.ToBody(bUx.Id, new Vec3d(0.5, 2.0, 0.5), new BlockPos(0, 1, 0, 0));
                double uxLen = bUx.LocalToWorld(uxEndA.At).DistanceTo(postPt);
                var uxRope = atlas.AddRope(flax2Spec, uxEndA, RopeEnd.ToWorld(postPt, postPos), uxLen, 16.0);
                atlas.SetRopeKnotFactor(uxRope.Id, false, 0.95);
                atlas.SetRopeKnotFactor(uxRope.Id, true, 0.95);
                Run(0.8);
                double lenBefore0 = uxRope.Length;
                who.Told.Clear();
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.LetOut, EndB = true });
                bool letOutRefused0 = Math.Abs(uxRope.Length - lenBefore0) < 1e-4;
                // Wrap 3 turns via WrapTurn deed -> now LetOut succeeds, while HaulIn is still refused!
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.WrapTurn, EndB = true });
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.WrapTurn, EndB = true });
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.WrapTurn, EndB = true });
                int turnsAfter3 = uxRope.B.Turns;
                yield return 0.25; // clear 60ms LetOut throttle safely across tick jitter
                double lenBefore3 = uxRope.Length;
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.LetOut, EndB = true });
                bool letOutAllowed3 = uxRope.Length > lenBefore3 + 0.04;
                yield return 0.25;
                double lenBeforeHaul = uxRope.Length;
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.HaulIn, EndB = true });
                bool haulBlocked3 = uxRope.Length >= lenBeforeHaul - 1e-4;
                SendDeed(who.Player, new RopeDeed { Rope = uxRope.Id.ToString("N"), What = RopeAct.UnwrapTurn, EndB = true });
                int turnsAfterUnwrap = uxRope.B.Turns;

                // Test WrapPost while holding a tied coil (1->2->3->4, 5th refused).
                who.Slot.Itemstack = flaxItem.Roll(20, 1, false);
                who.Body.Pos.SetPos(tailPos.X + 0.5, tailPos.Y, tailPos.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = tailPos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                var wrapId = ItemCoil.RopeOf(who.Slot.Itemstack).Value;
                var wrapRope = atlas.GetRope(wrapId);
                who.Body.Pos.SetPos(postPos.X + 0.5, postPos.Y, postPos.Z + 1.5);
                var postSel = new BlockSelection { Position = postPos, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) };
                bool w1 = rs.WrapPost(who.Player, who.Slot, postSel);
                bool w2 = rs.WrapPost(who.Player, who.Slot, postSel);
                bool w3 = rs.WrapPost(who.Player, who.Slot, postSel);
                bool w4 = rs.WrapPost(who.Player, who.Slot, postSel);
                bool w5 = rs.WrapPost(who.Player, who.Slot, postSel); // must fail at max 4
                int postTurns = wrapRope.Guides.Count == 1 ? wrapRope.Guides[0].Turns : -1;
                who.Slot.Itemstack = null;

                Check("capstan UX: WrapPost (1..4 max), WrapTurn/UnwrapTurn, LetOut blocked at 0 turns / allowed at 3 turns, HaulIn blocked",
                    letOutRefused0 && turnsAfter3 == 3 && letOutAllowed3 && haulBlocked3 && turnsAfterUnwrap == 2 && w1 && w2 && w3 && w4 && !w5 && postTurns == 4,
                    $"letOut0Refused={letOutRefused0}, turns={turnsAfter3}->{turnsAfterUnwrap}, letOut3={letOutAllowed3}, haulBlocked={haulBlocked3}, wrapPostTurns={postTurns}(5th={w5})");

                Clear();
                Wipe(padX - 2, padX + 5, 1, 12, padZ - 2, padZ + 2);
                yield return .05;
            }

            // ------------------------------------------------------------ 4. Knots (0.65) vs Eye-Spliced (0.95) vs Chain (1.0) & Field Cut
            {
                var beam = BasePos(padX, 11, padZ);
                ba.SetBlock(stoneId, beam);

                ISubGridBody MakeHeavyBlocks(int count, int blockId, int startY)
                {
                    var cs = new List<BlockPos>();
                    for (int i = 0; i < count; i++)
                    {
                        var p = BasePos(padX + (i % 2), startY + (i / 2), padZ);
                        ba.SetBlock(blockId, p);
                        cs.Add(p);
                    }
                    return atlas.Assemble("knotload", cs, new Dictionary<string, string> { ["atlasSimple"] = "1" });
                }

                // 4a. Plain knotted flax (4.0 t * 0.65 = 2.60 t) tied via RopeSystem.Tie SNAPS AT THE KNOT when smoothly hoisting 3,000 kg (6 planks * 500 kg) off the ground!
                var kBody = MakeHeavyBlocks(6, plankId, 1); // resting on ground at y=1 (3,000 kg)
                who.Slot.Itemstack = flaxItem.Roll(16, 1, false);
                who.Body.Pos.SetPos(beam.X + 0.5, beam.Y - 1.0, beam.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = beam, Face = BlockFacing.DOWN, HitPosition = new Vec3d(0.5, 0.0, 0.5) });
                var kRope = atlas.GetRope(ItemCoil.RopeOf(who.Slot.Itemstack).Value);
                who.Slot.Itemstack = null;
                var kEndB = RopeEnd.ToBody(kBody.Id, new Vec3d(0.5, 3.0, 0.5), new BlockPos(0, 2, 0, 0));
                kEndB.KnotFactor = RopeSystem.KnottedEfficiency;
                double kExactLen = kRope.A.At.DistanceTo(kBody.LocalToWorld(kEndB.At));
                atlas.TieRope(kRope.Id, true, kEndB);
                atlas.SetRopeLength(kRope.Id, kExactLen, 16.0);
                double kFactor = kRope.A.KnotFactor, kEffTons = kRope.EffectiveBreaks / 9810.0;
                bool knottedSnapped = false;
                double snappedStumpLen = 99;
                void OnKnotSnap(IRope a, IRope b) { if (a.Id == kRope.Id) { knottedSnapped = true; snappedStumpLen = Math.Min(a.Length, b.Length); } }
                atlas.RopeBroke += OnKnotSnap;
                // Smoothly hoist off the ground at 0.25 b/s (no teleport shock drop!)
                for (int i = 0; i < 60 && !knottedSnapped; i++) { atlas.SetRopeLength(kRope.Id, Math.Max(2.0, kRope.Length - 0.025), 16.0); Run(0.1); }
                atlas.RopeBroke -= OnKnotSnap;
                Clear();
                Wipe(padX - 2, padX + 2, 1, 10, padZ - 2, padZ + 2);

                // 4b. Eye-spliced flax (4.0 t * 0.95 = 3.80 t) tied via RopeSystem.Tie smoothly hoists & HOLDS 3,000 kg cleanly!
                var sBody = MakeHeavyBlocks(6, plankId, 1); // resting on ground at y=1 (3,000 kg)
                double sY0 = sBody.Position.Y;
                who.Slot.Itemstack = flaxItem.Roll(16, 1, true);
                who.Body.Pos.SetPos(beam.X + 0.5, beam.Y - 1.0, beam.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = beam, Face = BlockFacing.DOWN, HitPosition = new Vec3d(0.5, 0.0, 0.5) });
                var sRope = atlas.GetRope(ItemCoil.RopeOf(who.Slot.Itemstack).Value);
                who.Slot.Itemstack = null;
                var sEndB = RopeEnd.ToBody(sBody.Id, new Vec3d(0.5, 3.0, 0.5), new BlockPos(0, 2, 0, 0));
                sEndB.KnotFactor = RopeSystem.SplicedEfficiency;
                double sExactLen = sRope.A.At.DistanceTo(sBody.LocalToWorld(sEndB.At));
                atlas.TieRope(sRope.Id, true, sEndB);
                atlas.SetRopeLength(sRope.Id, sExactLen, 16.0);
                double sFactor = sRope.A.KnotFactor, sEffTons = sRope.EffectiveBreaks / 9810.0;
                bool splicedSnapped3t = false;
                void OnSpliceSnap3(IRope a, IRope b) { if (a.Id == sRope.Id) splicedSnapped3t = true; }
                atlas.RopeBroke += OnSpliceSnap3;
                for (int i = 0; i < 60 && !splicedSnapped3t; i++) { atlas.SetRopeLength(sRope.Id, Math.Max(2.0, sRope.Length - 0.025), 16.0); Run(0.1); }
                Run(2.0);
                double sLifted = sBody.Position.Y - sY0;
                atlas.RopeBroke -= OnSpliceSnap3;
                Clear();
                Wipe(padX - 2, padX + 2, 1, 10, padZ - 2, padZ + 2);

                // 4c. Eye-spliced flax (3.80 t) SNAPS when smoothly hoisting 4,530 kg (6 logs).
                var sHeavy = MakeHeavyBlocks(6, logId, 1);
                who.Slot.Itemstack = flaxItem.Roll(16, 1, true);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = beam, Face = BlockFacing.DOWN, HitPosition = new Vec3d(0.5, 0.0, 0.5) });
                var sRope2 = atlas.GetRope(ItemCoil.RopeOf(who.Slot.Itemstack).Value);
                who.Slot.Itemstack = null;
                var sEndB2 = RopeEnd.ToBody(sHeavy.Id, new Vec3d(0.5, 3.0, 0.5), new BlockPos(0, 2, 0, 0));
                sEndB2.KnotFactor = RopeSystem.SplicedEfficiency;
                double s2ExactLen = sRope2.A.At.DistanceTo(sHeavy.LocalToWorld(sEndB2.At));
                atlas.TieRope(sRope2.Id, true, sEndB2);
                atlas.SetRopeLength(sRope2.Id, s2ExactLen, 16.0);
                bool splicedSnapped4t = false;
                void OnSpliceSnap4(IRope a, IRope b) { if (a.Id == sRope2.Id) splicedSnapped4t = true; }
                atlas.RopeBroke += OnSpliceSnap4;
                for (int i = 0; i < 60 && !splicedSnapped4t; i++) { atlas.SetRopeLength(sRope2.Id, Math.Max(2.0, sRope2.Length - 0.025), 16.0); Run(0.1); }
                atlas.RopeBroke -= OnSpliceSnap4;
                Clear();
                Wipe(padX - 2, padX + 2, 1, 10, padZ - 2, padZ + 2);

                // 4d. Field cut of spliced rope drops ONLY the freshly cut end back to 0.65 (and prevents splice duplication on CoilUp); iron chain stays 1.0.
                var postA = BasePos(padX - 3, 2, padZ);
                var postMid = BasePos(padX - 1, 2, padZ);
                var postB = BasePos(padX + 3, 2, padZ);
                ba.SetBlock(stoneId, postA); ba.SetBlock(stoneId, postMid); ba.SetBlock(stoneId, postB);
                who.Slot.Itemstack = flaxItem.Roll(12, 1, true);
                who.Body.Pos.SetPos(postA.X + 0.5, postA.Y, postA.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = postA, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                var cutRope = atlas.GetRope(ItemCoil.RopeOf(who.Slot.Itemstack).Value);
                who.Body.Pos.SetPos(postB.X + 0.5, postB.Y, postB.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = postB, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                // Equip knife and cut in the middle (leaving ~3 blocks on cutRope).
                who.Slot.Itemstack = new ItemStack(sapi.World.GetItem(new AssetLocation("game:knife-generic-iron")));
                var mid = cutRope.PointAt(cutRope.Length * 0.5);
                who.Body.Pos.SetPos(mid.X, mid.Y - 1.0, mid.Z + 1.0);
                SendDeed(who.Player, new RopeDeed { Rope = cutRope.Id.ToString("N"), What = RopeAct.Cut, Along = cutRope.Length * 0.5 });
                // Piece 1 (cutRope, ~3 b): End A still 0.95 (spliceA), End B is loose raw cut (no spliceB). Pick up End B and re-tie to postMid (2 b away) -> End B becomes 0.65!
                who.Slot.Itemstack = null;
                var endBPos = cutRope.PointAt(cutRope.Length);
                who.Body.Pos.SetPos(endBPos.X, endBPos.Y - 1.0, endBPos.Z + 1.0);
                SendDeed(who.Player, new RopeDeed { Rope = cutRope.Id.ToString("N"), What = RopeAct.TakeEnd, EndB = true });
                bool cutCoilUnspliced = !ItemCoil.IsSpliced(who.Slot.Itemstack);
                who.Body.Pos.SetPos(postMid.X + 0.5, postMid.Y, postMid.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = postMid, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                bool splitFactorsOk = Math.Abs(cutRope.A.KnotFactor - 0.95) < 1e-4 && Math.Abs(cutRope.B.KnotFactor - 0.65) < 1e-4;
                // Coil up cut piece -> must NOT be marked spliced (no duplication exploit).
                foreach (var sl in who.Bar) sl.Itemstack = null;
                SendDeed(who.Player, new RopeDeed { Rope = cutRope.Id.ToString("N"), What = RopeAct.CoilUp, EndB = true });
                var coiledCut = who.Bar.FirstOrDefault(sl => sl.Itemstack?.Collectible is ItemCoil)?.Itemstack;
                bool coiledNotSpliced = coiledCut != null && !ItemCoil.IsSpliced(coiledCut);

                // Iron chain ties at full 1.0 efficiency.
                who.Slot.Itemstack = ironItem.Roll(12, 1, false);
                who.Body.Pos.SetPos(postA.X + 0.5, postA.Y, postA.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = postA, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                var chainRope = atlas.GetRope(ItemCoil.RopeOf(who.Slot.Itemstack).Value);
                who.Body.Pos.SetPos(postB.X + 0.5, postB.Y, postB.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = postB, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                bool chainFull = Math.Abs(chainRope.A.KnotFactor - 1.0) < 1e-4 && Math.Abs(chainRope.B.KnotFactor - 1.0) < 1e-4;

                Check("knots (0.65) snap at knot under 3 t while eye-spliced (0.95) hoists & holds 3 t & snaps at 4.5 t; field cut drops only cut end; chain stays 1.0",
                    Math.Abs(kFactor - 0.65) < 1e-4 && knottedSnapped && snappedStumpLen < 0.6
                    && Math.Abs(sFactor - 0.95) < 1e-4 && !splicedSnapped3t && sLifted > 0.6 && splicedSnapped4t
                    && cutCoilUnspliced && splitFactorsOk && coiledNotSpliced && chainFull,
                    $"knot({kEffTons:0.00}t) snap={knottedSnapped}(stump={snappedStumpLen:0.00}), splice({sEffTons:0.00}t) snap3t={splicedSnapped3t}(lift={sLifted:0.00}b) snap4.5t={splicedSnapped4t}, cutSplit={splitFactorsOk}(coilSpliced={!coiledNotSpliced}), chain1.0={chainFull}");

                Clear();
                Wipe(padX - 4, padX + 4, 1, 12, padZ - 2, padZ + 2);
                yield return .05;
            }

            // ------------------------------------------------------------ 5. Pulley placement guard + Land claim protection on ringed load pulley
            {
                var airPos = BasePos(padX, 6, padZ);
                var pulleyBlock = sapi.World.GetBlock(pulleyDownId);
                string fail = "";
                bool airPlaced = pulleyBlock.TryPlaceBlock(sapi.World, who.Player, new ItemStack(pulleyBlock), new BlockSelection { Position = airPos, Face = BlockFacing.DOWN, HitPosition = new Vec3d(0.5, 1.0, 0.5) }, ref fail);

                // Claim protection: stranger cannot reeve through a pulley bolted to owner's claimed ringed load.
                var claimedLoad = BasePos(padX, 1, padZ);
                var claimedRing = BasePos(padX, 2, padZ);
                var claimedPul = BasePos(padX + 1, 1, padZ);
                ba.SetBlock(plankId, claimedLoad);
                ba.SetBlock(ringUpId, claimedRing);
                ba.SetBlock(sapi.World.GetBlock(new AssetLocation("ropewerks:pulley-east")).Id, claimedPul);
                var claim = new LandClaim { Areas = new List<Cuboidi> { new(claimedLoad.X - 2, claimedLoad.Y - 1, claimedLoad.Z - 2, claimedLoad.X + 3, claimedLoad.Y + 4, claimedLoad.Z + 3) }, OwnedByPlayerUid = who.Player.PlayerUID, Description = "btk-claim" };
                sapi.World.Claims.Add(claim);
                var outsidePost = BasePos(padX + 4, 2, padZ);
                ba.SetBlock(stoneId, outsidePost);
                stranger.Slot.Itemstack = flaxItem.Roll(20, 1, false);
                stranger.Body.Pos.SetPos(outsidePost.X + 0.5, outsidePost.Y, outsidePost.Z + 1.5);
                rs.Tie(stranger.Player, stranger.Slot, new BlockSelection { Position = outsidePost, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(0.5, 0.5, 1.0) });
                var sId = ItemCoil.RopeOf(stranger.Slot.Itemstack).Value;
                var sRope = atlas.GetRope(sId);
                stranger.Body.Pos.SetPos(claimedPul.X + 0.5, claimedPul.Y, claimedPul.Z + 1.5);
                rs.Tie(stranger.Player, stranger.Slot, new BlockSelection { Position = claimedPul, Face = BlockFacing.EAST, HitPosition = new Vec3d(0.5, 0.5, 0.5) });
                bool claimBlockedReeve = sRope.Guides.Count == 0;
                sapi.World.Claims.Remove(claim);
                stranger.Slot.Itemstack = null;

                Check("BlockPulley rejects mid-air placement and land claims block strangers from reeving a claimed load's pulley",
                    !airPlaced && fail == "ropewerks-pulley-needs-solid" && claimBlockedReeve,
                    $"airPlaced={airPlaced}({fail}), claimBlockedReeve={claimBlockedReeve}");
                Clear();
                Wipe(padX - 4, padX + 5, 1, 12, padZ - 4, padZ + 4);
                yield return .05;
            }

            // ------------------------------------------------------------ 6. CRITICAL #1 Regression: End-B Load & Two-Body Capstan (zero 63x phantom amplification!)
            {
                var anchorA = BasePos(padX - 3, 9, padZ);
                var postC = BasePos(padX, 9, padZ);
                ba.SetBlock(stoneId, anchorA);
                ba.SetBlock(stoneId, postC);

                // 6a. Fixed End A -> 3 capstan turns around postC -> 500 kg load on End B (NO drum!): steel chain & flax rope must NEVER see 63x phantom tension!
                var loadBPos = BasePos(padX, 5, padZ);
                ba.SetBlock(plankId, loadBPos);
                var loadB = atlas.Assemble("endb500", new[] { loadBPos }, new Dictionary<string, string> { ["atlasSimple"] = "1" });
                var steelItem = sapi.World.GetItem(new AssetLocation("ropewerks:coil-steel")) as ItemCoil;
                var aPt = new Vec3d(anchorA.X + 0.5, anchorA.Y + 0.5, anchorA.Z + 0.5);
                var cPt = new Vec3d(postC.X + 0.5, postC.Y + 0.5, postC.Z + 0.5);
                var bAttach = RopeEnd.ToBody(loadB.Id, new Vec3d(0.5, 1.0, 0.5), new BlockPos(0, 0, 0, 0));
                double exactEndBLen = aPt.DistanceTo(cPt) + cPt.DistanceTo(loadB.LocalToWorld(bAttach.At));
                var rEndB = atlas.AddRope(steelItem.Spec, RopeEnd.ToWorld(aPt, anchorA), bAttach, exactEndBLen, 20.0);
                atlas.AddRopeGuide(rEndB.Id, new RopeGuide { At = RopeEnd.ToWorld(cPt, postC), Friction = 0.22, Turns = 3 });
                bool endBSnapped = false;
                void OnEndBSnap(IRope a, IRope b) { if (a.Id == rEndB.Id) endBSnapped = true; }
                atlas.RopeBroke += OnEndBSnap;
                double peakEndBT = 0;
                for (int i = 0; i < 30; i++) { Run(0.1); peakEndBT = Math.Max(peakEndBT, rEndB.Tension); }
                atlas.RopeBroke -= OnEndBSnap;
                var lineObjB = rEndB.GetType().GetProperty("Line", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(rEndB);
                var loadArrB = lineObjB?.GetType().GetField("Load", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(lineObjB) as double[];
                double spanAKg = loadArrB is { Length: > 0 } ? loadArrB[0] / 9.81 : 9999;
                double spanBKg = loadArrB is { Length: > 0 } ? loadArrB[^1] / 9.81 : 0;

                // 6b. Two moving bodies: 100 kg lightweight crate on End A resting on pad -> 3 capstan turns on postC -> 500 kg hanging load on End B.
                // Capstan must hold 500 kg on B while transmitting only ~8 kg to A (NEVER launching the 100 kg crate!).
                Clear();
                Wipe(padX - 5, padX + 3, 1, 8, padZ - 2, padZ + 2);
                var crateCells = new List<BlockPos>();
                for (int i = 0; i < 4; i++) { var cp = BasePos(padX - 3 + (i % 2), 1 + (i / 2), padZ); ba.SetBlock(ringUpId, cp); crateCells.Add(cp); }
                var bodyA100 = atlas.Assemble("crate100", crateCells, new Dictionary<string, string> { ["atlasSimple"] = "1" });
                double aY0 = bodyA100.Position.Y;
                var loadBPos2 = BasePos(padX, 5, padZ);
                ba.SetBlock(plankId, loadBPos2);
                var bodyB500 = atlas.Assemble("stone500", new[] { loadBPos2 }, new Dictionary<string, string> { ["atlasSimple"] = "1" });
                var endA100 = RopeEnd.ToBody(bodyA100.Id, new Vec3d(0.5, 2.0, 0.5), new BlockPos(0, 1, 0, 0));
                var endB500 = RopeEnd.ToBody(bodyB500.Id, new Vec3d(0.5, 1.0, 0.5), new BlockPos(0, 0, 0, 0));
                double len2B = bodyA100.LocalToWorld(endA100.At).DistanceTo(cPt) + cPt.DistanceTo(bodyB500.LocalToWorld(endB500.At));
                var rTwo = atlas.AddRope(flaxItem.Spec, endA100, endB500, len2B, 24.0);
                atlas.AddRopeGuide(rTwo.Id, new RopeGuide { At = RopeEnd.ToWorld(cPt, postC), Friction = 0.22, Turns = 3 });
                double maxRiseA = 0, maxVelA = 0, peakTwoT = 0;
                for (int i = 0; i < 30; i++)
                {
                    Run(0.1);
                    maxRiseA = Math.Max(maxRiseA, bodyA100.Position.Y - aY0);
                    maxVelA = Math.Max(maxVelA, bodyA100.LinearVelocity.Length());
                    peakTwoT = Math.Max(peakTwoT, rTwo.Tension);
                }

                Check("capstan without drum never amplifies End-B load (steel chain intact, End A attenuated, 100 kg End A body never launched)",
                    !endBSnapped && peakEndBT < 1200.0 * 9.81 && spanAKg < 40.0 && spanBKg > 350.0 && maxRiseA < 0.25 && maxVelA < 2.0 && peakTwoT < 1200.0 * 9.81,
                    $"endBSnap={endBSnapped}, peakEndB={peakEndBT / 9.81:0}kg(A={spanAKg:0.0}kg,B={spanBKg:0}kg), twoBody(riseA={maxRiseA:0.00}b,vA={maxVelA:0.00},peak={peakTwoT / 9.81:0}kg)");

                Clear();
                Wipe(padX - 5, padX + 4, 1, 11, padZ - 4, padZ + 4);
                yield return .05;
            }

            // ------------------------------------------------------------ 7. CRITICAL #2 Regression: Hooked Winch + Overhead Pulley + Sleeping Decoy (zero aliasing)
            {
                // 7a. Sleeping decoy reeved rope (tests zero guideListPool aliasing when hook cluster wakes).
                var decA = BasePos(padX - 6, 6, padZ - 4);
                var decG = BasePos(padX - 5, 7, padZ - 4);
                var decB = BasePos(padX - 4, 6, padZ - 4);
                ba.SetBlock(stoneId, decA); ba.SetBlock(stoneId, decG); ba.SetBlock(stoneId, decB);
                var decoy = atlas.AddRope(flaxItem.Spec,
                    RopeEnd.ToWorld(new Vec3d(decA.X + 0.5, decA.Y + 0.5, decA.Z + 0.5), decA),
                    RopeEnd.ToWorld(new Vec3d(decB.X + 0.5, decB.Y + 0.5, decB.Z + 0.5), decB), 4.0, 8.0);
                atlas.AddRopeGuide(decoy.Id, new RopeGuide { At = RopeEnd.ToWorld(new Vec3d(decG.X + 0.5, decG.Y + 0.5, decG.Z + 0.5), decG), Friction = 0.04, Turns = 0 });
                Run(2.0); // let decoy sleep

                // 7b. Winch on pedestal at (padX+4, 2, padZ) -> overhead pulley at (padX, 9, padZ) -> fitted hookA hanging above crate7 -> 2 sling legs -> 500 kg crate at (padX, 1, padZ).
                var gantryTop = BasePos(padX, 10, padZ);
                var ovPulPos = BasePos(padX, 9, padZ);
                var winchPed7 = BasePos(padX + 4, 1, padZ);
                var winchPos7 = BasePos(padX + 4, 2, padZ);
                ba.SetBlock(stoneId, gantryTop);
                ba.SetBlock(pulleyDownId, ovPulPos);
                ba.SetBlock(stoneId, winchPed7);
                ba.SetBlock(winchId, winchPos7);
                var winch7 = ba.GetBlockEntity(winchPos7) as WinchEntity;

                var crate7Pos = BasePos(padX, 1, padZ);
                ba.SetBlock(plankId, crate7Pos);
                var crate7 = atlas.Assemble("hookpulley500", new[] { crate7Pos }, new Dictionary<string, string> { ["atlasSimple"] = "1" });
                double y07 = crate7.Position.Y;

                // Real survival workflow: put coil on winch, take End A, reeve overhead pulley, walk above crate7, release hook end above crate7, fit hook, clip 2 sling legs.
                who.Slot.Itemstack = flaxItem.Roll(30, 1, true);
                winch7.PutOn(who.Player, who.Slot, flaxItem);
                var hoist7 = winch7.Rope;
                winch7.Brake(false);
                who.Body.Pos.SetPos(winchPos7.X + 0.5, winchPos7.Y, winchPos7.Z + 1.5);
                SendDeed(who.Player, new RopeDeed { Rope = hoist7.Id.ToString("N"), What = RopeAct.TakeEnd, EndB = false });
                who.Body.Pos.SetPos(ovPulPos.X + 0.5, ovPulPos.Y - 1.0, ovPulPos.Z + 1.5);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = ovPulPos, Face = BlockFacing.DOWN, HitPosition = new Vec3d(0.5, 0.5, 0.5) });
                // Hold hook end directly above crate7 at Surface+4.0 so hoist7.Line.P[0] hangs cleanly above crate7 (zero floor trap or sling overstretch!).
                who.Body.Pos.SetPos(crate7Pos.X + 0.5, h.Surface + 3.0, crate7Pos.Z + 0.5);
                double hoistLen7 = new Vec3d(crate7Pos.X + 0.5, h.Surface + 4.1, crate7Pos.Z + 0.5).DistanceTo(hoist7.Guides[0].At.At) + hoist7.Guides[0].At.At.DistanceTo(hoist7.B.At);
                atlas.SetRopeLength(hoist7.Id, hoistLen7 + 0.05, 30.0);
                Run(0.15);
                winch7.Brake(true);
                atlas.TieRope(hoist7.Id, false, RopeEnd.Loose());
                who.Slot.Itemstack = null;
                hoist7.Note = HookOps.AddToken(hoist7.Note, HookOps.HookAToken);

                // Clip 2 sling legs from crate7 corners onto hoist7's loose hookA.
                var leg1 = atlas.AddRope(flaxItem.Spec, RopeEnd.ToBody(crate7.Id, new Vec3d(0.1, 1.0, 0.5), new BlockPos(0, 0, 0, 0)), RopeEnd.ToHook(hoist7.Id, false), 2.3, 4.0);
                var leg2 = atlas.AddRope(flaxItem.Spec, RopeEnd.ToBody(crate7.Id, new Vec3d(0.9, 1.0, 0.5), new BlockPos(0, 0, 0, 0)), RopeEnd.ToHook(hoist7.Id, false), 2.3, 4.0);

                // Crank ground winch sideways; overhead pulley MUST redirect pull vertically to lift crate7 cleanly!
                double maxLift7 = 0;
                for (int i = 0; i < 80; i++)
                {
                    winch7.Hold(who.Player, false);
                    Run(0.25);
                    maxLift7 = Math.Max(maxLift7, crate7.Position.Y - y07);
                    if (maxLift7 > 1.8) break;
                }
                winch7.LetGo();
                var hLine = hoist7.GetType().GetProperty("Line", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hoist7);
                var hGuidesObj = hLine?.GetType().GetField("Guides", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(hLine) as System.Collections.ICollection;
                double lateralDrift7 = Math.Abs(crate7.Position.X - (crate7Pos.X + 0.5));
                bool hoistPulleyOk = hGuidesObj is { Count: 1 } && maxLift7 > 1.5 && lateralDrift7 < 0.7 && double.IsFinite(crate7.Position.Y);

                // Also verify MODERATE #4: winch CoilUp clears guides cleanly!
                atlas.RemoveRope(leg1.Id); atlas.RemoveRope(leg2.Id);
                var postTie7 = BasePos(padX, 2, padZ);
                ba.SetBlock(stoneId, postTie7);
                atlas.TieRope(hoist7.Id, false, RopeEnd.ToWorld(new Vec3d(postTie7.X + 0.5, postTie7.Y + 0.5, postTie7.Z + 0.5), postTie7));
                Run(0.2);
                who.Body.Pos.SetPos(postTie7.X + 0.5, postTie7.Y, postTie7.Z + 1.5);
                SendDeed(who.Player, new RopeDeed { Rope = hoist7.Id.ToString("N"), What = RopeAct.CoilUp, EndB = false });
                bool winchClearedGuides = hoist7.A.Tie == RopeTie.Loose && hoist7.Guides.Count == 0;

                Check("hooked winch hoist + 2-sling basket runs through overhead BlockPulley cleanly (no aliasing) & winch CoilUp clears guides",
                    hoistPulleyOk && winchClearedGuides,
                    $"guidesBound={hGuidesObj?.Count ?? 0}, lift={maxLift7:0.00}b, latDrift={lateralDrift7:0.00}b, winchCoilUpCleared={winchClearedGuides}(g={hoist7.Guides.Count})");

                Clear();
                Wipe(padX - 7, padX + 5, 1, 11, padZ - 5, padZ + 4);
                yield return .05;
            }

            // ------------------------------------------------------------ 8. CRITICAL #3 Regression: Shipboard WrapPost (dimension=1 berth) & Shipboard Pulley Reeve
            {
                var boat = Launch(20, -8, 7, out _);
                Run(0.5);
                var deckCells = boat.Body.GetBlockPositions().OrderByDescending(c => c.Y).ThenBy(c => c.X).ToList();
                var tieCell = deckCells[0];
                var postCell = deckCells.First(c => !c.Equals(tieCell));
                var liveTie = atlas.LivePos(boat.Body.Id, tieCell.X, tieCell.Y, tieCell.Z);
                var livePost = atlas.LivePos(boat.Body.Id, postCell.X, postCell.Y, postCell.Z);
                var liveAbovePost = atlas.LivePos(boat.Body.Id, postCell.X, postCell.Y + 1, postCell.Z);
                ba.SetBlock(pulleyUpId, liveAbovePost);
                var wTie = boat.Body.LocalToWorld(new Vec3d(tieCell.X + 0.5, tieCell.Y + 1.0, tieCell.Z + 0.5));
                who.Body.Pos.SetPos(wTie.X, wTie.Y + 0.5, wTie.Z);
                who.Slot.Itemstack = flaxItem.Roll(20, 1, false);
                rs.Tie(who.Player, who.Slot, new BlockSelection { Position = liveTie, Face = BlockFacing.UP, HitPosition = new Vec3d(0.5, 1.0, 0.5) });
                var shipRopeId = ItemCoil.RopeOf(who.Slot.Itemstack);
                var shipRope = shipRopeId.HasValue ? atlas.GetRope(shipRopeId.Value) : null;
                // Send RopeDeed WrapPost with livePost.dimension (berth dim = 1), just like RopeTouch.Down!
                if (shipRope != null)
                {
                    SendDeed(who.Player, new RopeDeed
                    {
                        Rope = shipRope.Id.ToString("N"),
                        What = RopeAct.WrapPost,
                        BlockX = livePost.X, BlockY = livePost.Y, BlockZ = livePost.Z, BlockDim = livePost.dimension,
                        FaceIndex = BlockFacing.UP.Index, HitX = 0.5f, HitY = 1.0f, HitZ = 0.5f
                    });
                    // Also reeve through the shipboard BlockPulley!
                    rs.Tie(who.Player, who.Slot, new BlockSelection { Position = liveAbovePost, Face = BlockFacing.UP, HitPosition = new Vec3d(0.5, 0.5, 0.5) });
                }
                bool shipWrapOk = shipRope != null && livePost.dimension != 0
                    && shipRope.Guides.Count == 2
                    && shipRope.Guides[0].Turns == 1 && shipRope.Guides[0].At.Tie == RopeTie.Body && shipRope.Guides[0].At.BodyId == boat.Body.Id
                    && shipRope.Guides[1].Turns == 0 && shipRope.Guides[1].At.Tie == RopeTie.Body && shipRope.Guides[1].At.BodyId == boat.Body.Id;
                who.Slot.Itemstack = null;
                Check("shipboard Alt+RMB WrapPost (BlockDim=1 berth) and shipboard BlockPulley reeving succeed cleanly",
                    shipWrapOk,
                    $"dim={livePost.dimension}, guides={shipRope?.Guides.Count ?? -1}, g0=({shipRope?.Guides.FirstOrDefault()?.Turns},{shipRope?.Guides.FirstOrDefault()?.At.Tie}), g1=({(shipRope?.Guides.Count > 1 ? shipRope.Guides[1].Turns : -1)},{(shipRope?.Guides.Count > 1 ? shipRope.Guides[1].At.Tie.ToString() : "none")})");
                Clear();
                yield return .05;
            }

            // ------------------------------------------------------------ 9. MODERATE #6a/6c Regression: BlockPulley.SheaveOffset geometry & 3:1 Hand-Haul 200 kg
            {
                var pUp = sapi.World.GetBlock(pulleyUpId) as BlockPulley;
                var pDown = sapi.World.GetBlock(pulleyDownId) as BlockPulley;
                bool sheaveGeomOk = pUp != null && pDown != null
                    && Math.Abs(pUp.SheaveOffset().Y - 0.43) < 0.015
                    && Math.Abs(pDown.SheaveOffset().Y - 0.57) < 0.015
                    && Math.Abs(pUp.BecketOffset().Y - 0.76) < 0.015;

                // 3:1 hand-haul tackle: 200 kg load (2 winches * 90 kg + 1 pulley * 20 kg = 200 kg; direct 1:1 is > 70 kg hand limit!).
                // Rigging: End A (load becket) -> G0 (fixed overhead pulley) -> G1 (moving pulley on load) -> End B (fixed hand-haul post overhead).
                var ovBeam = BasePos(padX, 9, padZ);
                var ovPul9 = BasePos(padX, 8, padZ);
                var haulPost9 = BasePos(padX + 1, 9, padZ);
                ba.SetBlock(stoneId, ovBeam); ba.SetBlock(pulleyDownId, ovPul9); ba.SetBlock(stoneId, haulPost9);

                var c90 = BasePos(padX, 1, padZ);
                var c91 = BasePos(padX + 1, 1, padZ);
                var c92 = BasePos(padX, 2, padZ);
                ba.SetBlock(winchId, c90); ba.SetBlock(winchId, c91); ba.SetBlock(pulleyUpId, c92);
                var load200 = atlas.Assemble("hand200", new[] { c90, c91, c92 }, new Dictionary<string, string> { ["atlasSimple"] = "1" });
                double y09 = load200.Position.Y, m200 = load200.Mass;

                var a9 = RopeEnd.ToBody(load200.Id, new Vec3d(0.5, 1.76, 0.5), new BlockPos(0, 1, 0, 0));
                var g0Pt9 = new Vec3d(ovPul9.X + 0.5, ovPul9.Y + 0.57, ovPul9.Z + 0.5);
                var g1Local9 = new Vec3d(0.5, 1.43, 0.5);
                var bPt9 = new Vec3d(haulPost9.X + 0.5, haulPost9.Y + 0.5, haulPost9.Z + 0.5);
                double len9 = load200.LocalToWorld(a9.At).DistanceTo(g0Pt9) + g0Pt9.DistanceTo(load200.LocalToWorld(g1Local9)) + load200.LocalToWorld(g1Local9).DistanceTo(bPt9);
                var r3x1 = atlas.AddRope(flaxItem.Spec, a9, RopeEnd.ToWorld(bPt9, haulPost9), len9, 30.0);
                atlas.AddRopeGuide(r3x1.Id, new RopeGuide { At = RopeEnd.ToWorld(g0Pt9, ovPul9), Friction = PulleyOps.SheaveFriction, Turns = 0 });
                atlas.AddRopeGuide(r3x1.Id, new RopeGuide { At = RopeEnd.ToBody(load200.Id, g1Local9, new BlockPos(0, 1, 0, 0)), Friction = PulleyOps.SheaveFriction, Turns = 0 });
                who.Body.Pos.SetPos(haulPost9.X + 0.5, haulPost9.Y, haulPost9.Z + 1.5);
                who.Told.Clear();
                double maxLift9 = 0;
                for (int i = 0; i < 45; i++)
                {
                    SendDeed(who.Player, new RopeDeed { Rope = r3x1.Id.ToString("N"), What = RopeAct.HaulIn, EndB = true });
                    Run(0.15);
                    maxLift9 = Math.Max(maxLift9, load200.Position.Y - y09);
                    if (maxLift9 > 1.0) break;
                    yield return 0.12; // respect 60ms hand-haul cadence safely across tick jitter
                }
                Check("BlockPulley.SheaveOffset aligns with groove and 3:1 tackle lets one player hand-haul a 200 kg load via RopeAct.HaulIn",
                    sheaveGeomOk && m200 >= 195.0 && maxLift9 > 0.8,
                    $"sheaveUp={pUp?.SheaveOffset().Y:0.00}, sheaveDown={pDown?.SheaveOffset().Y:0.00}, mass={m200:0}kg, handLift={maxLift9:0.00}b, told={string.Join(",", who.Told.Distinct())}");

                Clear();
                Wipe(padX - 4, padX + 4, 1, 11, padZ - 4, padZ + 4);
                yield return .05;
            }

            Clear();
            Wipe(padX - 8, padX + 8, 1, 14, padZ - 8, padZ + 8);
            Blow(null);
            yield return .1;
        }

        /// <summary>Save/reload persistence Part 1: saves a reeved rope with pulley guides, capstan guide turns, end turns, and knot factors.</summary>
        IEnumerable<double> BeforeBetterRopesRestart()
        {
            Clear(); Blow(_ => new Vec3d()); yield return .1;
            var ba = sapi.World.BlockAccessor;
            int stoneId = sapi.World.GetBlock(new AssetLocation("game:rock-granite")).Id;
            int pulleyDownId = sapi.World.GetBlock(new AssetLocation("ropewerks:pulley-down")).Id;
            var flaxItem = sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) as ItemCoil;

            var aPos = new BlockPos(h.O.X + 54, h.Surface + 6, h.O.Z + 24, 0);
            var g1Pos = new BlockPos(h.O.X + 56, h.Surface + 4, h.O.Z + 24, 0);
            var g2Pos = new BlockPos(h.O.X + 58, h.Surface + 6, h.O.Z + 24, 0);
            var bPos = new BlockPos(h.O.X + 60, h.Surface + 4, h.O.Z + 24, 0);
            ba.SetBlock(stoneId, aPos);
            ba.SetBlock(stoneId, g1Pos.UpCopy()); ba.SetBlock(pulleyDownId, g1Pos);
            ba.SetBlock(stoneId, g2Pos);
            ba.SetBlock(stoneId, bPos);

            var endA = RopeEnd.ToWorld(new Vec3d(aPos.X + 0.5, aPos.Y + 0.5, aPos.Z + 0.5), aPos);
            endA.KnotFactor = 0.95;
            var endB = RopeEnd.ToWorld(new Vec3d(bPos.X + 0.5, bPos.Y + 0.5, bPos.Z + 0.5), bPos);
            endB.KnotFactor = 0.65;
            endB.Turns = 2;
            var r = atlas.AddRope(flaxItem.Spec, endA, endB, 14.0, 20.0);
            atlas.AddRopeGuide(r.Id, new RopeGuide { At = RopeEnd.ToWorld(new Vec3d(g1Pos.X + 0.5, g1Pos.Y + 0.42, g1Pos.Z + 0.5), g1Pos), Friction = 0.04, Turns = 0 });
            atlas.AddRopeGuide(r.Id, new RopeGuide { At = RopeEnd.ToWorld(new Vec3d(g2Pos.X + 0.5, g2Pos.Y + 0.5, g2Pos.Z + 0.5), g2Pos), Friction = 0.22, Turns = 3 });
            Run(0.4);
            sapi.WorldManager.SaveGame.StoreData("btk.ropeid", r.Id.ToByteArray());
            Log($"BEFORE BTK RESTART id={r.Id:N}, guides={r.Guides.Count}, kA={r.A.KnotFactor:0.00}, kB={r.B.KnotFactor:0.00}, turnsB={r.B.Turns}");
            yield return .1;
        }

        /// <summary>Save/reload persistence Part 2: verifies Guides, Turns, KnotFactor, and EffectiveBreaks survived server restart.</summary>
        IEnumerable<double> AfterBetterRopesRestart()
        {
            yield return 1.5;
            var raw = sapi.WorldManager.SaveGame.GetData("btk.ropeid");
            var id = raw is { Length: 16 } ? new Guid(raw) : Guid.Empty;
            var r = atlas.GetRope(id);
            bool ok = r != null
                && r.Guides.Count == 2
                && r.Guides[0].Turns == 0 && Math.Abs(r.Guides[0].Friction - 0.04) < 1e-4
                && r.Guides[1].Turns == 3 && Math.Abs(r.Guides[1].Friction - 0.22) < 1e-4
                && Math.Abs(r.A.KnotFactor - 0.95) < 1e-4
                && Math.Abs(r.B.KnotFactor - 0.65) < 1e-4
                && r.B.Turns == 2
                && Math.Abs(r.EffectiveBreaks - r.Spec.Breaks * 0.65) < 1.0;
            Check("RopeGuides, capstan Turns, KnotFactor, and EffectiveBreaks survive full server restart",
                ok,
                $"found={r != null}, guides={r?.Guides.Count}, g0=({r?.Guides.FirstOrDefault()?.Turns},{r?.Guides.FirstOrDefault()?.Friction:0.00}), g1=({(r?.Guides.Count > 1 ? r.Guides[1].Turns : -1)},{(r?.Guides.Count > 1 ? r.Guides[1].Friction : -1):0.00}), kA={r?.A.KnotFactor:0.00}, kB={r?.B.KnotFactor:0.00}, tB={r?.B.Turns}");
            Clear();
            yield return .1;
        }
    }
}
