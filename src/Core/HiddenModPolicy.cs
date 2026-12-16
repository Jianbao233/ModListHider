using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace ModListHider.Core;

internal sealed class HiddenModPolicy
{
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hiddenEntries = new(StringComparer.Ordinal);
    private readonly HashSet<string> _required = new(StringComparer.OrdinalIgnoreCase);
    public bool HideAll { get; }
    public bool Force { get; }
    public bool HasSelection => HideAll || _hiddenEntries.Count > 0;

    public HiddenModPolicy(IEnumerable<string> ids, bool hideAll, bool force, IEnumerable<string>? gameplay = null)
    {
        foreach (var id in ids)
            if (!string.IsNullOrWhiteSpace(id)) _ids.Add(id.Trim());
        HideAll = hideAll;
        Force = force;
        // Hide All covers installed manifests only. Framework protocol entries
        // (for example JML optional features) must still reach the peer.
        if (!hideAll && _ids.Count == 0) return;

        // The native lists use the raw manifest version, including null, metadata and
        // non-semver strings. Neither a dash in an ID nor a version prefix is a delimiter here.
        // JML promotes an active feature's owner to a gameplay mod. Keep both
        // the protocol marker and its owner, including in the projected hash.
        if (gameplay != null)
        {
            foreach (var entry in gameplay)
            {
                if (entry?.StartsWith("JML-ONF1:", StringComparison.Ordinal) != true) continue;
                var fields = entry.Split(':');
                if (fields.Length == 4 && Array.TrueForAll(fields, s => s.Length > 0))
                    _required.Add(Uri.UnescapeDataString(fields[1]));
            }
        }
        var manager = GameReflection.Require("MegaCrit.Sts2.Core.Modding.ModManager");
        var getter = manager.GetMethod("GetLoadedMods", BindingFlags.Public | BindingFlags.Static,
            null, Type.EmptyTypes, null) ?? throw new MissingMethodException(manager.FullName, "GetLoadedMods");
        var visibleEntries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var mod in (IEnumerable)getter.Invoke(null, null)!)
        {
            var manifest = GameReflection.Read(mod, "manifest");
            if (manifest == null || GameReflection.Read(manifest, "id") is not string id) continue;
            var entry = id + "-" + GameReflection.Read(manifest, "version");
            (HidesMod(id) ? _hiddenEntries : visibleEntries).Add(entry);
        }
        // Ambiguous wire names must not remove a visible mod.
        _hiddenEntries.ExceptWith(visibleEntries);
    }

    public bool HidesMod(string id) => !_required.Contains(id) && (HideAll || _ids.Contains(id.Trim()));
    public List<string>? Filter(List<string>? input) =>
        input?.FindAll(entry => !_hiddenEntries.Contains(entry));
}
