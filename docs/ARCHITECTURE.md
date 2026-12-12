# ModListHider 0.4.0 architecture

## Modern protocol

The game creates PeerVersionInfo.LocalDefault before constructing a network service. PeerVersionInfoPatch wraps the value-type return using explicit boxing and unboxing. HandshakeIdentity captures a fresh immutable HiddenModPolicy, clones both lists, and optionally replaces idDatabaseHash in the returned value copy. The game subsequently copies this identity into HandshakeManager, so outgoing messages and local comparison use the same snapshot. No connection checker is disabled.

GameModelSnapshot calls the game's ContentSorter for ModelDb.All and EpochModel.AllEpochs. Ownership comes from the game's sorted Item.mod, including associated implementation assemblies. An unassociated external content type fails with a diagnostic. Saved properties are inspected with the same attribute inheritance and sorting rules as the game.

HashProjection replays the native algorithm over that ordered snapshot:

1. Category and entry UTF-8 bytes for each retained gameplay model, without separators or deduplication.
2. Globally first-seen SavedProperty names, ordered by attribute order then ordinal name. Non-gameplay models reserve names without hashing them.
3. All retained epoch IDs, including those from non-gameplay mods and repeated IDs.
4. Seed-zero xxHash32 of the concatenated stream.

The unfiltered reconstruction must equal ModelIdSerializationCache.Hash. Projection never changes manifests, ModelDb, native ID maps, bit widths, or the native hash. Cache Init/ResetForTest invalidate the captured data. Failures retain the entire original identity and publish a diagnostic rather than a partial list/hash change.

## Legacy protocol

When PeerVersionInfo is absent, exact patches filter GetGameplayRelevantModNameList and GetNonGameplayRelevantModNameList plus InitialGameInfoMessage.Basic. Force Hide is unavailable. Legacy 0.107.1 has a different hash input and no supported projection adapter.

## UI and settings

RowIconAttachPatch and VanillaModeAttachPatch attach controls during the native row/screen _Ready. Controls follow the node lifetime; there are no persistent whole-tree scanning loops. The header contains the existing all-mods eye plus ForceHideToggleNode. All settings share one atomic JSON save path and one reader. The new force_hide_enabled flag defaults to false.

src/Stubs.cs is excluded from compilation. GameReflection resolves types from the loaded sts2 assembly, avoiding similarly named placeholders in other assemblies.

## Runtime boundary

This release changes handshake identity only. Actual model ID maps and their encoding widths stay local and may differ from the peer. Successful handshake does not establish lobby or gameplay compatibility. Tests distinguish hash reconstruction, handshake, room entry and gameplay rather than treating them as equivalent.
