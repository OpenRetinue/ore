// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Abilities;

/// <summary>Whoever gave the rule steps in for its owner, or for whoever wears it: they take the shots and the blows that would strike them. It ends when that one is removed.
/// Content calls it <c>abilities:guarded</c>.</summary>
/// <remarks>A game with a guard of another kind answers <see cref="Combat.IIntercept"/> with a rule of its own.</remarks>
/// <param name="Distance">How far the guard may be, in metres from one body to the other.</param>
public sealed record Guarded(float Distance) : RuleParameters
{
    /// <summary>How likely it is, where 1 is always. It reads the guard without a role, the attacker as <c>source</c> and whoever is guarded as <c>target</c>. If it names the
    /// attacker, it is 0 once they are gone.</summary>
    public Formula Chance { get; init; } = Formula.FromNumber(1);

    /// <summary>How wide it opens to the front of the guard, in degrees. It goes by where the shot or the attacker comes from.</summary>
    public float Angle { get; init; } = 360;

    /// <summary>The marks of which the ability of an attack needs one, or none for all attacks.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>The marks with which the ability of an attack is left out.</summary>
    public IReadOnlyList<DefinitionId> ExceptMarks { get; init; } = [];

    /// <summary>Whose attacks, as seen by the guard, with the names of <see cref="AbilityArea.Counts"/>. Those of nobody, or of somebody who is gone, count always.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> Counts { get; init; } = ["enemy"];

    /// <summary>After how many attacks the rule ends, or null for never.</summary>
    public int? Times { get; init; }

    /// <summary>What each attack costs the guard, by the names of <see cref="AbilityOptions.Amounts"/>. Whoever cannot pay all of it does not step in.</summary>
    public IReadOnlyDictionary<string, float> Costs { get; init; } = new Dictionary<string, float>();
}

/// <param name="Taken">How many attacks the guard has taken.</param>
internal readonly record struct GuardedState(int Taken);
