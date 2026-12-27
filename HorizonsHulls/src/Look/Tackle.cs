using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>What a line is made fast with: an iron plate on the wood, a hook on it, and in the hook the eye at the end of the line.</summary>
    public static class Tackle
    {
        /// <summary>Hangs the last point of a line, which lies on the wood, into a hook there. The line then ends at its eye.</summary>
        public static void Hook(MeshData m, List<Vec3f> line, Vec3f ahead, TextureAtlasPosition iron, TextureAtlasPosition rope, float thick)
        {
            const float Wire = .034f, Round = .066f, High = .05f, Loop = .058f; if (line.Count < 2) return;
            var foot = line[^1]; var up = new Vec3f(0, 1, 0); var under = foot + up * (High + Round - Wire / 2 - thick * .35f); var pull = line[^2] - under; float len = pull.Length(); if (len < .5f) return; pull *= 1 / len;
            Plate(m, foot, ahead * (Round + .045f), ahead.Cross(up) * .055f, .014f, iron);
            var bow = new List<Vec3f> { foot - ahead * Round }; for (int i = 0; i <= 8; i++) { float a = GameMath.PI * i / 8; bow.Add(foot + ahead * (-Round * MathF.Cos(a)) + up * (High + Round * MathF.Sin(a))); }
            bow.Add(foot + ahead * (Round * 1.25f) + up * (High * .4f)); Skin.Cord(m, bow, iron, Wire, true);
            // The eye stands across the iron and leans the way the line pulls.
            var flat = ahead - pull * ahead.Dot(pull); flat.Normalize(); var side = flat.Cross(pull); var mid = under + pull * Loop; var eye = new List<Vec3f>();
            for (int i = 0; i <= 10; i++) { float a = GameMath.TWOPI * i / 10; eye.Add(mid + pull * (Loop * MathF.Cos(a)) + side * (Loop * .8f * MathF.Sin(a))); }
            Skin.Cord(m, eye, rope, thick * .75f);
            var end = under + pull * (Loop * 2); Skin.Cord(m, new[] { end - pull * .02f, end + pull * .1f }, rope, thick * 1.4f); line[^1] = end;
        }

        static void Plate(MeshData m, Vec3f mid, Vec3f a, Vec3f b, float high, TextureAtlasPosition iron)
        {
            var top = new Vec3f(0, high, 0); Vec3f P(int i, bool up) => mid + a * (i is 0 or 3 ? -1 : 1) + b * (i < 2 ? -1 : 1) + (up ? top : new Vec3f());
            void Side(Vec3f p, Vec3f q, Vec3f r, Vec3f s, Vec3f n, float u, float v) => Skin.Quad(m, new[] { p, q, r, s }, new[] { n, n, n, n }, iron, 0, 0, u, v);
            var normal = (P(1, true) - P(0, true)).Cross(P(3, true) - P(0, true)); if (normal.Y > 0) Side(P(0, true), P(1, true), P(2, true), P(3, true), new Vec3f(0, 1, 0), .5f, .25f); else Side(P(3, true), P(2, true), P(1, true), P(0, true), new Vec3f(0, 1, 0), .5f, .25f);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4; var out_ = (P(i, false) + P(j, false)) * .5f - mid; if ((P(j, false) - P(i, false)).Cross(top).Dot(out_) > 0) Side(P(i, false), P(j, false), P(j, true), P(i, true), out_, .5f, .05f); else Side(P(j, false), P(i, false), P(i, true), P(j, true), out_, .5f, .05f);
            }
        }
    }
}
