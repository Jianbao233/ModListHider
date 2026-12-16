# ModListHider 0.4.2 architecture

## Modern protocol

The game creates PeerVersionInfo.LocalDefault before constructing a network service. PeerVersionInfoPatch wraps the value-type return using explicit boxing and unboxing. HandshakeIdentity captures a fresh immutable HiddenModPolicy, clones both lists, and optionally replaces idDatabaseHash in the returned value copy. The game subsequently copies this identity into HandshakeManager, so outgoing messages and local comparison use the same snapshot. No connection checker is disabled.

GameModelSnapshot calls the game's ContentSorter for ModelDb.All and EpochModel.AllEpochs. Ownership comes from the game's sorted Item.mod, including associated implementation assemblies. An unassociated external content type fails with a diagnostic. Saved properties are inspected with the same attribute inheritance and sorting rules as the game.

HashProjection replays the native algorithm over that ordered snapshot:

1. Category and entry UTF-8 bytes for each retained gameplay model, without separators or deduplication.
2. Globally first-seen SavedProperty names, ordered by attribute order then ordinal name. Non-gameplay models reserve names without hashing them.
3. All retained epoch IDs, including those from non-gameplay mods and repeated IDs.
4. Seed-zero xxHash32 of the concatenated stream.

The unfiltered reconstruction must equal ModelIdSerializationCache.Hash. Projection never changes manifests, ModelDb, native ID maps, bit widths, or the native hash. Cache Init/ResetForTest invalidate the captured data. List filtering is independent of hash projection. A policy maps loaded manifests to their exact native ID-version strings, preserving raw version text. The ID is never extracted from an entry with a version pattern. Hide All filters loaded manifest entries only. Active JML-ONF1 markers protect the owning mod in both lists and the hash calculation. If hash projection fails, the filtered copy keeps its original hash. Only a failure of list filtering itself returns the original identity.

Network service constructors publish the latest result to the toolbar. Single player and replay also call LocalDefault, so creating a local identity alone does not show a warning. An unknown owner diagnostic includes its assembly and model type. A failed projection can still be rejected by the native content check.

## Legacy protocol

When PeerVersionInfo is absent, exact patches filter GetGameplayRelevantModNameList and GetNonGameplayRelevantModNameList plus InitialGameInfoMessage.Basic. Force Hide is unavailable. Legacy 0.107.1 has a different hash input and no supported projection adapter.

## UI and settings

RowIconAttachPatch and VanillaModeAttachPatch attach controls during the native row/screen _Ready. Controls follow the node lifetime; there are no persistent whole-tree scanning loops. A fixed bar inside ModsBorder reserves space above ModsScrollContainer. It shows the global eye, force toggle, selection count and previous connection result. Each row reserves a column before PlatformIcon. Hide All temporarily closes and locks the individual eyes without rewriting their saved IDs. All settings share one atomic JSON save path and one reader. The new force_hide_enabled flag defaults to false.

src/Stubs.cs is excluded from compilation. GameReflection resolves types from the loaded sts2 assembly, avoiding similarly named placeholders in other assemblies.

## Runtime boundary

This release changes handshake identity only. Actual model ID maps and their encoding widths stay local and may differ from the peer. Successful handshake does not establish lobby or gameplay compatibility. Tests distinguish hash reconstruction, handshake, room entry and gameplay rather than treating them as equivalent.
