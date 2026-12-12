using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Godot;

namespace ModListHider.UI
{
    [HarmonyPatch]
    internal static class VanillaModeAttachPatch
    {
        private const string TargetTypeName =
            "MegaCrit.Sts2.Core.Nodes.Screens.ModdingScreen.NModdingScreen";
        private const string ToggleNodeName = "VanillaModeToggle";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var t = Core.GameReflection.FindGameType(TargetTypeName);
            if (t == null)
                yield break;

            var m = AccessTools.Method(t, "_Ready");
            if (m != null)
                yield return m;
        }

        private static bool Prepare() => TargetMethods().Any();

        private static void Postfix(object __instance)
        {
            try
            {
                if (__instance is not Control screen || screen.FindChild(ToggleNodeName, true, false) != null) return;
                Config.ModListHiderConfig.Instance.Load();
                var border = screen.GetNodeOrNull<Control>("ModsBorder");
                var scroll = border?.GetNodeOrNull<Control>("ModsScrollContainer");
                // Reserve a non-scrolling row inside the native list, below its title and buttons.
                float top = scroll?.OffsetTop ?? 8;
                if (scroll != null) scroll.OffsetTop = top + 62;
                var bar = new Panel
                {
                    Name = "ModListHiderBar", MouseFilter = Control.MouseFilterEnum.Ignore,
                    AnchorRight = 1, OffsetLeft = 8, OffsetRight = -8,
                    OffsetTop = top, OffsetBottom = top + 54
                };
                bar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color("152639"), BorderWidthBottom = 2, BorderColor = new Color("41627c")
                });
                (border ?? screen).AddChild(bar);
                var eye = new VanillaModeToggleNode
                {
                    Name = ToggleNodeName, Position = new Vector2(6, 2), Size = new Vector2(162, 48)
                };
                eye.Configure(Config.ModListHiderConfig.Instance.VanillaMode);
                bar.AddChild(eye);
                bar.AddChild(new ForceHideToggleNode
                {
                    Name = "ForceHideToggle", Position = new Vector2(176, 4), Size = new Vector2(196, 44)
                });
                bar.AddChild(new HideStatusLabel
                {
                    Name = "HideStatus", AnchorRight = 1, OffsetLeft = 386, OffsetRight = -14,
                    OffsetTop = 2, OffsetBottom = 50
                });
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[ModListHider] Cannot attach toolbar: {ex}");
            }
        }
    }
}
