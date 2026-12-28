// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Lets a volume do something to everybody inside again and again, such as a fire that burns or a spring that heals. Content calls it
/// <c>things:affects</c>.</summary>
/// <remarks>Its turns are counted from when it began, so whoever walks out and in again gains nothing by it, and whoever comes in between two turns
/// waits for the next. While the volume is off nobody is inside. While it sleeps or is away nothing happens, and it makes up for nothing. Those inside
/// who are away are left out.</remarks>
public sealed record Affects : RuleParameters
{
    /// <summary>What is done for each of them, who is the <see cref="Target"/>. Harm and healing count for whoever made the volume, unless it names somebody.</summary>
    public required IReadOnlyList<GameAction> Do { get; init; }

    /// <summary>The seconds from one turn to the next, and before the first, or null for the turns of the <see cref="Cycle"/> of the same thing.</summary>
    public float? Every { get; init; }

    /// <summary>The positions of the <see cref="Mechanism"/> in which it acts, or null for all of them, also without a mechanism.</summary>
    public IReadOnlyList<string>? In { get; init; }

    /// <summary>Whom it reaches, as seen by whoever made it, with the names of <see cref="Abilities.AbilityArea.Counts"/>, or null for anybody. Once the maker is
    /// gone everybody is only <c>anybody</c>.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string>? Counts { get; init; }

    /// <summary>The role of the volume.</summary>
    public const string Volume = "volume";

    /// <summary>The role of the one inside for whom something is done.</summary>
    public const string Target = Abilities.AbilityPlan.Target;

    /// <summary>The role of whoever made the volume, such as with an ability, while they are there.</summary>
    public const string Maker = "maker";
}
