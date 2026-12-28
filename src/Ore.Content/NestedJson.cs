// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json;

namespace Ore.Content;

/// <summary>Reads what a converter leaves to JSON.</summary>
public static class NestedJson
{
    /// <summary>The value at the reader, as <c>JsonSerializer.Deserialize</c> gives it. That one counts the place of a fault from the start of this value. Here
    /// it is a <see cref="JsonException"/> without a place, so that JSON adds that of the member, and a <see cref="ContentReader"/> puts both together.</summary>
    /// <exception cref="JsonException">The value does not fit the type.</exception>
    public static T Read<T>(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(ref reader, options)!;
        }
        catch (JsonException error)
        {
            throw new JsonException(ContentReader.MessageOf(error), error);
        }
    }

    /// <summary>The path of the value at fault from where reading began, through all that was read inside a converter.</summary>
    internal static string PathOf(JsonException error) =>
        "$" + (error.Path is { Length: > 0 } path ? path[1..] : "") + (error.InnerException is JsonException inside ? PathOf(inside)[1..] : "");
}
