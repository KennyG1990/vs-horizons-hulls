using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using AtlasCore.Api;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HorizonsHulls
{
    /// <summary>Data-driven capability profile for a draft animal species loaded from <c>config/draftanimals.json</c>.</summary>
    public sealed class DraftAnimalSpec
    {
        public string Id { get; set; } = "";
        public string[] CodePrefixes { get; set; } = Array.Empty<string>();
        public string[] ExcludeSubstrings { get; set; } = Array.Empty<string>();
        public bool RequireTamed { get; set; }
        public int MinGeneration { get; set; }
        public double MassKg { get; set; } = 300;
        public double SustainedPullN { get; set; } = 300;
        public double BurstPullN { get; set; } = 1500;
        public double WalkSpeed { get; set; } = 2.4;
        public double TrotSpeed { get; set; } = 4.6;
        public double CanterSpeed { get; set; } = 7.2;
        public double TurnRadius { get; set; } = 3.2;
        public double MinGapWidth { get; set; } = 1.6;
        public double HitchY { get; set; } = 1.0;
        public double StaminaSec { get; set; } = 28.0;
        public double RecoverySec { get; set; } = 18.0;
    }

    /// <summary>Registry of eligible draft animal species populated from JSON assets so mods can add horses, dogs, or oxen with no code.</summary>
    public sealed class DraftRegistry
    {
        readonly List<DraftAnimalSpec> specs = new();
        readonly Dictionary<string, DraftAnimalSpec> byId = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<DraftAnimalSpec> Specs => specs;

        public void Load(ICoreAPI api)
        {
            specs.Clear();
            byId.Clear();
            try
            {
                var asset = api?.Assets?.TryGet(new AssetLocation("horizonshulls:config/draftanimals.json"));
                if (asset != null)
                {
                    var loaded = JsonSerializer.Deserialize<List<DraftAnimalSpec>>(asset.ToText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (loaded != null)
                    {
                        foreach (var s in loaded)
                        {
                            if (s == null || string.IsNullOrWhiteSpace(s.Id) || s.CodePrefixes == null || s.CodePrefixes.Length == 0) continue;
                            Sanitize(s);
                            specs.Add(s);
                            byId[s.Id] = s;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                api?.Logger?.Warning("[horizonshulls] could not parse config/draftanimals.json: " + ex.Message);
            }
            if (specs.Count == 0)
            {
                AddFallback(new DraftAnimalSpec
                {
                    Id = "elk", CodePrefixes = new[] { "tameddeer-elk", "tameddeer-albinoelk" },
                    ExcludeSubstrings = new[] { "baby", "fawn", "semitamed" }, RequireTamed = true, MinGeneration = 0,
                    MassKg = 450, SustainedPullN = 450, BurstPullN = 2250, WalkSpeed = 2.4, TrotSpeed = 4.8, CanterSpeed = 7.4,
                    TurnRadius = 3.5, MinGapWidth = 1.6, HitchY = 1.15, StaminaSec = 28, RecoverySec = 18
                });
                AddFallback(new DraftAnimalSpec
                {
                    Id = "wolf", CodePrefixes = new[] { "wolf-" },
                    ExcludeSubstrings = new[] { "pup", "baby" }, RequireTamed = false, MinGeneration = 2,
                    MassKg = 76, SustainedPullN = 120, BurstPullN = 450, WalkSpeed = 2.6, TrotSpeed = 5.2, CanterSpeed = 8.2,
                    TurnRadius = 2.4, MinGapWidth = 1.2, HitchY = 0.65, StaminaSec = 36, RecoverySec = 16
                });
            }
        }

        void AddFallback(DraftAnimalSpec s) { Sanitize(s); specs.Add(s); byId[s.Id] = s; }

        static void Sanitize(DraftAnimalSpec s)
        {
            s.MassKg = Math.Clamp(s.MassKg > 0 ? s.MassKg : 300, 10, 5000);
            s.SustainedPullN = Math.Clamp(s.SustainedPullN > 0 ? s.SustainedPullN : s.MassKg, 20, 20000);
            s.BurstPullN = Math.Clamp(s.BurstPullN >= s.SustainedPullN ? s.BurstPullN : s.SustainedPullN * 3, s.SustainedPullN, 50000);
            s.WalkSpeed = Math.Clamp(s.WalkSpeed > 0 ? s.WalkSpeed : 2.4, 0.5, 10);
            s.TrotSpeed = Math.Clamp(s.TrotSpeed >= s.WalkSpeed ? s.TrotSpeed : s.WalkSpeed * 1.8, s.WalkSpeed, 14);
            s.CanterSpeed = Math.Clamp(s.CanterSpeed >= s.TrotSpeed ? s.CanterSpeed : s.TrotSpeed * 1.5, s.TrotSpeed, 18);
            s.TurnRadius = Math.Clamp(s.TurnRadius > 0 ? s.TurnRadius : 3.2, 1.2, 16);
            s.MinGapWidth = Math.Clamp(s.MinGapWidth > 0 ? s.MinGapWidth : 1.5, 0.9, 6);
            s.HitchY = Math.Clamp(s.HitchY > 0 ? s.HitchY : 0.9, 0.25, 3.0);
            s.StaminaSec = Math.Clamp(s.StaminaSec > 0 ? s.StaminaSec : 28, 5, 600);
            s.RecoverySec = Math.Clamp(s.RecoverySec > 0 ? s.RecoverySec : 18, 4, 600);
            s.ExcludeSubstrings ??= Array.Empty<string>();
        }

        public DraftAnimalSpec GetById(string id) => !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var s) ? s : null;

        public bool Match(Entity e, out DraftAnimalSpec spec, out string failKey)
        {
            spec = null;
            failKey = "harness-ineligible";
            if (e == null || !e.Alive || e is EntityPlayer || e is EntityItem || e.Code?.Path == null) return false;
            string path = e.Code.Path.ToLowerInvariant();
            if (path.Contains("baby") || path.Contains("pup") || path.Contains("fawn") || path.Contains("calf") || path.Contains("foal") || path.Contains("chick"))
            {
                failKey = "harness-young";
                return false;
            }
            for (int i = 0; i < specs.Count; i++)
            {
                var cand = specs[i];
                bool prefHit = false;
                for (int j = 0; j < cand.CodePrefixes.Length; j++)
                {
                    if (path.StartsWith(cand.CodePrefixes[j], StringComparison.OrdinalIgnoreCase)) { prefHit = true; break; }
                }
                if (!prefHit) continue;
                bool excluded = false;
                for (int j = 0; j < cand.ExcludeSubstrings.Length; j++)
                {
                    if (path.Contains(cand.ExcludeSubstrings[j], StringComparison.OrdinalIgnoreCase)) { excluded = true; break; }
                }
                if (excluded) { failKey = "harness-wild"; return false; }

                int gen = e.WatchedAttributes?.GetInt("generation", 0) ?? 0;
                if (cand.MinGeneration > 0 && gen < cand.MinGeneration)
                {
                    failKey = "harness-wild";
                    return false;
                }
                if (cand.RequireTamed)
                {
                    bool tamedProp = e.Properties?.Attributes?["tamed"].AsBool(false) == true;
                    bool tamedAttr = e.WatchedAttributes?.GetBool("tamed", false) == true;
                    bool tamedCode = path.StartsWith("tamed", StringComparison.OrdinalIgnoreCase);
                    if (!tamedProp && !tamedAttr && !tamedCode && gen < 2)
                    {
                        failKey = "harness-wild";
                        return false;
                    }
                }
                spec = cand;
                failKey = null;
                return true;
            }
            // Recognise wild elk/deer clearly so the player gets actionable feedback instead of a generic error.
            if (path.StartsWith("deer-elk", StringComparison.OrdinalIgnoreCase) || path.StartsWith("semitameddeer-elk", StringComparison.OrdinalIgnoreCase))
                failKey = "harness-wild";
            return false;
        }
    }

    [ProtoContract]
    public sealed class DraftInput
    {
        [ProtoMember(1)] public int PaceStep;
        [ProtoMember(2)] public int SteerDir;
        [ProtoMember(3)] public bool ToggleBrake;
        [ProtoMember(4)] public bool HasSetBrake;
        [ProtoMember(5)] public bool SetBrake;
        [ProtoMember(6)] public bool LetGo;
        [ProtoMember(7)] public long UnharnessEntityId;
    }

    [ProtoContract]
    public sealed class DraftStatus
    {
        [ProtoMember(1)] public bool Driving;
        [ProtoMember(2)] public string VehicleId;
        [ProtoMember(3)] public int Pace;
        [ProtoMember(4)] public bool Braked;
        [ProtoMember(5)] public int TeamCount;
        [ProtoMember(6)] public float MinStamina;
        [ProtoMember(7)] public float Speed;
        [ProtoMember(8)] public float PullKg;
        [ProtoMember(9)] public bool BlockedGap;
    }

    /// <summary>
    /// Wearable leather draft harness (<c>horizonshulls:harness</c>). Right-click an eligible animal to equip;
    /// Sneak + right-click a harnessed animal to unharness; right-click a harnessed animal then a vehicle or block
    /// to hitch a standalone leather trace (also compatible with RopeWerks coils and chains).
    /// </summary>
    public sealed class ItemHarness : Item
    {
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (ShipYard.Rests(api)) return;
            handling = EnumHandHandling.PreventDefault;
            if (!firstEvent || (byEntity as EntityPlayer)?.Player is not { } player) return;
            if (api is not ICoreServerAPI sapi) return;
            var sp = (IServerPlayer)player;
            var draft = sapi.ModLoader.GetModSystem<DraftSystem>();
            if (draft == null) return;

            if (entitySel?.Entity is { Alive: true } target)
            {
                if (!byEntity.Alive) return;
                var atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
                var eye = (atlas?.PosInWorld(byEntity) ?? byEntity.ServerPos).XYZ.AddCopy(0, byEntity.LocalEyePos?.Y ?? 1.6, 0);
                if (target.ServerPos.XYZ.AddCopy(0, 0.9, 0).DistanceTo(eye) > 6.5) return;
                if (target.WatchedAttributes.GetBool(DraftSystem.AttrHarnessed))
                {
                    if (byEntity.Controls.Sneak) draft.Unharness(sp, target);
                    else draft.BeginStandaloneTrace(sp, target);
                }
                else
                {
                    draft.EquipHarness(sp, slot, target);
                }
                return;
            }
            if (blockSel?.Position != null && draft.HasPendingTrace(sp))
            {
                draft.FinishStandaloneTrace(sp, blockSel);
                return;
            }
            draft.Tell(sp, "harness-aim-animal");
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            if (ShipYard.Rests(api)) return Array.Empty<WorldInteraction>();
            return new[]
            {
                new WorldInteraction { ActionLangCode = "horizonshulls:help-harness-equip", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "horizonshulls:help-harness-remove", MouseButton = EnumMouseButton.Right, HotKeyCode = "sneak" }
            };
        }
    }

    /// <summary>
    /// Wooden driver's bench with a hand brake lever (<c>horizonshulls:driverseat-{north|east|south|west}</c>).
    /// Sneak + right-click ashore to ready connected blocks as a ground vehicle; right-click aboard to take reins
    /// and drive hitched draft animals; Sneak + right-click aboard when still to park back into blocks.
    /// </summary>
    public sealed class BlockDriverSeat : Block
    {
        public BlockFacing Side => BlockFacing.FromCode(Variant["side"]) ?? BlockFacing.NORTH;

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer by, ItemStack stack, BlockSelection sel, ref string failure)
        {
            if (!CanPlaceBlock(world, by, sel, ref failure)) return false;
            var look = by?.Entity?.Pos.GetViewVector() ?? new Vec3f(0, 0, -1);
            BlockFacing best = BlockFacing.NORTH;
            double bestDot = double.NegativeInfinity;
            foreach (var h in BlockFacing.HORIZONTALS)
            {
                double d = h.Normali.X * look.X + h.Normali.Z * look.Z;
                if (d > bestDot) { bestDot = d; best = h; }
            }
            if (world.GetBlock(CodeWithVariant("side", best.Code)) is not { } b) { failure = "__ignore__"; return false; }
            world.BlockAccessor.SetBlock(b.Id, sel.Position, stack);
            return true;
        }

        public override AssetLocation GetRotatedBlockCode(int angle) =>
            CodeWithVariant("side", BlockAlong.Swung(Side, GameMath.Mod(angle / 90, 4)).Code);

        public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer by, float much = 1) =>
            new[] { OnPickBlock(world, pos) };

        public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
            new(world.GetBlock(CodeWithVariant("side", "north")) ?? this);

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (ShipYard.Rests(world.Api) || blockSel?.Position == null) return false;
            var atlas = world.Api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            bool sneak = byPlayer?.Entity?.Controls.Sneak == true;
            if (atlas != null && atlas.TryFindAboard(blockSel.Position, out var body, out var cell))
            {
                if (byPlayer is IServerPlayer sp) world.Api.ModLoader.GetModSystem<DraftSystem>()?.UseSeatAboard(sp, body, cell, sneak);
                return true;
            }
            // Allow building directly onto a ground cart without accidentally launching it while holding blocks.
            if (!sneak && byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block != null) return false;
            if (world.Side != EnumAppSide.Server) return true;
            if (byPlayer is IServerPlayer serverPlayer)
                world.Api.ModLoader.GetModSystem<DraftSystem>()?.UseSeatAshore(serverPlayer, blockSel.Position, sneak);
            return true;
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            if (ShipYard.Rests(world.Api)) return Array.Empty<WorldInteraction>();
            return new[]
            {
                new WorldInteraction { ActionLangCode = "horizonshulls:use-driverseat-reins", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "horizonshulls:use-driverseat-ready", MouseButton = EnumMouseButton.Right, HotKeyCode = "sneak" }
            };
        }
    }

    /// <summary>
    /// Server-side multi-animal draft harness system: manages animal harness state, standalone trace hitching,
    /// driver's seat vehicle launch/park &amp; reins, force-limited hoof propulsion through real Atlas Core
    /// <see cref="RopeTie.Entity"/> traces, stamina fatigue, wide turn radii, narrow-gap avoidance, and downhill braking.
    /// </summary>
    public sealed class DraftSystem : ModSystem, IForceProvider
    {
        public const string AttrHarnessed = "atlasHarnessed";
        public const string AttrDraftId = "atlasDraftId";
        public const string AttrMassKg = "atlasMassKg";
        public const string AttrHitchY = "atlasHitchY";
        public const string AttrStamina = "atlasHarnessStamina";
        public const string AttrOwner = "atlasHarnessOwner", AttrGroups = "atlasHarnessGroups";
        /// <summary>The mark that Kin & Craft puts on the animals of a village. Empty on those that belong to nobody.</summary>
        public const string AttrVillage = "village:belongs";
        /// <summary>When its owner has not been on the server for so many real days, a harness on an animal of nobody is anybody's to take off.</summary>
        public const double AwayDays = 30;
        public const string AttrHarnessItem = "atlasHarnessItem";
        public const string TeamOwnerTag = "atlasTeamOwner";
        const string Us = "horizonshulls";
        /// <summary>What another mod writes into the server's object cache when it looks after all teams: its id here, and under its id with ".reins" a Func that takes and lets go the reins at a driver's seat. One of the two alone counts for nothing.</summary>
        public const string LeadKey = "atlas.teams", ReinsKey = ".reins";
        /// <summary>The one question that every mod with animals in harness asks: Func of animal and body, see <see cref="WhoPulls"/>.</summary>
        public const string WhoKey = "atlas.whopulls";
        public const string DraftTag = "horizonshulls.draft";
        /// <summary>Who readied a cart or drove it last: one player id. Sitting down on an empty cart counts only when it has none yet. RopeWerks reads it to know who may take an animal off, so name and content stay.</summary>
        public const string LastDriverTag = "horizonshulls.lastdriver";
        public const string DraftBrakeTag = "horizonshulls.draftbrake";
        public const string SeatBowTag = "horizonshulls.draftbow";
        public const string TraceKind = "horizonshulls:trace";
        const int MaxVehicleBlocks = 256;
        const int MaxVehicleRadius = 16;

        public sealed class TraceLink
        {
            public Guid RopeId;
            public long EntityId;
            public bool EntityIsA;
            public DraftAnimalSpec Spec;
            /// <summary>How fresh the animal is, exactly, and what was last written on it. Every write goes out to all players near.</summary>
            public double Stamina = 1.0, LastSyncedStamina = 1.0;
        }

        public sealed class DraftTeam
        {
            public Guid BodyId;
            public readonly List<TraceLink> Traces = new();
            public string DriverUid;
            public IServerPlayer Driver;
            public bool DriverWasOnline;
            public BlockPos SeatCell;
            public int Pace;          // 0=Stop, 1=Walk, 2=Trot, 3=Canter
            public int SteerDir;      // +1 left, -1 right, 0 straight
            public bool Braked;
            public bool HeadingSet;
            public double HeadingRad; // 0 = +X East, -pi/2 = -Z North, +pi/2 = +Z South
            public bool BlockedGap;
            public double LastPullN;
            public double MinStamina = 1.0;
            public bool NeedsRecovery;
            public bool SignalDirty = true;
            public bool HasSeat;
        }

        ICoreServerAPI sapi;
        IAtlasPhysicsApi atlas;
        IServerNetworkChannel net;
        public DraftRegistry Registry { get; } = new();
        readonly Dictionary<Guid, DraftTeam> teams = new();
        readonly Dictionary<string, (long EntityId, long AtMs)> pendingTraces = new();
        readonly HashSet<long> hitchedEntities = new();
        readonly Dictionary<Guid, List<TraceLink>> rebuildBuf = new();
        readonly List<Guid> orphanTraceBuf = new();
        bool topologyDirty = true;
        int lastRopeCount = -1, lastBodyCount = -1;
        double refreshCooldown;

        public string ProviderId => "horizonshulls.draft";
        public override double ExecuteOrder() => 0.55;

        public static RopeSpec StandaloneTraceSpec => new()
        {
            Kind = TraceKind,
            Texture = "game:block/cloth/reedrope",
            Thickness = 0.055,
            KgPerBlock = 0.35,
            Breaks = 9810,
            Stretch = 0.06,
            Grip = RopeGrip.None
        };

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            if (ShipYard.Rests(api)) return;
            Registry.Load(api);
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (atlas == null) return;
            atlas.RegisterForceProvider(this);
            api.ObjectCache[WhoKey] = (System.Func<long, Guid, string>)WhoPulls;
            atlas.RopeBroke += OnRopeChanged;
            atlas.RopeCameOff += OnRopeDetached;
            net = api.Network.GetChannel("horizonshulls");
            net.SetMessageHandler<DraftInput>(HandleInput);
            api.Event.RegisterGameTickListener(TickSlow, 200);
            api.Event.PlayerDisconnect += p =>
            {
                pendingTraces.Remove(p.PlayerUID);
                foreach (var t in teams.Values) if (t.DriverUid == p.PlayerUID) ReleaseReins(t, null);
            };
        }

        public override void Dispose()
        {
            if (atlas != null)
            {
                atlas.RopeBroke -= OnRopeChanged;
                atlas.RopeCameOff -= OnRopeDetached;
                atlas.UnregisterForceProvider(ProviderId);
            }
            base.Dispose();
        }

        void OnRopeChanged(IRope a, IRope b) => topologyDirty = true;
        void OnRopeDetached(IRope r, bool endB) => topologyDirty = true;
        internal void MarkTopologyDirty() => topologyDirty = true;

        public void Tell(IServerPlayer p, string key, params object[] args) =>
            p?.SendIngameError("horizonshulls-" + key, Lang.GetL(p.LanguageCode ?? "en", "horizonshulls:" + key, args));

        void Sound(string name, Vec3d at) =>
            sapi?.World?.PlaySoundAt(new AssetLocation("game:sounds/" + name), at.X, at.Y, at.Z, null, true, 24);

        // ------------------------------------------------------------ Harness equip / unequip / standalone trace

        public bool EquipHarness(IServerPlayer by, ItemSlot slot, Entity target)
        {
            if (sapi == null || target == null || !target.Alive) return false;
            if (by != null && !sapi.World.Claims.TryAccess(by, target.ServerPos.AsBlockPos, EnumBlockAccessFlags.Use)) return false;
            if (target.WatchedAttributes.GetBool(AttrHarnessed)) return false;
            if (by != null && by.WorldData.CurrentGameMode != EnumGameMode.Creative && Master(target) is { Length: > 0 } master && master != by.PlayerUID && !Friends(by, master))
            {
                Tell(by, "animal-not-yours", NameOf(master));
                return false;
            }
            if (by != null && by.WorldData.CurrentGameMode != EnumGameMode.Creative && !string.IsNullOrEmpty(target.WatchedAttributes.GetString(AttrVillage)))
            {
                Tell(by, "animal-of-village");
                return false;
            }
            if (!Registry.Match(target, out var spec, out var failKey))
            {
                if (by != null && !string.IsNullOrEmpty(failKey)) Tell(by, failKey);
                return false;
            }
            target.WatchedAttributes.SetBool(AttrHarnessed, true);
            target.WatchedAttributes.SetString(AttrDraftId, spec.Id);
            target.WatchedAttributes.SetDouble(AttrMassKg, spec.MassKg);
            target.WatchedAttributes.SetDouble(AttrHitchY, spec.HitchY);
            target.WatchedAttributes.SetDouble(AttrStamina, 1.0);
            target.WatchedAttributes.SetString(AttrHarnessItem, "horizonshulls:harness");
            if (by != null) { target.WatchedAttributes.SetString(AttrOwner, by.PlayerUID); target.WatchedAttributes.SetString(AttrGroups, string.Join(",", BeaconRegistry.GroupsOf(by))); }
            target.WatchedAttributes.MarkPathDirty(AttrHarnessed);
            target.WatchedAttributes.MarkPathDirty(AttrDraftId);
            target.WatchedAttributes.MarkPathDirty(AttrMassKg);
            target.WatchedAttributes.MarkPathDirty(AttrHitchY);
            target.WatchedAttributes.MarkPathDirty(AttrStamina);
            target.WatchedAttributes.MarkPathDirty(AttrHarnessItem);
            target.WatchedAttributes.MarkPathDirty(AttrOwner);
            if (slot != null && (by == null || by.WorldData.CurrentGameMode != EnumGameMode.Creative))
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }
            Sound("block/leather", target.ServerPos.XYZ);
            Tell(by, "harness-fitted", spec.Id);
            return true;
        }

        /// <summary>Whose animal it is, as the game itself keeps it for elks and other mounts. Nothing for animals that nobody can own.</summary>
        static string Master(Entity animal) => animal.WatchedAttributes.GetTreeAttribute("ownedby")?.GetString("uid");
        string NameOf(string uid) => Players.NameOf(sapi, uid);
        bool Friends(IServerPlayer by, string uid, string written = null) => Players.Friends(sapi, by, uid, written?.Split(',').Select(g => int.TryParse(g, out int id) ? id : 0));

        /// <summary>
        /// Whether the land lets this player see to the animal. Their own animal in their own harness asks nobody: whoever drives through a town where they have no rights would else sit there with a team that they cannot unhitch.
        /// </summary>
        bool LandAllows(IServerPlayer by, Entity animal)
        {
            if (by == null) return true;
            if (animal.WatchedAttributes.GetBool(AttrHarnessed) && animal.WatchedAttributes.GetString(AttrOwner) == by.PlayerUID && (Master(animal) is not { Length: > 0 } master || master == by.PlayerUID)) return true;
            return sapi.World.Claims.TryAccess(by, animal.ServerPos.AsBlockPos, EnumBlockAccessFlags.Use);
        }

        ShipYard Yard => sapi.ModLoader.GetModSystem<ShipYard>();
        /// <summary>Whether this player may hitch an animal to it. A ship has an owner. A cart has none, so on somebody else's land it has to be one that they or their group readied or drove last, or their elk would pull the town's own cart away.</summary>
        bool TakesTrace(IServerPlayer by, ISubGridBody body) => by == null || Yard?.Handles(by, body) != false
            && (Yard?.Theirs(by, body) == true || body.Tags.TryGetValue(LastDriverTag, out var last) && (last == by.PlayerUID || Friends(by, last)) || sapi.World.Claims.TryAccess(by, body.Position.AsBlockPos, EnumBlockAccessFlags.Use));

        /// <summary>
        /// A harness is handled by whoever put it on, by their group, by the owner of the animal, and by anybody in creative mode. By everybody when nobody's name is on it, or when the animal has no owner and whoever put it on has not been here for a month.
        /// </summary>
        bool Handles(IServerPlayer by, Entity animal, string refusal = "harness-not-yours")
        {
            if (MayHandle(by, animal)) return true;
            Tell(by, refusal, NameOf(animal.WatchedAttributes.GetString(AttrOwner)));
            return false;
        }
        bool MayHandle(IServerPlayer by, Entity animal)
        {
            string owner = animal.WatchedAttributes.GetString(AttrOwner);
            if (by == null || string.IsNullOrEmpty(owner) || by.WorldData.CurrentGameMode == EnumGameMode.Creative || Master(animal) == by.PlayerUID) return true;
            if (owner == by.PlayerUID || Friends(by, owner, animal.WatchedAttributes.GetString(AttrGroups))) return true;
            return string.IsNullOrEmpty(Master(animal)) && LongAway(owner);
        }
        /// <summary>Whether whoever has the reins now may handle this animal as well. They would else drive off with what somebody hitches in front of them.</summary>
        bool DriverHandles(Guid bodyId, Entity animal) =>
            !teams.TryGetValue(bodyId, out var team) || team.DriverUid == null || (sapi.World.PlayerByUid(team.DriverUid) as IServerPlayer ?? team.Driver) is not { } driver || MayHandle(driver, animal);

        /// <summary>
        /// Whether this player may handle every harness on the ropes of this body. Where no animal hangs, anybody may.
        /// Asked by whoever takes the reins, and by whoever hitches one more: a stranger's animal in the team would keep its people from the seat.
        /// </summary>
        bool HandlesTeam(IServerPlayer by, Guid bodyId) => HandlesTeam(by, end => end.Tie == RopeTie.Body && end.BodyId == bodyId);
        /// <summary>The same for a cart that is parked. Whoever readies it, or casts it off as a ship, counts as its driver, also for RopeWerks, and could untie the animals.</summary>
        internal bool HandlesTeam(IServerPlayer by, IEnumerable<BlockPos> parked) { var all = parked.ToHashSet(); return HandlesTeam(by, end => end.Tie == RopeTie.World && end.Cell != null && all.Contains(end.Cell)); }
        bool HandlesTeam(IServerPlayer by, System.Func<RopeEnd, bool> there)
        {
            if (by == null) return true;
            foreach (var r in atlas.Ropes)
            {
                var (tied, other) = r.A.Tie == RopeTie.Entity ? (r.A, r.B) : (r.B, r.A);
                if (tied.Tie != RopeTie.Entity || !there(other) || sapi.World.GetEntityById(tied.EntityId) is not { Alive: true } ent || !ent.WatchedAttributes.GetBool(AttrHarnessed)) continue;
                if (!Handles(by, ent, "team-not-yours")) return false;
            }
            return true;
        }

        /// <summary>The end at an animal and the end at a body, or nothing when the rope joins something else.</summary>
        static (RopeEnd Animal, RopeEnd Body) AnimalAndBody(IRope r) =>
            r.A.Tie == RopeTie.Entity && r.B.Tie == RopeTie.Body ? (r.A, r.B) : r.B.Tie == RopeTie.Entity && r.A.Tie == RopeTie.Body ? (r.B, r.A) : (null, null);

        bool LongAway(string uid) => Players.LongAway(sapi, uid);

        public bool Unharness(IServerPlayer by, Entity target)
        {
            if (sapi == null || target == null || !target.Alive) return false;
            if (!target.WatchedAttributes.GetBool(AttrHarnessed) || !Handles(by, target)) return false;
            if (!LandAllows(by, target)) return false;

            // Detach any traces attached to this animal cleanly.
            if (atlas != null)
            {
                foreach (var r in atlas.Ropes.ToList())
                {
                    bool aHere = r.A.Tie == RopeTie.Entity && r.A.EntityId == target.EntityId;
                    bool bHere = r.B.Tie == RopeTie.Entity && r.B.EntityId == target.EntityId;
                    if (!aHere && !bHere) continue;
                    if (r.Spec.Kind == TraceKind) atlas.RemoveRope(r.Id);
                    else
                    {
                        if (aHere) atlas.TieRope(r.Id, false, RopeEnd.Loose());
                        if (bHere) atlas.TieRope(r.Id, true, RopeEnd.Loose());
                    }
                }
            }
            string returnItemCode = target.WatchedAttributes.GetString(AttrHarnessItem, "horizonshulls:harness");
            target.WatchedAttributes.RemoveAttribute(AttrHarnessed);
            target.WatchedAttributes.RemoveAttribute(AttrDraftId);
            target.WatchedAttributes.RemoveAttribute(AttrMassKg);
            target.WatchedAttributes.RemoveAttribute(AttrHitchY);
            target.WatchedAttributes.RemoveAttribute(AttrStamina);
            target.WatchedAttributes.RemoveAttribute(AttrHarnessItem);
            target.WatchedAttributes.RemoveAttribute(AttrOwner); target.WatchedAttributes.RemoveAttribute(AttrGroups);
            target.WatchedAttributes.MarkAllDirty();
            target.Attributes?.SetDouble("atlasPullFx", 0);
            target.Attributes?.SetDouble("atlasPullFz", 0);
            target.Attributes?.SetBool("atlasSimValid", false);
            var item = (!string.IsNullOrEmpty(returnItemCode) ? sapi.World.GetItem(new AssetLocation(returnItemCode)) : null)
                ?? sapi.World.GetItem(new AssetLocation("horizonshulls:harness"));
            if (item != null)
            {
                var stack = new ItemStack(item, 1);
                if (by == null || !by.InventoryManager.TryGiveItemstack(stack, true))
                    sapi.World.SpawnItemEntity(stack, target.ServerPos.XYZ.AddCopy(0, 0.5, 0));
            }
            topologyDirty = true;
            Sound("block/leather", target.ServerPos.XYZ);
            Tell(by, "harness-removed");
            return true;
        }

        public bool HasPendingTrace(IServerPlayer by) =>
            by != null && pendingTraces.TryGetValue(by.PlayerUID, out var p) && sapi.World.ElapsedMilliseconds - p.AtMs < 30000;

        public void BeginStandaloneTrace(IServerPlayer by, Entity target)
        {
            if (by == null || target == null || !target.Alive || !target.WatchedAttributes.GetBool(AttrHarnessed)) return;
            if (!LandAllows(by, target) || !Handles(by, target)) return;
            pendingTraces[by.PlayerUID] = (target.EntityId, sapi.World.ElapsedMilliseconds);
            Tell(by, "harness-trace-start");
        }

        public bool FinishStandaloneTrace(IServerPlayer by, BlockSelection sel)
        {
            if (by?.Entity == null || !by.Entity.Alive || sel?.Position == null || atlas == null) return false;
            if (!pendingTraces.TryGetValue(by.PlayerUID, out var pending) || sapi.World.ElapsedMilliseconds - pending.AtMs > 30000)
            {
                pendingTraces.Remove(by.PlayerUID);
                return false;
            }
            pendingTraces.Remove(by.PlayerUID);
            if (sapi.World.GetEntityById(pending.EntityId) is not { Alive: true } animal || !animal.WatchedAttributes.GetBool(AttrHarnessed))
                return false;
            if (!LandAllows(by, animal) || !Handles(by, animal)) return false;

            var hit = sel.HitPosition ?? new Vec3d(0.5, 0.5, 0.5);
            var eye = atlas.PosInWorld(by.Entity).XYZ.AddCopy(0, by.Entity.LocalEyePos?.Y ?? 1.6, 0);
            double reach = Math.Max(6.5, by.WorldData.PickingRange + 2.5);
            if (atlas.TryFindAboard(sel.Position, out var body, out var cell))
            {
                var localAt = new Vec3d(cell.X + hit.X, cell.Y + hit.Y, cell.Z + hit.Z);
                var worldAt = body.LocalToWorld(localAt);
                if (worldAt.DistanceTo(eye) > reach) return false;
                double dist = worldAt.DistanceTo(animal.ServerPos.XYZ.AddCopy(0, animal.WatchedAttributes.GetDouble(AttrHitchY, 0.9), 0));
                if (dist > 10.5) { Tell(by, "harness-trace-far"); return false; }
                return HitchTrace(by, animal, body, localAt, cell, Math.Max(1.0, dist + 0.15)) != null;
            }
            if (!sapi.World.Claims.TryAccess(by, sel.Position, EnumBlockAccessFlags.Use)) return false;
            var ba = sapi.World.BlockAccessor;
            var blk = ba.GetBlock(sel.Position, BlockLayersAccess.MostSolid);
            if (blk == null || blk.Id == 0 || blk.IsLiquid() || blk.GetCollisionBoxes(ba, sel.Position) is not { Length: > 0 }) return false;
            var wPos = new Vec3d(sel.Position.X + hit.X, sel.Position.InternalY + hit.Y, sel.Position.Z + hit.Z);
            if (wPos.DistanceTo(eye) > reach) return false;
            double wDist = wPos.DistanceTo(animal.ServerPos.XYZ.AddCopy(0, animal.WatchedAttributes.GetDouble(AttrHitchY, 0.9), 0));
            if (wDist > 10.5) { Tell(by, "harness-trace-far"); return false; }
            double hy = animal.WatchedAttributes.GetDouble(AttrHitchY, 0.9);
            var r = atlas.AddRope(StandaloneTraceSpec, RopeEnd.ToEntity(animal.EntityId, new Vec3d(0, hy, 0), 0), RopeEnd.ToWorld(wPos, sel.Position), Math.Max(1.0, wDist + 0.15), Math.Max(1.5, wDist + 0.5));
            if (r == null) return false;
            topologyDirty = true;
            Sound("effect/ropestretch", wPos);
            Tell(by, "harness-hitched");
            return true;
        }

        /// <summary>
        /// The mod that looks after this animal on this body, by its id. Empty when nobody does. With animal 0 it answers for the body alone.
        /// Both systems ask here and take an animal only when their own name comes back, so it is never pulled along by both and never left standing:
        /// nothing of the other mod's word is saved, and a body marked for a mod that is not there counts as unmarked.
        /// </summary>
        public string WhoPulls(long animal, Guid bodyId)
        {
            if (atlas?.GetBody(bodyId) is not { } body) return "";
            string marked = Marked(body);
            if (animal != 0)
            {
                // It pulls on one body only, also when ropes lead to two: on the one that another mod has marked as its own, else on the first.
                Guid home = Guid.Empty; bool fixedHome = false;
                foreach (var r in atlas.Ropes)
                {
                    var (tied, other) = AnimalAndBody(r);
                    if (tied == null || tied.EntityId != animal || atlas.GetBody(other.BodyId) is not { } b) continue;
                    bool theirs = Marked(b) is { } m && m != Us;
                    if (home == Guid.Empty || theirs && !fixedHome) (home, fixedHome) = (other.BodyId, theirs);
                }
                if (home != bodyId) return "";
            }
            return marked ?? Lead() ?? Us;
        }

        /// <summary>The mod a body is marked for, or null. A mod that is not there does not count.</summary>
        string Marked(ISubGridBody body) =>
            body.Tags.TryGetValue(TeamOwnerTag, out var owner) && !string.IsNullOrEmpty(owner) && (owner = owner.ToLowerInvariant()) is { } o && (o == Us || sapi.ModLoader.IsModEnabled(o)) ? o : null;

        /// <summary>The mod that looks after all teams, or null.</summary>
        string Lead() => sapi.ObjectCache.TryGetValue(LeadKey, out var raw) && raw is string { Length: > 0 } who && who != Us && Reins(who) != null ? who : null;
        System.Func<IServerPlayer, Guid, BlockPos, bool> Reins(string who) => sapi.ObjectCache.TryGetValue(who + ReinsKey, out var raw) ? raw as System.Func<IServerPlayer, Guid, BlockPos, bool> : null;

        bool IsHitchedToAnyBody(long entityId)
        {
            if (atlas == null) return false;
            foreach (var r in atlas.Ropes)
            {
                if ((r.A.Tie == RopeTie.Entity && r.A.EntityId == entityId && r.B.Tie == RopeTie.Body)
                    || (r.B.Tie == RopeTie.Entity && r.B.EntityId == entityId && r.A.Tie == RopeTie.Body))
                    return true;
            }
            return false;
        }

        /// <summary>Creates a real <see cref="RopeTie.Entity"/> trace from a harnessed animal to a physics body (vehicle or loose load).</summary>
        public IRope HitchTrace(IServerPlayer by, Entity animal, ISubGridBody body, Vec3d localAt, BlockPos cell = null, double length = 0, RopeSpec spec = null)
        {
            if (atlas == null || animal == null || !animal.Alive || body == null) return null;
            if (!animal.WatchedAttributes.GetBool(AttrHarnessed)) return null;
            if (!LandAllows(by, animal) || !Handles(by, animal) || !TakesTrace(by, body)) return null;
            if (IsHitchedToAnyBody(animal.EntityId))
            {
                if (by != null) Tell(by, "harness-already-hitched");
                return null;
            }
            if (!HandlesTeam(by, body.Id)) return null;
            if (by != null && !DriverHandles(body.Id, animal)) { Tell(by, "harness-driver"); return null; }
            double hy = GameMath.Clamp(animal.WatchedAttributes.GetDouble(AttrHitchY, 0.9), 0.25, 3.0);
            var endA = RopeEnd.ToEntity(animal.EntityId, new Vec3d(0, hy, 0), 0);
            var endB = RopeEnd.ToBody(body.Id, localAt, cell);
            var pA = animal.ServerPos.XYZ.AddCopy(0, hy, 0);
            var pB = body.LocalToWorld(localAt);
            double dist = pA.DistanceTo(pB);
            double useLen = length > 0.5 ? length : Math.Max(1.0, dist + 0.15);
            var r = atlas.AddRope(spec ?? StandaloneTraceSpec, endA, endB, useLen, Math.Max(useLen, useLen + 0.5));
            if (r == null) return null;
            topologyDirty = true;
            RefreshTopology();
            Sound("effect/ropestretch", pB);
            if (by != null) Tell(by, "harness-hitched");
            return r;
        }

        // ------------------------------------------------------------ Driver's seat: launch, reins, park

        public void UseSeatAshore(IServerPlayer by, BlockPos pos, bool sneak)
        {
            if (sapi == null || atlas == null || by?.Entity is { Alive: false } || pos == null) return;
            if (by != null && !sapi.World.Claims.TryAccess(by, pos, EnumBlockAccessFlags.Use)) return;
            if (!sneak)
            {
                Tell(by, "driverseat-ashore");
                return;
            }
            LaunchVehicle(by, pos, out _);
        }

        public bool LaunchVehicle(IServerPlayer by, BlockPos seatPos, out ISubGridBody body)
        {
            body = null;
            if (sapi == null || atlas == null || seatPos == null) return false;
            var ba = sapi.World.BlockAccessor;
            if (ba.GetBlock(seatPos) is not BlockDriverSeat seat) return false;
            if (!atlas.TryScanBuild(seatPos, MaxVehicleRadius, out var blocks, out var why))
            {
                by?.SendIngameError("horizonshulls-scan", why);
                return false;
            }
            if (blocks.Count == 0 || blocks.Count > MaxVehicleBlocks)
            {
                Tell(by, "driverseat-toobig", blocks.Count, MaxVehicleBlocks);
                return false;
            }
            if (by != null && blocks.Any(p => !sapi.World.Claims.TryAccess(by, p, EnumBlockAccessFlags.BuildOrBreak))) return false;
            if (Yard?.MayTake(by, blocks) == false || !HandlesTeam(by, blocks)) return false;          // a ship that lies laid up is not to be had with a seat, nor a cart with somebody's team before it
            var assembled = atlas.Assemble("vehicle", blocks);
            if (assembled == null) return false;
            assembled.SetTag(DraftTag, "1"); if (by != null) assembled.SetTag(LastDriverTag, by.PlayerUID);
            assembled.SetTag(SeatBowTag, seat.Side.Code);
            body = assembled;
            topologyDirty = true;
            RefreshTopology();
            Sound("effect/latch", body.Position);
            Tell(by, "driverseat-launched");
            return true;
        }

        public void UseSeatAboard(IServerPlayer by, ISubGridBody body, BlockPos cell, bool sneak)
        {
            if (sapi == null || atlas == null || by?.Entity == null || !by.Entity.Alive || body == null || cell == null) return;
            var at = body.LocalToWorld(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5));
            var where = atlas.WhereAboard(by.Entity.EntityId, body.Id) ?? body.WorldToLocal(atlas.PosInWorld(by.Entity).XYZ);
            if (where.DistanceTo(new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5)) > by.WorldData.PickingRange + 3.0) return;

            // Whoever has the reins can always let go. Taking them, or parking, asks whose ship and whose team it is.
            bool drives = teams.TryGetValue(body.Id, out var known) && known.DriverUid == by.PlayerUID;
            if (sneak)
            {
                if (drives || HandlesTeam(by, body.Id)) ParkVehicle(by, body);          // a ship asks for herself when she is laid up
                return;
            }
            if (!drives && Yard?.Handles(by, body) == false) return;
            if (WhoPulls(0, body.Id) is var who && who != Us) { Reins(who)?.Invoke(by, body.Id, cell.Copy()); return; }
            RefreshTopology();
            var team = GetOrCreateTeam(body);
            team.HasSeat = true;
            if (team.DriverUid == by.PlayerUID)
            {
                ReleaseReins(team, by);
                return;
            }
            if (team.DriverUid != null)
            {
                Tell(by, "driverseat-taken");
                return;
            }
            if (!HandlesTeam(by, body.Id)) return;
            foreach (var other in teams.Values) if (other.DriverUid == by.PlayerUID) ReleaseReins(other, by);
            team.DriverUid = by.PlayerUID;
            // Sitting down on somebody else's land does not make an empty cart theirs, or they would hitch their own elk to it next and drive off. Nor does it anywhere when the cart has a last driver already: they would have a say over the team that comes before it later.
            if (team.Traces.Count > 0 || !body.Tags.ContainsKey(LastDriverTag) && sapi.World.Claims.TestAccess(by, body.Position.AsBlockPos, EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted) Drove(team, body);
            team.Driver = by;
            team.DriverWasOnline = sapi.World.PlayerByUid(by.PlayerUID) != null;
            team.SeatCell = cell.Copy();
            EnsureHeadingInitialized(team, body);
            Sound("block/leather", at);
            SendStatus(by, team, body);
        }

        static void Drove(DraftTeam team, ISubGridBody body) { if (team.DriverUid is { } uid && body.Tags.GetValueOrDefault(LastDriverTag) != uid) body.SetTag(LastDriverTag, uid); }

        void ClearTeamSimState(DraftTeam team)
        {
            if (team == null || sapi == null) return;
            for (int i = 0; i < team.Traces.Count; i++)
            {
                if (sapi.World.GetEntityById(team.Traces[i].EntityId) is not { } ent) continue;
                ent.Attributes?.SetBool("atlasSimValid", false);
                ent.Attributes?.SetDouble("atlasPullFx", 0);
                ent.Attributes?.SetDouble("atlasPullFz", 0);
            }
        }

        public bool ParkVehicle(IServerPlayer by, ISubGridBody body)
        {
            if (sapi == null || atlas == null || body == null) return false;
            // Delegate full Ships (balloons, helmsman, voyages, boarding ladders) safely to ShipYard.LayUp.
            var sy = sapi.ModLoader.GetModSystem<ShipYard>();
            if (sy?.Get(body.Id) is { } ship)
            {
                bool laid = sy.LayUp(by, ship);
                if (laid && teams.TryGetValue(body.Id, out var st))
                {
                    if (st.DriverUid != null) ReleaseReins(st, sapi.World.PlayerByUid(st.DriverUid) as IServerPlayer ?? st.Driver);
                    ClearTeamSimState(st);
                    teams.Remove(body.Id);
                    topologyDirty = true;
                }
                return laid;
            }
            double hSpeed = Math.Sqrt(body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z);
            if (hSpeed > 0.8) { Tell(by, "too-fast"); return false; }
            if (!body.OnGround || Math.Abs(body.LinearVelocity.Y) > 0.4) { Tell(by, "land-first"); return false; }
            var ba = sapi.World.BlockAccessor;
            var east = body.DirectionToWorld(new Vec3d(1, 0, 0));
            int turns = GameMath.Mod((int)Math.Round(Math.Atan2(east.Z, east.X) / (Math.PI / 2)), 4);
            var origin = body.LocalToWorld(new Vec3d(0.5, 0.5, 0.5));
            int ox = (int)Math.Floor(origin.X), oy = (int)Math.Floor(origin.Y), oz = (int)Math.Floor(origin.Z);
            BlockPos Cell(BlockPos p) { int x = p.X, z = p.Z; for (int i = 0; i < turns; i++) (x, z) = (-z, x); return new BlockPos(ox + x, oy + p.Y, oz + z, 0); }
            Vec3d Knot(Vec3d p) { double x = p.X - 0.5, z = p.Z - 0.5; for (int i = 0; i < turns; i++) (x, z) = (-z, x); return new Vec3d(ox + 0.5 + x, oy + p.Y, oz + 0.5 + z); }

            var plan = new List<(BlockPos To, Block Block, byte[] Data)>();
            foreach (var p in body.GetBlockPositions())
            {
                var to = Cell(p);
                var blk = sapi.World.GetBlock(new AssetLocation(body.GetBlockCode(p.X, p.Y, p.Z)));
                if (blk == null) continue;
                if (turns != 0) blk = sapi.World.GetBlock(Shafts.Turned(blk.Code, turns) ?? blk.GetRotatedBlockCode(turns * 90)) ?? blk;
                plan.Add((to, blk, body.GetBlockEntityData(p.X, p.Y, p.Z)));
            }
            if (plan.Count == 0) return false;

            Vec3i shift = null;
            var offsets = new List<Vec3i>(50);
            for (int dy = 0; dy <= 1; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++) offsets.Add(new Vec3i(dx, dy, dz));
            offsets.Sort((a, b) => (a.Y * 100 + a.X * a.X + a.Z * a.Z).CompareTo(b.Y * 100 + b.X * b.X + b.Z * b.Z));
            var probe = new BlockPos(0);
            foreach (var d in offsets)
            {
                bool ok = true;
                for (int i = 0; i < plan.Count && ok; i++)
                {
                    var p = plan[i].To;
                    int tx = p.X + d.X, ty = p.Y + d.Y, tz = p.Z + d.Z;
                    if (ty < 1 || ty >= ba.MapSizeY || ba.GetChunk(tx >> 5, ty >> 5, tz >> 5) == null) { ok = false; break; }
                    probe.Set(tx, ty, tz);
                    if (!Underfoot.GivesWay(ba.GetBlock(probe, BlockLayersAccess.Solid))) { ok = false; break; }
                    if (by != null && sapi.World.Claims.TestAccess(by, probe, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted) { ok = false; break; }
                }
                if (ok) { shift = d; break; }
            }
            if (shift == null)
            {
                int blocked = 0;
                for (int i = 0; i < plan.Count; i++)
                {
                    var p = plan[i].To;
                    probe.Set(p.X, p.Y, p.Z);
                    if (p.Y < 1 || p.Y >= ba.MapSizeY || !Underfoot.GivesWay(ba.GetBlock(probe, BlockLayersAccess.Solid))) blocked++;
                }
                Tell(by, "no-room", Math.Max(1, blocked));
                return false;
            }

            ox += shift.X; oy += shift.Y; oz += shift.Z;
            plan = plan.Select(item => (item.To.AddCopy(shift.X, shift.Y, shift.Z), item.Block, item.Data)).ToList();
            if (by != null && plan.Any(item => !sapi.World.Claims.TryAccess(by, item.To, EnumBlockAccessFlags.BuildOrBreak))) return false;

            var aboard = new List<(Entity Who, Vec3d To)>();
            float search = (float)Math.Max(24, body.BoundingRadius + 8);
            foreach (var e in sapi.World.GetEntitiesAround(body.Position, search, search, ent => ent != null && ent.Alive))
            {
                if (e is EntityAgent { MountedOn.Entity: not null }) continue;
                bool tracked = atlas.Aboard(e)?.Id == body.Id || atlas.WhereAboard(e.EntityId, body.Id) != null;
                if (!tracked) continue;
                var l = atlas.WhereAboard(e.EntityId, body.Id) ?? body.WorldToLocal(atlas.PosInWorld(e).XYZ);
                double x = l.X - 0.5, z = l.Z - 0.5;
                for (int i = 0; i < turns; i++) (x, z) = (-z, x);
                aboard.Add((e, new Vec3d(ox + 0.5 + x, oy + l.Y + 0.05, oz + 0.5 + z)));
            }

            if (teams.TryGetValue(body.Id, out var t))
            {
                if (t.DriverUid != null) ReleaseReins(t, sapi.World.PlayerByUid(t.DriverUid) as IServerPlayer ?? t.Driver);
                ClearTeamSimState(t);
                teams.Remove(body.Id);
            }
            foreach (var (to, block, data) in plan)
            {
                ba.SetBlock(block.Id, to);
                if (block.SideSolid[BlockFacing.DOWN.Index] && block.SideSolid[BlockFacing.NORTH.Index]) ba.SetBlock(0, to, BlockLayersAccess.Fluid);
                if (data == null || ba.GetBlockEntity(to) is not { } be) continue;
                var tree = new TreeAttribute();
                tree.FromBytes(data);
                tree.SetInt("posx", to.X); tree.SetInt("posy", to.InternalY); tree.SetInt("posz", to.Z);
                if (turns != 0 && be is IRotatable rot) rot.OnTransformed(sapi.World, tree, turns * 90, new Dictionary<int, AssetLocation>(), new Dictionary<int, AssetLocation>(), null);
                be.FromTreeAttributes(tree, sapi.World);
                be.MarkDirty(true);
            }
            atlas.MoveRopesAshore(body.Id, Knot, Cell);
            atlas.RemoveBody(body.Id);
            foreach (var (who, to) in aboard) { who.TeleportToDouble(to.X, to.Y, to.Z); who.Pos.SetPos(to.X, to.Y, to.Z); who.ServerPos.SetPos(to.X, to.Y, to.Z); }
            topologyDirty = true;
            Sound("effect/latch", origin);
            return true;
        }

        void ReleaseReins(DraftTeam team, IServerPlayer p)
        {
            var notify = p ?? (team.DriverUid != null ? sapi.World.PlayerByUid(team.DriverUid) as IServerPlayer ?? team.Driver : null);
            team.DriverUid = null;
            team.Driver = null;
            team.DriverWasOnline = false;
            team.SteerDir = 0;
            if (notify?.ConnectionState == EnumClientState.Playing) net?.SendPacket(new DraftStatus { Driving = false }, notify);
        }

        public void HandleInput(IServerPlayer by, DraftInput m)
        {
            if (by?.Entity == null || !by.Entity.Alive || m == null) return;
            if (m.UnharnessEntityId != 0)
            {
                var whoAt = atlas != null ? atlas.PosInWorld(by.Entity).XYZ : by.Entity.ServerPos.XYZ;
                if (sapi.World.GetEntityById(m.UnharnessEntityId) is { Alive: true } target && target.ServerPos.XYZ.DistanceTo(whoAt) < 6.5)
                    Unharness(by, target);
                return;
            }
            var team = teams.Values.FirstOrDefault(t => t.DriverUid == by.PlayerUID);
            if (team == null) return;
            var body = atlas.GetBody(team.BodyId);
            if (body == null) { ReleaseReins(team, by); return; }
            if (m.LetGo) { ReleaseReins(team, by); return; }

            if (m.ToggleBrake) SetBrake(team, body, !team.Braked);
            else if (m.HasSetBrake) SetBrake(team, body, m.SetBrake);

            if (m.PaceStep != 0)
            {
                if (team.Braked && m.PaceStep > 0) SetBrake(team, body, false);
                team.Pace = GameMath.Clamp(team.Pace + Math.Sign(m.PaceStep), 0, 3);
                if (team.Pace > 0) body.Wake();
                Sound("effect/ropestretch", body.Position);
            }
            team.SteerDir = Math.Sign(m.SteerDir);
            SendStatus(by, team, body);
        }

        /// <summary>Direct server control hook for driving a team (used by reins input, AI drivers, and automated tests).</summary>
        public DraftTeam CommandTeam(Guid bodyId, int pace, double? headingRad = null, int steerDir = 0, bool? braked = null)
        {
            RefreshTopology();
            var body = atlas?.GetBody(bodyId);
            if (body == null || WhoPulls(0, bodyId) != Us) return null;
            var team = GetOrCreateTeam(body);
            if (braked.HasValue) SetBrake(team, body, braked.Value);
            team.Pace = team.Braked ? 0 : GameMath.Clamp(pace, 0, 3);
            team.SteerDir = Math.Sign(steerDir);
            if (headingRad.HasValue && double.IsFinite(headingRad.Value))
            {
                team.HeadingRad = WrapRad(headingRad.Value);
                team.HeadingSet = true;
            }
            else EnsureHeadingInitialized(team, body);
            if (team.Pace > 0) body.Wake();
            return team;
        }

        public DraftTeam GetTeam(Guid bodyId) => teams.TryGetValue(bodyId, out var t) ? t : null;

        void SetBrake(DraftTeam team, ISubGridBody body, bool braked)
        {
            if (team.Braked == braked && !team.SignalDirty) return;
            team.Braked = braked;
            if (braked) team.Pace = 0;
            team.SignalDirty = false;
            body.SetTag(DraftBrakeTag, braked ? "1" : "0");
            body.SetSignal("brake", braked ? 1.0 : 0.0);
            Sound("effect/latch", body.Position);
        }

        void SendStatus(IServerPlayer p, DraftTeam team, ISubGridBody body)
        {
            if (p?.ConnectionState != EnumClientState.Playing || net == null) return;
            double spd = Math.Sqrt(body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z);
            net.SendPacket(new DraftStatus
            {
                Driving = team.DriverUid == p.PlayerUID,
                VehicleId = body.Id.ToString(),
                Pace = team.Pace,
                Braked = team.Braked,
                TeamCount = team.Traces.Count,
                MinStamina = (float)team.MinStamina,
                Speed = (float)spd,
                PullKg = (float)(team.LastPullN / 9.81),
                BlockedGap = team.BlockedGap
            }, p);
        }

        // ------------------------------------------------------------ Topology caching & 5 Hz housekeeping

        DraftTeam GetOrCreateTeam(ISubGridBody body)
        {
            if (!teams.TryGetValue(body.Id, out var t))
            {
                t = new DraftTeam { BodyId = body.Id, HasSeat = body.Tags.ContainsKey(DraftTag) };
                if (body.GetSignal("brake") > 0.5) { t.Braked = true; t.SignalDirty = false; }
                teams[body.Id] = t;
            }
            return t;
        }

        static System.Reflection.FieldInfo aiTaskMgrField;
        static System.Reflection.PropertyInfo aiActiveSlotsProp;
        static System.Reflection.MethodInfo aiStopTasksMethod;
        static System.Reflection.FieldInfo aiPathField;
        static System.Reflection.FieldInfo aiPathActiveField;
        static System.Reflection.MethodInfo aiPathStopMethod;
        static bool aiLookupDone;

        static void StopAiTasks(EntityAgent agent)
        {
            var beh = agent?.GetBehavior("taskai");
            if (beh == null) return;
            if (!aiLookupDone)
            {
                aiLookupDone = true;
                var bt = beh.GetType();
                aiTaskMgrField = bt.GetField("TaskManager");
                aiActiveSlotsProp = aiTaskMgrField?.FieldType.GetProperty("ActiveTasksBySlot");
                aiStopTasksMethod = aiTaskMgrField?.FieldType.GetMethod("StopTasks", Type.EmptyTypes);
                aiPathField = bt.GetField("PathTraverser");
                aiPathActiveField = aiPathField?.FieldType.GetField("Active");
                aiPathStopMethod = aiPathField?.FieldType.GetMethod("Stop", Type.EmptyTypes);
            }
            var mgr = aiTaskMgrField?.GetValue(beh);
            if (mgr != null && aiStopTasksMethod != null)
            {
                if (aiActiveSlotsProp?.GetValue(mgr) is object[] slots)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] != null) { aiStopTasksMethod.Invoke(mgr, null); break; }
                    }
                }
                else aiStopTasksMethod.Invoke(mgr, null);
            }
            var trav = aiPathField?.GetValue(beh);
            if (trav != null && aiPathStopMethod != null && (aiPathActiveField == null || (bool)aiPathActiveField.GetValue(trav)))
                aiPathStopMethod.Invoke(trav, null);
        }

        void CleanOrphanTraces()
        {
            if (atlas == null || sapi == null) return;
            orphanTraceBuf.Clear();
            foreach (var r in atlas.Ropes)
            {
                if (r.Spec?.Kind != TraceKind) continue;
                bool broken = r.A.Tie == RopeTie.Loose || r.B.Tie == RopeTie.Loose;
                if (!broken)
                {
                    bool aEnt = r.A.Tie == RopeTie.Entity, bEnt = r.B.Tie == RopeTie.Entity;
                    if (!aEnt && !bEnt) broken = true;
                    else
                    {
                        long eid = aEnt ? r.A.EntityId : r.B.EntityId;
                        // Keep temporarily unloaded entity ropes until RopeYard's ReloadGrace expires; prune dead or unharnessed entities immediately.
                        if (sapi.World.GetEntityById(eid) is { } e && (!e.Alive || !e.WatchedAttributes.GetBool(AttrHarnessed)))
                            broken = true;
                    }
                }
                if (broken) orphanTraceBuf.Add(r.Id);
            }
            for (int i = 0; i < orphanTraceBuf.Count; i++) atlas.RemoveRope(orphanTraceBuf[i]);
        }

        static bool Pulls(DraftTeam team, long animal) { foreach (var link in team.Traces) if (link.EntityId == animal) return true; return false; }

        void RefreshTopology()
        {
            if (atlas == null || sapi == null) return;
            topologyDirty = false;
            CleanOrphanTraces();
            var ropes = atlas.Ropes;
            var bodies = atlas.GetAllBodies();
            lastRopeCount = ropes.Count;
            lastBodyCount = bodies.Count;

            rebuildBuf.Clear();
            hitchedEntities.Clear();
            var before = teams.Values.SelectMany(t => t.Traces).GroupBy(l => l.EntityId).ToDictionary(g => g.Key, g => g.First());
            List<(Guid Rope, bool EndB, Entity Animal)> strange = null;
            foreach (var r in ropes)
            {
                bool aEnt = r.A.Tie == RopeTie.Entity && r.B.Tie == RopeTie.Body;
                bool bEnt = r.B.Tie == RopeTie.Entity && r.A.Tie == RopeTie.Body;
                if (!aEnt && !bEnt) continue;
                long eid = aEnt ? r.A.EntityId : r.B.EntityId;
                Guid bid = aEnt ? r.B.BodyId : r.A.BodyId;
                if (atlas.GetBody(bid) == null) continue;
                if (sapi.World.GetEntityById(eid) is not { Alive: true } ent) continue;
                if (!ent.WatchedAttributes.GetBool(AttrHarnessed)) continue;
                var spec = Registry.GetById(ent.WatchedAttributes.GetString(AttrDraftId, ""));
                if (spec == null && !Registry.Match(ent, out spec, out _)) continue;
                if (WhoPulls(eid, bid) != Us) continue;
                // Tied on with a coil while somebody has the reins who may not take them of this animal: the rope comes off the cart again.
                if (teams.TryGetValue(bid, out var held) && held.DriverUid != null && !Pulls(held, eid) && !DriverHandles(bid, ent)) { (strange ??= new()).Add((r.Id, aEnt, ent)); continue; }
                // A second rope from the same animal to the same body adds nothing.
                if (!hitchedEntities.Add(eid)) continue;
                if (!rebuildBuf.TryGetValue(bid, out var list)) rebuildBuf[bid] = list = new List<TraceLink>(2);
                double synced = ent.WatchedAttributes.GetDouble(AttrStamina, 1.0);
                list.Add(new TraceLink { RopeId = r.Id, EntityId = eid, EntityIsA = aEnt, Spec = spec, Stamina = before.TryGetValue(eid, out var had) && had.LastSyncedStamina == synced ? had.Stamina : synced, LastSyncedStamina = synced });
            }

            // Update existing teams & prune dead bodies without active traces or seats.
            foreach (var bid in teams.Keys.ToList())
            {
                var body = atlas.GetBody(bid);
                var t = teams[bid];
                if (body == null)
                {
                    if (t.DriverUid != null) ReleaseReins(t, null);
                    ClearTeamSimState(t);
                    teams.Remove(bid);
                    continue;
                }
                if (WhoPulls(0, bid) != Us)
                {
                    // Another mod looks after it from now on. It gets the animals standing still, not in our last stride.
                    if (t.DriverUid != null) ReleaseReins(t, null);
                    ClearTeamSimState(t);
                    foreach (var link in t.Traces) if (sapi.World.GetEntityById(link.EntityId) is EntityAgent walker) { walker.Controls.StopAllMovement(); walker.Controls.WalkVector.Set(0, 0, 0); }
                    teams.Remove(bid);
                    continue;
                }
                t.Traces.Clear();
                if (rebuildBuf.TryGetValue(bid, out var links)) { t.Traces.AddRange(links); Drove(t, body); }          // they had the reins and hitched only then
                t.HasSeat = body.Tags.ContainsKey(DraftTag) || t.DriverUid != null;
                if (t.Traces.Count == 0 && !t.HasSeat)
                {
                    ClearTeamSimState(t);
                    teams.Remove(bid);
                }
            }
            foreach (var (bid, links) in rebuildBuf)
            {
                if (teams.ContainsKey(bid)) continue;
                var body = atlas.GetBody(bid);
                if (body == null) continue;
                var t = GetOrCreateTeam(body);
                t.Traces.AddRange(links);
            }
            if (strange == null) return;
            foreach (var (rope, endB, animal) in strange)
            {
                atlas.TieRope(rope, endB, RopeEnd.Loose());
                if (sapi.World.NearestPlayer(animal.ServerPos.X, animal.ServerPos.Y, animal.ServerPos.Z) is IServerPlayer { Entity: not null } near && near.Entity.ServerPos.DistanceTo(animal.ServerPos) < 12) Tell(near, "harness-driver");
            }
        }

        void TickSlow(float dt)
        {
            if (atlas == null || sapi == null) return;
            refreshCooldown -= dt;
            if (topologyDirty || refreshCooldown <= 0 || atlas.Ropes.Count != lastRopeCount || atlas.GetAllBodies().Count != lastBodyCount)
            {
                refreshCooldown = 1.0;
                RefreshTopology();
            }
            if (teams.Count == 0) return;

            foreach (var t in teams.Values.ToList())
            {
                var body = atlas.GetBody(t.BodyId);
                if (body == null) continue;
                // Keep idle hitched animals calm so random AI wandering does not drag or wake parked vehicles.
                if (t.Pace == 0 && t.Traces.Count > 0)
                {
                    bool anyRecover = false;
                    double minS = 1.0;
                    for (int i = 0; i < t.Traces.Count; i++)
                    {
                        var link = t.Traces[i];
                        if (sapi.World.GetEntityById(link.EntityId) is not { Alive: true } ent) continue;
                        if (ent is EntityAgent agent)
                        {
                            StopAiTasks(agent);
                            agent.Controls.WalkVector.Set(0, 0, 0);
                            agent.Controls.Forward = false;
                            agent.Controls.Backward = false;
                            agent.Controls.Left = false;
                            agent.Controls.Right = false;
                        }
                        double s = StaminaOf(ent, link);
                        if (s < 0.999)
                        {
                            s = Math.Min(1.0, s + dt / Math.Max(5.0, link.Spec.RecoverySec));
                            WriteStamina(ent, link, s);
                            if (s < 0.999) anyRecover = true;
                        }
                        if (s < minS) minS = s;
                    }
                    t.NeedsRecovery = anyRecover;
                    t.MinStamina = minS;
                }
                if (t.DriverUid == null) continue;
                var liveDriver = sapi.World.PlayerByUid(t.DriverUid) as IServerPlayer;
                if (t.DriverWasOnline && liveDriver == null)
                {
                    ReleaseReins(t, null);
                    continue;
                }
                var p = liveDriver ?? t.Driver;
                if (p == null || p.Entity == null || !p.Entity.Alive)
                {
                    ReleaseReins(t, null);
                    continue;
                }
                var where = atlas.WhereAboard(p.Entity.EntityId, body.Id) ?? body.WorldToLocal(atlas.PosInWorld(p.Entity).XYZ);
                if (t.SeatCell != null && where.DistanceTo(new Vec3d(t.SeatCell.X + 0.5, t.SeatCell.Y + 0.5, t.SeatCell.Z + 0.5)) > 4.5)
                {
                    ReleaseReins(t, p);
                    continue;
                }
                SendStatus(p, t, body);
            }
        }

        // ------------------------------------------------------------ ForceProvider physics substep

        public void ApplyForces(ISubGridBody body, double dt, ICoreServerAPI api)
        {
            if (body == null || dt <= 0) return;
            if (topologyDirty) RefreshTopology();
            if (!teams.TryGetValue(body.Id, out var team)) return;
            if (team.SignalDirty)
            {
                team.SignalDirty = false;
                body.SetTag(DraftBrakeTag, team.Braked ? "1" : "0");
                body.SetSignal("brake", team.Braked ? 1.0 : 0.0);
            }
            else if (team.Braked && body.GetSignal("brake") < 0.5)
            {
                body.SetSignal("brake", 1.0);
            }
            // Fast zero-cost idle return for parked teams at rest (10 idle teams << 0.01 ms/tick).
            // Idle stamina recovery and AI calm run at 5 Hz in TickSlow; ApplyForces only engages at Pace == 0 if rolling downhill.
            if (team.Pace == 0 && team.SteerDir == 0 && (body.IsSleeping || body.LinearVelocity.LengthSq() < 0.04))
                return;
            if (team.Traces.Count == 0)
            {
                team.LastPullN = 0;
                team.BlockedGap = false;
                return;
            }
            StepTeam(team, body, dt);
        }

        void EnsureHeadingInitialized(DraftTeam team, ISubGridBody body)
        {
            if (team.HeadingSet) return;
            if (body.Tags.TryGetValue(SeatBowTag, out var code) && BlockFacing.FromCode(code) is { } bow)
            {
                var fwd = body.DirectionToWorld(new Vec3d(bow.Normali.X, 0, bow.Normali.Z));
                if (fwd.X * fwd.X + fwd.Z * fwd.Z > 1e-4)
                {
                    team.HeadingRad = Math.Atan2(fwd.Z, fwd.X);
                    team.HeadingSet = true;
                    return;
                }
            }
            double sx = 0, sz = 0;
            int n = 0;
            for (int i = 0; i < team.Traces.Count; i++)
            {
                if (sapi.World.GetEntityById(team.Traces[i].EntityId) is not { Alive: true } e) continue;
                sx += e.ServerPos.X - body.Position.X;
                sz += e.ServerPos.Z - body.Position.Z;
                n++;
            }
            if (n > 0 && sx * sx + sz * sz > 1e-4)
            {
                team.HeadingRad = Math.Atan2(sz, sx);
                team.HeadingSet = true;
            }
        }

        static double WrapRad(double a)
        {
            while (a > Math.PI) a -= 2.0 * Math.PI;
            while (a < -Math.PI) a += 2.0 * Math.PI;
            return a;
        }

        void StepTeam(DraftTeam team, ISubGridBody body, double dt)
        {
            EnsureHeadingInitialized(team, body);

            // Gather live traces and compute team envelope (turn radius & corridor width).
            double minTurnRadius = 2.0, needWidth = 1.2;
            int liveCount = 0;
            double leadX = 0, leadY = 0, leadZ = 0;
            for (int i = team.Traces.Count - 1; i >= 0; i--)
            {
                var link = team.Traces[i];
                var r = atlas.GetRope(link.RopeId);
                var ent = sapi.World.GetEntityById(link.EntityId);
                if (r == null || ent == null || !ent.Alive || !ent.WatchedAttributes.GetBool(AttrHarnessed)
                    || (link.EntityIsA ? (r.A.Tie != RopeTie.Entity || r.A.EntityId != link.EntityId || r.B.Tie != RopeTie.Body || r.B.BodyId != body.Id)
                                       : (r.B.Tie != RopeTie.Entity || r.B.EntityId != link.EntityId || r.A.Tie != RopeTie.Body || r.A.BodyId != body.Id)))
                {
                    team.Traces.RemoveAt(i);
                    continue;
                }
                if (link.Spec.TurnRadius > minTurnRadius) minTurnRadius = link.Spec.TurnRadius;
                if (link.Spec.MinGapWidth > needWidth) needWidth = link.Spec.MinGapWidth;
                leadX += ent.ServerPos.X;
                leadY += ent.ServerPos.Y;
                leadZ += ent.ServerPos.Z;
                liveCount++;
            }
            if (liveCount == 0) { team.LastPullN = 0; team.BlockedGap = false; return; }
            leadX /= liveCount; leadY /= liveCount; leadZ /= liveCount;
            if (liveCount >= 2) needWidth = Math.Max(needWidth, 2.2);
            double bodyWidth = Math.Min(3.6, Math.Max(1.0, body.BoundingRadius * 1.1));
            if (team.HasSeat) needWidth = Math.Max(needWidth, bodyWidth);

            double horizSpeed = Math.Sqrt(body.LinearVelocity.X * body.LinearVelocity.X + body.LinearVelocity.Z * body.LinearVelocity.Z);
            var ba = sapi.World.BlockAccessor;

            // Wide-turn steering with narrow-gap refusal: never turn or drive into a 1-block pinch narrower than needWidth.
            team.BlockedGap = false;
            if (team.SteerDir != 0 && !team.Braked)
            {
                double vTurn = GameMath.Clamp(horizSpeed, 0.9, 3.6);
                double maxOmega = vTurn / Math.Max(1.5, minTurnRadius);
                // Left (+1) turns CCW (-HeadingRad in XZ where 0=+X, +pi/2=+Z); Right (-1) turns CW (+HeadingRad).
                double cand = WrapRad(team.HeadingRad - team.SteerDir * maxOmega * dt);
                if (IsPathTooNarrow(ba, leadX, leadY, leadZ, cand, needWidth) && !IsPathTooNarrow(ba, leadX, leadY, leadZ, team.HeadingRad, needWidth))
                {
                    team.BlockedGap = true;
                }
                else
                {
                    team.HeadingRad = cand;
                }
            }

            int effPace = team.Braked ? 0 : team.Pace;
            if (effPace > 0 && IsPathTooNarrow(ba, leadX, leadY, leadZ, team.HeadingRad, needWidth))
            {
                team.BlockedGap = true;
                effPace = 0;
            }

            double dirX = Math.Cos(team.HeadingRad), dirZ = Math.Sin(team.HeadingRad);
            double perpX = -dirZ, perpZ = dirX;
            double vBodyAlong = body.LinearVelocity.X * dirX + body.LinearVelocity.Z * dirZ;
            double totalPullN = 0, minStam = 1.0;
            bool anyRecover = false;

            for (int idx = 0; idx < team.Traces.Count; idx++)
            {
                var link = team.Traces[idx];
                var r = atlas.GetRope(link.RopeId);
                var ent = sapi.World.GetEntityById(link.EntityId);
                if (r == null || ent == null || !ent.Alive) continue;
                var spec = link.Spec;
                var bodyEnd = link.EntityIsA ? r.B : r.A;
                var pBody = body.LocalToWorld(bodyEnd.At);
                double animX = ent.ServerPos.X, animY = ent.ServerPos.Y, animZ = ent.ServerPos.Z;
                double pAnimY = animY + spec.HitchY;

                // Suppress idle/wander AI tasks while hitched so wild wandering never fights the driver's reins;
                // unhitched animals keep full AI autonomy.
                var agent = ent as EntityAgent;
                if (agent != null)
                {
                    StopAiTasks(agent);
                    agent.Controls.Forward = false;
                    agent.Controls.Backward = false;
                    agent.Controls.Left = false;
                    agent.Controls.Right = false;
                    if (effPace == 0) agent.Controls.WalkVector.Set(0, 0, 0);
                }

                double dxH = animX - pBody.X, dyH = pAnimY - pBody.Y, dzH = animZ - pBody.Z;
                double dist = Math.Sqrt(dxH * dxH + dyH * dyH + dzH * dzH);
                double hDist = Math.Sqrt(dxH * dxH + dzH * dzH);
                bool grounded = ent.OnGround && !ent.Swimming;

                // Downhill pole / overrun protection: when the vehicle is uphill of the animal's collar (or braked) and rolls toward the grounded animal, shafts/pole brace against heel strikes.
                if (grounded && (team.HasSeat || team.Braked) && hDist > 0.25 && dist < r.Length * 0.92 && (pBody.Y > pAnimY + 0.15 || team.Braked))
                {
                    double ux = dxH / hDist, uz = dzH / hDist;
                    double animVx = ent.ServerPos.Motion.X * 60.0, animVz = ent.ServerPos.Motion.Z * 60.0;
                    double closing = (body.LinearVelocity.X - animVx) * ux + (body.LinearVelocity.Z - animVz) * uz;
                    if (closing > 0.20)
                    {
                        double maxBrace = team.Braked ? spec.BurstPullN : spec.SustainedPullN * 0.9;
                        double braceN = Math.Min(maxBrace, closing * body.Mass * 2.5);
                        body.AddForce(new Vec3d(-ux * braceN, 0, -uz * braceN));
                    }
                }

                double stam = StaminaOf(ent, link);
                double ropeN = Math.Max(r.Tension, ent.WatchedAttributes.GetDouble("atlasTetherN", 0.0));
                totalPullN += ropeN;

                if (effPace == 0)
                {
                    double damp = Math.Max(0.0, 1.0 - 10.0 * dt);
                    ent.ServerPos.Motion.X *= damp;
                    ent.ServerPos.Motion.Z *= damp;
                    ent.Pos.Motion.Set(ent.ServerPos.Motion);
                    ent.Attributes?.SetDouble("atlasPullFx", 0);
                    ent.Attributes?.SetDouble("atlasPullFz", 0);
                    ent.Attributes?.SetBool("atlasSimValid", false);
                    // Idle stamina recovery runs once per 200 ms in TickSlow (avoid double recovery per substep).
                    if (stam < 0.999) anyRecover = true;
                    if (stam < minStam) minStam = stam;
                    continue;
                }

                // Airborne or swimming animals have no hoof purchase on solid ground — zero hoof traction cleanly.
                if (!grounded)
                {
                    if (agent != null) agent.Controls.WalkVector.Set(0, 0, 0);
                    ent.Attributes?.SetDouble("atlasPullFx", 0);
                    ent.Attributes?.SetDouble("atlasPullFz", 0);
                    ent.Attributes?.SetBool("atlasSimValid", false);
                    if (stam < minStam) minStam = stam;
                    continue;
                }

                // Active pulling: compute pace speed, fatigue-capped drawbar force, and lane alignment.
                double targetSpeed = effPace == 1 ? spec.WalkSpeed : effPace == 2 ? spec.TrotSpeed : spec.CanterSpeed;
                double burstShare = GameMath.Clamp((stam - 0.05) / 0.25, 0.0, 1.0);
                double maxPullN = spec.SustainedPullN + (spec.BurstPullN - spec.SustainedPullN) * burstShare;
                if (stam < 0.20) targetSpeed *= 0.60 + 0.40 * (stam / 0.20);

                float faceYaw = (float)Math.Atan2(dirX, dirZ);
                ent.ServerPos.Yaw = faceYaw;
                ent.Pos.Yaw = faceYaw;

                double laneOffset = liveCount >= 2 ? (idx - (liveCount - 1) * 0.5) * 1.35 : 0.0;
                double curLat = (animX - body.Position.X) * perpX + (animZ - body.Position.Z) * perpZ;
                double latV = GameMath.Clamp((laneOffset - curLat) * 1.4, -1.2, 1.2);

                double vAnimX = ent.ServerPos.Motion.X * 60.0, vAnimZ = ent.ServerPos.Motion.Z * 60.0;
                double slackLeft = r.Length - dist;
                gapProbe.Set((int)Math.Floor(animX), Math.Max(1, (int)Math.Floor(animY - 0.1)), (int)Math.Floor(animZ));
                double surfWalk = GameMath.Clamp(ba.GetBlock(gapProbe)?.WalkSpeedMultiplier ?? 1.0, 0.5, 2.0);
                double gaitDiv = 135.0 * surfWalk;
                if (slackLeft > 0.05 && ropeN < 20.0)
                {
                    // Take up slack smoothly on the animal's own legs at (vBody + gentle closing rate) so partner animals in a team
                    // always catch up to a moving load without shock-slamming the collar when the trace seats taut.
                    double closing = GameMath.Clamp(slackLeft * 1.5, 0.30, 1.2);
                    double takeupSpeed = Math.Min(targetSpeed, Math.Max(0.0, vBodyAlong) + closing);
                    double wantVx = dirX * takeupSpeed + perpX * latV;
                    double wantVz = dirZ * takeupSpeed + perpZ * latV;
                    if (agent != null)
                        agent.Controls.WalkVector.Set(wantVx / gaitDiv, 0, wantVz / gaitDiv);
                    double blend = Math.Min(1.0, 10.0 * dt);
                    ent.ServerPos.Motion.X = (vAnimX + (wantVx - vAnimX) * blend) / 60.0;
                    ent.ServerPos.Motion.Z = (vAnimZ + (wantVz - vAnimZ) * blend) / 60.0;
                    ent.Pos.Motion.Set(ent.ServerPos.Motion);
                    ent.Attributes?.SetDouble("atlasPullFx", 0);
                    ent.Attributes?.SetDouble("atlasPullFz", 0);
                    ent.Attributes?.SetBool("atlasSimValid", false);
                    if (stam < 1.0)
                    {
                        stam = Math.Min(1.0, stam + 0.25 * dt / Math.Max(5.0, spec.RecoverySec));
                        WriteStamina(ent, link, stam);
                        if (stam < 0.999) anyRecover = true;
                    }
                }
                else
                {
                    if (body.IsSleeping) body.Wake();
                    // Resume once from the exact post-RopeLine Newtonian velocity (atlasSimVx/Vz) unless blocked by a wall,
                    // preventing VS's ~25/s mob ground drag from eating hoof traction while NEVER reusing stale velocity or injecting phantom force.
                    if (ent.Attributes?.GetBool("atlasSimValid", false) == true)
                    {
                        ent.Attributes.SetBool("atlasSimValid", false);
                        if (!ent.CollidedHorizontally)
                        {
                            double svx = ent.Attributes.GetDouble("atlasSimVx", vAnimX);
                            double svz = ent.Attributes.GetDouble("atlasSimVz", vAnimZ);
                            if (double.IsFinite(svx) && double.IsFinite(svz))
                            {
                                double mildDamp = Math.Max(0.0, 1.0 - 0.35 * dt);
                                vAnimX = svx * mildDamp;
                                vAnimZ = svz * mildDamp;
                            }
                        }
                    }
                    double vCurAlong = vAnimX * dirX + vAnimZ * dirZ;
                    double over = dist - r.Length;
                    if (vCurAlong > targetSpeed)
                    {
                        double trim = vCurAlong - targetSpeed;
                        vAnimX -= dirX * trim;
                        vAnimZ -= dirZ * trim;
                        vCurAlong = targetSpeed;
                    }
                    else if (over > 0.04 && vCurAlong > Math.Max(0.0, vBodyAlong))
                    {
                        double trim = vCurAlong - Math.Max(0.0, vBodyAlong);
                        vAnimX -= dirX * trim;
                        vAnimZ -= dirZ * trim;
                        vCurAlong = Math.Max(0.0, vBodyAlong);
                    }
                    double vCurLat = vAnimX * perpX + vAnimZ * perpZ;
                    double wantLat = vBodyAlong > 0.15 ? latV : 0.0;
                    double latDelta = GameMath.Clamp(wantLat - vCurLat, -6.0 * dt, 6.0 * dt);
                    vAnimX += perpX * latDelta;
                    vAnimZ += perpZ * latDelta;
                    ent.ServerPos.Motion.X = vAnimX / 60.0;
                    ent.ServerPos.Motion.Z = vAnimZ / 60.0;
                    ent.Pos.Motion.Set(ent.ServerPos.Motion);

                    // WalkVector purely tracks the animal's own Newtonian velocity for smooth VS stepping & animation (zero extra thrust).
                    double stretchFactor = over > 0.04 ? GameMath.Clamp(1.0 - (over - 0.04) / 0.05, 0.0, 1.0) : 1.0;
                    double walkAlong = vCurAlong > 0.02 ? vCurAlong * stretchFactor : 0.0;
                    if (agent != null)
                    {
                        if (walkAlong > 0.01)
                            agent.Controls.WalkVector.Set((dirX * walkAlong + perpX * wantLat) / gaitDiv, 0, (dirZ * walkAlong + perpZ * wantLat) / gaitDiv);
                        else
                            agent.Controls.WalkVector.Set(0, 0, 0);
                    }

                    // Real Hill muscle force–velocity curve: available drawbar force drops with forward speed so heavier loads pull slower,
                    // multi-animal teams pull faster than a single animal, and exhausted animals slow and stall cleanly.
                    double vForward = Math.Max(0.0, vBodyAlong);
                    double hillCap = maxPullN * GameMath.Clamp(1.0 - 0.72 * (vForward / Math.Max(0.5, targetSpeed)), 0.0, 1.0);
                    double pullN;
                    if (vForward >= targetSpeed)
                    {
                        pullN = 1e-3;
                    }
                    else
                    {
                        double speedGap = targetSpeed - vForward;
                        double needN = ((body.Mass / Math.Max(1, liveCount)) + spec.MassKg) * (speedGap / Math.Max(0.05, dt * 3.0)) + Math.Max(0.0, ropeN);
                        pullN = GameMath.Clamp(needN, 1e-3, hillCap);
                    }
                    ent.Attributes.SetDouble("atlasPullFx", dirX * pullN);
                    ent.Attributes.SetDouble("atlasPullFz", dirZ * pullN);

                    double effortN = Math.Max(pullN, ropeN);
                    if (effortN > spec.SustainedPullN * 1.05)
                    {
                        double overload = (effortN - spec.SustainedPullN) / Math.Max(1.0, spec.BurstPullN - spec.SustainedPullN);
                        double drain = (0.35 + 0.65 * Math.Min(1.5, overload)) / Math.Max(5.0, spec.StaminaSec);
                        stam = Math.Max(0.0, stam - drain * dt);
                        WriteStamina(ent, link, stam);
                        anyRecover = true;
                    }
                    else if (effPace >= 3)
                    {
                        stam = Math.Max(0.0, stam - 0.25 / Math.Max(5.0, spec.StaminaSec) * dt);
                        WriteStamina(ent, link, stam);
                        anyRecover = true;
                    }
                    else if (stam < 1.0)
                    {
                        stam = Math.Min(1.0, stam + 0.25 * dt / Math.Max(5.0, spec.RecoverySec));
                        WriteStamina(ent, link, stam);
                        if (stam < 0.999) anyRecover = true;
                    }
                }
                if (stam < minStam) minStam = stam;
            }
            team.LastPullN = totalPullN;
            team.MinStamina = minStam;
            team.NeedsRecovery = anyRecover;
        }

        /// <summary>What is written on the animal counts when somebody else has changed it since.</summary>
        static double StaminaOf(Entity ent, TraceLink link)
        {
            double told = ent.WatchedAttributes.GetDouble(AttrStamina, 1.0);
            if (told != link.LastSyncedStamina) link.Stamina = link.LastSyncedStamina = told;
            return link.Stamina;
        }

        /// <summary>Written on the animal only when it has changed by a fiftieth, or is quite fresh or quite tired now, because the game sends it out with every write. An animal that pulls a moment and rests a moment stays between the two.</summary>
        static void WriteStamina(Entity ent, TraceLink link, double stam)
        {
            if (stam >= 0.999 && stam > link.Stamina) stam = 1;          // rested as good as fully
            link.Stamina = stam;
            if (stam == link.LastSyncedStamina || Math.Abs(stam - link.LastSyncedStamina) < 0.02 && stam > 0 && stam < 1) return;
            link.LastSyncedStamina = stam;
            ent.WatchedAttributes.SetDouble(AttrStamina, stam);
        }

        readonly BlockPos gapProbe = new(0);

        /// <summary>
        /// Probes the corridor ahead of the lead animal(s) at waist/shoulder height: returns true if a solid wall blocks
        /// the center OR the total unobstructed lateral width between walls is narrower than <paramref name="needWidth"/> (e.g., a 1-block gap).
        /// </summary>
        bool IsPathTooNarrow(IBlockAccessor ba, double x, double y, double z, double headingRad, double needWidth)
        {
            double dirX = Math.Cos(headingRad), dirZ = Math.Sin(headingRad);
            double perpX = -dirZ, perpZ = dirX;
            double maxProbe = Math.Max(1.0, needWidth);
            for (int s = 0; s < 3; s++)
            {
                double ahead = 1.1 + s * 0.85;
                double cx = x + dirX * ahead, cz = z + dirZ * ahead;
                if (SolidAt(ba, cx, y + 0.65, cz) || SolidAt(ba, cx, y + 1.45, cz)) return true;

                double leftClear = maxProbe, rightClear = maxProbe;
                for (double d = 0.25; d <= maxProbe + 0.01; d += 0.25)
                {
                    if (leftClear >= maxProbe && (SolidAt(ba, cx + perpX * d, y + 0.65, cz + perpZ * d) || SolidAt(ba, cx + perpX * d, y + 1.45, cz + perpZ * d)))
                        leftClear = d;
                    if (rightClear >= maxProbe && (SolidAt(ba, cx - perpX * d, y + 0.65, cz - perpZ * d) || SolidAt(ba, cx - perpX * d, y + 1.45, cz - perpZ * d)))
                        rightClear = d;
                    if (leftClear < maxProbe && rightClear < maxProbe) break;
                }
                if (leftClear + rightClear < needWidth) return true;
            }
            return false;
        }

        bool SolidAt(IBlockAccessor ba, double wx, double wy, double wz)
        {
            int bx = (int)Math.Floor(wx), by = (int)Math.Floor(wy), bz = (int)Math.Floor(wz);
            if (by < 1 || by >= ba.MapSizeY) return false;
            gapProbe.Set(bx, by, bz);
            var b = ba.GetBlock(gapProbe, BlockLayersAccess.MostSolid);
            if (b == null || b.Id == 0 || b.IsLiquid() || b.Replaceable >= 6000) return false;
            var boxes = b.GetCollisionBoxes(ba, gapProbe);
            return boxes is { Length: > 0 };
        }
    }
}
