// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Ore.Content.Inheritance;

/// <summary>The members that are not laid over those of a parent as any other, as a tree of member names.</summary>
internal sealed class MergeMarks
{
    /// <summary>The segment of a path that stands for every key of a table.</summary>
    public const string AnyKey = "*";

    private const int LongestName = 128;

    private readonly Dictionary<string, MergeMarks> _members = new(StringComparer.Ordinal);

    /// <summary>Whether the member this stands for is replaced whole.</summary>
    public bool Whole { get; set; }

    /// <summary>Whether null is a value of its own, see <see cref="NullHasMeaningAttribute"/>.</summary>
    public bool KeepsNull { get; set; }

    /// <summary>The member of its object that a value alone stands for, or null if it has no such form.</summary>
    public string? ShortFor { get; set; }

    /// <summary>The mark of a path, which is made if there is none.</summary>
    public MergeMarks At(string path)
    {
        MergeMarks at = this;
        foreach (string name in path.Split('.'))
        {
            if (!at._members.TryGetValue(name, out MergeMarks? next))
            {
                at._members.Add(name, next = new MergeMarks());
            }
            at = next;
        }
        return at;
    }

    /// <summary>The name of a member in UTF-8, without a text for it, since a load asks for each member that is written.</summary>
    public static ReadOnlySpan<byte> NameOf(JsonProperty member)
    {
        ReadOnlySpan<byte> name = JsonMarshal.GetRawUtf8PropertyName(member);
        return name.Contains((byte)'\\') ? Encoding.UTF8.GetBytes(member.Name) : name;
    }

    /// <summary>The same for names that differ in case alone.</summary>
    public static int HashIgnoringCase(ReadOnlySpan<byte> name)
    {
        Span<char> text = name.Length > LongestName ? new char[name.Length] : stackalloc char[LongestName];
        return string.GetHashCode(text[..Encoding.UTF8.GetChars(name, text)], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What is known of a member, or null when it and everything in it merges.</summary>
    public MergeMarks? Of(string name) => _members.GetValueOrDefault(name) ?? _members.GetValueOrDefault(AnyKey);

    /// <summary>The same by its name in UTF-8.</summary>
    public MergeMarks? Of(ReadOnlySpan<byte> name)
    {
        Span<char> text = name.Length > LongestName ? new char[name.Length] : stackalloc char[LongestName];
        ReadOnlySpan<char> written = text[..Encoding.UTF8.GetChars(name, text)];
        return _members.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(written, out MergeMarks? mark) ? mark : _members.GetValueOrDefault(AnyKey);
    }

    /// <summary>The values with the long form wherever a value alone stands for it, so that both can be laid over each other.</summary>
    /// <param name="values">The values.</param>
    /// <param name="bytes">Where they are written on the way. What it has is dropped.</param>
    public JsonElement WriteOut(JsonElement values, ArrayBufferWriter<byte> bytes)
    {
        if (!HasShort(values))
        {
            return values;
        }
        bytes.ResetWrittenCount();
        using (Utf8JsonWriter writer = new(bytes))
        {
            WriteOut(writer, values);
        }
        return JsonElement.Parse(bytes.WrittenSpan);
    }

    private static bool IsShort(JsonElement value) => value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null);

    private bool HasShort(JsonElement values) =>
        _members.Count > 0 && values.ValueKind == JsonValueKind.Object
            && values.EnumerateObject().Any(member => Of(NameOf(member)) is { } mark && ((mark.ShortFor is not null && IsShort(member.Value)) || mark.HasShort(member.Value)));

    private void WriteOut(Utf8JsonWriter writer, JsonElement values)
    {
        writer.WriteStartObject();
        foreach (JsonProperty member in values.EnumerateObject())
        {
            MergeMarks? mark = Of(NameOf(member));
            if (mark?.ShortFor is { } longName && IsShort(member.Value))
            {
                writer.WritePropertyName(member.Name);
                writer.WriteStartObject();
                writer.WritePropertyName(longName);
                member.Value.WriteTo(writer);
                writer.WriteEndObject();
            }
            else if (mark?.HasShort(member.Value) == true)
            {
                writer.WritePropertyName(member.Name);
                mark.WriteOut(writer, member.Value);
            }
            else
            {
                member.WriteTo(writer);
            }
        }
        writer.WriteEndObject();
    }
}
