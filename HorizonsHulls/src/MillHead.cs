using System;
using System.Text;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace HorizonsHulls
{
    /// <summary>
    /// A windmill on top of an upright axle. The vane behind it keeps the sails in the wind, whichever way the ship lies, and the power goes down the axle.
    /// It carries the same sails as the game's windmill and is just as strong. The room all around it has to be free, since it swings.
    /// </summary>
    public sealed class BlockMillHead : BlockMPBase
    {
        static MillHead At(IWorldAccessor world, BlockPos pos) => world.BlockAccessor.GetBlockEntity(pos)?.GetBehavior<MillHead>();
        public override bool HasMechPowerConnectorAt(IWorldAccessor world, BlockPos pos, BlockFacing face, BlockMPBase forBlock) => face == BlockFacing.DOWN;
        public override void DidConnectAt(IWorldAccessor world, BlockPos pos, BlockFacing face) { }

        public override bool TryPlaceBlock(IWorldAccessor world, IPlayer byPlayer, ItemStack stack, BlockSelection sel, ref string failureCode)
        {
            if (!base.TryPlaceBlock(world, byPlayer, stack, sel, ref failureCode)) return false;
            tryConnect(world, byPlayer, sel.Position, BlockFacing.DOWN); return true;
        }

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer by, BlockSelection sel) => !ShipYard.Rests(world.Api) && (At(world, sel.Position)?.AddSails(by) == true || base.OnBlockInteractStart(world, by, sel));

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer by)
        {
            var help = base.GetPlacedBlockInteractionHelp(world, sel, by); if (At(world, sel.Position) is not { Sails: < MillHead.Longest } || world.GetItem(new AssetLocation("game:sail")) is not { } sail) return help;
            return [.. help, new WorldInteraction { ActionLangCode = "heldhelp-addsails", MouseButton = EnumMouseButton.Right, Itemstacks = new[] { new ItemStack(sail, MillHead.Arms) } }];
        }
    }

    public sealed class MillHead : BEBehaviorMPBase
    {
        public const int Longest = 5, Arms = 4;
        /// <summary>No windmill of the game turns faster than .6.</summary>
        const double Stiff = AtlasCore.Physics.Air.StiffWind, Fastest = .6;
        IAtlasPhysicsApi atlas; MillHeadView view; Vec3d felt = new(); double capable;
        ModSystemWindTurbulence others; bool crowded;

        public MillHead(BlockEntity be) : base(be) => OutFacingForNetworkDiscovery = BlockFacing.DOWN;

        /// <summary>How many lengths of sail are on each arm.</summary>
        public int Sails { get; private set; }
        /// <summary>Which way the sails look, on the grid it stands on: 0 is east, a quarter turn is south.</summary>
        public double Yaw { get; private set; }
        /// <summary>The wind that meets the sails, 1 is a stiff one.</summary>
        public double Wind { get; private set; }
        public double Turns => Math.Abs((Network?.Speed ?? 0) * GearedRatio) * 5 * 60 / GameMath.TWOPI;
        ItemStack Cloth(int n) => new(Api.World.GetItem(new AssetLocation("game:sail")), n);

        public override void Initialize(ICoreAPI api, JsonObject properties)
        {
            base.Initialize(api, properties); AxisSign = new[] { 0, 1, 0 };
            if (ShipYard.Rests(api)) return;
            atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null;
            if (api.Side == EnumAppSide.Server) { others = api.ModLoader.GetModSystem<ModSystemWindTurbulence>(); Spread(); }
            Feel(0); Blockentity.RegisterGameTickListener(Feel, 500, api.World.Rand.Next(500));
            if (api is ICoreClientAPI capi) view = new MillHeadView(capi, this); else Blockentity.RegisterGameTickListener(Swing, 200);
        }

        // ------------------------------------------------------------ wind

        /// <summary>Which wind blows past it, seen from the deck it stands on. Aboard that is the wind less the ship's own way.</summary>
        void Feel(float dt)
        {
            Vec3d Air(Vec3d p) { var w = Api.World.BlockAccessor.GetWindSpeedAt(p); return new Vec3d(w.X * Stiff, 0, w.Z * Stiff); }
            if (atlas != null && atlas.TryFindAboard(Pos, out var ship, out var cell)) { var p = ship.LocalToWorld(new Vec3d(cell.X + .5, cell.Y + .5, cell.Z + .5)); felt = ship.DirectionToLocal(Air(p) - ship.VelocityAt(p)); }
            else felt = Air(Pos.ToVec3d().Add(.5, .5, .5));
            bool open = Api.World.BlockAccessor.GetLightLevel(Pos, EnumLightLevelType.OnlySunLight) >= 5 || Api.World.Config.GetString("undergroundWindmills", "false") == "true";
            if (!open) felt = new Vec3d();
            Meet();
            if (others == null || Sails == 0) return; Strike(); if (Sails == 0 || Api.World.Rand.NextDouble() > .05) return;
            bool was = crowded; crowded = others.GetNearestTurbulenceDistance(Pos) < Sails * 1.5f; if (was != crowded) Blockentity.MarkDirty(true);
        }

        /// <summary>What the turning sails strike tears them off, from the tips inward, until the rest goes round freely: a board, a tree, a cliff the ship drifts into, another ship.</summary>
        void Strike()
        {
            if (atlas == null || Wind < .03 && Math.Abs(Network?.Speed ?? 0) < .005) return; double reach = Sails + .4, ahead = MillHeadView.Ahead, x = Math.Cos(Yaw), z = Math.Sin(Yaw);
            double room = atlas.RoomToTurn(Pos, new Vec3d(.5 + ahead * x, .5, .5 + ahead * z), new Vec3d(x, 0, z), reach); if (room >= reach) return;
            int left = Math.Max(0, (int)Math.Floor(room - .45)); atlas.TearSails(Pos, Sails - left); Sails = left; if (left == 0) others.RemoveTurbulence(Pos); else Spread(); Blockentity.MarkDirty(true);
        }

        /// <summary>Only what comes from the front counts.</summary>
        void Meet() => Wind = Math.Max(0, -(felt.X * Math.Cos(Yaw) + felt.Z * Math.Sin(Yaw))) / Stiff;

        /// <summary>The vane swings it round: quicker the harder it blows and the more it stands across, slower with long sails. In a calm it stays where it is. Every game works it out for itself, so nothing has to be sent.</summary>
        internal void Swing(float dt)
        {
            double blow = Math.Sqrt(felt.X * felt.X + felt.Z * felt.Z); if (blow < .5) return;
            double off = Math.Atan2(-felt.Z, -felt.X) - Yaw; off -= Math.Round(off / GameMath.TWOPI) * GameMath.TWOPI;
            double push = Math.Abs(off) > GameMath.PIHALF ? Math.Sign(off) : Math.Sin(off), step = .1 * blow * push / (1 + .3 * Sails) * Math.Min(dt, .5);
            Yaw = (Yaw + (Math.Abs(step) > Math.Abs(off) ? off : step)) % GameMath.TWOPI; Meet();
        }

        // ------------------------------------------------------------ power

        public override float GetResistance() => .003f;
        /// <summary>As the game's own windmill: with all sails set it pulls hardest when it stands still, and nothing any more when it turns as fast as the wind can turn it.</summary>
        public override float GetTorque(long tick, float speed, out float resistance)
        {
            if (Api != null && ShipYard.Rests(Api)) { resistance = GetResistance(); return 0; }
            capable += (Math.Min(Fastest, Wind) - capable) * .05; float way = propagationDir == BlockFacing.DOWN ? 1 : -1, strong = Sails / 4f * (crowded ? .5f : 1); double fast = Math.Abs(speed), over = fast - capable;
            if (way * speed < 0) { resistance = (float)(GetResistance() * strong * Math.Min(.8, fast * 400)); return (float)capable * strong * way; }
            resistance = over > 0 ? (float)(GetResistance() * Math.Min(.2, over * over * 80)) : 0; return (float)Math.Max(0, -over) * strong * way;
        }

        // ------------------------------------------------------------ sails

        /// <summary>Is anything in the way of sails this long? They swing all around, so it takes a ball of free room. Only the mast right below may stand there.</summary>
        public bool Blocked(int sails)
        {
            var at = Pos.Copy(); var ba = Api.World.BlockAccessor; double r = sails + .9; int n = (int)Math.Ceiling(r);
            for (int y = -n; y <= n; y++) for (int x = -n; x <= n; x++) for (int z = -n; z <= n; z++)
            {
                if ((x == 0 && z == 0 && y <= 0) || x * x + y * y + z * z > r * r) continue;
                at.Set(Pos.X + x, Pos.Y + y, Pos.Z + z); var b = ba.GetBlock(at); if (b.Id == 0 || b is Vintagestory.GameContent.BlockSnowLayer) continue;
                if (b.GetCollisionBoxes(ba, at) is { Length: > 0 }) return true;
            }
            return false;
        }

        public bool AddSails(IPlayer by)
        {
            var slot = by?.InventoryManager?.ActiveHotbarSlot; if (Sails >= Longest || slot?.Itemstack == null || slot.StackSize < Arms || slot.Itemstack.Collectible.Code != new AssetLocation("game:sail")) return false;
            if (Blocked(Sails + 1)) { (Api as ICoreClientAPI)?.TriggerIngameError(this, "notenoughspace", Lang.Get("horizonshulls:millhead-noroom", Sails + 1)); return false; }
            if (by.WorldData.CurrentGameMode != EnumGameMode.Creative) { slot.TakeOut(Arms); slot.MarkDirty(); }
            Sails++; Spread(); Blockentity.MarkDirty(true); return true;
        }

        void Spread() { if (Sails > 0) others?.SetTurbulence(Pos, Sails * 1.5f); }
        void Strip() { if (Sails > 0 && Api.Side == EnumAppSide.Server) Api.World.SpawnItemEntity(Cloth(Sails * Arms), Pos.ToVec3d().Add(.5, .5, .5)); Sails = 0; others?.RemoveTurbulence(Pos); }

        public override void OnBlockBroken(IPlayer byPlayer = null) { Strip(); base.OnBlockBroken(byPlayer); }
        public override void OnBlockRemoved() { base.OnBlockRemoved(); others?.RemoveTurbulence(Pos); Gone(); }
        public override void OnBlockUnloaded() { base.OnBlockUnloaded(); others?.RemoveTurbulence(Pos); Gone(); }
        void Gone() { view?.Dispose(); view = null; }

        public override void ToTreeAttributes(ITreeAttribute tree) { base.ToTreeAttributes(tree); tree.SetInt("sails", Sails); tree.SetDouble("yaw", Yaw); tree.SetBool("crowded", crowded); }
        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
        {
            base.FromTreeAttributes(tree, world); Sails = tree.GetInt("sails"); crowded = tree.GetBool("crowded"); double yaw = tree.GetDouble("yaw");
            // Each game swings it by itself. Only when the two have come apart is it set right.
            if (view == null || Math.Abs(GameMath.AngleRadDistance((float)Yaw, (float)yaw)) > .5) Yaw = yaw;
        }

        // ------------------------------------------------------------ looks

        /// <summary>The game's own machinery drawing knows no part that swings, so this one is drawn by <see cref="MillHeadView"/>, and only its foot as a block.</summary>
        protected override CompositeShape GetShape() => null;
        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator) { base.OnTesselation(mesher, tesselator); return false; }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder sb)
        {
            base.GetBlockInfo(forPlayer, sb);
            sb.AppendLine(Lang.Get("Wind speed: {0}%", (int)(100 * Wind))); sb.AppendLine(Lang.Get("horizonshulls:millhead-turns", Math.Round(Turns), Sails, Longest)); if (crowded) sb.AppendLine(Lang.Get("horizonshulls:millhead-crowded"));
        }
    }

    /// <summary>Draws the cap, the vane and the sails, on land and aboard alike.</summary>
    sealed class MillHeadView : IRenderer
    {
        /// <summary>The sails turn this far in front of the axle.</summary>
        internal const float Ahead = .75f;
        static readonly EnumRenderStage[] stages = { EnumRenderStage.Opaque, EnumRenderStage.ShadowFar, EnumRenderStage.ShadowNear };
        readonly ICoreClientAPI capi; readonly MillHead head; readonly Matrixf model = new(), sun = new(); readonly BlockPos pos; MultiTextureMeshRef cap, sails; int shown = -1;

        public MillHeadView(ICoreClientAPI capi, MillHead head)
        {
            (this.capi, this.head, pos) = (capi, head, head.Pos.Copy()); cap = Load(Moving.Own("millhead-cap"));
            foreach (var s in stages) capi.Event.RegisterRenderer(this, s, "horizonshulls-millhead");
        }

        MultiTextureMeshRef Load(string shape) => Moving.Shape(capi, head.Blockentity.Block, shape) is { VerticesCount: > 0 } m ? capi.Render.UploadMultiTextureMesh(m) : null;
        public double RenderOrder => .5;
        public int RenderRange => 100;

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            if (cap == null) return;
            bool shadow = stage != EnumRenderStage.Opaque; if (!shadow) head.Swing(dt);
            if (shown != head.Sails) { shown = head.Sails; sails?.Dispose(); sails = Load("game:shapes/block/wood/mechanics/" + (shown == 0 ? "windmillrotor" : $"windmill-{shown}blade") + ".json"); }
            var render = capi.Render; var cam = capi.World.Player.Entity.CameraPos; float yaw = -(float)head.Yaw; IStandardShaderProgram prog = null;
            if (!shadow) { render.GlDisableCullFace(); render.GlToggleBlend(true); prog = render.PreparedStandardShader(pos.X, pos.InternalY, pos.Z); prog.ViewMatrix = render.CameraMatrixOriginf; prog.ProjectionMatrix = render.CurrentProjectionMatrix; }
            Matrixf At() => model.Identity().Translate(pos.X - cam.X, pos.InternalY - cam.Y, pos.Z - cam.Z).Translate(.5f, .5f, .5f).RotateY(yaw);
            void Draw(MultiTextureMeshRef mesh)
            {
                if (mesh == null) return;
                if (shadow) { render.CurrentActiveShader.UniformMatrix("mvpMatrix", sun.Set(render.CurrentProjectionMatrix).Mul(render.CurrentModelviewMatrix).Mul(model.Values).Values); render.RenderMultiTextureMesh(mesh, "tex2d"); }
                else { prog.ModelMatrix = model.Values; render.RenderMultiTextureMesh(mesh, "tex"); }
            }
            At().Translate(-.5f, -.5f, -.5f); Draw(cap);
            At().Translate(Ahead, 0, 0).RotateX(head.AngleRad).Translate(-.5f, -.5f, -.5f); Draw(sails);
            prog?.Stop();
        }

        public void Dispose()
        {
            foreach (var s in stages) capi.Event.UnregisterRenderer(this, s);
            cap?.Dispose(); sails?.Dispose(); cap = sails = null;
        }
    }
}
