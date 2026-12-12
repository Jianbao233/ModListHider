using System;
using System.Linq;
using System.Reflection;

namespace ModListHider.Core;

internal static class GameReflection
{
    internal const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;

    public static Type? FindGameType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .FirstOrDefault(a => a.GetName().Name == "sts2")?.GetType(name, false);

    public static Type Require(string name) => FindGameType(name)
        ?? throw new NotSupportedException("Missing game type: " + name);

    public static object? Read(object instance, string name)
    {
        var type = instance.GetType();
        var field = type.GetField(name, All);
        if (field != null) return field.GetValue(instance);
        var property = type.GetProperty(name, All);
        if (property != null) return property.GetValue(instance);
        throw new MissingMemberException(type.FullName, name);
    }
}
