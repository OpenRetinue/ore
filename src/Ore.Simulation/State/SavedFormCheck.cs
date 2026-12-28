// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Simulation.Movement;

namespace Ore.Simulation.State;

/// <summary>
/// Looks for what a type would lose in a save. Without it, .NET leaves out such a field and reports nothing: a
/// <see cref="System.Numerics.Vector3"/> is written as <c>{}</c>.
/// </summary>
internal static class SavedFormCheck
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>The first reason why values cannot be saved without loss, or null when there is none.</summary>
    public static string? FindLoss(JsonTypeInfo savedForm) => FindLoss(savedForm, savedForm.Type.Name, []);

    /// <summary>The first <see cref="DefinitionId"/> that names nothing in the default of a type, and so cannot be written, or null when there is none.</summary>
    public static string? FindEmptyId(Type type, string path) =>
        type == typeof(DefinitionId) ? path
        : IsPlain(type) || Nullable.GetUnderlyingType(type) is not null ? null
        : type.GetFields(InstanceFields).Where(field => field.FieldType.IsValueType && field.FieldType != type)
            .Select(field => FindEmptyId(field.FieldType, $"{path}.{MemberName(field)}")).FirstOrDefault(static found => found is not null);

    /// <summary>The first <see cref="WeakId"/> or <see cref="KeptPlace"/> in a type that can be saved, or null when there is none.</summary>
    public static string? FindWeakId(Type type, string path) => FindWeakId(type, path, []);

    private static string? FindWeakId(Type type, string path, HashSet<Type> seen) =>
        type == typeof(WeakId) || type == typeof(KeptPlace) ? path
        : Nullable.GetUnderlyingType(type) is { } underlying ? FindWeakId(underlying, path, seen)
        : FindElement(type) is { } element ? FindWeakId(element, $"{path}[]", seen)
        : IsPlain(type) || !seen.Add(type) ? null
        : type.GetFields(InstanceFields).Select(field => FindWeakId(field.FieldType, $"{path}.{MemberName(field)}", seen)).FirstOrDefault(static found => found is not null);

    private static string? FindLoss(JsonTypeInfo savedForm, string path, HashSet<Type> seen)
    {
        Type type = savedForm.Type;
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return FindLoss(savedForm.Options.GetTypeInfo(underlying), path, seen);
        }
        if (FindElement(type) is { } element)
        {
            return FindLoss(savedForm.Options.GetTypeInfo(element), $"{path}[]", seen);
        }
        if (FindUnsafeType(type, path) is { } reason)
        {
            return reason;
        }
        if (IsPlain(type) || !seen.Add(type))
        {
            return null;
        }
        return savedForm.Kind == JsonTypeInfoKind.Object
            ? FindLossInMembers(savedForm, path, seen)
            : FindUnsafeField(type, path, []);
    }

    private static string? FindLossInMembers(JsonTypeInfo savedForm, string path, HashSet<Type> seen)
    {
        foreach (FieldInfo field in savedForm.Type.GetFields(InstanceFields))
        {
            string name = MemberName(field);
            string fieldPath = $"{path}.{name}";
            if (FindUnsafeType(field.FieldType, fieldPath) is { } reason)
            {
                return reason;
            }
            if (savedForm.Properties.FirstOrDefault(property => Covers(property, name)) is not { } saved)
            {
                return $"{fieldPath} would not be saved.";
            }
            if (saved.ShouldSerialize is not null || savedForm.Options.DefaultIgnoreCondition != JsonIgnoreCondition.Never)
            {
                return $"{fieldPath} would not be saved for every value.";
            }
            if (saved is { Set: null, AssociatedParameter.HasDefaultValue: true })
            {
                return $"{fieldPath} has a default in the constructor, which a save without it would get unnoticed.";
            }
            reason = saved.CustomConverter is null
                ? FindLoss(savedForm.Options.GetTypeInfo(field.FieldType), fieldPath, seen)
                : FindUnsafeField(field.FieldType, fieldPath, []);
            if (reason is not null)
            {
                return reason;
            }
        }
        return null;
    }

    // A converter decides what it writes, so its type is only searched for what no state may hold.
    private static string? FindUnsafeField(Type type, string path, HashSet<Type> seen)
    {
        if (FindElement(type) is { } element)
        {
            return FindUnsafeType(element, $"{path}[]") ?? FindUnsafeField(element, $"{path}[]", seen);
        }
        if (IsPlain(type) || !seen.Add(type))
        {
            return null;
        }
        foreach (FieldInfo field in type.GetFields(InstanceFields))
        {
            string fieldPath = $"{path}.{MemberName(field)}";
            string? reason = FindUnsafeType(field.FieldType, fieldPath)
                ?? FindUnsafeField(field.FieldType, fieldPath, seen);
            if (reason is not null)
            {
                return reason;
            }
        }
        return null;
    }

    private static string? FindUnsafeType(Type type, string path)
    {
        if (type == typeof(EntityId))
        {
            return $"{path} is an identifier. Declare a link, or use a {nameof(WeakId)} for an entity that may be gone.";
        }
        return type.IsValueType || IsPlain(type)
            ? null
            : $"{path} is a {type.Name}, which could change without the simulation knowing. Declare a list for several values.";
    }

    // Such an array never changes, so it is as safe as what is in it.
    private static Type? FindElement(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>) ? type.GetGenericArguments()[0] : null;

    private static bool IsPlain(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(WeakId) || type == typeof(Lazy<ImmutableArray<byte>>);

    private static bool Covers(JsonPropertyInfo property, string member) =>
        property.AttributeProvider is MemberInfo info && info.Name == member
            && property.Get is not null && (property.Set is not null || property.AssociatedParameter is not null);

    // The compiler names the field behind a property <Name>k__BackingField.
    private static string MemberName(FieldInfo field) =>
        field.Name[0] == '<' ? field.Name[1..field.Name.IndexOf('>', StringComparison.Ordinal)] : field.Name;
}
