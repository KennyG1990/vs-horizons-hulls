using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace HorizonsHulls.Course
{
    /// <summary>
    /// The course on fluids and flight in the handbook, on a tab of its own. Its text is made from the chapters by tools/make_course.py.
    /// The game asks for pages by an event, so nothing of the game is changed.
    /// </summary>
    public sealed class CourseBook : ModSystem
    {
        public const string Code = "horizonshulls-course", Tag = "airpicture";
        sealed class Contents { public string[] Pages = Array.Empty<string>(); }

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            if (ShipYard.Rests(api)) return;
            api.RegisterVtmlTagConverter(Tag, Picture.FromTag);                      // the game forgets it when it leaves the world, and mods start anew
            var book = api.ModLoader.GetModSystem<ModSystemSurvivalHandbook>(); if (book == null) return;
            book.OnInitCustomPages += pages => pages.AddRange(Pages(api));
        }

        /// <summary>All pages in the order in which one reads them: 0 is the list of chapters, 5 a chapter, 5-3 a page of it.</summary>
        internal static IEnumerable<CoursePage> Pages(ICoreClientAPI api)
        {
            var list = api.Assets.GetMany<Contents>(api.Logger, "config/course.json", "horizonshulls").Values.FirstOrDefault();
            if (list == null) { api.Logger.Warning("[horizonshulls] config/course.json is missing, so the handbook has no course on flight"); yield break; }
            foreach (string n in list.Pages) yield return new CoursePage(api, n);
        }
    }

    /// <summary>
    /// One page of the course. It is read and laid out only when somebody opens it, so a hundred of them cost nothing at joining a world.
    /// In a search it stands below everything that carries the word in its name: who looks for the propeller finds the propeller.
    /// </summary>
    public sealed class CoursePage : GuiHandbookPage
    {
        readonly ICoreClientAPI capi; readonly string number, key; LoadedTexture title; PageText words;

        public CoursePage(ICoreClientAPI capi, string number)
        {
            (this.capi, this.number) = (capi, number); key = "horizonshulls:course" + (number == "0" ? "" : "-" + number.Replace('.', '-'));
            PageCode = CourseBook.Code + (number == "0" ? "" : "-" + number.Replace('.', '-'));
        }

        public override string PageCode { get; }
        public override string CategoryCode => CourseBook.Code;
        public override float SearchWeightOffset => -1;
        public string Name => Lang.Get(key + "-title");
        public string Vtml => Lang.Get(key + "-text");

        /// <summary>The list of everything shows only the first page, until somebody searches. On its own tab the whole course is there.</summary>
        public override bool IsDuplicate
        {
            get
            {
                if (number == "0") return false;
                var book = capi.Gui.LoadedGuis?.OfType<GuiDialogSurvivalHandbook>().FirstOrDefault();
                return book == null || book.currentCatgoryCode != CourseBook.Code && string.IsNullOrEmpty((book.SingleComposer?.GetElement("searchField") as GuiElementTextInput)?.GetText());
            }
        }

        /// <summary>No title, since pages with a fitting title go first. It counts five times in the text instead.</summary>
        public override PageText GetPageText() => words.Text != null ? words : words = new PageText { Title = "", Text = string.Concat(Enumerable.Repeat(Name + "\n", 5)) + Regex.Replace(Vtml, "<[^>]*>", " ") };

        public override void ComposePage(GuiComposer detailViewGui, ElementBounds textBounds, ItemStack[] allstacks, ActionConsumable<string> openDetailPageFor) =>
            detailViewGui.AddRichtext(Read(), textBounds, "richtext");

        internal RichTextComponentBase[] Read() => VtmlUtil.Richtextify(capi, Vtml, CairoFont.WhiteSmallText().WithLineHeightMultiplier(1.2));

        public override void RenderListEntryTo(ICoreClientAPI capi, float dt, double x, double y, double cellWidth, double cellHeight)
        {
            bool chapter = !number.Contains('.');
            if (title == null)
            {
                var font = CairoFont.WhiteSmallText(); if (chapter) font = font.WithColor(GuiStyle.ActiveButtonTextColor).WithWeight(Cairo.FontWeight.Bold);
                title = new TextTextureUtil(capi).GenTextTexture(Name, font);
            }
            capi.Render.Render2DTexturePremultipliedAlpha(title.TextureId, x + GuiElement.scaled(chapter ? 10 : 28), y + GuiElement.scaled(3.25), title.Width, title.Height);
        }

        public override void Dispose() { title?.Dispose(); title = null; }
    }
}
