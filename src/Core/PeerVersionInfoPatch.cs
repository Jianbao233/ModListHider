using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ModListHider.Core;

[HarmonyPatch]
internal static class PeerVersionInfoPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        var method = GameReflection.FindGameType("MegaCrit.Sts2.Core.Multiplayer.PeerVersionInfo")
            ?.GetMethod("LocalDefault", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
        if (method != null) yield return method;
    }
    private static bool Prepare() => TargetMethods().Any();
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        => IdentityReturnPatch.Wrap(instructions, (MethodInfo)__originalMethod, nameof(HandshakeIdentity.Apply));
}
internal static class IdentityReturnPatch
{
    // Box/unbox the game's value-type return without a compile-time sts2 reference.
    public static IEnumerable<CodeInstruction> Wrap(IEnumerable<CodeInstruction> instructions, MethodInfo original, string callback)
    {
        var apply = typeof(HandshakeIdentity).GetMethod(callback, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        foreach (var instruction in instructions)
        {
            if (instruction.opcode != OpCodes.Ret) { yield return instruction; continue; }
            var first = original.ReturnType.IsValueType
                ? new CodeInstruction(OpCodes.Box, original.ReturnType) : new CodeInstruction(OpCodes.Nop);
            first.labels.AddRange(instruction.labels);
            instruction.labels.Clear();
            first.blocks.AddRange(instruction.blocks);
            instruction.blocks.Clear();
            yield return first;
            yield return new CodeInstruction(OpCodes.Call, apply);
            yield return new CodeInstruction(original.ReturnType.IsValueType ? OpCodes.Unbox_Any : OpCodes.Castclass, original.ReturnType);
            yield return instruction;
        }
    }
}
[HarmonyPatch]
internal static class ModelCacheSnapshotPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        var type = GameReflection.FindGameType("MegaCrit.Sts2.Core.Multiplayer.Serialization.ModelIdSerializationCache");
        foreach (var name in new[] { "Init", "ResetForTest" })
        {
            var method = type?.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (method != null) yield return method;
        }
    }
    private static bool Prepare() => TargetMethods().Any();
    private static void Postfix() => HandshakeIdentity.InvalidateSnapshot();
}
