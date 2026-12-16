using System;
using System.Reflection;
using Godot;

namespace ModListHider.UI
{
    public partial class VanillaModeToggleNode : Control
    {
        /// <summary>Current Vanilla Mode state (true = ON = all mods hidden from MP).</summary>
        public bool IsVanillaOn { get; private set; }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            FocusMode = FocusModeEnum.None;
            CustomMinimumSize = new Vector2(48, 48);
            UpdateTooltip();
            UpdateVisuals();
        }

        private void UpdateTooltip()
        {
            MouseDefaultCursorShape = CursorShape.PointingHand;
            TooltipText = IsVanillaOn
                ? HideUi.Local("点击恢复逐项选择。启用 JML 联机功能的模组仍可见，请在对应模组中关闭功能。", "Click to restore selections. Mods with active JML multiplayer features stay visible until you disable those features.")
                : HideUi.Local("隐藏全部并保留逐项选择。开启多人快速 SL 等 JML 联机功能的模组仍可见，请在对应模组中关闭功能。", "Hide all and keep your selections. Mods with active JML features stay visible. Turn off multiplayer Quick SL in its own settings.");
        }

        public override Control _MakeCustomTooltip(string forText) => HideUi.Message(forText);

        public override void _Draw()
        {
            var sz = new Vector2(48, 48);

            // Cyan = Vanilla OFF (normal), Red = Vanilla ON (active/hiding)
            var col = IsVanillaOn
                ? new Color(1.0f, 0.3f, 0.3f, 1.0f)   // Red = Vanilla ON (active)
                : new Color(0.3f, 0.85f, 1.0f, 1.0f); // Cyan = Vanilla OFF (normal)

            var text = IsVanillaOn ? HideUi.Local("恢复逐项", "Restore") : HideUi.Local("隐藏全部", "Hide all");
            var font = GetThemeFont("font", "Label");
            DrawString(font, new Vector2(53, 32), text, HorizontalAlignment.Left, 109, 22, col);
            if (IsVanillaOn)
                DrawClosedEye(col, sz);
            else
                DrawOpenEye(col, sz);
        }

        private void DrawOpenEye(Color col, Vector2 sz)
        {
            float cx = sz.X * 0.5f;
            float cy = sz.Y * 0.5f;
            float rx = sz.X * 0.36f;
            float ry = sz.Y * 0.20f;
            DrawEllipseOutline(new Vector2(cx, cy), rx, ry, col, 2.2f);
            float pr = Mathf.Min(sz.X, sz.Y) * 0.09f;
            DrawCircle(new Vector2(cx + rx * 0.2f, cy), pr, col);
        }

        private void DrawClosedEye(Color col, Vector2 sz)
        {
            float cx = sz.X * 0.5f;
            float cy = sz.Y * 0.5f;
            float r = sz.X * 0.34f;
            DrawArc(new Vector2(cx, cy), r, 0.2f * Mathf.Pi, 0.8f * Mathf.Pi, 14, col, 2.2f, true);
        }

        private void DrawEllipseOutline(Vector2 center, float rx, float ry, Color col, float width)
        {
            const int seg = 22;
            var pts = new Vector2[seg + 1];
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg * Mathf.Tau;
                pts[i] = center + new Vector2(Mathf.Cos(t) * rx, Mathf.Sin(t) * ry);
            }
            DrawPolyline(pts, col, width, true);
        }

        /// <summary>
        /// Configure the button state and apply layout anchors.
        /// </summary>
        /// <param name="vanillaMode">Current Vanilla Mode setting.</param>
        public void Configure(bool vanillaMode)
        {
            IsVanillaOn = vanillaMode;
            UpdateTooltip();
            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            QueueRedraw();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb
                && mb.Pressed
                && mb.ButtonIndex == MouseButton.Left)
            {
                IsVanillaOn = !IsVanillaOn;
                Config.ModListHiderConfig.Instance.SetVanillaMode(IsVanillaOn);
                GetTree().CallGroup(HideIconNode.Group, nameof(HideIconNode.RefreshVisibility));
                GetParent().GetNodeOrNull<HideStatusLabel>("HideStatus")?.Refresh();
                UpdateTooltip();
                UpdateVisuals();
                PlayClickSound();
                GD.Print($"[ModListHider] VanillaMode toggled: {IsVanillaOn}");
                AcceptEvent();
            }
        }

        private void PlayClickSound()
        {
            try
            {
                var sfxType = Core.GameReflection.FindGameType("MegaCrit.Sts2.Core.Commands.SfxCmd");
                var playMethod = sfxType?.GetMethod("Play",
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(string), typeof(float) }, null);
                playMethod?.Invoke(null, new object[]
                {
                    IsVanillaOn ? "event:/sfx/ui/clicks/ui_checkbox_off"
                        : "event:/sfx/ui/clicks/ui_checkbox_on",
                    1f
                });
            }
            catch
            {
                // Audio is optional
            }
        }
    }
}
