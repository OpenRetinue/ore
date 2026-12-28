// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Ore.Content.References;

namespace Ore.Content.Reading;

/// <summary>Finds what a record would write that means something in one world alone.</summary>
internal sealed class OnlyInPlayCheck(JsonSerializerOptions options)
{
    private readonly HashSet<Type> _seen = [];

    /// <summary>The path of the first member that is <see cref="IOnlyInPlay"/>, or null when there is none. The variants of a member are not looked into, since a record holds the
    /// one that content wrote.</summary>
    public string? Find(Type type, string path)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (typeof(IOnlyInPlay).IsAssignableFrom(type))
        {
            return path;
        }
        if (typeof(IDefinitionReference).IsAssignableFrom(type) || !_seen.Add(type))
        {
            return null;
        }
        JsonTypeInfo info = ContentReader.InfoOf(options, type);
        return info.Kind switch
        {
            JsonTypeInfoKind.Object => info.Properties
                .Where(static member => member.CustomConverter is null && member.Get is not null && (member.Set is not null || member.AssociatedParameter is not null))
                .Select(member => Find(member.PropertyType, $"{path}.{(member.AttributeProvider as MemberInfo)?.Name ?? member.Name}"))
                .FirstOrDefault(static found => found is not null),
            JsonTypeInfoKind.Enumerable => Find(info.ElementType!, $"{path}[]"),
            JsonTypeInfoKind.Dictionary => Find(info.KeyType!, $"{path}[]") ?? Find(info.ElementType!, $"{path}[]"),
            _ => null,
        };
    }
}
