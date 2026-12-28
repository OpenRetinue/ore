// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Regions;

namespace Ore.Simulation.Things;

/// <summary>Something that a level has from the start, such as a gate or the place of a trap. Content names it by its id, which no other
/// thing of the game has, in any level.</summary>
public sealed record PlacedThing : IDefinition
{
    /// <param name="id">The id, which is also the <see cref="Rules.NewEntity.Name"/> of its entity.</param>
    /// <param name="at">Where it stands or lies, or where the place of its volume is.</param>
    /// <param name="what">What it is. Either this or <paramref name="volume"/> is given.</param>
    /// <param name="volume">Its volume, for a place that nothing else is made from.</param>
    /// <param name="facing">How it faces there, as in <see cref="Movement.Turning"/>.</param>
    /// <param name="rules">Its rules. They are added to those of <paramref name="what"/>, changed or removed, as in a definition that inherits.</param>
    /// <param name="piece">The piece it belongs to, which wakes it. Without, it is the piece that holds <paramref name="at"/>. Name it where
    /// floors overlap.</param>
    /// <param name="respawnChance">How likely a world of regions makes it again once it has died, was used up or was removed, from 0, never, to 1, always. It is drawn once
    /// each time, when nobody is near, and it is there when somebody comes near again. Content writes <c>respawns</c>.</param>
    /// <param name="resetsOnLoad">Whether it is as the level has it after the load of a save at a waypoint.</param>
    /// <param name="amount">How many of an item lie there, as one pile.</param>
    /// <exception cref="ArgumentException">There is neither, or both, or the chance is not from 0 to 1.</exception>
    public PlacedThing(
        DefinitionId id, Vector3 at, DefinitionReference<EntityDefinition>? what = null, EntityVolume? volume = null, float facing = 0,
        JsonElement? rules = null, DefinitionReference<Piece>? piece = null, float respawnChance = 0, bool resetsOnLoad = false, int amount = 1)
    {
        if (what is null == volume is null)
        {
            throw new ArgumentException("It needs either 'what' or a 'volume'.", nameof(what));
        }
        if (respawnChance is not (>= 0 and <= 1))
        {
            throw new ArgumentException("The chance of 'respawns' is from 0 to 1.", nameof(respawnChance));
        }
        (Id, At, What, Volume, Facing, Rules, Piece, RespawnChance, ResetsOnLoad, Amount) = (id, at, what, volume, facing, rules, piece, respawnChance, resetsOnLoad, amount);
    }

    /// <summary>The id, which is also the name of its entity in the world.</summary>
    public DefinitionId Id { get; }

    /// <summary>Where it stands or lies, or where the place of its volume is, in world coordinates.</summary>
    public Vector3 At { get; }

    /// <summary>What it is, or null if it is only a <see cref="Volume"/>.</summary>
    public DefinitionReference<EntityDefinition>? What { get; }

    /// <summary>Its volume, for a place that nothing else is made from, or null.</summary>
    public EntityVolume? Volume { get; }

    /// <summary>How it faces there, in radians as in <see cref="Movement.Turning"/>.</summary>
    public float Facing { get; }

    /// <summary>The piece it belongs to, which wakes it, or null for the one that holds <see cref="At"/>.</summary>
    public DefinitionReference<Piece>? Piece { get; }

    /// <summary>How likely a world of regions makes it again after it was gone, when somebody comes near after nobody was. If the draw fails, it is gone for good.</summary>
    [JsonPropertyName("respawns")]
    [JsonConverter(typeof(RespawnChanceJsonConverter))]
    public float RespawnChance { get; }

    /// <summary>Whether it can be made again at all.</summary>
    [JsonIgnore]
    public bool Respawns => RespawnChance > 0;

    /// <summary>Whether a save at a waypoint takes nothing down of it, so that the load makes it as the level has it, such as a trap that is to go off again. Within one world nothing is
    /// different for it, and a full save keeps it as it is.</summary>
    public bool ResetsOnLoad { get; }

    /// <summary>How many of an item lie there, as one pile.</summary>
    public int Amount { get; }

    /// <summary>What was written. <see cref="Levels.Create"/> lays it over the rules of <see cref="What"/>, if there is one.</summary>
    public JsonElement? Rules { get; }

    /// <summary>Whether it is a volume, also by what it is made from. This is known once the content is loaded.</summary>
    public bool IsVolume => Volume is not null || What!.Definition.Volume is not null;
}

/// <summary>Reads the chance to respawn, for which content writes <c>true</c>, <c>false</c> or <c>{ "chance": 0.2 }</c>.</summary>
public sealed class RespawnChanceJsonConverter : JsonConverter<float>
{
    private const string Chance = "chance";

    /// <inheritdoc/>
    public override float Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.True or JsonTokenType.False)
        {
            return reader.GetBoolean() ? 1 : 0;
        }
        using JsonDocument written = JsonDocument.ParseValue(ref reader);
        return written.RootElement is { ValueKind: JsonValueKind.Object } members
            && members.EnumerateObject().All(static member => member.NameEquals(Chance))
            && members.TryGetProperty(Chance, out JsonElement chance)
            && chance.ValueKind == JsonValueKind.Number && chance.TryGetSingle(out float value) && value is > 0 and <= 1
            ? value
            : throw new JsonException($"'respawns' is true, false or {{ \"{Chance}\": 0.2 }} with a number above 0 and at most 1.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
    {
        if (value is 0 or 1)
        {
            writer.WriteBooleanValue(value == 1);
            return;
        }
        writer.WriteStartObject();
        writer.WriteNumber(Chance, value);
        writer.WriteEndObject();
    }
}
