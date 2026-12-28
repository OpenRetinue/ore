// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>What one simulation keeps of one <see cref="StateKind"/>.</summary>
internal interface IStateStore
{
    /// <summary>The entities that have the state.</summary>
    EntitySet Entities { get; }

    /// <summary>Takes the state from an entity, and returns false when it had none.</summary>
    bool Remove(EntityId entity);

    /// <summary>Whether two entities have the same of it, or both have none.</summary>
    bool AreAlike(EntityId one, EntityId other);

    /// <summary>Gives an entity what another one has of it, which has some.</summary>
    void Repeat(EntityId from, EntityId to);

    /// <inheritdoc cref="DictionaryGrowth.GrowAhead"/>
    bool GrowAhead() => false;

    IStateCopy CreateCopy();

    /// <summary>Adds the state of some entities to a copy that this kind of store created. Those without it are left
    /// out.</summary>
    void CopyTo(IStateCopy copy, ReadOnlySpan<EntityId> entities);

    /// <summary>Adds saved state.</summary>
    /// <exception cref="InvalidDataException">The saved state contradicts itself.</exception>
    void Read(StateReader reader);
}
