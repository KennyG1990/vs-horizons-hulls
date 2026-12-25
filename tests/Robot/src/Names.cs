using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>
    /// Two test players on one PC share one login, and a server takes them for the same person. Both have passed the game's own sign-in by then.
    /// The test server on this PC gives the first one the name RobotOne and the second RobotTwo, and never keeps the name of the login.
    /// Only on when tests/two.py sets HULLSROBOT_PLAYER.
    /// </summary>
    public sealed class Names : ModSystem
    {
        static readonly string Me = Environment.GetEnvironmentVariable("HULLSROBOT_PLAYER");       // robot-one, robot-two, or server
        static readonly string[] All = { "robot-one", "robot-two" };
        static ICoreServerAPI sapi; Harmony harmony;
        public override bool ShouldLoad(EnumAppSide side) => !string.IsNullOrEmpty(Me) && (side == EnumAppSide.Server) == (Me == "server");
        public override double ExecuteOrder() => 0;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api; harmony = new Harmony("hullsrobot.names");
            harmony.Patch(AccessTools.Method("Vintagestory.Server.ServerMain:HandlePlayerIdentification"), prefix: new HarmonyMethod(typeof(Names), nameof(Rename)));
        }
        public override void StartClientSide(ICoreClientAPI api)
        {
            harmony = new Harmony("hullsrobot.names");
            harmony.Patch(AccessTools.Method("Vintagestory.Client.NoObf.GeneralPacketHandler:HandlePlayerData"), transpiler: new HarmonyMethod(typeof(Names), nameof(KnowMyself)));
        }
        public override void Dispose() => harmony?.UnpatchAll("hullsrobot.names");

        static void Rename(object p)
        {
            var id = AccessTools.Field(p.GetType(), "Identification").GetValue(p); if (id == null) return;
            var uid = All.FirstOrDefault(n => sapi.World.AllOnlinePlayers.All(o => o.PlayerUID != n)) ?? "robot-more";
            void Set(string f, string v) => AccessTools.Field(id.GetType(), f).SetValue(id, v);
            Set("PlayerUID", uid); Set("Playername", uid == All[0] ? "RobotOne" : "RobotTwo"); Set("MpToken", null);
        }
        static string Mine() => Me;
        static IEnumerable<CodeInstruction> KnowMyself(IEnumerable<CodeInstruction> code)
        {
            var asked = AccessTools.PropertyGetter("Vintagestory.Client.NoObf.ClientSettings:PlayerUID"); int n = 0;
            foreach (var c in code) { if (c.Calls(asked)) { c.opcode = OpCodes.Call; c.operand = AccessTools.Method(typeof(Names), nameof(Mine)); n++; } yield return c; }
            if (n == 0) throw new Exception("this game version asks for the player's id elsewhere");
        }
    }
}
