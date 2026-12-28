// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Json;
using Ore.Content.References;

namespace Ore.Content.Inheritance;

/// <summary>A name that two layers write in different case, with the path of each.</summary>
internal sealed record OtherCase(string At, string Name, string OtherAt, string OtherName);

/// <summary>Lays the values of definitions over each other. Each thread has one of its own.</summary>
internal sealed class MergeBuffer : IDisposable
{
    private readonly ArrayBufferWriter<byte> _bytes = new();
    private readonly Utf8JsonWriter _writer;
    private readonly CaseWatch _cases = new();

    /// <summary>Whether the layer of the last call may write a name that the others have in another case.</summary>
    public bool MayDifferInCase => _cases.MayDiffer;

    public MergeBuffer() => _writer = new Utf8JsonWriter(_bytes, new JsonWriterOptions { SkipValidation = true });

    /// <summary>The values of a layer over others, until the next call.</summary>
    public ReadOnlySpan<byte> Merge(JsonElement inherited, JsonElement layer, MergeMarks marks)
    {
        _bytes.ResetWrittenCount();
        _writer.Reset(_bytes);
        _cases.MayDiffer = false;
        WriteMerged(_writer, inherited, layer, marks, _cases, DefinitionInheritance.ParentMember);
        _writer.Flush();
        return _bytes.WrittenSpan;
    }

    public void Dispose() => _writer.Dispose();

    /// <summary>The path of a name in a layer that what is below it has in another case, and that other path.</summary>
    public static OtherCase? FindOtherCase(JsonElement inherited, JsonElement layer, MergeMarks? marks, string path)
    {
        foreach (JsonProperty member in layer.EnumerateObject())
        {
            string at = ReferenceWalk.PathOf(path, member.Name);
            if (inherited.TryGetProperty(member.Name, out JsonElement same))
            {
                MergeMarks? inside = marks?.Of(member.Name);
                if (same.ValueKind == JsonValueKind.Object && member.Value.ValueKind == JsonValueKind.Object && inside is not { Whole: true }
                    && FindOtherCase(same, member.Value, inside, at) is { } found)
                {
                    return found;
                }
            }
            else if (inherited.EnumerateObject().Select(static one => one.Name).FirstOrDefault(one => string.Equals(one, member.Name, StringComparison.OrdinalIgnoreCase)) is { } other)
            {
                return new(at, member.Name, ReferenceWalk.PathOf(path, other), other);
            }
        }
        return null;
    }

    // Writes bytes, because a tree of nodes for each definition costs more time than reading the record.
    private static void WriteMerged(
        Utf8JsonWriter writer, JsonElement inherited, JsonElement layer, MergeMarks? marks,
        CaseWatch cases, string? skipped = null)
    {
        bool inherits = inherited.ValueKind == JsonValueKind.Object;
        writer.WriteStartObject();
        if (inherits)
        {
            foreach (JsonProperty member in inherited.EnumerateObject())
            {
                ReadOnlySpan<byte> name = MergeMarks.NameOf(member);
                if (layer.TryGetProperty(name, out JsonElement own))
                {
                    WriteMember(writer, name, member.Value, own, marks, cases);
                }
                else
                {
                    writer.WritePropertyName(name);
                    WriteAsWritten(writer, member.Value);
                }
            }
        }
        bool isWatched = false;
        foreach (JsonProperty member in layer.EnumerateObject())
        {
            ReadOnlySpan<byte> name = MergeMarks.NameOf(member);
            if (!(skipped is not null && member.NameEquals(skipped)) && !(inherits && inherited.TryGetProperty(name, out _)))
            {
                if (inherits)
                {
                    if (!isWatched)
                    {
                        cases.Begin(inherited);
                        isWatched = true;
                    }
                    cases.Look(name);
                }
                WriteMember(writer, name, default, member.Value, marks, cases);
            }
        }
        writer.WriteEndObject();
    }

    private static void WriteMember(
        Utf8JsonWriter writer, ReadOnlySpan<byte> name, JsonElement inherited, JsonElement own, MergeMarks? marks, CaseWatch cases)
    {
        MergeMarks? member = marks?.Of(name);
        if (own.ValueKind == JsonValueKind.Null && member is not { KeepsNull: true })
        {
            return;
        }
        writer.WritePropertyName(name);
        if (own.ValueKind == JsonValueKind.Object && member is not { Whole: true })
        {
            WriteMerged(writer, inherited, own, member, cases);
        }
        else
        {
            WriteAsWritten(writer, own);
        }
    }

    private static void WriteAsWritten(Utf8JsonWriter writer, JsonElement value) =>
        writer.WriteRawValue(JsonMarshal.GetRawUtf8Value(value), skipInputValidation: true);

    // Looks for names that differ in case alone, by their hashes, since a load asks for each member that a child adds.
    private sealed class CaseWatch
    {
        private readonly HashSet<int> _inherited = [];

        public bool MayDiffer { get; set; }

        public void Begin(JsonElement inherited)
        {
            _inherited.Clear();
            foreach (JsonProperty member in inherited.EnumerateObject())
            {
                _inherited.Add(MergeMarks.HashIgnoringCase(MergeMarks.NameOf(member)));
            }
        }

        public void Look(ReadOnlySpan<byte> added) => MayDiffer |= _inherited.Contains(MergeMarks.HashIgnoringCase(added));
    }
}
