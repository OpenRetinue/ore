// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>Asks for experience in an attribute that <see cref="AttributeDefinition.Grows"/>, through <see cref="GameAttributes.Gain"/>. Rules contribute to the
/// amount through <see cref="IContribute{TQuestion}"/>.</summary>
/// <param name="Who">Who gains it.</param>
/// <param name="Attribute">The attribute.</param>
/// <param name="Amount">How much, before <see cref="AttributeGrowth.Rate"/> and what rules contribute.</param>
public readonly record struct GainExperience(EntityId Who, AttributeDefinition Attribute, double Amount)
{
    /// <summary>Whom or what it is gained from, such as a foe, if anybody.</summary>
    public EntityId Source { get; init; }

    /// <summary>Whether nobody should celebrate it, such as for somebody who catches up as they join. The events say so.</summary>
    public bool IsQuiet { get; init; }
}

/// <summary>What somebody gains.</summary>
/// <param name="Asked">What was asked for.</param>
/// <param name="Amount">How much it is. After the last level there is nothing to gain.</param>
public readonly record struct ExperienceGain(GainExperience Asked, double Amount)
{
    /// <summary>The own level before. The levels follow from the rest once every rule was asked.</summary>
    public int Before { get; internal init; }

    /// <summary>The own level after. It is that of <see cref="Before"/> if no new one is reached.</summary>
    public int After { get; internal init; }
}

/// <summary>Somebody has gained experience.</summary>
public readonly record struct ExperienceGained(EntityId Who, DefinitionId Attribute, double Amount, EntityId Source, bool IsQuiet);

/// <summary>Somebody has reached a higher level of their own. It is told once, also for several levels.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Attribute">The attribute.</param>
/// <param name="Before">The level before.</param>
/// <param name="After">The level now.</param>
/// <param name="IsQuiet">Whether nobody should celebrate it.</param>
public readonly record struct LevelReached(EntityId Who, DefinitionId Attribute, int Before, int After, bool IsQuiet);
