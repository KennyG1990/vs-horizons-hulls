using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// The sets for the tutorial, tools/tutorial/script.md. They stand in a clearing in the open country, not in the harbour. Where the camera flies it is a crane as in the trailer.
    /// Where somebody does something by hand, the picture is what that player sees, and what they do is in <see cref="Hands"/>.
    /// </summary>
    public sealed partial class Robot
    {
        /// <summary>Where the ship of the tutorial is built: the block under its middle burner, at the height of its bottom.</summary>
        internal static BlockPos Site, Turnip, Trunk; internal static Guid Lessoned; List<(BlockPos At, string Code)> plan;

        IEnumerable<double> Clearing()
        {
            if (Site != null) yield break; var ba = sapi.World.BlockAccessor; int bx = h.O.X + over[0], bz = h.O.Z + over[1]; bool here = false; sapi.WorldManager.LoadChunkColumnPriority((bx >> 5) - 5, (bz >> 5) - 5, (bx >> 5) + 5, (bz >> 5) + 5, new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => here = true }); for (double t = 0; !here && t < 120; t += .1) yield return .1;
            // The most level dry piece of land within a hundred blocks.
            int High(int x, int z) => ba.GetTerrainMapheightAt(new BlockPos(x, 0, z, 0)); (int X, int Z, double Bad) best = (bx, bz, 1e9); for (int x = bx - 96; x <= bx + 96; x += 8) for (int z = bz - 96; z <= bz + 96; z += 8)
            {
                int lo = 999, hi = 0, wet = 0; for (int i = -24; i <= 24; i += 6) for (int k = -20; k <= 20; k += 5) { int y = High(x + i, z + k); lo = Math.Min(lo, y); hi = Math.Max(hi, y); if (ba.GetBlock(new BlockPos(x + i, y + 1, z + k, 0), BlockLayersAccess.Fluid).IsLiquid() || ba.GetBlock(new BlockPos(x + i, y, z + k, 0), BlockLayersAccess.Fluid).IsLiquid()) wet++; }
                int owned = 0; for (int i = -32; i <= 32; i += 16) for (int k = -32; k <= 32; k += 16) if (sapi.World.Claims.Get(new BlockPos(x + i, High(x + i, z + k) + 1, z + k, 0)) is { Length: > 0 }) owned++; double bad = hi - lo + wet * 3 + owned * 40 + (lo <= sapi.World.SeaLevel ? 50 : 0) + (Math.Abs(x - bx) + Math.Abs(z - bz)) * .01; if (bad < best.Bad) best = (x, z, bad);
            }
            int floor = High(best.X, best.Z); Site = new BlockPos(best.X, floor + 1, best.Z, 0); Log($"film: the clearing is at {best.X - h.O.X},{best.Z - h.O.Z} from the harbour, {floor - sapi.World.SeaLevel} over the sea, uneven by {best.Bad:0.0}"); int soil = Like("game:soil-medium-normal"); var bulk = sapi.World.GetBlockAccessorBulkUpdate(true, true); var p = new BlockPos(0);
            for (int x = -46; x <= 52; x++) for (int z = -34; z <= 66; z++) { double far = Math.Max(Math.Abs(x) / 26.0, Math.Abs(z) / 18.0); bool level = far <= 1; int top = High(best.X + x, best.Z + z); if (level) for (int y = Math.Min(top, floor) - 1; y <= floor; y++) { p.Set(best.X + x, y, best.Z + z); if (y > top || y == floor || !ba.GetBlock(p).SideSolid[BlockFacing.UP.Index]) bulk.SetBlock(soil, p); } for (int y = (level ? floor : top) + 1; y <= floor + 48; y++) { p.Set(best.X + x, y, best.Z + z); if (ba.GetBlock(p).Id != 0) bulk.SetBlock(0, p); } if (level) for (int y = floor + 1; y <= floor + 3; y++) { p.Set(best.X + x, y, best.Z + z); bulk.SetBlock(0, p, BlockLayersAccess.Fluid); } }
            bulk.Commit(); yield return 2; int grass = 0; var rnd = new Random(3); foreach (var q in Enumerable.Range(0, 700)) { p.Set(best.X + rnd.Next(-37, 38), 0, best.Z + rnd.Next(-29, 30)); p.Y = High(p.X, p.Z) + 1; if (ba.GetBlock(p).Id == 0) { ba.SetBlock(Like(new[] { "game:tallgrass-short-free", "game:tallgrass-medium-free", "game:tallgrass-mediumshort-free" }[rnd.Next(3)]), p); grass++; } } yield return 1;
        }
        void Mow(int rx = 12, int rz = 6) { var ba = sapi.World.BlockAccessor; for (int x = -rx; x <= rx; x++) for (int z = -rz; z <= rz; z++) for (int y = 0; y < 3; y++) { var q = Site.AddCopy(x, y, z); var b = ba.GetBlock(q); if (b.Id != 0 && (b.Code.Path.StartsWith("tallgrass") || b.Code.Path.StartsWith("crop"))) ba.SetBlock(0, q); } }
        void Sweep() { foreach (var e in sapi.World.LoadedEntities.Values.OfType<EntityItem>().Where(e => e.Pos.DistanceTo(Site.ToVec3d()) < 80).ToList()) e.Die(EnumDespawnReason.Removed); var ba = sapi.World.GetBlockAccessorBulkUpdate(true, true); var see = sapi.World.BlockAccessor; for (int x = -32; x <= 32; x++) for (int z = -20; z <= 20; z++) for (int y = 0; y <= 46; y++) { var q = Site.AddCopy(x, y, z); var b = see.GetBlock(q); if (b.Id != 0 && !b.Code.Path.StartsWith("tallgrass")) ba.SetBlock(0, q); } ba.Commit(); }
        /// <summary>The ship on dry land, with a ring on her burner in place of the balloon, or with nothing there.</summary>
        BlockPos Dry(bool ring)
        {
            Sweep(); Mow(); var ba = sapi.World.BlockAccessor; h.Airship(Site); for (int x = -30; x <= 30; x++) for (int y = 1; y <= 40; y++) for (int z = -16; z <= 16; z++) { var q = Site.AddCopy(x, y, z); if (ba.GetBlock(q) is BlockBalloonCloth or BlockRigging) ba.SetBlock(0, q); } var at = Site.AddCopy(0, 2, 0); if (ring) ba.SetBlock(h.Id("horizonshulls:mouth"), at); return at;
        }
        MouthEntity Sewn(BlockPos at) { var m = sapi.World.BlockAccessor.GetBlockEntity(at) as MouthEntity; m.Sew("red", 260); m.Sew("plain", 620); m.Sew("red", 120); m.Sew("plain", 1075); typeof(MouthEntity).GetProperty("Stretched").SetValue(m, true); typeof(MouthEntity).GetMethod("Changed", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(m, null); return m; }
        void Full(BlockPos at) { var m = sapi.World.BlockAccessor.GetBlockEntity(at) as MouthEntity; m.Fill(null); var tick = typeof(MouthEntity).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Instance); for (int i = 0; i < 400 && m.State == MouthState.Filling; i++) tick.Invoke(m, new object[] { .25f }); }
        IServerPlayer Me0 => (IServerPlayer)sapi.World.AllOnlinePlayers[0];
        void Give(params (string Code, int N, double Blocks)[] things) { var p = Me0; p.WorldData.CurrentGameMode = EnumGameMode.Survival; p.WorldData.FreeMove = p.WorldData.NoClip = false; p.BroadcastPlayerData(); var bar = p.InventoryManager.GetHotbarInventory(); for (int i = 0; i < 10; i++) { bar[i].Itemstack = null; if (i < things.Length && things[i].Code != null) { var loc = new AssetLocation(things[i].Code); CollectibleObject c = (CollectibleObject)sapi.World.GetItem(loc) ?? sapi.World.GetBlock(loc) ?? (CollectibleObject)sapi.World.Items.FirstOrDefault(q => q.Code?.ToString().StartsWith(things[i].Code) == true); if (c == null) Log($"FAIL nothing like {things[i].Code}"); else { bar[i].Itemstack = new ItemStack(c, things[i].N); if (things[i].Blocks > 0) bar[i].Itemstack.Attributes.SetDouble("blocks", things[i].Blocks); } } bar[i].MarkDirty(); } }
        IEnumerable<double> To(Vec3d at) { for (int i = 0; i < 6; i++) { Me0.Entity.TeleportToDouble(at.X, at.Y, at.Z); yield return .8; if (Me0.Entity.Pos.DistanceTo(at) < 2) break; } }
        /// <summary>Everything stands. The player acts, and says when it is over.</summary>
        IEnumerable<double> Acts(string name, double most) { (flight, takes) = (null, most); acted = false; set = name; double t = 0; while (!action && t < 60) { yield return .02; t += .02; } for (t = 0; !acted && t < most; t += .1) yield return .1; }
        internal static volatile bool acted;

        IEnumerable<double> LessonScene(string name)
        {
            foreach (var w in Clearing()) yield return w; var ba = sapi.World.BlockAccessor; Vec3d At(double x, double y, double z) => new(Site.X + .5 + x, Site.Y + y, Site.Z + .5 + z); if (name is not ("l-flax" or "l-parts")) Sweep();
            switch (name)
            {
                case "l-flax":
                {
                    Sweep(); Mow(8, 7); int farm = Like("game:farmland-moist-medium"); for (int x = -5; x <= 5; x++) for (int z = -4; z <= 4; z++) ba.SetBlock(farm, Site.AddCopy(x, -1, z)); void Grown(int s) { int id = Like("game:crop-flax-" + s); var b = sapi.World.GetBlockAccessorBulkUpdate(true, true); for (int x = -5; x <= 5; x++) for (int z = -4; z <= 4; z++) b.SetBlock(id, Site.AddCopy(x, 0, z)); b.Commit(); }
                    Grown(1); yield return 1; foreach (var w in Ready(name, 9, (t, _) => (Mix(At(7.5, 1.5, 7), At(5.8, 1.9, 6.2), t / 9), At(-1, .4, -1)), 58)) yield return w; for (int s = 2; s <= 9; s++) { yield return .8; Grown(s); } yield return 4; for (int x = -5; x <= 5; x++) for (int z = -4; z <= 4; z++) { ba.SetBlock(0, Site.AddCopy(x, 0, z)); ba.SetBlock(Like("game:soil-medium-normal"), Site.AddCopy(x, -1, z)); } yield break;
                }
                case "l-chop":
                {
                    Mow(8, 7); Trunk = Site.AddCopy(0, 0, 0); int log = Like("game:log-grown-oak-ud"), leaf = Like("game:leaves-grown-oak"); for (int y = 0; y < 8; y++) ba.SetBlock(log, Trunk.AddCopy(0, y, 0)); for (int y = 5; y <= 10; y++) { double r = 3.4 - Math.Abs(y - 7) * .6; for (int x = -3; x <= 3; x++) for (int z = -3; z <= 3; z++) if (x * x + z * z <= r * r && ba.GetBlock(Trunk.AddCopy(x, y, z)).Id == 0) ba.SetBlock(leaf, Trunk.AddCopy(x, y, z)); } Give(("game:axe-felling-copper", 1, 0)); foreach (var w in To(At(1.2, .1, 1.9))) yield return w; foreach (var w in Acts(name, 25)) yield return w; yield return 1; yield break;
                }
                case "l-parts":
                {
                    Sweep(); Mow(16, 5); var row = new[] { "horizonshulls:planking-oak", "horizonshulls:plywood-kapok", "horizonshulls:helm-south", "horizonshulls:capstan", "horizonshulls:rudder-east", "horizonshulls:burner", "horizonshulls:mouth", "horizonshulls:engine-south", "horizonshulls:propeller-south", "horizonshulls:instruments-south" }; for (int i = 0; i < row.Length; i++) { ba.SetBlock(Like("game:planks-aged-ud"), Site.AddCopy(i * 3 - 13, 0, 0)); ba.SetBlock(h.Id(row[i]), Site.AddCopy(i * 3 - 13, 1, 0)); }
                    foreach (var w in Ready(name, 47, (t, _) => { double u = Math.Clamp(t / 4.6, 0, 9.999), k = Math.Floor(u), e = Ease(Math.Clamp((u - k - .72) / .28, 0, 1)); double x = -13 + 3 * Math.Min(9, k + e); return (At(x - .35, 2.5, 3.0), At(x + .55, 1.6, 0)); }, 52)) yield return w; yield return 49; yield break;
                }
                case "l-hull":
                {
                    var at = Dry(true); plan = new(); for (int y = 0; y <= 6; y++) for (int x = -12; x <= 10; x++) for (int z = -3; z <= 3; z++) { var q = Site.AddCopy(x, y, z); var b = ba.GetBlock(q); if (b.Id != 0 && b.Code.Domain is "horizonshulls" or "game" && !b.Code.Path.StartsWith("tallgrass")) plan.Add((q, b.Code.ToString())); }
                    int Rank(string c) => c.Contains("plywood") ? 0 : c.Contains("timber") ? 2 : c.Contains("capstan") ? 3 : c.Contains("helm") || c.Contains("instruments") || c.Contains("steersman") ? 4 : c.Contains("engine") ? 5 : c.Contains("gears") || c.Contains("axle") ? 6 : c.Contains("propeller") || c.Contains("rudder") ? 7 : c.Contains("burner") ? 8 : c.Contains("mouth") ? 9 : 5; plan = plan.OrderBy(q => Rank(q.Code)).ThenBy(q => q.At.Y).ThenBy(q => q.At.X).ThenBy(q => q.At.Z).ToList(); Sweep(); yield return 1; Log($"film: {plan.Count} blocks for the hull");
                    foreach (var w in Ready(name, 26, (t, _) => (Round(At(-1, 1, 0), 62 - t * 2.2, 17 - t * .12, 7.5), At(-1, 1.2, 0)), 60)) yield return w; yield return .8; foreach (var (q, code) in plan) { ba.SetBlock(h.Id(code), q); yield return Rank(code) == 0 ? .09 : .42; } yield return 6; yield break;
                }
                case "l-ring":
                {
                    Dry(false); Give(("horizonshulls:mouth", 1, 0), ("horizonshulls:balloon-red", 64, 0), ("horizonshulls:balloon-plain", 64, 0), ("horizonshulls:balloon-plain", 64, 0), ("horizonshulls:balloon-red", 64, 0), ("horizonshulls:balloon-plain", 64, 0), ("horizonshulls:balloon-plain", 64, 0), ("horizonshulls:balloon-plain", 64, 0)); foreach (var w in To(At(2, 1.1, 1.2))) yield return w; foreach (var w in Acts(name, 45)) yield return w; yield break;
                }
                case "l-fill":
                {
                    var at = Dry(true); var m = Sewn(at); yield return 6; double sec = m.Takes; foreach (var w in Ready(name, sec + 9, (t, _) => { double k = Ease(t / (sec * .75)); return (Round(At(-1, 0, 0), 48 + t * .35, 19 + 34 * k, 5 + 4 * k), At(-1, 1.5 + 11 * k, 0)); }, 66)) yield return w; yield return 1.5; m.Fill(null); yield return sec + 10; yield break;
                }
                case "l-launch":
                {
                    var at = Dry(true); Sewn(at); Full(at); yield return 3; Give(); foreach (var w in To(At(4.4, 1.1, 1))) yield return w; bool warm = false; foreach (var w in Acts(name, 80)) { if (!warm && atlas.GetAllBodies().Select(b => yard.Get(b.Id)).FirstOrDefault(q => q != null) is { } ship) { warm = true; foreach (var g in ship.Bags) g.AddHeat((ship.Mass * .93 * g.Volume / ship.Bags.Sum(q => q.Volume) - g.LiftKg) / Math.Max(.1, g.LiftPerDegreeKg) * g.JoulesPerDegree); Log($"film: warmed to {ship.Celsius:0}"); } yield return w; } yield break;
                }
                case "l-liftoff":
                {
                    var at = Dry(true); Sewn(at); Full(at); yield return 3; yard.CastOff(null, Site.AddCopy(6, 1, 0), out var s); s.RaiseAnchor(); s.Climb = 1; for (int i = 0; i < 900 && s.Height(ba) < .15; i++) Run(.2); var from = s.Body.Position.Clone(); foreach (var w in Ready(name, 16, (t, now) => { var b = now(s.Body).Position; return (Round(new Vec3d(from.X, Site.Y, from.Z), 122 - t * 2, 40, 2.2 + t * .5), Mix(from.AddCopy(0, 4, 0), b, .85)); }, 70)) yield return w; for (double t = 0; t < 17; t += .1) { s.Climb = 1; yield return .1; } yield break;
                }
                case "l-forces":
                {
                    var s = Aloft(0, 34, 0, .8); s.Man.Hold(Holds.Height); foreach (var w in Ready(name, 18, (t, now) => { var b = now(s.Body); var c = b.Position; return (c.AddCopy(-2, 3, 58), c.AddCopy(-2, 3, 0)); }, 50)) yield return w; yield return 19; yield break;
                }
                case "l-six":
                {
                    var s = Aloft(0, 46, 0, .1); /* much higher, and the warm layer at the top of the world lets no balloon float */ s.Climb = 0; var b = s.Body; var hp = Cell(s, "helm"); Give(); foreach (var w in To(b.LocalToWorld(new Vec3d(hp.X - .6, hp.Y + .1, hp.Z + .5)))) yield return w; if (s.Helmsman == null) yard.Use(Me0, s, hp, false); Lessoned = b.Id; Blow(_ => new Vec3d(3.5, 0, 2)); foreach (var w in Acts(name, 150)) yield return w; yield break;
                }
                case "l-errand":
                {
                    Mow(20, 12); Turnip = Site.AddCopy(-1, 0, 8); ba.SetBlock(Like("game:farmland-moist-medium"), Turnip.DownCopy()); ba.SetBlock(Like("game:crop-turnip-5"), Turnip); var s = Flyer(Site.X - h.O.X, Site.Y, Site.Z - h.O.Z, 1.12, cold: true); Hot(s, 1); s.Climb = 1; for (int i = 0; i < 400 && s.Height(ba) < 10.5; i++) Run(.2); s.Climb = 0; Run(30); { double down = s.Height(ba) - 11; var p = s.Body.Position; Place(s.Body, new Vec3d(Site.X + .5, p.Y - down, Site.Z + .5)); s.Body.LinearVelocity = new Vec3d(); s.Climb = -1; Run(.05); s.Climb = 0; Run(3); s.Man.Hold(Holds.Place); Run(15); } var b = s.Body; var hp = Cell(s, "helm"); Lessoned = b.Id; Give(("ropewerks:ladder-flax", 1, Math.Ceiling(s.Height(ba)) + 4)); Blow(_ => new Vec3d(1, 0, .3)); Log($"film: hangs {s.Height(ba):0.0} over the clearing, turnip {b.WorldToLocal(Turnip.ToVec3d())} from her");
                    foreach (var w in To(b.LocalToWorld(new Vec3d(hp.X + 1.6, hp.Y + .1, hp.Z + 1.2)))) yield return w; foreach (var w in Acts(name, 120)) yield return w; ba.SetBlock(Like("game:soil-medium-normal"), Turnip.DownCopy()); yield break;
                }
                case "l-hang":
                {
                    // the ship at dusk with a ladder down, for the opening
                    var s = Aloft(0, 24, 0, 0); s.Man.Hold(Holds.Place); var b = s.Body; var hp = Cell(s, "helm"); var rail = new BlockPos(hp.X - 2, hp.Y, hp.Z + 2, 0); var knot = new Vec3d(rail.X + .5, rail.Y + 1.04, rail.Z + .9); var spec = ((RopeWerks.ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:ladder-flax"))).Spec; var way = new[] { knot, knot.AddCopy(0, .1, .5), knot.AddCopy(0, -17, .5) }.Select(q => b.LocalToWorld(q)).ToArray(); atlas.AddRope(spec, RopeEnd.ToBody(b.Id, knot, rail), RopeEnd.Loose(), 18, 18, way); Run(12);
                    foreach (var w in Ready(name, 14, (t, now) => { var c = now(b).Position; return (Round(c, 62 + t * 1.4, 46 - t * .4, -8 + t * .3), c.AddCopy(0, 2, 0)); }, 66)) yield return w; yield return 15; yield break;
                }
                case "l-away":
                {
                    var s = Aloft(0, 30, 0, 1); foreach (var w in Ready(name, 20, (t, now) => { var c = now(s.Body).Position; return (new Vec3d(c.X - 30 - t * 5.5, c.Y - 6 + t * .7, c.Z + 11), c.AddCopy(4, 2, 0)); }, 60)) yield return w; yield return 21; yield break;
                }
                default: Log($"FAIL no scene {name}"); set = name; yield break;
            }
        }
    }

    public sealed partial class Hands
    {
        /// <summary>Turns the head as a person does, not at once.</summary>
        IEnumerable<double> Turn(Func<Vec3d> to, double sec = .7)
        {
            var eye0 = Me.Pos.XYZ.Add(0, Me.LocalEyePos.Y, 0); double y0 = Me.Pos.Yaw, p0 = Me.Pos.Pitch; long t0 = Now; while (true)
            {
                double k = Math.Min(1, (Now - t0) / 1000.0 / sec), e = k * k * (3 - 2 * k); var at = to(); var eye = Me.Pos.XYZ.Add(0, Me.LocalEyePos.Y, 0); double dx = at.X - eye.X, dy = at.Y - eye.Y, dz = at.Z - eye.Z, y1 = Math.Atan2(dx, dz), p1 = Math.PI - Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)); double turn = GameMath.Mod(y1 - y0 + Math.PI, GameMath.TWOPI) - Math.PI;
                float yaw = (float)(y0 + turn * e), pitch = (float)(p0 + (p1 - p0) * e); Me.Pos.Yaw = yaw; Me.Pos.Pitch = pitch; capi.Input.MouseYaw = yaw; capi.Input.MousePitch = pitch; if (k >= 1) yield break; yield return .008;
            }
        }
        /// <summary>Walks there while the head stays free to look somewhere: whichever keys lead that way.</summary>
        IEnumerable<double> Stroll(Func<Vec3d> to, double near = .22, double most = 9)
        {
            foreach (var w in Turn(() => { var q = to(); return new Vec3d(q.X, Me.Pos.Y + 1.1, q.Z); }, .45)) yield return w; long t0 = Now; Key("walkforward", true); while ((Now - t0) / 1000.0 < most) { var t = to(); double dx = t.X - Me.Pos.X, dz = t.Z - Me.Pos.Z; if (Math.Sqrt(dx * dx + dz * dz) < near) break; Look(new Vec3d(t.X, Me.Pos.Y + 1.1, t.Z)); yield return .008; } Key("walkforward", false); yield return .2;
        }

        /// <summary>What the player does in a scene of the tutorial, seen through their own eyes.</summary>
        IEnumerable<double> Lesson(string name)
        {
            Vec3d S(double x, double y, double z) => new(Robot.Site.X + .5 + x, Robot.Site.Y + y, Robot.Site.Z + .5 + z);
            switch (name)
            {
                case "l-chop":
                {
                    var foot = Robot.Trunk.ToVec3d().Add(.5, .9, .5); Pick(0); Look(foot.AddCopy(0, 6, 0)); yield return 1; foreach (var w in Turn(() => foot, .9)) yield return w; yield return .3; LeftMouse(true); for (double t = 0; t < 14 && capi.World.BlockAccessor.GetBlock(Robot.Trunk).Id != 0 | capi.World.BlockAccessor.GetBlock(Robot.Trunk.AddCopy(0, 5, 0)).Id != 0; t += .05) { Look(foot); yield return .05; } LeftMouse(false); yield return .4; foreach (var w in Turn(() => foot.AddCopy(0, 4, 0), 1)) yield return w; yield return 2; break;
                }
                case "l-ring":
                {
                    HorizonsHulls.MouthEntity M() => capi.World.BlockAccessor.GetBlockEntity(Robot.Site.AddCopy(0, 2, 0)) as HorizonsHulls.MouthEntity; var top = S(0, 1.86, 0); Look(S(0, 3, -4)); Pick(0); yield return .8; foreach (var w in Turn(() => top, .8)) yield return w; yield return .5; foreach (var w in Click()) yield return w; yield return .9; var hub = S(0, 2.55, 0);
                    for (int k = 1; k <= 7; k++) { Pick(k); foreach (var w in Turn(() => hub, .15)) yield return w; yield return .2; int was = M()?.Cloth ?? 0; foreach (var w in Click(.1)) yield return w; for (int i = 0; i < 20 && (M()?.Cloth ?? 0) == was; i++) yield return .05; if (k == 1) yield return .8; } yield return 1.2; Pick(9); foreach (var w in Turn(() => S(-4, 1.6, 0), 1)) yield return w; yield return 1.6; foreach (var w in Turn(() => hub, .7)) yield return w; yield return 1.5; foreach (var w in Click()) yield return w; foreach (var w in Turn(() => S(-3, 3.5, 0), 1)) yield return w; yield return 7; break;
                }
                case "l-launch":
                {
                    var cap = S(6, 1.55, 0); Look(S(0, 14, 0)); yield return 2; foreach (var w in Turn(() => cap, 1.4)) yield return w; yield return .7; foreach (var w in Click()) yield return w; for (int i = 0; i < 60 && Body() == null; i++) yield return .1; if (Body() is not { } b) { Log($"FAIL not launched"); break; } var hp = Part(b, "helm"); var cp = Part(b, "capstan"); yield return 1.2; foreach (var w in Turn(() => World(b, cp, 0, .6, 0), .4)) yield return w; foreach (var w in Click()) yield return w; yield return .6;      // the anchor comes up
                    foreach (var w in Stroll(() => World(b, hp, .2, 0, 1.1))) yield return w; foreach (var w in Stroll(() => World(b, hp, -1, 0, .9))) yield return w; foreach (var w in Stroll(() => World(b, hp, -1, 0, .15), .18)) yield return w; foreach (var w in Turn(() => World(b, hp, 0, .8, 0), .7)) yield return w; yield return .3; foreach (var w in Click()) yield return w; aside = true; foreach (var w in Turn(() => World(b, hp, 12, 1.2, 0), 1)) yield return w; Key("jump", true); long t0 = Now; while (Now - t0 < 46000 && helm.Status.Height < 16) yield return .1; Key("jump", false); foreach (var w in Turn(() => World(b, hp, 6, -4, -8), 1.6)) yield return w; yield return 3; foreach (var w in Turn(() => World(b, hp, 14, 1, 0), 1.4)) yield return w; yield return 2; break;
                }
                case "l-six":
                {
                    if (mine.GetBody(Robot.Lessoned) is not { } b) { Log($"FAIL no ship"); break; } var hp = Part(b, "helm"); void Ahead() => Look(World(b, hp, 14, 1.5, 0)); IEnumerable<double> For(double sec) { long t0 = Now; while (Now - t0 < sec * 1000) { Ahead(); yield return .008; } } void Mark(string what) => Log($"MARK {what} {(Now - lessonAt) / 1000.0:0.0}"); Ahead(); yield return 1.5;
                    Mark("speed"); foreach (var w in For(1)) yield return w; Key("walkforward", true); foreach (var w in For(4)) yield return w; Key("walkforward", false); foreach (var w in For(15)) yield return w; Mark("horizon"); foreach (var w in For(12)) yield return w; Mark("altitude"); Key("jump", true); foreach (var w in For(12)) yield return w; Key("jump", false); foreach (var w in For(4)) yield return w;
                    Mark("turn"); Key("walkleft", true); foreach (var w in For(1.6)) yield return w; Key("walkleft", false); foreach (var w in For(16)) yield return w; Mark("heading"); foreach (var w in For(8)) yield return w; Key("walkright", true); foreach (var w in For(1.6)) yield return w; Key("walkright", false); foreach (var w in For(9)) yield return w; Mark("climb"); Key("sneak", true); foreach (var w in For(10)) yield return w; Key("sneak", false); foreach (var w in For(10)) yield return w; Mark("end"); break;
                }
                case "l-errand":
                {
                    if (mine.GetBody(Robot.Lessoned) is not { } b) { Log($"FAIL no ship"); break; } var hp = Part(b, "helm"); var cp = Part(b, "capstan"); void Mark(string what) => Log($"MARK {what} {(Now - lessonAt) / 1000.0:0.0}"); touch.Forced = true; Pick(9); Look(World(b, hp, 3, 1.4, 9)); yield return 1.2;
                    Mark("anchor"); foreach (var w in Turn(() => World(b, cp, 0, .6, 0), .9)) yield return w; yield return .5; foreach (var w in Click()) yield return w; yield return 1.4; foreach (var w in Stroll(() => World(b, hp, -2, 0, 1), .18)) yield return w; foreach (var w in Turn(() => World(b, hp, -1.5, -9, 7), 1)) yield return w; yield return 1.6;
                    Mark("ladder"); Pick(0); yield return .6; foreach (var w in Turn(() => World(b, hp, -2, 1, 2.1), .7)) yield return w; yield return .4; foreach (var w in Click()) yield return w; yield return 3.2; var l = mine.Ropes.FirstOrDefault(q => q.Spec.Grip == RopeGrip.Ladder); if (l == null) { Log($"FAIL no ladder"); break; } var id = l.Id; Pick(9); foreach (var w in PressOn(() => mine.GetRope(id).PointAt(.03), .1)) yield return w; if (mine.Climbing == null) { yield return .5; foreach (var w in PressOn(() => mine.GetRope(id).PointAt(.03), .1)) yield return w; } if (mine.Climbing == null) { Log($"FAIL does not hold on"); break; }
                    Mark("down"); foreach (var w in Turn(() => World(b, hp, -2, -2.5, 1.2), .8)) yield return w; Key("walkbackward", true); long t0 = Now; while (Now - t0 < 14000 && mine.Climbing != null && Me.Pos.Y > Robot.Site.Y + .25) { yield return .03; } Key("walkbackward", false); if (mine.Climbing != null) { mine.LetGoOfRope(); } yield return .7;
                    var tp = Robot.Turnip.ToVec3d().Add(.5, .25, .5); Mark("turnip"); foreach (var w in Stroll(() => { var d = Me.Pos.XYZ - tp; d.Y = 0; d.Normalize(); return tp + d * 1.3; })) yield return w; foreach (var w in Turn(() => tp, .8)) yield return w; yield return .9; LeftMouse(true); for (double t = 0; t < 3 && capi.World.BlockAccessor.GetBlock(Robot.Turnip).Id != 0; t += .05) { Look(tp); yield return .05; } LeftMouse(false); yield return .5; foreach (var w in Stroll(() => tp, .25, 3)) yield return w; yield return .8;
                    int slot = -1; var bar = capi.World.Player.InventoryManager.GetHotbarInventory(); for (int i = 0; i < 10; i++) if (bar[i].Itemstack?.Collectible.Code.Path.Contains("vegetable-turnip") == true) slot = i; if (slot >= 0) Pick(slot); else Log($"FAIL no turnip: {string.Join(" ", bar.Where(q => !q.Empty).Select(q => q.Itemstack.Collectible.Code.Path))}"); Look(tp.AddCopy(0, 1.4, -2)); yield return 2.6; Pick(9);
                    Mark("up"); foreach (var w in Stroll(() => { var e = mine.GetRope(id).PointAt(Hangs(mine.GetRope(id), Robot.Site.Y + 1.3)); var d = Me.Pos.XYZ - e; d.Y = 0; d.Normalize(); return e + d * .9; }, .3)) yield return w; for (int go = 0; go < 5 && mine.Climbing == null; go++) { foreach (var w in PressOn(() => mine.GetRope(id).PointAt(Hangs(mine.GetRope(id), Robot.Site.Y + 1.3 + go * .15)), .1)) yield return w; } if (mine.Climbing == null) Log($"FAIL does not hold on below"); foreach (var w in Turn(() => World(b, hp, -2, 1, .5), .7)) yield return w; Key("walkforward", true); t0 = Now; while (Now - t0 < 16000 && mine.Climbing != null) { Look(World(b, hp, -2, 1, .5)); yield return .02; } Key("walkforward", false); yield return .7;
                    Mark("aboard"); foreach (var w in Turn(() => mine.GetRope(id).PointAt(.03), .8)) yield return w; Ctrl(true); yield return .1; foreach (var w in Click()) yield return w; Ctrl(false); yield return .8; foreach (var w in Stroll(() => World(b, hp, -.6, 0, 1))) yield return w; foreach (var w in Stroll(() => World(b, hp, 1.6, 0, 1.1))) yield return w; foreach (var w in Turn(() => World(b, cp, 0, .6, 0), .7)) yield return w; yield return .3; foreach (var w in Click()) yield return w; yield return 1.5; Mark("end"); touch.Forced = false; break;
                }
            }
        }
        long lessonAt;
        /// <summary>Where the ladder hangs at chest height, not where its end lies in the grass.</summary>
        static double Hangs(IRope r, double y) { for (double s = .5; s < r.Length; s += .1) if (r.PointAt(s).Y <= y) return s; return r.Length - .2; }
        static double NearestTo(IRope r, Vec3d p) { double best = 0, least = 1e9; for (double s = 0; s <= r.Length; s += .1) { double d = r.PointAt(s).DistanceTo(p); if (d < least) (best, least) = (s, d); } return best; }
    }
}
