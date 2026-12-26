using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    /// <summary>Client side of the ship overview: asks, listens, and keeps the window. Without an open window it does nothing at all.</summary>
    public sealed class OverviewClient : ModSystem
    {
        ICoreClientAPI capi; IAtlasPhysicsApi atlas; IClientNetworkChannel net; OverviewWindow window;
        public OverviewWindow Window => window;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
        public override double ExecuteOrder() => .65;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api; atlas = api.ObjectCache.TryGetValue("atlasphysics.api", out var raw) ? raw as IAtlasPhysicsApi : null; if (atlas == null) return;
            foreach (Mark m in Enum.GetValues<Mark>()) api.Gui.Icons.CustomIcons["horizonshulls-over-" + m.ToString().ToLowerInvariant()] = (c, x, y, w, h, _) => { c.Save(); c.Translate(x, y); Art.Draw(c, m, w); c.Restore(); };
            net = api.Network.GetChannel(OverviewYard.Channel); net.SetMessageHandler<OverviewReport>(Take); net.SetMessageHandler<OverviewPlaces>(p => { if (window?.IsOpened() == true) window.Take(p); });
        }

        internal void Ask(OverviewAsk m) => net.SendPacket(m);
        /// <summary>For whoever has a ship at hand already, such as the helmsman's window.</summary>
        public void Open(string ship) { if (net != null && !string.IsNullOrEmpty(ship)) Ask(new OverviewAsk { Ship = ship, Open = true }); }

        void Take(OverviewReport r)
        {
            if (r.Gone) { if (window?.IsOpened() == true && window.Of(r)) window.TryClose(); return; }
            if (!r.Open) { if (window?.IsOpened() == true && window.Of(r)) window.Take(r); return; }
            window ??= new OverviewWindow(capi, this, atlas); window.Show(r);
        }

        public override void Dispose() { window?.Dispose(); base.Dispose(); }

        // ------------------------------------------------------------ what there is to draw

        /// <summary>A body in the picture, and the way from its own space into the hull's.</summary>
        internal static float[] Into(ISubGridBody of, ISubGridBody hull)
        {
            Vec3d P(double x, double y, double z) => hull.WorldToLocal(of.LocalToWorld(new Vec3d(x, y, z))); var o = P(0, 0, 0); var m = Mat4f.Create(); void Column(int c, Vec3d v) { m[c * 4] = (float)v.X; m[c * 4 + 1] = (float)v.Y; m[c * 4 + 2] = (float)v.Z; }
            Column(0, P(1, 0, 0) - o); Column(1, P(0, 1, 0) - o); Column(2, P(0, 0, 1) - o); Column(3, o); return m;
        }

        /// <summary>What is not launched yet the game finds by itself, block by block, the way the capstan would. The hull comes first.</summary>
        internal List<(ISubGridBody Body, float[] Place)> Models(int[] at)
        {
            var into = new List<(ISubGridBody, float[])>(); var o = new BlockPos(at[0], at[1], at[2], 0); if (!atlas.TryScanBuild(o, Gather.Reach, out var hull, out _)) return into; var ba = capi.World.BlockAccessor;
            foreach (var part in Gather.Follow(atlas, ba, hull).Prepend(hull))
            {
                var model = atlas.Model(part.Select(p => (p, ba.GetBlock(p))).ToList()); if (model == null) continue; var place = Mat4f.Create(); (place[12], place[13], place[14]) = (part[0].X - o.X, part[0].Y - o.Y, part[0].Z - o.Z); into.Add((model, place));
            }
            return into;
        }
    }
}
