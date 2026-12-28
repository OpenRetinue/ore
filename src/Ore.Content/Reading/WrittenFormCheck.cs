// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Content.Reading;

/// <summary>Finds what a record would lose if it is written and read again.</summary>
/// <param name="options">How it is written and read.</param>
/// <param name="unfit">Why the zero of a type cannot be written and read again, or null if it can. The checks of all records share it.</param>
internal sealed class WrittenFormCheck(JsonSerializerOptions options, Dictionary<Type, string?> unfit)
{
    private const BindingFlags OwnMembers =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private readonly HashSet<Type> _seen = [];

    /// <summary>The first member that would be lost and why, or null when there is none.</summary>
    public string? FindLoss(Type type, string path)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (!_seen.Add(type))
        {
            return null;
        }
        if (type == typeof(object))
        {
            return $"{path} can hold anything, so nobody knows how to read it.";
        }
        JsonTypeInfo info;
        try
        {
            info = ContentReader.InfoOf(options, type);
        }
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException)
        {
            return $"{path} has no form in JSON. {error.Message}";
        }
        return info.Kind switch
        {
            JsonTypeInfoKind.None when IsNotSupported(info) => $"{path} is a {type.Name}, which has no form in JSON.",
            JsonTypeInfoKind.Object => FindLossInObject(info, path),
            JsonTypeInfoKind.Enumerable => FindLoss(info.ElementType!, $"{path}[]"),
            JsonTypeInfoKind.Dictionary => FindLoss(info.KeyType!, $"{path}[]") ?? FindLoss(info.ElementType!, $"{path}[]"),
            _ => null,
        };
    }

    private string? FindLossInObject(JsonTypeInfo info, string path)
    {
        IList<JsonDerivedType> variants = info.PolymorphismOptions?.DerivedTypes ?? [];
        if (info.Type.IsAbstract && variants.Count == 0)
        {
            return $"{path} is a {info.Type.Name}, which has no variants to read it as.";
        }
        foreach (JsonDerivedType variant in variants)
        {
            if (FindLoss(variant.DerivedType, path) is { } loss)
            {
                return loss;
            }
        }
        for (Type? type = info.Type; type is not null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(OwnMembers))
            {
                if (FindLossInField(info, type, field, path) is { } loss)
                {
                    return loss;
                }
            }
        }
        return null;
    }

    private string? FindLossInField(JsonTypeInfo info, Type type, FieldInfo field, string path)
    {
        // The compiler names the field behind a property <Name>k__BackingField.
        string name = field.Name[0] == '<' ? field.Name[1..field.Name.IndexOf('>', StringComparison.Ordinal)] : field.Name;
        MemberInfo member = (MemberInfo?)type.GetProperty(name, OwnMembers) ?? field;
        if (member.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
        {
            return null;
        }
        if (info.Properties.FirstOrDefault(candidate => candidate.AttributeProvider is MemberInfo known && known.Name == name
            && candidate.Get is not null && (candidate.Set is not null || candidate.AssociatedParameter is not null)) is { } written)
        {
            return written.CustomConverter is null ? FindUnfitDefault(info, written, $"{path}.{name}") ?? FindLoss(written.PropertyType, $"{path}.{name}") : null;
        }
        // A value that nobody can set is worked out anew when the record is read. A list or an object can be filled all the same.
        return member is PropertyInfo { GetMethod.IsPublic: true, SetMethod: null } && IsValue(field.FieldType)
            ? null
            : $"{path}.{name} would not be written.";
    }

    // Of a member that content may leave out. It would only show once somebody saves while such a record is in play.
    private string? FindUnfitDefault(JsonTypeInfo info, JsonPropertyInfo member, string path)
    {
        Type type = member.PropertyType;
        if (member.IsRequired || !type.IsValueType || type.IsPrimitive || type.IsEnum || Nullable.GetUnderlyingType(type) is not null)
        {
            return null;
        }
        if (!unfit.TryGetValue(type, out string? reason))
        {
            reason = FindUnfit(RuntimeHelpers.GetUninitializedObject(type), type);
            unfit.Add(type, reason);
        }
        if (reason is null || MakeWithDefaults(info) is not { } made || FindUnfit(member.Get!(made)!, type) is not { } unfitDefault)
        {
            return null;
        }
        return $"{path} can be left out, and its default cannot be written and read again. {unfitDefault}";
    }

    private string? FindUnfit(object value, Type type)
    {
        try
        {
            JsonSerializer.Deserialize(JsonSerializer.SerializeToUtf8Bytes(value, type, options), type, options);
            return null;
        }
        catch (JsonException error)
        {
            return error.Message;
        }
    }

    // With the defaults of its constructor and its members, or null if it does not let itself be made without what is required.
    private static object? MakeWithDefaults(JsonTypeInfo info)
    {
        if (info.Type.IsAbstract || info.ConstructorAttributeProvider is not ConstructorInfo constructor)
        {
            return info.Type.IsValueType ? RuntimeHelpers.GetUninitializedObject(info.Type) : null;
        }
        try
        {
            return constructor.Invoke([.. constructor.GetParameters().Select(static parameter => parameter.HasDefaultValue ? parameter.DefaultValue : null)]);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private bool IsValue(Type type) =>
        options.GetTypeInfo(Nullable.GetUnderlyingType(type) ?? type) is { Kind: JsonTypeInfoKind.None } info && !IsNotSupported(info);

    // .NET says so only when it writes one.
    private static bool IsNotSupported(JsonTypeInfo info) =>
        info.Converter.GetType().Assembly == typeof(JsonSerializer).Assembly
            && (info.Type.IsAssignableTo(typeof(Delegate)) || info.Type.IsAssignableTo(typeof(MemberInfo))
                || info.Type == typeof(nint) || info.Type == typeof(nuint));
}
