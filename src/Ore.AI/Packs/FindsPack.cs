// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;

namespace Ore.AI.Packs;

/// <summary>Whoever has it and is in no group looks about for others to form a pack with. Content calls it <c>ai:finds-pack</c>.</summary>
/// <remarks>They join the nearest pack that is made from the same definition and has room, or make one with somebody who is alone and looks for the same. Nobody joins an enemy, or whom
/// they do not have in plain view. Two packs that meet stay two.</remarks>
/// <param name="What">The definition of the group that a pack is made from.</param>
/// <param name="Within">How near the others have to be, in metres.</param>
/// <param name="Most">How many belong to a pack at most. The dead do not count.</param>
public sealed record FindsPack(DefinitionReference<EntityDefinition> What, float Within, int Most) : RuleParameters
{
    /// <summary>What has to hold for somebody to belong with the owner, asked of them without a role, or null for anybody. That of the other has to hold for the owner too.</summary>
    public Condition? With { get; init; }

    /// <summary>What has to hold for the owner to lead, asked of them without a role. They take the lead if it does not hold for whoever leads. Null for whoever came first.</summary>
    public Condition? Leads { get; init; }

    /// <summary>How often the owner looks about while they are alone, in seconds.</summary>
    public float Every { get; init; } = 1;

    /// <summary>The seconds until the first look after the rule was attached, or null for a random time within <see cref="Every"/>. With 0 it comes in the next step,
    /// or soon after if many look then. The look after it falls at random within <see cref="Every"/>, so that those who were made together do not go on in one step.</summary>
    public float? FirstAfter { get; init; }

    /// <summary>How long the owner stays alone after they have left a group, in seconds.</summary>
    public float RejoinsAfter { get; init; } = 5;
}
