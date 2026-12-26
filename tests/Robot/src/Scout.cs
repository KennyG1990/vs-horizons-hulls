using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HullsRobot
{
    /// <summary>Looks at the landscape round the spawn, to find a place worth filming. Writes one line for every fourth block: height, and what lies on top.</summary>
    public sealed partial class Robot
    {
        IEnumerable<double> Scout()
        {
            var ba = sapi.World.BlockAccessor; var sp = sapi.World.DefaultSpawnPosition.AsBlockPos; const int far = 512, step = 4; int n = 2 * far / step; var high = new short[n, n]; var top = new char[n, n]; int done = 0, all = 0; string file = Path.Combine(GamePaths.DataPath, "scout.txt");
            for (int bx = -far; bx < far; bx += 128) for (int bz = -far; bz < far; bz += 128)
            {
                int x0 = sp.X + bx, z0 = sp.Z + bz; all++; bool here = false; sapi.WorldManager.LoadChunkColumnPriority(x0 / 32, z0 / 32, (x0 + 127) / 32, (z0 + 127) / 32, new ChunkLoadOptions { KeepLoaded = false, OnLoaded = () => here = true });
                double t = 0; while (!here && t < 60) { yield return .05; t += .05; } if (!here) continue; done++;
                for (int x = 0; x < 128; x += step) for (int z = 0; z < 128; z += step)
                {
                    var p = new BlockPos(x0 + x, 0, z0 + z, 0); var map = ba.GetMapChunkAtBlockPos(p); if (map == null) continue; int i = p.Z % 32 * 32 + p.X % 32, ground = map.WorldGenTerrainHeightMap[i], rain = map.RainHeightMap[i];
                    p.Y = rain; bool wet = ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid(); var b = ba.GetBlock(p); int gx = (bx + far + x) / step, gz = (bz + far + z) / step; high[gx, gz] = (short)rain; top[gx, gz] = wet ? 'w' : rain > ground + 2 ? 't' : b.BlockMaterial == EnumBlockMaterial.Snow ? 's' : b.BlockMaterial == EnumBlockMaterial.Stone ? 'r' : 'g';
                }
                if (done % 8 == 0) Log($"  {done} of 64 seen");
            }
            using (var w = new StreamWriter(file)) { w.WriteLine(FormattableString.Invariant($"{sp.X} {sp.Z} {far} {step} {sapi.World.SeaLevel} {sapi.WorldManager.MapSizeY} {sapi.World.Seed}")); for (int z = 0; z < n; z++) w.WriteLine(string.Join(" ", Enumerable.Range(0, n).Select(x => high[x, z] + "" + (top[x, z] == 0 ? 'x' : top[x, z])))); }
            Check("the landscape was seen", done == all, $"{done} of {all} parts, written to {file}");
        }
    }
}
