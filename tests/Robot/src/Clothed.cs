using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HullsRobot
{
    /// <summary>Cloth in the real game: an awning, a flag, a tarpaulin and a sail, in calm air, a breeze and a storm, and what it costs a frame. runclient.sh cloth</summary>
    public sealed partial class Hands
    {
        IEnumerable<double> Clothed()
        {
            capi.SendChatMessage("/gamemode creative"); foreach (var g in capi.Gui.OpenedGuis.ToArray()) if (g.GetType().Name is var gn && (gn.Contains("Chat") || gn.Contains("Map") || gn.Contains("Tutorial") || gn.Contains("Help"))) g.TryClose();
            foreach (var w in Until(() => Robot.Dressing != null && mine.Cloths.Count >= 3, 60)) yield return w; if (Robot.Dressing == null) { Check("the show is there", false, $"{mine.Cloths.Count} pieces"); yield break; } var c = Robot.Dressing.ToVec3d(); yield return 2; Vec3d At(double x, double y, double z) => c.AddCopy(x + .5, y, z + .5);
            Check("four pieces of cloth hang there", mine.Cloths.Count == 4, $"{mine.Cloths.Count} pieces, {string.Join(", ", mine.Cloths.Select(q => q.Area.ToString("0")))} blocks");
            var ship = mine.GetBody(Robot.Rigged); var hp = ship == null ? null : Part(ship, "helm");
            foreach (var (name, blows) in new[] { ("calm", 0.0), ("breeze", 6.0), ("storm", 20.0) })
            {
                Robot.Breeze = blows; yield return 4;
                foreach (var w in Stand(At(8, 2.6, 13), () => At(8, 2.2, 0))) yield return w; Look(At(8, 2.2, 0)); var took = new List<double>(); long last = capi.ElapsedMilliseconds; for (int i = 0; i < 120; i++) { yield return .001; long now = capi.ElapsedMilliseconds; took.Add(now - last); last = now; } foreach (var w in Shot("k1-all-" + name)) yield return w;
                took.Sort(); Log($"{name}: a look every {took[60]:0} ms, one in twenty {took[114]:0}");
                foreach (var w in Stand(At(13.4, 5.6, 3.6), () => At(12.4, 5.6, 0))) yield return w; Look(At(12.4, 5.6, 0)); foreach (var w in Shot("k2-flag-" + name)) yield return w;
                foreach (var w in Stand(At(12.6, 2.4, 5.5), () => At(16.5, 1, .5))) yield return w; Look(At(16.5, 1, .5)); foreach (var w in Shot("k3-tarpaulin-" + name)) yield return w;
                if (ship != null) { foreach (var w in Stand(World(ship, hp, 6, 3.5, 7), () => World(ship, hp, -3, 3, 0))) yield return w; Look(World(ship, hp, -3, 3, 0)); foreach (var w in Shot("k4-sail-" + name)) yield return w; }
            }
            Robot.Breeze = 0; Check("nothing has torn", mine.Cloths.All(q => q.Whole == 1), $"{string.Join(" ", mine.Cloths.Select(q => q.Whole.ToString("0.00")))}");
        }
    }
}
