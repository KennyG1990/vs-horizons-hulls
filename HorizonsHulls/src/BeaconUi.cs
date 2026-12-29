using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>Right-click dialog for naming a navigation beacon and toggling Private (Owner &amp; Group) vs Public access.</summary>
    public sealed class BeaconDialog : GuiDialog
    {
        readonly IClientNetworkChannel net;
        OpenBeaconUi data;
        string editName = "";
        bool editPublic;

        public BeaconDialog(ICoreClientAPI capi, IClientNetworkChannel net) : base(capi) => this.net = net;
        public override string ToggleKeyCombinationCode => null;

        public void Show(OpenBeaconUi msg)
        {
            data = msg;
            editName = !string.IsNullOrWhiteSpace(msg.Name) ? msg.Name : msg.IsBerth ? "" : "Beacon";
            editPublic = msg.IsPublic;
            Compose();
            TryOpen();
        }

        void Compose()
        {
            ClearComposers();
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            double w = 340;
            var c = capi.Gui.CreateCompo("horizonshulls-beacon-cfg", dialog)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(HelmClient.L(data.IsBerth ? "berth-ui-title" : "beacon-ui-title"), () => TryClose())
                .BeginChildElements(bg);

            double y = 30;
            string status = data.IsBerth ? HelmClient.L(data.Powered ? "berth-ui-taken" : "berth-ui-free")
                : data.Powered
                ? HelmClient.L("beacon-status-on", data.Rpm, data.Range)
                : HelmClient.L("beacon-status-off");
            c.AddStaticText(status, CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, w, 24));
            y += 28;
            c.AddStaticText(HelmClient.L(data.IsBerth ? "berth-ui-name" : "beacon-ui-name"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, w, 20));
            y += 22;
            c.AddTextInput(ElementBounds.Fixed(0, y, w, 30), s => editName = s, CairoFont.TextInput(), "name");
            y += 38;
            string privTxt = HelmClient.L(editPublic ? "beacon-ui-privacy-public" : "beacon-ui-privacy-private");
            if (data.CanEdit)
            {
                c.AddSmallButton(privTxt, () => { editPublic = !editPublic; Compose(); return true; }, ElementBounds.Fixed(0, y, w, 28), EnumButtonStyle.Normal, "privacy");
                y += 38;
                c.AddSmallButton(HelmClient.L("beacon-ui-save"), SaveAndClose, ElementBounds.Fixed(w - 110, y, 110, 28), EnumButtonStyle.Normal, "save");
            }
            else
            {
                c.AddStaticText(privTxt, CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, w, 22));
                y += 26;
                c.AddStaticText(HelmClient.L(data.IsBerth ? "berth-ui-readonly" : "beacon-ui-readonly"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, w, 28));
            }
            SingleComposer = c.EndChildElements().Compose();
            SingleComposer.GetTextInput("name")?.SetValue(editName);
        }

        bool SaveAndClose()
        {
            net.SendPacket(new UpdateBeaconConfig
            {
                BeaconId = data.BeaconId,
                ShipId = data.ShipId,
                X = data.X,
                Y = data.Y,
                Z = data.Z,
                Name = editName,
                IsPublic = editPublic,
                IsBerth = data.IsBerth
            });
            TryClose();
            return true;
        }
    }

    /// <summary>Right-click dialog aboard a ship to pick an audible navigation beacon and toggle Simple Homing vs VOR Course mode.</summary>
    public sealed class ReceiverDialog : GuiDialog
    {
        readonly IClientNetworkChannel net;
        OpenReceiverUi data;
        string selectedId = "";
        bool vorMode;
        double courseDeg;

        public ReceiverDialog(ICoreClientAPI capi, IClientNetworkChannel net) : base(capi) => this.net = net;
        public override string ToggleKeyCombinationCode => null;

        public void Show(OpenReceiverUi msg)
        {
            data = msg;
            selectedId = msg.TunedId ?? "";
            vorMode = msg.VorMode;
            courseDeg = GameMath.Mod(Math.Round(msg.CourseDeg), 360);
            Compose();
            TryOpen();
        }

        void Send()
        {
            net.SendPacket(new TuneReceiver
            {
                ShipId = data.ShipId,
                TunedId = selectedId ?? "",
                VorMode = vorMode,
                CourseDeg = (float)GameMath.Mod(courseDeg, 360)
            });
        }

        void Compose()
        {
            ClearComposers();
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            double w = 380;
            var c = capi.Gui.CreateCompo("horizonshulls-receiver", dialog)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(HelmClient.L("receiver-ui-title"), () => TryClose())
                .BeginChildElements(bg);

            double y = 30;
            c.AddStaticText(HelmClient.L("receiver-ui-help"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, w, 44));
            y += 48;

            // Mode toggle & VOR course selector
            string modeTxt = vorMode
                ? HelmClient.L("receiver-ui-mode-vor", (int)Math.Round(GameMath.Mod(courseDeg, 360)))
                : HelmClient.L("receiver-ui-mode-simple");
            c.AddSmallButton(modeTxt, () => { vorMode = !vorMode; Send(); Compose(); return true; }, ElementBounds.Fixed(0, y, w, 26), EnumButtonStyle.Normal, "mode");
            y += 32;

            if (vorMode)
            {
                double bw = 64, gap = 6;
                c.AddSmallButton("-10°", () => Adjust(-10), ElementBounds.Fixed(0, y, bw, 24), EnumButtonStyle.Small);
                c.AddSmallButton("-1°", () => Adjust(-1), ElementBounds.Fixed(bw + gap, y, bw, 24), EnumButtonStyle.Small);
                c.AddSmallButton("+1°", () => Adjust(1), ElementBounds.Fixed(2 * (bw + gap), y, bw, 24), EnumButtonStyle.Small);
                c.AddSmallButton("+10°", () => Adjust(10), ElementBounds.Fixed(3 * (bw + gap), y, bw, 24), EnumButtonStyle.Small);
                c.AddSmallButton(HelmClient.L("receiver-ui-direct"), SetDirect, ElementBounds.Fixed(4 * (bw + gap), y, w - 4 * (bw + gap), 24), EnumButtonStyle.Small);
                y += 32;
            }

            var list = data.Entries ?? new List<BeaconListEntry>();
            if (list.Count == 0)
            {
                c.AddStaticText(HelmClient.L("receiver-ui-none"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, w, 26));
                y += 32;
            }
            else
            {
                int shown = Math.Min(8, list.Count);
                for (int i = 0; i < shown; i++)
                {
                    var e = list[i];
                    bool sel = e.BeaconId == selectedId;
                    var state = (BeaconSignalState)e.State;
                    bool locked = state == BeaconSignalState.Locked && e.Bearing >= 0 && e.Distance >= 0;
                    string statusTag = locked
                        ? $"  ·  {e.Bearing:000}°  ·  {e.Distance} b"
                        : "  ·  " + HelmClient.L(state == BeaconSignalState.OutOfRange ? "nav-tag-range" : "nav-tag-unpowered");
                    string tag = (sel ? "> " : "") + e.Name + (e.IsMoving ? HelmClient.L("receiver-ui-moving") : "") + statusTag;
                    string id = e.BeaconId;
                    c.AddSmallButton(tag, () =>
                    {
                        selectedId = id;
                        Send();
                        Compose();
                        return true;
                    }, ElementBounds.Fixed(0, y, w, 26), sel ? EnumButtonStyle.Normal : EnumButtonStyle.Small);
                    y += 30;
                }
            }

            c.AddSmallButton(HelmClient.L("receiver-ui-clear"), () =>
            {
                selectedId = "";
                Send();
                Compose();
                return true;
            }, ElementBounds.Fixed(0, y + 4, 150, 26), EnumButtonStyle.Small);

            SingleComposer = c.EndChildElements().Compose();
        }

        bool Adjust(double delta)
        {
            courseDeg = GameMath.Mod(courseDeg + delta, 360);
            Send();
            Compose();
            return true;
        }

        bool SetDirect()
        {
            var cur = data.Entries?.Find(e => e.BeaconId == selectedId);
            bool locked = cur != null && cur.State == (int)BeaconSignalState.Locked && cur.Bearing >= 0;
            courseDeg = locked ? cur.Bearing : GameMath.Mod(Math.Round(data.HeadingDeg), 360);
            Send();
            Compose();
            return true;
        }
    }
}
