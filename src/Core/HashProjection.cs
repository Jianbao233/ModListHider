using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace ModListHider.Core;

// Entries arrive in the game's ContentSorter order. No live cache or manifest is mutated.
internal sealed record ModelHashEntry(string? ModId, bool AffectsGameplay,
    string Category, string Entry, IReadOnlyList<string> SavedProperties);
internal sealed record EpochHashEntry(string? ModId, string Id);

internal static class HashProjection
{
    public static uint Compute(IReadOnlyList<ModelHashEntry> models,
        IReadOnlyList<EpochHashEntry> epochs, Predicate<string> hidden)
    {
        using var bytes = new MemoryStream();
        bool Keep(string? owner) => owner == null || !hidden(owner);
        void Append(string text) => bytes.Write(Encoding.UTF8.GetBytes(text));

        foreach (var model in models)
        {
            if (!Keep(model.ModId) || !model.AffectsGameplay) continue;
            Append(model.Category);
            Append(model.Entry);
        }

        var seenProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var model in models)
        {
            if (!Keep(model.ModId)) continue;
            foreach (var name in model.SavedProperties)
            {
                // Non-gameplay models still reserve property names in the native algorithm.
                if (seenProperties.Add(name) && model.AffectsGameplay) Append(name);
            }
        }

        // Epochs always contribute, including epochs owned by non-gameplay mods.
        foreach (var epoch in epochs)
            if (Keep(epoch.ModId)) Append(epoch.Id);

        return XxHash32(bytes.ToArray());
    }

    // Seed-zero xxHash32, matching System.IO.Hashing without adding a shipped dependency.
    internal static uint XxHash32(ReadOnlySpan<byte> data)
    {
        const uint p1 = 2654435761U, p2 = 2246822519U, p3 = 3266489917U,
            p4 = 668265263U, p5 = 374761393U;
        static uint Round(uint acc, uint input) =>
            unchecked(BitOperations.RotateLeft(acc + input * p2, 13) * p1);
        int offset = 0;
        uint hash;
        if (data.Length >= 16)
        {
            uint a = unchecked(p1 + p2), b = p2, c = 0, d = unchecked(0U - p1);
            do
            {
                a = Round(a, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4)));
                b = Round(b, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 4, 4)));
                c = Round(c, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 8, 4)));
                d = Round(d, BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset + 12, 4)));
                offset += 16;
            } while (offset <= data.Length - 16);
            hash = unchecked(BitOperations.RotateLeft(a, 1) + BitOperations.RotateLeft(b, 7)
                + BitOperations.RotateLeft(c, 12) + BitOperations.RotateLeft(d, 18));
        }
        else hash = p5;
        hash = unchecked(hash + (uint)data.Length);
        while (offset <= data.Length - 4)
        {
            hash = unchecked(hash + BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4)) * p3);
            hash = unchecked(BitOperations.RotateLeft(hash, 17) * p4);
            offset += 4;
        }
        while (offset < data.Length)
        {
            hash = unchecked(hash + data[offset++] * p5);
            hash = unchecked(BitOperations.RotateLeft(hash, 11) * p1);
        }
        hash ^= hash >> 15;
        hash = unchecked(hash * p2);
        hash ^= hash >> 13;
        hash = unchecked(hash * p3);
        return hash ^ (hash >> 16);
    }
}
