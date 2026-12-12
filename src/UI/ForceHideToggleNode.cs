using System;
using Godot;

namespace ModListHider.UI
{
    /// <summary>Explicit opt-in beside the all-mods eye; follows the modding screen lifetime.</summary>
    public partial class ForceHideToggleNode : Button
    {
        private bool _supported;

        public override void _Ready()
        {
            ToggleMode = true;
            FocusMode = FocusModeEnum.None;
            MouseFilter = MouseFilterEnum.Stop;
            CustomMinimumSize = new Vector2(210f, 48f);
            _supported = Core.HandshakeIdentity.SupportsForceHide;
            SetPressedNoSignal(Config.ModListHiderConfig.Instance.ForceHideEnabled);
            Toggled += OnToggled;
            MouseEntered += RefreshTooltip;
            RefreshAppearance();
            RefreshTooltip();
        }

        private void OnToggled(bool on)
        {
            if (on && !_supported)
            {
                SetPressedNoSignal(false);
                RefreshAppearance();
                RefreshTooltip();
                return;
            }
            Config.ModListHiderConfig.Instance.SetForceHideEnabled(on);
            RefreshAppearance();
            RefreshTooltip();
        }

        private void RefreshAppearance()
        {
            // An unsupported host can still switch an old saved ON setting off.
            Disabled = !_supported && !Config.ModListHiderConfig.Instance.ForceHideEnabled;
            bool chinese = PreferChinese();
            Text = !_supported ? (chinese ? "强制隐藏：不可用" : "Force Hide: unavailable")
                : ButtonPressed ? (chinese ? "强制隐藏：开启" : "Force Hide: ON")
                : (chinese ? "强制隐藏：关闭" : "Force Hide: OFF");
            var color = !_supported ? new Color(0.55f, 0.55f, 0.55f)
                : ButtonPressed ? new Color(1f, 0.55f, 0.22f)
                : new Color(0.3f, 0.85f, 1f);
            foreach (var state in new[] { "normal", "hover", "pressed", "disabled", "focus" })
            {
                var style = new StyleBoxFlat
                {
                    BgColor = new Color(0.08f, 0.1f, 0.12f, 0.85f),
                    BorderColor = color,
                    BorderWidthLeft = 1,
                    BorderWidthTop = 1,
                    BorderWidthRight = 1,
                    BorderWidthBottom = 1,
                    CornerRadiusTopLeft = 5,
                    CornerRadiusTopRight = 5,
                    CornerRadiusBottomLeft = 5,
                    CornerRadiusBottomRight = 5
                };
                AddThemeStyleboxOverride(state, style);
            }
            AddThemeColorOverride("font_color", color);
            AddThemeColorOverride("font_hover_color", color);
            AddThemeColorOverride("font_pressed_color", color);
            AddThemeColorOverride("font_disabled_color", color);
            AddThemeFontSizeOverride("font_size", 17);
        }

        private void RefreshTooltip()
        {
            var status = Core.HandshakeIdentity.LastStatus;
            TooltipText = PreferChinese()
                ? "强制隐藏所选内容 Mod，并尝试使用排除这些内容后的联机 hash。\n"
                    + "开启大眼睛时隐藏全部 Mod。不同步或断连由玩家自行承担。\n"
                    + "设置于下一次建房或入房生效。\n" + status
                : "Force-hide selected content mods and attempt a multiplayer hash without their content.\n"
                    + "The large eye hides all mods. Players accept responsibility for desyncs or disconnects.\n"
                    + "Applies to the next host/join attempt.\n" + status;
        }

        private static bool PreferChinese()
        {
            var locale = TranslationServer.GetLocale();
            if (!string.IsNullOrEmpty(locale))
                return locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            return OS.GetLocale().StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }
    }
}
