using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AtlasCore.Api;
using HeavyWorld;
using HorizonsHulls;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// End-to-end dedicated-server verification for vs-horizons-hulls#20 ("Harness: animals that pull"):
    /// 1. Data-driven draftanimals.json loading, ItemHarness equip/unequip on tamed elk &amp; gen-2 wolf,
    ///    rejection of wild/gen-0/gen-1/young animals, land claims, Rests(), RopeWerks coil tying &amp; standalone trace.
    /// 2. Real Newtonian pulling through taut RopeTie.Entity traces: 400 kg pulls > 4 b on stonepath-free,
    ///    4,000 kg stands still (< 0.25 b), and stonepath-free road pulls dramatically easier than bare soil.
    /// 3. Multi-animal team sharing, cutting 1 of 2 traces leaves remaining animal pulling measurably slower,
    ///    and burst overload drains stamina &amp; reduces output, recovering at rest.
    /// 4. Driver's seat land launch, reins pace/steer/wide turn, 1-block narrow-gap avoidance,
    ///    brake &amp; downhill pole protection, and 90-deg rotated ParkVehicle persistence.
    /// 5. Performance gate: 10 idle teams < 0.01 ms/tick; active pulling team < 0.20 ms/tick.
    /// 6. Full server restart persistence (dftr / dftrb) verifying harnessed animals, stamina, owner &amp; entity traces survive reload.
    /// </summary>
    public sealed partial class Robot
    {
        EntityAgent SpawnDraftAnimal(string code, double x, double y, double z, int generation = 0)
        {
            var type = sapi.World.EntityTypes.FirstOrDefault(t => t.Code.ToString() == code)
                ?? sapi.World.EntityTypes.FirstOrDefault(t => t.Code.Path == code);
            if (type == null) throw new Exception("EntityType not found: " + code);
            var e = (EntityAgent)sapi.World.ClassRegistry.CreateEntity(type);
            e.ServerPos.SetPos(x, y, z);
            e.Pos.SetPos(x, y, z);
            e.PositionBeforeFalling.Set(x, y, z);
            e.AlwaysActive = true;
            if (generation > 0)
            {
                e.WatchedAttributes.SetInt("generation", generation);
                e.WatchedAttributes.MarkPathDirty("generation");
            }
            sapi.World.SpawnEntity(e);
            e.State = EnumEntityState.Active;
            if (legs == 0) legs = sapi.Event.RegisterGameTickListener(Walk, 20);
            crew.Add(e);
            return e;
        }

        void DespawnEntities(IEnumerable<Entity> list)
        {
            foreach (var e in list)
            {
                if (e is EntityAgent ea) crew.Remove(ea);
                if (e != null && e.Alive) e.Die(EnumDespawnReason.Removed);
            }
        }

        void BuildFlatTrack(int ox, int oy, int oz, int lenX, int halfZ, string surfaceCode)
        {
            var bulk = sapi.World.GetBlockAccessorBulkUpdate(false, false);
            int rock = h.Id("game:rock-granite");
            int surf = h.Id(surfaceCode);
            Lakes.SuppressHooks = true;
            Slides.SuppressHooks = true;
            Buildings.SuppressHooks = true;
            try
            {
                for (int x = ox - 4; x <= ox + lenX; x++)
                    for (int z = oz - halfZ; z <= oz + halfZ; z++)
                    {
                        bulk.SetBlock(rock, new BlockPos(x, oy - 1, z, 0));
                        bulk.SetBlock(surf, new BlockPos(x, oy, z, 0));
                        bulk.SetBlock(0, new BlockPos(x, oy, z, 0), BlockLayersAccess.Fluid);
                        for (int y = oy + 1; y <= oy + 6; y++)
                        {
                            var p = new BlockPos(x, y, z, 0);
                            bulk.SetBlock(0, p);
                            bulk.SetBlock(0, p, BlockLayersAccess.Fluid);
                        }
                    }
                bulk.Commit();
            }
            finally
            {
                Lakes.SuppressHooks = false;
                Slides.SuppressHooks = false;
                Buildings.SuppressHooks = false;
            }
        }

        ISubGridBody MakeBlockLoad(string name, Vec3d pos, params (int X, int Y, int Z, string Code)[] blocks)
        {
            var b = atlas.CreateBody(name, pos);
            foreach (var (x, y, z, code) in blocks) b.SetBlock(x, y, z, code);
            return b;
        }

        /// <summary>Advances real server entity physics AND Atlas Core physics together for <paramref name="sec"/> seconds.</summary>
        IEnumerable<double> StepLiveWorld(double sec)
        {
            double elapsed = 0;
            while (elapsed < sec)
            {
                yield return 0.05;
                elapsed += 0.05;
            }
        }

        IEnumerable<double> DraftHarnessTests()
        {
            Clear();
            Blow(_ => new Vec3d());
            yield return 0.1;

            var draft = sapi.ModLoader.GetModSystem<DraftSystem>();
            var rs = sapi.ModLoader.GetModSystem<RopeSystem>();
            var ba = sapi.World.BlockAccessor;
            // Place all tracks strictly inside Harbour's KeepLoaded region (O.X-40..O.X+150, O.Z+26..O.Z+58) on solid superflat ground h.O.Y.
            int tx = h.O.X + 20, ty = h.O.Y, tz = h.O.Z + 38;
            int cx0 = ((tx - 16) >> 5), cx1 = ((tx + 64) >> 5);
            int cz0 = ((tz - 12) >> 5), cz1 = ((tz + 20) >> 5);
            sapi.WorldManager.LoadChunkColumnPriority(cx0, cz0, cx1, cz1, new ChunkLoadOptions { KeepLoaded = true });
            for (int wait = 0; wait < 80; wait++)
            {
                bool loaded = true;
                for (int cx = cx0; cx <= cx1 && loaded; cx++)
                    for (int cz = cz0; cz <= cz1 && loaded; cz++)
                        if (ba.GetChunk(cx, ty >> 5, cz) == null) loaded = false;
                if (loaded) break;
                yield return 0.1;
            }
            yield return 0.1;

            var spawned = new List<Entity>();
            var owner = Person("draft-owner", 991101);
            var stranger = Person("draft-stranger", 991102);
            var harnessItem = sapi.World.GetItem(new AssetLocation("horizonshulls:harness")) as ItemHarness;
            var flaxCoil = sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) as ItemCoil;

            // ============================================================
            // CHECK 1: Data-driven draftanimals.json, equip/unequip, eligibility, claims, Rests(), RopeWerks & standalone tying
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 24, 6, "game:stonepath-free");
                yield return 0.1;

                var specs = draft.Registry.Specs;
                var elkSpec = draft.Registry.GetById("elk");
                var wolfSpec = draft.Registry.GetById("wolf");
                var horseSpec = draft.Registry.GetById("horse");
                bool regOk = specs.Count >= 4 && elkSpec != null && Math.Abs(elkSpec.MassKg - 450) < 1
                    && Math.Abs(elkSpec.SustainedPullN - 450) < 1 && Math.Abs(elkSpec.BurstPullN - 2250) < 1
                    && wolfSpec != null && wolfSpec.MinGeneration == 2 && horseSpec != null;

                var tamedElk = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 4.5, ty + 1.1, tz + 0.5);
                var wildWolf0 = SpawnDraftAnimal("game:wolf-eurasian-adult-male", tx + 7.5, ty + 1.1, tz + 0.5, generation: 0);
                var wildWolf1 = SpawnDraftAnimal("game:wolf-eurasian-adult-male", tx + 9.5, ty + 1.1, tz + 0.5, generation: 1);
                var bredWolf2 = SpawnDraftAnimal("game:wolf-eurasian-adult-male", tx + 11.5, ty + 1.1, tz + 0.5, generation: 2);
                var babyWolf = SpawnDraftAnimal("game:wolf-eurasian-baby-male", tx + 13.5, ty + 1.1, tz + 0.5, generation: 3);
                spawned.AddRange(new Entity[] { tamedElk, wildWolf0, wildWolf1, bredWolf2, babyWolf });
                yield return 0.1;

                // Negative eligibility checks
                owner.Group = 7; stranger.Group = 9;
                owner.Slot.Itemstack = new ItemStack(harnessItem, 4);
                bool eqWild0 = draft.EquipHarness(owner.Player, owner.Slot, wildWolf0);
                bool eqWild1 = draft.EquipHarness(owner.Player, owner.Slot, wildWolf1);
                bool eqBaby = draft.EquipHarness(owner.Player, owner.Slot, babyWolf);

                // Positive equip checks
                bool eqElk = draft.EquipHarness(owner.Player, owner.Slot, tamedElk);
                bool eqWolf2 = draft.EquipHarness(owner.Player, owner.Slot, bredWolf2);
                bool attrsOk = tamedElk.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed)
                    && Math.Abs(tamedElk.WatchedAttributes.GetDouble(DraftSystem.AttrMassKg) - 450) < 1
                    && bredWolf2.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed)
                    && Math.Abs(bredWolf2.WatchedAttributes.GetDouble(DraftSystem.AttrMassKg) - 76) < 1
                    && owner.Slot.StackSize == 2;

                // On open land, where no claim helps: what somebody has put on an animal, nobody else takes off or clips to a cart
                var openLoad = MakeBlockLoad("dft-notyours", new Vec3d(tx + 6.5, ty + 1.5, tz + 2.5), (0, 0, 0, "game:planks-oak-ud"));
                bool theftTrace = draft.HitchTrace(stranger.Player, tamedElk, openLoad, new Vec3d(0.5, 0.5, 0.5)) != null, theft = draft.Unharness(stranger.Player, tamedElk);
                if (theft) draft.EquipHarness(owner.Player, null, tamedElk);
                stranger.Group = 7; bool friends = draft.Unharness(stranger.Player, tamedElk); stranger.Group = 9;
                if (friends) { draft.EquipHarness(owner.Player, null, tamedElk); foreach (var s in stranger.Bar) s.Itemstack = null; }
                Check("somebody in the owner's group may take a harness off", friends && tamedElk.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed), $"taken off by a friend: {friends}");
                atlas.RemoveBody(openLoad.Id);
                Check("a harness on open land is taken off and hitched only by whoever put it on", !theft && !theftTrace && tamedElk.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed), $"a stranger takes it off: {theft}, hitches it to a cart: {theftTrace}");

                // Whose animal it is counts more than who put the harness on, and a forgotten harness is nobody's.
                void Seen(double daysAgo)
                {
                    var record = (IServerPlayerData)sapi.PlayerData.GetType().GetMethod("GetOrCreateServerPlayerData").Invoke(sapi.PlayerData, new object[] { owner.Player.PlayerUID, "owner" });
                    var at = DateTime.UtcNow.AddDays(-daysAgo); record.LastJoinDate = at.ToShortDateString() + " " + at.ToShortTimeString();          // the way the game writes it
                }
                void Mine(string uid) { if (uid == null) tamedElk.WatchedAttributes.RemoveAttribute("ownedby"); else { var tree = new Vintagestory.API.Datastructures.TreeAttribute(); tree.SetString("uid", uid); tree.SetString("name", "?"); tamedElk.WatchedAttributes["ownedby"] = tree; } }
                draft.Unharness(owner.Player, tamedElk); bool onFree = draft.EquipHarness(stranger.Player, null, tamedElk); bool notYet = draft.Unharness(owner.Player, tamedElk);
                Mine(owner.Player.PlayerUID); bool ownersWord = draft.Unharness(owner.Player, tamedElk), onOwned = draft.EquipHarness(stranger.Player, null, tamedElk);
                Mine(null); draft.EquipHarness(owner.Player, null, tamedElk); bool unknown = draft.Unharness(stranger.Player, tamedElk); Seen(DraftSystem.AwayDays - 1); bool lately = draft.Unharness(stranger.Player, tamedElk);
                Seen(DraftSystem.AwayDays + 1); Mine("somebody-else"); bool owned = draft.Unharness(stranger.Player, tamedElk); Mine(null); bool forgotten = draft.Unharness(stranger.Player, tamedElk);
                tamedElk.WatchedAttributes.SetString(DraftSystem.AttrVillage, "a village"); bool village = draft.EquipHarness(stranger.Player, null, tamedElk); tamedElk.WatchedAttributes.SetString(DraftSystem.AttrVillage, ""); bool freed = draft.EquipHarness(stranger.Player, null, tamedElk); tamedElk.WatchedAttributes.RemoveAttribute(DraftSystem.AttrVillage); draft.Unharness(stranger.Player, tamedElk);
                if (!tamedElk.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed)) draft.EquipHarness(owner.Player, null, tamedElk);
                foreach (var s in stranger.Bar) s.Itemstack = null; foreach (var s in owner.Bar) s.Itemstack = null; owner.Slot.Itemstack = new ItemStack(harnessItem, 2);
                Check("the owner of an animal takes off a stranger's harness, and a stranger puts none on it", onFree && !notYet && ownersWord && !onOwned, $"on an animal of nobody: put on {onFree}, taken off by another {notYet}. On an owned one: owner takes it off {ownersWord}, stranger puts one on {onOwned}");
                Check("a harness is anybody's when its owner has not been here for a month, but never on an animal with an owner", !unknown && !lately && !owned && forgotten, $"owner unknown {unknown}, away 29 days {lately}, 31 days {forgotten}, 31 days on somebody's animal {owned}");
                Check("nobody puts a harness on an animal of a village", !village && freed, $"on one of a village {village}, on one that a village let go {freed}");

                // Land claim guard: stranger cannot unharness or tie inside owner's claim
                var claim = new LandClaim
                {
                    OwnedByPlayerUid = owner.Player.PlayerUID,
                    LastKnownOwnerName = "DraftOwner",
                    ProtectionLevel = 1,
                    Areas = { new Cuboidi(tx, ty - 2, tz - 6, tx + 24, ty + 8, tz + 6) }
                };
                sapi.World.Claims.Add(claim);
                bool strangerUnharness = draft.Unharness(stranger.Player, tamedElk);
                stranger.Slot.Itemstack = flaxCoil.Roll(12);
                bool strangerTie = rs.TieToEntity(stranger.Player, stranger.Slot, tamedElk);

                // RopeWerks coil tying onto harnessed elk & tying other end to a block
                owner.Player.Entity.ServerPos.SetPos(tx + 4.5, ty + 1.1, tz + 2.0);
                owner.Player.Entity.Pos.SetPos(tx + 4.5, ty + 1.1, tz + 2.0);
                owner.Slot.Itemstack = flaxCoil.Roll(12);
                bool rwStart = rs.TieToEntity(owner.Player, owner.Slot, tamedElk);
                Guid? rwId = ItemCoil.RopeOf(owner.Slot.Itemstack);
                var postPos = new BlockPos(tx + 2, ty + 1, tz, 0);
                ba.SetBlock(h.Id("game:planks-oak-ud"), postPos);
                rs.Tie(owner.Player, owner.Slot, new BlockSelection { Position = postPos, Face = BlockFacing.UP, HitPosition = new Vec3d(0.5, 1.0, 0.5) });
                var rwRope = rwId.HasValue ? atlas.GetRope(rwId.Value) : null;
                bool rwTiedOk = rwStart && rwRope != null && rwRope.A.Tie == RopeTie.Entity && rwRope.A.EntityId == tamedElk.EntityId && rwRope.B.Tie == RopeTie.World;

                // Standalone ItemHarness trace tying (works without RopeWerks), duplicate-hitch rejection, and broken standalone trace auto-cleanup
                var testBody = MakeBlockLoad("dft-standalone", new Vec3d(tx + 9.0, ty + 1.5, tz + 0.5), (0, 0, 0, "game:planks-oak-ud"));
                var saRope = draft.HitchTrace(owner.Player, bredWolf2, testBody, new Vec3d(0.5, 0.5, 0.5));
                var dupSaRope = draft.HitchTrace(owner.Player, bredWolf2, testBody, new Vec3d(0.5, 0.5, 0.5));
                bool saTiedOk = saRope != null && dupSaRope == null && saRope.A.Tie == RopeTie.Entity && saRope.B.Tie == RopeTie.Body && saRope.B.BodyId == testBody.Id;

                // Same-animal multi-trace deduplication even if a second RopeWerks rope is manually added from the same entity
                var dupManual = atlas.AddRope(flaxCoil.Spec, RopeEnd.ToEntity(bredWolf2.EntityId, new Vec3d(0, 0.65, 0), 0), RopeEnd.ToBody(testBody.Id, new Vec3d(0.5, 0.5, 0.5), null), 2.5, 3.0);
                yield return 0.35;
                bool dedupOk = draft.GetTeam(testBody.Id)?.Traces.Count == 1;
                if (dupManual != null) atlas.RemoveRope(dupManual.Id);

                // Parting a standalone horizonshulls:trace must auto-remove both loose orphan halves
                atlas.PartRope(saRope.Id, saRope.Length * 0.5);
                yield return 0.3;
                bool orphanCleanOk = !atlas.Ropes.Any(r => r.Spec.Kind == DraftSystem.TraceKind);

                // Mid-air harnessed animal must produce zero hoof traction (no mid-air jetpack)
                var airSled = MakeBlockLoad("dft-aircheck", new Vec3d(tx + 12.0, ty + 1.55, tz + 0.5), (0, 0, 0, "horizonshulls:planking-oak"));
                var airElk = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 15.0, ty + 6.5, tz + 0.5);
                spawned.Add(airElk);
                draft.EquipHarness(null, null, airElk);
                var airTrace = draft.HitchTrace(null, airElk, airSled, new Vec3d(1.0, 0.5, 0.5), length: 6.2, spec: flaxCoil.Spec);
                airElk.OnGround = false;
                draft.CommandTeam(airSled.Id, pace: 2, headingRad: 0.0);
                draft.ApplyForces(airSled, 0.025, sapi);
                bool airZeroPullOk = Math.Abs(airElk.Attributes.GetDouble("atlasPullFx", 0)) < 1e-6 && Math.Abs(airElk.Attributes.GetDouble("atlasPullFz", 0)) < 1e-6;
                if (airTrace != null) atlas.RemoveRope(airTrace.Id);
                atlas.RemoveBody(airSled.Id);

                // Rests() guard
                sapi.ObjectCache["villagers.off"] = new[] { "horizonshulls" };
                var restHandling = EnumHandHandling.NotHandled;
                harnessItem.OnHeldInteractStart(owner.Slot, owner.Player.Entity, null, new EntitySelection { Entity = wildWolf0 }, true, ref restHandling);
                bool restOk = restHandling == EnumHandHandling.NotHandled;
                sapi.ObjectCache.Remove("villagers.off");

                // Unharness cleanly detaches traces and returns item
                owner.Slot.Itemstack = null;
                bool unElk = draft.Unharness(owner.Player, tamedElk);
                bool unWolf = draft.Unharness(owner.Player, bredWolf2);
                bool unOk = unElk && unWolf && !tamedElk.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed)
                    && !bredWolf2.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed)
                    && atlas.GetRope(saRope.Id) == null
                    && rwRope.A.Tie == RopeTie.Loose;

                sapi.World.Claims.Remove(claim);
                atlas.RemoveRope(rwRope?.Id ?? Guid.Empty);
                atlas.RemoveBody(testBody.Id);
                ba.SetBlock(0, postPos);
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;

                Check("registry, harness equip/unequip, wild rejection, claims, Rests(), dedup, orphan cleanup, airborne guard & trace tying",
                    regOk && !eqWild0 && !eqWild1 && !eqBaby && eqElk && eqWolf2 && attrsOk
                    && !strangerUnharness && !strangerTie && rwTiedOk && saTiedOk && dedupOk && orphanCleanOk && airZeroPullOk && restOk && unOk,
                    $"reg={regOk}, wildRej={!eqWild0 && !eqWild1 && !eqBaby}, eq={eqElk && eqWolf2}, claimRej={!strangerUnharness && !strangerTie}, rw={rwTiedOk}, sa={saTiedOk}, dedup={dedupOk}, orphan={orphanCleanOk}, air0={airZeroPullOk}, rest={restOk}, un={unOk}");
            }

            // ============================================================
            // CHECK 2: Real pull force (400 kg pulls > 4 b on stonepath, 4,000 kg stands still, stonepath vs bare soil)
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 34, 8, "game:stonepath-free");
                // Parallel bare soil track at tz + 13 (strictly inside KeepLoaded zone)
                BuildFlatTrack(tx, ty, tz + 13, 34, 4, "game:soil-medium-none");
                yield return 0.1;

                // 2a. 400 kg load on stonepath-free (400 * 9.81 * 0.275 = 1,079 N < 2,250 N elk burst)
                // Build a ~400 kg load: 9 oak planking blocks (9 * 45 = 405 kg) in a 3x1x3 flat sled footprint!
                var lightCells = new List<(int, int, int, string)>();
                for (int lx = 0; lx < 3; lx++) for (int lz = 0; lz < 3; lz++) lightCells.Add((lx, 0, lz, "horizonshulls:planking-oak"));
                var lightBody = MakeBlockLoad("dft-light", new Vec3d(tx + 3.0, ty + 1.55, tz + 0.5), lightCells.ToArray());
                var elkLight = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + 0.5);
                spawned.Add(elkLight);
                draft.EquipHarness(null, null, elkLight);
                var lightTrace = draft.HitchTrace(null, elkLight, lightBody, new Vec3d(3.0, 0.5, 1.5), length: 3.1, spec: flaxCoil.Spec);
                yield return 0.2;
                double lightX0 = lightBody.Position.X;
                draft.CommandTeam(lightBody.Id, pace: 2, headingRad: 0.0); // East (+X)
                double peakLightT = 0;
                for (int step = 0; step < 120; step++)
                {
                    yield return 0.05;
                    if (lightTrace.Tension > peakLightT) peakLightT = lightTrace.Tension;
                }
                double lightDist = lightBody.Position.X - lightX0;
                double lightMass = lightBody.Mass;

                // 2b. 4,000 kg load on stonepath-free (4,000 * 9.81 * 0.275 = 10,791 N >> 2,250 N elk burst) -> MUST NOT MOVE!
                // 2 granite stone blocks (2 * 2,500 = 5,000 kg) OR 1 granite (2,500) + 3 oak planks (1,500) = ~4,000 kg
                var heavyBody = MakeBlockLoad("dft-heavy", new Vec3d(tx + 3.0, ty + 1.55, tz - 4.5),
                    (0, 0, 0, "game:rock-granite"), (1, 0, 0, "game:planks-oak-ud"), (0, 0, 1, "game:planks-oak-ud"), (1, 0, 1, "game:planks-oak-ud"));
                var elkHeavy = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 6.6, ty + 1.05, tz - 4.5);
                spawned.Add(elkHeavy);
                draft.EquipHarness(null, null, elkHeavy);
                var heavyTrace = draft.HitchTrace(null, elkHeavy, heavyBody, new Vec3d(2.0, 0.5, 1.0), length: 2.85, spec: flaxCoil.Spec);
                yield return 0.2;
                double heavyX0 = heavyBody.Position.X;
                draft.CommandTeam(heavyBody.Id, pace: 2, headingRad: 0.0);
                double peakHeavyT = 0;
                for (int step = 0; step < 70; step++)
                {
                    yield return 0.05;
                    if (heavyTrace.Tension > peakHeavyT) peakHeavyT = heavyTrace.Tension;
                }
                double heavyDist = Math.Abs(heavyBody.Position.X - heavyX0);
                double heavyMass = heavyBody.Mass;

                // 2c. Stone path vs bare soil comparison on identical ~540 kg block (road friction ~1,457 N < 2,250 N; soil friction ~2,649 N > 2,250 N!)
                var roadCells = new List<(int, int, int, string)>();
                for (int lx = 0; lx < 3; lx++) for (int lz = 0; lz < 4; lz++) roadCells.Add((lx, 0, lz, "horizonshulls:planking-oak")); // 12 * 45 = 540 kg
                var roadBody = MakeBlockLoad("dft-road", new Vec3d(tx + 3.0, ty + 1.55, tz + 4.5), roadCells.ToArray());
                var soilBody = MakeBlockLoad("dft-soil", new Vec3d(tx + 3.0, ty + 1.55, tz + 13.5), roadCells.ToArray());
                yield return 0.25;
                // Verify pure GroundContacts road vs bare-soil sliding friction first (zero animals: v^2 / (2*mu*g))
                double rSlide0 = roadBody.Position.X, sSlide0 = soilBody.Position.X;
                roadBody.Wake(); soilBody.Wake();
                roadBody.LinearVelocity = new Vec3d(4.0, 0, 0);
                soilBody.LinearVelocity = new Vec3d(4.0, 0, 0);
                for (int step = 0; step < 30; step++) yield return 0.05;
                double roadSlide = roadBody.Position.X - rSlide0;
                double soilSlide = soilBody.Position.X - sSlide0;
                roadBody.SetPose(new Vec3d(tx + 3.0, ty + 1.55, tz + 4.5), new AtlasQuatD(0, 0, 0, 1));
                soilBody.SetPose(new Vec3d(tx + 3.0, ty + 1.55, tz + 13.5), new AtlasQuatD(0, 0, 0, 1));
                var elkRoad = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + 4.5);
                var elkSoil = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + 13.5);
                spawned.AddRange(new Entity[] { elkRoad, elkSoil });
                draft.EquipHarness(null, null, elkRoad);
                draft.EquipHarness(null, null, elkSoil);
                var rTrace = draft.HitchTrace(null, elkRoad, roadBody, new Vec3d(3.0, 0.5, 2.0), length: 3.1, spec: flaxCoil.Spec);
                var sTrace = draft.HitchTrace(null, elkSoil, soilBody, new Vec3d(3.0, 0.5, 2.0), length: 3.1, spec: flaxCoil.Spec);
                yield return 0.2;
                double rx0 = roadBody.Position.X, sx0 = soilBody.Position.X;
                draft.CommandTeam(roadBody.Id, pace: 2, headingRad: 0.0);
                draft.CommandTeam(soilBody.Id, pace: 2, headingRad: 0.0);
                for (int step = 0; step < 95; step++) yield return 0.05;
                double roadDist = roadBody.Position.X - rx0;
                double soilDist = soilBody.Position.X - sx0;

                atlas.RemoveRope(lightTrace.Id); atlas.RemoveRope(heavyTrace.Id); atlas.RemoveRope(rTrace.Id); atlas.RemoveRope(sTrace.Id);
                atlas.RemoveBody(lightBody.Id); atlas.RemoveBody(heavyBody.Id); atlas.RemoveBody(roadBody.Id); atlas.RemoveBody(soilBody.Id);
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;

                Check("one elk pulls 400 kg > 4 b on stone path, stalls on 4,000 kg, and stonepath pulls easier than bare soil",
                    lightDist > 4.0 && peakLightT > 200.0 && heavyDist < 0.25 && peakHeavyT > 800.0
                    && roadSlide > soilSlide * 1.5 && roadDist > soilDist + 1.2 && roadDist > 2.0,
                    $"light({lightMass:0}kg)={lightDist:0.00}b (T={peakLightT:0}N), heavy({heavyMass:0}kg)={heavyDist:0.00}b (T={peakHeavyT:0}N), slide={roadSlide:0.00}b/{soilSlide:0.00}b, pull={roadDist:0.00}b vs soil={soilDist:0.00}b");
            }

            // ============================================================
            // CHECK 3: Multi-animal team sharing, cutting 1 of 2 traces & stamina fatigue/recovery
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 46, 6, "game:stonepath-free");
                yield return 0.1;

                // ~635 kg sled on stonepath-free (635 * 9.81 * 0.275 = 1,713 N -> 2 elk = 4,500 N trot fast; 1 elk = 2,250 N continues slower; tired = 450 N stalls!)
                var teamCells = new List<(int, int, int, string)>();
                for (int lx = 0; lx < 3; lx++) for (int lz = 0; lz < 3; lz++) teamCells.Add((lx, 0, lz, "horizonshulls:planking-oak")); // 9 * 45 = 405 kg
                for (int lx = 0; lx < 5; lx++) teamCells.Add((lx % 3, 1, lx / 3, "horizonshulls:planking-oak")); // +5 * 45 = +225 kg => ~635 kg
                var teamBody = MakeBlockLoad("dft-team", new Vec3d(tx + 3.0, ty + 1.55, tz + 0.5), teamCells.ToArray());
                var elkA = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz - 0.5);
                var elkB = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + 1.5);
                spawned.AddRange(new Entity[] { elkA, elkB });
                draft.EquipHarness(null, null, elkA);
                draft.EquipHarness(null, null, elkB);
                var traceA = draft.HitchTrace(null, elkA, teamBody, new Vec3d(3.0, 0.5, 0.5), length: 3.1, spec: flaxCoil.Spec);
                var traceB = draft.HitchTrace(null, elkB, teamBody, new Vec3d(3.0, 0.5, 2.5), length: 3.1, spec: flaxCoil.Spec);
                yield return 0.2;

                // Phase A: Both elk pulling (accelerate 1.25 s, then measure 2.0 s steady 2-elk window)
                int sent = 0, same = 0; double toldLast = elkA.WatchedAttributes.GetDouble(DraftSystem.AttrStamina, 1.0); string sameBy = ""; var steps = new List<string>();          // the game calls a listener also when it marks everything on an animal: only a new value was written by the harness
                elkA.WatchedAttributes.RegisterModifiedListener(DraftSystem.AttrStamina, () => { double v = elkA.WatchedAttributes.GetDouble(DraftSystem.AttrStamina, 1.0); if (v != toldLast) { sent++; steps.Add($"{v:0.0000}"); toldLast = v; } else if (same++ == 0) sameBy = string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames().Skip(1).Take(4).Select(q => q.GetMethod()?.DeclaringType?.Name + "." + q.GetMethod()?.Name)); });
                draft.CommandTeam(teamBody.Id, pace: 2, headingRad: 0.0);
                for (int step = 0; step < 25; step++) yield return 0.05; // accelerate
                double x2Start = teamBody.Position.X;
                for (int step = 0; step < 40; step++) yield return 0.05; // 2.0 s steady 2-elk window
                double v2 = (teamBody.Position.X - x2Start) / 2.0;
                double stamAfterBurst = elkA.WatchedAttributes.GetDouble(DraftSystem.AttrStamina, 1.0); int sentInBurst = sent, sameInBurst = same;

                // Phase B: Cut 1 of the 2 traces mid-pull -> remaining elk continues pulling measurably slower!
                atlas.PartRope(traceB.Id, traceB.Length * 0.5);
                yield return 0.5; // let speed adjust to 1-elk equilibrium
                double x1Start = teamBody.Position.X;
                for (int step = 0; step < 50; step++) yield return 0.05; // 2.5 s 1-elk window
                double d1 = teamBody.Position.X - x1Start;
                double v1 = d1 / 2.5;

                // Phase C: Exhaust remaining elk -> speed drops further; then rest -> stamina recovers!
                elkA.WatchedAttributes.SetDouble(DraftSystem.AttrStamina, 0.02);
                yield return 0.4;
                double xTired0 = teamBody.Position.X;
                for (int step = 0; step < 30; step++) yield return 0.05; // 1.5 s tired (maxPullN = 450 N << 2,064 N!)
                double vTired = (teamBody.Position.X - xTired0) / 1.5;

                draft.CommandTeam(teamBody.Id, pace: 0);
                double stamBeforeRest = elkA.WatchedAttributes.GetDouble(DraftSystem.AttrStamina, 0.0);
                for (int step = 0; step < 40; step++) yield return 0.05; // 2.0 s rest
                double stamAfterRest = elkA.WatchedAttributes.GetDouble(DraftSystem.AttrStamina, 0.0);

                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id);
                atlas.RemoveBody(teamBody.Id);
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;

                Check("how fresh an animal is goes out to the players only when it changes by a fiftieth", stamAfterBurst < 1 && sentInBurst > 0 && sentInBurst <= (1 - stamAfterBurst) / .02 + 2 && !sameBy.Contains("WriteStamina"), $"sent {sentInBurst} times in 3.3 s, down to {stamAfterBurst:0.000}: {string.Join(" ", steps.Take(sentInBurst))}; {sameInBurst} times the same value again{(sameBy == "" ? "" : " by " + sameBy)}");
                Check("2-elk team shares load, cutting 1 trace continues slower, burst drains stamina & rest recovers",
                    v2 > 0.75 && d1 > 0.40 && v1 < v2 * 0.85 && stamAfterBurst < 0.95 && vTired < v1 * 0.70 && stamAfterRest > stamBeforeRest + 0.05,
                    $"mass={teamBody.Mass:0}kg, v2={v2:0.00}b/s, v1={v1:0.00}b/s (d1={d1:0.00}b), vTired={vTired:0.00}b/s, stamBurst={stamAfterBurst:0.00}, rest={stamBeforeRest:0.00}->{stamAfterRest:0.00}");
            }

            // ============================================================
            // CHECK 3b: Another mod looks after the teams (#76). One question for both, so an animal has one puller, never two and never none.
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 46, 8, "game:stonepath-free");
                yield return 0.1;
                const string Other = "hullsrobot", Gone = "nosuchmod", Us = "horizonshulls";          // the robot stands in for the other mod, because it has to be one that is there
                string Who(long animal, Guid body) => (sapi.ObjectCache.TryGetValue("atlas.whopulls", out var q) ? q as System.Func<long, Guid, string> : null)?.Invoke(animal, body) ?? "no answer";

                var cells = new List<(int, int, int, string)>();
                for (int lx = 0; lx < 3; lx++) for (int lz = 0; lz < 3; lz++) cells.Add((lx, 0, lz, "horizonshulls:planking-oak"));
                cells.Add((2, 1, 1, "horizonshulls:driverseat-east"));
                var cart = MakeBlockLoad("dft-who", new Vec3d(tx + 3.0, ty + 1.55, tz + 0.5), cells.ToArray());
                var load = MakeBlockLoad("dft-load", new Vec3d(tx + 7.0, ty + 1.55, tz + 6.5), (0, 0, 0, "horizonshulls:planking-oak"));
                var elk = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + 0.5);
                spawned.Add(elk);
                draft.EquipHarness(null, null, elk);
                var trace = draft.HitchTrace(null, elk, cart, new Vec3d(3.0, 0.5, 1.5), length: 3.1, spec: flaxCoil.Spec);
                yield return 0.2;
                double x0 = 0; string Brake() => cart.Tags.TryGetValue(DraftSystem.DraftBrakeTag, out var b) ? b : "none";

                // Nobody else is there: it is ours, and it pulls.
                string alone = $"{Who(elk.EntityId, cart.Id)}/{Who(0, cart.Id)}";
                draft.CommandTeam(cart.Id, pace: 1, headingRad: 0.0); x0 = cart.Position.X;
                foreach (var w in StepLiveWorld(2.5)) yield return w;
                double before = cart.Position.X - x0;
                Check("alone, the harness system here looks after a cart and pulls it", alone == Us + "/" + Us && before > .75, $"asked for the elk and for the cart: {alone}, {before:0.00} blocks in 2.5 s");

                // The name without the reins would leave nobody at the seat, so it changes nothing.
                sapi.ObjectCache["atlas.teams"] = Other; string half = Who(elk.EntityId, cart.Id);
                var seat = new List<(string Uid, Guid Body, BlockPos Cell)>();
                sapi.ObjectCache[Other + ".reins"] = (System.Func<IServerPlayer, Guid, BlockPos, bool>)((p, b, c) => { seat.Add((p.PlayerUID, b, c)); return true; });
                string both = $"{Who(elk.EntityId, cart.Id)}/{Who(0, cart.Id)}", brake = Brake();
                // The question is asked again within a second, then she rolls out. Whoever looks after the elk now keeps it from wandering off with the cart, as the harness system here does with its own.
                var tasks = elk.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>()?.TaskManager; if (tasks != null) { tasks.StopTasks(); foreach (var t in tasks.AllTasks.ToArray()) tasks.RemoveTask(t); }
                foreach (var w in StepLiveWorld(2.5)) yield return w;
                double elkX = elk.ServerPos.X;
                x0 = cart.Position.X; foreach (var w in StepLiveWorld(2.0)) yield return w; double asleep = cart.Position.X - x0;
                bool noTeam = draft.GetTeam(cart.Id) == null && draft.CommandTeam(cart.Id, pace: 2, headingRad: 0.0) == null;
                Check("when another mod says that it looks after the teams, nothing pulls from here", half == Us && both == Other + "/" + Other && noTeam && asleep < .3 && Brake() == brake && elk.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed),
                    $"its name alone: {half}, with its reins: {both}, no team here {noTeam}, {asleep:0.00} blocks in 2 s, the elk {elk.ServerPos.X - elkX:0.00}, brake {brake} then {Brake()}");

                var seatCell = new BlockPos(2, 1, 1, 0); owner.Player.Entity.ServerPos.SetPos(cart.Position.X, cart.Position.Y + 1.5, cart.Position.Z); owner.Player.Entity.Pos.SetPos(owner.Player.Entity.ServerPos);
                draft.UseSeatAboard(owner.Player, cart, seatCell, sneak: false);
                Check("the driver's seat hands the reins to that mod", seat.Count == 1 && seat[0].Uid == owner.Player.PlayerUID && seat[0].Body == cart.Id && seat[0].Cell.Equals(seatCell) && draft.GetTeam(cart.Id) == null, $"asked {seat.Count} times{(seat.Count > 0 ? $", for cell {seat[0].Cell}" : "")}");

                // The other mod is taken out: nothing of its word is saved, so the same cart goes on with the same rope and harness.
                sapi.ObjectCache.Remove("atlas.teams"); sapi.ObjectCache.Remove(Other + ".reins"); string again = Who(elk.EntityId, cart.Id);
                var team = draft.CommandTeam(cart.Id, pace: 1, headingRad: 0.0); x0 = cart.Position.X;
                foreach (var w in StepLiveWorld(2.5)) yield return w;
                double woken = cart.Position.X - x0;
                Check("when that mod is gone, the same cart is pulled from here again", again == Us && team?.Traces.Count == 1 && team.Traces[0].RopeId == trace.Id && woken > .75, $"asked: {again}, {team?.Traces.Count} in the team, {woken:0.00} blocks in 2.5 s");

                // An animal on two ropes pulls on one body only, and a mark for a mod that is not there counts for nothing.
                draft.CommandTeam(cart.Id, pace: 0);
                var second = atlas.AddRope(flaxCoil.Spec, RopeEnd.ToEntity(elk.EntityId, new Vec3d(0, 1.15, 0), 0), RopeEnd.ToBody(load.Id, new Vec3d(.5, .5, .5), new BlockPos(0, 0, 0, 0)), 20, 20);
                string two = $"{Who(elk.EntityId, cart.Id)}/{Who(elk.EntityId, load.Id)}";
                load.SetTag(DraftSystem.TeamOwnerTag, Other); string theirs = $"{Who(elk.EntityId, cart.Id)}/{Who(elk.EntityId, load.Id)}"; int left = draft.CommandTeam(cart.Id, pace: 0)?.Traces.Count ?? -1;
                load.SetTag(DraftSystem.TeamOwnerTag, Gone); string nobodys = $"{Who(elk.EntityId, cart.Id)}/{Who(elk.EntityId, load.Id)}"; int back = draft.CommandTeam(cart.Id, pace: 0)?.Traces.Count ?? -1;
                Check("an animal on two ropes has one body and one mod to pull for", second != null && two == Us + "/" && theirs == "/" + Other && left == 0 && nobodys == Us + "/" && back == 1 && Who(0, load.Id) == Us,
                    $"cart/load: {two}, load marked for a mod that is there: {theirs} with {left} left here, for one that is not: {nobodys} with {back} here");

                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id);
                atlas.RemoveBody(cart.Id); atlas.RemoveBody(load.Id);
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;
            }

            // ============================================================
            // CHECK 3c: Whose team it is. Whoever takes the reins, and whoever hitches one more, may handle every harness in it.
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 46, 8, "game:stonepath-free");
                yield return 0.1;
                var record = (IServerPlayerData)sapi.PlayerData.GetType().GetMethod("GetOrCreateServerPlayerData").Invoke(sapi.PlayerData, new object[] { owner.Player.PlayerUID, "owner" });
                var today = DateTime.UtcNow; record.LastJoinDate = today.ToShortDateString() + " " + today.ToShortTimeString();          // else the harness is forgotten and anybody's
                void Joins(int group) { owner.Group = group; record.PlayerGroupMemberships.Clear(); if (group != 0) record.PlayerGroupMemberships[group] = new PlayerGroupMembership { GroupUid = group }; }
                var cells = new List<(int, int, int, string)>();
                for (int lx = 0; lx < 3; lx++) for (int lz = 0; lz < 3; lz++) cells.Add((lx, 0, lz, "horizonshulls:planking-oak"));
                cells.Add((2, 1, 1, "horizonshulls:driverseat-east"));
                var cart = MakeBlockLoad("dft-whose", new Vec3d(tx + 3.0, ty + 1.55, tz + 0.5), cells.ToArray()); var seatCell = new BlockPos(2, 1, 1, 0);
                var mine = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz - 0.5); var theirs = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + 1.5);
                spawned.Add(mine); spawned.Add(theirs); yield return 0.2;
                Joins(7); stranger.Group = 9; draft.EquipHarness(owner.Player, null, mine); draft.EquipHarness(stranger.Player, null, theirs);
                bool Sits(Somebody p) { p.Player.Entity.ServerPos.SetPos(cart.Position.X, cart.Position.Y + 1.5, cart.Position.Z); p.Player.Entity.Pos.SetPos(p.Player.Entity.ServerPos); draft.UseSeatAboard(p.Player, cart, seatCell, sneak: false); return draft.GetTeam(cart.Id)?.DriverUid == p.Player.PlayerUID; }
                bool Hitches(Somebody p, EntityAgent e, double z) => draft.HitchTrace(p.Player, e, cart, new Vec3d(3.0, 0.5, z), length: 3.1, spec: flaxCoil.Spec) != null;

                bool empty = Sits(stranger), up = !Sits(stranger);          // no animals: like a boat, anybody's. The second time lets go.
                bool own = Hitches(owner, mine, .5), joined = Hitches(stranger, theirs, 2.5), stolen = Sits(stranger);
                if (stolen) Sits(stranger);
                bool drives = Sits(owner), lets = !Sits(owner), back = Sits(owner); Sits(owner);
                Check("a cart without animals is anybody's, a team is driven by its own people", empty && up && own && !stolen && drives && lets && back, $"stranger without a team {empty}, with one {stolen}; whoever put the harness on drives {drives}, lets go {lets}, gets back on {back}");
                stranger.Group = 7; bool friend = Sits(stranger); if (friend) Sits(stranger); bool friendHitches = Hitches(stranger, theirs, 2.5); stranger.Group = 9; draft.Unharness(stranger.Player, theirs); draft.EquipHarness(stranger.Player, null, theirs);          // off the ropes again, for what comes
                Check("nobody hitches an animal into a stranger's team, a friend does", !joined && friendHitches, $"stranger {joined}, somebody of the same group {friendHitches}"); 
                Check("somebody of the same group drives", friend, $"{friend}");

                // Groups count as they are now. What was written down with the harness only speaks for somebody the game knows nothing about.
                bool Drives(Somebody p) { bool has = Sits(p); if (has) Sits(p); return has; }
                Joins(0); draft.Unharness(owner.Player, mine); draft.EquipHarness(owner.Player, null, mine); bool alone = Hitches(owner, mine, .5), before = Drives(stranger); Joins(9); bool later = Drives(stranger); Joins(7); bool since = Drives(stranger);
                var known = ((Vintagestory.Server.PlayerDataManager)sapi.PlayerData).PlayerDataByUid; var kept = known[owner.Player.PlayerUID]; known.Remove(owner.Player.PlayerUID); mine.WatchedAttributes.SetString(DraftSystem.AttrGroups, "9"); bool written = Drives(stranger); mine.WatchedAttributes.SetString(DraftSystem.AttrGroups, "7"); bool other = Drives(stranger); known[owner.Player.PlayerUID] = kept;
                Check("a group counts as it is now, also one that the owner of the harness joined later", alone && !before && later && !since && written && !other, $"hitched {alone}, no group {before}, joined later {later}, left since {since}; owner unknown: written group {written}, another {other}");

                // On somebody else's land: their own animal in their own harness, and only to a cart that they drove last.
                var claim = new LandClaim { OwnedByPlayerUid = "somebody-else", LastKnownOwnerName = "somebody-else", ProtectionLevel = 1, Areas = { new Cuboidi(tx - 4, ty - 3, tz - 10, tx + 24, ty + 8, tz + 10) } }; sapi.World.Claims.Add(claim); Joins(7);
                bool wild = draft.Unharness(owner.Player, theirs) , off = draft.Unharness(owner.Player, mine); sapi.World.Claims.Remove(claim); draft.EquipHarness(owner.Player, null, mine); cart.SetTag(DraftSystem.LastDriverTag, owner.Player.PlayerUID); sapi.World.Claims.Add(claim);
                bool ownCart = Hitches(owner, mine, .5); foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id); yield return .2; cart.SetTag(DraftSystem.LastDriverTag, "somebody-else"); bool sits = Drives(owner), townCart = Hitches(owner, mine, .5);
                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id); yield return .2; cart.SetTag(DraftSystem.LastDriverTag, owner.Player.PlayerUID); stranger.Group = 7; bool mate = Hitches(stranger, theirs, 2.5); stranger.Group = 9; sapi.World.Claims.Remove(claim);
                Check("on somebody else's land they unhitch and hitch their own animal, at a cart of their own or of their group alone, and sitting down does not make it theirs", !wild && off && ownCart && sits && !townCart && mate, $"takes a stranger's harness off {wild}, their own {off}; hitches to the cart they drove last {ownCart}, sat on one of the town {sits}, hitches to it {townCart}, to one that somebody of their group drove last {mate}");

                // Whoever has the reins of an empty cart already would drive off with what somebody hitches in front of them, by a harness rope or by a coil.
                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id);
                Joins(7); stranger.Group = 9; yield return .3;
                Guid Coil(EntityAgent e, double z) => atlas.AddRope(flaxCoil.Spec, RopeEnd.ToEntity(e.EntityId, new Vec3d(0, .9, 0), 0), RopeEnd.ToBody(cart.Id, new Vec3d(3.0, .5, z), new BlockPos(2, 0, z < 1 ? 0 : 2, 0)), 4, 5).Id;
                bool Hangs(Guid rope) => atlas.GetRope(rope) is { } r && r.A.Tie == RopeTie.Entity && r.B.Tie == RopeTie.Body;
                int Pulling() => draft.GetTeam(cart.Id)?.Traces.Count ?? 0;
                bool sat = Sits(stranger); owner.Told.Clear(); bool hitchedFor = Hitches(owner, mine, .5), toldDriver = owner.Told.Contains("horizonshulls-harness-driver");
                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id); yield return .3; bool still = draft.GetTeam(cart.Id)?.DriverUid == stranger.Player.PlayerUID;
                var byCoil = Coil(mine, .5); yield return .5; bool coilHangs = Hangs(byCoil); int pulls = Pulling(); if (atlas.GetRope(byCoil) != null) atlas.RemoveRope(byCoil);
                if (still) Sits(stranger); yield return .3; bool takes = Sits(owner); var ownCoil = Coil(mine, .5); yield return .5; bool ownHangs = Hangs(ownCoil); int ownPulls = Pulling(); var strangeCoil = Coil(theirs, 2.5); yield return .5; bool strangeHangs = Hangs(strangeCoil), ownStays = Hangs(ownCoil) && Pulling() == 1; if (takes) Sits(owner);
                Check("whoever has the reins drives off with nobody else's animal, hitched by a harness rope or by a coil, and keeps their own", sat && still && !hitchedFor && toldDriver && !coilHangs && pulls == 0 && takes && ownHangs && ownPulls == 1 && !strangeHangs && ownStays,
                    $"a stranger on the empty cart {sat}, still there {still}; the owner hitches their elk {hitchedFor}, told why {toldDriver}; with a coil it hangs {coilHangs}, pulling {pulls}. The owner takes the reins {takes}: their elk on a coil hangs {ownHangs}, pulling {ownPulls}; a stranger's elk hangs {strangeHangs}, their own still pulls {ownStays}");

                // Whoever sits down on somebody's empty cart for a moment has no say over the team that comes before it later.
                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id); yield return .3;
                string Last() => cart.Tags.GetValueOrDefault(DraftSystem.LastDriverTag); string us = owner.Player.PlayerUID, them = stranger.Player.PlayerUID;
                cart.SetTag(DraftSystem.LastDriverTag, us); bool rests = Drives(stranger); string rested = Last(); cart.SetTag(DraftSystem.LastDriverTag, null); bool first = Drives(stranger); string nobodys = Last();
                bool sits1 = Sits(owner); string empty1 = Last(); var after = Coil(mine, .5); yield return .5; string hitched = Last(); if (sits1) Sits(owner);
                Check("sitting down on an empty cart makes nobody its last driver when it has one, driving a team does", rests && rested == us && first && nobodys == them && sits1 && empty1 == them && hitched == us, $"a stranger rests on it {rests}, last driver is still the owner {rested == us}; nobody's cart: the stranger is {first && nobodys == them}; the owner sits down {sits1}, not yet {empty1 == them}, and is once their elk is hitched {hitched == us}");

                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id);
                atlas.RemoveBody(cart.Id);
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;
            }

            // ============================================================
            // CHECK 4: Driver's seat launch, reins, wide turning, 1-block narrow-gap avoidance, brake & rotated ParkVehicle
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 36, 12, "game:stonepath-free");
                yield return 0.1;

                // Build a wheeled cart ashore at (tx+3..tx+5, ty+1..ty+2, tz-1..tz+1) with driverseat-east + landinggear-east
                int cartX = tx + 4, cartY = ty + 1, cartZ = tz;
                ba.SetBlock(h.Id("horizonshulls:landinggear-east"), new BlockPos(cartX - 1, cartY, cartZ - 1, 0));
                ba.SetBlock(h.Id("horizonshulls:landinggear-east"), new BlockPos(cartX - 1, cartY, cartZ + 1, 0));
                ba.SetBlock(h.Id("horizonshulls:landinggear-east"), new BlockPos(cartX + 1, cartY, cartZ - 1, 0));
                ba.SetBlock(h.Id("horizonshulls:landinggear-east"), new BlockPos(cartX + 1, cartY, cartZ + 1, 0));
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        ba.SetBlock(h.Id("horizonshulls:planking-oak"), new BlockPos(cartX + dx, cartY + 1, cartZ + dz, 0));
                var seatWorld = new BlockPos(cartX + 1, cartY + 2, cartZ, 0);
                ba.SetBlock(h.Id("horizonshulls:driverseat-east"), seatWorld);

                // Launch via driverseat Sneak+RMB (no water required!)
                bool launched = draft.LaunchVehicle(owner.Player, seatWorld, out var cart);
                yield return 0.1;
                var elkCart = SpawnDraftAnimal("game:tameddeer-elk-male-adult", cartX + 4.8, ty + 1.05, cartZ + 0.5);
                spawned.Add(elkCart);
                draft.EquipHarness(null, null, elkCart);
                var seatCell = cart.GetBlockPositions().First(p => cart.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:driverseat-east");
                var frontPos = cart.GetBlockPositions().OrderByDescending(p => p.X).First();
                var cartTrace = draft.HitchTrace(owner.Player, elkCart, cart, new Vec3d(frontPos.X + 1.0, frontPos.Y + 0.5, frontPos.Z + 0.5), frontPos, length: 3.0, spec: flaxCoil.Spec);

                // Take reins & test pace stepping + wide turn via DraftInput
                owner.Player.Entity.ServerPos.SetPos(cart.Position.X, cart.Position.Y + 1.5, cart.Position.Z);
                owner.Player.Entity.Pos.SetPos(cart.Position.X, cart.Position.Y + 1.5, cart.Position.Z);
                draft.UseSeatAboard(owner.Player, cart, seatCell, sneak: false);
                var team = draft.GetTeam(cart.Id);
                draft.HandleInput(owner.Player, new DraftInput { PaceStep = 1 });
                int pace1 = team.Pace;
                draft.HandleInput(owner.Player, new DraftInput { PaceStep = 1 });
                int pace2 = team.Pace;
                double head0 = team.HeadingRad;
                // Steer right (SteerDir = -1) for 1.0 s -> wide turn (not spinning in place!)
                draft.HandleInput(owner.Player, new DraftInput { SteerDir = -1 });
                for (int step = 0; step < 20; step++)
                {
                    owner.Player.Entity.ServerPos.SetPos(cart.Position.X, cart.Position.Y + 1.5, cart.Position.Z);
                    owner.Player.Entity.Pos.SetPos(cart.Position.X, cart.Position.Y + 1.5, cart.Position.Z);
                    yield return 0.05;
                }
                double headTurned = team.HeadingRad;
                double turnDelta = Math.Abs(headTurned - head0);
                bool wideTurnOk = turnDelta > 0.12 && turnDelta < 1.25; // wide turn radius ~3.5 b (not instant spin!)
                draft.HandleInput(owner.Player, new DraftInput { SteerDir = 0, HasSetBrake = true, SetBrake = true });
                yield return 0.4;
                bool brakedOk = team.Braked && cart.GetSignal("brake") > 0.5 && team.Pace == 0;

                // Narrow 1-block gap avoidance: place two stone walls ahead of the elk leaving only a 1-block gap!
                draft.CommandTeam(cart.Id, pace: 0, headingRad: 0.0, braked: false);
                int gateX = (int)Math.Floor(elkCart.ServerPos.X) + 2;
                int gateZ = (int)Math.Floor(elkCart.ServerPos.Z);
                var wallBlocks = new List<BlockPos>();
                for (int wx = gateX; wx <= gateX + 2; wx++)
                    for (int wy = ty + 1; wy <= ty + 3; wy++)
                    {
                        var wL = new BlockPos(wx, wy, gateZ - 1, 0);
                        var wR = new BlockPos(wx, wy, gateZ + 1, 0);
                        ba.SetBlock(h.Id("game:rock-granite"), wL);
                        ba.SetBlock(h.Id("game:rock-granite"), wR);
                        wallBlocks.Add(wL); wallBlocks.Add(wR);
                    }
                double preGapX = elkCart.ServerPos.X;
                draft.CommandTeam(cart.Id, pace: 2, headingRad: 0.0, braked: false);
                bool sawBlockedGap = false;
                for (int step = 0; step < 25; step++)
                {
                    yield return 0.05;
                    if (team.BlockedGap) sawBlockedGap = true;
                }
                bool gapRefusedOk = sawBlockedGap && elkCart.ServerPos.X < gateX + 0.3;
                foreach (var wp in wallBlocks) ba.SetBlock(0, wp);

                // Downhill brake hold: push wheeled cart forward at 2.5 b/s toward elk with brake ON -> brake + pole stops cart quickly!
                draft.CommandTeam(cart.Id, pace: 0, headingRad: 0.0, braked: true);
                cart.Wake();
                cart.LinearVelocity = new Vec3d(2.5, 0, 0);
                for (int step = 0; step < 36; step++) yield return 0.05;
                double postBrakeSpeed = Math.Sqrt(cart.LinearVelocity.X * cart.LinearVelocity.X + cart.LinearVelocity.Z * cart.LinearVelocity.Z);
                bool brakeStoppedOk = postBrakeSpeed < 0.25;

                // Mid-air ParkVehicle must be refused; grounded rotated ParkVehicle (turns = 1: East -> South!) must succeed
                atlas.RemoveRope(cartTrace.Id);
                cart.SetPose(new Vec3d(tx + 12.5, ty + 8.0, tz + 0.5), new AtlasQuatD(0, -Math.Sin(Math.PI / 4), 0, Math.Cos(Math.PI / 4)));
                cart.LinearVelocity = new Vec3d();
                cart.AngularVelocity = new Vec3d();
                yield return 0.1;
                bool midAirParked = draft.ParkVehicle(owner.Player, cart);
                cart.SetPose(new Vec3d(tx + 12.5, ty + 2.5, tz + 0.5), new AtlasQuatD(0, -Math.Sin(Math.PI / 4), 0, Math.Cos(Math.PI / 4)));
                cart.LinearVelocity = new Vec3d();
                cart.AngularVelocity = new Vec3d();
                for (int waitG = 0; waitG < 20 && !cart.OnGround; waitG++) yield return 0.05;
                cart.LinearVelocity = new Vec3d();
                cart.AngularVelocity = new Vec3d();
                bool parked = draft.ParkVehicle(owner.Player, cart);
                bool foundSouthSeat = false; BlockPos south = null;
                for (int px = tx + 6; px <= tx + 18 && !foundSouthSeat; px++)
                    for (int py = ty; py <= ty + 6 && !foundSouthSeat; py++)
                        for (int pz = tz - 6; pz <= tz + 6 && !foundSouthSeat; pz++)
                            if (ba.GetBlock(new BlockPos(px, py, pz, 0)).Code?.ToString() == "horizonshulls:driverseat-south")
                                { foundSouthSeat = true; south = new BlockPos(px, py, pz, 0); }

                // Parked with the team still on it. Whoever readies it counts as its driver, also for RopeWerks, and could untie the animals.
                if (south != null)
                {
                    elkCart.WatchedAttributes.SetString(DraftSystem.AttrOwner, owner.Player.PlayerUID); owner.Group = 7; stranger.Group = 9; stranger.Told.Clear();
                    var lead = atlas.AddRope(flaxCoil.Spec, RopeEnd.ToEntity(elkCart.EntityId, new Vec3d(0, .9, 0), 0), RopeEnd.ToWorld(new Vec3d(south.X + .5, south.Y + .5, south.Z + .5), south), 30, 31);
                    bool strangers = draft.LaunchVehicle(stranger.Player, south, out var stolen), toldTeam = stranger.Told.Contains("horizonshulls-team-not-yours"), stands = ba.GetBlock(south).Code?.ToString() == "horizonshulls:driverseat-south";
                    if (stolen != null) atlas.RemoveBody(stolen.Id);
                    bool owners = draft.LaunchVehicle(owner.Player, south, out var again), hangs = again != null && atlas.GetRope(lead.Id) is { } l && (l.A.BodyId == again.Id || l.B.BodyId == again.Id); string name = again?.Tags.GetValueOrDefault(DraftSystem.LastDriverTag);
                    if (atlas.GetRope(lead.Id) != null) atlas.RemoveRope(lead.Id); if (again != null) atlas.RemoveBody(again.Id);
                    Check("a parked cart with a team before it is readied by its own people only", !strangers && toldTeam && stands && owners && hangs && name == owner.Player.PlayerUID, $"by a stranger {strangers}, told why {toldTeam}, still parked {stands}; by the owner of the team {owners}, the elk still before it {hangs}, last driver is the owner {name == owner.Player.PlayerUID}");
                }

                // Clean parked blocks
                for (int px = tx + 6; px <= tx + 18; px++)
                    for (int py = ty + 1; py <= ty + 6; py++)
                        for (int pz = tz - 6; pz <= tz + 6; pz++)
                            ba.SetBlock(0, new BlockPos(px, py, pz, 0));
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;

                Check("driver's seat launches on land, steps pace, steers wide, refuses 1-block gap, brakes, refuses air park & parks rotated",
                    launched && pace1 == 1 && pace2 == 2 && wideTurnOk && brakedOk && gapRefusedOk && brakeStoppedOk && !midAirParked && parked && foundSouthSeat,
                    $"launch={launched}, pace={pace1}->{pace2}, dHead={turnDelta:0.00}rad, brk={brakedOk}, gapRefused={gapRefusedOk}, vBrake={postBrakeSpeed:0.00}, airPark={midAirParked}, park={parked}, southSeat={foundSouthSeat}");
            }

            // ============================================================
            // CHECK 5: Performance gate (10 idle teams < 0.01 ms/tick; active team < 0.20 ms/tick)
            // ============================================================
            {
                BuildFlatTrack(tx, ty, tz, 46, 12, "game:stonepath-free");
                yield return 0.1;

                var idleBodies = new List<ISubGridBody>();
                for (int i = 0; i < 10; i++)
                {
                    int bx = tx + 2 + (i % 5) * 7;
                    int bz = tz - 5 + (i / 5) * 10;
                    var b = MakeBlockLoad($"dft-idle-{i}", new Vec3d(bx, ty + 1.55, bz), (0, 0, 0, "horizonshulls:planking-oak"), (1, 0, 0, "horizonshulls:planking-oak"));
                    var e = SpawnDraftAnimal("game:tameddeer-elk-male-adult", bx + 3.5, ty + 1.05, bz);
                    spawned.Add(e);
                    draft.EquipHarness(null, null, e);
                    draft.HitchTrace(null, e, b, new Vec3d(2.0, 0.5, 0.5), length: 2.8, spec: flaxCoil.Spec);
                    idleBodies.Add(b);
                }
                // Let all 10 idle bodies settle asleep at Pace = 0
                yield return 2.2;
                // Warm up
                for (int w = 0; w < 10; w++) foreach (var b in idleBodies) draft.ApplyForces(b, 0.025, sapi);
                var idleSamples = new List<double>(80);
                for (int tick = 0; tick < 80; tick++)
                {
                    double t0 = Toil.Now;
                    for (int sub = 0; sub < 2; sub++)
                        for (int i = 0; i < idleBodies.Count; i++)
                            draft.ApplyForces(idleBodies[i], 0.025, sapi);
                    idleSamples.Add(Toil.Now - t0);
                }
                idleSamples.Sort();
                double idleMed = idleSamples[idleSamples.Count / 2];

                // Active team cost (1 team pulling actively)
                draft.CommandTeam(idleBodies[0].Id, pace: 2, headingRad: 0.0);
                idleBodies[0].Wake();
                var activeSamples = new List<double>(80);
                for (int tick = 0; tick < 80; tick++)
                {
                    double t0 = Toil.Now;
                    for (int sub = 0; sub < 2; sub++)
                        draft.ApplyForces(idleBodies[0], 0.025, sapi);
                    activeSamples.Add(Toil.Now - t0);
                }
                activeSamples.Sort();
                double activeMed = activeSamples[activeSamples.Count / 2];

                foreach (var r in atlas.Ropes.ToList()) atlas.RemoveRope(r.Id);
                foreach (var b in idleBodies) atlas.RemoveBody(b.Id);
                DespawnEntities(spawned); spawned.Clear();
                yield return 0.1;

                Check("performance: 10 idle teams < 0.01 ms/tick and active pulling team < 0.20 ms/tick",
                    idleMed < 0.01 && activeMed < 0.20,
                    $"idle10Med={idleMed:0.0000}ms/tick, active1Med={activeMed:0.0000}ms/tick");
            }

            Blow(null);
            Clear();
            yield return 0.1;
        }

        // ============================================================
        // RESTART PERSISTENCE SUITE (dftr / dftrb)
        // ============================================================

        IEnumerable<double> BeforeDraftRestart()
        {
            Clear();
            Blow(_ => new Vec3d());
            yield return 0.2;

            var draft = sapi.ModLoader.GetModSystem<DraftSystem>();
            var ba = sapi.World.BlockAccessor;
            var flaxCoil = sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) as ItemCoil;

            int tx = h.O.X + 24, ty = h.O.Y, tz = h.O.Z + 38;
            for (int cx = ((tx - 16) >> 5) - 1; cx <= ((tx + 32) >> 5) + 1; cx++)
                for (int cz = ((tz - 16) >> 5) - 1; cz <= ((tz + 16) >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            yield return 0.2;
            BuildFlatTrack(tx, ty, tz, 20, 6, "game:stonepath-free");
            yield return 0.1;

            // Build & launch ground cart with driverseat-east
            ba.SetBlock(h.Id("horizonshulls:planking-oak"), new BlockPos(tx + 4, ty + 1, tz, 0));
            ba.SetBlock(h.Id("horizonshulls:planking-oak"), new BlockPos(tx + 5, ty + 1, tz, 0));
            var seatPos = new BlockPos(tx + 5, ty + 2, tz, 0);
            ba.SetBlock(h.Id("horizonshulls:driverseat-east"), seatPos);
            bool launched = draft.LaunchVehicle(null, seatPos, out var cart);
            yield return 0.1;

            var elk = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 9.0, ty + 1.05, tz - 0.5);
            var wolf = SpawnDraftAnimal("game:wolf-eurasian-adult-male", tx + 9.0, ty + 1.05, tz + 1.2, generation: 2);
            var saver = Person("draft-saver", 991155);
            bool eq1 = draft.EquipHarness(saver.Player, null, elk);
            bool eq2 = draft.EquipHarness(saver.Player, null, wolf);
            var r1 = draft.HitchTrace(null, elk, cart, new Vec3d(2.0, 0.5, 0.5), length: 3.4, spec: flaxCoil.Spec);
            var r2 = draft.HitchTrace(null, wolf, cart, new Vec3d(2.0, 0.5, 0.5), length: 3.6);
            yield return 0.6;
            // Pin depleted stamina & record pre-restart vehicle pose right before shutdown so AfterDraftRestart verifies zero jump.
            elk.WatchedAttributes.SetDouble(DraftSystem.AttrStamina, 0.20);
            elk.WatchedAttributes.MarkPathDirty(DraftSystem.AttrStamina);
            cart.SetTag("dft.savepose", FormattableString.Invariant($"{cart.Position.X:R};{cart.Position.Y:R};{cart.Position.Z:R};{cart.Yaw():R}"));

            Check("draft restart setup saved harnessed elk & gen-2 wolf with 2 live entity traces on cart",
                launched && eq1 && eq2 && r1 != null && r2 != null && r1.A.Tie == RopeTie.Entity && r2.A.Tie == RopeTie.Entity,
                $"launch={launched}, eq={eq1 && eq2}, ropes={atlas.Ropes.Count}, stam={elk.WatchedAttributes.GetDouble(DraftSystem.AttrStamina):0.00}");
        }

        IEnumerable<double> AfterDraftRestart()
        {
            yield return 0.5;
            var ba = sapi.World.BlockAccessor;
            int tx = h.O.X + 24, ty = h.O.Y, tz = h.O.Z + 38;
            for (int cx = ((tx - 16) >> 5) - 1; cx <= ((tx + 32) >> 5) + 1; cx++)
                for (int cz = ((tz - 16) >> 5) - 1; cz <= ((tz + 16) >> 5) + 1; cz++)
                    sapi.WorldManager.LoadChunkColumnPriority(cx, cz);
            for (int wait = 0; wait < 50; wait++)
            {
                if (ba.GetChunk(tx >> 5, ty >> 5, tz >> 5) != null && atlas.GetAllBodies().Count > 0) break;
                yield return 0.1;
            }
            // Wait past RopeYard's 0.25 s Check interval to prove ReloadGrace + chunk guard kept traces attached!
            yield return 1.2;

            var cart = atlas.GetAllBodies().FirstOrDefault(b => b.Tags.ContainsKey(DraftSystem.DraftTag));
            var harnessed = sapi.World.LoadedEntities.Values
                .Where(e => e != null && e.Alive && e.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed))
                .ToList();
            var elk = harnessed.FirstOrDefault(e => e.WatchedAttributes.GetString(DraftSystem.AttrDraftId) == "elk");
            var wolf = harnessed.FirstOrDefault(e => e.WatchedAttributes.GetString(DraftSystem.AttrDraftId) == "wolf");

            var entityTraces = atlas.Ropes
                .Where(r => (r.A.Tie == RopeTie.Entity && r.B.Tie == RopeTie.Body && cart != null && r.B.BodyId == cart.Id)
                         || (r.B.Tie == RopeTie.Entity && r.A.Tie == RopeTie.Body && cart != null && r.A.BodyId == cart.Id))
                .ToList();

            double elkStam = elk?.WatchedAttributes.GetDouble(DraftSystem.AttrStamina, 0) ?? 0;
            bool elkOk = elk != null
                && elk.WatchedAttributes.GetString(DraftSystem.AttrOwner) == "draft-saver"
                && elkStam >= 0.15 && elkStam <= 0.85;
            bool wolfOk = wolf != null && wolf.WatchedAttributes.GetInt("generation", 0) >= 2;
            bool cartOk = cart != null && cart.GetBlockPositions().Any(p => cart.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:driverseat-east");
            double posDelta = 999, yawDelta = 999;
            if (cart != null && cart.Tags.TryGetValue("dft.savepose", out var saved) && saved.Split(';') is { Length: 4 } sp
                && double.TryParse(sp[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sx)
                && double.TryParse(sp[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sy)
                && double.TryParse(sp[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sz)
                && double.TryParse(sp[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double syaw))
            {
                posDelta = cart.Position.DistanceTo(sx, sy, sz);
                yawDelta = Math.Abs(GameMath.AngleRadDistance((float)syaw, (float)cart.Yaw()));
            }
            bool poseOk = posDelta < 0.35 && yawDelta < 0.15;
            bool tracesOk = entityTraces.Count == 2;

            Check("draft restart preserves harnessed elk & gen-2 wolf, stamina, owner, cart pose & both entity traces",
                elkOk && wolfOk && cartOk && poseOk && tracesOk,
                $"elk={elkOk} (stam={elk?.WatchedAttributes.GetDouble(DraftSystem.AttrStamina):0.00}), wolf={wolfOk}, cart={cartOk}, poseDelta={posDelta:0.000}b/{yawDelta:0.000}rad, entityTraces={entityTraces.Count}/{atlas.Ropes.Count}");
            Clear();
        }
    }
}
