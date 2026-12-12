using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace ModListHider.Core;

internal sealed class UnknownContentException(Type type)
    : InvalidOperationException($"Unassociated content assembly: {type.Assembly.GetName().Name}, type: {type.FullName}")
{
    public string Content { get; } = $"{type.Assembly.GetName().Name} / {type.Name}";
}

internal sealed class GameModelSnapshot
{
    public IReadOnlyList<ModelHashEntry> Models { get; }
    public IReadOnlyList<EpochHashEntry> Epochs { get; }
    public uint NativeHash { get; }

    private GameModelSnapshot(List<ModelHashEntry> models, List<EpochHashEntry> epochs, uint nativeHash)
    {
        Models = models.AsReadOnly();
        Epochs = epochs.AsReadOnly();
        NativeHash = nativeHash;
    }

    public static GameModelSnapshot Capture()
    {
        var db = GameReflection.Require("MegaCrit.Sts2.Core.Models.ModelDb");
        var modelId = GameReflection.Require("MegaCrit.Sts2.Core.Models.ModelId");
        var epochType = GameReflection.Require("MegaCrit.Sts2.Core.Timeline.EpochModel");
        var savedAttribute = GameReflection.Require("MegaCrit.Sts2.Core.Saves.Runs.SavedPropertyAttribute");
        var cache = GameReflection.Require("MegaCrit.Sts2.Core.Multiplayer.Serialization.ModelIdSerializationCache");
        var all = (IEnumerable)(db.GetProperty("All", GameReflection.All)?.GetValue(null)
            ?? throw new MissingMemberException(db.FullName, "All"));
        var modelTypes = all.Cast<object>().Select(m => m.GetType()).ToArray();
        var models = new List<ModelHashEntry>();
        foreach (var item in Sort(modelTypes, modelId, db))
        {
            var type = (Type)GameReflection.Read(item, "type")!;
            var id = GameReflection.Read(item, "id")!;
            var (owner, affectsGameplay) = Ownership(item);
            var properties = new List<(string Name, int Order)>();
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                var attr = Attribute.GetCustomAttribute(property, savedAttribute);
                if (attr != null) properties.Add((property.Name, Convert.ToInt32(GameReflection.Read(attr, "order"))));
            }
            properties.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order)
                : string.CompareOrdinal(a.Name, b.Name));
            models.Add(new ModelHashEntry(owner, affectsGameplay,
                (string)GameReflection.Read(id, "Category")!, (string)GameReflection.Read(id, "Entry")!,
                properties.Select(p => p.Name).ToArray()));
        }

        var epochTypes = (IEnumerable<Type>)(epochType.GetProperty("AllEpochs", GameReflection.All)?.GetValue(null)
            ?? throw new MissingMemberException(epochType.FullName, "AllEpochs"));
        var epochs = new List<EpochHashEntry>();
        foreach (var item in Sort(epochTypes, typeof(string), epochType))
            epochs.Add(new EpochHashEntry(Ownership(item).Owner, (string)GameReflection.Read(item, "id")!));

        var nativeHash = (uint)(cache.GetProperty("Hash", GameReflection.All)?.GetValue(null)
            ?? throw new MissingMemberException(cache.FullName, "Hash"));
        var computed = HashProjection.Compute(models, epochs, _ => false);
        if (computed != nativeHash)
            throw new InvalidOperationException($"Hash algorithm self-check failed: native={nativeHash}, reconstructed={computed}.");
        return new GameModelSnapshot(models, epochs, nativeHash);
    }

    private static IEnumerable<object> Sort(IEnumerable<Type> types, Type idType, Type idProvider)
    {
        var sorter = GameReflection.Require("MegaCrit.Sts2.Core.Multiplayer.Serialization.ContentSorter`1")
            .MakeGenericType(idType);
        var getId = idProvider.GetMethod("GetId", BindingFlags.Public | BindingFlags.Static,
            null, new[] { typeof(Type) }, null) ?? throw new MissingMethodException(idProvider.FullName, "GetId(Type)");
        var delegateType = typeof(Func<,>).MakeGenericType(typeof(Type), idType);
        var method = sorter.GetMethod("Sort", BindingFlags.Public | BindingFlags.Static, null,
            new[] { typeof(IEnumerable<Type>), delegateType, typeof(bool) }, null)
            ?? throw new MissingMethodException(sorter.FullName, "Sort");
        return ((IEnumerable)method.Invoke(null, new object[] { types, getId.CreateDelegate(delegateType), true })!)
            .Cast<object>();
    }

    private static (string? Owner, bool AffectsGameplay) Ownership(object item)
    {
        var mod = GameReflection.Read(item, "mod");
        if (mod == null)
        {
            var type = (Type)GameReflection.Read(item, "type")!;
            if (type.Assembly != GameReflection.Require("MegaCrit.Sts2.Core.Models.ModelDb").Assembly)
                throw new UnknownContentException(type);
            return (null, true);
        }
        var manifest = GameReflection.Read(mod, "manifest")
            ?? throw new InvalidOperationException("Content mod has no manifest.");
        var id = GameReflection.Read(manifest, "id") as string;
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("Content mod has no stable ID.");
        return (id, (bool)GameReflection.Read(manifest, "affectsGameplay")!);
    }
}
