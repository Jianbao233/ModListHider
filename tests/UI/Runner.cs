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
            var unavailable = unsupported.GetNode<ForceHideToggleNode>("ForceHideToggle");
            Assert(unavailable.Disabled && unavailable.Text.Contains("不可用"), "unsupported control displays unavailable and is disabled");
            Assert(unavailable.TooltipText.Contains("自行承担") && unavailable.TooltipText.Contains("下一次"), "Chinese tooltip states player responsibility and next connection timing");
            unavailable.ButtonPressed = true;
            Assert(!GetFlag("ForceHideEnabled") && !unavailable.ButtonPressed, "unsupported programmatic toggle cannot enable force mode");
            unsupported.Free();

            SetFlag("ForceHideEnabled", true);
            SaveConfig();
            var unsupportedSaved = NewScreen(new Vector2(1280, 720));
            var oldOn = unsupportedSaved.GetNode<ForceHideToggleNode>("ForceHideToggle");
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
                Assert(screen.GetChildren().Count(n => n.Name == "ForceHideToggle") == 1
                    && screen.GetChildren().Count(n => n.Name == "VanillaModeToggle") == 1,
                    $"{size.X}x{size.Y} repeated attach deduplicates both production controls");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var force = screen.GetNode<ForceHideToggleNode>("ForceHideToggle");
                var eye = screen.GetNode<VanillaModeToggleNode>("VanillaModeToggle");
                var bounds = new Rect2(Vector2.Zero, size);
                Assert(bounds.Encloses(force.GetRect()) && bounds.Encloses(eye.GetRect())
                    && !force.GetRect().Intersects(eye.GetRect()),
                    $"{size.X}x{size.Y} controls fit screen and do not overlap");
                Assert(force.Position.X > eye.Position.X + eye.Size.X, $"{size.X}x{size.Y} force control sits right of large eye");
                GD.Print($"BOUNDS {size}: eye={eye.GetRect()}, force={force.GetRect()}");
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
            var restoredForce = restored.GetNode<ForceHideToggleNode>("ForceHideToggle");
            var restoredEye = restored.GetNode<VanillaModeToggleNode>("VanillaModeToggle");
            Assert(restoredForce.ButtonPressed && restoredEye.IsVanillaOn, "screen recreation restores both saved settings from production config");
            restoredEye._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
            Assert(!GetFlag("VanillaMode") && !restoredEye.IsVanillaOn && SavedForceFlag(), "large eye click persists Vanilla OFF independently of Force ON");
            restored.Free();

            TranslationServer.SetLocale("en");
            var english = NewScreen(new Vector2(1920, 1080));
            var englishForce = english.GetNode<ForceHideToggleNode>("ForceHideToggle");
            var englishEye = english.GetNode<VanillaModeToggleNode>("VanillaModeToggle");
            GD.Print($"LOCALE en label={englishForce.Text}");
            Assert(englishForce.Text == "Force Hide: ON", "explicit English locale overrides Chinese OS for force label");
            Assert(englishForce.TooltipText.Contains("Players accept responsibility") && !englishForce.TooltipText.Contains("自行承担"), "explicit English locale uses English force tooltip");
            Assert(englishEye.TooltipText.StartsWith("Vanilla mode: OFF", StringComparison.Ordinal), "explicit English locale uses English large-eye tooltip");
            english.Free();

            TranslationServer.SetLocale("zh_CN");
            var chinese = NewScreen(new Vector2(1920, 1080));
            var chineseForce = chinese.GetNode<ForceHideToggleNode>("ForceHideToggle");
            var chineseEye = chinese.GetNode<VanillaModeToggleNode>("VanillaModeToggle");
            Assert(chineseForce.Text == "强制隐藏：开启", "switching back to Chinese restores force label");
            Assert(chineseForce.TooltipText.Contains("自行承担") && !chineseForce.TooltipText.Contains("Players accept responsibility"), "switching back to Chinese restores force tooltip");
            Assert(chineseEye.TooltipText.StartsWith("原版模式：已关闭", StringComparison.Ordinal), "switching back to Chinese restores large-eye tooltip");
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
