using System.Runtime.InteropServices;
using Cairo;
using OpenTK.Graphics.OpenGL;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace Stage;

/// <summary>As much of the game as a window needs: a graphics card, its GUI shader, its textures, and the mouse. The window elements themselves are the game's own.</summary>
public sealed class Theatre
{
    public readonly int Wide, High; public readonly ICoreClientAPI Api; public readonly Fake Capi, Render, Gui, Input, World;
    readonly NativeWindow window; readonly int program, screen, screenColour; readonly Dictionary<string, int> places = new(); readonly Stack<ElementBounds?> cuts = new(); readonly VaoRef quad; FrameBufferRef? into; readonly string game;
    readonly double[] lens = new double[16]; readonly Stack<double[]> view = new(); public int MouseX, MouseY; public int Meshes;

    public Theatre(string game, int wide, int high)
    {
        (this.game, Wide, High) = (game, wide, high); window = new NativeWindow(new NativeWindowSettings { StartVisible = false, ClientSize = new(64, 64), APIVersion = new(3, 3), Profile = ContextProfile.Core, Title = "stage" }); window.MakeCurrent(); RuntimeEnv.MainThreadId = Environment.CurrentManagedThreadId; RuntimeEnv.GUIScale = 1;
        program = Shader("gui"); GL.UseProgram(program); (screen, screenColour) = Buffer(wide, high); GL.Enable(EnableCap.DepthTest); GL.DepthFunc(DepthFunction.Lequal); GL.Enable(EnableCap.Blend); GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        (Api, Capi) = Fake.Of<ICoreClientAPI>(); var (render, r) = Fake.Of<IRenderAPI>(); var (gui, g) = Fake.Of<IGuiAPI>(); var (input, i) = Fake.Of<IInputAPI>(); var (world, w) = Fake.Of<IClientWorldAccessor>(); (Render, Gui, Input, World) = (r, g, i, w); var (log, l) = Fake.Of<ILogger>(); var (assets, s) = Fake.Of<IAssetManager>(); var (events, e) = Fake.Of<IClientEventAPI>(); var (settings, _) = Fake.Of<ISettings>();
        foreach (string n in new[] { "Warning", "Error", "Notification" }) l.Does[n] = a => { Console.WriteLine($"[log] {n}: {string.Join(" ", a.Select(x => x is object[] o ? string.Join(",", o) : x))}"); return null; };
        foreach (var (n, v) in new (string, object)[] { ("Render", render), ("Gui", gui), ("Input", input), ("World", world), ("Logger", log), ("Assets", assets), ("Event", events), ("Settings", settings), ("Side", EnumAppSide.Client), ("ObjectCache", new Dictionary<string, object>()) }) Capi.Does[n] = _ => v; w.Does["Logger"] = _ => log; w.Does["Side"] = _ => EnumAppSide.Client; w.Does["Api"] = _ => Api; e.Does["EnqueueMainThreadTask"] = a => { ((Action)a[0]!)(); return null; };
        System.Func<object?[], object?> asset = a => { var loc = (AssetLocation)a[0]!; string f = System.IO.Path.Combine(game, "assets", loc.Domain, loc.Path); if (!File.Exists(f)) return null; var (it, k) = Fake.Of<IAsset>(); k.Does["ToBitmap"] = _ => new BitmapExternal(new MemoryStream(File.ReadAllBytes(f)), log); k.Does["Data"] = _ => File.ReadAllBytes(f); k.Does["Location"] = _ => loc; return it; }; s.Does["TryGet"] = asset; s.Does["Get"] = asset;
        r.Does["BitmapCreateFromPng"] = a => new BitmapExternal(new MemoryStream((byte[])a[0]!), log);

        // the mouse and the keyboard
        i.Does["MouseX"] = _ => MouseX; i.Does["MouseY"] = _ => MouseY; i.Does["KeyboardKeyStateRaw"] = i.Does["KeyboardKeyState"] = _ => new bool[512];

        // textures
        var paper = new Room(wide, high); g.Does["WindowBounds"] = _ => paper; var icons = new IconUtil(Api); g.Does["Icons"] = _ => icons; var text = new TextTextureUtil(Api); g.Does["TextTexture"] = _ => text; g.Does["LoadedGuis"] = g.Does["OpenedGuis"] = _ => new List<GuiDialog>();
        g.Does["LoadCairoTexture"] = a => Upload((ImageSurface)a[0]!); g.Does["LoadOrUpdateCairoTexture"] = a => { var c = (ImageSurface)a[0]!; var t = (LoadedTexture)a[2]!; if (t.TextureId != 0) GL.DeleteTexture(t.TextureId); (t.TextureId, t.Width, t.Height) = (Upload(c), c.Width, c.Height); return null; }; g.Does["DeleteTexture"] = r.Does["GLDeleteTexture"] = a => { GL.DeleteTexture((int)a[0]!); return null; };
        g.Does["CreateCompo"] = a => { ((ElementBounds)a[1]!).ParentBounds ??= paper; var c = (GuiComposer)Activator.CreateInstance(typeof(GuiComposer), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new object?[] { Api, a[1], a[0] }, null)!; var hold = typeof(GuiComposer).GetField("composerManager", (System.Reflection.BindingFlags)62)!; hold.SetValue(c, typeof(Fake).GetMethod("Any")!.MakeGenericMethod(hold.FieldType).Invoke(null, null)); return c; };

        // drawing flat things
        quad = Mesh(QuadMesh()); Identity(); r.Does["FrameWidth"] = _ => wide; r.Does["FrameHeight"] = _ => high; var prog = Program(); r.Does["CurrentActiveShader"] = _ => prog; r.Does["ScissorStack"] = _ => new Stack<ElementBounds>(cuts.Where(c => c != null).Reverse()!);
        r.Does["GlPushMatrix"] = _ => { view.Push((double[])view.Peek().Clone()); return null; }; r.Does["GlPopMatrix"] = _ => { view.Pop(); return null; }; r.Does["GlTranslate"] = a => { Mat4d.Translate(view.Peek(), view.Peek(), Convert.ToDouble(a[0]), Convert.ToDouble(a[1]), Convert.ToDouble(a[2])); return null; };
        r.Does["GlScale"] = a => { Mat4d.Scale(view.Peek(), view.Peek(), new[] { Convert.ToDouble(a[0]), Convert.ToDouble(a[1]), Convert.ToDouble(a[2]) }); return null; }; r.Does["GlRotate"] = a => { Mat4d.Rotate(view.Peek(), view.Peek(), Convert.ToDouble(a[0]) * Math.PI / 180, new[] { Convert.ToDouble(a[1]), Convert.ToDouble(a[2]), Convert.ToDouble(a[3]) }); return null; };
        r.Does["Render2DTexture"] = r.Does["RenderTexture"] = a => { Flat(a, false); return null; }; r.Does["Render2DTexturePremultipliedAlpha"] = a => { Flat(a, true); return null; }; r.Does["Render2DLoadedTexture"] = a => { var t = (LoadedTexture)a[0]!; Flat(new[] { t.TextureId, a[1], a[2], (float)t.Width, (float)t.Height, a[3], a[4] }, false); return null; };
        r.Does["GlToggleBlend"] = a => { if (!(bool)a[0]!) { GL.Disable(EnableCap.Blend); return null; } GL.Enable(EnableCap.Blend); GL.BlendFunc((EnumBlendMode)a[1]! == EnumBlendMode.PremultipliedAlpha ? BlendingFactor.One : BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha); return null; };
        r.Does["PushScissor"] = a => { cuts.Push((ElementBounds?)a[0]); Cut(); return null; }; r.Does["PopScissor"] = _ => { cuts.Pop(); Cut(); return null; }; r.Does["GlScissorFlag"] = a => { if ((bool)a[0]!) GL.Enable(EnableCap.ScissorTest); else GL.Disable(EnableCap.ScissorTest); return null; }; r.Does["GlScissor"] = a => { GL.Scissor((int)a[0]!, (int)a[1]!, (int)a[2]!, (int)a[3]!); return null; };
        r.Does["GLDepthMask"] = a => { GL.DepthMask((bool)a[0]!); return null; }; r.Does["GLEnableDepthTest"] = _ => { GL.Enable(EnableCap.DepthTest); return null; }; r.Does["GlDisableCullFace"] = _ => { GL.Disable(EnableCap.CullFace); return null; }; r.Does["GlEnableCullFace"] = _ => { GL.Enable(EnableCap.CullFace); return null; }; r.Does["GlViewport"] = a => { GL.Viewport((int)a[0]!, (int)a[1]!, (int)a[2]!, (int)a[3]!); return null; };

        // drawing off screen, and meshes
        r.Does["CreateFrameBuffer"] = a => { var f = (FramebufferAttrs)a[0]!; var (id, colour) = Buffer(f.Width, f.Height); GL.DepthFunc(DepthFunction.Less); Bind(); return new FrameBufferRef { FboId = id, Width = f.Width, Height = f.Height, ColorTextureIds = new[] { colour } }; };
        r.Does["get_CurrentFrameBuffer"] = _ => into; r.Does["set_CurrentFrameBuffer"] = a => { into = (FrameBufferRef?)a[0]; Bind(); if (into != null) GL.Viewport(0, 0, into.Width, into.Height); return null; };          // as in the game: going back to the screen leaves the viewport as it was
        r.Does["ClearFrameBuffer"] = a => { var c = (float[])a[1]!; GL.ClearColor(c[0], c[1], c[2], c[3]); GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit); return null; }; r.Does["DestroyFrameBuffer"] = a => { var f = (FrameBufferRef)a[0]!; GL.DeleteTexture(f.ColorTextureIds[0]); GL.DeleteFramebuffer(f.FboId); return null; };
        r.Does["UploadMultiTextureMesh"] = a => { var m = (MeshData)a[0]!; Meshes++; return new MultiTextureMeshRef(new MeshRef[] { Mesh(m) }, new[] { m.TextureIds.Length > 0 ? m.TextureIds[0] : 0 }); };
        r.Does["RenderMultiTextureMesh"] = a => { var m = (MultiTextureMeshRef)a[0]!; for (int k = 0; k < m.meshrefs.Length; k++) { GL.BindTexture(TextureTarget.Texture2D, m.textureids[k]); ((VaoRef)m.meshrefs[k]).Draw(); } return null; };
    }

    sealed class Room : ElementBounds { readonly int w, h; public Room(int w, int h) { (this.w, this.h) = (w, h); IsWindowBounds = true; Initialized = true; } public override double relX => 0; public override double relY => 0; public override double absX => 0; public override double absY => 0; public override double renderX => 0; public override double renderY => 0; public override double drawX => 0; public override double drawY => 0; public override double OuterWidth => w; public override double OuterHeight => h; public override double InnerWidth => w; public override double InnerHeight => h; public override int OuterWidthInt => w; public override int OuterHeightInt => h; public override bool RequiresRecalculation => false; public override void CalcWorldBounds() { } }

    void Bind() => GL.BindFramebuffer(FramebufferTarget.Framebuffer, into?.FboId ?? screen);
    void Cut() { if (cuts.Count == 0 || cuts.Peek() is not { } b) { GL.Disable(EnableCap.ScissorTest); return; } GL.Enable(EnableCap.ScissorTest); GL.Scissor((int)b.renderX, (int)((into?.Height ?? High) - b.renderY - b.InnerHeight), (int)b.InnerWidth, (int)b.InnerHeight); }

    (int Id, int Colour) Buffer(int w, int h)
    {
        int id = GL.GenFramebuffer(); GL.BindFramebuffer(FramebufferTarget.Framebuffer, id); int Tex(PixelInternalFormat f, PixelFormat p) { int t = GL.GenTexture(); GL.BindTexture(TextureTarget.Texture2D, t); GL.TexImage2D(TextureTarget.Texture2D, 0, f, w, h, 0, p, PixelType.Float, 0); foreach (var n in new[] { TextureParameterName.TextureMinFilter, TextureParameterName.TextureMagFilter }) GL.TexParameter(TextureTarget.Texture2D, n, (int)All.Linear); foreach (var n in new[] { TextureParameterName.TextureWrapS, TextureParameterName.TextureWrapT }) GL.TexParameter(TextureTarget.Texture2D, n, (int)All.ClampToEdge); return t; }
        int colour = Tex(PixelInternalFormat.Rgba8, PixelFormat.Rgba), depth = Tex(PixelInternalFormat.DepthComponent32, PixelFormat.DepthComponent); GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, colour, 0); GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, depth, 0);
        if (GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) != FramebufferErrorCode.FramebufferComplete) throw new Exception("frame buffer"); return (id, colour);
    }

    static int Upload(ImageSurface s) { s.Flush(); int t = GL.GenTexture(); GL.BindTexture(TextureTarget.Texture2D, t); GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)All.Linear); GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)All.Linear); GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, s.Width, s.Height, 0, PixelFormat.Bgra, PixelType.UnsignedByte, s.DataPtr); return t; }
    /// <summary>A texture from pixels, red green blue alpha.</summary>
    public int Upload(byte[] rgba, int w, int h) { int t = GL.GenTexture(); GL.BindTexture(TextureTarget.Texture2D, t); GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)All.Nearest); GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)All.Nearest); GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba8, w, h, 0, PixelFormat.Rgba, PixelType.UnsignedByte, rgba); return t; }

    // ------------------------------------------------------------ the game's shader, from its own files

    int Shader(string name)
    {
        string Read(string f) { var said = new System.Text.StringBuilder(); foreach (string line in File.ReadAllLines(f)) { if (line.TrimStart().StartsWith("#include")) said.AppendLine(Read(System.IO.Path.Combine(game, "assets/game/shaderincludes", line.Trim()[8..].Trim()))); else said.AppendLine(line); } return said.ToString(); }
        int One(ShaderType t, string end) { string s = Read(System.IO.Path.Combine(game, "assets/game/shaders", name + end)); int at = s.IndexOf('\n', s.IndexOf("#version", StringComparison.Ordinal)); s = s[..(at + 1)] + "#define MAXANIMATEDELEMENTS 36\n#define SHADOWQUALITY 0\n#define SSAOLEVEL 0\n#define GODRAYS 0\n#define BLOOM 0\n#define DYNLIGHTS 0\n#define FXAA 0\n#define USESSBO 0\n" + s[(at + 1)..]; int id = GL.CreateShader(t); GL.ShaderSource(id, s); GL.CompileShader(id); if (GL.GetShaderInfoLog(id) is { Length: > 0 } log) Console.WriteLine($"[shader] {name}{end}: {log.Trim()}"); return id; }
        int p = GL.CreateProgram(); GL.AttachShader(p, One(ShaderType.VertexShader, ".vsh")); GL.AttachShader(p, One(ShaderType.FragmentShader, ".fsh")); GL.LinkProgram(p); GL.GetProgram(p, GetProgramParameterName.LinkStatus, out int ok); if (ok == 0) throw new Exception(GL.GetProgramInfoLog(p)); return p;
    }

    int At(string n) => places.TryGetValue(n, out int p) ? p : places[n] = GL.GetUniformLocation(program, n);
    IShaderProgram Program()
    {
        var (it, f) = Fake.Of<IShaderProgram>(); f.Does["Uniform"] = a => { int p = At((string)a[0]!); if (p < 0) throw new Exception("the game's shader has no " + a[0]); switch (a[1]) { case float x when a.Length == 2: GL.Uniform1(p, x); break; case int x: GL.Uniform1(p, x); break; case Vec4f v: GL.Uniform4(p, v.X, v.Y, v.Z, v.W); break; case Vec3f v: GL.Uniform3(p, v.X, v.Y, v.Z); break; case float when a.Length == 4: GL.Uniform3(p, (float)a[1]!, (float)a[2]!, (float)a[3]!); break; default: throw new Exception("uniform " + a[0]); } return null; };
        f.Does["UniformMatrix"] = a => { int p = At((string)a[0]!); if (p < 0) throw new Exception("the game's shader has no " + a[0]); GL.UniformMatrix4(p, 1, false, (float[])a[1]!); return null; }; f.Does["BindTexture2D"] = a => { GL.BindTexture(TextureTarget.Texture2D, (int)a[1]!); return null; }; return it;
    }

    // ------------------------------------------------------------ meshes, flat and other

    sealed class VaoRef(int vao, int count) : MeshRef { public override bool Initialized => true; public void Draw() { GL.BindVertexArray(vao); GL.DrawElements(PrimitiveType.Triangles, count, DrawElementsType.UnsignedInt, 0); } }
    static MeshData QuadMesh() { var m = new MeshData(4, 6, false, true, true, true); foreach (var (x, y) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }) m.AddVertexWithFlags(x, y, 0, (x + 1) / 2, (y + 1) / 2, -1, 0); foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.AddIndex(i); return m; }
    static VaoRef Mesh(MeshData m)
    {
        int vao = GL.GenVertexArray(); GL.BindVertexArray(vao); int n = m.VerticesCount; void Buffer<T>(int at, T[] data, int length, Action how) where T : struct { int b = GL.GenBuffer(); GL.BindBuffer(BufferTarget.ArrayBuffer, b); GL.BufferData(BufferTarget.ArrayBuffer, length * Marshal.SizeOf<T>(), data, BufferUsageHint.StaticDraw); how(); GL.EnableVertexAttribArray(at); }
        Buffer(0, m.xyz, n * 3, () => GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 0, 0)); Buffer(1, m.Uv, n * 2, () => GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, false, 0, 0)); Buffer(2, m.Rgba, n * 4, () => GL.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, 0, 0)); Buffer(3, m.Flags, n, () => GL.VertexAttribIPointer(3, 1, VertexAttribIntegerType.Int, 0, 0));
        int e = GL.GenBuffer(); GL.BindBuffer(BufferTarget.ElementArrayBuffer, e); GL.BufferData(BufferTarget.ElementArrayBuffer, m.IndicesCount * 4, m.Indices, BufferUsageHint.StaticDraw); GL.BindVertexArray(0); return new VaoRef(vao, m.IndicesCount);
    }

    void Identity() { view.Clear(); view.Push(Mat4d.Create()); Mat4d.Ortho(lens, 0, Wide, High, 0, .4, 20001); Mat4d.Translate(view.Peek(), view.Peek(), 0, 0, -19849); }
    static float[] F(double[] m) => m.Select(v => (float)v).ToArray();

    void Flat(object?[] a, bool pre)
    {
        int tex = (int)a[0]!; double x, y, w, h; int k; if (a[1] is ElementBounds b) { (x, y, w, h) = ((int)b.renderX, (int)b.renderY, b.OuterWidthInt, b.OuterHeightInt); k = 2; } else { (x, y, w, h) = (Convert.ToDouble(a[1]), Convert.ToDouble(a[2]), Convert.ToDouble(a[3]), Convert.ToDouble(a[4])); k = 5; if (pre) (x, y) = ((int)x, (int)y); }
        double z = Convert.ToDouble(a[k]); var c = a[k + 1] as Vec4f ?? new Vec4f(1, 1, 1, 1); if (pre) GL.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        GL.Uniform4(At("rgbaIn"), c.X, c.Y, c.Z, c.W); foreach (var (n, v) in new[] { ("extraGlow", 0), ("applyColor", 0), ("normalShaded", 0) }) GL.Uniform1(At(n), v); GL.Uniform1(At("noTexture"), 0f); GL.Uniform1(At("overlayOpacity"), 0f); GL.BindTexture(TextureTarget.Texture2D, tex);
        var m = (double[])view.Peek().Clone(); Mat4d.Translate(m, m, x, y, z); Mat4d.Scale(m, m, new[] { w / 2, h / 2, 0 }); Mat4d.Translate(m, m, 1, 1, 0); GL.UniformMatrix4(At("projectionMatrix"), 1, false, F(lens)); GL.UniformMatrix4(At("modelViewMatrix"), 1, false, F(m)); quad.Draw(); if (pre) GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
    }

    /// <summary>One frame of the screen with this window on it. Red green blue alpha, from the upper left corner.</summary>
    public byte[] Frame(GuiDialog d, float dt = .05f)
    {
        into = null; Bind(); GL.Viewport(0, 0, Wide, High); GL.Disable(EnableCap.ScissorTest); GL.DepthMask(true); GL.ClearColor(.36f, .45f, .5f, 1); GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit); Identity(); d.OnRenderGUI(dt); if (GL.GetInteger(GetPName.DepthFunc) != (int)DepthFunction.Lequal || into != null || !GL.IsEnabled(EnableCap.Blend) || GL.IsEnabled(EnableCap.ScissorTest) || view.Count != 1 || cuts.Count != 0) throw new Exception("the window leaves the graphics card in another state than it found it"); while (GL.GetError() is var e and not ErrorCode.NoError) Console.WriteLine("[gl] " + e);
        var px = new byte[Wide * High * 4]; GL.BindFramebuffer(FramebufferTarget.Framebuffer, screen); GL.ReadPixels(0, 0, Wide, High, PixelFormat.Rgba, PixelType.UnsignedByte, px); var up = new byte[px.Length]; for (int y = 0; y < High; y++) Array.Copy(px, (High - 1 - y) * Wide * 4, up, y * Wide * 4, Wide * 4); return up;
    }
    public void Save(byte[] px, string file) { using var bmp = new SkiaSharp.SKBitmap(Wide, High, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Opaque); Marshal.Copy(px, 0, bmp.GetPixels(), px.Length); using var f = File.Create(file); bmp.Encode(f, SkiaSharp.SKEncodedImageFormat.Png, 95); }
}
