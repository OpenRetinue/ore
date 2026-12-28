// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.State;

/// <summary>
/// The name of an entity: an actor, an item or a placed object. A simulation never issues the same one twice, also after
/// it was saved and loaded. The default value names nothing.
/// </summary>
[JsonConverter(typeof(EntityIdJsonConverter))]
public readonly record struct EntityId : IOnlyInPlay
{
    internal EntityId(ulong value) => Value = value;

    internal EntityId(int slot, uint serial)
        : this(((ulong)serial << 32) | (uint)slot)
    {
    }

    internal ulong Value { get; }

    /// <summary>Where the entity is kept. A later entity can have the same slot.</summary>
    internal int Slot => (int)(uint)Value;

    /// <summary>How many entities had been issued with this one. It is never 0 for an entity.</summary>
    internal uint Serial => (uint)(Value >> 32);

    /// <summary>Whether the simulation created this one before another, such as to let one of two go first in the same way for both.</summary>
    public bool WasCreatedBefore(EntityId other) => Serial < other.Serial;

    /// <summary>The serial, which no two entities share.</summary>
    public override int GetHashCode() => (int)Serial;

    /// <summary>The slot and the serial, for a log or a debugger.</summary>
    public override string ToString() => $"{Slot}:{Serial}";
}
