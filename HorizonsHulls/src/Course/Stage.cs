using System;
using System.Collections.Generic;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// Where the moving parts of a picture are put. In the game every small drawing is painted once onto one sheet, and all that is put in a frame goes to the graphics card as one mesh, in one call, however much moves.
    /// On paper, for the page itself and without the game, the same calls are drawn at once.
    /// </summary>
    sealed class Stage : IDisposable
    {
        struct Thing { public string Key; public double Wide, High, X, Y, Turn, Sx, Sy; public Action<Brush> Draw; public double[] Tint, Points; }

        const int Across = 1024, Gap = 2; const float Step = .01f;
        readonly ICoreClientAPI capi; readonly Brush paper; readonly double scale; double left, top; float z;
        readonly List<Thing> things = new(); readonly Dictionary<string, (int X, int Y, int W, int H)> places = new(); readonly Dictionary<(char, double, bool), double> widths = new();
        ImageSurface sheet; Context pen; LoadedTexture art; int down = 256, nextX, nextY, row; bool painted; MeshData mesh; MeshRef sent; int room;

        public Stage(Brush paper) => this.paper = paper;
        public Stage(ICoreClientAPI capi, double scale) => (this.capi, this.scale) = (capi, scale);
        public void Here(double left, double top, double z) { (this.left, this.top, this.z) = (left, top, (float)z); things.Clear(); }

        // ------------------------------------------------------------ putting things

        /// <summary>Puts a small drawing with its middle at x, y. What is drawn has its middle at 0, 0 and is at most wide and high. The key says which drawing it is, and must differ when the drawing does.</summary>
        public void Put(string key, double wide, double high, Action<Brush> draw, double x, double y, double turn = 0, double[] tint = null, double sx = 1, double sy = 1)
        {
            if (paper == null) { things.Add(new Thing { Key = key, Wide = wide, High = high, Draw = draw, X = x, Y = y, Turn = turn, Tint = tint, Sx = sx, Sy = sy }); return; }
            paper.C.Save(); paper.C.Translate(x, y); paper.C.Rotate(turn * Math.PI / 180); paper.C.Scale(sx, sy);
            if (tint == null) draw(paper); else { paper.C.NewPath(); paper.C.Rectangle(-wide / 2, -high / 2, wide, high); paper.C.Clip(); paper.C.PushGroup(); draw(paper); var shape = paper.C.PopGroup(); paper.C.SetSourceRGBA(tint[0], tint[1], tint[2], tint[3]); paper.C.Mask(shape); shape.Dispose(); }
            paper.C.Restore();
        }
        public void Dot(double[] k, double x, double y, double r) { if (paper != null) paper.Dot(k, x, y, r); else Put("dot" + r.ToString("0.0"), 2 * r + 3, 2 * r + 3, b => b.Dot(Ink.White, 0, 0, r), x, y, 0, k); }
        /// <summary>A line through these places.</summary>
        public void Line(double[] k, double w, params double[] p)
        {
            if (paper != null) { paper.Line(k, w, p); return; }
            for (int i = 0; i + 3 < p.Length; i += 2) { double dx = p[i + 2] - p[i], dy = p[i + 3] - p[i + 1], len = Math.Sqrt(dx * dx + dy * dy); if (len > .05) Put("line" + w.ToString("0.0"), 8, w + 3, b => b.Rect(Ink.White, -6, -w / 2, 12, w), (p[i] + p[i + 2]) / 2, (p[i + 1] + p[i + 3]) / 2, Math.Atan2(dy, dx) * 180 / Math.PI, k, (len + w * .5) / 8); }
        }
        /// <summary>A flat shape without hollows, and a line round it.</summary>
        public void Shape(double[] fill, double[] edge, double w, params double[] p)
        {
            if (paper != null) { if (edge == null) paper.Fill(fill, p); else paper.Shape(fill, edge, w, p); return; }
            things.Add(new Thing { Points = p, Tint = fill, Sx = 1, Sy = 1 }); if (edge == null) return; var round = new double[p.Length + 2]; p.CopyTo(round, 0); (round[^2], round[^1]) = (p[0], p[1]); Line(edge, w, round);
        }
        public void Arrow(double[] k, double w, double x1, double y1, double x2, double y2)
        {
            if (paper != null) { paper.Arrow(k, w, x1, y1, x2, y2); return; }
            double dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy); if (len < 1.5) return; double a = Math.Atan2(dy, dx), h = Math.Min(w * 3.4, len * .7), t = Math.Min(w, h / 2), c = Math.Cos(a), s = Math.Sin(a);
            Line(k, Math.Max(.5, Math.Round(t * 2) / 2), x1, y1, x2 - c * h * .85, y2 - s * h * .85); Put("head", 24, 24, b => b.Fill(Ink.White, 10, 0, 10 - 20 * Math.Cos(.48), -20 * Math.Sin(.48), 10 - 20 * Math.Cos(.48), 20 * Math.Sin(.48)), x2 - c * h / 2, y2 - s * h / 2, a * 180 / Math.PI, k, h / 20, h / 20);
        }
        /// <summary>Words or figures that change all the time. They are put together from single letters, so that nothing new has to be painted.</summary>
        public void Say(string s, double x, double y, double size = 13, double[] k = null, double side = 0, bool bold = false)
        {
            if (paper != null) { paper.Say(s, x, y, size, k, side, bold); return; }
            if (pen == null) Fresh(); double Wide(char c) { if (!widths.TryGetValue((c, size, bold), out double w)) { pen.Save(); pen.IdentityMatrix(); widths[(c, size, bold)] = w = new Brush(pen).Wide(c.ToString(), size, bold); pen.Restore(); } return w; }
            double all = 0; foreach (char c in s) all += Wide(c); x -= all * side;
            foreach (char c in s) { double w = Wide(c); if (c != ' ') { char one = c; Put("say" + c + size.ToString("0.0") + bold, w + 6, size * 1.8, b => b.Plain(one.ToString(), -w / 2, size * .35, size, Ink.White, bold), x + w / 2, y - size * .35, 0, k ?? Ink.Text); } x += w; }
        }

        // ------------------------------------------------------------ the sheet and the mesh

        void Fresh() { pen?.Dispose(); sheet?.Dispose(); sheet = new ImageSurface(Format.Argb32, Across, down); pen = new Context(sheet); places.Clear(); nextX = nextY = Gap; row = 0; painted = true; Room("white", 4, 4, b => b.Rect(Ink.White, -4, -4, 8, 8), 1); }
        bool Room(string key, double wide, double high, Action<Brush> draw, double scale)
        {
            int w = Math.Max(1, (int)Math.Ceiling(wide * scale)), h = Math.Max(1, (int)Math.Ceiling(high * scale)); if (nextX + w + Gap > Across) (nextX, nextY, row) = (Gap, nextY + row + Gap, 0); if (nextY + h + Gap > down || w + 2 * Gap > Across) return false;
            pen.Save(); pen.NewPath(); pen.Rectangle(nextX, nextY, w, h); pen.Clip(); pen.Translate(nextX + w / 2.0, nextY + h / 2.0); pen.Scale(scale, scale); draw(new Brush(pen)); pen.Restore(); places[key] = (nextX, nextY, w, h); nextX += w + Gap; row = Math.Max(row, h); return painted = true;
        }

        /// <summary>Shows everything that was put since <see cref="Here"/>.</summary>
        public void Show()
        {
            if (things.Count == 0) return; if (pen == null) Fresh();
            // What has not been painted yet gets its place. When the sheet is full it begins anew with what is needed now, and is made larger if that is too much.
            for (int again = 0; again < 6; again++) { bool all = true; foreach (var t in things) if (t.Key != null && !places.ContainsKey(t.Key) && !Room(t.Key, t.Wide, t.High, t.Draw, scale)) { all = false; break; } if (all) break; if (again > 0) { if (down >= 4096) break; down *= 2; } Fresh(); }
            if (painted) { sheet.Flush(); if (art != null && art.Height != sheet.Height) { art.Dispose(); art = null; } art ??= new LoadedTexture(capi); capi.Gui.LoadOrUpdateCairoTexture(sheet, true, ref art); painted = false; }

            int corners = 0, turns = 0; foreach (var t in things) { int n = t.Points?.Length / 2 ?? 4; corners += n; turns += t.Points == null ? 6 : (n - 2) * 6; }
            if (mesh == null || corners * 6 > room) { sent?.Dispose(); sent = null; room = Math.Max(1536, corners * 9); mesh = new MeshData(room, room, false, true, true, false) { XyzStatic = false, UvStatic = false, RgbaStatic = false, IndicesStatic = false }; }
            int v = 0, i = 0; foreach (var t in things)
            {
                var k = t.Tint; double a = k?[3] ?? 1; byte r = Of((k?[0] ?? 1) * a), g = Of((k?[1] ?? 1) * a), b = Of((k?[2] ?? 1) * a), o = Of(a); z += Step; int first = v;
                if (t.Points != null)
                {
                    var (wx, wy, _, _) = places["white"]; for (int n = 0; n < t.Points.Length; n += 2) Corner(left + t.Points[n] * scale, top + t.Points[n + 1] * scale, wx + 2, wy + 2);
                    for (int n = 2; n < t.Points.Length / 2; n++) { Turn(first, first + n - 1, first + n); Turn(first, first + n, first + n - 1); } continue;       // seen from both sides, since a shape may be turned over
                }
                if (!places.TryGetValue(t.Key, out var p)) continue; double c = Math.Cos(t.Turn * Math.PI / 180), s = Math.Sin(t.Turn * Math.PI / 180), w = p.W / 2.0 * t.Sx, h = p.H / 2.0 * t.Sy, cx = left + t.X * scale, cy = top + t.Y * scale;
                void At(double x, double y, double u, double q) => Corner(cx + x * c - y * s, cy + x * s + y * c, u, q);
                At(-w, -h, p.X, p.Y); At(w, -h, p.X + p.W, p.Y); At(w, h, p.X + p.W, p.Y + p.H); At(-w, h, p.X, p.Y + p.H); if (t.Sx * t.Sy > 0) { Turn(first, first + 1, first + 2); Turn(first, first + 2, first + 3); } else { Turn(first, first + 2, first + 1); Turn(first, first + 3, first + 2); }
                void Corner(double x, double y, double u, double q) { int n = v * 3; mesh.xyz[n] = (float)x; mesh.xyz[n + 1] = (float)y; mesh.xyz[n + 2] = z; mesh.Uv[v * 2] = (float)(u / Across); mesh.Uv[v * 2 + 1] = (float)(q / down); n = v * 4; mesh.Rgba[n] = r; mesh.Rgba[n + 1] = g; mesh.Rgba[n + 2] = b; mesh.Rgba[n + 3] = o; v++; }
                void Turn(int x, int y, int q) { mesh.Indices[i] = x; mesh.Indices[i + 1] = y; mesh.Indices[i + 2] = q; i += 3; }
            }
            if (sent == null) { mesh.VerticesCount = mesh.VerticesMax; mesh.IndicesCount = mesh.IndicesMax; sent = capi.Render.UploadMesh(mesh); } mesh.VerticesCount = v; mesh.IndicesCount = i; capi.Render.UpdateMesh(sent, mesh);

            // The same as the game does for a picture in a window, only that every corner brings its own colour.
            var shader = capi.Render.GetEngineShader(EnumShaderProgram.Gui); capi.Render.GlToggleBlend(true, EnumBlendMode.PremultipliedAlpha);
            shader.Uniform("rgbaIn", White); shader.Uniform("extraGlow", 0); shader.Uniform("applyColor", 1); shader.Uniform("noTexture", 0f); shader.Uniform("overlayOpacity", 0f); shader.Uniform("normalShaded", 0); shader.BindTexture2D("tex2d", art.TextureId, 0);
            shader.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix); shader.UniformMatrix("modelViewMatrix", capi.Render.CurrentModelviewMatrix); capi.Render.RenderMesh(sent);
            shader.Uniform("applyColor", 0); capi.Render.GlToggleBlend(true);
        }
        static readonly Vec4f White = new(1, 1, 1, 1);
        static byte Of(double v) => (byte)Math.Clamp(v * 255 + .5, 0, 255);

        public void Dispose() { art?.Dispose(); art = null; sent?.Dispose(); sent = null; mesh = null; pen?.Dispose(); pen = null; sheet?.Dispose(); sheet = null; places.Clear(); things.Clear(); }
    }
}
