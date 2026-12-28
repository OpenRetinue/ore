// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>Leaves the facts with <see cref="FactDefinition.ResetsOnLoad"/> out of what a save at a waypoint has. It changes nothing, so another thread can use it.</summary>
public sealed class FactResets
{
    private readonly ListKind<FactEntry> _facts;
    private readonly FactNames _names;

    // Whose entries hold records of others.
    private readonly StateKind[] _withRecords;

    internal FactResets(ListKind<FactEntry> facts, FactNames names, StateSchema states) =>
        (_facts, _names, _withRecords) = (facts, names, [.. states.Lasting.Where(static kind => kind.HasResets)]);

    /// <summary>A record without the values of these facts, also of all that it holds.</summary>
    public ThingRecord LeaveOut(ThingRecord thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return thing with
        {
            Record = LeaveOut(thing.Record),
            Holds = thing.Holds is { } holds ? [.. holds.Select(held => (HeldRecord)LeaveOut(held))] : null,
        };
    }

    internal EntityRecord? LeaveOut(EntityRecord? record)
    {
        Dictionary<string, RecordedValue>? states = null;
        if (record?.States.TryGetValue(_facts.Name, out RecordedValue? facts) == true)
        {
            states = new(record.States, StringComparer.Ordinal) { [_facts.Name] = new(() => WriteOthers(facts), _facts.Version) };
        }
        foreach (StateKind kind in _withRecords)
        {
            if (record?.States.TryGetValue(kind.Name, out RecordedValue? kept) == true)
            {
                (states ??= new(record.States, StringComparer.Ordinal))[kind.Name] = new(() => kind.WithoutResets(kept.Value, kept.Version, this), kind.Version);
            }
        }
        return states is null ? record : record! with { States = states };
    }

    private JsonElement WriteOthers(RecordedValue facts)
    {
        var values = (ListKind<FactEntry>.Values)_facts.Read(facts.Value, facts.Version);
        return _facts.WriteLater([.. values.Are.Where(entry => _names.FactOf(entry.Name)?.ResetsOnLoad != true)])();
    }
}
