// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What <see cref="Abilities.CheckInOrder"/> looks at.</summary>
internal readonly record struct AbilityUseToCheck(WorldView World, EntityId User, AbilityDefinition Ability, AbilityTarget? Target)
{
    /// <summary>The item that is used for it, or the default.</summary>
    public EntityId Item { get; init; }

    /// <summary>The harm that a reaction answers, or null.</summary>
    public AnsweredHarm? Harm { get; init; }

    /// <summary>The rule that would order it, whose own holds do not count, or the default.</summary>
    public EntityId By { get; init; }

    /// <summary>Whether the range has a little to spare, as at the effect and for whoever takes no step.</summary>
    public bool HasSpareRange { get; init; }

    /// <summary>The first blow of the swing that was drawn, or null before that.</summary>
    public BlowOfUse? Blow { get; init; }

    /// <summary>The weighing that keeps answers which are the same for each target, or null.</summary>
    public AbilityWeighing? Weighing { get; init; }
}
