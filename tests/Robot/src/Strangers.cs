using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using RopeWerks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>Answers for the things of a player who is not really there, so that one server can try what two people do to the same rope.</summary>
    public class Pretend : DispatchProxy
    {
        readonly Dictionary<string, System.Func<object[], object>> says = new();
        protected override object Invoke(MethodInfo m, object[] a) => says.TryGetValue(m.Name, out var f) ? f(a) : m.ReturnType == typeof(void) || !m.ReturnType.IsValueType ? null : Activator.CreateInstance(m.ReturnType);
        public static T Of<T>(params (string Name, System.Func<object[], object> Says)[] all) where T : class { var p = Create<T, Pretend>(); foreach (var (n, f) in all) ((Pretend)(object)p).says[n] = f; return p; }
    }

    public sealed partial class Robot
    {
        /// <summary>The game's own player, with everything that needs a connection answered from here.</summary>
        sealed class Guest : Vintagestory.Server.ServerPlayer, IServerPlayer, IPlayer
        {
            readonly Somebody who; readonly string name; readonly IPlayerInventoryManager bag; readonly IWorldPlayerData world; readonly IPlayerRole role;
            public Guest(Somebody who, string name, IPlayerInventoryManager bag, IWorldPlayerData world, IPlayerRole role) : base(null, null) => (this.who, this.name, this.bag, this.world, this.role) = (who, name, bag, world, role);
            protected override void Init() { }
            public override string PlayerUID => name;
            public override IPlayerRole Role { get => role; set { } }
            public override bool HasPrivilege(string p) => p == Privilege.useblock || p == Privilege.buildblocks;
            string IPlayer.PlayerName => name;
            EntityPlayer IPlayer.Entity => who.Body;
            IPlayerInventoryManager IPlayer.InventoryManager => bag;
            IWorldPlayerData IPlayer.WorldData => world;
            PlayerGroupMembership[] IPlayer.Groups => who.Group == 0 ? Array.Empty<PlayerGroupMembership>() : new[] { new PlayerGroupMembership { GroupUid = who.Group, GroupName = "group " + who.Group } };
            void IServerPlayer.SendIngameError(string code, string message, params object[] with) { who.Told.Add(code); if (message != null) who.Words.Add(message); }
            void IServerPlayer.SendMessage(int group, string message, EnumChatType type, string data) => who.Heard.Add(message);
        }
        sealed class Somebody
        {
            public IServerPlayer Player; public EntityPlayer Body; public InventoryGeneric Bar; public readonly List<string> Told = new(), Words = new(), Heard = new(); public int Group; public EnumGameMode Mode = EnumGameMode.Survival;
            public ItemSlot Slot => Bar[0];
            public double Coil => Bar.Where(s => s.Itemstack?.Collectible is ItemCoil && ItemCoil.RopeOf(s.Itemstack) == null).Sum(s => ItemCoil.LengthOf(s.Itemstack));
        }
        Somebody Person(string name, long id)
        {
            var p = new Somebody { Body = new EntityPlayer { EntityId = id, World = sapi.World }, Bar = new InventoryGeneric(4, "hotbar-" + name, sapi) };
            var bag = Pretend.Of<IPlayerInventoryManager>(("get_ActiveHotbarSlot", _ => p.Bar[0]), ("get_OffhandHotbarSlot", _ => p.Bar[1]), ("GetOwnInventory", a => (string)a[0] == GlobalConstants.hotBarInvClassName ? p.Bar : null),
                ("TryGiveItemstack", a => { var s = p.Bar.FirstOrDefault(x => x.Empty); if (s != null) s.Itemstack = (ItemStack)a[0]; return s != null; }));
            var world = Pretend.Of<IWorldPlayerData>(("get_CurrentGameMode", _ => p.Mode), ("get_PickingRange", _ => 4.5f));
            var role = Pretend.Of<IPlayerRole>(("get_PrivilegeLevel", _ => 0));
            p.Player = new Guest(p, name, bag, world, role);
            return p;
        }

        // ropes parted where somebody wants it, with the right blade, and thicker ones laid from several
        IEnumerable<double> Parting()
        {
            Clear(); Blow(_ => new Vec3d()); var ropes = sapi.ModLoader.GetModSystem<RopeSystem>(); var deed = typeof(RopeSystem).GetMethod("Do", BindingFlags.NonPublic | BindingFlags.Instance); ItemCoil Coil(string m) => (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + m)); var flax = Coil("flax").Spec;
            double Longest(IRope r) { double most = 0; for (int i = 0; i < 20; i++) most = Math.Max(most, r.PointAt((i + 1) * r.Length / 20).DistanceTo(r.PointAt(i * r.Length / 20)) * 20 / r.Length); return most; }
            // lying on the ground
            var o = At(-6, 14).ToVec3d().Add(0, 1.2, 0); var r = atlas.AddRope(flax, RopeEnd.Loose(), RopeEnd.Loose(), 30, 30, new[] { o, o.AddCopy(0, 0, 9), o.AddCopy(2, 0, 9), o.AddCopy(2, 0, -9) }); Run(6); var before = r.PointAt(11.4); var two = atlas.PartRope(r.Id, 11.4); Run(4);
            Check("30 blocks on the ground, cut at 11.4, are 11.4 and 18.6", two != null && Math.Abs(two[0].Length - 11.4) < 1e-6 && Math.Abs(two[1].Length - 18.6) < 1e-6 && two[0].Full == two[0].Length && two[1].Full == two[1].Length && atlas.Ropes.Count == 2 && two[0].PointAt(11.4).DistanceTo(before) < .6 && Longest(two[0]) < 1.05 && Longest(two[1]) < 1.05, $"{two?[0].Length:0.00} and {two?[1].Length:0.00}, the cut end moved {two?[0].PointAt(11.4).DistanceTo(before):0.00}"); Clear();
            // a crate hangs on it, and there is more of it coiled at the crate
            var beam = Stone(40, 20, 0); var c = Crate(40, 6, 0, 2); var top = new Vec3d(1, 2, 1); var knot = Mid(beam, -.04); Place(c, c.Position + (knot.AddCopy(0, -10, 0) - c.LocalToWorld(top))); r = atlas.AddRope(Coil("iron").Spec, RopeEnd.ToWorld(knot, beam), RopeEnd.ToBody(c.Id, top, new BlockPos(0, 1, 0, 0)), 10, 25); Run(6); double pull = r.Tension, y0 = c.Position.Y; two = atlas.PartRope(r.Id, 4); Run(1);
            Check("cut above a hanging crate, the crate falls with its end and the rest stays up", two != null && c.Position.Y < y0 - 3.5 && Math.Abs(two[0].Length - 4) < 1e-6 && Math.Abs(two[1].Length - 6) < 1e-6 && Math.Abs(two[1].Full - 21) < 1e-6 && two[0].A.Tie == RopeTie.World && two[1].B.Tie == RopeTie.Body && two[0].PointAt(0).DistanceTo(knot) < .01, $"it bore {pull:0} N, crate {y0 - c.Position.Y:0.0} lower after a second, {two?[0].Length:0.0} stay up, {two?[1].Length:0.0} fell with {two?[1].Full:0.0} in all"); yield return .05;
            Check("nothing shorter than half a block comes of it", atlas.PartRope(two[0].Id, .3) == null && atlas.PartRope(two[0].Id, 3.7) == null && atlas.PartRope(Guid.NewGuid(), 1) == null && atlas.Ropes.Count == 2, $"{atlas.Ropes.Count} ropes"); Clear();

            // with a blade in the hand
            Somebody owner = Person("owner", 990001), other = Person("stranger", 990002); ItemStack Tool(EnumTool t) => new(sapi.World.Items.First(i => i.Code?.Domain == "game" && i.Tool == t && i.Durability > 50 && i.Code.Path.Contains("copper")));
            void Cuts(Somebody who, IRope x, double along) { var at = x.PointAt(along); who.Body.Pos.SetPos(at.X, at.Y - 1, at.Z + 1); deed.Invoke(ropes, new object[] { who.Player, new RopeDeed { Rope = x.Id.ToString("N"), What = RopeAct.Cut, Along = along } }); }
            var post = Stone(40, 3, 0); var claim = new LandClaim { OwnedByPlayerUid = "owner", LastKnownOwnerName = "owner", ProtectionLevel = 1, Areas = { new Cuboidi(post.X - 1, post.Y - 2, post.Z - 1, post.X + 1, post.Y + 2, post.Z + 1) } }; sapi.World.Claims.Add(claim); var tied = Mid(post).AddCopy(0, 0, .54);
            r = atlas.AddRope(flax, RopeEnd.ToWorld(tied, post), RopeEnd.Loose(), 8, 8, new[] { tied, tied.AddCopy(0, 0, 7.9) }); Cuts(owner, r, 5); int bare = atlas.Ropes.Count; other.Bar[0].Itemstack = Tool(EnumTool.Knife); Cuts(other, r, 5); int strange = atlas.Ropes.Count; owner.Bar[0].Itemstack = Tool(EnumTool.Knife); int sharp = owner.Bar[0].Itemstack.Collectible.GetRemainingDurability(owner.Bar[0].Itemstack); Cuts(owner, r, 7.8); bool told = owner.Told.LastOrDefault() == "ropewerks-cut-end"; Cuts(owner, r, 5); int worn = sharp - owner.Bar[0].Itemstack.Collectible.GetRemainingDurability(owner.Bar[0].Itemstack);
            Check("a knife cuts it, bare hands do not, and nobody cuts what is tied on somebody else's land", bare == 1 && strange == 1 && told && atlas.Ropes.Count == 2 && worn == 1 && other.Told.Count == 1, $"with bare hands {bare} rope, the stranger {strange}, the owner {atlas.Ropes.Count}, too near the end: {told}, knife {worn} worn"); sapi.World.Claims.Remove(claim); Clear();
            r = atlas.AddRope(Coil("steel").Spec, RopeEnd.ToWorld(tied, post), RopeEnd.Loose(), 8, 8, new[] { tied, tied.AddCopy(0, 0, 7.9) }); Cuts(owner, r, 5); int knife = atlas.Ropes.Count; owner.Bar[0].Itemstack = Tool(EnumTool.Chisel); Cuts(owner, r, 5); int half = atlas.Ropes.Count; owner.Bar[1].Itemstack = Tool(EnumTool.Hammer); Cuts(owner, r, 5);
            Check("chain takes a chisel and a hammer", knife == 1 && half == 1 && atlas.Ropes.Count == 2, $"knife {knife}, chisel alone {half}, both {atlas.Ropes.Count} pieces"); Clear(); yield return .05;

            // three strands
            var laid = Coil("flax").Roll(12, 3); var thick = Coil("flax").SpecOf(laid); beam = Stone(40, 20, 0); double seen = 0; bool Holds(double tons) { Clear(); var w = Crate(40, 10, 0, 1); var hook = new Vec3d(.5, 1, .5); Place(w, w.Position + (knot.AddCopy(0, -6, 0) - w.LocalToWorld(hook))); var q = atlas.AddRope(thick, RopeEnd.ToWorld(knot, beam), RopeEnd.ToBody(w.Id, hook, new BlockPos(0, 0, 0, 0)), 6, 6); double t0 = clock; Run(14, () => { w.AddForce(new Vec3d(0, -2 * Math.Min(1, (clock - t0) / 6) * (tons * 9810 - w.Mass * G), 0) * 1); if (q.A.Tie == RopeTie.World && q.B.Tie == RopeTie.Body) seen = q.Tension; }); return atlas.Ropes.Contains(q) && q.A.Tie == RopeTie.World && q.B.Tie == RopeTie.Body; }
            bool h1 = Holds(10.4), h2 = Holds(11.2); Clear();
            Check("three strands of flax bear nine tenths of three times as much", Math.Abs(thick.Breaks / 9810 - 10.8) < .01 && Math.Abs(thick.KgPerBlock - 1.05) < 1e-6 && h1 && !h2, $"made for {thick.Breaks / 9810:0.0} t, holds 10.4 t {h1}, holds 11.2 t {h2} with {seen / 9810:0.0} t on it, {thick.KgPerBlock:0.00} kg a block");
            owner.Told.Clear(); foreach (var s in owner.Bar) s.Itemstack = null; owner.Slot.Itemstack = laid; owner.Body.Pos.SetPos(post.X + .5, post.Y - .5, post.Z + 2); ropes.Tie(owner.Player, owner.Slot, new BlockSelection { Position = post, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }); r = atlas.Ropes.First(); bool strong = Math.Abs(r.Spec.Breaks - thick.Breaks) < 1; atlas.TieRope(r.Id, true, RopeEnd.Loose()); owner.Slot.Itemstack = null; { var at = r.PointAt(0); owner.Body.Pos.SetPos(at.X, at.Y - 1, at.Z + 1); deed.Invoke(ropes, new object[] { owner.Player, new RopeDeed { Rope = r.Id.ToString("N"), What = RopeAct.CoilUp } }); }
            Check("tied and coiled up again it is still of three strands", strong && ItemCoil.StrandsOf(owner.Slot.Itemstack) == 3 && Math.Abs(ItemCoil.LengthOf(owner.Slot.Itemstack) - 12) < .05, $"{ItemCoil.StrandsOf(owner.Slot.Itemstack)} strands, {ItemCoil.LengthOf(owner.Slot.Itemstack):0.0} blocks"); Clear(); yield return .05;
        }

        // a rope hauled in by hand until it is tight: no more on it than hands can pull, and it can be untied again
        IEnumerable<double> Hauled()
        {
            Clear(); Blow(_ => new Vec3d()); var ropes = sapi.ModLoader.GetModSystem<RopeSystem>(); var deed = typeof(RopeSystem).GetMethod("Do", BindingFlags.NonPublic | BindingFlags.Instance); Somebody who = Person("owner", 990001);
            foreach (var (made, far, up, gusts, each) in new[] { ("flax", 6, 8, 0.0, .1), ("flax", 6, 8, 14.0, .1), ("flax", 6, 8, 0.0, .06), ("flax", 6, 8, 14.0, .06), ("flax", 20, 2, 14.0, .06), ("iron", 6, 8, 14.0, .06) })
            {
                Blow(_ => { double g = gusts * (.7 + .3 * Math.Sin(sapi.World.ElapsedMilliseconds / 400.0)); return new Vec3d(g, 0, g * .4); }); var spec = ((ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-" + made))).Spec; BlockPos high = Stone(40, up, 0), low = Stone(40, 1, far); var a = Mid(high).AddCopy(0, 0, .54); var b = Mid(low).AddCopy(0, .54, 0); double gap = a.DistanceTo(b);
                var r = atlas.AddRope(spec, RopeEnd.ToWorld(a, high), RopeEnd.ToWorld(b, low), gap + 1.2, 40); yield return 2; double most = 0, from = r.Length; who.Told.Clear(); foreach (var s in who.Bar) s.Itemstack = null;
                void Does(RopeAct what) { who.Body.Pos.SetPos(b.X, b.Y - 1, b.Z + 1); deed.Invoke(ropes, new object[] { who.Player, new RopeDeed { Rope = r.Id.ToString("N"), What = what, EndB = true } }); }
                for (double t = 0; t < 7; t += each) { Does(RopeAct.HaulIn); yield return each; most = Math.Max(most, r.Tension); }
                yield return 1; double left = r.Tension, slack = r.Length - gap; if (gusts > 0) for (int i = 0; i < 4; i++) { Does(RopeAct.LetOut); yield return .1; }      /* a gust pulls as well: whoever unties it then lets it out a hand's width first */ Does(RopeAct.CoilUp); yield return .1;
                Check($"{made}, {gap:0} blocks, wind {gusts:0}, a tug every {each:0.00} s: hauled in by hand it is tight, bears what hands can pull, and comes off again", slack < .15 && left > 100 && left < (gusts > 0 ? RopeSystem.Untie * 1.4 : RopeSystem.Pull * 1.3) && atlas.GetRope(r.Id) == null, $"{from:0.0} blocks out, then {from - gap - slack:0.00} hauled in, slack {slack:0.00}, at most {most:0} N, {left:0} N when let go, {(atlas.GetRope(r.Id) == null ? "untied" : "cannot be untied")}, told {string.Join(" ", who.Told.Distinct())}"); Clear();
            }
        }

        // a rope over the rail of a ship that turns: on every heading somebody has room to hang on it, whichever way they look
        IEnumerable<double> RoomToHang()
        {
            var feel = new CollisionTester(); var box = new Cuboidf(-.3f, 0, -.3f, .3f, 1.85f, .3f); bool Fits(Vec3d p) => !feel.IsColliding(sapi.World.BlockAccessor, box, p, false);
            var core = atlas.GetType().Assembly; var point = core.GetType("AtlasCore.Physics.V3") ?? core.GetTypes().First(t => t.Name == "V3"); var beside = core.GetTypes().First(t => t.Name == "RopeView").GetMethod("Beside", BindingFlags.NonPublic | BindingFlags.Static);
            Vec3d Side(Vec3d p, Vec3d want) { var at = System.Linq.Expressions.Expression.Parameter(point); double[] Of(object v) => new[] { "X", "Y", "Z" }.Select(n => Convert.ToDouble(point.GetField(n).GetValue(v))).ToArray(); System.Func<object, bool> free = v => { var q = Of(v); return Fits(p.AddCopy(q[0], q[1], q[2])); };
                var asks = System.Linq.Expressions.Expression.Lambda(typeof(System.Func<,>).MakeGenericType(point, typeof(bool)), System.Linq.Expressions.Expression.Invoke(System.Linq.Expressions.Expression.Constant(free), System.Linq.Expressions.Expression.Convert(at, typeof(object))), at).Compile();
                var d = beside.Invoke(null, new object[] { asks, Activator.CreateInstance(point, want.X, want.Y, want.Z) }); if (d == null) return null; var o = Of(d); return new Vec3d(o[0], o[1], o[2]); }
            foreach (int side in new[] { -1, 1 }) foreach (double rudder in new[] { -1.0, 1.0 })
            {
                Clear(); Blow(_ => new Vec3d(1.5, 0, .4)); var s = Flyer(45, h.Surface + 1, 0, 1.12, true); Up(s, 14); var hp = s.Body.GetBlockPositions().First(q => s.Body.GetBlockCode(q.X, q.Y, q.Z).StartsWith("horizonshulls:helm"));
                s.Man.Release(HorizonsHulls.Holds.Place); s.SetSteam(1); s.SetRudder(0); Run(24, () => Keep(s)); s.SetRudder(rudder); Run(4, () => Keep(s)); BlockPos rail = new(hp.X - 2, hp.Y, hp.Z + 2 * side, 0); var knot = new Vec3d(rail.X + .5, rail.Y + 1.04, rail.Z + .5 + .1 * side);
                var way = new[] { knot, knot.AddCopy(0, .2, 1.1 * side), knot.AddCopy(0, -10.6, 1.1 * side) }.Select(q => s.Body.LocalToWorld(q)).ToArray(); var r = atlas.AddRope(Flax(), RopeEnd.ToBody(s.Body.Id, knot, rail), RopeEnd.Loose(), 12, 12, way); Run(4);     /* from here on she is not put back when she leaves the field: the rope would stay behind */
                int looks = 0, close = 0, found = 0; double deepest = 0, far = 0, tilt = 0, from = Heading(s), turned = 0, was = from; string bad = "", trail = "", tight = ""; string World(Vec3d q) { var w = r.PointAt(0); var e = q == knot ? w : q; var l = s.Body.WorldToLocal(e); return FormattableString.Invariant($"{l.X - hp.X:0.0},{l.Y - hp.Y:0.0},{l.Z - hp.Z:0.0}"); }
                for (int i = 0; i < 40 && turned < 100; i++)
                {
                    Run(1); double now = Heading(s); turned += Math.Abs(GameMath.Mod(now - was + 540, 360) - 180); was = now; tilt = Math.Max(tilt, Tilt(s.Body)); if (i % 8 == 0) trail += FormattableString.Invariant($" {i}s: at {s.Body.Position.X - h.O.X:0},{s.Body.Position.Y - h.Surface:0},{s.Body.Position.Z - h.O.Z:0} heading {now:0} tilt {Tilt(s.Body):0} {s.Body.LinearVelocity.Length():0.0} b/s, knot {World(knot)}, rope end {World(r.PointAt(12))}, tied {r.A.Tie};");
                    for (int k = 0; k < 8; k++)
                    {
                        looks++; double yaw = k * Math.PI / 4 + .2; var want = new Vec3d(.36 * Math.Cos(yaw), 0, .36 * Math.Sin(yaw)); bool old = false; double first = -1;
                        for (double at = .1; at <= 3.2 && (first < 0 || !old); at += .1)
                        {
                            var p = r.PointAt(at).AddCopy(0, -1.1, 0); for (int q = 0; q < 8 && !old; q++) old = Fits(p.AddCopy(.36 * Math.Cos(yaw + q * Math.PI / 4), 0, .36 * Math.Sin(yaw + q * Math.PI / 4)));
                            if (first < 0 && Side(p, want) is { } d) { first = at; far = Math.Max(far, d.Length()); }
                        }
                        if (old) close++; else if (tight.Length < 260) tight += FormattableString.Invariant($" heading {now:0} look {yaw * 57.3:0} tilt {Tilt(s.Body):0};"); if (first >= 0) { found++; deepest = Math.Max(deepest, first); } else if (bad.Length < 200) bad += FormattableString.Invariant($" heading {now:0} look {yaw * 57.3:0};");
                    }
                }
                Check($"{(side < 0 ? "left" : "right")} rail, rudder {rudder:0}: room to hang on every heading, whichever way one looks", found == looks && turned > 80, $"{found} of {looks} looks, no deeper than {deepest:0.0}, at most {far:0.00} from the rope; with the arms held close {close} of {looks} ({tight}); turned {turned:0} degrees, tilt up to {tilt:0};{bad}"); if (found < looks) Log(FormattableStringFactory(trail)); yield return .05;
            }
            Clear();
        }

        // two people and one rope: somebody else's land, and a coil whose rope is no longer in the hand
        IEnumerable<double> Strangers()
        {
            Clear(); var ropes = sapi.ModLoader.GetModSystem<RopeSystem>(); var deed = typeof(RopeSystem).GetMethod("Do", BindingFlags.NonPublic | BindingFlags.Instance);
            var coil = (ItemCoil)sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")); Somebody owner = Person("owner", 990001), other = Person("stranger", 990002);
            void Does(Somebody who, IRope r, RopeAct what, bool endB) { var at = r.PointAt(endB ? r.Length : 0); who.Body.Pos.SetPos(at.X, at.Y - 1, at.Z + 1); deed.Invoke(ropes, new object[] { who.Player, new RopeDeed { Rope = r.Id.ToString("N"), What = what, EndB = endB } }); }
            void Ties(Somebody who, BlockPos p) { who.Body.Pos.SetPos(p.X + .5, p.Y - .5, p.Z + 2); ropes.Tie(who.Player, who.Slot, new BlockSelection { Position = p, Face = BlockFacing.SOUTH, HitPosition = new Vec3d(.5, .5, 1) }); }
            void Empty(params Somebody[] all) { foreach (var who in all) { who.Told.Clear(); foreach (var s in who.Bar) s.Itemstack = null; } }

            // tied to a post on claimed land, its loose end lies outside
            var post = Stone(40, 3, 0); var claim = new LandClaim { OwnedByPlayerUid = "owner", LastKnownOwnerName = "owner", ProtectionLevel = 1, Areas = { new Cuboidi(post.X - 1, post.Y - 2, post.Z - 1, post.X + 1, post.Y + 2, post.Z + 1) } }; sapi.World.Claims.Add(claim);
            var knot = Mid(post).AddCopy(0, 0, .54); var made = atlas.AddRope(coil.Spec, RopeEnd.ToWorld(knot, post), RopeEnd.Loose(), 8, 8, new[] { knot, knot.AddCopy(0, 0, 7.9) });
            Does(other, made, RopeAct.CoilUp, false); bool near = atlas.GetRope(made.Id) != null; int told = other.Told.Count;
            if (atlas.GetRope(made.Id) != null) Does(other, made, RopeAct.CoilUp, true);
            Check("a stranger cannot coil up a rope that is tied on somebody's land, not even by its loose end", near && atlas.GetRope(made.Id) != null && other.Coil == 0 && other.Told.Count == told + 1, $"rope {(atlas.GetRope(made.Id) != null ? "still there" : "gone")}, stranger has {other.Coil:0.0} blocks of it and was told {string.Join(", ", other.Told)}");
            if (atlas.GetRope(made.Id) != null) Does(owner, made, RopeAct.CoilUp, true);
            Check("its owner can", atlas.Ropes.Count == 0 && owner.Coil == 8, $"{atlas.Ropes.Count} ropes left, owner has {owner.Coil:0.0} blocks");
            sapi.World.Claims.Remove(claim); Clear(); Empty(owner, other);

            // one ties an end and walks on with the coil: from RopeWerks 0.1.0-rc.10 on nobody else coils up what somebody holds
            var second = Stone(44, 3, 0); owner.Slot.Itemstack = coil.Roll(10); Ties(owner, post); var held = atlas.Ropes.FirstOrDefault();
            Check("one end tied, the rest of the coil stays in the hand", held?.B.Tie == RopeTie.Hand && held.B.EntityId == 990001 && ItemCoil.RopeOf(owner.Slot.Itemstack) == held.Id, $"{atlas.Ropes.Count} ropes, end {held?.B.Tie}"); if (held == null) yield break;
            Does(other, held, RopeAct.CoilUp, false); bool stays = atlas.GetRope(held.Id)?.B.Tie == RopeTie.Hand && other.Coil == 0; Ties(owner, second); var tied = atlas.GetRope(held.Id);
            Check("nobody else coils up a rope that somebody holds, and the one who holds it can still tie it", stays && other.Told.Contains("ropewerks-held") && tied?.B.Tie == RopeTie.World && owner.Slot.Empty, $"held after the attempt {stays}, the other was told {string.Join(", ", other.Told)}, ends {tied?.A.Tie} and {tied?.B.Tie}, {(owner.Slot.Empty ? "nothing" : "still a coil")} in the hand");
            Clear(); Empty(owner, other);

            // or it was torn away and the other one caught it
            foreach (bool throws in new[] { false, true })
            {
                owner.Slot.Itemstack = coil.Roll(10); Ties(owner, post); held = atlas.Ropes.First(); atlas.TieRope(held.Id, true, RopeEnd.Loose()); Does(other, held, RopeAct.TakeEnd, true); bool caught = held.B.Tie == RopeTie.Hand && held.B.EntityId == 990002;
                if (throws) ropes.Throw(owner.Player, owner.Slot, 1); else Ties(owner, second);
                Check(throws ? "nor can it be thrown out of the other one's hand" : "nor can its end be tied out of the other one's hand", caught && atlas.GetRope(held.Id) is { } now && now.B.Tie == RopeTie.Hand && now.B.EntityId == 990002 && ItemCoil.RopeOf(other.Slot.Itemstack) == held.Id, $"end {held.B.Tie}, caught {caught}");
                Clear(); Empty(owner, other);
            }

            // and the plain case still works: both ends tied, nothing left in the hand
            owner.Slot.Itemstack = coil.Roll(10); Ties(owner, post); held = atlas.Ropes.First(); Ties(owner, second);
            Check("whoever holds it can tie it", atlas.GetRope(held.Id) is { } both && both.B.Tie == RopeTie.World && owner.Slot.Empty && Math.Abs(both.Full - 10) < .01, $"ends {held.A.Tie} and {held.B.Tie}, {held.Length:0.0} of {held.Full:0.0} blocks out");
            Clear(); yield return .05;
        }
    }
}
