using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using HorizonsHulls;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// Two players in their own games, and what belongs to one of them: a cart with an elk, and a boat. The groups are real ones, made and left with the commands of the game.
    /// At the end both watch from the boat how a large balloon with one burner comes to rest after a voyage. The server sets the stage, says what comes next and looks at what really happened. two.py whose good
    /// </summary>
    public sealed partial class Robot
    {
        readonly HashSet<string> said = new();
        void Hears(IServerPlayer by, int channel, ref string message, ref string data, BoolRef consumed) { int i = message.IndexOf("cue "); if (i >= 0) said.Add(message[(i + 4)..].Trim()); }
        void Cue(string cue) => sapi.SendMessageToGroup(GlobalConstants.GeneralChatGroup, "cue " + cue, EnumChatType.Notification);
        IEnumerable<double> Heard(string cue, double most = 60) { double t = 0; while (!said.Contains(cue) && t < most) { yield return .1; t += .1; } if (!said.Contains(cue)) Check($"the server hears '{cue}'", false, $"not after {most:0} s"); }
        static void Place(IServerPlayer p, Vec3d at) => p.Entity.TeleportToDouble(at.X, at.Y, at.Z);

        IEnumerable<double> ForTwo()
        {
            IServerPlayer Named(string uid) => sapi.World.AllOnlinePlayers.OfType<IServerPlayer>().FirstOrDefault(p => p.PlayerUID == uid);
            var one = Named("robot-one"); var two = Named("robot-two"); if (one == null || two == null) { Check("both players are here", false, $"{one?.PlayerName}, {two?.PlayerName}"); yield break; }
            said.Clear(); sapi.Event.PlayerChat += Hears; var draft = sapi.ModLoader.GetModSystem<DraftSystem>(); var ba = sapi.World.BlockAccessor; var held = typeof(Ship).GetProperty("HoldHeight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var p in new[] { one, two }) foreach (var slot in p.InventoryManager.GetHotbarInventory()) { slot.Itemstack = null; slot.MarkDirty(); }

            // ---- the balloon first: three times the usual one, with one burner, 56 blocks up
            Clear(); Calm(); Blow(_ => new Vec3d()); celsius = 15; yield return .5;
            var big = Flyer(45, h.Surface, 0, 1.5); big.Climb = 1; Run(2); Up(big, 30); foreach (var p in big.Body.GetBlockPositions().Where(p => big.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:burner").Skip(1).ToList()) big.Body.SetBlock(p.X, p.Y, p.Z, "horizonshulls:planking-ebony");
            big.Climb = 0; held.SetValue(big, big.Body.Position.Y - big.Keel + 56 - big.Clearance(ba)); for (int i = 0; i < 80 && (i < 10 || Math.Abs(big.Clearance(ba) - 56) > 1.5 || Math.Abs(big.Body.LinearVelocity.Y) > .1); i++) { Run(10, () => Keep(big)); yield return .05; }
            big.Body.SetPose(new Vec3d(h.O.X, big.Body.Position.Y, h.O.Z), big.Trip.UprightQuat(0)); big.Body.LinearVelocity = new Vec3d(); double keel = big.Body.Position.Y - big.Keel;

            // ---- the team of the first player, on a road
            int tx = h.O.X + 20, ty = h.O.Y, tz = h.O.Z + 38; BuildFlatTrack(tx, ty, tz, 46, 8, "game:stonepath-free"); yield return .5;
            var cells = new List<(int, int, int, string)>(); for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++) cells.Add((x, 0, z, "horizonshulls:planking-oak")); cells.Add((2, 1, 1, "horizonshulls:driverseat-east"));
            var cart = MakeBlockLoad("whose-cart", new Vec3d(tx + 3, ty + 1.55, tz + .5), cells.ToArray()); cart.SetTag(DraftSystem.DraftTag, "1"); var elk = SpawnDraftAnimal("game:tameddeer-elk-male-adult", tx + 7.2, ty + 1.05, tz + .5); yield return .5;
            bool worn = draft.EquipHarness(one, null, elk); var trace = draft.HitchTrace(one, elk, cart, new Vec3d(3, .5, 1.5), length: 3.1); yield return 1;
            Check("the first player has a cart with an elk", worn && trace != null, $"harness {worn}, trace {trace != null}"); string Driver() => draft.GetTeam(cart.Id)?.DriverUid ?? "nobody";
            Vec3d Beside() => cart.LocalToWorld(new Vec3d(2.5, .6, 4.3)); Vec3d OnTop() => cart.LocalToWorld(new Vec3d(1.3, 1.05, 1.5));
            Place(two, Beside()); Place(one, cart.LocalToWorld(new Vec3d(.5, .6, 5.4))); yield return 3;

            Cue("a stranger at the cart"); foreach (var w in Heard("tried the cart")) yield return w; Check("a stranger does not get the reins", Driver() == "nobody", $"driver {Driver()}");
            Place(one, OnTop()); yield return 2; Cue("the owner at the cart"); foreach (var w in Heard("I have the reins")) yield return w; Check("whoever put the harness on does", Driver() == one.PlayerUID, $"driver {Driver()}");
            double x0 = cart.Position.X; foreach (var w in Heard("driven")) yield return w; Check("and drives the team along the road", cart.Position.X - x0 > 1, $"{cart.Position.X - x0:0.0} blocks"); foreach (var w in Heard("I let go")) yield return w; Check("and lets go of the reins", Driver() == "nobody", $"driver {Driver()}");

            // ---- a real group: made, joined, left
            string Groups(IServerPlayer p) => string.Join(",", BeaconRegistry.GroupsOf(p)); Cue("make a group"); foreach (var w in Heard("made")) yield return w; Cue("join it"); foreach (var w in Heard("joined")) yield return w; yield return .5;
            Check("both are in one group now", BeaconRegistry.GroupsOf(one).Intersect(BeaconRegistry.GroupsOf(two)).Any(), $"the first in '{Groups(one)}', the second in '{Groups(two)}'");
            Place(two, OnTop()); Place(one, Beside()); yield return 2; Cue("a friend at the cart"); foreach (var w in Heard("a friend has the reins")) yield return w; Check("a friend gets the reins of a harness that was put on before there was a group", Driver() == two.PlayerUID, $"driver {Driver()}"); foreach (var w in Heard("the friend lets go")) yield return w;
            Cue("put them out"); foreach (var w in Heard("put out")) yield return w; yield return .5; Check("the second one is out of the group", !BeaconRegistry.GroupsOf(one).Intersect(BeaconRegistry.GroupsOf(two)).Any(), $"the first in '{Groups(one)}', the second in '{Groups(two)}'");
            Place(two, Beside()); yield return 2; Cue("no friend any more"); foreach (var w in Heard("tried again")) yield return w; Check("and does not get the reins any more", Driver() == "nobody", $"driver {Driver()}");

            // ---- the boat of the first player
            h.Boat(At(30, -8), 7); bool off = yard.CastOff(one, At(35, -8).AddCopy(0, 1, 0), out var boat); Check("the first player casts off a boat", off && boat != null, $"{off}"); if (boat == null) { sapi.Event.PlayerChat -= Hears; yield break; } yield return 2;
            Vec3d Deck(double back, double side) => boat.Body.LocalToWorld(new Vec3d(boat.Helm.X + .5 - back, boat.Helm.Y + .05, boat.Helm.Z + .5 + side)); Place(one, Deck(-2.2, .9)); Place(two, Deck(1.1, 0)); yield return 3;
            Cue("a stranger at the helm"); foreach (var w in Heard("tried the helm")) yield return w; Check("a stranger does not get the helm", boat.Helmsman == null, $"helmsman '{boat.Helmsman}'");
            Place(two, Deck(-2.2, -.9)); Place(one, Deck(1.1, 0)); yield return 2; Cue("the owner at the helm"); foreach (var w in Heard("I have the helm")) yield return w; Check("her owner does", boat.Helmsman == one.PlayerUID, $"helmsman '{boat.Helmsman}'"); foreach (var w in Heard("helm free")) yield return w;

            // ---- the large balloon comes to rest
            double y0 = keel - 42; big.Body.SetPose(new Vec3d(h.O.X, big.Body.Position.Y, h.O.Z), big.Trip.UprightQuat(0)); big.Body.LinearVelocity = new Vec3d(); var go = yard.GoThere(big.Body.Id, new Vec3d(h.O.X + 80, y0, h.O.Z), 0); Cue("look at the balloon"); double quick = 0, least = 99; int sec = 0;
            while (big.Trip.Running && sec < 400) { yield return 1; sec++; quick = Math.Min(quick, big.Body.LinearVelocity.Y); if (sec == 60) Cue("picture under way"); } bool arrived = big.Trip.State == HorizonsHulls.VoyageState.Arrived; Cue("picture at the end");
            for (int i = 0; i < 90; i++) { yield return 1; least = Math.Min(least, big.Clearance(ba)); } Cue("picture at rest");
            Check("a large balloon with one burner comes to rest at the end of a voyage, 14 blocks over the ground", go[0] == "underway" && arrived && least > 9 && Math.Abs(big.Body.LinearVelocity.Y) < .15, $"{big.Bags.Sum(b => b.Volume):0} blocks of hot air, {go[0]}, {big.Trip.State} after {sec} s, sank {-quick:0.00} at most, never lower than {least:0.0}, at the end {-big.Body.LinearVelocity.Y:0.00}");
            foreach (var w in Heard("seen by one")) yield return w; foreach (var w in Heard("seen by two")) yield return w; sapi.Event.PlayerChat -= Hears; celsius = null;
        }
    }

    public sealed partial class Hands
    {
        /// <summary>What the game has told this player since the last look, as they read it.</summary>
        readonly List<string> errors = new(); bool reads;
        IEnumerable<double> Between(bool owner)
        {
            if (!listening) { listening = true; capi.Event.ChatMessage += (_, m, _, _) => { int i = m.IndexOf("cue "); if (i >= 0) heard.Add(m[(i + 4)..].Trim()); }; }
            if (!reads) { reads = true; capi.Event.InGameError += (_, code, text) => errors.Add(code + ": " + text); }
            foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var n && (n.Contains("Chat") || n.Contains("Map") || n.Contains("Tutorial") || n.Contains("Help") || n.Contains("Character"))) g.TryClose();
            string Other1() => capi.World.AllOnlinePlayers.First(p => p.PlayerUID != capi.World.Player.PlayerUID).PlayerName; ISubGridBody With(string part) => mine.GetAllBodies().Where(b => b.BlockCount < 400).OrderBy(b => b.Position.SquareDistanceTo(Me.Pos.XYZ)).FirstOrDefault(b => b.GetBlockPositions().Any(p => b.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:" + part)));
            // One click on a part. What comes back is what the player reads.
            IEnumerable<double> Try(string part, string shot = null) { errors.Clear(); foreach (var w in Until(() => With(part) != null, 20, "sees the " + part)) yield return w; if (With(part) is not { } b) yield break; var p = Part(b, part); Look(World(b, p, 0, .4, 0)); yield return .5; Log($"{part}: aimed at {Aim()}"); foreach (var w in Click()) yield return w; if (shot != null) foreach (var w in Shot(shot, true)) yield return w; yield return .5; }
            bool Reads(string code) => errors.Any(t => t.Contains(code) && t.Contains(Other1())); string All() => errors.Count == 0 ? "nothing" : string.Join(" / ", errors);
            if (owner)
            {
                foreach (var w in Hear("the owner at the cart", 400)) yield return w; foreach (var w in Try("driverseat", "owner-drives")) yield return w; Check("the owner of the harness is told nothing", errors.Count == 0, $"told {All()}"); Say("I have the reins"); yield return 1;
                for (int i = 0; i < 2; i++) { Key("walkforward", true); yield return .2; Key("walkforward", false); yield return .6; } yield return 4; for (int i = 0; i < 4; i++) { Key("walkbackward", true); yield return .2; Key("walkbackward", false); yield return .4; } yield return 1; Say("driven"); yield return 2; foreach (var w in Try("driverseat")) yield return w; Say("I let go");
                foreach (var w in Hear("make a group")) yield return w; capi.SendChatMessage("/group create crew"); yield return 2; capi.SendChatMessage($"/group invite crew {Other1()}"); yield return 2; Say("made");
                foreach (var w in Hear("put them out", 120)) yield return w; capi.SendChatMessage($"/group kick crew {Other1()}"); yield return 2; Say("put out");
                foreach (var w in Hear("the owner at the helm", 120)) yield return w; foreach (var w in Try("helm", "owner-at-the-helm")) yield return w; Check("the owner of the boat steers her", helm.Status.Steering && errors.Count == 0, $"told {All()}, '{Hud()}'"); Say("I have the helm"); yield return 1; foreach (var w in Click()) yield return w; Say("helm free");
            }
            else
            {
                foreach (var w in Hear("a stranger at the cart", 400)) yield return w; foreach (var w in Try("driverseat", "stranger-at-the-cart")) yield return w; Check("the stranger reads whose harness is in the team", Reads("team-not-yours"), $"told {All()}"); Say("tried the cart");
                foreach (var w in Hear("join it", 180)) yield return w; capi.SendChatMessage("/group acceptinvite crew"); yield return 2; Say("joined");
                foreach (var w in Hear("a friend at the cart")) yield return w; foreach (var w in Try("driverseat", "friend-drives")) yield return w; Check("the friend is told nothing", errors.Count == 0, $"told {All()}"); Say("a friend has the reins"); yield return 1.5; foreach (var w in Try("driverseat")) yield return w; Say("the friend lets go");
                foreach (var w in Hear("no friend any more")) yield return w; foreach (var w in Try("driverseat")) yield return w; Check("out of the group they read it again", Reads("team-not-yours"), $"told {All()}"); Say("tried again");
                foreach (var w in Hear("a stranger at the helm")) yield return w; foreach (var w in Try("helm", "stranger-at-the-helm")) yield return w; Check("the stranger reads whose ship she is", Reads("ship-not-yours") && !helm.Status.Steering, $"told {All()}"); Say("tried the helm");
            }
            foreach (var w in Hear("look at the balloon", 120)) yield return w; ISubGridBody Balloon() => mine.GetAllBodies().OrderByDescending(b => b.BlockCount).First();
            foreach (var (cue, shot, most) in new[] { ("picture under way", "balloon-under-way", 120.0), ("picture at the end", "balloon-arrives", 400), ("picture at rest", "balloon-at-rest", 120) }) { foreach (var w in Hear(cue, most)) yield return w; Look(Balloon().Position); yield return .4; foreach (var w in Shot(shot)) yield return w; }
            Say("seen by " + (owner ? "one" : "two"));
        }
    }
}
