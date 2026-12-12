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
    public static string LastStatus { get; private set; } = "Not used yet";
    private static string _lastChinese = "尚未尝试联机";
    public static string Status(bool chinese) => chinese ? _lastChinese : LastStatus;
    public static bool Failed { get; private set; }
    internal static event Action? FailureReported;

    private static void Report(string zh, string en, Exception? failure = null)
    {
        _lastChinese = zh;
        LastStatus = en;
        Failed = failure != null;
        WriteLog(failure == null ? en : $"{en} ({failure.GetBaseException().Message})", Failed);
        if (!Failed) return;
        try { FailureReported?.Invoke(); }
        catch (Exception ex) { WriteLog("Notice unavailable: " + ex.Message, true); }
    }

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
            // Commit the list-only result first. Hash projection may fail independently.
            var result = RuntimeHelpers.GetObjectValue(original);
            gameplay.SetValue(result, policy.Filter((List<string>?)gameplay.GetValue(original)));
            other.SetValue(result, policy.Filter((List<string>?)other.GetValue(original)));
            if (!policy.Force || !policy.HasSelection)
            {
                if (!policy.HasSelection) Report("未选择已加载的模组", "No loaded mods selected");
                else Report("仅隐藏名单", "List hiding only");
                return result;
            }

            try
            {
                if (!SupportsForceHide) throw new NotSupportedException("This build does not support force hiding.");
                var hashField = type.GetField("idDatabaseHash") ?? throw new MissingFieldException(type.FullName, "idDatabaseHash");
                uint originalHash = (uint)hashField.GetValue(original)!;
                if (_snapshot == null || _snapshot.NativeHash != originalHash) _snapshot = GameModelSnapshot.Capture();
                if (_snapshot.NativeHash != originalHash)
                    throw new InvalidOperationException("Another patch replaced the handshake hash.");
                var projectedHash = HashProjection.Compute(_snapshot.Models, _snapshot.Epochs, policy.HidesMod);
                hashField.SetValue(result, projectedHash);
                Report("已应用强制隐藏", "Force Hide applied");
                WriteLog($"Handshake hash: {originalHash} -> {projectedHash}");
            }
            catch (Exception ex)
            {
                var cause = ex.GetBaseException();
                var (zh, en) = cause switch
                {
                    UnknownContentException unknown => ($"无法确定内容归属：{unknown.Content}", $"Unknown content owner: {unknown.Content}"),
                    NotSupportedException or MissingMemberException => ("当前游戏接口不支持", "Unsupported game API"),
                    _ => ("内容校验失败，详见游戏日志", "Content check failed. See game log.")
                };
                Report("强制隐藏失败，已保留名单隐藏。" + zh, "Force Hide failed. List hiding only. " + en, cause);
            }
            return result;
        }
        catch (Exception ex)
        {
            Report("名单隐藏失败，已保留原始名单，详见游戏日志", "List filtering failed. Original lists retained. See game log.", ex);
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
            if (policy.Force) Report("此版本仅支持名单隐藏", "Force hiding unsupported on this build.");
            else Report("仅隐藏名单", "List hiding only");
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
