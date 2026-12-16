using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Godot;
using ModListHider.Core;

namespace ModListHider.UI;

// LocalDefault also runs in single-player and replay. Only publish the result
// when a real multiplayer service consumes the prepared identity.
[HarmonyPatch]
internal static class ConnectionNotice
{
    private static string _zh = "尚未尝试联机", _en = "No connection attempted";
    internal static bool Failed { get; private set; }
    internal static string Status => HideUi.Local(_zh, _en);
    private static IEnumerable<MethodBase> TargetMethods()
    {
        const string prefix = "MegaCrit.Sts2.Core.Multiplayer.";
        var info = GameReflection.FindGameType(prefix + "PeerVersionInfo");
        if (info == null) yield break;
        foreach (var name in new[] { "NetHostGameService", "NetClientGameService" })
        {
            var ctor = GameReflection.FindGameType(prefix + name)?.GetConstructor(new[] { info });
            if (ctor != null) yield return ctor;
        }
    }
    private static bool Prepare() => TargetMethods().Any();

    private static void Postfix()
    {
        _zh = HandshakeIdentity.Status(true);
        _en = HandshakeIdentity.Status(false);
        Failed = HandshakeIdentity.Failed;
        try { HideUi.RefreshNotice(); }
        catch (Exception e) { GD.PrintErr("[ModListHider] Notice unavailable: " + e.Message); }
    }
}

internal static class HideUi
{
    internal static bool Chinese => TranslationServer.GetLocale().StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    internal static string Local(string zh, string en) => Chinese ? zh : en;

    internal static PanelContainer Message(string text, bool warning = false)
    {
        var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat
        {
            BgColor = new Color("101c2b"), BorderColor = new Color(warning ? "efac58" : "6098bc"),
            ContentMarginLeft = 15, ContentMarginRight = 15, ContentMarginTop = 10, ContentMarginBottom = 10
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(6);
        box.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Text = text, MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(warning ? 580 : 420, 0)
        };
        label.AddThemeFontSizeOverride("font_size", 20);
        label.AddThemeColorOverride("font_color", new Color("fff2d8"));
        box.AddChild(label);
        return box;
    }

    // The settings screen is normally closed when the game creates its handshake.
    internal static void RefreshNotice()
    {
        Callable.From(() =>
        {
            if (Engine.GetMainLoop() is not SceneTree tree) return;
            const string name = "ModListHiderNotice";
            var previous = tree.Root.GetNodeOrNull<CanvasLayer>(name);
            if (previous != null) { tree.Root.RemoveChild(previous); previous.QueueFree(); }
            tree.CallGroup("ModListHiderSummary", nameof(HideStatusLabel.Refresh));
            if (!ConnectionNotice.Failed) return;
            var layer = new CanvasLayer { Name = name, Layer = 105 };
            tree.Root.AddChild(layer);
            var box = Message(ConnectionNotice.Status, true);
            layer.AddChild(box);
            GD.Print("[ModListHider] Displaying connection notice: " + ConnectionNotice.Status);
            box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, Control.LayoutPresetMode.Minsize, 26);
            tree.CreateTimer(8).Timeout += () =>
            {
                if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
            };
        }).CallDeferred();
    }
}

public partial class HideStatusLabel : Label
{
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Center;
        ClipText = true;
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddThemeFontSizeOverride("font_size", 20);
        AddToGroup("ModListHiderSummary");
        VisibilityChanged += Refresh;
        Refresh();
    }

    public void Refresh()
    {
        var cfg = Config.ModListHiderConfig.Instance;
        var count = cfg.HiddenModIds.Count;
        var hint = cfg.VanillaMode ? HideUi.Local("已选择全部", "All selected")
            : count == 0 ? HideUi.Local("点击行内眼睛选择模组", "Click an eye to hide a mod")
            : HideUi.Local($"已选择 {count} 个模组", $"{count} selected");
        Text = ConnectionNotice.Failed ? HideUi.Local("上次隐藏异常 · 悬停查看", "Last attempt failed · Hover") : hint;
        AddThemeColorOverride("font_color", new Color(ConnectionNotice.Failed ? "ffbf75" : "c1d8eb"));
        TooltipText = hint + "\n" + HideUi.Local("上次联机设置结果：", "Last attempt: ") + ConnectionNotice.Status;
    }

    public override Control _MakeCustomTooltip(string forText) => HideUi.Message(forText, ConnectionNotice.Failed);
}
