// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>What a scene has decided of a blow.</summary>
/// <param name="Ability">The ability, or null for a prop.</param>
/// <param name="Target">Whom or what it is aimed at.</param>
/// <param name="Outcome">How it ends.</param>
internal sealed record StagedBlow(DefinitionReference<AbilityDefinition>? Ability, EntityId Target, StagedOutcome Outcome)
{
    // In metres.
    public const float UsualBy = 0.1f;

    /// <summary>How far beside the target it passes, in metres, or null if it does not miss.</summary>
    public float? PassesBy { get; init; }

    /// <summary>How far before the target it ends, in metres, such as at a shield of light that they hold up.</summary>
    public float StopsBefore { get; init; }

    /// <summary>What it takes from the target, or null for nothing.</summary>
    public float? Harm { get; init; }
}
