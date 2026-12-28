// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Growth;

/// <summary>Lets those who learn earn experience from foes that have a <see cref="EntityDefinition.Worth"/>. A game attaches it to its world.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>Whoever harms a foe trains what the ability or the weapon names, with as large a share of its worth as the share of full life that it lost.</item>
/// <item>Whoever is harmed by a foe trains what their armour names, with as large a share of its worth as the share of full life that they lost. Several
/// pieces split it.</item>
/// <item>Whoever heals trains what the ability names, with what the harm that is healed was worth.</item>
/// <item>When a foe dies, those who have harmed it get its worth for <see cref="EarningOptions.ForKills"/>, by their harm. A group splits its part among its
/// members who learn, live and are near. Harm by somebody who does not learn, and has nobody in their group who does, is left out.</item>
/// </list>
/// What a summoned creature does counts for whoever has summoned it, and it is worth nothing itself. Each foe gives its worth at most once in each of these
/// ways, so healing it brings nothing.
/// </remarks>
public sealed record EarnExperience : RuleParameters;

/// <summary>What a game brings for <see cref="EarnExperience"/>.</summary>
public sealed record EarningOptions
{
    /// <summary>The life by whose loss harm and healing are measured, and which says who is dead.</summary>
    public required Life Life { get; init; }

    /// <summary>The abilities, which name what their use trains.</summary>
    public required Abilities.Abilities Abilities { get; init; }

    /// <summary>The definitions, which say what a foe is worth, and what a weapon and armour train.</summary>
    public required EntityDefinitions Entities { get; init; }

    /// <summary>The id of the attribute that rises by kills, or null for none.</summary>
    public string? ForKills { get; init; } = "level";

    /// <summary>How far from a dead foe somebody gets a part of its worth, in metres.</summary>
    public float ShareWithin { get; init; } = 40;
}
