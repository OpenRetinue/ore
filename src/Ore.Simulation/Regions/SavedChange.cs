// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Regions;

/// <summary>What changed of a placed thing that is not in the world now.</summary>
/// <param name="Name">The id under which its level places it.</param>
/// <param name="TakenAt">When it was removed, in seconds of the world.</param>
/// <param name="Thing">What it was when it was removed.</param>
/// <param name="Lies">Where it lies, or null if that is where its level places it.</param>
internal readonly record struct SavedChange(DefinitionId Name, double TakenAt, RecordText Thing, SavedSpot? Lies);

internal readonly record struct SavedSpot(Vector3 At, float Facing);

/// <summary>Something that no level places and that is not in the world now.</summary>
/// <param name="At">Where it was.</param>
/// <param name="Facing">How it was turned.</param>
/// <param name="TakenAt">When it was removed, in seconds of the world. What had a time to run has less of it left when it is made again.</param>
/// <param name="Thing">What it was when it was removed.</param>
internal readonly record struct SavedLeft(Vector3 At, float Facing, double TakenAt, RecordText Thing);

/// <summary>A <see cref="ThingRecord"/> as the text that a save has of it. There are many, and each is read once at most. One that was just taken becomes text when it is first
/// asked for, which may be on another thread.</summary>
[JsonConverter(typeof(RecordTextJsonConverter))]
internal readonly record struct RecordText
{
    private RecordText(Text text) => Utf8 = text;

    // Always a Text.
    public Lazy<ImmutableArray<byte>> Utf8 { get; }

    public static RecordText Of(ThingRecord record) => new(new Text(() => ImmutableCollectionsMarshal.AsImmutableArray(record.ToJson())));

    public static RecordText Of(ReadOnlySpan<byte> utf8) => new(new Text([.. utf8]));

    /// <summary>The same without the facts that a load resets. It is kept, so that the next save has it at once.</summary>
    public RecordText Without(FactResets resets) => new(((Text)Utf8).Without(resets));

    public ThingRecord Read() => Read(Utf8.Value);

    private static ThingRecord Read(ImmutableArray<byte> utf8) => ThingRecord.FromJson(utf8.AsSpan());

    private sealed class Text : Lazy<ImmutableArray<byte>>
    {
        // For the resets that asked last, which are the same for all saves of a game. It is one object, so that no thread sees half of it.
        private Rest? _rest;

        public Text(ImmutableArray<byte> utf8)
            : base(utf8)
        {
        }

        public Text(Func<ImmutableArray<byte>> write)
            : base(write, LazyThreadSafetyMode.PublicationOnly)
        {
        }

        public Text Without(FactResets resets)
        {
            Rest? rest = _rest;
            if (rest?.Resets != resets)
            {
                _rest = rest = MakeRest(resets);
            }
            return rest.Text;
        }

        // Apart, since what a lambda captures is made at the start of its method.
        private Rest MakeRest(FactResets resets) => new(resets, new Text(() => WriteWithout(resets)));

        private ImmutableArray<byte> WriteWithout(FactResets resets)
        {
            byte[] rest = resets.LeaveOut(Read(Value)).ToJson();
            // Most have no such fact, and then both share one text.
            return Value.AsSpan().SequenceEqual(rest) ? Value : ImmutableCollectionsMarshal.AsImmutableArray(rest);
        }

        private sealed record Rest(FactResets Resets, Text Text);
    }
}

internal sealed class RecordTextJsonConverter : JsonConverter<RecordText>
{
    // What the content of today does not know stays as it was written.
    public override RecordText Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArrayBufferWriter<byte> text = new();
        using (Utf8JsonWriter writer = new(text))
        {
            JsonElement.ParseValue(ref reader).WriteTo(writer);
        }
        RecordText record = RecordText.Of(text.WrittenSpan);
        // A fault in it is one of the save, and not of the moment in which the thing is made.
        record.Read();
        return record;
    }

    public override void Write(Utf8JsonWriter writer, RecordText value, JsonSerializerOptions options) => writer.WriteRawValue(value.Utf8.Value.AsSpan(), skipInputValidation: true);
}
