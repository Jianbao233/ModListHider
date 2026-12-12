using System;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace ModListHider.Core;

[HarmonyPatch]
internal static class ModListFilterPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        // Modern builds filter both lists atomically in PeerVersionInfo.LocalDefault.
        if (HandshakeIdentity.HasModernHandshake) yield break;
        var type = GameReflection.FindGameType("MegaCrit.Sts2.Core.Modding.ModManager");
        foreach (var name in new[] { "GetGameplayRelevantModNameList", "GetNonGameplayRelevantModNameList" })
        {
            var method = type?.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (method?.ReturnType == typeof(List<string>)) yield return method;
        }
    }
    private static bool Prepare() => TargetMethods().Any();
    private static void Postfix(ref List<string>? __result)
    {
        try { __result = HandshakeIdentity.ReadPolicy().Filter(__result); }
        catch (Exception ex) { HandshakeIdentity.WriteLog("Legacy filter unavailable: " + ex.GetBaseException().Message, true); }
    }
}
