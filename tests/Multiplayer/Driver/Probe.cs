using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using File = System.IO.File;
using Path = System.IO.Path;

namespace MlhMultiplayerProbe;

[ModInitializer(nameof(Initialize))]
public static class Bootstrap
{
    internal static NetHostGameService? Host;
    internal static NetClientGameService? Client;
    internal static readonly List<HandshakeObservation> Handshakes = new();
    internal static readonly List<NetworkObservation> NetErrors = new();
    internal static readonly List<string> RuntimeErrors = new();

    internal static ushort LanPort;
    internal static int OwnerFaults, RestoredOwners, ExpectedOwnerErrors;
    private static string? _expectedOwnerError;

    public static void Initialize()
    {
        if (!CommandLineHelper.HasArg("mlh-test")) return;
        var harmony = new Harmony("jianbao.mlh.multiplayer.observer");
        LanPort = ushort.Parse(CommandLineHelper.GetValue("mlh-port") ?? "33771");
        harmony.Patch(AccessTools.Method(typeof(NetHostGameService), "StartENetHost"),
            prefix: new HarmonyMethod(typeof(Bootstrap), nameof(SelectLanPort)));
        harmony.Patch(AccessTools.Constructor(typeof(ENetClientConnectionInitializer), new[] { typeof(ulong), typeof(string), typeof(ushort) }),
            prefix: new HarmonyMethod(typeof(Bootstrap), nameof(SelectLanPort)));
        if (CommandLineHelper.HasArg("mlh-unowned"))
        {
            harmony.Patch(AccessTools.Method(typeof(PeerVersionInfo), nameof(PeerVersionInfo.LocalDefault)),
                prefix: new HarmonyMethod(typeof(Bootstrap), nameof(RemoveOwner)),
                finalizer: new HarmonyMethod(typeof(Bootstrap), nameof(RestoreOwner)));
        }
        harmony.Patch(AccessTools.Constructor(typeof(NetHostGameService), new[] { typeof(PeerVersionInfo) }),
            postfix: new HarmonyMethod(typeof(Bootstrap), nameof(AfterHost)));
        harmony.Patch(AccessTools.Constructor(typeof(NetClientGameService), new[] { typeof(PeerVersionInfo) }),
            postfix: new HarmonyMethod(typeof(Bootstrap), nameof(AfterClient)));
        harmony.Patch(AccessTools.Method(typeof(HandshakeManager), "TryReadHandshakeMessage"),
            postfix: new HarmonyMethod(typeof(Bootstrap), nameof(AfterHandshake)));
        harmony.Patch(AccessTools.Method(typeof(MegaCrit.Sts2.Core.Logging.Log), "Error"),
            postfix: new HarmonyMethod(typeof(Bootstrap), nameof(AfterRuntimeError)));
        if (CommandLineHelper.HasArg("mlh-version-mismatch"))
        {
            // Explicit test-only diagnostic. It changes no production assembly, hash or comparison.
            harmony.Patch(AccessTools.Method(typeof(PeerVersionInfo), nameof(PeerVersionInfo.LocalDefault)),
                postfix: new HarmonyMethod(typeof(Bootstrap), nameof(VersionMismatchDiagnostic)) { priority = Priority.Last });
        }
        var tree = (SceneTree)Engine.GetMainLoop();
        tree.Root.CallDeferred(Node.MethodName.AddChild, new Probe { Name = "MlhMultiplayerProbe" });
    }

    private static void SelectLanPort(ref ushort port) => port = LanPort;

    // Scope the fault to the reported identity. Native model registration and both caches
    // have already finished. Restore the binding even if the game throws.
    private static void RemoveOwner(out KeyValuePair<Assembly, Mod> __state)
    {
        var map = MegaCrit.Sts2.Core.Modding.AssemblyInfo.ModMap!;
        __state = map.Single(p => p.Key.GetName().Name == "MLHExtraB" && p.Value.manifest?.id == "MLHExtraB");
        _expectedOwnerError = $"Attempting to register type MLHExtraB.ExtraContentModel in assembly {__state.Key}, but it is not associated with any mod! You may need to call ModManager.AssociateAssemblyWithMod to manually register the assembly. Type sorting may break because of this, causing errors in multiplayer.";
        map.Remove(__state.Key);
        OwnerFaults++;
    }

    private static void RestoreOwner(KeyValuePair<Assembly, Mod> __state)
    {
        _expectedOwnerError = null;
        if (__state.Key == null) return;
        MegaCrit.Sts2.Core.Modding.AssemblyInfo.ModMap![__state.Key] = __state.Value;
        RestoredOwners++;
    }

    private static void AfterHost(NetHostGameService __instance)
    {
        Host = __instance;
        __instance.Disconnected += info => ObserveError("host-disconnected", null, info);
        __instance.ClientDisconnected += (id, info) => ObserveError("client-disconnected", id, info);
        __instance.ClientConnectionFailed += (id, info) => ObserveError("client-connection-failed", id, info);
    }

    private static void AfterClient(NetClientGameService __instance)
    {
        Client = __instance;
        __instance.Disconnected += info => ObserveError("client-disconnected", null, info);
        __instance.ConnectionFailed += info => ObserveError("connection-failed", null, info);
    }

    private static void AfterHandshake(HandshakeResult __result)
    {
        Handshakes.Add(new HandshakeObservation(__result.status.ToString(),
            __result.remoteVersionInfo is { } remote ? Identity(remote) : null));
        GD.Print("[MLH-PROBE] actual-wire-handshake=" + __result.status);
    }

    private static void ObserveError(string source, ulong? peer, NetErrorInfo info)
    {
        string detail;
        try { detail = info.GetErrorString(); } catch (Exception ex) { detail = ex.Message; }
        string reason;
        try { reason = info.GetReason().ToString(); } catch (Exception ex) { reason = ex.Message; }
        NetErrors.Add(new NetworkObservation(source, peer, reason, detail, info.SelfInitiated));
        GD.Print($"[MLH-PROBE] native-NetError source={source} reason={reason} detail={detail}");
    }

    private static void AfterRuntimeError(string text)
    {
        if (_expectedOwnerError != null && text == _expectedOwnerError && ExpectedOwnerErrors < OwnerFaults)
        {
            ExpectedOwnerErrors++;
            return;
        }
        RuntimeErrors.Add(text);
    }
    private static void VersionMismatchDiagnostic(ref PeerVersionInfo __result) => __result.version = "v0.113.0-test";

    internal static object Identity(PeerVersionInfo value) => new
    {
        gameVersion = value.version,
        branch = value.branch.ToString(),
        hash = value.idDatabaseHash,
        gameplayAffectingMods = value.gameplayAffectingMods?.ToArray(),
        otherMods = value.otherMods?.ToArray()
    };

    internal sealed record HandshakeObservation(string status, object? remoteVersion);
    internal sealed record NetworkObservation(string source, ulong? peer, string reason, string detail, bool selfInitiated);
}

public partial class Probe : Node
{
    private const string Seed = "MLH20261114";
    private readonly Stopwatch _clock = new();
    private readonly Dictionary<string, object?> _result = new();
    private string _role = "", _out = "", _expected = "", _stage = "", _phase = "initialize";
    private double _nextPoll, _quitAt = -1;
    private bool _selected, _readied, _localComplete, _finalized;
    private string? _successReason;
    private int _lastRuntimeError;
    private readonly List<string> _expectedRejectionLogs = new();
    private int _publicationRetries;
    private string? _lastPublicationIssue;
    private double _peerReadProblemSince = -1;
    private string FilePath => Path.Combine(_out, _role + ".json");
    private string Peer => _role == "host" ? "client" : "host";

    public override void _Ready()
    {
        _clock.Start();
        _role = CommandLineHelper.GetValue("mlh-role") ?? "";
        _out = CommandLineHelper.GetValue("mlh-out") ?? "";
        _expected = CommandLineHelper.GetValue("mlh-expected") ?? "Success";
        _stage = CommandLineHelper.GetValue("mlh-stage") ?? "lobby";
        if (_role is not ("host" or "client") || string.IsNullOrWhiteSpace(_out))
            throw new ArgumentException("Supply --mlh-role=host|client and --mlh-out=<caseDir>.");
        _result["result"] = "RUNNING";
        _result["reason"] = "waiting for native fastmp service";
        _result["role"] = _role;
        _result["stage"] = _stage;
        _result["expected"] = _expected;
        _result["pid"] = System.Environment.ProcessId;
        _result["userData"] = OS.GetUserDataDir();
        _result["gameVersion"] = NGame.GetGameVersion();
        _result["coverage"] = "actual game executable; native fastmp LAN";
        _result["lanPort"] = Bootstrap.LanPort;
        _result["versionMismatchDiagnostic"] = CommandLineHelper.HasArg("mlh-version-mismatch");
        _result["logPaths"] = new[] { Path.Combine(_out, _role + ".stdout.log"), Path.Combine(_out, _role + ".stderr.log") };
        try { Write(); }
        catch (ObserverIoException ex) { Fail(ex.ToString(), "observer-io"); return; }
        if (_expected is not ("Success" or "ModMismatch" or "VersionMismatch") || _stage is not ("lobby" or "run"))
            Fail("invalid test arguments");
        else if (TestMode.IsOn)
            Fail("game unexpectedly entered TestMode; this observer requires the real game flow");
    }

    public override void _Process(double delta)
    {
        double elapsed = _clock.Elapsed.TotalSeconds;
        if (elapsed < _nextPoll) return;
        _nextPoll = elapsed + .2;
        try
        {
            Capture();
            if (_result["result"]?.ToString() != "FAIL")
            {
                // PASS is provisional until process exit: do not lose late native errors
                // merely because both file barriers have already been published.
                if (ReadPeerFailure() is { } peerFailure) { Fail("peer failed: " + peerFailure); return; }
                while (_lastRuntimeError < Bootstrap.RuntimeErrors.Count)
                {
                    string error = Bootstrap.RuntimeErrors[_lastRuntimeError++];
                    if (IsExpectedRejectionLog(error)) { _expectedRejectionLogs.Add(error); continue; }
                    Fail("native runtime error: " + error);
                    return;
                }
            }
            if (_finalized)
            {
                if (_result["result"]?.ToString() == "FAIL")
                {
                    if (elapsed >= _quitAt) GetTree().Quit(2);
                }
                else if (File.Exists(Path.Combine(_out, Peer + ".pass")))
                {
                    if (_quitAt < 0) _quitAt = elapsed + 2;
                    if (elapsed >= _quitAt) GetTree().Quit(0);
                }
                else if (elapsed >= 100) Fail("timeout awaiting peer final acknowledgement");
                Write();
                return;
            }
            if (elapsed >= 100) { Fail("100 second deadline exceeded at " + _phase); return; }
            if (!_localComplete) ObserveStage();
            if (_localComplete)
            {
                _phase = "await-peer-completion";
                if (File.Exists(Path.Combine(_out, Peer + ".complete")))
                {
                    _finalized = true;
                    _result["result"] = "PASS";
                    _result["reason"] = _successReason;
                    Publish(_role + ".pass", "both observations complete");
                    GD.Print($"[MLH-PROBE] {_role} PASS {_successReason}");
                }
            }
            Write();
        }
        catch (ObserverIoException ex) { Fail(ex.ToString(), "observer-io"); }
        catch (Exception ex) { Fail(ex.ToString()); }
    }

    private void Capture()
    {
        _result["elapsed"] = _clock.Elapsed.TotalSeconds;
        _result["ownerFaults"] = Bootstrap.OwnerFaults;
        _result["restoredOwners"] = Bootstrap.RestoredOwners;
        _result["expectedOwnerErrors"] = Bootstrap.ExpectedOwnerErrors;
        _result["phase"] = _phase;
        bool isHost = _role == "host";
        _result["serviceCaptured"] = isHost ? Bootstrap.Host != null : Bootstrap.Client != null;
        _result["connected"] = isHost ? Bootstrap.Host?.ConnectedPeers.Count > 0 : Bootstrap.Client?.IsConnected == true;
        PeerVersionInfo? version = isHost ? Bootstrap.Host?.LocalVersion : Bootstrap.Client?.LocalVersion;
        _result["localVersion"] = version is { } actual ? Bootstrap.Identity(actual) : null;
        _result["nativeCacheHash"] = ModelIdSerializationCache.Hash;
        _result["bitwidths"] = new { category = ModelIdSerializationCache.CategoryIdBitSize,
            entry = ModelIdSerializationCache.EntryIdBitSize, epoch = ModelIdSerializationCache.EpochIdBitSize,
            property = ModelIdSerializationCache.PropertyIdBitSize };
        if (version != null && !_result.ContainsKey("initialNativeCacheHash"))
        {
            _result["initialNativeCacheHash"] = ModelIdSerializationCache.Hash;
            _result["initialBitwidths"] = _result["bitwidths"];
        }
        _result["loadedMods"] = ModManager.Mods.Where(m => m.state == ModLoadState.Loaded)
            .Select(m => new { id = m.manifest?.id, version = m.manifest?.version }).ToArray();
        _result["handshakes"] = Bootstrap.Handshakes.ToArray();
        _result["handshakeStatuses"] = Bootstrap.Handshakes.Select(h => h.status).ToArray();
        _result["netErrors"] = Bootstrap.NetErrors.ToArray();
        _result["teardownEvents"] = _finalized && _result["result"]?.ToString() == "PASS"
            ? Bootstrap.NetErrors.Where(e => e.reason is "Quit" or "PeerDisconnected").ToArray()
            : Array.Empty<Bootstrap.NetworkObservation>();
        _result["runtimeErrors"] = Bootstrap.RuntimeErrors.ToArray();
        _result["expectedRejectionLogs"] = _expectedRejectionLogs.ToArray();
        _result["loadedAssemblies"] = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).Order().ToArray();
        _result["testMode"] = TestMode.IsOn;
        _result["observerIo"] = new { publicationRetries = _publicationRetries, lastPublicationIssue = _lastPublicationIssue };
    }

    private bool IsExpectedRejectionLog(string error)
    {
        // Neither a familiar string nor an exception type alone is sufficient:
        // first require this process to have observed the matching native rejection.
        if (_expected == "Success"
            || (!Bootstrap.Handshakes.Any(h => h.status == _expected)
                && !Bootstrap.NetErrors.Any(e => e.reason == _expected))) return false;
        if (_expected == "VersionMismatch"
            && error.StartsWith("Version mismatch. Remote: ", StringComparison.Ordinal)
            && error.Contains(" Ours: ", StringComparison.Ordinal)
            && error.Contains(" Remote branch: ", StringComparison.Ordinal)) return true;

        const string joinFailure = "Received connection failed exception while joining game: "
            + "MegaCrit.Sts2.Core.Multiplayer.Connection.ClientConnectionFailedException: "
            + "Failed to connect to the host. Reason: ";
        string firstLine = error.Split('\n', 2)[0].TrimEnd('\r');
        return firstLine == joinFailure + _expected
            && error.Contains("at MegaCrit.Sts2.Core.Multiplayer.Game.JoinFlow.Begin(SceneTree sceneTree)", StringComparison.Ordinal)
            && error.Contains("at MegaCrit.Sts2.Core.Nodes.Screens.MainMenu.NJoinFriendScreen.JoinGameAsync(IClientConnectionInitializer connInitializer)", StringComparison.Ordinal);
    }

    private void ObserveStage()
    {
        if (_expected != "Success")
        {
            _phase = "await-native-rejection";
            if (Bootstrap.Handshakes.Any(h => h.status == _expected) || Bootstrap.NetErrors.Any(e => e.reason == _expected))
                Complete("observed native " + _expected + " rejection");
            else if (Bootstrap.Handshakes.Any(h => h.status is "Success" or "ModMismatch" or "VersionMismatch"))
                Fail("native handshake did not match expected " + _expected);
            return;
        }
        var rejection = Bootstrap.Handshakes.FirstOrDefault(h => h.status is "ModMismatch" or "VersionMismatch" or "InvalidHandshake");
        if (rejection != null) { Fail("unexpected native handshake " + rejection.status); return; }
        if (Bootstrap.NetErrors.Count > 0) { Fail("unexpected native network error: " + Bootstrap.NetErrors.Last().reason); return; }
        _phase = "await-two-player-lobby";
        var screen = Descendants(GetTree().Root).OfType<NCharacterSelectScreen>().FirstOrDefault(s => s.Lobby != null);
        var lobby = screen?.Lobby;
        if (lobby != null)
        {
            _result["lobbyPlayers"] = lobby.Players.Select(p => new { p.id, character = p.character?.Id.Entry, p.isReady }).ToArray();
            bool both = lobby.Players.Count == 2 && lobby.Players.Any(p => p.id == 1) && lobby.Players.Any(p => p.id == 1000);
            if (both)
            {
                if (_stage == "lobby") { Complete("native lobby contains players 1 and 1000"); return; }
                if (!_selected)
                {
                    _phase = "select-local-character";
                    lobby.SetLocalCharacter(_role == "host" ? ModelDb.Character<Ironclad>() : ModelDb.Character<Silent>());
                    if (_role == "host") (NGame.Instance ?? throw new InvalidOperationException("NGame unavailable in lobby")).DebugSeedOverride = Seed;
                    _selected = true;
                    _result["seedSource"] = "native NGame.DebugSeedOverride; no standard-mode SetSeed callback patch";
                }
                bool characters = lobby.Players.Any(p => p.id == 1 && p.character is Ironclad)
                    && lobby.Players.Any(p => p.id == 1000 && p.character is Silent);
                _phase = "await-synchronized-characters";
                if (characters && !_readied)
                {
                    _readied = true;
                    _phase = "set-native-ready";
                    lobby.SetReady(true);
                }
            }
        }
        if (_stage != "run") return;
        _phase = _readied ? "await-real-run-and-room" : _phase;
        var state = RunManager.Instance.DebugOnlyGetState();
        var run = NRun.Instance;
        if (state == null) return;
        _result["runSnapshot"] = new
        {
            seed = state.Rng.StringSeed,
            players = state.Players.Select(p => new { id = p.NetId, character = p.Character.Id.Entry,
                hp = p.Creature.CurrentHp, maxHp = p.Creature.MaxHp }).ToArray(),
            room = state.CurrentRoom?.GetType().FullName,
            roomId = state.CurrentRoom?.Id.ToString(),
            currentRoomCount = state.CurrentRoomCount,
            nRunVisible = run != null && run.IsVisibleInTree()
        };
        if (state.Players.Count != 2 || state.CurrentRoom == null || run == null || !run.IsVisibleInTree()) return;
        if (state.Rng.StringSeed != Seed) { Fail("native run used unexpected seed " + state.Rng.StringSeed); return; }
        if (!state.Players.Any(p => p.NetId == 1 && p.Character is Ironclad)
            || !state.Players.Any(p => p.NetId == 1000 && p.Character is Silent))
        { Fail("native run player identities or characters do not match the lobby"); return; }
        Complete("real native run has both players, fixed seed and first room with visible NRun");
    }

    private void Complete(string reason)
    {
        _localComplete = true;
        _successReason = reason;
        _result["localComplete"] = true;
        _result["reason"] = reason + "; awaiting peer observation";
        Capture();
        Write();
        Publish(_role + ".complete", reason);
    }

    private void Fail(string reason, string category = "test-flow")
    {
        bool firstFailure = _result.GetValueOrDefault("result")?.ToString() != "FAIL";
        _finalized = true;
        _result["result"] = "FAIL";
        if (firstFailure) _result["reason"] = reason;
        _result["failureCategory"] = category;
        _result["phase"] = _phase;
        if (firstFailure) _quitAt = _clock.Elapsed.TotalSeconds + 2;
        try { Write(); }
        catch (ObserverIoException ex)
        {
            // A permanently unwritable output path must still produce stderr and a failing exit.
            // Do not recurse through Fail/Write or keep extending the exit deadline.
            _result["observerOutputError"] = ex.ToString();
            GD.PrintErr("[MLH-PROBE] observer-io: could not persist FAIL output: " + ex);
        }
        GD.PrintErr($"[MLH-PROBE] {_role} FAIL at {_phase}: {reason}");
    }

    private string? ReadPeerFailure()
    {
        try
        {
            string path = Path.Combine(_out, Peer + ".json");
            if (!File.Exists(path)) { _peerReadProblemSince = -1; return null; }
            using var stream = new FileStream(path, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            _peerReadProblemSince = -1;
            return json.RootElement.TryGetProperty("result", out var result) && result.GetString() == "FAIL"
                ? json.RootElement.GetProperty("reason").GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (_peerReadProblemSince < 0) _peerReadProblemSince = now;
            if (now - _peerReadProblemSince >= 2)
                throw new ObserverIoException("Peer output remained unreadable for two seconds: " + Peer + ".json", ex);
            return null; // Retry next tick; never keep a peer file handle open between frames.
        }
    }

    private static IEnumerable<Node> Descendants(Node root)
    {
        foreach (var child in root.GetChildren())
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private void Write()
    {
        try { Directory.CreateDirectory(_out); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new ObserverIoException("Cannot create observer output directory: " + _out, ex); }
        _result["observerIo"] = new { publicationRetries = _publicationRetries, lastPublicationIssue = _lastPublicationIssue };
        Publish(_role + ".json", JsonSerializer.Serialize(_result, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void Publish(string name, string contents)
    {
        string path = Path.Combine(_out, name);
        int[] backoffMilliseconds = { 5, 10, 20, 40, 60, 80, 100 };
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.WriteAllText(path + ".tmp", contents);
                File.Move(path + ".tmp", path, true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _lastPublicationIssue = ex.GetType().Name + ": " + ex.Message;
                if (attempt == backoffMilliseconds.Length)
                    throw new ObserverIoException("Atomic observer publication failed after eight attempts (315 ms backoff): " + path, ex);
                _publicationRetries++;
                System.Threading.Thread.Sleep(backoffMilliseconds[attempt]);
            }
        }
    }

    private sealed class ObserverIoException(string message, Exception inner) : IOException(message, inner);
}
