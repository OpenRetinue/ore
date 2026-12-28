// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Content;

/// <summary>
/// The name that identifies a definition. Two ids that differ only in case are the same id. The comparison is ordinal
/// and follows no culture. Space at either end is refused, because such an id looks like another one, and so is what a
/// condition cannot name. <c>my_mod:sword</c> is the sword of another source than the game itself, whose ids have no source.
/// </summary>
[JsonConverter(typeof(DefinitionIdJsonConverter))]
public readonly record struct DefinitionId
{
    private readonly string? _value;

    /// <summary>Makes an id. It refuses an empty one, one with space at either end, one with <c>)</c> or a quotation mark, and one with a <c>:</c> that does not stand between one source and one name, with an <see cref="ArgumentException"/>.</summary>
    public DefinitionId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _value = FindFault(value) is { } fault ? throw new ArgumentException($"The id '{value}' {fault}.", nameof(value)) : value;
    }

    /// <summary>The name as written, or an empty text for the default value, which identifies nothing.</summary>
    public string Value => _value ?? "";

    /// <summary>Two ids that differ only in case are the same id.</summary>
    public bool Equals(DefinitionId other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Two ids that differ only in case are the same and have the same hash.</summary>
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    /// <summary>The name as written.</summary>
    public override string ToString() => Value;

    /// <summary>Makes an id of a text, if it can be one.</summary>
    public static bool TryCreate(string? value, out DefinitionId id)
    {
        bool fits = !string.IsNullOrWhiteSpace(value) && FindFault(value) is null;
        id = fits ? new DefinitionId(value!) : default;
        return fits;
    }

    private static string? FindFault(string value)
    {
        int colon = value.IndexOf(':', StringComparison.Ordinal);
        return char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]) ? "starts or ends with space"
            : value.AsSpan().ContainsAny(')', '"') ? "has a ')' or a quotation mark"
            : colon >= 0 && (colon == 0 || colon == value.Length - 1 || colon != value.LastIndexOf(':')) ? "is not one source and one name around a ':'"
            : null;
    }
}
