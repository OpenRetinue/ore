// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content.Inheritance;
using Ore.Content.Reading;

namespace Ore.Content;

/// <summary>An entry of a file that holds a list: its path in the file, its text and where that starts.</summary>
internal sealed record ContentEntry(string Path, string JsonPath, ReadOnlyMemory<byte> Text, TextPlace Start)
{
    /// <summary>A problem in this entry, or with all of it.</summary>
    /// <param name="code">The kind of problem.</param>
    /// <param name="message">What is wrong.</param>
    /// <param name="at">The value at fault, as a path from the entry.</param>
    public ContentProblem Problem(ContentErrorCode code, string message, string at = "$")
    {
        NearestValue nearest = Nearest(at);
        TextPlace place = nearest.Place;
        // One value in place of a list is still the first of it.
        at = nearest.IsPlain && !at.AsSpan(nearest.Path.Length).StartsWith("[0]") ? nearest.Path : at;
        return new ContentProblem
        {
            Path = Path,
            Code = code,
            Message = message,
            JsonPath = JsonPath + at[1..],
            Line = place.Line + 1,
            Column = place.Column + 1,
        };
    }

    /// <summary>The value at a path from the entry or, when the entry does not have it, the nearest value on the way to
    /// it.</summary>
    /// <param name="path">The path.</param>
    /// <param name="marks">How the members of the entry merge.</param>
    public NearestValue Nearest(string path, MergeMarks? marks = null)
    {
        Utf8JsonReader reader = new(Text.Span, ContentReader.TextOptions);
        reader.Read();
        string here = "$";
        bool isWhole = false;
        while (true)
        {
            int index = (int)reader.TokenStartIndex;
            bool isObject = reader.TokenType == JsonTokenType.StartObject;
            bool isList = reader.TokenType == JsonTokenType.StartArray;
            if (here != path && StepInto(ref reader, here, path, ref marks) is { } next)
            {
                here = next;
                isWhole |= isList || marks is { Whole: true };
                continue;
            }
            TextPlace inEntry = default(TextPlace).MovedTo(Text.Span, index);
            TextPlace place = new(
                Start.Index + inEntry.Index, Start.Line + inEntry.Line,
                inEntry.Line == 0 ? Start.Column + inEntry.Column : inEntry.Column);
            // A value alone in the short form says nothing of the other members.
            bool isOther = marks?.ShortFor is { } member && !LeadsTo($"{here}.{member}", path);
            return new(here, place, isObject, !isObject && !isList, isWhole || (!isObject && !isOther));
        }
    }

    /// <summary>The entry without a member of its object. There is space in its place, so everything else stays where it was.</summary>
    public ContentEntry Without(string member)
    {
        Utf8JsonReader reader = new(Text.Span, ContentReader.TextOptions);
        reader.Read();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            int start = (int)reader.TokenStartIndex;
            bool isFound = reader.ValueTextEquals(member);
            reader.Skip();
            if (isFound)
            {
                reader.Read();
                byte[] text = Text.ToArray();
                foreach (ref byte one in text.AsSpan(start..(int)reader.TokenStartIndex))
                {
                    one = one == (byte)'\n' ? one : (byte)' ';
                }
                return this with { Text = text };
            }
        }
        return this;
    }

    // Moves from an object or a list to the value in it that leads to the path.
    private static string? StepInto(ref Utf8JsonReader reader, string here, string path, ref MergeMarks? marks)
    {
        bool isList = reader.TokenType == JsonTokenType.StartArray;
        if (!isList && reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }
        for (int index = 0; reader.Read(); index++)
        {
            if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                return null;
            }
            string step = $"{here}[{index}]";
            string? name = null;
            if (!isList)
            {
                name = reader.GetString()!;
                // .NET writes a name with a character such as a dot or a space in brackets.
                step = LeadsTo($"{here}['{name}']", path) ? $"{here}['{name}']" : $"{here}.{name}";
                reader.Read();
            }
            if (LeadsTo(step, path))
            {
                marks = name is null ? null : marks?.Of(name);
                return step;
            }
            reader.Skip();
        }
        return null;
    }

    private static bool LeadsTo(string step, string path) =>
        path.StartsWith(step, StringComparison.Ordinal)
            && (path.Length == step.Length || path[step.Length] is '.' or '[');
}

/// <summary>A value in an entry on the way to a path.</summary>
/// <param name="Path">Its own path.</param>
/// <param name="Place">Where it starts in the file.</param>
/// <param name="IsObject">Whether it is an object.</param>
/// <param name="IsPlain">Whether nothing can be in it.</param>
/// <param name="IsWhole">Whether nothing of a parent is left below it, since the entry wrote it whole or it is in a list.</param>
internal readonly record struct NearestValue(string Path, TextPlace Place, bool IsObject, bool IsPlain, bool IsWhole);
