// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Abilities;

namespace Ore.Simulation.Items;

/// <summary>What an item does when somebody uses it, with <see cref="Abilities.Abilities.UseItem"/>. They need not know the ability. It is used by pieces, with
/// <see cref="Uses"/>, or by amount, with <see cref="Holds"/>.</summary>
public sealed record ItemUse
{
    /// <summary>The ability that is used with it.</summary>
    public required DefinitionReference<AbilityDefinition> Ability { get; init; }

    /// <summary>How often one can be used. A use is taken when the ability is paid for.</summary>
    public int Uses { get; init; } = 1;

    /// <summary>How much is in one, such as 100 points of life. The formulas of the ability read what is on offer as <c>item.offered</c>, and only the share that
    /// was of use is taken.</summary>
    public double? Holds { get; init; }

    /// <summary>For how many of a pile one use can reach, with <see cref="Holds"/>. Content writes a number or <c>all</c>.</summary>
    [JsonConverter(typeof(NumberOrAllJsonConverter))]
    public int Most { get; init; } = 1;

    /// <summary>Whether it is still there when it is empty, such as a wand that is charged again. Such an item does not stack.</summary>
    public bool Stays { get; init; }

    /// <summary>What it holds, with <see cref="Holds"/>, such as <c>healing</c>. One can be poured into another of the same name, see <see cref="PourItem"/>.</summary>
    public DefinitionId? Pours { get; init; }

    /// <summary>What is in a full one, as <see cref="WorldView.GetLeft"/> counts it.</summary>
    public double Capacity => Holds ?? Uses;
}

/// <summary>Reads a whole number, or <c>all</c> as the largest one.</summary>
public sealed class NumberOrAllJsonConverter : JsonConverter<int>
{
    private const string All = "all";

    /// <inheritdoc/>
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String
            ? reader.ValueTextEquals(All) ? int.MaxValue : throw new JsonException($"It is a whole number or '{All}'.")
            : reader.GetInt32();

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        if (value == int.MaxValue)
        {
            writer.WriteStringValue(All);
        }
        else
        {
            writer.WriteNumberValue(value);
        }
    }
}
