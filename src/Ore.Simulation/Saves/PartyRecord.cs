// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Parties;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Saves;

/// <summary>
/// What lasts of a party, with all that its members hold. It belongs to no world, so the party can go on in the one that was saved, begin a fresh one or go back to an older one.
/// </summary>
/// <remarks>Nothing changes it, so another thread can write it while the world goes on.</remarks>
public sealed class PartyRecord
{
    private PartyRecord(ThingRecord? group, IReadOnlyList<ThingRecord> members, int? leader, IReadOnlyList<ThingRecord> things) =>
        (Group, Members, Leader, Things) = (group, members, leader, things);

    /// <summary>The group with what it owns, such as gold, or null if there was none.</summary>
    public ThingRecord? Group { get; }

    /// <summary>The members, in their order.</summary>
    public IReadOnlyList<ThingRecord> Members { get; }

    /// <summary>Which of the members <see cref="SetLeader"/> had named, or null for nobody.</summary>
    public int? Leader { get; }

    /// <summary>What went along, as in <see cref="Party.Things"/>.</summary>
    public IReadOnlyList<ThingRecord> Things { get; }

    /// <summary>Takes down what lasts of a party, which goes on as it is. Call it between steps. A member without a name is warned of in the log, since nothing that names
    /// somebody, such as a trigger that waits, finds them after a load.</summary>
    /// <param name="world">The world.</param>
    /// <param name="definitions">What they were made from.</param>
    /// <param name="party">Who they are.</param>
    /// <exception cref="ArgumentException">One of them is gone, or was not made from a definition of the content.</exception>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step, or something that was asked for has not landed.</exception>
    public static PartyRecord Take(World world, EntityDefinitions definitions, Party party)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(party);
        world.ThrowIfAnythingWaits();
        foreach (EntityId member in party.Members)
        {
            if (!world.View.TryGetName(member, out _))
            {
                world.Warn($"{member} of the party has no name, so nothing in a save can speak of them, such as a trigger that waits to act on them.");
            }
        }
        FactResets? resets = world.Schema.FactResets;
        int leader = party.Group != default && world.View.TryGetTarget(party.Group, world.Schema.SetLeaderLink, out EntityId led) ? party.Members.ToList().IndexOf(led) : -1;
        return new(party.Group == default ? null : Record(party.Group), [.. party.Members.Select(Record)], leader < 0 ? null : leader, [.. party.Things.Select(Record)]);

        ThingRecord Record(EntityId who)
        {
            ThingRecord record = definitions.TakeRecord(world.View, who);
            return resets?.LeaveOut(record) ?? record;
        }
    }

    /// <summary>Asks for the party in a world, where it has no place yet. <see cref="Regions.Journeys.Bring(IReadOnlyList{EntityId}, DefinitionId)"/> takes the members to one. They belong to no
    /// level from then on, see <see cref="FreeFromLevels"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="definitions">What they are made from.</param>
    /// <param name="isAnotherWorld">Whether it is another world than the one that the party left, such as that of another difficulty. An older save of the same world is not. What they
    /// hold then has no name any more, so the levels of this world place their own. Members and <see cref="Things"/> keep theirs.</param>
    /// <returns>Who they are there, in the same order. They exist after the next step.</returns>
    /// <exception cref="InvalidDataException">The save cannot be loaded, such as since the content does not have something that they are or hold. Nothing was asked for.</exception>
    /// <exception cref="InvalidOperationException">Somebody in the world has the name of one of them, or it is in the middle of a step. Nothing was asked for.</exception>
    public Party CreateIn(World world, EntityDefinitions definitions, bool isAnotherWorld = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(definitions);
        ThingRecord[] all = [.. Group is null ? [] : (ReadOnlySpan<ThingRecord>)[Group], .. Members, .. Things];
        if (isAnotherWorld)
        {
            all = WithoutNamesOfHeld(all);
        }
        foreach (ThingRecord one in all.SelectMany(WithHeld))
        {
            if (definitions.Find(one.Definition) is null)
            {
                throw SaveText.NotLoaded(new KeyNotFoundException($"There is no entity definition '{one.Definition}'."));
            }
            if (one.Name is { } name && world.View.TryFind(name, out _))
            {
                throw new InvalidOperationException($"'{name}' is in the world already, so the party cannot come into it.");
            }
        }
        NewEntity[] made;
        try
        {
            made = [.. all.Select(one => definitions.Make(one))];
        }
        catch (Exception error)
        {
            throw SaveText.NotLoaded(error);
        }
        int first = Group is null ? 0 : 1;
        EntityId group = first == 0 ? default : world.Create(made[0]);
        EntityId[] members = [.. made.Skip(first).Take(Members.Count).Select(member => world.Create(Join(member, group)))];
        if (world.Schema.Operations.GetValueOrDefault(FreeFromLevelsOperation.Name) is FreeFromLevelsOperation free)
        {
            world.Request(free, new FreeFromLevels(world.Entity, [.. Members.Select(static member => member.Name).OfType<DefinitionId>()]));
        }
        if (Leader is { } leader)
        {
            world.SetLeader(new SetLeader(group, members[leader]));
        }
        return new(group, members) { Things = [.. made.Skip(first + Members.Count).Select(world.Create)] };
    }

    private static ThingRecord[] WithoutNamesOfHeld(ThingRecord[] all)
    {
        try
        {
            return [.. all.Select(static one => Roster.WithoutNamesInReserve(one.WithoutNamesOfHeld()))];
        }
        catch (JsonException error)
        {
            throw SaveText.NotLoaded(error);
        }
    }

    private static NewEntity Join(NewEntity member, EntityId group) => group == default ? member : member with { Rules = [.. member.Rules, new Member(group)] };

    private static IEnumerable<ThingRecord> WithHeld(ThingRecord thing) => (thing.Holds ?? []).SelectMany(WithHeld).Prepend(thing);

    /// <summary>Writes it as JSON in UTF-8, also on another thread.</summary>
    public byte[] ToJson() => SaveText.Write(Write);

    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <exception cref="InvalidDataException">It is no record of a party.</exception>
    public static PartyRecord FromJson(ReadOnlySpan<byte> json) => SaveText.Read(json, "record of a party", Read);

    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        if (Group is not null)
        {
            writer.WritePropertyName("group");
            JsonSerializer.Serialize(writer, Group, RecordForms.Thing);
        }
        WriteList("members", Members);
        if (Leader is { } leader)
        {
            writer.WriteNumber("leader", leader);
        }
        WriteList("things", Things);
        writer.WriteEndObject();

        void WriteList(string name, IReadOnlyList<ThingRecord> records)
        {
            writer.WriteStartArray(name);
            foreach (ThingRecord record in records)
            {
                JsonSerializer.Serialize(writer, record, RecordForms.Thing);
            }
            writer.WriteEndArray();
        }
    }

    internal static PartyRecord Read(JsonElement json)
    {
        ThingRecord[] members = ReadList("members");
        ThingRecord? group = json.TryGetProperty("group", out JsonElement one) ? ReadOne(one) : null;
        int? leader = json.TryGetProperty("leader", out JsonElement index) ? index.GetInt32() : null;
        if (leader is { } at && (group is null || at < 0 || at >= members.Length))
        {
            throw new JsonException("Its leader is no member.");
        }
        return new(group, members, leader, ReadList("things"));

        ThingRecord[] ReadList(string name) => [.. json.GetProperty(name).EnumerateArray().Select(ReadOne)];

        static ThingRecord ReadOne(JsonElement thing) => thing.Deserialize(RecordForms.Thing) ?? throw new JsonException("Something of it is null.");
    }
}
