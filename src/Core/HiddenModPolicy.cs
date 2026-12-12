using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ModListHider.Core;

internal sealed class HiddenModPolicy
{
    private readonly HashSet<string> _ids;
    public bool HideAll { get; }
    public bool Force { get; }
    public bool HasSelection => HideAll || _ids.Count > 0;
    public HiddenModPolicy(IEnumerable<string> ids, bool hideAll, bool force)
    {
        _ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids) if (!string.IsNullOrWhiteSpace(id)) _ids.Add(id.Trim());
        HideAll = hideAll;
        Force = force;
    }
    public bool HidesMod(string id) => HideAll || _ids.Contains(id);
    public bool HidesEntry(string entry)
    {
        if (HideAll) return true;
        if (entry == null) return false;
        entry = entry.Trim();
        if (_ids.Contains(entry)) return true;
        foreach (var id in _ids)
            if (entry.StartsWith(id + "-", StringComparison.OrdinalIgnoreCase)
                && Regex.IsMatch(entry.Substring(id.Length + 1), @"^\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.-]+)?$"))
                return true;
        return false;
    }
    public List<string>? Filter(List<string>? input) => input == null
        ? null : input.FindAll(entry => !HidesEntry(entry));
}
