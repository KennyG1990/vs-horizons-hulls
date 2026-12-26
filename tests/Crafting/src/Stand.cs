using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Server;

namespace HullsCrafting
{
    /// <summary>The game's own server player and player entity, in survival mode, without anybody connected.</summary>
    static class Stand
    {
        public static IServerPlayer In(ICoreServerAPI api, BlockPos at, string uid)
        {
            var type = api.World.GetEntityType(new AssetLocation("game:player")); var body = (EntityPlayer)api.World.ClassRegistry.CreateEntity(type);
            body.Api = api; body.World = api.World; body.Pos.SetPos(at.X + .5, at.Y + 1, at.Z + .5); body.LocalEyePos = new Vec3d(0, 1.7, 0); body.WatchedAttributes.SetString("playerUID", uid);
            var data = ServerWorldPlayerData.CreateNew("Crafter", uid); data.GameMode = EnumGameMode.Survival; AccessTools.Field(typeof(ServerWorldPlayerData), "Entityplayer").SetValue(data, body); AccessTools.Field(typeof(ServerWorldPlayerData), "connected").SetValue(data, true);
            return new ServerPlayer((ServerMain)api.World, data);
        }
    }
}
