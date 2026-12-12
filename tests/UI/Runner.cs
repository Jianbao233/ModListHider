using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Godot;
using ModListHider.UI;

public partial class Runner : Node
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private object _config = null!;
    private Type _configType = null!;
    private Type _identityType = null!;
    private MethodInfo _attach = null!;
    private string _configPath = string.Empty;
    private int _passes;

    public override async void _Ready()
    {
        try
        {
            var production = typeof(ForceHideToggleNode).Assembly;
            _configType = production.GetType("ModListHider.Config.ModListHiderConfig", true)!;
            _config = _configType.GetProperty("Instance", All)!.GetValue(null)!;
            _configPath = ProjectSettings.GlobalizePath("res://work/config/hidden_mods.json");
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
            _configType.GetField("_configPath", All)!.SetValue(_config, _configPath);
            _identityType = production.GetType("ModListHider.Core.HandshakeIdentity", true)!;
            _attach = production.GetType("ModListHider.UI.VanillaModeAttachPatch", true)!.GetMethod("Postfix", All)!;
            TranslationServer.SetLocale("zh_CN");

            // No game assembly loaded: exercise the real unsupported UI state first.
            SetFlag("ForceHideEnabled", false);
            SetFlag("VanillaMode", false);
            SaveConfig();
            Assert(!SupportsForceHide(), "real production capability check reports absent game API");
            var unsupported = NewScreen(new Vector2(1280, 720));
            var unavailable = unsupported.GetNode<ForceHideToggleNode>("ModsBorder/ModListHiderBar/ForceHideToggle");
            Assert(unavailable.Disabled && unavailable.Text.Contains("不可用"), "unsupported control displays unavailable and is disabled");
            Assert(unavailable.TooltipText.Contains("自行承担") && unavailable.TooltipText.Contains("下一次"), "Chinese tooltip states player responsibility and next connection timing");
            unavailable.ButtonPressed = true;
            Assert(!GetFlag("ForceHideEnabled") && !unavailable.ButtonPressed, "unsupported programmatic toggle cannot enable force mode");
            unsupported.Free();

            SetFlag("ForceHideEnabled", true);
            SaveConfig();
            var unsupportedSaved = NewScreen(new Vector2(1280, 720));
            var oldOn = unsupportedSaved.GetNode<ForceHideToggleNode>("ModsBorder/ModListHiderBar/ForceHideToggle");
            Assert(!oldOn.Disabled && oldOn.ButtonPressed, "unsupported saved ON setting remains switchable off");
            oldOn.ButtonPressed = false;
            Assert(!GetFlag("ForceHideEnabled") && oldOn.Disabled && !SavedForceFlag(), "unsupported saved ON can be disabled and persisted");
            unsupportedSaved.Free();

            string sdk = System.Environment.GetEnvironmentVariable("MODLISTHIDER_UI_SDK")
                ?? throw new InvalidOperationException("Set MODLISTHIDER_UI_SDK to the SDK snapshot directory.");
            AssemblyLoadContext.Default.Resolving += (_, name) =>
            {
                string candidate = Path.Combine(sdk, name.Name + ".dll");
                return File.Exists(candidate) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate) : null;
            };
            var game = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(sdk, "sts2.dll"));
            Assert(game.GetName().Name == "sts2" && SupportsForceHide(), "real SDK assembly enables modern API capability check");

            foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(2560, 1440) })
            {
                var screen = NewScreen(size);
                _attach.Invoke(null, new object[] { screen });
                Assert(screen.GetNode("ModsBorder/ModListHiderBar").GetChildren().Count(n => n.Name == "ForceHideToggle") == 1
                    && screen.GetNode("ModsBorder/ModListHiderBar").GetChildren().Count(n => n.Name == "VanillaModeToggle") == 1,
                    $"{size.X}x{size.Y} repeated attach deduplicates both production controls");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var force = screen.GetNode<ForceHideToggleNode>("ModsBorder/ModListHiderBar/ForceHideToggle");
                var eye = screen.GetNode<VanillaModeToggleNode>("ModsBorder/ModListHiderBar/VanillaModeToggle");
                var bounds = new Rect2(Vector2.Zero, size);
                Assert(bounds.Encloses(force.GetRect()) && bounds.Encloses(eye.GetRect())
                    && !force.GetRect().Intersects(eye.GetRect()),
                    $"{size.X}x{size.Y} controls fit screen and do not overlap");
                Assert(force.Position.X > eye.Position.X + eye.Size.X, $"{size.X}x{size.Y} force control sits right of large eye");
                GD.Print($"BOUNDS {size}: eye={eye.GetRect()}, force={force.GetRect()}");
                var bar = screen.GetNode<Panel>("ModsBorder/ModListHiderBar");
                var scroll = screen.GetNode<Control>("ModsBorder/ModsScrollContainer");
                Assert(bar.GetRect().End.Y <= scroll.Position.Y && scroll.Position.Y == 70, "toolbar reserves a single header above native scrolling rows");
                var row = new Control { Size = new Vector2(723, 72) };
                const string titleText = "超长中文标题·ExtraB 🌙 Multiplayer content with a long descriptive name and suffix";
                var title = new RichTextLabel { Name="Title", Text=titleText, Size = new Vector2(562, 72) };
                var platform = new Control { Name="PlatformIcon", Position=new Vector2(589,12), Size=new Vector2(48,48) };
                row.AddChild(title);
                row.AddChild(platform);
                scroll.AddChild(row);
                var small = new HideIconNode { Name = "HideIcon" };
                small.ConfigureIcon("ExtraB", false);
                row.AddChild(small);
                small.RefreshLayout();
                Assert(title.Text.EndsWith("…") && small.TooltipText.Contains(titleText)
                    && title.GetRect().End.X < small.Position.X && small.GetRect().End.X < platform.Position.X,
                    "long title is readable on hover with separate eye and source columns");
                platform.Position = new Vector2(1080, 12);
                row.Size = new Vector2(1214, 72);
                small.RefreshLayout();
                Assert(small.Position.X > 960 && title.Text.Length >= 35, "resizing repositions the eye and restores title space");
                using var click = new InputEventMouseButton { ButtonIndex=MouseButton.Left, Pressed=true };
                eye._GuiInput(click);
                Assert(small.IsEffectivelyHidden && !small.IsHiddenState, "global eye overrides visible row");
                small._GuiInput(click);
                eye._GuiInput(click);
                Assert(!small.IsEffectivelyHidden && !small.IsHiddenState, "covered clicks cannot corrupt saved selection");
                small._GuiInput(click);
                Assert(small.IsHiddenState, "row picks up exact setting after click");
                eye._GuiInput(click);
                eye._GuiInput(click);
                Assert(small.IsEffectivelyHidden && small.IsHiddenState, "individual hidden row survives override");
                small._GuiInput(click);
                Assert(!force.Disabled && !force.ButtonPressed, "supported control starts OFF");
                force.ButtonPressed = true;
                Assert(GetFlag("ForceHideEnabled") && SavedForceFlag() && force.Text.Contains("开启"), "Toggled ON signal persists force flag and updates label");
                force.ButtonPressed = false;
                Assert(!GetFlag("ForceHideEnabled") && !SavedForceFlag() && force.Text.Contains("关闭"), "Toggled OFF signal persists force flag and updates label");
                screen.Free();
            }

            SetFlag("ForceHideEnabled", true);
            SetFlag("VanillaMode", true);
            SaveConfig();
            SetFlag("ForceHideEnabled", false);
            SetFlag("VanillaMode", false);
            var restored = NewScreen(new Vector2(1920, 1080));
            var restoredForce = restored.GetNode<ForceHideToggleNode>("ModsBorder/ModListHiderBar/ForceHideToggle");
            var restoredEye = restored.GetNode<VanillaModeToggleNode>("ModsBorder/ModListHiderBar/VanillaModeToggle");
            Assert(restoredForce.ButtonPressed && restoredEye.IsVanillaOn, "screen recreation restores both saved settings from production config");
            restoredEye._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
            Assert(!GetFlag("VanillaMode") && !restoredEye.IsVanillaOn && SavedForceFlag(), "large eye click persists Vanilla OFF independently of Force ON");
            restored.Free();

            TranslationServer.SetLocale("en");
            var english = NewScreen(new Vector2(1920, 1080));
            var englishForce = english.GetNode<ForceHideToggleNode>("ModsBorder/ModListHiderBar/ForceHideToggle");
            var englishEye = english.GetNode<VanillaModeToggleNode>("ModsBorder/ModListHiderBar/VanillaModeToggle");
            GD.Print($"LOCALE en label={englishForce.Text}");
            Assert(englishForce.Text == "Force Hide: ON", "explicit English locale overrides Chinese OS for force label");
            Assert(englishForce.TooltipText.Contains("Players accept responsibility") && !englishForce.TooltipText.Contains("自行承担"), "explicit English locale uses English force tooltip");
            Assert(englishEye.TooltipText.StartsWith("Hide all", StringComparison.Ordinal), "explicit English locale uses English large-eye tooltip");
            english.Free();

            TranslationServer.SetLocale("zh_CN");
            var chinese = NewScreen(new Vector2(1920, 1080));
            var chineseForce = chinese.GetNode<ForceHideToggleNode>("ModsBorder/ModListHiderBar/ForceHideToggle");
            var chineseEye = chinese.GetNode<VanillaModeToggleNode>("ModsBorder/ModListHiderBar/VanillaModeToggle");
            Assert(chineseForce.Text == "强制隐藏：开启", "switching back to Chinese restores force label");
            Assert(chineseForce.TooltipText.Contains("自行承担") && !chineseForce.TooltipText.Contains("Players accept responsibility"), "switching back to Chinese restores force tooltip");
            Assert(chineseEye.TooltipText.Contains("隐藏全部"), "switching back to Chinese restores large-eye tooltip");
            chinese.Free();
            Assert(Directory.GetFiles(Path.GetDirectoryName(_configPath)!, "*.tmp").Length == 0, "all UI saves leave no temporary files");
            GD.Print($"UI TESTS PASSED: {_passes}. Production assembly: {production.GetName().FullName}. SDK: {game.Location}. Config: {_configPath}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("UI TESTS FAILED: " + ex);
            GetTree().Quit(1);
        }
    }

    private Control NewScreen(Vector2 size)
    {
        var screen = new Control { Size = size };
        var border = new Panel { Name="ModsBorder", Position = new Vector2(100, 100), Size = new Vector2(739, 570) };
        var scroll = new Control { Name = "ModsScrollContainer", OffsetTop = 8, OffsetBottom = 560, OffsetRight = 723 };
        screen.AddChild(border);
        border.AddChild(scroll);
        AddChild(screen);
        _attach.Invoke(null, new object[] { screen });
        return screen;
    }

    private void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _passes++;
        GD.Print("PASS " + message);
    }

    private bool SupportsForceHide() => (bool)_identityType.GetProperty("SupportsForceHide", All)!.GetValue(null)!;
    private void SetFlag(string name, bool value) => _configType.GetProperty(name, All)!.SetValue(_config, value);
    private bool GetFlag(string name) => (bool)_configType.GetProperty(name, All)!.GetValue(_config)!;
    private void SaveConfig() => _configType.GetMethod("Save", All)!.Invoke(_config, null);
    private bool SavedForceFlag()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(_configPath));
        return json.RootElement.GetProperty("force_hide_enabled").GetBoolean();
    }
}
