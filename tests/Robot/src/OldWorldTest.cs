using System.Collections.Generic;

namespace HullsRobot
{
    /// <summary>vs-atlas-core#122: hard impacts are there in new worlds, and in old ones only when somebody switches them on.</summary>
    public sealed partial class Robot
    {
        const string ImpactSetting = "atlasKineticImpacts";
        bool ImpactsRun => sapi.ObjectCache.ContainsKey("atlasphysics.impact.v1");

        IEnumerable<double> BeforeOldWorld()
        {
            var cfg = sapi.World.Config;
            Check("a world that was made with this version has impacts", cfg.GetBool(ImpactSetting) && ImpactsRun, $"the world says {cfg.GetAsBool(ImpactSetting)}, running {ImpactsRun}");
            cfg.RemoveAttribute(ImpactSetting);          // as a world is that was made before there were any
            yield return .2;
        }

        IEnumerable<double> AfterOldWorld()
        {
            var cfg = sapi.World.Config;
            Check("an old world has none until somebody switches them on", cfg.HasAttribute(ImpactSetting) && !cfg.GetBool(ImpactSetting) && !ImpactsRun, $"stands in the world {cfg.HasAttribute(ImpactSetting)}, says {cfg.GetAsBool(ImpactSetting)}, running {ImpactsRun}");
            yield return .1;
        }
    }
}
