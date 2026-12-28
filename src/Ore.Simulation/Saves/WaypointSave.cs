// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Saves;

/// <summary>A save at a waypoint: what lasts of a world and of the party, and where the party arrives. Neither record names anything of the other.</summary>
/// <remarks>Nothing changes it, so another thread can write it while the world goes on.</remarks>
/// <param name="World">The world without the party.</param>
/// <param name="Party">The party.</param>
/// <param name="Arrival">Where the party arrives, for <see cref="Regions.Journeys.Bring(IReadOnlyList{State.EntityId}, DefinitionId)"/>.</param>
public sealed record WaypointSave(WorldRecord World, PartyRecord Party, DefinitionId Arrival)
{
    /// <summary>The version of the engine that took it.</summary>
    public string Engine { get; private init; } = typeof(WaypointSave).Assembly.GetName().Version!.ToString(3);

    /// <summary>Why a save cannot be taken now, or null if it can, as <see cref="WorldRecord.Check"/> says.</summary>
    public static Refusal? Check(World world, Party party)
    {
        ArgumentNullException.ThrowIfNull(party);
        return WorldRecord.Check(world, party.Everybody);
    }

    /// <summary>Takes a save of a world, which goes on as it is. When to call it is as for <see cref="WorldRecord.Take"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="definitions">What the party was made from.</param>
    /// <param name="party">Who is of the party, such as <see cref="Party.Of"/> the character of the player.</param>
    /// <param name="arrival">Where they arrive after a load.</param>
    /// <exception cref="ArgumentException">One of the party is gone, or was not made from a definition of the content.</exception>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step, something that was asked for has not landed, or events wait.</exception>
    public static WaypointSave Take(World world, EntityDefinitions definitions, Party party, DefinitionId arrival)
    {
        ArgumentNullException.ThrowIfNull(party);
        return new(WorldRecord.Take(world, party.Everybody), PartyRecord.Take(world, definitions, party), arrival);
    }

    /// <summary>Writes it as JSON in UTF-8, also on another thread.</summary>
    public byte[] ToJson() => SaveText.Write(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("engine", Engine);
        writer.WriteString("arrival", Arrival.Value);
        writer.WritePropertyName("party");
        Party.Write(writer);
        writer.WritePropertyName("world");
        World.Write(writer);
        writer.WriteEndObject();
    });

    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <exception cref="InvalidDataException">It is no save.</exception>
    public static WaypointSave FromJson(ReadOnlySpan<byte> json) => SaveText.Read(json, "save", static save =>
        new WaypointSave(WorldRecord.Read(save.GetProperty("world")), PartyRecord.Read(save.GetProperty("party")), new(ReadText(save, "arrival"))) { Engine = ReadText(save, "engine") });

    private static string ReadText(JsonElement save, string name) => save.GetProperty(name).GetString() ?? throw new JsonException($"'{name}' is null.");
}
