using System.Collections;
using System.IO.Hashing;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Timeline;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Timeline;
using ModListHider.Config;
using ModListHider.Core;
using GameAssemblyInfo = MegaCrit.Sts2.Core.Modding.AssemblyInfo;

namespace ModListHider.IntegrationTests;

// Runs in an independent Godot project. Never calls SaveManager or OneTimeInitialization.
public partial class Runner : Node
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private readonly List<Type> _nativeEpochs = new();
    private int _assertions;
    private uint _projectedHash;
    private Mod _shared = null!, _hidden = null!, _cosmetic = null!;

    public override void _Ready()
    {
        try
        {
            TestMode.IsOn = true;
            var sdkFile = ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/sts2.dll");
            GD.Print("MLH_INTEGRATION_START sdk=" + sdkFile);
            using (var pe = new PEReader(File.OpenRead(sdkFile)))
            {
                var metadata = pe.GetMetadataReader();
                Equal("loaded native SDK module matches hashed DLL", metadata.GetGuid(metadata.GetModuleDefinition().Mvid), typeof(ModelDb).Module.ModuleVersionId);
            }
            GD.Print("MLH_SDK_SHA256=" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(sdkFile))));
            Check("isolated user data directory", OS.GetUserDataDir().Contains("ModListHiderIntegration", StringComparison.Ordinal));
            TestHashVectors();
            InitializeFixtures();
            TestNativeHashProjection();
            TestRealHandshakes();
            TestFrozenSnapshotsAndNativeState();
            TestLinkedHarmonyPatches();
            GD.Print($"MLH_INTEGRATION_PASS assertions={_assertions}");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("MLH_INTEGRATION_FAIL " + error);
            GetTree().Quit(1);
        }
    }

    private void Check(string label, bool condition)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(label);
        GD.Print("PASS " + label);
    }

    private void Equal<T>(string label, T expected, T actual) =>
        Check($"{label}: expected={expected} actual={actual}", EqualityComparer<T>.Default.Equals(expected, actual));

    private void TestHashVectors()
    {
        Equal("xxHash32 empty published vector", 0x02CC5D05u, HashProjection.XxHash32(Array.Empty<byte>()));
        var random = new Random(20261114);
        foreach (var length in Enumerable.Range(0, 70).Concat(new[] { 127, 128, 255, 256, 511, 1024, 4096, 10003 }))
        {
            var bytes = new byte[length];
            random.NextBytes(bytes);
            Equal("System.IO.Hashing vector length=" + length, XxHash32.HashToUInt32(bytes), HashProjection.XxHash32(bytes));
        }
        var unicode = Encoding.UTF8.GetBytes("中文模型・保存属性・epoch");
        Equal("System.IO.Hashing unicode vector", XxHash32.HashToUInt32(unicode), HashProjection.XxHash32(unicode));
    }

    private void InitializeFixtures()
    {
        _shared = FixtureMod("SharedA", true);
        _hidden = FixtureMod("ExtraB", true);
        _cosmetic = FixtureMod("CosmeticC", false);
        var mods = (IList)typeof(ModManager).GetField("_mods", All)!.GetValue(null)!;
        mods.Clear();
        mods.Add(_shared);
        mods.Add(_hidden);
        mods.Add(_cosmetic);
        typeof(ModManager).GetProperty("State", All)!.SetValue(null, ModManagerState.Initialized);
        GameAssemblyInfo.Init();
        GameAssemblyInfo.MockTypes = new Dictionary<Type, (Mod?, bool)>
        {
            [typeof(SharedAModel)] = (_shared, false),
            [typeof(ExtraBModel)] = (_hidden, false),
            [typeof(CosmeticCModel)] = (_cosmetic, false),
            [typeof(ExtraBEpoch)] = (_hidden, false),
            [typeof(CosmeticCEpoch)] = (_cosmetic, false)
        };
        _nativeEpochs.AddRange(EpochModel.AllEpochs);
        AddEpoch(typeof(ExtraBEpoch), "EXTRA_B_EPOCH");
        AddEpoch(typeof(CosmeticCEpoch), "COSMETIC_C_EPOCH");
        ResetModels(includeExtra: true);
    }

    private static Mod FixtureMod(string id, bool affectsGameplay) => new()
    {
        path = "res://fixtures/" + id,
        state = ModLoadState.Loaded,
        manifest = new ModManifest { id = id, version = "1.2.3", name = id, affectsGameplay = affectsGameplay }
    };

    private static void AddEpoch(Type type, string id)
    {
        ((List<Type>)typeof(EpochModel).GetField("_allEpochs", All)!.GetValue(null)!).Add(type);
        ((Dictionary<Type, string>)typeof(EpochModel).GetField("_typeToIdDictionary", All)!.GetValue(null)!)[type] = id;
        ((Dictionary<string, Type>)typeof(EpochModel).GetField("_epochTypeDictionary", All)!.GetValue(null)!)[id] = type;
    }

    private void ResetModels(bool includeExtra)
    {
        ModelDb.ResetForTest();
        var types = new List<Type> { typeof(StrengthPower), typeof(DexterityPower), typeof(SharedAModel), typeof(CosmeticCModel) };
        if (includeExtra) types.Add(typeof(ExtraBModel));
        ModelDb.Init(types.ToArray());
        var epochs = (List<Type>)typeof(EpochModel).GetField("_allEpochs", All)!.GetValue(null)!;
        epochs.Clear();
        epochs.AddRange(_nativeEpochs);
        epochs.Add(typeof(CosmeticCEpoch));
        if (includeExtra) epochs.Add(typeof(ExtraBEpoch));
        ModelIdSerializationCache.ResetForTest();
        ModelIdSerializationCache.Init();
    }

    private void TestNativeHashProjection()
    {
        var snapshot = GameModelSnapshot.Capture();
        Equal("real Cache.Init baseline equals snapshot hash", ModelIdSerializationCache.Hash, snapshot.NativeHash);
        Equal("real Cache.Init baseline equals empty projection", snapshot.NativeHash, HashProjection.Compute(snapshot.Models, snapshot.Epochs, _ => false));
        Check("native game models captured", snapshot.Models.Any(m => m.ModId == null));
        Check("extra gameplay model has stable Mod owner", snapshot.Models.Any(m => m.ModId == "ExtraB" && m.AffectsGameplay));
        Check("non-gameplay properties captured", snapshot.Models.Any(m => m.ModId == "CosmeticC" && !m.AffectsGameplay && m.SavedProperties.Count > 0));
        Check("extra epoch has stable Mod owner", snapshot.Epochs.Any(m => m.ModId == "ExtraB"));
        Check("non-gameplay epoch included", snapshot.Epochs.Any(m => m.ModId == "CosmeticC"));
        var hashWithExtra = snapshot.NativeHash;
        _projectedHash = HashProjection.Compute(snapshot.Models, snapshot.Epochs, id => id == "ExtraB");
        Check("extra content changes hash", _projectedHash != hashWithExtra);
        ResetModels(includeExtra: false);
        Equal("projection excluding B equals real Cache.Init after removing B model AND epoch", ModelIdSerializationCache.Hash, _projectedHash);
        ResetModels(includeExtra: true);
        Equal("real baseline restored", hashWithExtra, ModelIdSerializationCache.Hash);

        // Ensure the native self-check detects a changed algorithm/native cache.
        var hashProperty = typeof(ModelIdSerializationCache).GetProperty("Hash", All)!;
        hashProperty.SetValue(null, hashWithExtra ^ 1u);
        bool rejected = false;
        try { _ = GameModelSnapshot.Capture(); }
        catch (InvalidOperationException) { rejected = true; }
        finally { hashProperty.SetValue(null, hashWithExtra); }
        Check("snapshot rejects native hash self-check mismatch", rejected);

        // Negative ownership case: ContentSorter reports an unassociated external type.
        GameAssemblyInfo.MockTypes!.Remove(typeof(ExtraBModel));
        rejected = false;
        try { _ = GameModelSnapshot.Capture(); }
        catch (Exception) { rejected = true; }
        finally { GameAssemblyInfo.MockTypes[typeof(ExtraBModel)] = (_hidden, false); }
        Check("snapshot rejects unassociated external model owner", rejected);
    }

    private static PeerVersionInfo RawIdentity(bool withExtra = true) => new()
    {
        version = "v0.113.0",
        idDatabaseHash = ModelIdSerializationCache.Hash,
        gameplayAffectingMods = withExtra ? new List<string> { "SharedA-1.2.3", "ExtraB-1.2.3" } : new List<string> { "SharedA-1.2.3" },
        otherMods = new List<string> { "CosmeticC-1.2.3" }
    };

    private static PeerVersionInfo RemoteIdentity()
    {
        var result = RawIdentity(false);
        result.idDatabaseHash = _remoteHash;
        return result;
    }
    private static uint _remoteHash;

    private static Type IdentityType => typeof(Runner).Assembly.GetType("ModListHider.Core.HandshakeIdentity")
        ?? throw new MissingMemberException("Core.HandshakeIdentity not available");

    private static void InvalidateIdentity() => IdentityType.GetMethod("InvalidateSnapshot", All)!.Invoke(null, null);
    private static PeerVersionInfo ApplyIdentity(PeerVersionInfo raw) =>
        (PeerVersionInfo)IdentityType.GetMethod("Apply", All)!.Invoke(null, new object[] { raw })!;

    private void TestRealHandshakes()
    {
        _remoteHash = _projectedHash;
        var cfg = ModListHiderConfig.Instance;
        cfg.HiddenModIds.Clear();
        cfg.HiddenModIds.Add("ExtraB");
        cfg.VanillaMode = false;
        cfg.ForceHideEnabled = false;
        InvalidateIdentity();
        var original = RawIdentity();
        var remote = RemoteIdentity();
        var listOnly = original;
        listOnly.gameplayAffectingMods = new List<string> { "SharedA-1.2.3" };
        foreach (var side in new[] { NetGameType.Host, NetGameType.Client })
        {
            ExpectHandshake("raw mismatch " + side, HandshakeStatus.ModMismatch, original, remote, side);
            ExpectHandshake("list hidden but native hash " + side, HandshakeStatus.VersionMismatch, listOnly, remote, side);
        }
        var normal = ApplyIdentity(original);
        Equal("normal hiding retains native hash", original.idDatabaseHash, normal.idDatabaseHash);
        Equal("normal hiding filters selected gameplay list", 1, normal.gameplayAffectingMods!.Count);
        Equal("normal hiding does not mutate original list", 2, original.gameplayAffectingMods!.Count);
        cfg.ForceHideEnabled = true;
        InvalidateIdentity();
        var force = ApplyIdentity(original);
        Equal("boxed struct identity has projected hash", _projectedHash, force.idDatabaseHash);
        foreach (var side in new[] { NetGameType.Host, NetGameType.Client })
        {
            ExpectHandshake("forced success " + side, HandshakeStatus.Success, force, remote, side);
            ExpectHandshake("unmodified counterpart success " + side, HandshakeStatus.Success, remote, force, side);
            var wrongVersion = remote;
            wrongVersion.version = "v0.999.0";
            ExpectHandshake("real version rejected " + side, HandshakeStatus.VersionMismatch, force, wrongVersion, side);
        }
        cfg.HiddenModIds.Clear();
        InvalidateIdentity();
        var noHidden = ApplyIdentity(RawIdentity());
        Equal("force with no selection retains native hash", ModelIdSerializationCache.Hash, noHidden.idDatabaseHash);
        Equal("force with no selection retains gameplay list", 2, noHidden.gameplayAffectingMods!.Count);
        cfg.HiddenModIds.Add("ExtraB");
        InvalidateIdentity();
    }

    private void ExpectHandshake(string label, HandshakeStatus expected, PeerVersionInfo local, PeerVersionInfo remote, NetGameType side)
    {
        var handler = new RecordingHandler(side);
        var manager = new HandshakeManager(handler, local, new PacketWriter());
        ExpectHandshakeOnManager(label, expected, manager, handler, remote, 42);
    }

    private void ExpectHandshakeOnManager(string label, HandshakeStatus expected, HandshakeManager manager, RecordingHandler handler, PeerVersionInfo remote, ulong peerId)
    {
        handler.ResetOutcome();
        var sentBefore = handler.SentPackets;
        var nestedType = typeof(HandshakeManager).GetNestedType("HandshakeInProgress", BindingFlags.NonPublic)!;
        var inProgress = Activator.CreateInstance(nestedType, true)!;
        nestedType.GetField("peerId", All)!.SetValue(inProgress, peerId);
        nestedType.GetField("cts", All)!.SetValue(inProgress, new CancellationTokenSource());
        ((IList)typeof(HandshakeManager).GetField("_handshakesInProgress", All)!.GetValue(manager)!).Add(inProgress);
        var writer = new PacketWriter();
        HandshakeManager.WriteHandshakeMessage(peerId, remote, writer);
        var reader = new PacketReader();
        reader.Reset(writer.Buffer.Take(writer.BytePosition).ToArray());
        manager.HandshakeMessageReceived(peerId, reader);
        var actual = handler.Success ? HandshakeStatus.Success : handler.Failure == NetError.ModMismatch
            ? HandshakeStatus.ModMismatch : HandshakeStatus.VersionMismatch;
        Check("real HandshakeManager delivers explicit result " + label, handler.Success || handler.Failure.HasValue);
        Equal("real HandshakeManager " + label, expected, actual);
        if (handler.Type == NetGameType.Client) Check("client writes real reply " + label, handler.SentPackets == sentBefore + 1);
    }

    private static string NativeCacheState()
    {
        var output = new StringBuilder(ModelIdSerializationCache.Dump());
        foreach (var field in typeof(ModelIdSerializationCache).GetFields(All).Where(f => f.IsStatic).OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            output.Append('|').Append(field.Name).Append('=');
            var value = field.GetValue(null);
            if (value is IDictionary dictionary)
            {
                foreach (DictionaryEntry item in dictionary)
                {
                    output.Append(item.Key).Append(':');
                    if (item.Value is IEnumerable values && item.Value is not string)
                        foreach (var entry in values) output.Append(entry).Append(',');
                    else output.Append(item.Value);
                    output.Append(';');
                }
            }
            else if (value is IEnumerable values && value is not string)
                foreach (var entry in values) output.Append(entry).Append(';');
            else output.Append(value);
        }
        foreach (var property in typeof(ModelIdSerializationCache).GetProperties(All).Where(p => p.GetMethod?.IsStatic == true).OrderBy(p => p.Name, StringComparer.Ordinal))
            output.Append('|').Append(property.Name).Append('=').Append(property.GetValue(null));
        return output.ToString();
    }

    private void TestFrozenSnapshotsAndNativeState()
    {
        var before = NativeCacheState();
        var cfg = ModListHiderConfig.Instance;
        cfg.ForceHideEnabled = true;
        cfg.VanillaMode = false;
        cfg.HiddenModIds.Clear();
        cfg.HiddenModIds.Add("ExtraB");
        InvalidateIdentity();
        var frozen = ApplyIdentity(RawIdentity());
        var oldHandler = new RecordingHandler(NetGameType.Host);
        var oldManager = new HandshakeManager(oldHandler, frozen, new PacketWriter());
        ExpectHandshakeOnManager("first peer frozen identity", HandshakeStatus.Success, oldManager, oldHandler, RemoteIdentity(), 51);
        cfg.HiddenModIds.Clear();
        InvalidateIdentity();
        var next = ApplyIdentity(RawIdentity());
        Equal("new connection uses updated selection", ModelIdSerializationCache.Hash, next.idDatabaseHash);
        Equal("existing identity list unchanged after settings change", 1, frozen.gameplayAffectingMods!.Count);
        ExpectHandshakeOnManager("second peer reuses frozen identity after settings change", HandshakeStatus.Success, oldManager, oldHandler, RemoteIdentity(), 52);
        ExpectHandshake("new connection sees native list mismatch", HandshakeStatus.ModMismatch, next, RemoteIdentity(), NetGameType.Host);
        Check("identity projection preserves all real NetId maps saved properties hash and bit widths", before == NativeCacheState());
        cfg.HiddenModIds.Add("ExtraB");
        InvalidateIdentity();
        var replacedHash = RawIdentity();
        replacedHash.idDatabaseHash ^= 1;
        var rejected = ApplyIdentity(replacedHash);
        Equal("unrecognized handshake hash is retained by atomic fallback", replacedHash.idDatabaseHash, rejected.idDatabaseHash);
        Equal("replaced hash retains filtered list", "SharedA-1.2.3", string.Join(",", rejected.gameplayAffectingMods!));
        Equal("original gameplay list is untouched", 2, replacedHash.gameplayAffectingMods!.Count);
        Check("atomic fallback records unavailable status", HandshakeIdentity.Failed && HandshakeIdentity.LastStatus.Contains("List hiding only", StringComparison.Ordinal));
        Check("atomic fallback preserves all native caches", before == NativeCacheState());
        InvalidateIdentity();
    }

    private void TestLinkedHarmonyPatches()
    {
        var harmony = new Harmony("ModListHider.IntegrationTests");
        harmony.Patch(AccessTools.Method(typeof(NGame), nameof(NGame.GetGameVersion)),
            prefix: new HarmonyMethod(typeof(Runner), nameof(GameVersionFixturePrefix)));
        harmony.Patch(AccessTools.Method(typeof(PlatformUtil), nameof(PlatformUtil.GetPlatformBranch)),
            prefix: new HarmonyMethod(typeof(Runner), nameof(PlatformBranchFixturePrefix)));
        harmony.PatchAll(typeof(Runner).Assembly);
        var cfg = ModListHiderConfig.Instance;
        cfg.ForceHideEnabled = true;
        cfg.VanillaMode = false;
        cfg.HiddenModIds.Clear();
        cfg.HiddenModIds.Add("ExtraB");
        InvalidateIdentity();
        var patched = PeerVersionInfo.LocalDefault();
        Equal("linked Harmony LocalDefault boxed-struct patch hash", _projectedHash, patched.idDatabaseHash);
        Equal("linked Harmony LocalDefault filtered gameplay list", 1, patched.gameplayAffectingMods!.Count);
        Equal("modern gameplay getter stays native", 2, ModManager.GetGameplayRelevantModNameList()!.Count);
        cfg.ForceHideEnabled = false;
        InvalidateIdentity();
        var ordinary = PeerVersionInfo.LocalDefault();
        Equal("linked Harmony ordinary LocalDefault retains native hash", ModelIdSerializationCache.Hash, ordinary.idDatabaseHash);
        Equal("linked Harmony ordinary LocalDefault filters list", 1, ordinary.gameplayAffectingMods!.Count);
        cfg.ForceHideEnabled = true;
        cfg.HiddenModIds.Add("CosmeticC");
        InvalidateIdentity();
        var both = PeerVersionInfo.LocalDefault();
        Equal("linked Harmony LocalDefault filters selected non-gameplay list", 0, both.otherMods!.Count);
        Equal("modern non-gameplay getter stays native", 1, ModManager.GetNonGameplayRelevantModNameList()!.Count);
        var before = NativeCacheState();
        cfg.VanillaMode = true;
        InvalidateIdentity();
        var vanilla = PeerVersionInfo.LocalDefault();
        const string feature = "JML-ONF1:QuickSL:quick-sl.multiplayer:3";
        foreach (bool force in new[] { false, true })
        {
            var policy = new HiddenModPolicy(Array.Empty<string>(), true, force);
            var active = new List<string> { "SharedA-1.2.3", "ExtraB-1.2.3", "JML-ONF1:Shared%41:test:3" };
            foreach (bool allMods in new[] { false, true })
            {
                var protectedPolicy = new HiddenModPolicy(new[] { "SharedA", "ExtraB" }, allMods, force, active);
                Check("enabled owner and token survive with matching hash policy",
                    protectedPolicy.Filter(active)!.SequenceEqual(new[] { active[0], active[2] })
                    && !protectedPolicy.HidesMod("SharedA") && protectedPolicy.HidesMod("ExtraB"));
            }
            var mixed = new List<string>(ModManager.GetGameplayRelevantModNameList()!) { feature, "other:protocol" };
            Check("hide all preserves framework entries in order", policy.Filter(mixed)!.SequenceEqual(new[] { feature, "other:protocol" }) && mixed.Count > 2);
        }
        Equal("linked Harmony vanilla snapshot gameplay list empty", 0, vanilla.gameplayAffectingMods!.Count);
        Equal("linked Harmony vanilla snapshot other list empty", 0, vanilla.otherMods!.Count);
        var snapshot = GameModelSnapshot.Capture();
        Equal("linked Harmony vanilla hash excludes all Mod contributions", HashProjection.Compute(snapshot.Models, snapshot.Epochs, _ => true), vanilla.idDatabaseHash);
        Check("actual Harmony projection preserves all native caches", before == NativeCacheState());
        cfg.VanillaMode = false;
        TestFallbackAndVersionFormats();
        harmony.UnpatchAll("ModListHider.IntegrationTests");
    }

    private void TestFallbackAndVersionFormats()
    {
        var cfg = ModListHiderConfig.Instance;
        cfg.HiddenModIds.Clear();
        cfg.HiddenModIds.Add("ExtraB");
        cfg.HiddenModIds.Add("CosmeticC");
        cfg.ForceHideEnabled = true;
        GameAssemblyInfo.MockTypes!.Remove(typeof(ExtraBModel));
        try
        {
            InvalidateIdentity();
            var fallback = PeerVersionInfo.LocalDefault();
            Equal("unknown owner leaves only shared mod", "SharedA-1.2.3", string.Join(",", fallback.gameplayAffectingMods!));
            Equal("unknown owner still hides cosmetics", 0, fallback.otherMods!.Count);
            Equal("unknown owner retains original hash", ModelIdSerializationCache.Hash, fallback.idDatabaseHash);
            Check("fallback names offending content", HandshakeIdentity.Failed && HandshakeIdentity.Status(true).Contains(nameof(ExtraBModel)));
            ExpectHandshake("unknown owner no longer leaks hidden entry", HandshakeStatus.VersionMismatch, fallback, RemoteIdentity(), NetGameType.Client);
            cfg.VanillaMode = true;
            var all = PeerVersionInfo.LocalDefault();
            Check("hide-all survives projection failure", all.gameplayAffectingMods!.Count == 0 && all.otherMods!.Count == 0 && all.idDatabaseHash == ModelIdSerializationCache.Hash);
        }
        finally
        {
            GameAssemblyInfo.MockTypes[typeof(ExtraBModel)] = (_hidden, false);
            cfg.VanillaMode = false;
            InvalidateIdentity();
        }

        foreach (var version in new string?[] { "v1.0.0", "1.0.0-beta+7", "x", null, "" })
        {
            _hidden.manifest!.version = version;
            _cosmetic.manifest!.version = version;
            cfg.ForceHideEnabled = false;
            var ordinary = PeerVersionInfo.LocalDefault();
            Check("ordinary hides raw versions " + version, ordinary.gameplayAffectingMods!.SequenceEqual(new[]{"SharedA-1.2.3"})
                && ordinary.otherMods!.Count == 0 && ordinary.idDatabaseHash == ModelIdSerializationCache.Hash);
            cfg.HiddenModIds.Remove("CosmeticC");
            cfg.ForceHideEnabled = true;
            var forced = PeerVersionInfo.LocalDefault();
            Check("force recovers after fallback " + version, !HandshakeIdentity.Failed);
            ExpectHandshake("force raw version " + version, HandshakeStatus.Success, forced, RemoteIdentity(), NetGameType.Client);
            cfg.HiddenModIds.Add("CosmeticC");
        }
        _hidden.manifest!.version = _cosmetic.manifest!.version = "1.2.3";
        _shared.manifest!.id = "ExtraB-2";
        cfg.ForceHideEnabled = false;
        Check("numeric suffix of visible ID survives", PeerVersionInfo.LocalDefault().gameplayAffectingMods!.SequenceEqual(new[]{"ExtraB-2-1.2.3"}));
        _shared.manifest!.id = "SharedA";
    }

    private static bool GameVersionFixturePrefix(ref string __result)
    {
        __result = "v0.113.0";
        return false;
    }

    private static bool PlatformBranchFixturePrefix(ref PlatformBranch __result)
    {
        __result = default;
        return false;
    }

    private sealed class RecordingHandler : IHandshakeHandler
    {
        public NetGameType Type { get; }
        public bool Success { get; private set; }
        public NetError? Failure { get; private set; }
        public int SentPackets { get; private set; }
        public RecordingHandler(NetGameType side) => Type = side;
        public void SendHandshakeMessage(ulong peerId, PacketWriter writer) => SentPackets++;
        public void HandshakeFailed(ulong peerId, NetErrorInfo info) => Failure = info.GetReason();
        public void HandshakeSucceeded(ulong peerId, PeerVersionInfo versionInfo) => Success = true;
        public void ResetOutcome() { Success = false; Failure = null; }
    }
}

public abstract class FixtureModel : AbstractModel
{
    public override bool ShouldReceiveCombatHooks => false;
}

public sealed class SharedAModel : FixtureModel
{
    [SavedProperty] public int SharedName { get; set; }
    [SavedProperty(SerializationCondition.AlwaysSave, -4)] public int OrderedFirst { get; set; }
}

public sealed class ExtraBModel : FixtureModel
{
    [SavedProperty] public int SharedName { get; set; }
    [SavedProperty] private int PrivateExtraValue { get; set; }
    [SavedProperty(SerializationCondition.AlwaysSave, -3)] public int ExtraFirst { get; set; }
}

public sealed class CosmeticCModel : FixtureModel
{
    [SavedProperty] public int CosmeticSavedName { get; set; }
}

public sealed class ExtraBEpoch : EpochModel
{
    public override string Id => "EXTRA_B_EPOCH";
    public override EpochEra Era => EpochEra.Prehistoria0;
    public override int EraPosition => 0;
}

public sealed class CosmeticCEpoch : EpochModel
{
    public override string Id => "COSMETIC_C_EPOCH";
    public override EpochEra Era => EpochEra.Prehistoria0;
    public override int EraPosition => 0;
}
