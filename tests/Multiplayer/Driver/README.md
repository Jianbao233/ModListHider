# Real-game multiplayer observer

This test-only mod must stay outside production packages. It references the installed
0.113.0 game assemblies and has no reference or dependency on ModListHider.

Build from the repository root:

    dotnet build tests/Multiplayer/Driver/MlhMultiplayerProbe.csproj -c Release

The DLL is emitted to Driver/.godot/mono/temp/bin/Release/MlhMultiplayerProbe.dll.
Copy it with mod_manifest.json into an isolated game's mods/MlhMultiplayerProbe folder.
Use a fresh, shared output directory for every case.

The main test launcher supplies the real game's fastmp arguments and:

    --mlh-test --mlh-role=host --mlh-out=<caseDir> --mlh-expected=Success --mlh-stage=run --mlh-port=35872

Roles are host/client, expectations are Success/ModMismatch/VersionMismatch, and stages
are lobby/run. The observer records actual service LocalVersion values, native cache
hash/bit widths, loaded mods/assemblies, handshake results, network errors and phases in
host.json/client.json. It never enables TestMode, constructs handshake identities, or
changes native comparison, model, cache or serialization logic.

Run mode selects Ironclad/Silent through the real lobby API, sets the host's existing
NGame.DebugSeedOverride to MLH20261114, then calls the native SetReady API. The standard
screen does not implement its SeedChanged callback, so the observer does not call SetSeed
or patch that callback. Completion requires the real RunManager state, both players,
the fixed seed, a first room, and a visible NRun. File barriers coordinate observation
and exit only; game state still travels through the native LAN flow.

The observer applies --mlh-port to the host and client ENet entry points.
For --mlh-unowned only, a LocalDefault prefix removes the fixture MLHExtraB
assembly from AssemblyInfo.ModMap and the finalizer restores the exact entry.
The observer counts only the exact expected native ContentSorter message while
that entry is removed. Audit requires one such diagnostic and one restoration
per injected fault. All other runtime errors go through the normal checks.

Only an explicit --mlh-version-mismatch adds the diagnostic LocalDefault postfix that
changes this process's advertised game version to v0.113.0-test. This opt-in diagnostic
does not modify the production DLL, identity hash, or comparison. Native errors fail
the case, including errors arriving after the PASS barriers but before process exit.
Only the exact native version-mismatch log or the normal NJoinFriendScreen wrapper
for ClientConnectionFailedException is classified as expected rejection evidence;
the same process must already have observed the matching expected native handshake
or NetError, and the wrapper's reason must exactly match ModMismatch/VersionMismatch.
Normal quit/peer-disconnect network events after the PASS barriers remain teardown
evidence. Failure and timeout outputs retain the last phase; each process has a
100 second deadline.

Peer JSON reads permit concurrent read/write/delete sharing. Atomic JSON and barrier
publication retries transient Windows IO/access errors up to eight attempts with
315 ms total backoff. Persistent output failures are reported as observer-io rather
than native gameplay errors, retain stderr evidence, and exit nonzero even if the
FAIL JSON itself cannot be written. Peer read failures retry on later frames for at
most two seconds before becoming an observer-io failure.

The launcher owns isolated runtime roots, config/save directories, logs and PID cleanup.
Do not run this mod in a player's normal installation or reuse old barrier directories.
