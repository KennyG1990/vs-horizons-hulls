using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Cairo;
using HorizonsHulls.Course;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace CoursePaper
{
    /// <summary>Stands in for any interface of the game: answers what it was told to, and nothing else.</summary>
    public class Stand : DispatchProxy
    {
        public Dictionary<string, System.Func<object[], object>> Says = new(); public static readonly HashSet<string> Asked = new();
        protected override object Invoke(MethodInfo m, object[] a) { if (Says.TryGetValue(m.Name, out var f)) return f(a); Asked.Add(m.DeclaringType.Name + "." + m.Name); return m.ReturnType.IsValueType && m.ReturnType != typeof(void) ? Activator.CreateInstance(m.ReturnType) : null; }
        public static T For<T>(params (string, System.Func<object[], object>)[] says) where T : class { var p = Create<T, Stand>(); foreach (var (n, f) in says) ((Stand)(object)p).Says[n] = f; return p; }
    }

    static class Paper
    {
        static readonly Dictionary<int, ImageSurface> textures = new(); static int next; static Context screen; static readonly List<string> trouble = new(); static readonly Stack<ElementBounds> scissors = new(); static int uploads, draws;
        static ICoreClientAPI capi; static bool Split; static string outTo; static int mouseX = -1, mouseY = -1;

        static ImageSurface Copy(ImageSurface s) { s.Flush(); var c = new ImageSurface(Format.Argb32, s.Width, s.Height); using var x = new Context(c); x.Operator = Operator.Source; x.SetSourceSurface(s, 0, 0); x.Paint(); c.Flush(); return c; }
        static void Texture(int id, float x, float y, float w, float h, Vec4f k)
        {
            draws++; if (screen == null || !textures.TryGetValue(id, out var t)) { if (screen != null) trouble.Add("a texture was shown that is not there: " + id); return; }
            screen.Save(); screen.Translate(x, y); screen.Scale(w / t.Width, h / t.Height); if (k == null) { screen.SetSourceSurface(t, 0, 0); screen.Paint(); } else { double a = Math.Max(1e-6, k.A); screen.SetSourceRGBA(k.R / a, k.G / a, k.B / a, a); using var p = new SurfacePattern(t); screen.Mask(p); } screen.Restore();
        }

        sealed class Sent : MeshRef { public MeshData Data; public override bool Initialized => true; public override void Dispose() { if (Disposed) trouble.Add("a mesh was thrown away twice"); if (!Disposed) meshes--; base.Dispose(); } }
        static int meshes, bound; static float coloured; static Vec4f all4;
        /// <summary>What the graphics card does with a mesh in a window: every triangle that is turned to the front, with its piece of the texture times the colour of its corners. Nothing may lie below what was drawn before it.</summary>
        static void Mesh(Sent sent)
        {
            draws++; var m = sent.Data; if (coloured != 1) trouble.Add("a mesh without the colours of its corners"); if (sent.Disposed) trouble.Add("a mesh was shown after it was thrown away"); if (screen == null) return; if (!textures.TryGetValue(bound, out var t)) { trouble.Add("a mesh was shown without its texture"); return; }
            (double X, double Y) P(int i) => (m.xyz[i * 3], m.xyz[i * 3 + 1]); (double U, double V) T(int i) => (m.Uv[i * 2] * t.Width, m.Uv[i * 2 + 1] * t.Height); bool Front(int a, int b, int c) { var (p, q, o) = (P(a), P(b), P(c)); return (q.X - p.X) * (o.Y - p.Y) - (q.Y - p.Y) * (o.X - p.X) > 0; }
            float deep = float.MinValue; screen.Save(); screen.Antialias = Antialias.Best;
            for (int i = 0; i < m.IndicesCount; i += 3)
            {
                int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2]; float z = m.xyz[a * 3 + 2]; if (z < deep) trouble.Add("something lies below what was drawn before it"); deep = z; bool solid = T(a) == T(b); double al = Math.Max(1e-6, m.Rgba[a * 4 + 3] / 255.0); void Ink() => screen.SetSourceRGBA(m.Rgba[a * 4] / 255.0 / al, m.Rgba[a * 4 + 1] / 255.0 / al, m.Rgba[a * 4 + 2] / 255.0 / al, al);
                if (solid) { if (!Front(a, b, c)) continue; screen.Save(); screen.NewPath(); screen.MoveTo(P(a).X, P(a).Y); screen.LineTo(P(b).X, P(b).Y); screen.LineTo(P(c).X, P(c).Y); screen.ClosePath(); screen.Antialias = Antialias.None; Ink(); screen.Fill(); screen.Restore(); continue; }
                int first = Math.Min(a, Math.Min(b, c)), d = first + 3; i += 3; if (!Front(a, b, c)) { if (Math.Abs((P(first + 1).X - P(first).X) * (P(d).Y - P(first).Y) - (P(first + 1).Y - P(first).Y) * (P(d).X - P(first).X)) > .01) trouble.Add("a drawing shows its back"); continue; }
                var (p0, p1, p3) = (P(first), P(first + 1), P(d)); var (t0, t2) = (T(first), T(first + 2)); double w = t2.U - t0.U, h = t2.V - t0.V; screen.Save(); screen.Transform(new Matrix((p1.X - p0.X) / w, (p1.Y - p0.Y) / w, (p3.X - p0.X) / h, (p3.Y - p0.Y) / h, p0.X, p0.Y)); screen.NewPath(); screen.Rectangle(0, 0, w, h); screen.Clip();
                if (m.Rgba[a * 4] == 255 && m.Rgba[a * 4 + 1] == 255 && m.Rgba[a * 4 + 2] == 255 && m.Rgba[a * 4 + 3] == 255) { screen.SetSourceSurface(t, -(int)Math.Round(t0.U), -(int)Math.Round(t0.V)); screen.Paint(); } else { using var pat = new SurfacePattern(t); pat.Matrix = new Matrix(1, 0, 0, 1, Math.Round(t0.U), Math.Round(t0.V)); Ink(); screen.Mask(pat); } screen.Restore();
            }
            screen.Restore();
        }
        static MeshData Same(MeshData d) => new(d.VerticesMax, d.IndicesMax, false, true, true, false) { xyz = (float[])d.xyz.Clone(), Uv = (float[])d.Uv.Clone(), Rgba = (byte[])d.Rgba.Clone(), Indices = (int[])d.Indices.Clone(), VerticesCount = d.VerticesCount, IndicesCount = d.IndicesCount };

        static ICoreClientAPI Client(string game, string mod)
        {
            var log = Stand.For<ILogger>(("Warning", a => { trouble.Add("warning: " + a[0]); return null; }), ("Error", a => { trouble.Add("error: " + a[0]); return null; }));
            var render = Stand.For<IRenderAPI>(("get_ScissorStack", _ => scissors), ("GlPushMatrix", _ => { screen?.Save(); return null; }), ("GlPopMatrix", _ => { screen?.Restore(); return null; }), ("GlTranslate", a => { screen?.Translate(Convert.ToDouble(a[0]), Convert.ToDouble(a[1])); return null; }), ("GlRotate", a => { screen?.Rotate(Convert.ToDouble(a[0]) * Math.PI / 180); return null; }),
                ("Render2DTexturePremultipliedAlpha", a => { if (a.Length == 7) Texture((int)a[0], (int)Convert.ToSingle(a[1]), (int)Convert.ToSingle(a[2]), Convert.ToSingle(a[3]), Convert.ToSingle(a[4]), a[6] as Vec4f); return null; }), ("Render2DTexture", a => { if (a.Length == 7) Texture((int)a[0], Convert.ToSingle(a[1]), Convert.ToSingle(a[2]), Convert.ToSingle(a[3]), Convert.ToSingle(a[4]), a[6] as Vec4f); return null; }));
            var shader = Stand.For<IShaderProgram>(("Uniform", a => { if ((string)a[0] == "applyColor") coloured = Convert.ToSingle(a[1]); return null; }), ("BindTexture2D", a => { bound = (int)a[1]; return null; })); var says = ((Stand)(object)render).Says; var flat = new float[16]; says["GetEngineShader"] = _ => shader; says["get_CurrentProjectionMatrix"] = says["get_CurrentModelviewMatrix"] = _ => flat;
            says["UploadMesh"] = a => { meshes++; return new Sent { Data = Same((MeshData)a[0]) }; }; says["UpdateMesh"] = a => { var to = ((Sent)a[0]).Data; var d = (MeshData)a[1]; if (d.VerticesCount > to.VerticesMax || d.IndicesCount > to.IndicesMax) trouble.Add("a mesh grew larger than its room"); ((Sent)a[0]).Data = Same(d); return null; }; says["RenderMesh"] = a => { Mesh((Sent)a[0]); return null; };
            var window = ElementBounds.Empty; ICoreClientAPI me = null;
            var gui = Stand.For<IGuiAPI>(("LoadOrUpdateCairoTexture", a => { uploads++; var t = (LoadedTexture)a[2]; var s = (ImageSurface)a[0]; if (t.TextureId == 0) t.TextureId = ++next; else textures[t.TextureId].Dispose(); (t.Width, t.Height) = (s.Width, s.Height); textures[t.TextureId] = Copy(s); return null; }),
                ("DeleteTexture", a => { if (!textures.Remove((int)a[0], out var s)) trouble.Add("a texture was thrown away twice"); s?.Dispose(); return null; }), ("get_WindowBounds", _ => window), ("get_Text", _ => new TextDrawUtil()));
            var assets = Stand.For<IAssetManager>(("GetMany", a => { var kind = typeof(CourseBook).GetNestedType("Contents", BindingFlags.NonPublic); var all = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(AssetLocation), kind)); string f = System.IO.Path.Combine(mod, (string)a[2], (string)a[1]); if (File.Exists(f)) all.Add(new AssetLocation((string)a[2], (string)a[1]), JsonConvert.DeserializeObject(File.ReadAllText(f), kind)); return all; }));
            var hk = new Dictionary<string, HotKey> { ["toolmodeselect"] = new HotKey { Code = "toolmodeselect", CurrentMapping = new KeyCombination { KeyCode = (int)GlKeys.F } } };
            me = Stand.For<ICoreClientAPI>(("get_Logger", _ => log), ("get_Render", _ => render), ("get_Gui", _ => gui), ("get_Assets", _ => assets), ("get_Input", _ => Stand.For<IInputAPI>(("get_MouseX", _ => mouseX), ("get_MouseY", _ => mouseY), ("get_HotKeys", _ => new Vintagestory.API.Datastructures.OrderedDictionary<string, HotKey> { ["toolmodeselect"] = hk["toolmodeselect"] }), ("GetHotKeyByCode", a => hk.TryGetValue((string)a[0], out var v) ? v : hk["toolmodeselect"])))); return me;
        }

        static void Save(ImageSurface s, string name) { s.Flush(); s.WriteToPng(System.IO.Path.Combine(outTo, name + ".png")); }
        static readonly double[] Page = { .2, .165, .13, 1 };                                       // about the colour of the handbook's window

        static int Main(string[] args)
        {
            string game = args[0], mod = args[1]; outTo = args[2]; string what = args.Length > 3 ? args[3] : "all"; RuntimeEnv.GUIScale = 1; RuntimeEnv.MainThreadId = Environment.CurrentManagedThreadId;
            // the course's own words (plus main mod lang, as the game merges all lang files)
            var log = Stand.For<ILogger>(("Error", a => { trouble.Add("language: " + a[0]); return null; })); var en = new TranslationService("en", log);
            var cache = (Dictionary<string, string>)typeof(TranslationService).GetField("entryCache", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(en) ?? new();
            foreach (string rel in new[] { "horizonshulls/lang/en.json", "horizonshulls/lang/course/en.json" })
                foreach (var (k, v) in JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(System.IO.Path.Combine(mod, rel))))
                    cache[k.Contains(':') ? k : "horizonshulls:" + k] = v;
            typeof(TranslationService).GetField("entryCache", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(en, cache); typeof(TranslationService).GetField("loaded", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(en, true);
            Lang.AvailableLanguages["en"] = en; typeof(Lang).GetProperty("CurrentLocale", BindingFlags.Public | BindingFlags.Static).SetValue(null, "en");
            capi = Client(game, mod); VtmlUtil.TagConverters[CourseBook.Tag] = Picture.FromTag;
            if (what is "all" or "pictures") Pictures(args.Length > 4 ? args[4] : null);
            if (what is "all" or "build") BuildGuides();
            if (what is "all") { Numbers(); Search(); }
            if (what is "all") Pages();
            if (what is "pages") foreach (string n in args.Skip(4)) { Split = false; Lay(Book().First(p => Number(p) == n.Replace('-', '.')), null); Split = true; Show(n.Replace('-', '.'), 1); }
            if (what is "sizes") foreach (float k in new[] { .75f, 1, 1.5f, 2 }) { RuntimeEnv.GUIScale = k; Show(args[4].Replace('-', '.'), k); }
            foreach (string k in Picture.Unknown) trouble.Add($"the word {k} has no text"); foreach (string t in trouble.Distinct().Take(30)) Console.WriteLine("TROUBLE " + t); Console.WriteLine(trouble.Count == 0 ? "no trouble" : trouble.Count + " times trouble"); return trouble.Count == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------ pages

        /// <summary>One page as the handbook lays it out, 500 wide, with everything in it drawn as in the game after two seconds.</summary>
        static (int High, double Ms, int Moving, int Waiting) Lay(CoursePage page, string save, bool twice = false)
        {
            var watch = Stopwatch.StartNew(); var parts = page.Read(); var bounds = ElementBounds.Fixed(0, 0, 500, 547); bounds.ParentBounds = capi.Gui.WindowBounds; var text = new GuiElementRichtext(capi, parts, bounds); bounds.CalcWorldBounds(); double t0 = watch.Elapsed.TotalMilliseconds; text.BeforeCalcBounds(); double t1 = watch.Elapsed.TotalMilliseconds; bounds.CalcWorldBounds(); text.ComposeElements(null, null); double ms = watch.Elapsed.TotalMilliseconds; if (Split) { double own = 0; foreach (var m in parts.OfType<MovingPicture>()) { using var q = new ImageSurface(Format.Argb32, 600, 900); using var c = new Context(q); var w2 = Stopwatch.StartNew(); m.ComposeElements(c, q); own += w2.Elapsed.TotalMilliseconds; } Console.WriteLine($"   {parts.Length} parts: read {t0:0}, laid out {t1 - t0:0}, painted {ms - t1:0}, of that the pictures {own:0} ms"); }
            double wide = text.MaxLineWidth / RuntimeEnv.GUIScale; if (wide > 504) trouble.Add($"page {page.PageCode} is {wide:0} wide, and there is room for 500"); foreach (var m in parts.OfType<MovingPicture>()) if (m.Picture is Table { Fits: false }) trouble.Add($"page {page.PageCode}: a table is too wide");
            int high = (int)Math.Ceiling(text.TotalHeight) + 4; if (high > 16000 / 2) trouble.Add($"page {page.PageCode} is {high} high, more than a graphics card takes at interface size 2");
            for (int round = 0; round < (twice ? 2 : 1); round++)
            {
                if (round == 1) text.ComposeElements(null, null);                // thrown away, and shown again
                using var s = new ImageSurface(Format.Argb32, (int)(500 * RuntimeEnv.GUIScale) + 20, high + 20); using (screen = new Context(s)) { screen.SetSourceRGBA(Page[0], Page[1], Page[2], 1); screen.Paint(); screen.Translate(10, 10); for (int i = 0; i < 20; i++) { bool last = i == 19; if (!last) { var keep = screen; screen = null; text.RenderInteractiveElements(.1f); screen = keep; } else text.RenderInteractiveElements(.1f); } }
                screen = null; if (save != null && round == 0) Save(s, save); if (twice) foreach (var p in parts) p.Dispose();                       // as the game does when another page opens, and then this one is shown again
            }
            if (twice) { Hands(page, parts, text); Sight(page, parts, text, bounds); }
            int moving = parts.OfType<MovingPicture>().Count(m => m.Picture is not (Strip or Table or NotYet)), waiting = parts.OfType<MovingPicture>().Count(m => m.Picture is NotYet); text.Dispose(); return (high, ms, moving, waiting);
        }
        /// <summary>Takes hold of every slider with the mouse, as the handbook hands it on, and pulls it to its end.</summary>
        static void Hands(CoursePage page, RichTextComponentBase[] parts, GuiElementRichtext text)
        {
            foreach (var m in parts.OfType<MovingPicture>().Where(m => m.Picture.Hands > 0)) for (int i = 0; i < m.Picture.Hands; i++)
            {
                double k = RuntimeEnv.GUIScale, x = m.BoundsPerLine[0].X, y = m.BoundsPerLine[0].Y + (m.Picture.Tall - 2 - Picture.Row * (m.Picture.Hands - i) + Picture.Row / 2) * k; MouseEvent At(double dx) => new((int)(text.Bounds.absX + x + dx * k), (int)(text.Bounds.absY + y), EnumMouseButton.Left, 0); double Is() => m.Picture.Part(i);
                var down = At(160); text.OnMouseDownOnElement(capi, down); double low = Is(); text.OnMouseMove(capi, At(260)); double mid = Is(); text.OnMouseMove(capi, At(900)); double high = Is(); text.OnMouseUp(capi, At(900)); text.OnMouseMove(capi, At(160)); if (!down.Handled || !(low < .06 && mid > .4 && mid < .6 && high == 1 && Is() == 1)) trouble.Add($"page {page.PageCode}: slider {i} does not follow the mouse: {low:0.00} {mid:0.00} {high:0.00} {Is():0.00}");
            }
        }
        /// <summary>Scrolled out of the window nothing may be drawn, and in it the picture moves with the page.</summary>
        static void Sight(CoursePage page, RichTextComponentBase[] parts, GuiElementRichtext text, ElementBounds bounds)
        {
            var window = ElementBounds.Fixed(0, 0, 500, 547); window.ParentBounds = capi.Gui.WindowBounds; window.CalcWorldBounds(); scissors.Push(window); int others = parts.OfType<LinkTextComponent>().Count() + 1;
            for (int y = 0; y < text.TotalHeight; y += 300) { bounds.fixedY = -y; bounds.CalcWorldBounds(); draws = 0; text.RenderInteractiveElements(.02f); bool any = parts.OfType<MovingPicture>().Any(m => m.Picture is not (Strip or Table or NotYet) && m.BoundsPerLine[0].Y - y < 547 * RuntimeEnv.GUIScale && m.BoundsPerLine[0].Y + m.BoundsPerLine[0].Height - y > 0); if (any != draws > others) trouble.Add($"page {page.PageCode} scrolled by {y}: {draws - others} things drawn, in sight: {any}"); }
            bounds.fixedY = 0; bounds.CalcWorldBounds(); scissors.Pop();
        }
        static IEnumerable<CoursePage> Book() => CourseBook.Pages(capi);
        static string Number(CoursePage p) => p.PageCode.Length > CourseBook.Code.Length ? p.PageCode[(CourseBook.Code.Length + 1)..].Replace('-', '.') : "0";
        static void Show(string n, float k) { var p = Book().First(p => Number(p) == n); var r = Lay(p, $"page-{n}" + (k == 1 ? "" : $"-size{k}")); Console.WriteLine($"page {n}: {r.High} high, {r.Ms:0} ms to open"); }
        static void Pages()
        {
            var watch = Stopwatch.StartNew(); var book = Book().ToList(); double listed = watch.Elapsed.TotalMilliseconds; watch.Restart(); foreach (var p in book) p.GetPageText(); double search = watch.Elapsed.TotalMilliseconds; int moving = 0, waiting = 0, most = 0; double slow = 0, sum = 0; string slowest = "", highest = ""; Lay(book[1], null); foreach (var p in book) Lay(p, null); watch.Restart(); CourseBook.Pages(capi).ToList(); listed = watch.Elapsed.TotalMilliseconds;
            foreach (var p in book) { var r = Lay(p, "page-" + Number(p)); var again = Lay(p, null, true); moving += r.Moving; waiting += r.Waiting; sum += r.Ms; if (r.Ms > slow) (slow, slowest) = (r.Ms, Number(p)); if (r.High > most) (most, highest) = (r.High, Number(p)); }
            Console.WriteLine($"{book.Count} pages. Joining a world: {listed:0.0} ms for the list, first search {search:0} ms more. Opening a page: {sum / book.Count:0} ms, at most {slow:0} ({slowest}). Highest page {most} ({highest}). {moving} pictures alive, {waiting} to come. {textures.Count} textures left over"); if (textures.Count > 0) trouble.Add($"{textures.Count} textures were not given back"); if (meshes > 0) trouble.Add($"{meshes} meshes were not given back");
        }

        // ------------------------------------------------------------ do the pictures tell what the text tells

        static double Height(double thin) { double lo = 0, hi = 11000; for (int i = 0; i < 40; i++) { double m = (lo + hi) / 2; if (Nature.StandardDensity(m) / 1.225 > thin) lo = m; else hi = m; } return lo; }
        /// <summary>The formulas behind the pictures against figures that are printed in the course.</summary>
        static void Numbers()
        {
            var all = new (string What, double Is, double Printed)[]
            {
                ("3.4 air at 15 degrees", Nature.Density(15), 1.225), ("3.4 air at 100 degrees", Nature.Density(100), .946), ("4.5 pressure at 2,000 m", Nature.StandardPressure(2000) / 100, 795), ("4.5 density at 8,000 m", Nature.StandardDensity(8000), .525), ("4.5 pressure at 11,000 m", Nature.StandardPressure(11000) / 100, 226),
                ("6.4 CL at 50", Nature.LiftNeeded(50), .40), ("6.5 slope", Nature.Slope, .083), ("6.5 angle for CL 1.11", Nature.AngleFor(1.112), 11.4), ("6.6 most lift", Nature.Lift(18), 1.5), ("6.6 stall speed", Nature.StallSpeed, 25.8), ("7.6 drag at 30", Nature.Drag(30), 959), ("7.6 drag at 60", Nature.Drag(60), 1232), ("9.2 power at 50", Nature.Drag(50) * 50 / 1000, 49.3),
                ("13.4 tip speed", Nature.Tip, 204), ("14.1 lift at 100 over 15", Nature.BalloonLift(2800, 100, 15), 781), ("14.1 lift at 100 over 30", Nature.BalloonLift(2800, 100, 30), 612),
                ("2.4 mercury", Nature.Sea / (13595 * 9.80665) * 1000, 760), ("4.1 half of all air", Shells.At(.5), 5500), ("4.6 density altitude", TwoPointers.Like(Nature.Density(30, Nature.StandardPressure(1500))), 2350), ("5.4 gauge at 50", Nature.Push(50), 1531), ("7.5 induced at 50", Nature.InducedDrag(50), 250),
                ("7.7 a person falls", Math.Sqrt(2 * 80 * Nature.G / (1.225 * .7)), 43), ("8.4 stall speed with flaps", Math.Sqrt(2 * Nature.Weight / (1.225 * 16 * Nature.Lift(15, -11, 15, 2.1))), 21.8), ("8.5 speed brake at 50", Nature.Push(50) * .5 * 1.28, 980), ("9.7 run at 1,500 m and 30 degrees", Math.Pow(1.225 / Nature.Density(30, Nature.StandardPressure(1500)), 2), 1.6),
                ("10.2 tail force", -TailForce.Balance(2.254).Tail, 20), ("10.2 wing carries", TailForce.Balance(2.254).Wing, 1020), ("11.5 nose wheel", 650 * (2.7 - 2.101) / 2.2, 177), ("12.3 slip at 50", 100 * (1 - 50 / 40.0 / 1.5), 17), ("12.3 efficiency at 50", Screw.Useful(50, Screw.At(50, 40, Screw.Usual, false)), .75), ("12.3 thrust at 50", Screw.At(50, 40, Screw.Usual, false).Thrust, 1500), ("12.4 the same at 50", Governor.Settle(true, 50).At.Item1, 1500), ("12.6 torque", Screw.Torque, 398),
                ("14.3 pressure height, 80 percent", Height(.8), 2260), ("14.3 pressure height, 90 percent", Height(.9), 1080), ("14.4 lift at 1,000 m", Nature.BalloonLift(2800, 100, 8.5, Nature.StandardPressure(1000)), 763), ("14.4 lift at 3,000 m", Nature.BalloonLift(2800, 100, -4.5, Nature.StandardPressure(3000)), 713), 
            };
            for (double a = -6; a < Nature.StallsAt - .2; a += .1) if (Nature.Lift(a + .2) - Nature.Lift(a + .1) > Nature.Lift(a + .1) - Nature.Lift(a) + 1e-9) { trouble.Add($"the lift curve gets steeper at {a:0.0} degrees"); break; }
            int good = 0; foreach (var (what, number, printed) in all) if (Math.Abs(number / printed - 1) < .021) good++; else trouble.Add($"{what}: the picture says {number:0.###}, the text {printed}"); Console.WriteLine($"{good} of {all.Length} figures of the pictures are those of the text");
        }

        // ------------------------------------------------------------ searching

        /// <summary>A page of the game as far as a search sees it.</summary>
        sealed class Block : GuiHandbookPage { readonly string name, text; public Block(string name, string text) => (this.name, this.text) = (name, text); public override string PageCode => name; public override string CategoryCode => "stack"; public override bool IsDuplicate => false; public override float SearchWeightOffset => 0; public override PageText GetPageText() => new() { Title = name, Text = text }; public override void Dispose() { } public override void RenderListEntryTo(ICoreClientAPI capi, float dt, double x, double y, double w, double h) { } public override void ComposePage(GuiComposer c, ElementBounds b, ItemStack[] s, ActionConsumable<string> o) { } }

        /// <summary>The handbook's own search, run on the course and a few pages of the game: on its tab the whole course in order, in the list of everything only its first page, and in a search whatever has the word in its name comes first.</summary>
        static void Search()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; object New(Type t) => System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t); void Put(object o, string name, object v) { for (var t = o.GetType(); t != null; t = t.BaseType) if (t.GetField(name, any) is { } f) { f.SetValue(o, v); return; } throw new Exception("no field " + name); } object Is(object o, string name) { for (var t = o.GetType(); t != null; t = t.BaseType) if (t.GetField(name, any) is { } f) return f.GetValue(o); throw new Exception("no field " + name); }
            var dialog = (GuiDialogSurvivalHandbook)New(typeof(GuiDialogSurvivalHandbook)); var field = New(typeof(GuiElementTextInput)); var composer = New(typeof(GuiComposer)); Put(composer, "interactiveElements", new Dictionary<string, GuiElement> { ["searchField"] = (GuiElement)field }); Put(composer, "staticElements", new Dictionary<string, GuiElement>());
            Put(dialog, "Composers", new GuiDialog.DlgComposers(dialog)); dialog.SingleComposer = (GuiComposer)composer; ((Stand)(object)capi.Gui).Says["get_LoadedGuis"] = _ => new List<GuiDialog> { dialog };
            var blocks = new List<GuiHandbookPage> { new Block("Propeller", "Throws air backwards."), new Block("Rudder", "Steers."), new Block("Balloon cloth", "Holds hot air."), new Block("Iron ingot", "A bar.") }; var course = Book().ToList(); var pages = new List<GuiHandbookPage>(course); pages.InsertRange(0, blocks.Take(1)); pages.AddRange(blocks.Skip(1)); Put(dialog, "allHandbookPages", pages); var shown = new List<IFlatListItem>(); Put(dialog, "shownHandbookPages", shown);
            List<string> Look(string tab, string text) { dialog.currentCatgoryCode = tab; Put(dialog, "currentSearchText", text); Put(field, "lines", new List<string> { text }); try { dialog.FilterItems(); } catch (NullReferenceException) { /* the list on screen, which is not there */ } return shown.Select(p => p is CoursePage c ? Number(c) : ((GuiHandbookPage)p).PageCode).ToList(); }
            void Want(string what, bool ok, string got) { Console.WriteLine($"{(ok ? "ok  " : "BAD ")} {what}: {got}"); if (!ok) trouble.Add("search: " + what); }
            var own = Look(CourseBook.Code, ""); Want("its own tab shows all of it in order", own.SequenceEqual(course.Select(Number)), own.Count + " pages"); var all = Look(null, ""); Want("the list of everything shows its first page only", all.Count == 5 && all.Count(p => p == "0") == 1, string.Join(", ", all));
            foreach (var (word, first) in new[] { ("propeller", "Propeller"), ("rudder", "Rudder"), ("balloon", "Balloon cloth"), ("bernoulli", "5.3"), ("stall", "6.6"), ("autorotation", "13.6"), ("density altitude", "4.6") }) { var watch = Stopwatch.StartNew(); var found = Look(null, word); Want($"searching for {word}", found.FirstOrDefault() == first || first.Contains('.') && found.Take(3).Contains(first), $"{found.Count} found in {watch.Elapsed.TotalMilliseconds:0} ms: {string.Join(", ", found.Take(5))}"); }
            ((Stand)(object)capi.Gui).Says.Remove("get_LoadedGuis");
        }

        // ------------------------------------------------------------ pictures

        /// <summary>Which settings of a picture are painted, from pictures.txt: the page, a dot and a word if it has more than one sheet, and after that choice:values@seconds for each shot. The tag itself comes from the page.</summary>
        static List<(string Name, Dictionary<string, string> Tag, (int Choice, double[] At, double After)[] Shots)> Sheets()
        {
            var tags = new Dictionary<string, Dictionary<string, string>>(); foreach (var p in Book()) foreach (var m in p.Read().OfType<MovingPicture>()) { if (m.Picture is not (Strip or Table)) tags[Number(p)] = m.Picture.Set; m.Dispose(); }
            var list = new List<(string, Dictionary<string, string>, (int, double[], double)[])>(); foreach (string line in File.ReadAllLines(System.IO.Path.Combine(AppContext.BaseDirectory, "pictures.txt")))
            {
                if (line.Trim() == "" || line[0] == '#') continue; var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); string page = w[0].Split('-')[0]; if (!tags.TryGetValue(page, out var tag)) { trouble.Add($"pictures.txt: page {page} has no picture"); continue; }
                list.Add((w[0], tag, w.Skip(1).Select(x => { var after = x.Split('@'); var c = after[0].Split(':'); return (int.Parse(c[0]), c[1] == "" ? Array.Empty<double>() : c[1].Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray(), after.Length > 1 ? double.Parse(after[1], System.Globalization.CultureInfo.InvariantCulture) : 4.3); }).ToArray()));
            }
            foreach (var (page, tag) in tags) if (Picture.Make(tag) is not NotYet && !list.Any(l => l.Item1.Split('-')[0] == page)) trouble.Add($"nobody has looked at the picture on page {page}: it is not in pictures.txt"); return list;
        }
        static Dictionary<string, string> Read(string tag) => tag.Split('|').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);

        /// <summary>Every picture through the same calls as in the game, all its settings below each other on one sheet, and what a frame costs without the graphics card.</summary>
        static void Pictures(string only)
        {
            foreach (var (name, tag, shotList) in Sheets())
            {
                if (only != null && !System.Text.RegularExpressions.Regex.IsMatch(name, only)) continue;
                RenderSheet(name, tag, shotList);
            }
        }

        static void BuildGuides()
        {
            RenderSheet("build-blade", new() { ["name"] = "build", ["show"] = "blade" }, new[] { (0, Array.Empty<double>(), 1.5), (1, Array.Empty<double>(), 1.5), (2, Array.Empty<double>(), 1.5), (3, Array.Empty<double>(), 1.5), (4, Array.Empty<double>(), 1.5) });
            RenderSheet("build-quad", new() { ["name"] = "build", ["show"] = "quad" }, new[] { (0, Array.Empty<double>(), 1.5), (1, Array.Empty<double>(), 1.5) });
            // Verify full handbook-blades-text renders cleanly via VtmlUtil.Richtextify
            var vtml = Lang.Get("horizonshulls:handbook-blades-text");
            var parts = VtmlUtil.Richtextify(capi, vtml, CairoFont.WhiteSmallText().WithLineHeightMultiplier(1.2));
            int pics = parts.OfType<MovingPicture>().Count();
            if (pics != 2) trouble.Add($"handbook-blades-text expected 2 MovingPicture components, got {pics}");
            var bounds = ElementBounds.Fixed(0, 0, 500, 547); bounds.ParentBounds = capi.Gui.WindowBounds;
            var text = new GuiElementRichtext(capi, parts, bounds); bounds.CalcWorldBounds(); text.BeforeCalcBounds(); bounds.CalcWorldBounds(); text.ComposeElements(null, null);
            double wide = text.MaxLineWidth / RuntimeEnv.GUIScale;
            if (wide > 504) trouble.Add($"handbook-blades-text is {wide:0} wide (> 500)");
            int high = (int)Math.Ceiling(text.TotalHeight) + 4;
            using (var s = new ImageSurface(Format.Argb32, 520, high + 20))
            {
                using (screen = new Context(s)) { screen.SetSourceRGBA(Page[0], Page[1], Page[2], 1); screen.Paint(); screen.Translate(10, 10); for (int i = 0; i < 10; i++) { var keep = screen; if (i < 9) screen = null; text.RenderInteractiveElements(.1f); screen = keep; } }
                screen = null; Save(s, "handbook-blades");
            }
            text.Dispose();
            Console.WriteLine($"handbook-blades: {pics} pictures, {wide:0} wide, {high} high, {textures.Count} leftover textures, {meshes} leftover meshes");
            if (textures.Count > 0) trouble.Add($"handbook-blades left {textures.Count} textures");
            if (meshes > 0) trouble.Add($"handbook-blades left {meshes} meshes");
        }

        static void RenderSheet(string name, Dictionary<string, string> tag, (int Choice, double[] At, double After)[] shotList)
        {
                var shots = new List<ImageSurface>(); double frame = 0, paint = 0; int things = 0, sheets = 0;
                foreach (var (choice, set, after) in shotList)
                {
                    var picture = Picture.Make(tag); if (picture is NotYet) { trouble.Add(name + " is not drawn"); continue; } for (int i = 0; i < set.Length; i++) picture.Put(i, set[i]); picture.Choose(choice);
                    var part = new MovingPicture(capi, picture); part.CalcBounds(new[] { new TextFlowPath(500) }, 0, 0, 0, out _); var s = new ImageSurface(Format.Argb32, (int)Picture.Wide + 8, (int)picture.Tall + 8); using (var c = new Context(s)) { c.SetSourceRGBA(Page[0], Page[1], Page[2], 1); c.Paint(); }
                    int frames = Math.Max(2, (int)(after * 60)), before = 0; screen = null; var times = new List<double>(); for (int i = 0; i < frames; i++) { if (i == 60) before = uploads; if (i == frames - 1) { if (frames > 90) sheets = Math.Max(sheets, uploads - before); screen = new Context(s); screen.Translate(4, 4); draws = 0; } part.RenderInteractiveElements(1 / 60f, 0, 0, 50); if (i > 60 && i < frames - 1) times.Add(part.Frame); } screen.Dispose(); screen = null; things = Math.Max(things, draws); if (times.Count > 0) { times.Sort(); frame = Math.Max(frame, times[times.Count / 2]); }
                    var again = new List<double>(); for (int i = 0; i < 12; i++) { if (set.Length > 0) picture.Put(0, set[0]); typeof(MovingPicture).GetField("stale", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(part, true); part.RenderInteractiveElements(0, 0, 0, 50); again.Add(part.Painting); } again.Sort(); paint = Math.Max(paint, again[6]); part.Dispose(); shots.Add(s);
                }
                if (shots.Count == 0) return; using var sheet = new ImageSurface(Format.Argb32, shots[0].Width, shots.Sum(s => s.Height)); using (var c = new Context(sheet)) { int y = 0; foreach (var s in shots) { c.SetSourceSurface(s, 0, y); c.Paint(); y += s.Height; } } Save(sheet, "picture-" + name); foreach (var s in shots) s.Dispose();
                Console.WriteLine($"{name,-14} {frame:0.000} ms a frame, {things} calls, {sheets} sheets sent while moving, painted anew in {paint:0.0} ms"); if (things > 3) trouble.Add($"{name} needs {things} calls a frame");
        }
    }
}

namespace HorizonsHulls { static class ShipYard { public static bool Rests(Vintagestory.API.Common.ICoreAPI a) => false; } }
