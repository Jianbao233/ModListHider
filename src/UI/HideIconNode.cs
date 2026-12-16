using System;
using System.IO;
using System.Globalization;
using System.Reflection;
using Godot;
using ModListHider.Core;

namespace ModListHider.UI
{
    public partial class HideIconNode : Control
    {
        internal const string Group = "ModListHiderEyes";
        public bool IsEffectivelyHidden => Config.ModListHiderConfig.Instance.VanillaMode || IsHiddenState;
        private string? _fullTitle;
        private string? _lastTitle;
        private static bool _texturesLoaded;
        private static Texture2D? _openIconTex;
        private static Texture2D? _closedIconTex;

        private Control? _parentRow;
        private Action? _parentResizedHandler;

        public string ModId { get; set; } = "";
        public bool IsHiddenState { get; private set; }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            FocusMode = FocusModeEnum.None;
            AddToGroup(Group);
            VisibilityChanged += RefreshVisibility;
            RefreshVisibility();

            EnsureTexturesLoaded();
            UpdateVisuals();

            HookParentResized();
            Callable.From(RepositionAfterParentLayout).CallDeferred();
        }

        public override void _ExitTree()
        {
            UnhookParentResized();
        }

        public override void _Draw()
        {
            var sz = Size;
            if (sz.X < 2f || sz.Y < 2f)
                return;

            var tex = IsEffectivelyHidden ? _closedIconTex : _openIconTex;
            if (tex != null)
            {
                DrawTextureRect(tex, new Rect2(Vector2.Zero, sz), false);
                return;
            }

            var col = IsEffectivelyHidden
                ? new Color(0.62f, 0.62f, 0.62f, 1.0f)
                : Colors.White;

            if (IsEffectivelyHidden)
                DrawClosedEye(col, sz);
            else
                DrawOpenEye(col, sz);
        }

        public void ConfigureIcon(string modId, bool hidden)
        {
            ModId = modId;
            IsHiddenState = hidden;
            ApplyAnchorsAndOffsets();
            UpdateVisuals();
        }

        public void RefreshLayout()
        {
            ApplyAnchorsAndOffsets();
            QueueRedraw();
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton mb
                && mb.Pressed
                && mb.ButtonIndex == MouseButton.Left)
            {
                AcceptEvent();
                var cfg = Config.ModListHiderConfig.Instance;
                if (cfg.VanillaMode) return;
                cfg.ToggleHidden(ModId);
                cfg.Save();
                GetTree().CallGroup(Group, nameof(RefreshVisibility));
                GetTree().CallGroup("ModListHiderSummary", nameof(HideStatusLabel.Refresh));
                PlayClickSound();
                GD.Print($"[ModListHider] Toggled '{ModId}' hidden={IsHiddenState}");
            }
        }

        public void RefreshVisibility()
        {
            var cfg = Config.ModListHiderConfig.Instance;
            IsHiddenState = cfg.IsHidden(ModId);
            Modulate = cfg.VanillaMode ? new Color("e7aa99") : Colors.White;
            MouseDefaultCursorShape = cfg.VanillaMode ? CursorShape.Arrow : CursorShape.PointingHand;
            var tip = cfg.VanillaMode
                ? HideUi.Local("全部隐藏中，点击上方“恢复逐项”后可单独设置。", "All hidden. Click Restore to edit individual choices.")
                : IsHiddenState ? HideUi.Local("已选中隐藏。启用 JML 联机功能的模组仍可见。点击取消。", "Selected for hiding. Mods with active JML features stay visible. Click to undo.")
                : HideUi.Local("联机可见，点击隐藏。", "Visible in multiplayer. Click to hide.");
            TooltipText = (_fullTitle ?? ModId) + "\n" + tip;
            QueueRedraw();
        }

        public override Control _MakeCustomTooltip(string forText) => HideUi.Message(forText);

        private void HookParentResized()
        {
            _parentRow = GetParent() as Control;
            if (_parentRow == null) return;

            _parentResizedHandler = OnParentResized;
            _parentRow.Resized += _parentResizedHandler;
            _parentRow.VisibilityChanged += _parentResizedHandler;
        }

        private void UnhookParentResized()
        {
            if (_parentRow != null && _parentResizedHandler != null)
            {
                try { _parentRow.Resized -= _parentResizedHandler; _parentRow.VisibilityChanged -= _parentResizedHandler; }
                catch { /* parent may be already disposed */ }
            }
            _parentRow = null;
            _parentResizedHandler = null;
        }

        private void OnParentResized()
        {
            ApplyAnchorsAndOffsets();
            QueueRedraw();
        }

        private static void EnsureTexturesLoaded()
        {
            if (_texturesLoaded)
                return;

            _texturesLoaded = true;
            _openIconTex = TryLoadTexture(
                IconResourcePaths.EyeOpenSmallRes,
                IconResourcePaths.EyeOpenSmallRelativeToModDir);
            _closedIconTex = TryLoadTexture(
                IconResourcePaths.EyeClosedSmallRes,
                IconResourcePaths.EyeClosedSmallRelativeToModDir);
        }

        private static Texture2D? TryLoadTexture(string resPath, string relativeToModDir)
        {
            try
            {
                var fromRes = ResourceLoader.Exists(resPath) ? GD.Load<Texture2D>(resPath) : null;
                if (fromRes != null)
                    return fromRes;

                var dllPath = Assembly.GetExecutingAssembly().Location;
                var dllDir = Path.GetDirectoryName(dllPath);
                if (string.IsNullOrEmpty(dllDir))
                    return null;

                var iconPath = Path.Combine(dllDir, relativeToModDir);
                if (!File.Exists(iconPath))
                    return null;

                var img = Image.LoadFromFile(iconPath);
                if (img == null || img.IsEmpty())
                    return null;

                return ImageTexture.CreateFromImage(img);
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[ModListHider] Failed to load icon '{resPath}': {ex.Message}");
                return null;
            }
        }

        private void ApplyAnchorsAndOffsets()
        {
            if (GetParent() is not Control row) return;
            var platform = row.GetNodeOrNull<Control>("PlatformIcon");
            var anchor = platform ?? row.GetNodeOrNull<Control>("Tickbox");
            if (anchor == null || row.Size.X < 100 || row.Size.Y < 24)
            {
                Visible = false;
                return;
            }

            // Fixed column before the source icon. Avoid using our own icon as an anchor
            // when the row is resized or a second mod adds controls.
            float size = Mathf.Min(48, row.Size.Y);
            float left = anchor.Position.X - size - 12;
            if (left < 0) { Visible = false; return; }
            Position = new Vector2(left, (row.Size.Y - size) / 2);
            Size = new Vector2(size, size);
            Visible = true;
            if (row.GetNodeOrNull<RichTextLabel>("Title") is not { } title) return;
            if (_fullTitle == null || title.Text != _lastTitle) _fullTitle = title.Text;
            float width = Mathf.Max(1, left - title.Position.X - 12);
            title.Size = new Vector2(width, title.Size.Y);
            title.ClipContents = true;
            title.AutowrapMode = TextServer.AutowrapMode.Off;
            _lastTitle = FitTitle(title, _fullTitle, width);
            if (title.Text != _lastTitle) title.Text = _lastTitle;
            RefreshVisibility();
        }

        // Preserve the native label, theme and load-state tint. Measure in graphemes
        // so CJK, surrogate pairs and combining marks survive shortening.
        private static string FitTitle(RichTextLabel title, string full, float width)
        {
            var font = title.GetThemeFont("normal_font");
            var size = Math.Max(24, title.GetThemeFontSize("normal_font_size"));
            bool Fits(string text) => font.GetStringSize(text, fontSize: size).X <= width;
            if (Fits(full)) return full;
            var starts = StringInfo.ParseCombiningCharacters(full);
            int low = 0, high = starts.Length;
            while (low + 1 < high)
            {
                int mid = (low + high) / 2;
                if (Fits(full[..starts[mid]] + "…")) low = mid;
                else high = mid;
            }
            return low == 0 ? "…" : full[..starts[low]].TrimEnd() + "…";
        }

        private void RepositionAfterParentLayout()
        {
            if (!IsInsideTree())
                return;

            ApplyAnchorsAndOffsets();
            QueueRedraw();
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

        private void UpdateVisuals()
        {
            QueueRedraw();
        }

        private void PlayClickSound()
        {
            try
            {
                var sfxType = GameReflection.FindGameType("MegaCrit.Sts2.Core.Commands.SfxCmd");
                var playMethod = sfxType?.GetMethod("Play",
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(string), typeof(float) }, null);
                playMethod?.Invoke(null, new object[]
                {
                    IsHiddenState ? "event:/sfx/ui/clicks/ui_checkbox_off"
                        : "event:/sfx/ui/clicks/ui_checkbox_on",
                    1f
                });
            }
            catch
            {
            }
        }
    }
}
