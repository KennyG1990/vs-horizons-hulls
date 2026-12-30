using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AtlasCore.Api;
using HorizonsHulls;
using HorizonsHulls.Overview;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// own: whose ship it is, and who may handle her (#82). Her owner, a friend from the same group, a stranger, and the owner of a harbour try everything that works her.
    /// The switch in the overview is found by its name, so that this runs against an older version as well and fails there.
    /// </summary>
    public sealed partial class Robot
    {
        const string NotYours = "horizonshulls-ship-not-yours";

        /// <summary>The game knows this player by name, by their group of now, and that they were here so many days ago.</summary>
        void Known(Somebody who, double daysAgo = 0)
        {
            var record = (IServerPlayerData)sapi.PlayerData.GetType().GetMethod("GetOrCreateServerPlayerData").Invoke(sapi.PlayerData, new object[] { who.Player.PlayerUID, who.Player.PlayerUID });
            var at = DateTime.UtcNow.AddDays(-daysAgo); record.LastJoinDate = at.ToShortDateString() + " " + at.ToShortTimeString();          // the way the game writes it
            record.PlayerGroupMemberships.Clear(); if (who.Group != 0) record.PlayerGroupMemberships[who.Group] = new PlayerGroupMembership { GroupUid = who.Group };
        }

        BlockPos Named(Ship s, string code) => s.Body.GetBlockPositions().First(p => s.Body.GetBlockCode(p.X, p.Y, p.Z).StartsWith("horizonshulls:" + code));

        /// <summary>Stands before a part aboard and clicks it. False: told that the ship is somebody else's.</summary>
        bool Works(Somebody who, Ship s, string code, bool sneak = false)
        {
            who.Told.Clear(); who.Words.Clear(); var c = Named(s, code); who.Body.Pos.SetPos(s.Body.LocalToWorld(new Vec3d(c.X + .5, c.Y + .2, c.Z + .5)));
            yard.Use(who.Player, s, c, sneak); return !who.Told.Contains(NotYours);
        }

        /// <summary>Takes the helm and lets go again. False: somebody else's ship.</summary>
        bool Steers(Somebody who, Ship s) { s.Helmsman = null; bool may = Works(who, s, "helm"), has = s.Helmsman == who.Player.PlayerUID; if (has) Works(who, s, "helm"); return may && has; }

        /// <summary>What the game asks before a player's break counts. True: the block would break.</summary>
        bool Breaks(Somebody who, BlockPos at)
        {
            who.Told.Clear(); float drops = 1; var so = EnumHandling.PassThrough; var sel = new BlockSelection { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5), Block = sapi.World.BlockAccessor.GetBlock(at) };
            ((Vintagestory.Server.ServerMain)sapi.World).EventManager.TriggerBreakBlock(who.Player, sel, ref drops, ref so); return so == EnumHandling.PassThrough;
        }

        List<BlockPos> Ashore(string code, BlockPos near, int far = 14)
        {
            var all = new List<BlockPos>(); sapi.World.BlockAccessor.WalkBlocks(near.AddCopy(-far, -6, -far), near.AddCopy(far, 8, far), (b, x, y, z) => { if (b.Code?.ToString().StartsWith("horizonshulls:" + code) == true) all.Add(new BlockPos(x, y, z, 0)); }); return all;
        }

        /// <summary>The switch in the overview of a ship.</summary>
        void ForEverybody(Somebody who, Ship s, bool all)
        {
            var ask = new OverviewAsk { Ship = s.Body.Id.ToString("N") }; typeof(OverviewAsk).GetField("Everybody")?.SetValue(ask, all); who.Told.Clear(); who.Body.Pos.SetPos(s.Body.LocalToWorld(new Vec3d(.5, 1.2, .5)));
            typeof(OverviewYard).GetMethod("Answer", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(sapi.ModLoader.GetModSystem<OverviewYard>(), new object[] { who.Player, ask });
        }

        (Somebody Owner, Somebody Friend, Somebody Stranger, Somebody Master) Company()
        {
            var all = (Owner: Person("ship-owner", 990301), Friend: Person("ship-friend", 990302), Stranger: Person("ship-stranger", 990303), Master: Person("harbour-owner", 990304));
            (all.Owner.Group, all.Friend.Group, all.Stranger.Group, all.Master.Group) = (7, 7, 9, 11); return all;
        }

        /// <summary>A boat of blocks, cast off by somebody. She lies at anchor.</summary>
        Ship CastBy(Somebody who, int x, int z) { h.Boat(At(x, z), 7); yard.CastOff(who?.Player, At(x, z).AddCopy(5, 1, 0), out var s); if (s != null) Run(3); return s; }

        IEnumerable<double> WhoseShip()
        {
            Clear(); Room(); Calm(); var ba = sapi.World.BlockAccessor; var (owner, friend, stranger, master) = Company(); int winch = h.Id("horizonshulls:capstan"); string yours = Lang.Get("horizonshulls:ship-yours"); var here = At(35, -8); yield return .2;

            // The line in the chat: once for each ship, and never for somebody who has always been alone.
            var records = ((Vintagestory.Server.PlayerDataManager)sapi.PlayerData).PlayerDataByUid; var before = records.ToList(); records.Clear(); Known(owner);
            var s = CastBy(owner, 30, -8); int alone = owner.Heard.Count(yours.Equals); Clear();
            foreach (var (uid, r) in before) records[uid] = r; foreach (var p in new[] { owner, friend, stranger, master }) Known(p);
            s = CastBy(owner, 30, -8); int first = owner.Heard.Count(yours.Equals);
            if (s == null) { Check("a boat is cast off by a player", false, $"told {string.Join(", ", owner.Told)}"); yield break; }
            yard.LayUp(owner.Player, s); yield return .1; var cap = Ashore("capstan", here).First(); yard.CastOff(owner.Player, cap, out s); Run(3); int second = owner.Heard.Count(yours.Equals);
            Check("whoever casts a ship off first is told that she is theirs, once, and not where nobody else has ever played", alone == 0 && first == 1 && second == 1, $"alone {alone} times, among others {first}, after casting off again {second}");
            yield return .1;

            // Everything that works her, and everything that does not.
            var c = Named(s, "capstan"); string[] asks = { "revgear-east", "slinghook", "ballastpump-east", "wingroot-east-left", "pulley-small-east" }, open = { "alarmbell-north", "receiver-north", "instruments-north", "hatch-closed", "boardingladder-north" }; int k = 0;
            foreach (var code in asks.Concat(open)) { if (sapi.World.GetBlock(new AssetLocation("horizonshulls:" + code)) == null) Check($"{code} is a block", false, $"no such code"); else s.Body.SetBlock(c.X - 1 - k / 3, c.Y, c.Z - 1 + k % 3, "horizonshulls:" + code); k++; }
            Run(1); yield return .1; var wrong = new List<string>(); string sails = s.Body.GetBlockCode(Named(s, "sail").X, Named(s, "sail").Y, Named(s, "sail").Z);
            foreach (var code in asks.Append("sail").Append("capstan")) if (Works(stranger, s, code, code.StartsWith("pulley"))) wrong.Add(code + " obeys a stranger");
            string words = stranger.Words.FirstOrDefault() ?? "nothing"; if (Steers(stranger, s)) wrong.Add("the helm obeys a stranger"); if (Works(stranger, s, "capstan", true)) wrong.Add("a stranger lays her up");
            foreach (var code in open) if (!Works(stranger, s, code)) wrong.Add(code + " is closed to a stranger"); if (!Works(stranger, s, "helm", true)) wrong.Add("a stranger cannot look her over");
            Check("a stranger is refused at everything that works her, and at nothing else", wrong.Count == 0 && s.Anchored && s.Body.GetBlockCode(Named(s, "sail").X, Named(s, "sail").Y, Named(s, "sail").Z) == sails && s.Helmsman == null, $"{(wrong.Count == 0 ? "as it should be" : string.Join(", ", wrong))}; at anchor {s.Anchored}, {sails}");
            Check("the stranger reads whose ship she is", words.Contains("ship-owner"), $"'{words}'");
            wrong.Clear(); foreach (var who in new[] { owner, friend }) { foreach (var code in asks.Append("sail").Append("capstan").Append("capstan")) if (!Works(who, s, code, code.StartsWith("pulley"))) wrong.Add($"{code} refuses the {who.Player.PlayerUID}"); if (!Steers(who, s)) wrong.Add($"the helm refuses the {who.Player.PlayerUID}"); }
            stranger.Mode = EnumGameMode.Creative; if (!Steers(stranger, s)) wrong.Add("the helm refuses creative mode"); stranger.Mode = EnumGameMode.Survival;
            Check("the owner, a friend of the group and creative mode work everything", wrong.Count == 0, $"{(wrong.Count == 0 ? "as it should be" : string.Join(", ", wrong))}");

            // Blades come off a hub with one click, and it is a block of its own that answers.
            var hub = new BlockPos(c.X - 4, c.Y, c.Z); s.Body.SetBlock(hub.X, hub.Y, hub.Z, "horizonshulls:hub-up"); Run(1); yield return .1; var spot = atlas.LivePos(s.Body.Id, hub.X, hub.Y, hub.Z); stranger.Told.Clear();
            try { ba.GetBlock(spot).OnBlockInteractStart(sapi.World, stranger.Player, new BlockSelection { Position = spot, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, .5, .5) }); } catch (NullReferenceException) { }          // an older version goes on and looks into hands that nobody has
            Check("a stranger is refused at a rotor hub", stranger.Told.Contains(NotYours), $"block {ba.GetBlock(spot).Code}, told {string.Join(", ", stranger.Told)}"); s.Body.SetBlock(hub.X, hub.Y, hub.Z, null);

            // Groups count as they are now, without anybody taking the helm: joined later, left since. What was written down only speaks for an owner whom the game knows nothing about.
            owner.Group = 9; Known(owner); bool joined9 = Steers(stranger, s), left7 = Steers(friend, s); owner.Group = 0; Known(owner); bool none = Steers(stranger, s) || Steers(friend, s); owner.Group = 7; Known(owner); bool again7 = Steers(friend, s) && !Steers(stranger, s);
            var groups = sapi.Groups.PlayerGroupsById; groups.TryGetValue(7, out var was7); groups[7] = new PlayerGroup { Uid = 7, Name = "market", JoinPolicy = "everyone" }; bool market = Steers(friend, s); groups[7].JoinPolicy = "inviteonly"; bool crew = Steers(friend, s); if (was7 == null) groups.Remove(7); else groups[7] = was7;
            Check("a group that anybody can join makes no friends, the same group by invitation does", !market && crew, $"open to all {market}, by invitation {crew}");
            Steers(owner, s); records.Remove(owner.Player.PlayerUID); bool written = Steers(friend, s), notWritten = Steers(stranger, s); Known(owner);
            Check("a group counts as it is now, and the one written on the ship only for an owner nobody knows any more", joined9 && !left7 && !none && again7 && written && !notWritten, $"joined later {joined9}, left since {left7}, no group {none}, back {again7}; owner unknown: written group {written}, another {notWritten}");

            // What other mods ask, and the driver's seat of a ship, where no animal speaks for her yet.
            var handle = sapi.ObjectCache.TryGetValue("horizonshulls.mayhandle", out var q1) ? q1 as System.Func<IServerPlayer, Guid, bool> : null; stranger.Told.Clear(); bool asksS = handle?.Invoke(stranger.Player, s.Body.Id) == false && stranger.Told.Contains(NotYours), asksF = handle?.Invoke(friend.Player, s.Body.Id) == true, asksNone = handle?.Invoke(stranger.Player, Guid.NewGuid()) == true;
            Check("another mod that asks for the ship hears no for a stranger, yes for a friend, and yes for what is no ship", asksS && asksF && asksNone, $"stranger refused {asksS}, friend {asksF}, no ship {asksNone}");
            var drive = sapi.ModLoader.GetModSystem<DraftSystem>(); var sit = new BlockPos(c.X - 4, c.Y, c.Z); s.Body.SetBlock(sit.X, sit.Y, sit.Z, "horizonshulls:driverseat-east"); Run(1);
            bool Reins(Somebody who) { who.Told.Clear(); who.Body.Pos.SetPos(s.Body.LocalToWorld(new Vec3d(sit.X + .5, sit.Y + .2, sit.Z + .5))); who.Body.ServerPos.SetPos(who.Body.Pos); drive.UseSeatAboard(who.Player, s.Body, sit, false); bool has = drive.GetTeam(s.Body.Id)?.DriverUid == who.Player.PlayerUID; if (has) drive.UseSeatAboard(who.Player, s.Body, sit, false); return has; }
            bool seatS = Reins(stranger), toldS = stranger.Told.Contains(NotYours), seatF = Reins(friend); s.Body.SetBlock(sit.X, sit.Y, sit.Z, null);
            Check("the driver's seat aboard asks whose ship it is", !seatS && toldS && seatF, $"a stranger takes the reins {seatS}, told {toldS}; a friend {seatF}");

            // Afloat nobody takes the capstan out either.
            var live = atlas.LivePos(s.Body.Id, c.X, c.Y, c.Z); bool afloatS = Breaks(stranger, live), afloatF = Breaks(friend, live), plank = Breaks(stranger, atlas.LivePos(s.Body.Id, c.X, c.Y - 1, c.Z));
            Check("a stranger does not break the capstan of a ship afloat, but may break her planks", !afloatS && afloatF && plank, $"capstan by a stranger {afloatS}, by a friend {afloatF}, a plank by a stranger {plank}");

            // Open to everybody and closed again.
            ForEverybody(stranger, s, true); bool cheeky = Steers(stranger, s); ForEverybody(owner, s, true); bool opened = Steers(stranger, s); yield return .7;          // the server takes one answer in half a second
            ForEverybody(stranger, s, false); s.Helmsman = null; Works(stranger, s, "helm"); bool still = s.Helmsman == stranger.Player.PlayerUID, robbed = Breaks(stranger, live); ForEverybody(owner, s, false); bool gone = s.Helmsman == null, shut = !Steers(stranger, s);
            Check("opened to everybody a stranger steers her but does not take her capstan out, closed again they are off the helm", !cheeky && opened && still && !robbed && gone && shut, $"open, her capstan breaks for a stranger {robbed}; a stranger opens her {cheeky}, the owner does {opened}, a stranger closes her {!still}, the owner does: off the helm {gone}, refused {shut}");

            // A month away.
            Known(owner, 29); bool lately = Steers(stranger, s); Known(owner, 31); bool away = Steers(stranger, s); yield return .7; ForEverybody(stranger, s, true); Known(owner); bool back = Steers(stranger, s);
            Check("anybody works her when her owner has not been here for a month, and nobody keeps her open for later", !lately && away && !back, $"away 29 days {lately}, 31 days {away}, owner back {back}");
            var comes = typeof(ShipYard).GetMethod("OwnerIsBack", BindingFlags.NonPublic | BindingFlags.Instance); s.Helmsman = stranger.Player.PlayerUID; comes?.Invoke(yard, new object[] { friend.Player }); bool stays = s.Helmsman != null; comes?.Invoke(yard, new object[] { owner.Player });
            Check("whoever had the helm meanwhile gives it back when the owner comes, and not when somebody else does", stays && s.Helmsman == null, $"after somebody else {stays}, after the owner '{s.Helmsman}'"); s.Helmsman = null;
            Clear(); yield return .1;

            // Laid up the name is in the capstan.
            s = CastBy(owner, 30, -8); yard.LayUp(owner.Player, s); yield return .1; cap = Ashore("capstan", here).First();
            bool Takes(Somebody who, BlockPos at) { bool off = yard.CastOff(who.Player, at, out var x); if (!off) return false; Run(2); yard.LayUp(null, x); return true; }
            bool stolen = Takes(stranger, cap); cap = Ashore("capstan", here).First(); bool tornS = Breaks(stranger, cap), tornO = Breaks(owner, cap);
            var other = cap.AddCopy(-2, 0, 1); ba.SetBlock(winch, other); bool round = Takes(stranger, other); foreach (var x in Ashore("capstan", here).Skip(1)) ba.SetBlock(0, x); cap = Ashore("capstan", here).First();
            Check("laid up, a stranger neither casts her off, nor from a second capstan, nor breaks hers", !stolen && !round && !tornS && tornO, $"cast off {stolen}, from a second one {round}, breaks it {tornS}, the owner may {tornO}");
            var mid = cap.AddCopy(-5, -1, 6); h.Boat(mid, 7); var bridge = mid.AddCopy(0, 0, -3); ba.SetBlock(h.Id("horizonshulls:planking-oak"), bridge); var own = mid.AddCopy(5, 1, 0); bool joined = yard.CastOff(stranger.Player, own, out var both); if (joined) atlas.RemoveBody(both.Body.Id);
            if (!joined) ba.SetBlock(0, bridge); bool apart = !joined && yard.CastOff(stranger.Player, own, out both); if (apart) atlas.RemoveBody(both.Body.Id);
            Check("a stranger's boat joined to her with a plank does not take her along, without the plank it is theirs", !joined && apart, $"joined {joined}, apart {apart}"); yield return .1;

            // Somebody's elk stands tied to a boat that is nobody's. Whoever casts her off would have the ship it hangs on.
            {
                h.Boat(mid, 7); own = mid.AddCopy(5, 1, 0); var post = mid.AddCopy(3, 0, 0); var elk = SpawnDraftAnimal("game:tameddeer-elk-male-adult", here.X + 20.5, h.Surface + 1, here.Z + .5); var harness = sapi.ModLoader.GetModSystem<DraftSystem>(); harness.EquipHarness(null, null, elk); elk.WatchedAttributes.SetString(DraftSystem.AttrOwner, owner.Player.PlayerUID);
                var line = atlas.AddRope((sapi.World.GetItem(new AssetLocation("ropewerks:coil-flax")) as RopeWerks.ItemCoil).Spec, RopeEnd.ToEntity(elk.EntityId, new Vec3d(0, .9, 0), 0), RopeEnd.ToWorld(post.ToVec3d().Add(.5, .5, .5), post), 60, 61); bool part = ba.GetBlock(post).Id != 0;
                stranger.Told.Clear(); bool tookTeam = yard.CastOff(stranger.Player, own, out var withTeam); bool why = stranger.Told.Contains("horizonshulls-team-not-yours"); if (tookTeam) atlas.RemoveBody(withTeam.Body.Id); if (atlas.GetRope(line.Id) != null) atlas.RemoveRope(line.Id);
                bool untied = !tookTeam && yard.CastOff(stranger.Player, own, out withTeam); if (untied) atlas.RemoveBody(withTeam.Body.Id); elk.Die(EnumDespawnReason.Removed);
                Check("nobody casts off a hull with somebody else's team before it, without the team it is free", part && !tookTeam && why && untied, $"tied to a part of her {part}, taken {tookTeam}, told why {why}, without the elk {untied}"); yield return .1;
            }

            // A hull that another mod raises as a ship comes without a name on her. Her capstan knows it.
            var may = sapi.ObjectCache.TryGetValue("horizonshulls.mayassemble", out var q2) ? q2 as System.Func<IServerPlayer, IReadOnlyCollection<BlockPos>, bool> : null; if (joined) { h.Boat(At(30, -8), 7); cap = At(35, -8).AddCopy(0, 1, 0); }
            atlas.TryScanBuild(cap, 200, out var hull, out _); bool raiseS = may?.Invoke(stranger.Player, hull) == true, raiseO = may?.Invoke(owner.Player, hull) == true; var facing = Ashore("helm", here).Select(p => ba.GetBlock(p).Variant["side"]).FirstOrDefault(); var bare = atlas.Assemble("raised", hull); bare?.SetTag(Ship.BowTag, facing ?? "east"); Run(1); yield return .1; var raised = bare == null ? null : yard.Get(bare.Id);
            Check("a hull raised by another mod keeps its owner, and that mod is told no for a stranger", !raiseS && raiseO && raised != null && !Steers(stranger, raised) && Steers(owner, raised), $"may be raised by a stranger {raiseS}, by the owner {raiseO}, is a ship {raised != null}");
            if (raised != null) yard.LayUp(owner.Player, raised); yield return .1; cap = Ashore("capstan", here).First();

            // A driver's seat makes a cart of whatever it stands on. And the planks away from under her capstan do not make her nobody's.
            var draft = sapi.ModLoader.GetModSystem<DraftSystem>(); var seat = cap.AddCopy(-3, 0, 0); ba.SetBlock(h.Id("horizonshulls:driverseat-east"), seat); stranger.Told.Clear(); bool driven = draft.LaunchVehicle(stranger.Player, seat, out var cart), said = stranger.Told.Contains(NotYours);
            bool drives = driven || draft.LaunchVehicle(owner.Player, seat, out cart); yield return .1; var aboard = cart?.GetBlockPositions().FirstOrDefault(p => cart.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan"); bool loose = aboard != null && Breaks(stranger, atlas.LivePos(cart.Id, aboard.X, aboard.Y, aboard.Z)), hers = aboard != null && Breaks(owner, atlas.LivePos(cart.Id, aboard.X, aboard.Y, aboard.Z));
            Check("with a driver's seat only her owner makes a cart of her, and her capstan keeps its name on it", !driven && said && drives && aboard != null && !loose && hers, $"a stranger {driven}, told {said}, the owner {drives}, capstan on it {aboard}, breaks for a stranger {loose}, for the owner {hers}");
            Clear(); yield return .1; s = CastBy(owner, 30, -8); yard.LayUp(owner.Player, s); yield return .1; cap = Ashore("capstan", here).First(); foreach (var p in new[] { cap.DownCopy(), cap.NorthCopy(), cap.SouthCopy(), cap.EastCopy(), cap.WestCopy() }) ba.SetBlock(0, p);
            other = cap.AddCopy(-2, 0, 0); ba.SetBlock(winch, other); stranger.Told.Clear(); bool cut = yard.CastOff(stranger.Player, other, out s); string news = string.Join(", ", stranger.Told); if (cut) { Run(1); yard.LayUp(null, s); yield return .1; } bool stands = ba.GetBlock(cap).Code.Path == "capstan";
            Check("with the planks gone from around her capstan a new one does not make her a stranger's", !cut && stands && news.Contains(NotYours), $"cast off {cut}, told {news}, the old capstan stands {stands}"); 
            if (!cut)
            {
                // A helm on top of the capstan that stands alone: two blocks are no ship.
                ba.SetBlock(h.Id("horizonshulls:helm-east"), cap.UpCopy()); atlas.TryScanBuild(cap, 64, out var lone, out _); stranger.Told.Clear(); bool tricked = yard.CastOff(stranger.Player, other, out s); news = string.Join(", ", stranger.Told); if (tricked) { Run(1); yard.LayUp(null, s); yield return .1; }
                Check("nor does a helm set down beside it", lone.Count == 2 && !tricked && news.Contains(NotYours), $"{lone.Count} blocks stand alone, cast off {tricked}, told {news}"); foreach (var x in Ashore("helm", here).Where(x => x.DistanceTo(cap) < 1.5f).ToList()) ba.SetBlock(0, x); if (!tricked) yard.CastOff(null, other, out _);
            }
            foreach (var x in Ashore("capstan", here)) ba.SetBlock(0, x); Clear(); yield return .1;

            // A rope from one's own boat to the balloon of an airship that lies laid up: she would come along as a balloon.
            var ac = new BlockPos(h.O.X + 40, h.Surface, h.O.Z, 0); h.Airship(ac, 1, 0, false); bool up = yard.CastOff(owner.Player, ac.AddCopy(6, 1, 0), out s); if (up) { Run(3); yard.LayUp(owner.Player, s); } yield return .1; var ah = Ashore("helm", ac).FirstOrDefault(); h.Boat(At(76, -14), 7); var tail = At(69, -14); var mine = At(81, -14).AddCopy(0, 1, 0);
            if (up && ah != null)
            {
                RopeEnd End(BlockPos p) => RopeEnd.ToWorld(p.ToVec3d().Add(.5, .5, .5), p.Copy()); double span = Math.Sqrt(tail.DistanceSqTo(ah.X, ah.Y, ah.Z)); atlas.AddRope(new RopeSpec { Kind = "ropewerks:coil-flax", Texture = "ropewerks:rope/flax", Breaks = 40000, KgPerBlock = .35 }, End(tail), End(ah), span + 2, span + 2);
                stranger.Told.Clear(); bool towed = yard.CastOff(stranger.Player, mine, out var thief); news = string.Join(", ", stranger.Told); int came = thief?.Balloons.Count ?? 0; if (towed) atlas.RemoveBody(thief.Body.Id);
                foreach (var r in atlas.Ropes) atlas.RemoveRope(r.Id); bool alone2 = !towed && yard.CastOff(stranger.Player, mine, out thief);
                Check("a rope from a stranger's boat does not take a laid-up airship along, and without the rope the boat is theirs", !towed && news.Contains(NotYours) && alone2, $"with the rope {towed} with {came} balloons, told {news}; without it {alone2}");
            }
            else Check("the airship is laid up", false, $"cast off {up}, told {string.Join(", ", owner.Told)}, helm {ah}");
            Clear(); foreach (var p in Ashore("capstan", ac)) ba.SetBlock(0, p); yield return .1; h.Boat(At(30, -8), 7); cap = At(35, -8).AddCopy(0, 1, 0);

            // A new capstan knows no name.
            yard.CastOff(owner.Player, cap, out s); Run(2); yard.LayUp(owner.Player, s); yield return .1; cap = Ashore("capstan", here).First(); ba.SetBlock(0, cap); ba.SetBlock(winch, cap); bool passed = yard.CastOff(stranger.Player, cap, out s); if (passed) Run(2);
            Check("with a new capstan she belongs to whoever casts her off next", passed && Steers(stranger, s) && !Steers(owner, s), $"cast off {passed}, told {string.Join(", ", stranger.Told)}"); Clear(); yield return .1;

            // One's own boat with one's own name in it, right beside a stranger's ship and not joined to her: it stays one's own. Joined to her it does not go, and whoever has two names in one hull reads what to do.
            s = CastBy(owner, 30, -8); yard.LayUp(owner.Player, s); yield return .1; cap = Ashore("capstan", here).First(); h.Boat(cap.AddCopy(-5, -1, 6), 7); var near = cap.AddCopy(0, 0, 6);
            foreach (var (y, z) in new[] { (1, 5), (2, 5), (2, 4), (2, 3), (2, 2) }) ba.SetBlock(h.Id("horizonshulls:planking-oak"), cap.AddCopy(0, y, z));          // an arm of the boat reaches over to within two blocks of her capstan and touches nothing
            atlas.TryScanBuild(near, 64, out var theirs, out _); int gap = theirs == null ? -1 : theirs.Min(p => Math.Max(Math.Abs(p.X - cap.X), Math.Max(Math.Abs(p.InternalY - cap.InternalY), Math.Abs(p.Z - cap.Z))));
            stranger.Told.Clear(); bool alongside = theirs?.Contains(cap) == false && yard.CastOff(stranger.Player, near, out s); if (alongside) { Run(1); yard.LayUp(stranger.Player, s); yield return .1; }
            Check("a stranger's own boat close to her is not taken for a part of her", alongside && gap == 2, $"{gap} blocks between her capstan and the boat, cast off {alongside}, told {string.Join(", ", stranger.Told)}");
            var links = new List<BlockPos>(); for (int z = 1; z < 6; z++) { var p = cap.AddCopy(0, -1, z); if (ba.GetBlock(p, BlockLayersAccess.Solid).Id == 0) { ba.SetBlock(h.Id("horizonshulls:planking-oak"), p); links.Add(p); } }
            near = Ashore("capstan", here).First(p => !p.Equals(cap)); owner.Told.Clear(); bool two = yard.CastOff(owner.Player, cap, out _); string says = string.Join(", ", owner.Told); foreach (var p in links) ba.SetBlock(0, p); bool freed = links.Count > 0 && !two && yard.CastOff(owner.Player, cap, out s);
            Check("the owner of a hull with a stranger's boat joined to it reads what is in the way, and without the planks casts her off", !two && says.Contains("ship-joined") && freed, $"joined with {links.Count} planks {two}, told {says}, apart {freed}");
            Clear(); foreach (var p in Ashore("capstan", here)) ba.SetBlock(0, p); yield return .1;

            // At a quarter turn, and without a name.
            s = CastBy(owner, 60, 8); s.RaiseAnchor(); for (double t = 0; Math.Abs(Diff(90, Heading(s))) > 6 && t < 100; t += .05) { s.Body.AngularVelocity = new Vec3d(0, .1, 0); Run(.05, () => Keep(s)); } s.Body.AngularVelocity = new Vec3d(); Run(4); var there = s.Body.Position.AsBlockPos;
            bool laid = yard.LayUp(owner.Player, s); yield return .1; cap = Ashore("capstan", there).FirstOrDefault(); string faces = Ashore("helm", there).Select(p => ba.GetBlock(p).Variant["side"]).FirstOrDefault(); bool turned = laid && cap != null && Takes(stranger, cap);
            Check("the name outlasts laying up at a quarter turn", laid && cap != null && faces is not (null or "east") && !turned, $"laid up {laid}, the helm faces {faces}, a stranger casts her off {turned}");
            Clear(); yield return .1; s = CastBy(null, 30, -8); bool nobodys = Steers(stranger, s) && Works(stranger, s, "sail"); yard.LayUp(null, s); yield return .1; cap = Ashore("capstan", here).First(); bool free = Breaks(stranger, cap), taken = yard.CastOff(stranger.Player, cap, out s); if (taken) Run(2);
            Check("a ship without a name works for everybody, until somebody casts her off again", nobodys && free && taken && !Steers(owner, s) && Steers(stranger, s), $"without a name {nobodys}, her capstan breaks {free}, cast off {taken}"); Clear(); yield return .1;
        }

        /// <summary>ownh: her owner is away, and she lies in somebody's claimed harbour.</summary>
        IEnumerable<double> InSomebodysHarbour()
        {
            Clear(); Room(); Calm(); var ba = sapi.World.BlockAccessor; var (owner, _, stranger, master) = Company(); foreach (var p in new[] { owner, stranger, master }) Known(p); var here = At(35, -8); yield return .2;
            var s = CastBy(owner, 30, -8); var claim = new LandClaim { OwnedByPlayerUid = master.Player.PlayerUID, LastKnownOwnerName = "harbour-owner", ProtectionLevel = 1, Areas = { new Cuboidi(here.X - 20, here.Y - 6, here.Z - 12, here.X + 12, here.Y + 14, here.Z + 12) } }; sapi.World.Claims.Add(claim); void Unclaimed(Action what) { sapi.World.Claims.Remove(claim); what(); sapi.World.Claims.Add(claim); }
            bool strange = Works(stranger, s, "capstan"), held = s.Anchored, weighs = Works(master, s, "capstan") && !s.Anchored, steers = Steers(master, s), sails = Works(master, s, "sail"), laid = Works(master, s, "capstan", true) || atlas.GetBody(s.Body.Id) == null;
            Check("in a claimed harbour its owner weighs the anchor of a strange ship, but does not steer her, set her sails or lay her up", !strange && held && weighs && !steers && !sails && !laid, $"another stranger works the capstan {strange}; the owner of the harbour weighs the anchor {weighs}, steers {steers}, sets sails {sails}, lays her up {laid}");
            if (atlas.GetBody(s.Body.Id) == null) { Clear(); sapi.World.Claims.Remove(claim); yield break; }

            // Laid up there: she can be cast off to be towed out, and stays her owner's.
            Run(2); yard.LayUp(null, s); yield return .1; var cap = Ashore("capstan", here).First(); bool torn = Breaks(master, cap), off = yard.CastOff(master.Player, cap, out s); if (off) Run(3);
            Check("they cast her off when she is laid up there, and she stays her owner's", !torn && off && !Steers(master, s) && Steers(owner, s), $"break her capstan {torn}, cast off {off}"); if (!off) { Clear(); sapi.World.Claims.Remove(claim); yield break; }

            // Their own boat joined to her with planks, and cast off from their own capstan: the strange name goes before theirs.
            Run(1); yard.LayUp(null, s); yield return .1; cap = Ashore("capstan", here).First(); var theirs = CastBy(master, 30, -1); yard.LayUp(master.Player, theirs); yield return .1; var two = Ashore("capstan", here).Where(p => !p.Equals(cap)).FirstOrDefault(); int beam = 0;
            if (two != null) for (int z = cap.Z + 1; z < two.Z; z++) { var p = new BlockPos(cap.X, cap.Y - 1, z, 0); if (ba.GetBlock(p, BlockLayersAccess.Solid).Id == 0) { ba.SetBlock(h.Id("horizonshulls:planking-oak"), p); beam++; } }
            bool pair = two != null && yard.CastOff(master.Player, two, out s); if (pair) Run(2); Check("cast off from their own boat joined to her, she still belongs to her owner", pair && beam > 0 && s.Body.GetBlockPositions().Count(p => s.Body.GetBlockCode(p.X, p.Y, p.Z) == "horizonshulls:capstan") == 2 && !Steers(master, s) && Steers(owner, s), $"joined with {beam} planks, cast off {pair}, told {string.Join(", ", master.Told)}");
            Clear(); yield return .1; Unclaimed(() => s = CastBy(owner, 30, -8));          // in a claimed harbour only its owner casts off

            // The same ship on the bottom, with a keel of iron. Three rows of it weigh twice what she pushes aside when she is under to the rail.
            int deck = Named(s, "capstan").Y - 1, row = Named(s, "capstan").Z, iron = 0; foreach (var p in s.Body.GetBlockPositions().Where(p => p.Y == deck && Math.Abs(p.Z - row) <= 1).ToList()) { s.Body.SetBlock(p.X, p.Y, p.Z, "game:metalblock-new-plain-iron"); iron++; }
            s.RaiseAnchor(); for (int i = 0; i < 20 && !s.Body.OnGround; i++) { Run(2, () => Keep(s)); yield return .02; } Run(10); double under = h.Surface + 1 - s.Body.LocalToWorld(Named(s, "capstan").ToVec3d().Add(.5, 1, .5)).Y;
            bool strangeUp = Works(stranger, s, "capstan", true), drowned = Steers(master, s), up = Works(master, s, "capstan", true) && atlas.GetBody(s.Body.Id) == null; yield return .1;
            Check("sunk on the bottom of their harbour they lay her up, and still do not steer her", under > 0 && !strangeUp && !drowned && up, $"{iron} blocks of iron, {s.Body.Mass / 1000:0} t, her capstan is {under:0.0} under water, lies on the ground {s.Body.OnGround}; a stranger lays her up {strangeUp}, the owner of the harbour steers {drowned}, lays her up {up}");
            var wreck = s.Body.Position.AsBlockPos; cap = Ashore("capstan", wreck).FirstOrDefault(); var helm = Ashore("helm", wreck).FirstOrDefault(); bool whole = cap != null && Breaks(master, cap); if (helm != null) ba.SetBlock(0, helm); bool rest = cap != null && Breaks(master, cap), foreign = cap != null && Breaks(stranger, cap);
            Check("they clear the wreck away: her capstan comes out once her helm is gone, for them alone", cap != null && helm != null && !whole && rest && !foreign, $"with her helm {whole}, without {rest}, a stranger {foreign}");

            // A deep boat aground: her capstan is under water, her cabin with the helm is dry. That is no wreck. With water in the cabin it is.
            {
                Clear(); yield return .1; var c = At(34, 1); int oak = h.Id("horizonshulls:planking-oak"); void Set(int x, int y, int z, int id) { var p = c.AddCopy(x, y, z); ba.SetBlock(id, p); ba.SetBlock(0, p, BlockLayersAccess.Fluid); }
                for (int x = -4; x <= 4; x++) for (int z = -2; z <= 2; z++) for (int y = 0; y < 4; y++) if (y == 0 || x <= 1) Set(x, y, z, y is 0 or 3 || x is -4 or 1 || Math.Abs(z) == 2 ? oak : 0);
                Set(-1, 1, 0, h.Id("horizonshulls:helm-east")); Set(3, 1, 0, h.Id("horizonshulls:capstan")); bool cast = false; Unclaimed(() => cast = yard.CastOff(owner.Player, c.AddCopy(3, 1, 0), out s));
                if (cast)
                {
                    Run(1); int floor = Named(s, "capstan").Y - 1; foreach (var p in s.Body.GetBlockPositions().Where(p => p.Y == floor).ToList()) s.Body.SetBlock(p.X, p.Y, p.Z, "game:metalblock-new-plain-iron"); s.RaiseAnchor(); for (int i = 0; i < 20 && !s.Body.OnGround; i++) { Run(2, () => Keep(s)); yield return .02; } Run(10);
                    double deep = h.Surface + 1 - s.Body.LocalToWorld(Named(s, "capstan").ToVec3d().Add(.5, 1, .5)).Y; var cabin = s.Body.Cavities.FirstOrDefault(q => !q.IsTank); double water = cabin?.Water / cabin?.Volume ?? -1; bool dry = Works(master, s, "capstan", true) && atlas.GetBody(s.Body.Id) == null;
                    if (!dry && cabin != null) { cabin.AddLeak(new Vec3d(Named(s, "helm").X + .5, floor + 1.05, Named(s, "helm").Z + .5), .2); for (int i = 0; i < 60 && cabin.Water < .8 * cabin.Volume; i++) { Run(2, () => Keep(s)); if (i % 5 == 0) yield return .02; } }
                    double later = cabin?.Water / cabin?.Volume ?? -1; bool full = !dry && Works(master, s, "capstan", true) && atlas.GetBody(s.Body.Id) == null;
                    Check("a deep boat aground with a dry cabin is no wreck, with water in it she is", deep > 0 && water is >= 0 and < .2 && !dry && later > .5 && full, $"her capstan is {deep:0.0} under water, lies on the ground {s.Body.OnGround}, cabin {100 * water:0} % full: laid up {dry}; {100 * later:0} % full: laid up {full}");
                }
                else Check("the deep boat is cast off", false, $"told {string.Join(", ", owner.Told)}");
            }
            sapi.World.Claims.Remove(claim); Clear(); yield return .1;
        }

        /// <summary>ownv: nobody is at the helm any more, and the steersman sails on. A pretended player is not in the game, so the yard takes them off the helm by itself: what it does when somebody really leaves is seen in a game with two.</summary>
        IEnumerable<double> OwnerLeaves()
        {
            Clear(); Room(); Calm(); var (owner, _, stranger, _) = Company(); Known(owner); Known(stranger); yield return .2;
            var c = new BlockPos(h.O.X + 45, h.Surface, h.O.Z, 0); h.Airship(c, 1, 0, false); yard.CastOff(owner.Player, c.AddCopy(6, 1, 0), out var s); if (s == null) { Check("the owner casts an airship off", false, $"told {string.Join(", ", owner.Told)}"); yield break; }
            s.RaiseAnchor(); Warm(s, .97); Up(s, 22); var go = yard.GoThere(s.Body.Id, s.Body.Position.AddCopy(60, 0, 0), 0); bool has = Works(owner, s, "helm") && s.Helmsman == owner.Player.PlayerUID; yield return 1;
            Check("without her owner at the helm the steersman sails on, and a stranger does not get it", has && s.Helmsman == null && s.Trip.Running && !Works(stranger, s, "helm"), $"set out {string.Join(" ", go)}, had the helm {has}, helmsman now '{s.Helmsman}', on her voyage {s.Trip.Running}"); Clear(); yield return .1;
        }

        IEnumerable<double> BeforeOwnerRestart()
        {
            Clear(); Room(); Calm(); var (owner, friend, stranger, _) = Company(); foreach (var p in new[] { owner, friend, stranger }) Known(p); yield return .2;
            var laid = CastBy(owner, 30, 8); yard.LayUp(owner.Player, laid); var s = CastBy(owner, 30, -8); yield return .5; sapi.WorldManager.SaveGame.StoreData("hulls.ownr", System.Text.Encoding.UTF8.GetBytes(s.Body.Id.ToString("N"))); Log($"saved, helm refuses a stranger {!Steers(stranger, s)}");
        }
        IEnumerable<double> AfterOwnerRestart()
        {
            Calm(); yield return 1; var (owner, friend, stranger, _) = Company(); var raw = sapi.WorldManager.SaveGame.GetData("hulls.ownr"); var s = raw == null ? null : yard.Get(Guid.ParseExact(System.Text.Encoding.UTF8.GetString(raw), "N")); var cap = Ashore("capstan", At(35, 8)).FirstOrDefault();
            if (s == null || cap == null) { Check("the two ships are there after a restart", false, $"afloat {s != null}, laid up {cap != null}"); yield break; }
            foreach (var p in new[] { owner, friend, stranger }) Known(p); bool strange = Steers(stranger, s), mate = Steers(friend, s), hers = Steers(owner, s), stolen = yard.CastOff(stranger.Player, cap, out _), again = !stolen && yard.CastOff(friend.Player, cap, out _);
            Check("after a restart a ship afloat and one laid up still know whose they are", !strange && mate && hers && !stolen && again, $"afloat: stranger {strange}, friend {mate}, owner {hers}; laid up: cast off by a stranger {stolen}, by a friend {again}"); Clear(); yield return .1;
        }
    }
}
