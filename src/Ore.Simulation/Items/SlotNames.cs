// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Characters.Equipment;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>Numbers the slots of all layouts of a game, so that a set of them is one number while it runs. Content and saves have the names. Slots of the same
/// name in two layouts have the same number.</summary>
internal sealed class SlotNames
{
    public const int Most = 64;

    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<EquipmentLayout, SlotLayout> _layouts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);
    private readonly List<string> _names = [];
    private readonly ConcurrentDictionary<SlotSet, IReadOnlyList<string>> _asked = new();

    /// <summary>Whether slots have names. Without any layout they are only numbers.</summary>
    public bool HasNames => !_layouts.IsEmpty;

    public JsonTypeInfo<ulong> SavedForm { get; }

    public SlotNames() => SavedForm =
        (JsonTypeInfo<ulong>)new JsonSerializerOptions { TypeInfoResolver = RuleForms.Default, Converters = { new Converter(this) } }.GetTypeInfo(typeof(ulong));

    public SlotLayout Get(EquipmentLayout layout)
    {
        if (_layouts.TryGetValue(layout, out SlotLayout? known))
        {
            return known;
        }
        lock (_lock)
        {
            return _layouts.GetOrAdd(layout, static (made, names) => new SlotLayout(made, [.. made.Slots.Keys.Select(names.Add)]), this);
        }
    }

    public int? Find(string name)
    {
        lock (_lock)
        {
            return _numbers.TryGetValue(name, out int number) ? number : null;
        }
    }

    public IReadOnlyList<string> NamesOf(SlotSet slots)
    {
        if (_asked.TryGetValue(slots, out IReadOnlyList<string>? known))
        {
            return known;
        }
        lock (_lock)
        {
            IReadOnlyList<string> names = Array.AsReadOnly<string>([.. Enumerable.Range(0, Most).Where(slots.Contains).Select(number => number < _names.Count ? _names[number] : Text(number))]);
            // A slot without a name can still get one.
            if (BitOperations.Log2(slots.Bits) < _names.Count)
            {
                _asked[slots] = names;
            }
            return names;
        }
    }

    // The slots of a save whose layout is gone or has changed keep a number until the load takes the item off.
    private SlotSet Read(IReadOnlyList<string> names)
    {
        lock (_lock)
        {
            return SlotSet.Of([.. names.Select(name => !HasNames && int.TryParse(name, out int number) ? number : Add(name))]);
        }
    }

    private int Add(string name)
    {
        if (_numbers.TryGetValue(name, out int known))
        {
            return known;
        }
        if (_names.Count == Most)
        {
            throw new InvalidDataException($"The game and the save have more than {Most} names of slots together.");
        }
        _names.Add(name);
        return _numbers[name] = _names.Count - 1;
    }

    private static string Text(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private sealed class Converter(SlotNames names) : JsonConverter<ulong>
    {
        private readonly SlotNames _names = names;

        public override ulong Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            List<string> found = [];
            if (reader.TokenType != JsonTokenType.StartArray)
            {
                throw new JsonException("Slots are a list of names.");
            }
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                found.Add(reader.GetString() ?? throw new JsonException("A slot has a name."));
            }
            return found.Count == 0 ? 0 : _names.Read(found).Bits;
        }

        public override void Write(Utf8JsonWriter writer, ulong value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            if (value != 0)
            {
                foreach (string name in _names.NamesOf(new SlotSet(value)))
                {
                    writer.WriteStringValue(name);
                }
            }
            writer.WriteEndArray();
        }
    }
}
