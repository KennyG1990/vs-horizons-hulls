using System;
using System.Collections.Generic;
using System.Globalization;
using AtlasCore.Api;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Look
{
    /// <summary>The anchor on the ground and its rope, which always runs from the capstan to it.</summary>
    static class Anchor
    {
        static Vec3d At(ISubGridBody b)
        {
            if (!b.Tags.TryGetValue(Ship.AnchorTag, out var s) || s.Split(';') is not { Length: 4 } n) return null;
            double N(int i) => double.Parse(n[i], CultureInfo.InvariantCulture);
            return b.WorldToLocal(new Vec3d(N(0), N(1), N(2)));
        }

        public static IEnumerable<GridPart> Parts(ICoreClientAPI capi, Block block, int x, int y, int z)
        {
            float px = x + .5f, py = y + .35f, pz = z + .5f;
            yield return new GridPart
            {
                Mesh = Moving.Shape(capi, block, Moving.Own("anchor")),
                Update = (p, body, dt) =>
                {
                    var a = At(body);
                    if (p.Hidden = a == null) return;
                    // It lies in the world, not on the ship: undo the ship's own turning.
                    Mat4f.Identity(p.Matrix);
                    Mat4f.Translate(p.Matrix, p.Matrix, (float)a.X, (float)a.Y, (float)a.Z);
                    var ex = body.DirectionToLocal(new Vec3d(1, 0, 0)); var ey = body.DirectionToLocal(new Vec3d(0, 1, 0)); var ez = body.DirectionToLocal(new Vec3d(0, 0, 1));
                    Mat4f.Mul(p.Matrix, p.Matrix, new[] { (float)ex.X, (float)ex.Y, (float)ex.Z, 0, (float)ey.X, (float)ey.Y, (float)ey.Z, 0, (float)ez.X, (float)ez.Y, (float)ez.Z, 0, 0, 0, 0, 1 });
                    Mat4f.Translate(p.Matrix, p.Matrix, -.5f, 0, -.5f);
                }
            };
            var line = Skin.Empty(8);
            Skin.Rope(line, new Vec3f(0, 0, 0), new Vec3f(0, 1, 0), Cloth.Texture(capi, block, "rope"), .08f);
            yield return new GridPart
            {
                Mesh = line,
                Update = (p, body, dt) =>
                {
                    var a = At(body);
                    if (p.Hidden = a == null) return;
                    var top = body.DirectionToLocal(new Vec3d(0, .9, 0));
                    var d = new Vec3f((float)(a.X + top.X - px), (float)(a.Y + top.Y - py), (float)(a.Z + top.Z - pz)); float len = Math.Max(.01f, d.Length()); d = d * (1 / len);
                    var s = Math.Abs(d.Y) > .99f ? new Vec3f(1, 0, 0) : new Vec3f(0, 1, 0).Cross(d); s.Normalize(); var t = s.Cross(d);
                    var m = new[] { s.X, s.Y, s.Z, 0, d.X * len, d.Y * len, d.Z * len, 0, t.X, t.Y, t.Z, 0, px, py, pz, 1 };
                    for (int i = 0; i < 16; i++) p.Matrix[i] = m[i];
                }
            };
        }
    }
}
