# Multiplayer content fixtures

Local test fixtures for native STS2 v0.113.0+build26625880. These assemblies add genuine ModelDb content and SavedProperty names. They add no resources, epochs, characters, menus, RNG, Harmony patches, or combat hooks. They do not alter the game's cache.

| Manifest id / assembly | Concrete types | SavedProperty |
| --- | --- | --- |
| MLHSharedA | MLHSharedA.SharedContentModel | SharedCounter |
| MLHExtraB | MLHExtraB.ExtraContentModel | ExtraCounter |
| MLHWideB | MLHWideB.WideContentModel00 through WideContentModel31 | SharedCounter on each model |

All concrete models directly inherit AbstractModel, return false for ShouldReceiveCombatHooks, and use implicit public parameterless constructors. Each concrete type has its own native category. The native IDs are SHARED_CONTENT_MODEL.SHARED_CONTENT_MODEL, EXTRA_CONTENT_MODEL.EXTRA_CONTENT_MODEL, and WIDE_CONTENT_MODEL00.WIDE_CONTENT_MODEL00 through 31.

WideB deliberately reuses SharedA's saved property name. This keeps PropertyIdBitSize fixed while CategoryIdBitSize crosses a boundary; it isolates the category-width diagnostic from unrelated property-width differences.

Build and validate from this directory:

~~~powershell
.\build.ps1
.\verify.ps1
~~~

Override GameSdkDir, GameDataDir, and GodotExecutable as needed. build.ps1 writes artifacts/<ModId>/<ModId>.dll plus mod_manifest.json, and artifacts/build_manifest.json with all type names and SHA-256 provenance. Only copy a selected ModId directory into a temporary test instance's mods directory; build_manifest.json is a provenance record, not a mod manifest. No installation, deployment, or network test is performed by either script.

The independent verifier uses a separate Godot project and isolated user directory MLHFixtureVerifier. It calls genuine non-test ModManager.Initialize through a read-only file-I/O adapter scoped to the fixture artifacts, triggers each actual initializer, checks native manifests and assembly ownership, and calls full native ModelDb.Init() with no injected type list and no MockTypes. For its width comparison, only the verifier removes/reinserts WideB models and invokes the unmodified native cache Init/ResetForTest APIs inside that isolated process. The fixture DLLs themselves never do so.

Verification evidence is saved to artifacts/verify.log and artifacts/validation.json. This validates native content loading and serialization-width changes; the parent multiplayer harness owns two-process transport, actual game loading and desync diagnostics.

2026-11-14: all three fixture builds and the verifier build completed with zero warnings/errors. Native verification passed 94 assertions. The comparison baseline includes SharedA + ExtraB: 23 categories, category bits 5, hash 3275884857. Adding WideB gives 55 categories, category bits 6, hash 3405067221. Entry/property/epoch widths remain 11/6/7 on both sides. All 34 concrete fixture models were automatically discovered, associated with their genuine loaded mod assembly, constructed by full native ModelDb.Init(), and accepted by native InitIds().
