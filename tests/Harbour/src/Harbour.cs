using System;
using System.Collections.Generic;
using System.Linq;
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
        bool ready; IServerPlayer guest;
        readonly List<Action> waiting = new();

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;
        public override double ExecuteOrder() => 0.9;
        /// <summary>In test worlds, and in a flat creative world that somebody named Harbour. Every other world stays as it is.</summary>
        bool Allowed => new[] { sapi.WorldManager.SaveGame?.WorldName, System.IO.Path.GetFileName(sapi.WorldManager.CurrentWorldName ?? "") }.Any(n => n != null && (n.StartsWith("atlas-ship-test")
            || sapi.WorldManager.SaveGame?.PlayStyle == "creativebuilding" && (n.StartsWith("harbour", StringComparison.OrdinalIgnoreCase) || n.StartsWith("harbor", StringComparison.OrdinalIgnoreCase))));

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Event.PlayerNowPlaying += p =>
            {
                sapi.Logger.Notification($"[harbour] {p.PlayerName.Length}-letter player in world '{sapi.WorldManager.SaveGame?.WorldName}', building: {Allowed}");
                if (!Allowed) return;
                bool first = p.GetModdata("hullsharbour") == null;
                guest = p; Prepare(() =>
                {
                    var quay = new Vec3d(O.X - 1.5, Surface + 1.1, O.Z + 5);
                    p.SetSpawnPosition(new PlayerSpawnPos((int)Math.Floor(quay.X), (int)quay.Y, (int)Math.Floor(quay.Z)));
                    if (first) Bring(p, quay, 0);
                });
            };
        }

        /// <summary>The game picks its own spawn while a player joins and can undo a teleport, so keep at it until they have stood on the quay for three seconds. A slow computer needs minutes until its player is in the world.</summary>
        void Bring(IServerPlayer p, Vec3d quay, int tries, int stood = 0)
        {
            if (p.ConnectionState == EnumClientState.Offline) return;
            if (tries > 600) { sapi.Logger.Warning($"[harbour] gave up bringing the player to the quay, they are at {p.Entity?.Pos.XYZ}"); return; }
            if (p.ConnectionState == EnumClientState.Playing && p.Entity is { } e)
            {
                stood = e.Pos.DistanceTo(quay) < 4 ? stood + 1 : 0;
                if (stood >= 3) { p.SetModdata("hullsharbour", new byte[] { 1 }); sapi.Logger.Notification($"[harbour] player stands on the quay, after {tries} s"); return; }
                // One at a time: a new teleport before the player's game has answered makes the last one void.
                if (stood == 0 && tries % (e.Teleporting ? 15 : 3) == 0) e.TeleportToDouble(quay.X, quay.Y, quay.Z);
            }
            sapi.Event.RegisterCallback(_ => Bring(p, quay, tries + 1, stood), 1000);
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
                        Airship(new BlockPos(O.X + 11, Surface, O.Z, 0), 1.12, roped: Ropes);        // some worlds have 45 degrees in the shade: with this balloon she lifts a third more than she weighs even there
                        Boat(new BlockPos(O.X + 9, Surface, O.Z + 15, 0), 7);
                        Supplies(); if (Ropes && guest != null) Gate(new BlockPos(O.X + 10, Surface + 3, O.Z - 21, 0), guest);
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
        public static double BagMiddle = -1;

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

        /// <summary>
        /// A drawbridge that works: a gate over a gap, a deck on hinge beams with a tail of iron behind them, a winch on top of the gate and a windmill on the winch. A ladder leads up to it.
        /// f is the northern one of the four hinge beams. The deck reaches seven blocks to the east.
        /// </summary>
        public void Gate(BlockPos f, IServerPlayer by)
        {
            var atlas = sapi.ObjectCache["atlasphysics.api"] as AtlasCore.Api.IAtlasPhysicsApi; var ba = sapi.World.BlockAccessor; BlockPos At(int i, int j, int k) => f.AddCopy(i, j, k);
            void Set(int i, int j, int k, string code) { ba.SetBlock(code == null ? 0 : Id(code), At(i, j, k)); if (code != null) ba.SetBlock(0, At(i, j, k), BlockLayersAccess.Fluid); }
            const string Wall = "game:stonebricks-granite", Boards = "game:planks-walnut-ud", Iron = "game:metalblock-new-plain-iron";
            for (int i = -7; i <= 13; i++) for (int k = -2; k <= 5; k++) for (int j = -3; j <= 8; j++)
            {
                bool wide = k is < 0 or > 3, solid = i <= -1 ? j <= 0 || i == -1 && (wide || j >= 5) : i == 7 ? j <= -1 : i >= 8 && j <= 0;
                if (!wide && i is -1 or -2 && j is <= 0 and >= -2) solid = false;            // the tail swings down in here
                if (solid) Set(i, j, k, Wall); else if (j >= 0 && i <= 0) Set(i, j, k, null);
            }
            // half steps up from the quay
            for (int s = 1; s <= 6; s++) for (int k = 0; k <= 3; k++) { for (int j = -3; j < -3 + s / 2; j++) Set(-14 + s, j + 1, k, Wall); if (s % 2 == 1) Set(-14 + s, -3 + s / 2 + 1, k, "game:plankslab-aged-down-free"); }
            foreach (int k in new[] { -1, 4 }) Set(0, 0, k, Wall);
            for (int k = 0; k < 4; k++) { Set(0, 0, k, "ropewerks:hinge-east"); Set(-1, 0, k, Boards); Set(-2, 0, k, Iron); for (int i = 1; i <= 7; i++) Set(i, 0, k, Boards); }
            // the way up, and a floor to stand on beside the winch
            for (int i = -4; i <= -2; i++) for (int k = 0; k <= 3; k++) Set(i, 8, k, "game:planks-aged-ud"); for (int j = 1; j <= 8; j++) Set(-2, j, 5, "game:ladder-wood-oak-east"); for (int k = 4; k <= 6; k++) for (int i = -4; i <= -2; i++) if (i < -2 || k != 5) Set(i, 8, k, "game:planks-aged-ud");
            for (int j = -3; j <= 7; j++) foreach (int k in new[] { 4, 6 }) Set(-2, j, k, Wall);          // a wall on both sides of the ladder, or whoever climbs it at an angle slides off
            for (int k = 3; k <= 5; k++) Set(-1, 9, k, Wall);           // battlements: nobody walks over the edge at the top of the ladder
            var w = At(-1, 9, 1); Set(-1, 9, 1, "ropewerks:winch-east"); var knot = At(7, 0, 1); Vec3d a = knot.ToVec3d().Add(.5, 1.04, .5), b = w.ToVec3d().Add(.88, .56, .5);
            var chain = atlas.AddRope(new AtlasCore.Api.RopeSpec { Kind = "ropewerks:coil-iron", Texture = "ropewerks:rope/iron", Breaks = 10 * 9810, KgPerBlock = 2.4, Thickness = .09, Chain = true, Stretch = .02 }, AtlasCore.Api.RopeEnd.ToWorld(a, knot), AtlasCore.Api.RopeEnd.ToWorld(b, w), a.DistanceTo(b) + .3, 20, new[] { a, b }); if (chain != null) chain.Note = "winch";
            // the windmill, its sails already on, clear of the gate
            Set(-1, 9, -5, "game:windmillrotor-wood-north"); for (int k = -4; k <= 0; k++) Set(-1, 9, k, "game:woodenaxle-ns"); sapi.Event.RegisterCallback(_ =>
            {
                foreach (int k in new[] { -4, -3, -2, -1, 0, 1 }) if (ba.GetBlock(At(-1, 9, k)) is Vintagestory.GameContent.Mechanics.BlockMPBase m) foreach (var face in new[] { BlockFacing.NORTH, BlockFacing.SOUTH }) if (k < 1 || face == BlockFacing.NORTH) m.tryConnect(sapi.World, by, At(-1, 9, k), face);
                if (ba.GetBlockEntity(At(-1, 9, -5)) is { } mill) { foreach (var part in mill.Behaviors) for (var t = part.GetType(); t != null; t = t.BaseType) if (t.GetField("sailLength", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly) is { } sails) sails.SetValue(part, 4); mill.MarkDirty(true); }
            }, 500);
        }

        void Supplies()
        {
            var at = new BlockPos(O.X - 3, Surface + 1, O.Z + 4, 0);
            sapi.World.BlockAccessor.SetBlock(Id("game:chest-west"), at);
            Fill(at, ("horizonshulls:helm-north", 4), ("horizonshulls:capstan", 4), ("horizonshulls:burner", 4), ("horizonshulls:engine-north", 4), ("horizonshulls:propeller-north", 4), ("horizonshulls:rudder-north", 4), ("game:woodenaxle-ud", 16), ("game:angledgears-s", 16),
                ("horizonshulls:balloon-plain", 64), ("horizonshulls:balloon-plain", 64), ("horizonshulls:balloon-red", 64), ("horizonshulls:planking-oak", 64), ("horizonshulls:planking-walnut", 64), ("horizonshulls:rigging", 64), ("game:log-placed-oak-ud", 64), ("horizonshulls:sail-furled-north", 8));
            at = at.AddCopy(0, 0, 1); sapi.World.BlockAccessor.SetBlock(Id("game:chest-west"), at);
            Fill(at, ("horizonshulls:steersman-north", 4), ("horizonshulls:instruments-north", 4), ("horizonshulls:timber-oak", 64), ("horizonshulls:balloon-plain", 64), ("horizonshulls:balloon-red", 64), ("game:rope", 32), ("horizonshulls:adze-iron", 1), ("ropewerks:winch-north", 4), ("ropewerks:hinge-north", 32), ("game:windmillrotor-wood-north", 2));
            if (!Ropes) return;
            at = at.AddCopy(0, 0, 1); sapi.World.BlockAccessor.SetBlock(Id("game:chest-west"), at); if (sapi.World.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return;
            int slot = 0; foreach (var (code, blocks) in new[] { ("coil-flax", 40), ("coil-flax", 40), ("coil-flax", 20), ("coil-flax", 20), ("ladder-flax", 30), ("ladder-reed", 12), ("coil-reed", 30), ("coil-leather", 30), ("coil-iron", 30), ("coil-steel", 30) })
                if (sapi.World.GetItem(new AssetLocation("ropewerks", code)) is { } item && slot < box.Inventory.Count) { var s = new ItemStack(item); s.Attributes.SetDouble("blocks", blocks); box.Inventory[slot].Itemstack = s; box.Inventory[slot++].MarkDirty(); }
        }
    }
}
