using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace ModListHider.Core;

// List-only support for the legacy protocol, including 0.107.1.
[HarmonyPatch]
internal static class InitialGameInfoFilterPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        if (HandshakeIdentity.HasModernHandshake) yield break;
        var type = GameReflection.FindGameType("MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby.InitialGameInfoMessage");
        var method = type?.GetMethod("Basic", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
        if (method != null && method.ReturnType == type) yield return method;
    }
    private static bool Prepare() => TargetMethods().Any();
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        => IdentityReturnPatch.Wrap(instructions, (MethodInfo)__originalMethod, nameof(HandshakeIdentity.ApplyLegacy));
}
