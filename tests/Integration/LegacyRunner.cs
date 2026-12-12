#if LEGACY_SMOKE
using System.Collections;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.TestSupport;
using ModListHider.Config;
using ModListHider.Core;

namespace ModListHider.IntegrationTests;

// Dedicated legacy list-only smoke. Never initializes game startup or SaveManager.
public partial class LegacyRunner : Node
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private int _assertions;
    public override void _Ready()
    {
        var harmony = new Harmony("ModListHider.LegacyIntegrationTests");
        try
        {
            TestMode.IsOn = true;
            var sdkFile = ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/sts2.dll");
            GD.Print("MLH_LEGACY_INTEGRATION_START sdk=" + sdkFile);
            using (var pe = new PEReader(File.OpenRead(sdkFile)))
            {
                var metadata = pe.GetMetadataReader();
                Equal("loaded native SDK module matches hashed DLL", metadata.GetGuid(metadata.GetModuleDefinition().Mvid), typeof(ModelDb).Module.ModuleVersionId);
            }
            GD.Print("MLH_SDK_SHA256=" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(sdkFile))));
            Check("isolated user data directory", OS.GetUserDataDir().Contains("ModListHiderIntegration", StringComparison.Ordinal));
            Check("legacy API has no modern handshake", !HandshakeIdentity.HasModernHandshake);
            Check("legacy force projection unsupported", !HandshakeIdentity.SupportsForceHide);
            var mods = (IList)typeof(ModManager).GetField("_mods", All)!.GetValue(null)!;
            mods.Clear();
            mods.Add(FixtureMod("SharedA", true));
            mods.Add(FixtureMod("ExtraB", true));
            mods.Add(FixtureMod("CosmeticC", false));
            typeof(ModManager).GetProperty("State", All)!.SetValue(null, ModManagerState.Initialized);
            // Uses the old native algorithm against its genuine complete built-in type/epoch inventory.
            ModelIdSerializationCache.Init();
            var nativeState = NativeCacheState();
            var raw = InitialGameInfoMessage.Basic();
            Equal("raw Basic gameplay list", 2, raw.gameplayAffectingMods!.Count);
            Equal("raw Basic cosmetic list", 1, raw.otherMods!.Count);
            Equal("raw Basic native hash", ModelIdSerializationCache.Hash, raw.idDatabaseHash);
            Check("native legacy cache actually populated", ModelIdSerializationCache.MaxEntryId > 100);
            var cfg = ModListHiderConfig.Instance;
            cfg.HiddenModIds.Clear();
            cfg.HiddenModIds.Add("ExtraB");
            cfg.HiddenModIds.Add("CosmeticC");
            cfg.VanillaMode = false;
            cfg.ForceHideEnabled = false;
            harmony.PatchAll(typeof(LegacyRunner).Assembly);
            var basic = AccessTools.Method(typeof(InitialGameInfoMessage), nameof(InitialGameInfoMessage.Basic));
            var gameplayGetter = AccessTools.Method(typeof(ModManager), nameof(ModManager.GetGameplayRelevantModNameList));
            var cosmeticGetter = AccessTools.Method(typeof(ModManager), nameof(ModManager.GetNonGameplayRelevantModNameList));
            Check("real legacy Basic transpiler registered", Harmony.GetPatchInfo(basic)!.Transpilers.Any(p => p.owner == harmony.Id));
            Check("real legacy gameplay postfix registered", Harmony.GetPatchInfo(gameplayGetter)!.Postfixes.Any(p => p.owner == harmony.Id));
            Check("real legacy cosmetic postfix registered", Harmony.GetPatchInfo(cosmeticGetter)!.Postfixes.Any(p => p.owner == harmony.Id));
            Equal("patched legacy gameplay getter", 1, ModManager.GetGameplayRelevantModNameList()!.Count);
            Equal("patched legacy cosmetic getter", 0, ModManager.GetNonGameplayRelevantModNameList()!.Count);
            var normal = InitialGameInfoMessage.Basic();
            Equal("patched Basic gameplay list", 1, normal.gameplayAffectingMods!.Count);
            Equal("patched Basic cosmetic list", 0, normal.otherMods!.Count);
            Equal("patched Basic version preserved", raw.version, normal.version);
            Equal("ordinary Basic native hash preserved", raw.idDatabaseHash, normal.idDatabaseHash);
            Check("real Basic executes ApplyLegacy callback", HandshakeIdentity.LastStatus.Contains("List hiding only", StringComparison.Ordinal));
            cfg.ForceHideEnabled = true;
            var force = InitialGameInfoMessage.Basic();
            Equal("force flag remains list-only gameplay", 1, force.gameplayAffectingMods!.Count);
            Equal("force flag remains list-only cosmetic", 0, force.otherMods!.Count);
            Equal("force flag cannot change legacy hash", raw.idDatabaseHash, force.idDatabaseHash);
            Check("force flag reports unsupported on legacy", HandshakeIdentity.LastStatus.Contains("Force hiding unsupported", StringComparison.Ordinal));
            Check("force flag preserves every legacy NetId map bit width and hash", nativeState == NativeCacheState());
            Equal("loaded mods remain loaded", 3, ModManager.GetLoadedMods().Count());
            Equal("original Basic gameplay list unmodified", 2, raw.gameplayAffectingMods.Count);
            cfg.VanillaMode = true;
            var all = InitialGameInfoMessage.Basic();
            Equal("legacy vanilla gameplay list empty", 0, all.gameplayAffectingMods!.Count);
            Equal("legacy vanilla cosmetic list empty", 0, all.otherMods!.Count);
            Equal("legacy vanilla retains real native hash", raw.idDatabaseHash, all.idDatabaseHash);
            cfg.VanillaMode = false;
            cfg.ForceHideEnabled = false;
            // Prove Basic's new transpiler filters on its own, beyond the getter postfixes.
            harmony.Unpatch(gameplayGetter, HarmonyPatchType.Postfix, harmony.Id);
            harmony.Unpatch(cosmeticGetter, HarmonyPatchType.Postfix, harmony.Id);
            Equal("unpatched gameplay getter is native again", 2, ModManager.GetGameplayRelevantModNameList()!.Count);
            Equal("unpatched cosmetic getter is native again", 1, ModManager.GetNonGameplayRelevantModNameList()!.Count);
            var independent = InitialGameInfoMessage.Basic();
            Equal("Basic independently filters gameplay after getter unpatch", 1, independent.gameplayAffectingMods!.Count);
            Equal("Basic independently filters cosmetic after getter unpatch", 0, independent.otherMods!.Count);
            Equal("Basic independent hook retains hash", raw.idDatabaseHash, independent.idDatabaseHash);
            Check("all legacy hooks preserve real cache", nativeState == NativeCacheState());
            harmony.UnpatchAll(harmony.Id);
            Equal("all hooks removed restores original Basic gameplay", 2, InitialGameInfoMessage.Basic().gameplayAffectingMods!.Count);
            GD.Print($"MLH_INTEGRATION_PASS assertions={_assertions}");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("MLH_INTEGRATION_FAIL " + error);
            GetTree().Quit(1);
        }
        finally { harmony.UnpatchAll(harmony.Id); }
    }

    private void Check(string label, bool condition)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(label);
        GD.Print("PASS " + label);
    }
    private void Equal<T>(string label, T expected, T actual) =>
        Check($"{label}: expected={expected} actual={actual}", EqualityComparer<T>.Default.Equals(expected, actual));
    private static Mod FixtureMod(string id, bool affectsGameplay) => new()
    {
        path = "res://fixtures/" + id, state = ModLoadState.Loaded,
        manifest = new ModManifest { id = id, name = id, version = "1.2.3", affectsGameplay = affectsGameplay }
    };
    private static string NativeCacheState()
    {
        var output = new StringBuilder();
        foreach (var field in typeof(ModelIdSerializationCache).GetFields(All).Where(f => f.IsStatic).OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            output.Append('|').Append(field.Name).Append('=');
            var value = field.GetValue(null);
            if (value is IDictionary dictionary)
                foreach (DictionaryEntry item in dictionary) output.Append(item.Key).Append(':').Append(item.Value).Append(';');
            else if (value is IEnumerable values && value is not string)
                foreach (var entry in values) output.Append(entry).Append(';');
            else output.Append(value);
        }
        foreach (var property in typeof(ModelIdSerializationCache).GetProperties(All).Where(p => p.GetMethod?.IsStatic == true).OrderBy(p => p.Name, StringComparer.Ordinal))
            output.Append('|').Append(property.Name).Append('=').Append(property.GetValue(null));
        return output.ToString();
    }
}
#endif
