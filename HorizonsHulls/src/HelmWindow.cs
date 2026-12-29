using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HorizonsHulls
{
    /// <summary>The window of icons behind the tool mode key, for whoever has the helm: holds, climb trim, and how much to show of the gauges.</summary>
    public sealed class HelmWindow : GuiDialog
    {
        readonly HelmClient helm;
        readonly List<SkillItem> holds, trims;
        LoadedTexture lamp;
        string says = "";

        public HelmWindow(ICoreClientAPI capi, HelmClient helm) : base(capi)
        {
            this.helm = helm;
            SkillItem Icon(string code, DrawSkillIconDelegate draw) => new SkillItem { Code = new AssetLocation("horizonshulls", code), Name = HelmClient.L("win-" + code), Description = HelmClient.L("win-" + code + "-desc"), RenderHandler = Lamp }.WithIcon(capi, draw);
            holds = new() { Icon("height", GaugeArt.HeightIcon), Icon("heading", GaugeArt.HeadingIcon), Icon("speed", GaugeArt.SpeedIcon), Icon("place", GaugeArt.PlaceIcon), Icon("amidships", GaugeArt.WheelIcon) };
            trims = new() { Icon("sink", GaugeArt.DownIcon), Icon("level", GaugeArt.LevelIcon), Icon("climb", GaugeArt.UpIcon), Icon("agl", GaugeArt.GroundIcon), Icon("gauges", GaugeArt.GaugesIcon) };
        }

        public override string ToggleKeyCombinationCode => null;

        Holds Of(string code) => code switch { "height" => Holds.Height, "heading" => Holds.Heading, "speed" => Holds.Speed, "place" => Holds.Place, _ => Holds.None };

        void Lamp(AssetLocation code, float dt, double x, double y)
        {
            var s = helm.Status; var h = Of(code.Path);
            bool on = h != Holds.None ? (s.On & h) != 0 : code.Path switch { "sink" => s.Trim < 0, "climb" => s.Trim > 0, "agl" => helm.Settings.AboveGround, _ => false };
            if (!on) return;
            lamp ??= GaugeArt.Texture(capi, 12, 12, (c, w, _) => GaugeArt.Dot(c, w / 2, w / 2, w * .4, GaugeArt.White));
            double size = GuiElement.scaled(12);
            capi.Render.Render2DTexture(lamp.TextureId, (float)(x + GuiElement.scaled(34)), (float)(y + GuiElement.scaled(3)), (float)size, (float)size, 60, (s.Failing & h) != 0 ? GaugeArt.LampBad : GaugeArt.LampOn);
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            ClearComposers();
            says = "";
            double slot = GuiElementPassiveItemSlot.unscaledSlotSize + GuiElementItemSlotGridBase.unscaledSlotPadding, wide = 5 * slot;
            var top = ElementBounds.Fixed(0, 0, wide, slot);
            var second = ElementBounds.Fixed(0, slot + 4, wide, slot);
            var name = ElementBounds.Fixed(0, 2 * slot + 12, wide, 22);
            var more = ElementBounds.Fixed(0, 2 * slot + 36, wide, 76);
            var comp = capi.Gui.CreateCompo("horizonshulls-helm", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle).WithFixedAlignmentOffset(0, 90))
                .AddShadedDialogBG(ElementStdBounds.DialogBackground().WithFixedPadding(GuiStyle.ElementToDialogPadding / 2), false)
                .BeginChildElements()
                .AddSkillItemGrid(holds, holds.Count, 1, i => Click(holds[i]), top, "holds")
                .AddSkillItemGrid(trims, trims.Count, 1, i => Click(trims[i]), second, "trims")
                .AddDynamicText(HelmClient.L("win-title"), CairoFont.WhiteSmallishText(), name, "name")
                .AddDynamicText(HelmClient.L("win-help"), CairoFont.WhiteDetailText(), more, "more");
            if (helm.Status.IsHelicopter)
            {
                int cols = helm.Status.HasSling ? 3 : 2;
                double bw = (wide - 6 * (cols - 1)) / cols;
                comp.AddSmallButton(HelmClient.L("over-title"), LookOver, ElementBounds.Fixed(0, 2 * slot + 116, bw, 24), EnumButtonStyle.Small)
                    .AddSmallButton(HelmClient.L(helm.Status.HeliManual ? "win-heli-manual" : "win-heli-assist"), ToggleHeliMode, ElementBounds.Fixed(bw + 6, 2 * slot + 116, bw, 24), EnumButtonStyle.Small);
                if (helm.Status.HasSling)
                    comp.AddSmallButton(HelmClient.L(helm.Status.SlingAttached ? "win-sling-drop" : "win-sling-hook"), ToggleSling, ElementBounds.Fixed(2 * (bw + 6), 2 * slot + 116, bw, 24), EnumButtonStyle.Small);
            }
            else if (helm.Status.HasFlaps)
            {
                double halfW = (wide - 6) * 0.5;
                comp.AddSmallButton(HelmClient.L("over-title"), LookOver, ElementBounds.Fixed(0, 2 * slot + 116, halfW, 24), EnumButtonStyle.Small)
                    .AddSmallButton(HelmClient.L("win-flaps", Math.Round(helm.Status.Flaps * 100)), StepFlaps, ElementBounds.Fixed(halfW + 6, 2 * slot + 116, halfW, 24), EnumButtonStyle.Small);
            }
            else if (helm.Status.HasSling)
            {
                double halfW = (wide - 6) * 0.5;
                comp.AddSmallButton(HelmClient.L("over-title"), LookOver, ElementBounds.Fixed(0, 2 * slot + 116, halfW, 24), EnumButtonStyle.Small)
                    .AddSmallButton(HelmClient.L(helm.Status.SlingAttached ? "win-sling-drop" : "win-sling-hook"), ToggleSling, ElementBounds.Fixed(halfW + 6, 2 * slot + 116, halfW, 24), EnumButtonStyle.Small);
            }
            else comp.AddSmallButton(HelmClient.L("over-title"), LookOver, ElementBounds.Fixed(0, 2 * slot + 116, wide, 24), EnumButtonStyle.Small);
            if (helm.Status.HasBalloon || helm.Status.MostRotors > 0) comp.AddSmallButton(HelmClient.L("win-destination"), Destination, ElementBounds.Fixed(0, 2 * slot + 146, wide, 24), EnumButtonStyle.Small, "destination");
            SingleComposer = comp.EndChildElements().Compose();
            SingleComposer.GetSkillItemGrid("holds").OnSlotOver = i => Over(holds, i);
            SingleComposer.GetSkillItemGrid("trims").OnSlotOver = i => Over(trims, i);
        }

        /// <summary>The whole ship with her weight and balance, in a window of its own.</summary>
        public bool LookOver() { capi.ModLoader.GetModSystem<Overview.OverviewClient>().Open(helm.Status.Ship); TryClose(); return true; }
        /// <summary>Asks for the list of places. It opens in a window of its own when the answer comes.</summary>
        public bool Destination() { helm.Order(new SetOut { Order = HelmOrder.Ask }); TryClose(); return true; }
        bool StepFlaps() { helm.Send(new HelmInput { FlapsStep = 1 }); TryClose(); return true; }
        bool ToggleHeliMode() { helm.Send(new HelmInput { ToggleHeliManual = true }); TryClose(); return true; }
        bool ToggleSling() { helm.Send(new HelmInput { ToggleSling = true }); TryClose(); return true; }

        void Over(List<SkillItem> row, int i)
        {
            if (i < 0 || i >= row.Count || says == row[i].Code.Path) return;
            says = row[i].Code.Path;
            SingleComposer.GetDynamicText("name").SetNewText(row[i].Name);
            SingleComposer.GetDynamicText("more").SetNewText(row[i].Description);
        }

        /// <summary>What a click on an icon does. The robot player clicks here too.</summary>
        public void Click(string code) => Click(holds.Concat(trims).First(i => i.Code.Path == code));
        void Click(SkillItem item)
        {
            switch (item.Code.Path)
            {
                case "height": helm.Send(new HelmInput { Trim = 100 }); break;
                case "level": helm.Send(new HelmInput { Trim = 100 }); break;
                case "climb": helm.Send(new HelmInput { Trim = 1 }); break;
                case "sink": helm.Send(new HelmInput { Trim = -1 }); break;
                case "amidships": helm.Amidships(); break;
                case "agl": helm.Settings.AboveGround = !helm.Settings.AboveGround; helm.Save(); break;
                case "gauges": helm.Settings.Gauges = (helm.Settings.Gauges + 1) % 3; helm.Save(); break;
                default: helm.Send(new HelmInput { Toggle = Of(item.Code.Path) }); break;
            }
        }

        public override void Dispose()
        {
            foreach (var i in holds.Concat(trims)) i.Dispose();
            lamp?.Dispose();
            base.Dispose();
        }
    }
}
