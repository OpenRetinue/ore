// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Abilities;

/// <summary>What stays after an ability: an entity, such as an aura or a creature, or a rule. Whichever of its ends comes first ends it.</summary>
public sealed record AbilityLeaves
{
    /// <summary>What it creates, at the target or the point.</summary>
    public DefinitionReference<EntityDefinition>? Create { get; init; }

    /// <summary>How far from the target or the point somebody with a body may come to stand if the place is taken, in metres. Null for
    /// <see cref="EntityOptions.SpawnWithin"/>. If there is no room, the use is refused before it begins.</summary>
    public float? Within { get; init; }

    /// <summary>How far off the target or the point it comes, and in which direction, or null for just there. <see cref="Within"/> then counts from the place that is found.</summary>
    public AbilityPlacement? Placement { get; init; }

    /// <summary>Who carries a volume that it creates: <c>user</c> or <c>target</c>, or null to leave it where it is.</summary>
    public string? CarriedBy { get; init; }

    /// <summary>The rule that it attaches, instead of <see cref="Create"/>.</summary>
    public RuleParameters? Attach { get; init; }

    /// <summary>Who gets the rule: <c>user</c> or <c>target</c>.</summary>
    public string To { get; init; } = AbilityPlan.User;

    /// <summary>With whom it ends: <c>user</c> or <c>target</c> when they die, and the user also when they leave the world, or <c>action</c>
    /// with <see cref="AbilityDefinition.Lasts"/>. An empty list says that it has no end.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string>? Until { get; init; }

    /// <summary>How many seconds after the effect it comes, or null for at once. It counts for <see cref="Limit"/> from the effect on.</summary>
    public Formula? After { get; init; }

    /// <summary>After how many seconds it ends, from when it came.</summary>
    public Formula? Seconds { get; init; }

    /// <summary>How many the user can have out at once. It cannot read the target.</summary>
    public Formula? Limit { get; init; }

    /// <summary>What another use does once the user has as many out as <see cref="Limit"/> allows.</summary>
    public AbilityAtLimit AtLimit { get; init; }

    /// <summary>Whether a second use ends it, without a cost.</summary>
    public bool IsToggle { get; init; }
}

/// <summary>What becomes of a use beyond the limit.</summary>
public enum AbilityAtLimit
{
    /// <summary>Another use is refused.</summary>
    Refuses,

    /// <summary>The oldest ends at the effect.</summary>
    ReplacesOldest,
}
