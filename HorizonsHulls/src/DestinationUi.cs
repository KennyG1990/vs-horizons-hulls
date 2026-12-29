using System;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>The list of places at the helm: a click sends the ship there.</summary>
    public sealed class DestinationDialog : GuiDialog
    {
        const int Rows = 8;
        readonly HelmClient helm;
        OpenDestinations data = new();
        int first;

        public DestinationDialog(ICoreClientAPI capi, HelmClient helm) : base(capi) => this.helm = helm;
        public override string ToggleKeyCombinationCode => null;
        public OpenDestinations Shown => data;

        public void Show(OpenDestinations m) { data = m; data.Entries ??= new(); first = 0; Compose(); TryOpen(); }

        void Compose()
        {
            ClearComposers();
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            double w = 400, y = 30;
            var c = capi.Gui.CreateCompo("horizonshulls-destination", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle))
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(HelmClient.L("dest-title"), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(HelmClient.L("dest-help"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, w, 40));
            y += 46;
            if (helm.Status.Voyaging)
            {
                string to = helm.Status.VoyageTo;
                c.AddStaticText(to == null ? HelmClient.L("dest-under-way-on") : HelmClient.L("dest-under-way", to), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 3, w - 116, 48))
                    .AddSmallButton(HelmClient.L("dest-stop"), Stop, ElementBounds.Fixed(w - 110, y, 110, 26), EnumButtonStyle.Small, "stop");
                y += to is { Length: > 18 } ? 54 : 36;          // a long name takes two lines
            }
            if (data.Entries.Count == 0) { c.AddStaticText(HelmClient.L("dest-none"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, w, 66)); y += 70; }
            for (int i = first; i < Math.Min(first + Rows, data.Entries.Count); i++)
            {
                var d = data.Entries[i];
                string kind = d.Kind == GoTo.Beacon ? "dest-beacon" : d.Taken ? "dest-berth-taken" : "dest-berth";
                c.AddSmallButton(HelmClient.L(kind, HelmClient.Called(d.Name), d.Bearing.ToString("000"), d.Distance), () => Go(d), ElementBounds.Fixed(0, y, w, 26), EnumButtonStyle.Small, "go" + i);
                y += 30;
            }
            if (data.Entries.Count > Rows)
                c.AddSmallButton(HelmClient.L("dest-more"), () => { first = first + Rows < data.Entries.Count ? first + Rows : 0; Compose(); return true; }, ElementBounds.Fixed(w - 110, y + 4, 110, 26), EnumButtonStyle.Small);
            SingleComposer = c.EndChildElements().Compose();
        }

        /// <summary>What a click on a place does. The robot player clicks here too.</summary>
        public bool Go(Destination d) { helm.Order(new SetOut { Order = HelmOrder.Go, Kind = d.Kind, Id = d.Id }); TryClose(); return true; }
        public bool Stop() { helm.Order(new SetOut { Order = HelmOrder.Stop }); TryClose(); return true; }
    }
}
