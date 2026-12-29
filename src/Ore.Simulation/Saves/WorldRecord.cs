// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Saves;

/// <summary>
/// What lasts of a world, from which a new one goes on: its time and random numbers, the states and rules of the world itself that last, and what mechanisms add with
/// <see cref="RuleSchemaBuilder.AddToSave"/>, such as the changes of the levels. It holds names and no entities. Whoever goes from world to world, such as the party, is
/// not in it.
/// </summary>
/// <remarks>Nothing changes it, so another thread can write it while the world goes on.</remarks>
public sealed class WorldRecord
{
    private static readonly Refusal Unsettled = new("something that was asked for or told still waits") { Kind = new("ore:unsettled") };

    private readonly WorldState _clock;
    private readonly EntityRecord? _world;
    private readonly IReadOnlyDictionary<string, SavedPart> _parts;

    private WorldRecord(WorldState clock, EntityRecord? world, IReadOnlyDictionary<string, SavedPart> parts) => (_clock, _world, _parts) = (clock, world, parts);

    /// <summary>How many ticks had passed.</summary>
    public long Tick => _clock.Tick;

    /// <summary>How many ticks a second had in the world of the save, which gives <see cref="Tick"/> as a time.</summary>
    public int TicksPerSecond => _clock.TicksPerSecond;

    /// <summary>Why a save of a world cannot be taken now, or null if it can: what the checks of <see cref="RuleSchemaBuilder.AddSaveCheck"/> say, or else that something waits, which
    /// <see cref="World.TrySettle"/> mends.</summary>
    /// <param name="world">The world, between steps.</param>
    /// <param name="party">Whom the save keeps apart from the world.</param>
    public static Refusal? Check(World world, IReadOnlyList<EntityId> party)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        SaveScope scope = new(world.View, party);
        return world.Schema.SaveChecks.Select(check => check(scope)).FirstOrDefault(static why => why is not null) ?? (world.IsSettled ? null : Unsettled);
    }

    /// <summary>Takes down what lasts of a world, which goes on as it is. Call it between steps, after <see cref="World.TrySettle"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="party">Whom the save keeps apart from the world. A level that places one of them does not make them again.</param>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step, something that was asked for has not landed, or events wait.</exception>
    public static WorldRecord Take(World world, IReadOnlyList<EntityId> party)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        world.ThrowIfAnythingWaits();
        if (world.Events.HasWaiting)
        {
            throw new InvalidOperationException("Events of the last step wait, and what listens to them would be behind in the save. Deliver them first.");
        }
        SaveScope scope = new(world.View, party) { Resets = world.Schema.FactResets };
        Dictionary<string, SavedPart> parts = new(StringComparer.Ordinal);
        foreach (SavePart part in world.Schema.SaveParts)
        {
            if (part.Take(scope) is { } saved)
            {
                parts.Add(part.Name, saved);
            }
        }
        EntityRecord? record = world.View.TakeRecord(world.Entity, new NewEntity());
        return new(world.State, scope.Resets?.LeaveOut(record) ?? record, parts);
    }

    /// <summary>Makes a new world that goes on from here, with the levels and the party still to come, as for a new game.</summary>
    /// <param name="schema">The rules it can have.</param>
    /// <param name="logger">Gets what goes wrong in the rules.</param>
    /// <param name="navigator">As for a new world.</param>
    /// <param name="avoidance">As for a new world.</param>
    /// <param name="physics">As for a new world.</param>
    /// <param name="seed">What its random numbers start from, or null to go on with those of the save, so that what is loaded twice has the same luck.</param>
    /// <exception cref="InvalidDataException">The save cannot be loaded, such as since a mechanism cannot read what it has of it.</exception>
    public World CreateWorld(
        RuleSchema schema, ILogger<World>? logger = null, INavigator? navigator = null, IAvoidance? avoidance = null, WorldPhysics? physics = null, ulong? seed = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        try
        {
            return Create(schema, logger, navigator, avoidance, physics, seed);
        }
        catch (Exception error) when (error is not InvalidDataException)
        {
            throw SaveText.NotLoaded(error);
        }
    }

    private World Create(RuleSchema schema, ILogger<World>? logger, INavigator? navigator, IAvoidance? avoidance, WorldPhysics? physics, ulong? seed)
    {
        WorldState clock = _clock with { Random = seed is { } from ? new RandomNumbers(from).State : _clock.Random, NextOrder = 0 };
        World world = new(schema, clock, logger, navigator, avoidance, physics);
        if (_world is not null)
        {
            world.GoOnFrom(_world);
        }
        foreach (SavePart part in schema.SaveParts)
        {
            if (_parts.TryGetValue(part.Name, out SavedPart? saved))
            {
                part.Give(world, saved);
            }
        }
        // Without this the clocks of its rules would stand still for a step.
        world.Land();
        return world;
    }

    /// <summary>Writes it as JSON in UTF-8, also on another thread.</summary>
    public byte[] ToJson() => SaveText.Write(Write);

    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <exception cref="InvalidDataException">It is no record of a world.</exception>
    public static WorldRecord FromJson(ReadOnlySpan<byte> json) => SaveText.Read(json, "record of a world", Read);

    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WritePropertyName("clock");
        JsonSerializer.Serialize(writer, _clock, RuleForms.Default.WorldState);
        if (_world is not null)
        {
            writer.WritePropertyName("world");
            JsonSerializer.Serialize(writer, _world, RecordForms.Entity);
        }
        writer.WriteStartObject("parts");
        foreach ((string name, SavedPart part) in _parts)
        {
            writer.WritePropertyName(name);
            part.Write(writer);
        }
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    internal static WorldRecord Read(JsonElement json)
    {
        WorldState clock = json.GetProperty("clock").Deserialize(RuleForms.Default.WorldState);
        if (clock.TicksPerSecond <= 0 || clock.Tick < 0)
        {
            throw new JsonException("Its time cannot be one.");
        }
        return new(
            clock,
            json.TryGetProperty("world", out JsonElement world) ? world.Deserialize(RecordForms.Entity) : null,
            json.GetProperty("parts").EnumerateObject().ToDictionary(static part => part.Name, static SavedPart (part) => new SavedText(part.Value), StringComparer.Ordinal));
    }
}
