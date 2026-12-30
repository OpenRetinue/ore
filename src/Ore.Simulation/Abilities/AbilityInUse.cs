// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What a body shows of an ability that somebody uses, whether it counts for the rules of the game or a scene has decided how it ends.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="WindUp">Seconds until the effect.</param>
/// <param name="Lasts">Seconds for which it goes on after that.</param>
/// <param name="Recovery">Seconds from there to the end.</param>
public abstract record AbilityInUse(DefinitionReference<AbilityDefinition> Ability, float WindUp, float Lasts, float Recovery) : RuleParameters
{
    /// <inheritdoc cref="AbilityStarted.Swing"/>
    public DefinitionId? Swing { get; init; }

    /// <summary>The blows of that swing, or none if it has only the one at the effect. Those after the first are left out whose weapon was not there as the use began.</summary>
    public IReadOnlyList<SwungBlow> Blows { get; init; } = [];
}
