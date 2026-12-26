using System;
using System.Collections.Generic;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// A picture within a page of the handbook. It is painted into the page once, so there is always something to see and it scrolls with the text. On top of that lies the same picture alive.
    /// The game throws a page's parts away when another page opens. So textures are made when they are first shown, and given back then.
    /// </summary>
    sealed class MovingPicture : RichTextComponentBase
    {
        readonly Picture picture; LoadedTexture still; Stage stage; double scale; bool stale = true, broken;
        /// <summary>What it cost to show it, in milliseconds: the last frame, and the last time that all of it had to be painted anew.</summary>
        internal double Frame, Painting;
        internal Picture Picture => picture;

        public MovingPicture(ICoreClientAPI capi, Picture picture) : base(capi) { this.picture = picture; BoundsPerLine = new[] { new LineRectangled(0, 0, 1, 1) }; }
        LineRectangled Box => BoundsPerLine[0];

        public override EnumCalcBoundsResult CalcBounds(TextFlowPath[] flowPath, double currentLineHeight, double offsetX, double lineY, out double nextOffsetX)
        {
            if (scale != RuntimeEnv.GUIScale) { Dispose(); scale = RuntimeEnv.GUIScale; }
            Box.Width = Picture.Wide * scale; Box.Height = picture.Tall * scale; bool next = offsetX > 0 && offsetX + Box.Width > (GetCurrentFlowPathSection(flowPath, lineY)?.X2 ?? double.MaxValue);
            (Box.X, Box.Y) = (next ? 0 : offsetX, lineY + (next ? currentLineHeight : 0)); nextOffsetX = Box.X + Box.Width; return next ? EnumCalcBoundsResult.Nextline : EnumCalcBoundsResult.Continue;
        }

        public override void ComposeElements(Context ctx, ImageSurface surface)
        {
            ctx.Save(); ctx.Translate(Box.X, Box.Y); ctx.Scale(scale, scale); var b = new Brush(ctx); picture.Paint(b); if (picture.Moves) picture.Moving(new Stage(b)); ctx.Restore();
        }

        public override void RenderInteractiveElements(float dt, double renderX, double renderY, double renderZ)
        {
            if (broken || picture.Hands == 0 && !picture.Moves || Hidden(renderY)) return;
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew(); double x = (int)(renderX + Box.X), y = (int)(renderY + Box.Y);
                if (stale)
                {
                    using (var s = new ImageSurface(Format.Argb32, (int)Math.Ceiling(Box.Width), (int)Math.Ceiling(Box.Height))) using (var c = new Context(s)) { c.Scale(scale, scale); picture.Paint(new Brush(c)); s.Flush(); still ??= new LoadedTexture(api); api.Gui.LoadOrUpdateCairoTexture(s, true, ref still); }
                    stale = false; Painting = watch.Elapsed.TotalMilliseconds; watch.Restart();
                }
                api.Render.Render2DTexturePremultipliedAlpha(still.TextureId, x, y, still.Width, still.Height, (float)renderZ + 1);
                if (picture.Moves) { stage ??= new Stage(api, scale); stage.Here(x, y, renderZ + 2); picture.Step(Math.Min(dt, .1)); picture.Moving(stage); stage.Show(); }
                Frame = watch.Elapsed.TotalMilliseconds;
            }
            catch (Exception e) { broken = true; api.Logger.Warning("[horizonshulls] a picture in the course stopped moving: " + e); }
        }

        /// <summary>Scrolled out of the window. The game goes on asking such parts to draw themselves.</summary>
        bool Hidden(double renderY) { var window = api.Render.ScissorStack; if (window == null || window.Count == 0) return false; var w = window.Peek(); return w != null && (renderY + Box.Y > w.renderY + w.InnerHeight || renderY + Box.Y + Box.Height < w.renderY); }

        // The mouse comes counted from the corner of the page.
        public override void OnMouseDown(MouseEvent e) { if (Box.PointInside(e.X, e.Y) && picture.Press((e.X - Box.X) / scale, (e.Y - Box.Y) / scale)) e.Handled = stale = true; }
        public override void OnMouseMove(MouseEvent e) { if (picture.Drag((e.X - Box.X) / scale)) e.Handled = stale = true; }
        public override void OnMouseUp(MouseEvent e) { if (picture.Release()) e.Handled = true; }
        public override bool UseMouseOverCursor(ElementBounds richtextBounds) => false;

        public override void Dispose() { still?.Dispose(); still = null; stage?.Dispose(); stage = null; stale = true; }
    }
}
