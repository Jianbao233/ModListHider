# ModListHider 0.4.2 validation

On 2026-12-16 the Windows 0.115.0 build 27301894 passed 1,700 checks across 28 isolated two-process LAN scenarios. The 16 original scenarios passed, including both unknown-owner fallbacks.

The 12 additional scenarios used Workshop JmcModLib 1.10.2 and QuickSL 1.9.2 on both ends. ModListHider was installed only on the client for Hide all or individual QuickSL selection, or only on the host for Hide all with Force Hide. Each mode covered all four switch combinations. Six matched pairs reached MapRoom. Six mismatches were rejected with ModMismatch. The enabled side advertised both QuickSL and its feature marker. With the feature off neither appeared in the gameplay list. An earlier marker-only fix failed the both-on case because JML also promotes QuickSL to a gameplay mod.

The four modern SDK runs each passed 190 assertions, legacy 0.107.1 passed 35 and the release UI passed 55. Coverage ends at the first map. Mid-run Quick SL, combat, reconnects and Steam P2P were not exercised.

# ModListHider 0.4.1 validation

Local validation on 2026-12-12 used game 0.115.0 Build27301894. The LAN test processes, rendered menu captures and candidate ZIP used the same ModListHider DLL. The release build had no warnings or errors.

## Multiplayer

Two isolated game processes used the native LAN transport with Steam disabled. The 16 scenarios passed all 956 evidence checks after both processes exited. Tests checked both peers' actual received identities, native caches, selected content, rejection reasons, and run snapshots.

- Nine runs reached MapRoom with matching players, seed, HP and room state. These include both controls, forced hiding by host or client for individual or all mods, a category-width change, and raw versions `v1.0.0` and `1.0.0-beta+7`.
- Seven runs rejected as expected. An unhidden extra mod and a visible version mismatch produced ModMismatch. Two ordinary list-only cases, two unknown-owner cases and a deliberate game version mismatch produced VersionMismatch.
- For the two unknown-owner cases the observer temporarily removed the test assembly's ownership mapping during identity creation. Both individual and global hiding kept the selected entries out of the received lists. The client kept its native hash and reported the assembly and model. The injected fault demonstrates the failure mode. A specific third-party mod combination has yet to be confirmed.

The LAN scenario definitions and reproduction steps are in [tests/Multiplayer](../tests/Multiplayer/README.md). Coverage ends at the first map. Steam P2P, combat, saves, reconnection and full-run synchronization remain unverified.

## Integration and UI

Each of the 0.111.0, 0.113.0, 0.114.0 and 0.115.0 SDK runs passed 184 assertions. The 0.107.1 legacy run passed 35 list-only assertions.

The UI runner passed 55 checks using the release DLL at 1280×720, 1920×1080 and 2560×1440. A separate 1600×900 capture run used the game's actual Chinese mod screen. The toolbar stayed clear of the list and long titles left room for the eye and platform icons. Hide All preserved and restored the individual selection. A simulated ownership error triggered a notice when the multiplayer service was constructed. A subsequent successful attempt cleared it.

---

# ModListHider 0.4.0 validation

Validation date: 2026-11-14. This record describes a local candidate, not a Workshop release or completed gameplay acceptance.

## Build and tested baselines

- .NET 9, Godot.NET SDK 4.5.1, Harmony 2.3.3. Release build completes with zero warnings and zero errors.
- Native integration runs use separate Godot headless projects and independent user-data directories. They call the actual game SDK and Harmony, without opening the installed game or changing player saves/settings.
- The harness checks the loaded `sts2.dll` fingerprint against the requested SDK. The installed 0.113.0 SDK baseline is Build26625880 / commit16ac0fe3, SHA-256 `A6CC282C52B96AD2E01D5692B1144B33AA8E3BA4E969582F648ECB13B2F751D7`.

| SDK | Native integration assertions | Full fixture hash | Hidden B projection = native hash after removing B |
|---|---:|---:|---:|
| 0.111.0 / Build24724944 | 149 passed | 1009811254 | 2685772140 |
| 0.113.0 / Build26625880 | 149 passed | 2180489550 | 4083737869 |

These hashes belong to isolated test fixtures; they are not universal vanilla-game hashes.

The 0.107.1 legacy SDK also passes 35 list-only smoke assertions. The actual `InitialGameInfoMessage.Basic` struct hook works independently after removing the getter patches, and both native list getter patches are verified separately. Setting force mode on still reports unsupported; the native legacy hash, ID maps and bit widths stay unchanged.

## Verified behavior

- xxHash32 matches `System.IO.Hashing` across short, long and UTF-8 inputs.
- Projection follows real `ContentSorter` order and covers gameplay/non-gameplay models, saved-property order and name reuse, and epochs. The projected result equals a fresh native cache built after removing the selected content.
- Both directions of the actual `HandshakeManager` accept the projected identity when the remaining content matches. Ordinary list-only hiding still fails when database hashes differ. A genuine game-version mismatch remains rejected.
- One manager keeps its captured identity for multiple peers; new connections read the latest settings.
- Actual Harmony patching of the struct return works. Modern native list getters remain unchanged; lists and hash are transformed together at `PeerVersionInfo.LocalDefault`.
- Native hash, forward/reverse NetId maps, saved-property caches and encoding bit widths are unchanged. Reconstruction errors and another patch's unexpected hash cause an atomic return of the original identity.
- Nine additional isolated configuration checks cover old-config migration with force mode off, full reload, malformed JSON, normalized IDs, persistence order, and failed atomic replacement with cleanup.
- The UI harness passes 34 assertions using the production Release DLL and real Godot controls. It covers injection deduplication, force-toggle persistence, reopening the screen, unsupported capabilities, English/Chinese locale changes, and bounds at 1280×720, 1920×1080 and 2560×1440. It does not establish visual rendering quality in the running game.

## Reproduce

From the repository root:

```powershell
dotnet build .\ModListHider.csproj -c Release --nologo -v minimal
.\tests\Integration\run.ps1 -LogName integration-0113
.\tests\Integration\run.ps1 -GameSdkDir '<SDK path for 0.111.0 Build24724944>' -LogName integration-0111
.\tests\Integration\run.ps1 -LegacySmoke -GameSdkDir '<SDK path for 0.107.1>' -LogName integration-0107
.\tests\UI\Run.ps1 -GodotExe '<Godot 4.5.1 Mono executable>' -SdkDirectory '<SDK path for 0.113.0 Build26625880>'
.\package-release.ps1
```

Run the integration versions sequentially because they share build output. The scripts expose dependency-path parameters; see `tests/Integration/README.md` and `tests/UI/README.md`.

Integration evidence is written to `tests/Integration/bin/integration-0113.log`, `integration-0111.log` and `integration-0107.log`; UI evidence is in `tests/UI/work/godot.log`. Expected negative-test errors are identified by the harness; a zero exit code and final pass marker determine success.

`package-release.ps1` builds and creates the local staging/ZIP only. The package contains the Mod DLL, manifest, README and two eye images, not game assemblies, test data, or player configuration.

## Remaining acceptance boundaries

- The in-process SDK checks above are now supplemented by the actual two-process ENet LAN tests below. Steam P2P, remote machines, combat, a complete run, save/reconnect and long-session stability remain unverified. Rendered UI and restart persistence are covered by the separate full-game preview below.
- Keeping the local model database means shared model IDs or encoding widths can still differ. Force Hide does not make differing gameplay content deterministic and does not promise a playable multiplayer session.
- Legacy 0.107.1 retains list-only support; force-hash projection is intentionally unavailable. It is not covered by the modern projection assertions above.
- The 0.4.0 candidate was subsequently published to the existing Workshop item on 2026-11-14; publication and downloaded-package verification are recorded below. The daily manual game installation remains unchanged.

## Actual game two-process LAN acceptance — 2026-11-14

tests/Multiplayer/Run.ps1 launches two copies of the complete installed 0.113.0 Build26625880 game in independent directories, using native fastmp host/join over ENet, separate APPDATA/TEMP, headless rendering and dummy audio. Steam is disabled only in these test processes. TestMode remains off. Both sides carry an observer Mod; the side without ModListHider is verified to lack its DLL and loaded assembly.

The production candidate DLL is unchanged: SHA-256 86904B4C623000D61FED621B4851E4F0565697C84A1F77082D8CF0CF326CF683. The candidate ZIP remains 1A91F114B82A91FE366A5A71B8BF3399A9A51D938F85567BCC636FD2B18CCF5D.

Real separately loaded fixture assemblies A/B add models and saved properties, without gameplay hooks. Their independent non-TestMode loader/ModelDb verification passes 94 assertions. WideB adds 32 categories, reusing A's saved-property name, to cross only the category bit-width boundary.

| Case | Observed native result | Run result |
|---|---|---|
| baseline, same-content | Success in both directions | Both players reach MapRoom |
| unhidden-client | ModMismatch in both directions | Correct rejection |
| list-only-client | VersionMismatch in both directions | Correct hash rejection |
| force-client, force-host | Success in both directions | Both players reach MapRoom |
| force-all-client, force-all-host | Success in both directions | Both players reach MapRoom |
| visible-version-mismatch | ModMismatch in both directions | Visible A version remains enforced |
| game-version-mismatch | VersionMismatch in both directions | Real version comparison remains enforced |
| wide-client | Success in both directions | Both players reach MapRoom with category widths 5/6 |

All 11 latest valid cases meet their expected outcome. Post-exit evidence auditing passes 585 checks: exact loaded Mod IDs/versions, independent processes/user-data paths, actual received identities equal the peer's advertised identities, lists follow selection, native hash/bit widths remain stable, and no-Hider controls retain the same native cache. Successful runs agree on seed MLH20261114, players 1/Ironclad and 1000/Silent, HP, MapRoom identity and room-stack snapshot. This is a real lobby/character-ready/run-start check, not combat or map-node progression.

| Loaded content | Native hash | Advertised hash under the tested force policy |
|---|---:|---:|
| No content fixture | 1748280997 | 1748280997 |
| A | 2461132860 | 2461132860 |
| A+B, hide B | 3275884857 | 2461132860 |
| A+B, hide all | 3275884857 | 1748280997 |
| A+WideB, hide WideB | 3251154792 | 2461132860 |

These are this full-game build's fixture-specific values. WideB's 5/6 category widths remained different while entry/property/epoch widths matched. No desync was reproduced before the initial MapRoom; this does not establish that later model-ID messages can be decoded consistently.

The first baseline attempt was interrupted by observer JSON file replacement contention; two initial negative cases were misclassified because the observer treated the game's normal JoinFlow rejection wrapper as unexpected. Only test infrastructure was repaired: Windows delete sharing/bounded publication retry, precise expected-rejection log recognition, and monitoring after provisional PASS. Failed attempts were retained; affected cases passed on rerun. No production ModListHider change was needed.

Godot headless/exit stderr retains engine diagnostics, including resource/RID leak messages also present in the no-Hider baseline. These are preserved separately from the observed gameplay/network errors; this is not an assertion of entirely clean engine output.

Final case evidence comes from run directories 20261114-185343-900, 20261114-185446-588, and 20261114-185859-838; the interrupted baseline 20261114-184941-983 is retained. Audit.ps1 records each selected case's directory, observer DLL fingerprint and all attempts. The production DLL/ZIP fingerprints are unchanged. Across the main matrix, 905 files in the daily user-data directory have identical before/after hashes; daily installation remains 0.3.2. No test game process or UDP 33771 listener remains. No Workshop upload, Git commit or push was performed.

Reproduction and isolation details: tests/Multiplayer/README.md. The complete suite must be supplied to Audit.ps1; missing cases/controls or failed diagnostic runs cannot count as successful acceptance.

## Actual rendered UI and restart persistence — 2026-11-14

The unchanged 0.4.0 production DLL was loaded into the complete 0.113.0 Build26625880 game with Windows rendering, Dummy audio, an inactive Windows desktop and independent APPDATA/TEMP. The native NModdingScreen contained two actually loaded content fixtures, ModListHider and the observer. Production control event handlers were exercised; the game viewport produced five 1600×900 Chinese-locale screenshots for default, single-hidden, hide-all plus force-on, tooltip and fresh-process restoration states. No UI was reconstructed or changed for the preview.

Both capture and fresh-process restoration reports pass. Persisted settings retain MLHExtraB, vanilla_mode=true and force_hide_enabled=true. Two owned game processes exited and the test desktop was never activated. Engine worker-pool and rendering-resource cleanup diagnostics remain preserved; no new managed exception was observed. The production DLL fingerprint is unchanged. Evidence is retained with this session's preview-result.json, preview-capture.json, preview-restore.json and ModListHider-*.png.

Visual observations remain open for the next UI revision: the global controls sit at the screen's top-left rather than beside the list heading; long titles approach the per-row eye; hide-all retains individual eye states, which does not communicate the effective override; the translucent tooltip overlaps the heading and includes a bilingual status line. These are recorded as current behavior, not silently repaired. Responsive layouts and other resolutions are not covered by this capture.

## Description-only candidate update — 2026-11-14

The Workshop English/Chinese copy and native manifest.description now explain ordinary list-only hiding versus Force Hide, its effect on the advertised content hash, the required per-mod/all-mod selection, next-connection timing and multiplayer risks. README was updated as well. Packaging reused the tested Release DLL without rebuilding; DLL and icon fingerprints are unchanged. Only manifest and README changed in the five-file candidate. The current ZIP SHA-256 is 276DF401465CFD9CE4A680DFC0E4A9C1F30E66FABF98FDC31AB6EAC973C03BD0; earlier ZIP fingerprints above remain historical evidence for the tested package. This local copy update has not been uploaded or installed into the daily game.

Native description preview passed on the complete 0.113.0 executable: the selected ModListHider row displays all 794 manifest-description characters exactly. The 610x393 logical text area wraps 30 lines with 1044 content height and an active scrollbar; top and bottom viewport captures verify the first Chinese effect paragraph and final English compatibility sentence. The isolated config and production DLL fingerprints are unchanged, the desktop was never activated, and the owned process exited. Evidence: description-preview.json and description-preview-result.json.

## Workshop publication — 2026-11-14

With explicit user approval, existing item 3747498760 was updated publicly to 0.4.0 at 22:49:45 UTC+8. The item was already public; an outdated local private setting was corrected before uploading. The uploader completed English and Simplified Chinese submissions successfully. Uncached Steam SDK queries with full descriptions match both titles and descriptions exactly and report public visibility, 81596 content bytes, 149214 preview bytes and no version-branch restrictions.

Steam DownloadItem retrieved the actual five-file Workshop package and every SHA-256 matches staging, including the new manifest description. Subscription state and the daily manual installation were left unchanged. An initial direct download timed out; one retry through the known working temporary proxy succeeded, with proxy settings restored. Browser access returned ERR_CONNECTION_CLOSED, so webpage visual verification remains incomplete. The release does not extend the previously documented multiplayer gameplay acceptance scope. No Git commit or push was performed.
