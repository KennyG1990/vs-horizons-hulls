using System.Diagnostics;
using System.Reflection;
using AtlasCore.Api;
using AtlasCore.Client;
using AtlasCore.Physics;
using HorizonsHulls.Overview;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace Stage;

/// <summary>What is played: first the sums behind the view, then a few coloured blocks whose places in the picture are known, then real ships in the real window.</summary>
public static class Play
{
    const BindingFlags All = (BindingFlags)62; static int failed;
    static void Check(string name, bool ok, FormattableString what) { if (!ok) failed++; Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {FormattableString.Invariant(what)}"); }
    static double Off((double X, double Y, double Z) a, double x, double y) => Math.Sqrt((a.X - x) * (a.X - x) + (a.Y - y) * (a.Y - y));

    public static int Run(string folder)
    {
        Sums(); string game = Environment.GetEnvironmentVariable("STAGE_GAME")!; var t = new Theatre(game, 1280, 760); Speak(Environment.GetEnvironmentVariable("STAGE_ASSETS")!, game); var cast = new Cast(t, game);
        Pixels(t, cast); foreach (string which in new[] { "airship", "roped", "boat" }) if (File.Exists(Path.Combine(folder, which + ".json"))) Ship(t, cast, folder, which); else Console.WriteLine($"no {which}.json in {folder}");
        if (File.Exists(Path.Combine(folder, "boat.json"))) Build(t, cast, folder);
        if (Fake.Unknown.Count > 0) Console.WriteLine("the stand-in was asked for, and has nothing: " + string.Join(", ", Fake.Unknown)); Console.WriteLine(failed == 0 ? "all is well" : failed + " failed"); return failed == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------ sums only

    static void Sums()
    {
        var dice = new Random(4); double far = 0, back = 0, anchor = 0, matrix = 0; int picks = 0, right = 0;
        for (int n = 0; n < 400; n++)
        {
            var v = new View(); v.Set(BlockFacing.HORIZONTALS[n % 4]); v.Size(300 + dice.Next(500), 200 + dice.Next(400)); v.Look(dice.NextDouble() * 360 - 180, dice.NextDouble() * 180 - 90); v.Fit(new Vec3d(-20, -2, -6), new Vec3d(9, 14, 7), 20); v.Move(dice.Next(80) - 40, dice.Next(80) - 40);
            var p = new Vec3d(dice.NextDouble() * 30 - 20, dice.NextDouble() * 15, dice.NextDouble() * 12 - 6); var at = v.At(p); var (from, way) = v.Through(at.X, at.Y); var d = p - from; back = Math.Max(back, (d - way * d.Dot(way)).Length());
            var m = v.Matrix(2); matrix = Math.Max(matrix, Off(at, (m[0] * p.X + m[4] * p.Y + m[8] * p.Z + m[12]) / 2, (m[1] * p.X + m[5] * p.Y + m[9] * p.Z + m[13]) / 2)); matrix = Math.Max(matrix, Math.Abs(at.Z - (m[2] * p.X + m[6] * p.Y + m[10] * p.Z + m[14]) / 2));
            var (f0, w0) = v.Through(100, 80); v.Zoom(100, 80, .5 + dice.NextDouble() * 2); var (f1, _) = v.Through(100, 80); d = f1 - f0; anchor = Math.Max(anchor, (d - w0 * d.Dot(w0)).Length()); foreach (var c in View.Corners(new Vec3d(-20, -2, -6), new Vec3d(9, 14, 7))) far = Math.Max(far, 0);
            // a cloud of blocks: the one picked has to be the nearest of all that the line of sight goes through
            var blocks = Enumerable.Range(0, 60).Select(_ => (dice.Next(12), dice.Next(8), dice.Next(12))).ToHashSet(); v.Fit(new Vec3d(0, 0, 0), new Vec3d(12, 8, 12), 10); double x = v.Wide * dice.NextDouble(), y = v.High * dice.NextDouble(); var (o, l) = v.Through(x, y); (int, int, int)? near = null; double best = double.MaxValue;
            foreach (var (a, b, c) in blocks) { double t0 = -1e9, t1 = 1e9; foreach (var (q, w, lo) in new[] { (o.X, l.X, (double)a), (o.Y, l.Y, b), (o.Z, l.Z, c) }) { if (Math.Abs(w) < 1e-12) { if (q < lo || q > lo + 1) t1 = -1e18; continue; } double u = (lo - q) / w, z = (lo + 1 - q) / w; t0 = Math.Max(t0, Math.Min(u, z)); t1 = Math.Min(t1, Math.Max(u, z)); } if (t0 < t1 - 1e-6 && t0 < best) (best, near) = (t0, (a, b, c)); }
            var got = v.Pick(x, y, (a, b, c) => blocks.Contains((a, b, c)), new Vec3d(0, 0, 0), new Vec3d(12, 8, 12)); picks++; if (near is { } k ? got != null && (got.X, got.Y, got.Z) == k : got == null) right++;
        }
        Check("from the ship to the picture and back", back < 1e-6 && matrix < 1e-3, $"{back:0.0e0} blocks beside, matrix {matrix:0.0e0} pixels off"); Check("zooming keeps what is under the mouse", anchor < 1e-6, $"{anchor:0.0e0} blocks"); Check("the block under the mouse", right == picks, $"{right} of {picks}");
        // which way round
        foreach (var bow in BlockFacing.HORIZONTALS)
        {
            var v = new View(); v.Set(bow); v.Size(400, 300); var f = new Vec3d(bow.Normali.X, 0, bow.Normali.Z); var starboard = new Vec3d(-bow.Normali.Z, 0, bow.Normali.X); var o = new Vec3d(); double S(Vec3d p, bool up = false) => up ? 150 - v.At(p).Y : v.At(p).X - 200;
            v.Look(0, 0); bool side = S(f) > 1 && S(new Vec3d(0, 1, 0), true) > 1 && v.At(starboard).Z > 1; v.Look(90, 0); bool front = v.At(f).Z > 1 && S(starboard) < -1 && S(new Vec3d(0, 1, 0), true) > 1; v.Look(0, 90); bool top = v.At(new Vec3d(0, 1, 0)).Z > 1 && S(f) > 1 && S(starboard, true) < -1;
            Check($"side, front and top of a ship with her bow {bow.Code}", side && front && top, $"side {side}, front {front}, top {top}");
        }
        { var v = new View(); v.Set(BlockFacing.EAST); v.Size(400, 300); var p = v.Near * 3; double x0 = v.At(p).X, y0 = v.At(p).Y; v.Turn(20, 0); double dx = v.At(p).X - x0; v.Turn(-20, 0); v.Turn(0, 20); double dy = v.At(p).Y - y0; v.Turn(0, -20); double m0 = v.At(p).X; v.Move(15, -7); Check("the ship follows the hand", dx > 1 && dy > 1 && Math.Abs(v.At(p).X - m0 - 15) < 1e-6, $"turned {dx:0.0} right, {dy:0.0} down, moved {v.At(p).X - m0:0.0}"); }
        int bad = 0, crossed = 0; for (int n = 0; n < 3000; n++)
        {
            double w = 500, h = 372; var marks = Enumerable.Range(0, 2 + dice.Next(5)).Select(_ => (dice.NextDouble() * w, n % 3 == 0 ? 180 + dice.NextDouble() * 20 : dice.NextDouble() * h, 60 + dice.NextDouble() * 110, 18.0)).ToList(); var at = Labels.Place(marks, w, h);
            for (int i = 0; i < marks.Count; i++) { if (at[i].X < 0 || at[i].Y < 0 || at[i].X + marks[i].Item3 > w || at[i].Y + marks[i].Item4 > h) bad++; for (int j = 0; j < i; j++) { if (at[i].X < at[j].X + marks[j].Item3 && at[j].X < at[i].X + marks[i].Item3) { if (Math.Abs(at[i].Y - at[j].Y) < 18) bad++; if ((marks[i].Item2 - marks[j].Item2) * (at[i].Y - at[j].Y) < 0) crossed++; } } }
        }
        Check("words beside the marks", bad == 0 && crossed == 0, $"{bad} on top of each other or outside, {crossed} out of order, in 3000 pictures");
        var up = new Vec3d(-Math.Sin(.05), Math.Cos(.05), 0); var (pitch, heel) = Balance.Angles(up, BlockFacing.EAST); var (p2, h2) = Balance.Angles(up, BlockFacing.NORTH); Check("which end is up", pitch < -2.8 && Math.Abs(heel) < 1e-6 && h2 > 2.8 && Math.Abs(p2) < 1e-6, $"the east side down: with the bow east {pitch:0.0} bow up, with the bow north {h2:0.0} to starboard");
    }

    // ------------------------------------------------------------ the mod's words

    static readonly Dictionary<string, string> Words = new();
    static void Speak(string mod, string game)
    {
        var words = Words; foreach (var (domain, file) in new[] { ("horizonshulls", Path.Combine(mod, "horizonshulls/lang/en.json")), ("game", Path.Combine(game, "assets/game/lang/en.json")) }) foreach (var (k, v) in JObject.Parse(File.ReadAllText(file))) words.TryAdd(k.Contains(':') ? k : domain + ":" + k, v!.ToString());
        var (it, f) = Fake.Of<ITranslationService>(); string? Find(string k) => words.TryGetValue(k.Contains(':') ? k : "game:" + k, out var v) ? v : null; System.Func<object?[], object?> get = a => Find((string)a[0]!) is { } s ? a[1] is object[] { Length: > 0 } with ? string.Format(GlobalConstants.DefaultCultureInfo, s, with) : s : a[0]; foreach (string n in new[] { "Get", "GetMatching", "GetUnformatted" }) f.Does[n] = n == "GetUnformatted" ? a => Find((string)a[0]!) ?? a[0] : get; f.Does["GetIfExists"] = f.Does["GetMatchingIfExists"] = a => Find((string)a[0]!); f.Does["HasTranslation"] = a => Find((string)a[0]!) != null;
        Lang.AvailableLanguages["en"] = it; typeof(Lang).GetProperty("CurrentLocale")!.SetValue(null, "en");
    }

    // ------------------------------------------------------------ do things land where they should

    static void Pixels(Theatre t, Cast cast)
    {
        var colours = new Dictionary<(int, int, int), (byte, byte, byte)> { [(0, 0, 0)] = (255, 0, 0), [(6, 0, 1)] = (0, 255, 0), [(2, 4, -3)] = (0, 0, 255), [(-3, 1, 4)] = (255, 0, 255) }; foreach (var (_, c) in colours) cast.Plain($"stage:c{c.Item1}-{c.Item2}-{c.Item3}", c);
        var body = cast.Body(colours.Select(c => (c.Key.Item1, c.Key.Item2, c.Key.Item3, $"stage:c{c.Value.Item1}-{c.Value.Item2}-{c.Value.Item3}"))); var picture = new Picture(t.Api); double worst = 0; int seen = 0; bool ahead = true;
        foreach (var (a, b) in new[] { (0.0, 0.0), (35, 22), (90, 0), (0, 90), (-120, 30), (200, -40) })
        {
            var v = new View(); v.Set(BlockFacing.EAST); v.Size(400, 300); v.Look(a, b); v.Fit(new Vec3d(-3, 0, -3), new Vec3d(7, 5, 5), 20); picture.Paint(800, 600, new[] { ((ISubGridBody)body, Mat4f.Create()) }, v.Matrix(2), 2000, new Vec3f(.4f, .7f, .5f));
            var show = new Show(t.Api, () => t.Api.Render.Render2DTexture(picture.TextureId, 100f, 50f, 400f, 300f, 50f)); var px = t.Frame(show);
            foreach (var (cell, c) in colours)
            {
                double sx = 0, sy = 0; int n = 0; for (int y = 50; y < 350; y++) for (int x = 100; x < 500; x++) { int i = (y * t.Wide + x) * 4; bool Is(byte p, byte q) => q == 0 ? p < 60 : p > 90; if (Is(px[i], c.Item1) && Is(px[i + 1], c.Item2) && Is(px[i + 2], c.Item3)) { sx += x - 99.5; sy += y - 49.5; n++; } }
                var at = v.At(new Vec3d(cell.Item1 + .5, cell.Item2 + .5, cell.Item3 + .5)); if (n < 30) continue; seen++; worst = Math.Max(worst, Off(at, sx / n, sy / n));
            }
            // where two blocks cover each other on the picture the nearer one shows
            if ((a, b) == (0.0, 0.0)) { var p = v.At(new Vec3d(.5, .5, .5)); int i = ((int)(50 + p.Y) * t.Wide + (int)(100 + p.X)) * 4; ahead &= px[i] > 90 && px[i + 1] < 60; }
        }
        Check("blocks are drawn where the marks say they are", worst < 1.2 && seen >= 20 && ahead, $"{seen} blocks from six sides, at most {worst:0.00} pixels off, drawn by the game's own shader"); picture.Dispose();
    }

    sealed class Show(ICoreClientAPI capi, Action draw) : GuiDialog(capi) { public override string ToggleKeyCombinationCode => null!; public override void OnRenderGUI(float dt) => draw(); }

    // ------------------------------------------------------------ real ships in the real window

    /// <summary>One that is still blocks: the player's game finds and draws it by itself.</summary>
    static void Build(Theatre t, Cast cast, string folder)
    {
        var j = JObject.Parse(File.ReadAllText(Path.Combine(folder, "boat.json"))); foreach (var (code, k) in (JObject)j["kinds"]!) cast.Kind(code, (JObject)k!); var report = Unpack<OverviewReport>(j["report"]); report.Ship = null; report.At = new[] { 100, 60, 200 }; report.Afloat = false; report.Refused = "This hull is not in the water."; var cells = j["bodies"]![0]!["cells"]!.ToDictionary(c => new BlockPos(100 + (int)c[0]!, 60 + (int)c[1]!, 200 + (int)c[2]!, 0), c => (string)c[3]!);
        var (atlas, fa) = Fake.Of<IAtlasPhysicsApi>(); int scans = 0, models = 0; fa.Does["TryScanBuild"] = a => { scans++; a[2] = cells.Keys.OrderBy(p => p.X == 100 && p.Y == 60 && p.Z == 200 ? 0 : 1).ToList(); a[3] = null; return true; }; fa.Does["Ropes"] = _ => Array.Empty<IRope>(); fa.Does["Model"] = a => { models++; var l = (IReadOnlyList<(BlockPos At, Block Block)>)a[0]!; return cast.Body(l.Select(b => (b.At.X - l[0].At.X, b.At.Y - l[0].At.Y, b.At.Z - l[0].At.Z, b.Block.Code.ToString()))); };
        var (ba, fb) = Fake.Of<IBlockAccessor>(); fb.Does["GetBlock"] = a => cast.Of(cells.GetValueOrDefault((BlockPos)a[0]!)); t.World.Does["BlockAccessor"] = _ => ba; var asked = new List<OverviewAsk>(); var (net, fn) = Fake.Of<IClientNetworkChannel>(); fn.Does["SendPacket"] = a => { if (a[0] is OverviewAsk m) asked.Add(m); return null; };
        var mine = new OverviewClient(); foreach (var (n, v) in new (string, object)[] { ("net", net), ("capi", t.Api), ("atlas", atlas) }) typeof(OverviewClient).GetField(n, All)!.SetValue(mine, v); void Take(OverviewReport r) => typeof(OverviewClient).GetMethod("Take", All)!.Invoke(mine, new object[] { r });
        report.Open = true; Take(report); var w = mine.Window; for (int i = 0; i < 60; i++) w.OnRenderGUI(.1f); t.Save(t.Frame(w), Path.Combine(folder, "build-1-open.png")); Check("still blocks: found, drawn once, and never asked about again", w.IsOpened() && scans == 1 && models == 1 && asked.Count == 0 && w.Note.StartsWith("This hull"), $"{scans} search, {models} model, {asked.Count} questions in six seconds; '{w.Lean}' '{w.Note}'");
        w.Weigh(600); w.Where(); Check("still blocks: ballast is asked for by its place", asked.Count == 1 && asked[0].Ship == null && asked[0].At.SequenceEqual(report.At), $"{asked.Count} question"); Take(report); Check("opened again while it is open", w.IsOpened() && scans == 2, $"{scans} searches"); w.TryClose(); Check("closed, the server may forget it", asked.Last().Closed, $"{asked.Count} messages"); mine.Dispose();
    }

    static T Unpack<T>(JToken? s) { using var m = new MemoryStream(Convert.FromBase64String((string)s!)); return ProtoBuf.Serializer.Deserialize<T>(m); }

    static void Ship(Theatre t, Cast cast, string folder, string which)
    {
        var j = JObject.Parse(File.ReadAllText(Path.Combine(folder, which + ".json"))); foreach (var (code, k) in (JObject)j["kinds"]!) { cast.Kind(code, (JObject)k!); Words[code.Replace(":", ":block-")] = (string)k!["name"]!; } var report = Unpack<OverviewReport>(j["report"]); var places = Unpack<OverviewPlaces>(j["places"]); var bodies = new Dictionary<Guid, ISubGridBody>();
        foreach (var b in j["bodies"]!) { var body = cast.Body(b["cells"]!.Select(c => ((int)c[0]!, (int)c[1]!, (int)c[2]!, (string)c[3]!)), Guid.Parse((string)b["id"]!)); double[] at = b["at"]!.Select(x => (double)x).ToArray(), q = b["turn"]!.Select(x => (double)x).ToArray(); var y = body.GetType(); y.GetProperty("Position")!.SetValue(body, new Vec3d(at[0], at[1], at[2])); y.GetProperty("RotationQuat")!.SetValue(body, new AtlasCore.Math.QuaternionD(q[0], q[1], q[2], q[3])); body.SetSignal("fill", (double)b["fill"]!); bodies[body.Id] = body; }
        var (atlas, fa) = Fake.Of<IAtlasPhysicsApi>(); fa.Does["GetBody"] = a => bodies.GetValueOrDefault((Guid)a[0]!); var asked = new List<OverviewAsk>(); var (net, fn) = Fake.Of<IClientNetworkChannel>(); fn.Does["SendPacket"] = a => { if (a[0] is OverviewAsk m) asked.Add(m); return null; };
        var mine = new OverviewClient(); typeof(OverviewClient).GetField("net", All)!.SetValue(mine, net); typeof(OverviewClient).GetField("capi", All)!.SetValue(mine, t.Api); var w = new OverviewWindow(t.Api, mine, atlas); object? Call(string n, params object[] a) => typeof(OverviewWindow).GetMethods(All).First(m => m.Name == n && m.GetParameters().Length == a.Length && m.GetParameters().Zip(a, (p, x) => p.ParameterType.IsInstanceOfType(x)).All(x => x)).Invoke(w, a);
        void Shot(string name) { w.OnRenderGUI(.02f); var px = t.Frame(w); t.Save(px, Path.Combine(folder, $"{which}-{name}.png")); }

        var clock = Stopwatch.StartNew(); Call("Show", report); t.Frame(w); double first = clock.Elapsed.TotalMilliseconds; int meshes = t.Meshes; Shot("1-open"); var box = w.SingleComposer.Bounds; Check($"{which}: the window opens and fits", w.IsOpened() && box.absX >= 0 && box.absY >= 0 && box.absX + box.OuterWidth <= t.Wide && box.absY + box.OuterHeight <= t.High, $"{box.OuterWidth:0} by {box.OuterHeight:0}, first picture after {first:0} ms, {meshes} meshes; '{w.Lean}' '{w.Note}'");
        var pane = (ElementBounds)typeof(OverviewWindow).GetField("pane", All)!.GetValue(w)!; int X(double x) => (int)(pane.absX + x); int Y(double y) => (int)(pane.absY + y);
        // every mark inside the picture and on the ship
        void Marks(string when) { var off = w.Marked().Select(m => (m, At: w.View.At(m.At))).Where(m => m.At.X < 0 || m.At.Y < 0 || m.At.X > w.View.Wide || m.At.Y > w.View.High).ToList(); Check($"{which}, {when}: all marks are in the picture", off.Count == 0 && w.Marked().Count >= 3, $"{string.Join(", ", w.Marked().Where(m => m.Says != null).Select(m => $"{m.Says} at {w.View.At(m.At).X:0} {w.View.At(m.At).Y:0}"))}"); } Marks("opened");
        foreach (string side in new[] { "side", "front", "top" }) { w.From(side); Shot("2-" + side); Marks(side); }
        // the mouse
        w.From("side"); double turned = w.View.Turned, scale = w.View.Scale; w.OnMouseDown(new MouseEvent(X(200), Y(150), EnumMouseButton.Left, 0)); w.OnMouseMove(new MouseEvent(X(240), Y(170), EnumMouseButton.Left, 0)); w.OnMouseUp(new MouseEvent(X(240), Y(170), EnumMouseButton.Left, 0)); bool turns = w.View.Turned != turned && w.View.Above > 0; var m0 = w.View.Middle; w.OnMouseDown(new MouseEvent(X(200), Y(150), EnumMouseButton.Right, 0)); w.OnMouseMove(new MouseEvent(X(190), Y(140), EnumMouseButton.Right, 0)); w.OnMouseUp(new MouseEvent(X(190), Y(140), EnumMouseButton.Right, 0)); bool moves = w.View.Middle.DistanceTo(m0) > .1; (t.MouseX, t.MouseY) = (X(100), Y(100)); w.OnMouseWheel(new MouseWheelEventArgs { delta = 2, deltaPrecise = 2 }); Check($"{which}: the mouse turns, moves and zooms", turns && moves && w.View.Scale > scale * 1.2, $"turned {w.View.Turned - turned:0}, scale {scale:0.0} to {w.View.Scale:0.0}");
        // point at a block, and what is said about it
        w.From("side"); w.Bag(false); w.Weigh(200); var hull = bodies.Values.First(b => b.Id.ToString("N") == report.Ship); var helm = hull.GetBlockPositions().First(p => hull.GetBlockCode(p.X, p.Y, p.Z).Contains("helm")); w.View.Look(-30, 50); var h = w.View.At(new Vec3d(helm.X + .5, helm.Y + .6, helm.Z + .5)); w.OnMouseMove(new MouseEvent(X(h.X), Y(h.Y), EnumMouseButton.None, 0)); Check($"{which}: pointing at the helm", w.Block.StartsWith("Ship's helm, 25 kg.") && w.Block.Contains("200 kg"), $"'{w.Block}'"); Shot("3-pointing");
        // ballast
        w.From("side"); w.Weigh(report.CanFly ? 100 : 600); w.Where(); Check($"{which}: the button asks the server", asked.Any(a => a.Piece > 1 && a.Ship == report.Ship), $"{asked.Count} questions, last {asked.LastOrDefault()?.Piece} kg"); Call("Take", places); w.View.Look(30, 40); Shot("4-ballast"); Check($"{which}: ballast is marked", w.Marked().Count(m => m.Mark == Mark.Ballast) == places.Cells.Length / 3, $"'{w.Ballast}'");
        if (report.CanFly) { w.Way(false); w.Bag(false); w.View.Look(25, 12); Shot("5-on-water"); Check($"{which}: the other way", w.Lean.Contains("lies"), $"'{w.Lean}'"); w.Way(true); w.Bag(true); }
        // the picture is painted once and then only shown
        w.From("side"); t.Frame(w); int painted = (int)typeof(OverviewWindow).GetField("painted", All)!.GetValue(w)!; int before = t.Meshes; for (int i = 0; i < 20; i++) t.Frame(w); Check($"{which}: nothing is drawn twice", painted == (int)typeof(OverviewWindow).GetField("painted", All)!.GetValue(w)! && t.Meshes == before, $"painting {w.Painting:0.0} ms, a frame without {w.Cost:0.00} ms, on the way to the graphics card");
        foreach (float size in new[] { .75f, 1.5f }) { RuntimeEnv.GUIScale = size; t.Frame(w); t.Frame(w); box = w.SingleComposer.Bounds; bool fits = box.OuterWidth <= t.Wide && box.OuterHeight <= t.High; Shot($"6-size-{size * 100:0}"); Check($"{which}: interface size {size}", fits, $"{box.OuterWidth:0} by {box.OuterHeight:0}"); } RuntimeEnv.GUIScale = 1; t.Frame(w); int asks = asked.Count; w.TryClose(); Check($"{which}: closed, it asks nothing", !w.IsOpened() && asked.Count == asks, $"{asks} questions"); w.Dispose();
    }
}

/// <summary>The blocks: their weights and boxes as the server wrote them down, with textures of the game and of the mod.</summary>
public sealed class Cast
{
    const int Tile = 32, Across = 16; readonly Theatre t; readonly string game; readonly List<Block> blocks = new() { new Block { Code = new AssetLocation("game:air"), BlockId = 0 } }; readonly Dictionary<string, Block> byCode = new(); readonly byte[] atlas = new byte[Tile * Tile * Across * Across * 4]; readonly List<TextureAtlasPosition> spots = new(); readonly Dictionary<string, int> tiles = new(); readonly Dictionary<int, MeshData> meshes = new(); int texture; bool stale = true;

    public Cast(Theatre t, string game)
    {
        (this.t, this.game) = (t, game); t.World.Does["GetBlock"] = a => a[0] is AssetLocation l ? byCode.GetValueOrDefault(l.ToString()) : a[0] is int i ? blocks[i] : null; t.World.Does["Blocks"] = _ => blocks; t.World.Does["SeaLevel"] = _ => 110; var (ba, _) = Fake.Of<IBlockAccessor>(); t.World.Does["BlockAccessor"] = _ => ba;
        var (tess, f) = Fake.Of<ITesselatorManager>(); f.Does["GetDefaultBlockMesh"] = a => Mesh((Block)a[0]!); t.Capi.Does["TesselatorManager"] = _ => tess; var (at, k) = Fake.Of<IBlockTextureAtlasAPI>(); k.Does["Positions"] = _ => { Bake(); return spots.ToArray(); }; t.Capi.Does["BlockTextureAtlas"] = _ => at;
    }

    static readonly (string Part, string File)[] looks = { ("wicker", "horizonshulls:block/wicker"), ("planking-oak", "block/wood/planks/oak1"), ("planks-aged", "block/wood/planks/aged1"), ("balloon-plain", "block/cloth/linen/normal1"), ("balloon-red", "block/cloth/linen/red"), ("timber", "block/wood/planks/oak1"), ("log", "block/wood/bark/oak"), ("engine", "block/metal/riveted/iron1"), ("burner", "block/metal/sheet/copper1"), ("chest", "block/wood/planks/generic"), ("instruments", "block/metal/sheet/brass1"), ("steersman", "block/metal/sheet/brass1"), ("capstan", "block/wood/planks/generic"), ("helm", "block/wood/planks/generic"), ("sail", "block/cloth/linen/normal1") };

    int Look(string file) { if (tiles.TryGetValue(file, out int n)) return n; var l = new AssetLocation(file); string path = Path.Combine(l.Domain == "game" ? Path.Combine(game, "assets/survival") : Environment.GetEnvironmentVariable("STAGE_ASSETS")!, l.Domain == "game" ? "" : l.Domain, "textures", l.Path + ".png"); if (!File.Exists(path)) path = Path.Combine(game, "assets/game/textures", l.Path + ".png"); if (!File.Exists(path)) { Console.WriteLine("no picture " + file); return tiles[file] = Fill((x, y) => (150, 120, 90)); } using var b = SKBitmap.Decode(path); return tiles[file] = Fill((x, y) => { var c = b.GetPixel(x * b.Width / Tile, y * Math.Min(b.Width, b.Height) / Tile); return (c.Red, c.Green, c.Blue); }); }
    int Fill(System.Func<int, int, (byte, byte, byte)> of) { int n = spots.Count, ox = n % Across * Tile, oy = n / Across * Tile; for (int y = 0; y < Tile; y++) for (int x = 0; x < Tile; x++) { int i = ((oy + y) * Tile * Across + ox + x) * 4; (atlas[i], atlas[i + 1], atlas[i + 2]) = of(x, y); atlas[i + 3] = 255; } float s = 1f / (Tile * Across); spots.Add(new TextureAtlasPosition { x1 = (ox + .5f) * s, y1 = (oy + .5f) * s, x2 = (ox + Tile - .5f) * s, y2 = (oy + Tile - .5f) * s }); stale = true; return n; }
    void Bake() { if (!stale) return; stale = false; texture = t.Upload(atlas, Tile * Across, Tile * Across); foreach (var s in spots) s.atlasTextureId = texture; meshes.Clear(); }

    Block Add(string code, Block b, int tile) { b.Code = new AssetLocation(code); b.BlockId = blocks.Count; b.LightHsv = new byte[3]; var tex = new CompositeTexture { Baked = new BakedCompositeTexture { TextureSubId = tile } }; b.Textures = new Dictionary<string, CompositeTexture> { ["north"] = tex, ["all"] = tex, ["rope"] = new CompositeTexture { Baked = new BakedCompositeTexture { TextureSubId = Look("block/cloth/reedrope") } } }; typeof(CollectibleObject).GetField("api", (BindingFlags)62)!.SetValue(b, t.Api); blocks.Add(b); byCode[code] = b; return b; }
    public void Plain(string code, (byte, byte, byte) colour) { if (!byCode.ContainsKey(code)) Add(code, new Block { BlockMaterial = EnumBlockMaterial.Wood, MaterialDensity = 600, Attributes = new JsonObject(JToken.Parse("{}")) }, Fill((_, _) => colour)); }
    public void Kind(string code, JObject k)
    {
        if (byCode.ContainsKey(code)) return; var boxes = k["boxes"]!.Select(b => new Cuboidf((float)b[0]!, (float)b[1]!, (float)b[2]!, (float)b[3]!, (float)b[4]!, (float)b[5]!)).ToArray(); bool whole = boxes.Length == 1 && boxes[0].X2 - boxes[0].X1 > .99f && boxes[0].Y2 - boxes[0].Y1 > .99f; var b = code.Contains(":balloon-") ? new HorizonsHulls.BlockBalloonCloth() : new Block();
        b.CollisionBoxes = boxes; b.BlockMaterial = Enum.Parse<EnumBlockMaterial>((string)k["material"]!); b.MaterialDensity = (int)k["density"]!; b.Attributes = new JsonObject(JToken.Parse((string)k["attributes"]!)); b.SideOpaque = new SmallBoolArray(whole && !code.Contains("balloon") ? 63 : 0); b.SideSolid = new SmallBoolArray(whole ? 63 : 0); Add(code, b, Look(looks.FirstOrDefault(l => code.Contains(l.Part)).File ?? "block/wood/planks/generic"));
    }

    public Block Of(string? code) => code != null && byCode.TryGetValue(code, out var b) ? b : blocks[0];

    MeshData Mesh(Block b)
    {
        Bake(); if (meshes.TryGetValue(b.BlockId, out var m)) return m; m = new MeshData(24, 36, false, true, true, true).WithXyzFaces(); var p = spots[b.Textures["north"].Baked.TextureSubId]; m.TextureIds = new[] { texture }; m.TextureIndices = new byte[256]; int faces = 0;
        foreach (var c in b.CollisionBoxes is { Length: > 0 } own ? own : new[] { new Cuboidf(.35f, 0, .35f, .65f, 1, .65f) }) foreach (var f in BlockFacing.ALLFACES)
        {
            var n = f.Normali; int flags = VertexFlags.PackNormal(n); Vec3f Corner(int s, int u) { float X(int k) => k == 0 ? c.X1 : c.X2; float Y(int k) => k == 0 ? c.Y1 : c.Y2; float Z(int k) => k == 0 ? c.Z1 : c.Z2; return f.Axis == EnumAxis.X ? new Vec3f(n.X > 0 ? c.X2 : c.X1, Y(u), Z(s)) : f.Axis == EnumAxis.Y ? new Vec3f(X(s), n.Y > 0 ? c.Y2 : c.Y1, Z(u)) : new Vec3f(X(s), Y(u), n.Z > 0 ? c.Z2 : c.Z1); }
            int from = m.VerticesCount; foreach (var (s, u) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) }) { var q = Corner(s, u); m.AddVertexWithFlags(q.X, q.Y, q.Z, s == 0 ? p.x1 : p.x2, u == 0 ? p.y2 : p.y1, -1, flags); } foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) m.AddIndex(from + i); m.AddXyzFace(f.MeshDataIndex); faces++;
        }
        m.TextureIndicesCount = faces; return meshes[b.BlockId] = m;
    }

    public ISubGridBody Body(IEnumerable<(int X, int Y, int Z, string Code)> cells, Guid? id = null)
    {
        var world = (IWorldAccessor)t.Api.World; var body = new SubGridBody(id ?? Guid.NewGuid(), "ship", new Vec3d(), world); typeof(SubGridBody).GetMethod("SetBlocks", (BindingFlags)62)!.Invoke(body, new object[] { cells.Select(c => (c.X, c.Y, c.Z, c.Code, (byte[])null!)).ToList() }); _ = body.Map; typeof(SubGridBody).GetMethod("TakeAir", (BindingFlags)62)!.Invoke(body, null); return body;
    }
}
