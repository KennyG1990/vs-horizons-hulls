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
            PlayerGroupMembership[] IPlayer.Groups => Array.Empty<PlayerGroupMembership>();
            void IServerPlayer.SendIngameError(string code, string message, params object[] with) => who.Told.Add(code);
        }
        sealed class Somebody
        {
            public IServerPlayer Player; public EntityPlayer Body; public InventoryGeneric Bar; public readonly List<string> Told = new();
            public ItemSlot Slot => Bar[0];
            public double Coil => Bar.Where(s => s.Itemstack?.Collectible is ItemCoil && ItemCoil.RopeOf(s.Itemstack) == null).Sum(s => ItemCoil.LengthOf(s.Itemstack));
        }
        Somebody Person(string name, long id)
        {
            var p = new Somebody { Body = new EntityPlayer { EntityId = id, World = sapi.World }, Bar = new InventoryGeneric(4, "hotbar-" + name, sapi) };
            var bag = Pretend.Of<IPlayerInventoryManager>(("get_ActiveHotbarSlot", _ => p.Bar[0]), ("get_OffhandHotbarSlot", _ => p.Bar[1]), ("GetOwnInventory", a => (string)a[0] == GlobalConstants.hotBarInvClassName ? p.Bar : null),
                ("TryGiveItemstack", a => { var s = p.Bar.FirstOrDefault(x => x.Empty); if (s != null) s.Itemstack = (ItemStack)a[0]; return s != null; }));
            var world = Pretend.Of<IWorldPlayerData>(("get_CurrentGameMode", _ => EnumGameMode.Survival), ("get_PickingRange", _ => 4.5f));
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

            // one ties an end and walks on with the coil; before the next look at their hands somebody else has coiled it all up
            var second = Stone(44, 3, 0); owner.Slot.Itemstack = coil.Roll(10); Ties(owner, post); var held = atlas.Ropes.FirstOrDefault();
            Check("one end tied, the rest of the coil stays in the hand", held?.B.Tie == RopeTie.Hand && held.B.EntityId == 990001 && ItemCoil.RopeOf(owner.Slot.Itemstack) == held.Id, $"{atlas.Ropes.Count} ropes, end {held?.B.Tie}"); if (held == null) yield break;
            Does(other, held, RopeAct.CoilUp, false); Ties(owner, second);
            Check("a coil whose rope somebody else has coiled up cannot be tied any more", atlas.Ropes.Count == 0 && owner.Slot.Empty && other.Coil == 10, $"{atlas.Ropes.Count} ropes, {other.Coil:0.0} blocks with the other, {(owner.Slot.Empty ? "nothing" : "still a coil")} in the hand");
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
