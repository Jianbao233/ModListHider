using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace ModListHider.Config
{
    /// <summary>
    /// Persistent configuration for hidden mods.
    /// Stored as JSON at: %APPDATA%/SlayTheSpire2/ModListHider/hidden_mods.json
    /// </summary>
    internal sealed class ModListHiderConfig
    {
        private static readonly StringComparer KeyComparer = StringComparer.OrdinalIgnoreCase;
        private static readonly ModListHiderConfig _instance = new ModListHiderConfig();
        public static ModListHiderConfig Instance => _instance;

        /// <summary>Set of mod IDs that should be hidden from multiplayer.</summary>
        public HashSet<string> HiddenModIds { get; private set; } = new(KeyComparer);

        /// <summary>
        /// Hides every reported mod name. Database identity is handled separately by ForceHideEnabled.
        /// </summary>
        public bool VanillaMode { get; set; }

        /// <summary>Opt-in projected multiplayer database identity; legacy migration leaves this disabled.</summary>
        public bool ForceHideEnabled { get; set; }

        /// <summary>Verbose diagnostics switch for UI injection/layout issues.</summary>
        public bool DebugMode { get; set; }

        /// <summary>Path to the hidden_mods.json file.</summary>
        private readonly string _configPath;
        private string? _lastReadError;

        private ModListHiderConfig()
        {
            string appData = OS.GetUserDataDir();
            string configDir = Path.Combine(appData ?? "", "ModListHider");
            _configPath = Path.Combine(configDir, "hidden_mods.json");
        }

        public bool IsHidden(string modId)
        {
            var key = NormalizeKey(modId);
            return !string.IsNullOrEmpty(key) && HiddenModIds.Contains(key);
        }

        public bool IsAnyHidden(params string?[] candidates)
        {
            foreach (var c in candidates)
            {
                if (IsHidden(c ?? string.Empty))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Legacy migration: replace a display-name key with stable manifest id key.
        /// Returns true if HiddenModIds changed.
        /// </summary>
        public bool MigrateLegacyHiddenKey(string legacyKey, string stableKey)
        {
            var oldKey = NormalizeKey(legacyKey);
            var newKey = NormalizeKey(stableKey);
            if (string.IsNullOrEmpty(oldKey) || string.IsNullOrEmpty(newKey))
                return false;

            if (KeyComparer.Equals(oldKey, newKey))
                return false;

            if (!HiddenModIds.Remove(oldKey))
                return false;

            HiddenModIds.Add(newKey);
            GD.Print($"[ModListHider] Migrated hidden key '{oldKey}' -> '{newKey}'");
            return true;
        }

        private static string NormalizeKey(string? raw)
        {
            return raw?.Trim() ?? string.Empty;
        }

        /// <summary>
        /// Reloads all saved settings, retaining the current state if parsing fails.
        /// </summary>
        public void ReloadFromDisk()
        {
            ReadFromDisk();
        }

        private bool ReadFromDisk()
        {
            try
            {
                if (!File.Exists(_configPath))
                    return false;

                string json = File.ReadAllText(_configPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new JsonException("Expected a settings object.");

                var fresh = new HashSet<string>(KeyComparer);
                if (root.TryGetProperty("hidden_mods", out var mods) && mods.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in mods.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            var key = NormalizeKey(item.GetString());
                            if (!string.IsNullOrEmpty(key))
                                fresh.Add(key);
                        }
                    }
                }

                // Publish only after successful parsing. Missing new flags keep the legacy OFF default.
                var vanilla = ReadFlag(root, "vanilla_mode");
                var force = ReadFlag(root, "force_hide_enabled");
                var debug = ReadFlag(root, "debug_mode");
                HiddenModIds = fresh;
                VanillaMode = vanilla;
                ForceHideEnabled = force;
                DebugMode = debug;
                _lastReadError = null;
                return true;
            }
            catch (Exception ex)
            {
                if (!string.Equals(_lastReadError, ex.Message, StringComparison.Ordinal))
                    GD.PrintErr($"[ModListHider] Config read failed: {ex.Message}");
                _lastReadError = ex.Message;
                return false;
            }
        }

        private static bool ReadFlag(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

        public void SetHidden(string modId, bool hidden)
        {
            var key = NormalizeKey(modId);
            if (string.IsNullOrEmpty(key))
                return;

            if (hidden)
            {
                if (HiddenModIds.Add(key))
                    GD.Print($"[ModListHider] Hidden mod: {key}");
            }
            else
            {
                if (HiddenModIds.Remove(key))
                    GD.Print($"[ModListHider] Unhidden mod: {key}");
            }
        }

        public void ToggleHidden(string modId)
        {
            SetHidden(modId, !IsHidden(modId));
        }

        public void Load()
        {
            if (!File.Exists(_configPath))
            {
                MergeNoClientCheatsConfig();
                return;
            }
            ReadFromDisk();
        }

        public void Save()
        {
            string? temporaryPath = null;
            try
            {
                string? dir = Path.GetDirectoryName(_configPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var obj = new ConfigData {
                    hidden_mods = new List<string>(HiddenModIds),
                    vanilla_mode = VanillaMode,
                    force_hide_enabled = ForceHideEnabled,
                    debug_mode = DebugMode
                };
                obj.hidden_mods.Sort(StringComparer.OrdinalIgnoreCase);
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(obj, options);
                temporaryPath = _configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temporaryPath, json);
                File.Move(temporaryPath, _configPath, overwrite: true);
                _lastReadError = null;
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[ModListHider] Config.Save failed; previous file retained: {ex.Message}");
            }
            finally
            {
                if (temporaryPath != null)
                {
                    try { File.Delete(temporaryPath); }
                    catch { /* Preserve the original save failure. */ }
                }
            }
        }

        public void SetForceHideEnabled(bool on)
        {
            ForceHideEnabled = on;
            Save();
        }

        public void SetVanillaMode(bool on)
        {
            VanillaMode = on;
            Save();
            GD.Print($"[ModListHider] VanillaMode set to: {on}");
        }

        public void SetDebugMode(bool on)
        {
            DebugMode = on;
            Save();
            GD.Print($"[ModListHider] DebugMode set to: {on}");
        }

        /// <summary>
        /// Reads HideFromModList from NoClientCheats (if installed) and imports mods.
        /// </summary>
        private void MergeNoClientCheatsConfig()
        {
            try
            {
                string appData = OS.GetUserDataDir();
                string nccPath = Path.Combine(appData ?? "", "NoClientCheats", "settings.json");
                if (!File.Exists(nccPath)) return;

                string json = File.ReadAllText(nccPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("hide_from_mod_list", out var hidden)
                    && hidden.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in hidden.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            var key = NormalizeKey(item.GetString());
                            if (!string.IsNullOrEmpty(key))
                                HiddenModIds.Add(key);
                        }
                    }
                    if (HiddenModIds.Count > 0)
                    {
                        GD.Print($"[ModListHider] Merged {HiddenModIds.Count} mods from NoClientCheats.");
                        Save();
                    }
                }
            }
            catch (Exception ex)
            {
                GD.Print($"[ModListHider] Could not merge NCC config: {ex.Message}");
            }
        }

        private class ConfigData
        {
            [JsonPropertyName("hidden_mods")]
            public List<string> hidden_mods { get; set; } = new();

            [JsonPropertyName("vanilla_mode")]
            public bool vanilla_mode { get; set; }

            [JsonPropertyName("force_hide_enabled")]
            public bool force_hide_enabled { get; set; }

            [JsonPropertyName("debug_mode")]
            public bool debug_mode { get; set; }
        }
    }
}
