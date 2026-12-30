using System;
using System.Collections.Generic;
using System.Linq;
using AtlasCore.Api;
using AtlasCore.Client;
using AtlasCore.Physics;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Overview
{
    /// <summary>The window: the ship in 3D with her marks, the numbers beside it, ballast below. Docs: ship-overview.</summary>
    public sealed class OverviewWindow : GuiDialog
    {
        const double Wide = 500, Side = 268, Gap = 14, Top = 30; double Below => Report?.Owner == null ? 168 : 196; double High = 372, sideW = Side; const float Every = 2; const int Fine = 2;
        readonly OverviewClient mine; readonly IAtlasPhysicsApi atlas; readonly Picture picture;
        readonly Dictionary<string, LoadedTexture> art = new(), words = new();
        List<(ISubGridBody Body, float[] Place)> models = new(); OverviewClient.ModelLoader modelLoader; List<Art.Line> table = new(); OverviewPlaces places; BlockPos pointed; ElementBounds pane;
        float since; int painted = -1; long version; bool whole, hold, move, asked; int lastX, lastY; double scale; string piece = "100";

        public View View { get; } = new();
        public OverviewReport Report { get; private set; }
        public OverviewPlaces Places => places;
        public bool Air { get; private set; }
        public bool Balloon { get; private set; } = true;
        /// <summary>True once every body model and mesh slice for the current view has been painted.</summary>
        public bool Whole => whole && (modelLoader == null || modelLoader.Done);
        /// <summary>What stands below the picture.</summary>
        public string Lean { get; private set; } = "";
        public string Note { get; private set; } = "";
        public string Block { get; private set; } = "";
        public string Move { get; private set; } = "";
        public string Ballast { get; private set; } = "";
        /// <summary>Milliseconds: the last picture, the worst frame while painting this ship, opening setup, and one frame without a new one.</summary>
        public double Painting { get; private set; } public double WorstPainting { get; private set; } public double Opening { get; private set; } public double Cost { get; private set; }

        public OverviewWindow(ICoreClientAPI capi, OverviewClient mine, IAtlasPhysicsApi atlas) : base(capi) => (this.mine, this.atlas, picture) = (mine, atlas, new Picture(capi));
        public override string ToggleKeyCombinationCode => null;
        static string L(string key, params object[] a) => Lang.Get("horizonshulls:over-" + key, a);
        BlockFacing Bow => BlockFacing.FromCode(Report?.Bow ?? "east") ?? BlockFacing.EAST;
        ISubGridBody Hull => Report?.Ship != null ? Guid.TryParse(Report.Ship, out var id) ? atlas.GetBody(id) : null : models.Count > 0 ? models[0].Body : null;

        // ------------------------------------------------------------ news

        internal bool Of(OverviewReport r) => Report != null && Report.Ship == r.Ship && (r.Ship != null || r.At != null && Report.At != null && r.At.SequenceEqual(Report.At));

        /// <summary>Somebody looks a ship over: from the side and a little from above, all of her.</summary>
        internal void Show(OverviewReport r)
        {
            watch.Restart();
            Report = r; places = null; pointed = null; Move = Ballast = Block = ""; Air = r.CanFly; Balloon = true; asked = false; since = 0; whole = false; painted = -1; WorstPainting = 0; picture.Dispose();
            modelLoader = r.Ship == null ? mine.StartModels(r.At) : null;
            models = modelLoader?.Models ?? new();
            View.Set(Bow);
            if (IsOpened()) Compose(); else TryOpen(); View.Look(35, 22); Fit();
            Opening = watch.Elapsed.TotalMilliseconds;
        }
        internal void Take(OverviewReport r) { r.Refused ??= Report?.Refused; bool flies = r.CanFly != Report.CanFly, other = flies || (r.Owner, r.Switches) != (Report.Owner, Report.Switches); Report = r; if (other) { if (flies) Air = r.CanFly; Compose(); return; } painted = -1; Fill(); Say(); }
        internal void Take(OverviewPlaces p)
        {
            asked = false; places = p; int n = p.Cells?.Length / 3 ?? 0; string kg = Art.Kg(p.Piece), lean = Art.Num(Balance.Degrees(p.Up));
            string ballast = p.Outcome switch { Balance.Outcome.Done => L("ballast-done", n, kg, lean), Balance.Outcome.Short => L("ballast-short", n, kg, lean), Balance.Outcome.Level => L("ballast-level"), Balance.Outcome.TooHeavy => L("ballast-heavy", kg), Balance.Outcome.NoPlace => L("ballast-none"), _ => L("ballast-unsound") };
            Move = Art.MoveHint(p, Bow, Name);
            bool moveLevels = !string.IsNullOrEmpty(Move) && p.MoveUp != null && Balance.Degrees(p.MoveUp) < Balance.Level;
            Ballast = moveLevels ? "" : ballast;
            if ((n > 0 || !string.IsNullOrEmpty(Move)) && Balloon) Bag(false); Say();
        }

        // ------------------------------------------------------------ the window itself

        public override void OnGuiOpened() { base.OnGuiOpened(); Compose(); }
        public override void OnGuiClosed()
        {
            base.OnGuiClosed(); hold = move = whole = false; picture.Dispose(); modelLoader = null; models = new(); painted = -1; if (Report?.Ship == null) mine.Ask(new OverviewAsk { Closed = true });
        }

        void Compose()
        {
            scale = RuntimeEnv.GUIScale; ClearComposers();
            double room = capi.Render.FrameHeight / RuntimeEnv.GUIScale - 30;
            double availW = capi.Render.FrameWidth / RuntimeEnv.GUIScale - 36;
            double wide = Wide; sideW = Side;
            if (availW < Wide + Gap + Side)
            {
                sideW = GameMath.Clamp(Math.Floor(availW * 0.34), 188, Side);
                wide = Math.Max(280, Math.Floor(availW - sideW - Gap));
            }
            double s = wide / Wide;
            High = GameMath.Clamp(room - Top - Below, 180, 372); table = Lines(room - Top); double tall = Math.Max(Top + High + Below, Top + Art.Height(table) + 6);          // on a low or narrow screen the picture shrinks to fit
            pane = ElementBounds.Fixed(0, Top, wide, High); var side = ElementBounds.Fixed(wide + Gap, Top, sideW, tall - Top); double y = Top + High + 8;
            ElementBounds Button(double x, double w) => ElementBounds.Fixed(Math.Round(x * s), y, Math.Max(36, Math.Floor(w * s)), 22); var small = CairoFont.WhiteDetailText(); var pressed = CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Center);
            var paper = ElementStdBounds.DialogBackground().WithFixedPadding(GuiStyle.ElementToDialogPadding * .7);
            var c = capi.Gui.CreateCompo("horizonshulls-overview", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle)).AddShadedDialogBG(paper, true).AddDialogTitleBar(L("title"), () => TryClose()).BeginChildElements(paper)
                .AddInset(pane, 3, .7f).AddCustomRender(pane.FlatCopy(), Draw).AddDynamicCustomDraw(side, Numbers, "table")
                .AddSmallButton(L("side"), () => From("side"), Button(0, 62), EnumButtonStyle.Small).AddSmallButton(L("front"), () => From("front"), Button(68, 62), EnumButtonStyle.Small).AddSmallButton(L("top"), () => From("top"), Button(136, 62), EnumButtonStyle.Small);
            if (Report.MostLift > 0) c.AddToggleButton(L("balloon"), pressed, Bag, Button(204, 78), "balloon");
            if (Report.CanFly) c.AddTextToggleButtons(new[] { L("in-air"), L("on-water") }, pressed, i => Way(i == 0), new[] { Button(300, 96), Button(402, 98) }, "way");
            y += 30; c.AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, wide, 20), "lean").AddDynamicText("", small, ElementBounds.Fixed(0, y + 21, wide, 18), "note").AddDynamicText("", small, ElementBounds.Fixed(0, y + 39, wide, 18), "block");
            y += 62;
            double lblW = Math.Round(190 * s), numX = Math.Round(194 * s), numW = Math.Max(58, Math.Round(82 * s)), kgX = numX + numW + 4, kgW = 22, whereX = kgX + kgW + 6, whereW = Math.Max(90, wide - whereX);
            c.AddStaticText(L("ballast"), small, ElementBounds.Fixed(0, y + 4, lblW, 20)).AddNumberInput(ElementBounds.Fixed(numX, y, numW, 24), t => piece = t, CairoFont.WhiteDetailText(), "piece").AddStaticText("kg", small, ElementBounds.Fixed(kgX, y + 4, kgW, 20)).AddSmallButton(L("where"), Where, ElementBounds.Fixed(whereX, y + 1, whereW, 22), EnumButtonStyle.Small)
                .AddDynamicText("", small, ElementBounds.Fixed(0, y + 29, wide, 18), "move")
                .AddDynamicText("", small, ElementBounds.Fixed(0, y + 48, wide, 18), "ballast")
                .AddHoverText(L("ballast-help"), CairoFont.WhiteDetailText(), 280, ElementBounds.Fixed(0, y, lblW, 24));
            if (Report.Owner != null)
            {
                y += 72; double switchW = Report.Switches ? Math.Max(120, Math.Floor(150 * s)) : 0; c.AddDynamicText("", small, ElementBounds.Fixed(0, y + 3, wide - switchW - 6, 18), "owner");
                if (Report.Switches) { var at = ElementBounds.Fixed(wide - switchW, y, switchW, 22); c.AddToggleButton(L("everybody"), pressed, Everybody, at, "everybody").AddHoverText(L("everybody-help"), CairoFont.WhiteDetailText(), 280, at.FlatCopy()); }
            }
            c.EndChildElements();
            SingleComposer = c.Compose(); SingleComposer.GetNumberInput("piece").SetValue(piece); SingleComposer.GetToggleButton("balloon")?.SetValue(Balloon); SingleComposer.GetToggleButton("everybody")?.SetValue(Report.Everybody); if (Report.CanFly) SingleComposer.ToggleButtonsSetValue("way", Air ? 0 : 1); painted = -1; Say();
        }

        /// <summary>The table. On a low screen the kinds of blocks at its end give way first.</summary>
        List<Art.Line> Lines(double room) { var t = Art.Table(Report, Name, Air, ShipYard.RopeWerksActive(capi)); while (t.Count > 8 && Art.Height(t) + 6 > room) t.RemoveAt(t.Count - 1); if (t[^1].Heading) t.RemoveAt(t.Count - 1); return t; }

        void Numbers(Context c, ImageSurface s, ElementBounds b) { c.Save(); c.Scale(RuntimeEnv.GUIScale, RuntimeEnv.GUIScale); c.Antialias = Antialias.Best; Art.Paint(c, table, sideW); c.Restore(); }
        void Fill()
        {
            var now = Lines(capi.Render.FrameHeight / RuntimeEnv.GUIScale - 30 - Top); if (SingleComposer == null) return; if (now.Count != table.Count) { Compose(); return; }
            if (!now.SequenceEqual(table)) { table = now; SingleComposer.GetCustomDraw("table").Redraw(); }
        }

        readonly Dictionary<string, string> names = new();
        /// <summary>What the game calls a block, without the kind of wood or cloth behind it.</summary>
        string Name(string code)
        {
            if (names.TryGetValue(code, out var n)) return n; var b = capi.World.GetBlock(new AssetLocation(code)); n = b == null ? code : b.GetHeldItemName(new ItemStack(b)); int at = n.IndexOf(" (", StringComparison.Ordinal); return names[code] = at > 0 ? n[..at] : n;
        }

        // ------------------------------------------------------------ in words

        void Say()
        {
            if (Report == null || SingleComposer == null) return; var r = Report; string rest, note = r.Refused ?? (r.Ship == null ? L("ashore") : "");
            if (Air) rest = r.Hangs ? L("hangs", Art.Leans(r.Aloft, Bow)) : L("tips"); else rest = !r.Floats && !r.Fills ? L("says-sinks") : r.Fills ? L("says-fills") : !r.Stands ? L("says-falls") : L("lies", Art.Leans(r.Up, Bow));
            if (r.Ship != null && Hull is { } h && (Air ? r.Flying : r.Afloat)) note += L("now", Art.Leans(h.DirectionToLocal(new Vec3d(0, 1, 0)), Bow)); if (r.Moored) note += (note == "" ? "" : "  ") + L("moored");
            if (r.HeliLayout > 0)
            {
                string lk = r.HeliLayout switch { 1 => "heli-layout-single", 2 => "heli-layout-chinook", 3 => "heli-layout-coaxial", _ => "heli-layout-multi" };
                string hl = L("heli", Lang.Get("horizonshulls:" + lk), Art.Kg(r.MostRotors), Art.Kg(r.MostRotors * 1.16));
                if (r.HeliTorqueImbalance > 0.25f) hl += " " + L("heli-unbalanced");
                note += (note == "" ? "" : "  ") + hl;
            }
            if (r.Owner != null) { SingleComposer.GetDynamicText("owner")?.SetNewText(L(r.Everybody ? "owner-everybody" : "owner", r.Owner)); SingleComposer.GetToggleButton("everybody")?.SetValue(r.Everybody); }
            (Lean, Note) = (rest, note); Block = Pointed(); SingleComposer.GetDynamicText("lean")?.SetNewText(Lean); SingleComposer.GetDynamicText("note")?.SetNewText(Note); SingleComposer.GetDynamicText("block")?.SetNewText(Block); SingleComposer.GetDynamicText("move")?.SetNewText(Move); SingleComposer.GetDynamicText("ballast")?.SetNewText(Ballast);
        }

        double Piece => double.TryParse(piece, System.Globalization.NumberStyles.Float, GlobalConstants.DefaultCultureInfo, out double kg) && kg >= 1 ? Math.Min(kg, 20000) : 0;
        string Pointed()
        {
            if (pointed == null) return L("point"); if (Hull is not { } h || h.GetBlockCode(pointed.X, pointed.Y, pointed.Z) is not { } code) return "";
            double localCargo = Paper.CargoAt(h, pointed.X, pointed.Y, pointed.Z);
            double shellKg = Math.Max(0, Paper.Weighs(h, pointed.X, pointed.Y, pointed.Z) - localCargo);
            double cargoKg = Report.CargoAtCell(pointed.X, pointed.Y, pointed.Z);
            if (cargoKg <= .5 && localCargo > .5) cargoKg = localCargo;
            string says = cargoKg > .5 ? L("this-block-cargo", Name(code), Art.Kg(shellKg + cargoKg), Art.Kg(cargoKg)) : L("this-block", Name(code), Art.Kg(shellKg));
            bool sound = Air ? Report.Hangs : Report.Floats && Report.Stands;
            return !sound || Piece == 0 ? says : says + " " + L("more-here", Art.Kg(Piece), Art.Leans(Report.With(Air, Piece, new Vec3d(pointed.X + .5, pointed.Y + .5, pointed.Z + .5)), Bow));
        }

        // ------------------------------------------------------------ buttons. The robot player presses them too.

        public bool From(string side)
        {
            switch (side) { case "side": View.Look(0, 0); break; case "front": View.Look(90, 0); break; case "top": View.Look(0, 90); break; } Bag(side != "top"); Fit(); return true;
        }
        public void Way(bool air) { Air = air && Report.CanFly; places = null; Move = Ballast = ""; if (Report.CanFly) SingleComposer?.ToggleButtonsSetValue("way", Air ? 0 : 1); Fill(); Say(); }
        /// <summary>The server answers with a report, and the button then stands as the ship really is.</summary>
        public void Everybody(bool on) { if (Report?.Ship != null) mine.Ask(new OverviewAsk { Ship = Report.Ship, Everybody = on }); }
        public void Bag(bool on) { if (Balloon != on) { Balloon = on; painted = -1; whole = false; Fit(); } SingleComposer?.GetToggleButton("balloon")?.SetValue(on); }
        public bool Where()
        {
            if (Piece == 0 || asked && since < 1) return true; asked = true; mine.Ask(new OverviewAsk { Ship = Report.Ship, At = Report.At, Piece = (float)Piece, Air = Air }); return true;
        }
        public void Weigh(double kg) { piece = Art.Num(kg, "0"); SingleComposer?.GetNumberInput("piece")?.SetValue(piece); }

        void Fit() { if (Report == null) return; var (lo, hi) = Box(!Balloon); View.Fit(lo, hi, Math.Min(View.Wide, View.High) * .07); }
        (Vec3d, Vec3d) Box(bool hull) { var b = hull ? Report.Hull : Report.All; return (new Vec3d(b[0], b[1], b[2]), new Vec3d(b[3], b[4], b[5])); }

        // ------------------------------------------------------------ the picture

        readonly System.Diagnostics.Stopwatch watch = new(); float left, top;

        List<(ISubGridBody Body, float[] Place)> Seen()
        {
            if (Report.Ship == null) return models; var all = new List<(ISubGridBody, float[])>(); if (Hull is not { } h) return all; all.Add((h, Mat4f.Create()));
            if (Balloon && Report.Balloons != null) foreach (var s in Report.Balloons) if (Guid.TryParse(s, out var id) && atlas.GetBody(id) is { } b) all.Add((b, OverviewClient.Into(b, h)));
            return all;
        }

        void Draw(float dt, ElementBounds b)
        {
            if (Report == null) return; watch.Restart(); if (scale != RuntimeEnv.GUIScale) { capi.Event.EnqueueMainThreadTask(() => { Forget(); if (IsOpened()) { Compose(); Fit(); } }, "horizonshulls-overview"); return; }
            if ((since += dt) > Every && Report.Ship != null) { since = 0; mine.Ask(new OverviewAsk { Ship = Report.Ship }); }
            left = (float)Math.Round(b.renderX); top = (float)Math.Round(b.renderY); bool first = View.Wide <= 1; View.Size((int)b.InnerWidth, (int)b.InnerHeight); if (first) Fit();
            bool steppedLoader = false;
            if (modelLoader != null && !modelLoader.Done)
            {
                modelLoader.Step();
                steppedLoader = true;
                whole = false;
                Painting = watch.Elapsed.TotalMilliseconds; if (Painting > WorstPainting) WorstPainting = Painting;
            }
            var seen = Seen(); long now = seen.Sum(s => s.Body.BlocksVersion) + seen.Count;
            if (!steppedLoader && (painted != View.Changes || !whole || version != now))
            {
                var (lo, hi) = Box(false); double deep = View.Corners(lo, hi).Max(c => Math.Abs(View.At(c).Z)) * Fine * 1.05 + 20 * View.Scale; var light = View.Right * -.45 + View.Up * .7 + View.Near * .55; light *= 1 / light.Length();
                bool donePaint = picture.Paint((int)View.Wide * Fine, (int)View.High * Fine, Balloon || seen.Count == 0 ? seen : seen.Take(1).ToList(), View.Matrix(Fine), (float)deep, new Vec3f((float)light.X, (float)light.Y, (float)light.Z), Balloon, !Balloon && Report.Balloons == null && Report.MostLift > 0 ? 1.7f : 1);
                whole = donePaint && (modelLoader == null || modelLoader.Done);
                (painted, version) = (View.Changes, now); Painting = watch.Elapsed.TotalMilliseconds; if (Painting > WorstPainting) WorstPainting = Painting;
            }
            double from = watch.Elapsed.TotalMilliseconds; capi.Render.PushScissor(b, true);
            if (picture.TextureId != 0) capi.Render.Render2DTexture(picture.TextureId, left, top, (float)View.Wide, (float)View.High, 50);
            Marks(); capi.Render.PopScissor(); double took = watch.Elapsed.TotalMilliseconds - from; Cost += (took - Cost) * .05;
        }

        /// <summary>A mark: what it stands for, where on the ship, and the words beside it.</summary>
        public readonly record struct Shown(Mark Mark, Vec3d At, string Says, double Size = 22);

        /// <summary>All marks for what is asked now. The robot player reads them.</summary>
        public List<Shown> Marked()
        {
            var r = Report; var all = new List<Shown>(); Vec3d Cell(int[] c, int i) => new(c[i] + .5, c[i + 1] + .5, c[i + 2] + .5);
            if (Air)
            {
                all.Add(new(Mark.Lift, r.Lift, L("mark-lift"))); all.Add(new(Mark.Weight, r.Weight, L("mark-weight")));
                if (ShipYard.RopeWerksActive(capi))
                {
                    if (r.HookAt != null) all.Add(new(Mark.Hook, r.HookAt, r.HookOff < .15 ? L("mark-hook") : L("mark-hook-off", Art.Num(r.HookOff))));
                    if (r.Hooks != null) for (int i = 0; i < r.Hooks.Length; i += 3) all.Add(new(Mark.Hook, Cell(r.Hooks, i) + new Vec3d(0, -.55, 0), i == 0 ? L("mark-hooks") : null, 14));
                }
            }
            else { all.Add(new(Mark.Weight, r.Weight, L("mark-weight"))); if (r.Floats) { all.Add(new(Mark.Buoyancy, r.Buoyancy, L("mark-buoyancy"))); all.Add(new(Mark.Loading, r.Flotation, L("mark-loading"))); } }
            bool moveLevels = places?.MoveFrom is { Length: 3 } && places.MoveTo is { Length: 3 } && places.Air == Air && places.MoveUp != null && Balance.Degrees(places.MoveUp) < Balance.Level;
            if (!moveLevels && places?.Cells is { Length: > 0 } b && places.Air == Air) for (int i = 0; i < b.Length; i += 3) all.Add(new(Mark.Ballast, Cell(b, i), i == 0 ? L("mark-ballast", b.Length / 3, Art.Kg(places.Piece)) : null, 16));
            return all;
        }

        void Marks()
        {
            var r = Report; var all = Marked(); if (Air && r.Hangs)
            {   // the plumb line from her lift, and the line it should fall on
                Vec3d lift = r.Lift, foot = new(lift.X, r.Hull[1] - .5, lift.Z); Stroke(lift, foot, 1.5, new(.95f, .9f, .75f, .55f)); Stroke(lift, r.Weight, 3, Art.Colour(Mark.Lift));
            }
            else if (!Air && r.Floats) { Water(); Stroke(r.Weight, r.Buoyancy, 3, Art.Colour(Mark.Buoyancy)); }
            bool moveLevels = places?.MoveFrom is { Length: 3 } && places.MoveTo is { Length: 3 } && places.Air == Air && places.MoveUp != null && Balance.Degrees(places.MoveUp) < Balance.Level;
            if (!moveLevels && places?.Cells is { } cells && places.Air == Air) for (int i = 0; i < cells.Length; i += 3) Cube(cells[i], cells[i + 1], cells[i + 2], Art.Colour(Mark.Ballast));
            if (places?.MoveFrom is { Length: 3 } mf && places.MoveTo is { Length: 3 } mt && places.Air == Air)
            {
                Cube(mf[0], mf[1], mf[2], Art.Colour(Mark.Lift));
                Cube(mt[0], mt[1], mt[2], Art.Colour(Mark.Loading));
                Stroke(new Vec3d(mf[0] + .5, mf[1] + .5, mf[2] + .5), new Vec3d(mt[0] + .5, mt[1] + .5, mt[2] + .5), 2.2, Art.Colour(Mark.Lift));
            }
            if (pointed != null) Cube(pointed.X, pointed.Y, pointed.Z, new(1, 1, 1, .8f));

            var said = all.Where(m => m.Says != null).ToList(); var spots = said.Select(m => { var p = View.At(m.At); var t = Word(m.Says); return (p.X, p.Y, (double)t.Width, (double)t.Height); }).ToList(); double away = GuiElement.scaled(24); var taken = all.Select(m => { var p = View.At(m.At); return (p.X, p.Y, GuiElement.scaled(m.Size)); }).ToList(); var at = Labels.Place(spots, View.Wide, View.High, away, 2, taken);
            for (int i = 0; i < said.Count; i++) { bool right = at[i].X > spots[i].X; Stroke(spots[i].X, spots[i].Y, right ? at[i].X - 2 : at[i].X + spots[i].Item3 + 2, at[i].Y + spots[i].Item4 * .5, 1.2, new(.93f, .86f, .72f, .6f)); }
            foreach (var m in all.OrderBy(m => m.Size)) { var p = View.At(m.At); double s = GuiElement.scaled(m.Size); Put(Sign(m.Mark, m.Size), p.X - s / 2, p.Y - s / 2, s, s, 55); }
            for (int i = 0; i < said.Count; i++) { var t = Word(said[i].Says); Put(t, Math.Round(at[i].X), Math.Round(at[i].Y), t.Width, t.Height, 56, Art.Colour(said[i].Mark)); }
            Bowward(spots.Select((s, i) => (at[i].X, at[i].Y, s.Item3, s.Item4)).Concat(taken.Select(t => (t.X - t.Item3 / 2, t.Y - t.Item3 / 2, t.Item3, t.Item3)))); Ruler();
        }

        /// <summary>Where the surface of the water cuts the box around the hull.</summary>
        void Water()
        {
            var r = Report; var h = r.Hull; const double more = 1.5; Vec3d On(double x, double z) => new(x, (r.Line - r.Up.X * x - r.Up.Z * z) / r.Up.Y, z); var c = new[] { On(h[0] - more, h[2] - more), On(h[3] + more, h[2] - more), On(h[3] + more, h[5] + more), On(h[0] - more, h[5] + more) };
            for (int i = 0; i < 4; i++) Stroke(c[i], c[(i + 1) % 4], 1.6, new(.4f, .72f, .95f, .8f));
        }
        void Cube(int x, int y, int z, Vec4f colour) { var c = View.Corners(new Vec3d(x, y, z), new Vec3d(x + 1, y + 1, z + 1)).ToArray(); for (int i = 0; i < 8; i++) for (int k = 1; k < 8; k *= 2) if ((i & k) == 0) Stroke(c[i], c[i | k], 1.6, colour); }
        /// <summary>The word at her bow, unless other words are there.</summary>
        void Bowward(IEnumerable<(double X, double Y, double Wide, double High)> taken) { var h = Report.Hull; var b = Bow.Normali; var p = View.At(new Vec3d(b.X > 0 ? h[3] : b.X < 0 ? h[0] : (h[0] + h[3]) / 2, h[1] + .5, b.Z > 0 ? h[5] : b.Z < 0 ? h[2] : (h[2] + h[5]) / 2)); var t = Word(L("bow")); double dx = View.Right.X * b.X + View.Right.Z * b.Z, x = Math.Round(p.X + (dx > 0 ? 8 : -8 - t.Width)), y = Math.Round(p.Y - t.Height / 2.0); if (Math.Abs(dx) > .2 && x > 0 && x + t.Width < View.Wide && !taken.Any(o => x < o.X + o.Wide && o.X < x + t.Width && y < o.Y + o.High && o.Y < y + t.Height)) Put(t, x, y, t.Width, t.Height, 56, new(.93f, .86f, .72f, .8f)); }
        /// <summary>How long some blocks are.</summary>
        void Ruler()
        {
            int n = new[] { 1, 2, 5, 10, 20, 50 }.LastOrDefault(k => k * View.Scale < View.Wide * .28); if (n == 0) return; double x = GuiElement.scaled(10), y = View.High - GuiElement.scaled(10), w = n * View.Scale, s = GuiElement.scaled(4); Vec4f col = new(.93f, .86f, .72f, .8f);
            Stroke(x, y, x + w, y, 1.6, col); Stroke(x, y - s, x, y + s, 1.6, col); Stroke(x + w, y - s, x + w, y + s, 1.6, col); var t = Word(L(n == 1 ? "ruler-one" : "ruler", n)); Put(t, Math.Round(x + w + 6), Math.Round(y - t.Height * .6), t.Width, t.Height, 56, col);
        }

        // ------------------------------------------------------------ strokes, signs and words

        void Stroke(Vec3d a, Vec3d b, double w, Vec4f colour) { var p = View.At(a); var q = View.At(b); Stroke(p.X, p.Y, q.X, q.Y, w, colour); }
        void Stroke(double x1, double y1, double x2, double y2, double w, Vec4f colour)
        {
            double dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy); if (len < .5) return; var t = Get(art, "line", () => GaugeArt.Texture(capi, 2, 8, (c, tw, th) => { for (int i = 0; i < (int)th; i++) { double e = Math.Min(i + .5, th - i - .5) / (th / 2); c.SetSourceRGBA(1, 1, 1, Math.Min(1, e * 1.8)); c.Rectangle(0, i, tw, 1); c.Fill(); } }));
            float wide = (float)(GuiElement.scaled(w) + 1.2), a = colour.W; var g = capi.Render; g.GlPushMatrix(); g.GlTranslate(left + (float)x1, top + (float)y1, 0f); g.GlRotate((float)(Math.Atan2(dy, dx) * GameMath.RAD2DEG), 0, 0, 1);
            g.GlToggleBlend(true, EnumBlendMode.PremultipliedAlpha); g.Render2DTexture(t.TextureId, 0, -wide / 2, (float)len, wide, 54, new Vec4f(colour.X * a, colour.Y * a, colour.Z * a, a)); g.GlToggleBlend(true); g.GlPopMatrix();
        }
        void Put(LoadedTexture t, double x, double y, double w, double h, float z, Vec4f colour = null)
        {
            var g = capi.Render; if (colour != null && colour.W < 1) colour = new(colour.X * colour.W, colour.Y * colour.W, colour.Z * colour.W, colour.W); g.GlToggleBlend(true, EnumBlendMode.PremultipliedAlpha); g.Render2DTexture(t.TextureId, left + (float)x, top + (float)y, (float)w, (float)h, z, colour); g.GlToggleBlend(true);
        }
        static LoadedTexture Get(Dictionary<string, LoadedTexture> from, string key, System.Func<LoadedTexture> make) => from.TryGetValue(key, out var t) ? t : from[key] = make();
        LoadedTexture Sign(Mark m, double size) => Get(art, m + " " + size, () => GaugeArt.Texture(capi, size, size, (c, w, _) => Art.Draw(c, m, w)));
        LoadedTexture Word(string s) => Get(words, s, () =>
        {
            double size = GuiElement.scaled(13), edge = Math.Ceiling(size * .15), w; using (var probe = new ImageSurface(Format.Argb32, 1, 1)) using (var c = new Context(probe)) w = Art.Measure(c, s, size);
            return GaugeArt.Texture(capi, (w + 2 * edge) / RuntimeEnv.GUIScale, 13 * 1.4, (c, _, _) => Art.Words(c, s, edge, size, new(1, 1, 1, 1)));
        });

        // ------------------------------------------------------------ mouse

        bool Over(int x, int y) => pane != null && pane.PointInside(x, y);
        (double X, double Y) On(int x, int y) => (x - pane.absX, y - pane.absY);

        public override void OnMouseDown(MouseEvent e)
        {
            if (Over(e.X, e.Y) && Report != null) { (hold, move) = (true, e.Button != EnumMouseButton.Left); (lastX, lastY) = (e.X, e.Y); e.Handled = true; capi.Gui.RequestFocus(this); return; }
            base.OnMouseDown(e);
        }
        public override void OnMouseUp(MouseEvent e) { if (hold) { hold = false; e.Handled = true; return; } base.OnMouseUp(e); }
        public override void OnMouseMove(MouseEvent e)
        {
            if (hold) { double dx = e.X - lastX, dy = e.Y - lastY; (lastX, lastY) = (e.X, e.Y); if (move) View.Move(dx, dy); else View.Turn(dx, dy); e.Handled = true; return; }
            base.OnMouseMove(e); BlockPos now = null;
            if (Over(e.X, e.Y) && Hull is { } h && Report != null) { var (x, y) = On(e.X, e.Y); var (lo, hi) = Box(!Balloon); now = View.Pick(x, y, (a, b, c) => h.GetBlockCode(a, b, c) is { } code && (Balloon || !code.StartsWith("horizonshulls:balloon", StringComparison.Ordinal) && !code.StartsWith("horizonshulls:rigging", StringComparison.Ordinal)), lo, hi); }
            if (Equals(now, pointed)) return; pointed = now; Block = Pointed(); SingleComposer?.GetDynamicText("block")?.SetNewText(Block);
        }
        public override void OnMouseWheel(MouseWheelEventArgs e)
        {
            int x = capi.Input.MouseX, y = capi.Input.MouseY; if (!Over(x, y) || Report == null) { base.OnMouseWheel(e); return; }
            var (px, py) = On(x, y); View.Zoom(px, py, Math.Pow(1.15, e.deltaPrecise)); e.SetHandled();
        }

        void Forget() { foreach (var t in art.Values) t.Dispose(); foreach (var t in words.Values) t.Dispose(); art.Clear(); words.Clear(); }
        public override void Dispose() { Forget(); picture.Dispose(); base.Dispose(); }
    }
}
