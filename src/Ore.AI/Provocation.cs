// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.AI;

/// <summary>Something that makes somebody a threat to an observer.</summary>
/// <param name="Observer">Whose memory it goes into.</param>
/// <param name="Source">Who did it.</param>
/// <param name="Kind">What they did, such as <see cref="NoticedBy.Harm"/> or an id of the game for looting.</param>
/// <param name="Amount">How much of it, such as the life that was lost.</param>
public readonly record struct Provocation(EntityId Observer, EntityId Source, DefinitionId Kind, double Amount)
{
    /// <summary>Who was healed, for <see cref="NoticedBy.Healing"/>, or the default for what is done to nobody.</summary>
    public EntityId Healed { get; init; }

    /// <summary>Whether the observer only sees somebody healed with whom they are in no fight: nobody whom they attack, who was a threat to them or whom their
    /// brain would attack on sight.</summary>
    public bool IsOnlooker { get; init; }
}
