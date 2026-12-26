using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsHarbour
{
    public sealed class Harbour : ModSystem
    {
        public const int PoolL = 90, HalfW = 24, Depth = 4;
        ICoreServerAPI sapi;
        public BlockPos O;                       // west end of the pool at ground level, on its centre line
        public int Surface => O.Y + Depth;       // the top layer of water
        bool ready;
        readonly List<Action> waiting = new();

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;
        public override double ExecuteOrder() => 0.9;
        bool Allowed => sapi.WorldManager.SaveGame?.WorldName?.StartsWith("atlas-ship-test") == true
            || System.IO.Path.GetFileName(sapi.WorldManager.CurrentWorldName ?? "").StartsWith("atlas-ship-test");

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Event.PlayerNowPlaying += p =>
            {
                sapi.Logger.Notification($"[harbour] {p.PlayerName.Length}-letter player in world '{sapi.WorldManager.SaveGame?.WorldName}', building: {Allowed}");
                if (!Allowed) return;
                bool first = p.GetModdata("hullsharbour") == null;
                Prepare(() =>
                {
                    var quay = new Vec3d(O.X - 1.5, Surface + 1.1, O.Z + 5);
                    p.SetSpawnPosition(new PlayerSpawnPos((int)Math.Floor(quay.X), (int)quay.Y, (int)Math.Floor(quay.Z)));
                    if (first) Bring(p, quay, 0);
                });
            };
        }

        /// <summary>The game picks its own spawn while a player joins and can undo a teleport, so keep at it until they stand on the quay.</summary>
        void Bring(IServerPlayer p, Vec3d quay, int tries)
        {
            if (tries > 20) { sapi.Logger.Warning($"[harbour] gave up bringing the player to the quay, they are at {p.Entity?.Pos.XYZ}"); return; }
            if (p.ConnectionState != EnumClientState.Playing || p.Entity == null) { sapi.Event.RegisterCallback(_ => Bring(p, quay, tries + 1), 1000); return; }
            if (p.Entity.Pos.DistanceTo(quay) < 4 && tries > 2) { p.SetModdata("hullsharbour", new byte[] { 1 }); sapi.Logger.Notification("[harbour] player stands on the quay"); return; }
            if (p.Entity.Pos.DistanceTo(quay) >= 4) p.Entity.TeleportToDouble(quay.X, quay.Y, quay.Z);
            sapi.Event.RegisterCallback(_ => Bring(p, quay, tries + 1), 1000);
        }

        public int Id(string code) => sapi.World.GetBlock(new AssetLocation(code))?.Id ?? throw new Exception("no block " + code);

        public void Prepare(Action then)
        {
            if (ready) { then(); return; }
            waiting.Add(then);
            if (waiting.Count > 1) return;
            var sp = sapi.World.DefaultSpawnPosition.AsBlockPos;
            sapi.WorldManager.LoadChunkColumnPriority((sp.X - 40) / 32, (sp.Z - 60) / 32, (sp.X + PoolL + 60) / 32, (sp.Z + 60) / 32, new ChunkLoadOptions
            {
                // Only where nobody plays: a test server. Land that is kept by force leaves its edges unfinished, and the game's loading thread then runs in circles for as long as the game is on.
                KeepLoaded = sapi.Server.IsDedicated,
                OnLoaded = () =>
                {
                    byte[] saved = sapi.WorldManager.SaveGame.GetData("hullsharbour.y");
                    int y = saved != null ? BitConverter.ToInt32(saved, 0) : sapi.World.BlockAccessor.GetTerrainMapheightAt(sp);
                    O = new BlockPos(sp.X + 10, y, sp.Z, 0);
                    if (saved == null)
                    {
                        Build();
                        Airship(new BlockPos(O.X + 11, Surface, O.Z, 0), roped: Ropes);
                        Boat(new BlockPos(O.X + 9, Surface, O.Z + 15, 0), 7);
                        Supplies();
                        sapi.WorldManager.SaveGame.StoreData("hullsharbour.y", BitConverter.GetBytes(y));
                    }
                    ready = true;
                    sapi.Logger.Notification($"[harbour] ready at {O}");
                    foreach (var a in waiting) a();
                    waiting.Clear();
                }
            });
        }

        /// <summary>The balloon hangs on real ropes when the rope mod is there.</summary>
        public bool Ropes => sapi.ModLoader.IsModEnabled("ropewerks");

        void Build()
        {
            var ba = sapi.World.BulkBlockAccessor;
            int rock = Id("game:rock-granite"), water = Id("game:water-still-7"), stone = Id("game:rock-granite"), soil = Id("game:soil-medium-normal");
            var p = new BlockPos(0);
            for (int x = -8; x <= PoolL + 34; x++)
                for (int z = -HalfW; z <= HalfW; z++)
                    for (int y = 0; y <= Depth + 8; y++)
                    {
                        p.Set(O.X + x, O.Y + y, O.Z + z);
                        bool pool = x > 0 && x < PoolL && Math.Abs(z) < HalfW;
                        bool quay = x <= 0, land = x >= PoolL;
                        int id = y == 0 ? rock
                            : pool ? 0
                            : y <= Depth ? (quay ? stone : land ? (y == Depth ? soil : rock) : rock)
                            : land && z < -4 && y <= Depth + 6 && x < PoolL + 4 ? rock      // a cliff on the northern half of the far shore
                            : 0;
                        ba.SetBlock(id, p);
                        if (pool && y > 0 && y <= Depth) ba.SetBlock(water, p, BlockLayersAccess.Fluid);
                    }
            for (int s = 1; s <= Depth; s++)
                for (int z = -3; z <= 3; z++) { p.Set(O.X - 8 - Depth - 1 + s, O.Y + s, O.Z + z); ba.SetBlock(stone, p); }
            // a jetty along the airship's side, one block of water between them
            int deck = Id("game:planks-aged-ud"), post = Id("game:log-placed-oak-ud");
            for (int x = 1; x <= 20; x++) for (int z = 4; z <= 5; z++)
            {
                p.Set(O.X + x, Surface, O.Z + z); ba.SetBlock(deck, p); ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                if (x % 6 == 0) for (int y = 1; y < Depth; y++) { p.Set(O.X + x, O.Y + y, O.Z + z); ba.SetBlock(post, p); }
            }
            // steps up to the height of the rail amidships, to get aboard without a jump out of the water
            for (int x = 10; x <= 14; x++) for (int z = 4; z <= 5; z++) { p.Set(O.X + x, Surface + 1, O.Z + z); ba.SetBlock(x is 10 or 14 ? Id("game:plankslab-aged-down-free") : deck, p); }
            ba.Commit();
        }

        /// <summary>A plank boat with a mast, two decks' worth of rail, a helm, a capstan, a sail and a chest. Bow to the east.</summary>
        public int Boat(BlockPos c, int half, bool parts = true)
        {
            var ba = sapi.World.BlockAccessor;
            int plank = Id("horizonshulls:planking-oak"), log = Id("game:log-placed-oak-ud"), n = 0;
            void Set(int x, int y, int z, int id) { var q = c.AddCopy(x, y, z); ba.SetBlock(id, q); ba.SetBlock(0, q, BlockLayersAccess.Fluid); n++; }
            int W(int x) => x >= half ? 0 : x >= half - 2 ? 1 : 2;
            for (int x = -half; x <= half; x++)
                for (int z = -W(x); z <= W(x); z++)
                {
                    Set(x, 0, z, plank);
                    bool rim = x == -half || Math.Abs(z) == W(x) || Math.Abs(z) > (x + 1 <= half ? W(x + 1) : -1);
                    if (rim && !(x == -half && z == 0)) Set(x, 1, z, plank);
                }
            for (int m = 1 - half / 3; m <= half - 4; m += 8)
            {
                for (int y = 1; y <= 6; y++) Set(m, y, 0, log);
                Set(m, 7, 0, Id("horizonshulls:sail-furled-east"));
            }
            if (parts)
            {
                Set(-half + 3, 1, 0, Id("horizonshulls:helm-east"));
                Set(half - 2, 1, 0, Id("horizonshulls:capstan"));
            }
            Set(-half + 1, 1, 1, Id("game:chest-east"));
            Fill(c.AddCopy(-half + 1, 1, 1), ("game:rope", 7));
            return n;
        }

        /// <summary>
        /// An airship, bow to the east: a planked hull with an engine, a shaft that climbs over the stern through gears to a propeller, a rudder behind it,
        /// and a balloon in a net above. grow makes the balloon bigger or smaller, turned builds everything a quarter turn clockwise (0 to 3).
        /// </summary>
        public int Airship(BlockPos c, double grow = 1, int turned = 0, bool roped = false)
        {
            // Laid up here before, or built twice: ropes of the last one would lead nowhere.
            var atlas = sapi.ObjectCache["atlasphysics.api"] as AtlasCore.Api.IAtlasPhysicsApi;
            var ba = sapi.World.BlockAccessor; int n = 0;
            BlockPos At(int x, int y, int z) { for (int i = 0; i < turned; i++) (x, z) = (-z, x); return c.AddCopy(x, y, z); }
            void Set(int x, int y, int z, string code)
            {
                var loc = new AssetLocation(code); if (turned > 0) loc = HorizonsHulls.Shafts.Turned(loc, turned) ?? (sapi.World.GetBlock(loc)?.GetRotatedBlockCode(turned * 90) ?? loc);
                var q = At(x, y, z); if (ba.GetBlock(q).Id == 0) n++;
                ba.SetBlock(Id(loc.ToString()), q); ba.SetBlock(0, q, BlockLayersAccess.Fluid);
            }
            string Plank(int x, int y, int z) => y == 0 ? "horizonshulls:plywood-kapok" : "horizonshulls:plywood-pine";          // a hull that weighs next to nothing and keeps the water out
            int W(int x) => x is < -7 or > 7 ? -1 : x == 7 ? 0 : x >= 5 || x == -7 ? 1 : 2;
            for (int x = -7; x <= 7; x++) for (int z = -W(x); z <= W(x); z++)
            {
                Set(x, 0, z, Plank(x, 0, z));
                if (Math.Abs(z) == W(x) || Math.Abs(z) > W(x + 1) || Math.Abs(z) > W(x - 1)) Set(x, 1, z, Plank(x, 1, z));
            }
            // engine, shaft over the stern, propeller, rudder
            Set(-3, 1, 0, "horizonshulls:engine-east");
            Set(-4, 1, 0, "game:angledgears-eu"); Set(-4, 2, 0, "game:woodenaxle-ud"); Set(-4, 3, 0, "game:woodenaxle-ud"); Set(-4, 4, 0, "game:angledgears-wd");
            // a frame of timber carries the shaft, and a boom under the propeller the rudder post
            foreach (var (x, y) in new[] { (-6, 1), (-6, 2), (-6, 3), (-8, 1), (-9, 1), (-9, 2), (-9, 3) }) Set(x, y, 0, "horizonshulls:timber-oak");
            for (int x = -5; x >= -7; x--) Set(x, 4, 0, "game:woodenaxle-we");
            Set(-8, 4, 0, "horizonshulls:propeller-east"); Set(-9, 4, 0, "horizonshulls:rudder-east");
            foreach (int x in new[] { -1, 0, 1 }) Set(x, 1, 0, "horizonshulls:burner"); Set(3, 1, 0, "horizonshulls:helm-east"); Set(3, 1, -1, "horizonshulls:instruments-east"); Set(4, 1, -1, "horizonshulls:steersman-east"); Set(6, 1, 0, "horizonshulls:capstan"); Set(-6, 1, 1, "game:chest-east");
            // the balloon: hollow, open under the burner
            const int under = 8; double half = 23 * grow, wide = 10.5 * grow, high = 10.5 * grow, mid = under + high - .35;
            bool In(int x, int y, int z) { double a = (x + 0.5 - BagMiddle) / half, b = (y + .5 - mid) / high, d = z / wide; return a * a + b * b + d * d < 1; }
            var cloth = new HashSet<(int, int, int)>(); int r = (int)(half + 3);
            for (int x = -r; x <= r; x++) for (int y = under - 1; y <= under + 2 * high + 2; y++) for (int z = -r; z <= r; z++)
                if (In(x, y, z) && !(In(x + 1, y, z) && In(x - 1, y, z) && In(x, y + 1, z) && In(x, y - 1, z) && In(x, y, z + 1) && In(x, y, z - 1)) && !(x * x + z * z <= 5 && y < mid - 1)) cloth.Add((x, y, z));
            foreach (var (x, y, z) in cloth)
            {
                double a = Math.Abs(x + .5 - BagMiddle) / half;
                Set(x, y, z, "horizonshulls:balloon-" + (a > .72 ? "red" : Math.Abs(y + .5 - mid) < .6 ? "red" : "plain"));
            }
            if (roped)
            {
                // Eight stays in a zigzag along each side, from the rail to the lowest cloth above: like that the balloon can neither slide forward nor aft.
                foreach (int z in new[] { -2, 2 }) foreach (var (hull, bag) in new[] { (-5, -7), (-5, -3), (-1, -4), (-1, 2), (3, 0), (3, 5) })
                {
                    int y = 2; while (y < 24 && !cloth.Contains((bag, y, z))) y++;
                    if (y == 24) continue;
                    BlockPos low = At(hull, 1, z), top = At(bag, y, z); Vec3d a = low.ToVec3d().Add(.5, 1.03, .5), b = top.ToVec3d().Add(.5, -.03, .5);
                    atlas.AddRope(new AtlasCore.Api.RopeSpec { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = 4 * 9810, KgPerBlock = .35, Straight = true }, AtlasCore.Api.RopeEnd.ToWorld(a, low), AtlasCore.Api.RopeEnd.ToWorld(b, top), a.DistanceTo(b), a.DistanceTo(b), new[] { a, b });
                }
            }
            else foreach (int x in new[] { -5, -1, 3 }) foreach (int z in new[] { -2, 2 })
                for (int y = 2; y < 20 && !cloth.Contains((x, y, z)); y++) Set(x, y, z, "horizonshulls:rigging");
            Fill(At(-6, 1, 1), ("game:rope", 7));
            return n;
        }
        /// <summary>Where the balloon has to hang so that its lift is right above the weight of the hull.</summary>
        public const double BagMiddle = -1;

        public void Fill(BlockPos at, params (string Code, int Count)[] items)
        {
            if (sapi.World.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return;
            int slot = 0;
            foreach (var (code, count) in items)
            {
                var loc = new AssetLocation(code);
                CollectibleObject c = (CollectibleObject)sapi.World.GetItem(loc) ?? sapi.World.GetBlock(loc);
                if (c == null || c.Id == 0 || slot >= box.Inventory.Count) continue;
                box.Inventory[slot].Itemstack = new ItemStack(c, count);
                box.Inventory[slot++].MarkDirty();
            }
            sapi.World.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
        }

        void Supplies()
        {
            var at = new BlockPos(O.X - 3, Surface + 1, O.Z + 4, 0);
            sapi.World.BlockAccessor.SetBlock(Id("game:chest-west"), at);
            Fill(at, ("horizonshulls:helm-north", 4), ("horizonshulls:capstan", 4), ("horizonshulls:burner", 4), ("horizonshulls:engine-north", 4), ("horizonshulls:propeller-north", 4), ("horizonshulls:rudder-north", 4), ("game:woodenaxle-ud", 16), ("game:angledgears-s", 16),
                ("horizonshulls:balloon-plain", 64), ("horizonshulls:balloon-plain", 64), ("horizonshulls:balloon-red", 64), ("horizonshulls:planking-oak", 64), ("horizonshulls:planking-walnut", 64), ("horizonshulls:rigging", 64), ("game:log-placed-oak-ud", 64), ("horizonshulls:sail-furled-north", 8));
            at = at.AddCopy(0, 0, 1); sapi.World.BlockAccessor.SetBlock(Id("game:chest-west"), at);
            Fill(at, ("horizonshulls:steersman-north", 4), ("horizonshulls:instruments-north", 4), ("horizonshulls:timber-oak", 64), ("horizonshulls:balloon-plain", 64), ("horizonshulls:balloon-red", 64), ("game:rope", 32));
            if (!Ropes) return;
            at = at.AddCopy(0, 0, 1); sapi.World.BlockAccessor.SetBlock(Id("game:chest-west"), at); if (sapi.World.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return;
            int slot = 0; foreach (var (code, blocks) in new[] { ("coil-flax", 40), ("coil-flax", 40), ("coil-flax", 20), ("coil-flax", 20), ("ladder-flax", 30), ("ladder-reed", 12), ("coil-reed", 30), ("coil-leather", 30), ("coil-iron", 30), ("coil-steel", 30) })
                if (sapi.World.GetItem(new AssetLocation("ropewerks", code)) is { } item && slot < box.Inventory.Count) { var s = new ItemStack(item); s.Attributes.SetDouble("blocks", blocks); box.Inventory[slot].Itemstack = s; box.Inventory[slot++].MarkDirty(); }
        }
    }
}
