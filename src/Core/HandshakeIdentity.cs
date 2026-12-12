using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using ModListHider.Config;

namespace ModListHider.Core;

internal static class HandshakeIdentity
{
    private static GameModelSnapshot? _snapshot;
    public static string LastStatus { get; private set; } = "强制隐藏尚未用于联机 / Not applied to a connection yet.";
    public static bool HasModernHandshake => GameReflection.FindGameType("MegaCrit.Sts2.Core.Multiplayer.PeerVersionInfo")
        ?.GetMethod("LocalDefault", BindingFlags.Public | BindingFlags.Static) != null;
    public static bool SupportsForceHide => HasModernHandshake
        && GameReflection.FindGameType("MegaCrit.Sts2.Core.Multiplayer.Serialization.ContentSorter" + (char)96 + "1") != null
        && GameReflection.FindGameType("MegaCrit.Sts2.Core.Timeline.EpochModel")?.GetProperty("AllEpochs") != null
        && GameReflection.FindGameType("MegaCrit.Sts2.Core.Multiplayer.Serialization.ModelIdSerializationCache")?.GetProperty("PropertyIdBitSize") != null;
    public static void InvalidateSnapshot() => _snapshot = null;
    internal static HiddenModPolicy ReadPolicy()
    {
        var config = ModListHiderConfig.Instance;
        config.ReloadFromDisk();
        return new HiddenModPolicy(config.HiddenModIds, config.VanillaMode, config.ForceHideEnabled);
    }

    // The game copies this value into the transport and HandshakeManager. Both sides of
    // the local handshake use the same frozen identity; later UI edits affect the next connection.
    public static object Apply(object original)
    {
        try
        {
            var policy = ReadPolicy();
            var type = original.GetType();
            var gameplay = type.GetField("gameplayAffectingMods") ?? throw new MissingFieldException(type.FullName, "gameplayAffectingMods");
            var other = type.GetField("otherMods") ?? throw new MissingFieldException(type.FullName, "otherMods");
            var hashField = type.GetField("idDatabaseHash") ?? throw new MissingFieldException(type.FullName, "idDatabaseHash");
            var filteredGameplay = policy.Filter((List<string>?)gameplay.GetValue(original));
            var filteredOther = policy.Filter((List<string>?)other.GetValue(original));
            uint originalHash = (uint)hashField.GetValue(original)!;
            uint projectedHash = originalHash;
            if (policy.Force && policy.HasSelection)
            {
                if (!SupportsForceHide) throw new NotSupportedException("This build does not support force hiding.");
                if (_snapshot == null || _snapshot.NativeHash != originalHash) _snapshot = GameModelSnapshot.Capture();
                if (_snapshot.NativeHash != originalHash)
                    throw new InvalidOperationException("Another patch replaced the handshake hash; cannot reconstruct its algorithm.");
                projectedHash = HashProjection.Compute(_snapshot.Models, _snapshot.Epochs, policy.HidesMod);
            }
            // Atomic value copy and cloned lists; never overwrite shared native state.
            var result = RuntimeHelpers.GetObjectValue(original);
            gameplay.SetValue(result, filteredGameplay);
            other.SetValue(result, filteredOther);
            hashField.SetValue(result, projectedHash);
            LastStatus = policy.Force && policy.HasSelection
                ? $"强制隐藏已应用 / Applied: {originalHash} → {projectedHash}"
                : "普通名单隐藏 / List hiding only";
            WriteLog($"{LastStatus}; gameplay={filteredGameplay?.Count ?? 0}, other={filteredOther?.Count ?? 0}. Connection snapshot captured.");
            return result;
        }
        catch (Exception ex)
        {
            LastStatus = "强制隐藏未应用 / Identity unchanged: " + ex.GetBaseException().Message;
            WriteLog(LastStatus, true);
            return original;
        }
    }
    internal static object ApplyLegacy(object original)
    {
        try
        {
            var policy = ReadPolicy();
            var result = RuntimeHelpers.GetObjectValue(original);
            foreach (var name in new[] { "gameplayAffectingMods", "otherMods" })
            {
                var field = result.GetType().GetField(name);
                if (field?.FieldType == typeof(List<string>))
                    field.SetValue(result, policy.Filter((List<string>?)field.GetValue(result)));
            }
            LastStatus = policy.Force
                ? "此游戏版本仅支持名单隐藏 / Force hiding unsupported on this build."
                : "普通名单隐藏 / List hiding only";
            return result;
        }
        catch (Exception ex)
        {
            WriteLog("Legacy identity unchanged: " + ex.GetBaseException().Message, true);
            return original;
        }
    }
    internal static void WriteLog(string message, bool error = false)
    {
        if (error) GD.PrintErr("[ModListHider] " + message);
        else GD.Print("[ModListHider] " + message);
    }
}
