// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>A shield with a life of its own: it takes the harm of its owner, or of whoever wears it, until it is used up. Content calls it <c>ore:absorbs</c>, which
/// <see cref="CombatRules.AddLifeEffects"/> adds.</summary>
/// <remarks>It takes what armour and resistance have left. Several are used up in the order in which they came, and <see cref="WorldView.GetShield"/> tells what is left
/// of all.</remarks>
/// <param name="Amount">How much it takes in all. It is worked out once, when somebody gets it, and reads them without a role and whoever gave it as <c>source</c>.</param>
public sealed record Absorbs(Formula Amount) : RuleParameters, INamesHarmKind
{
    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];

    /// <summary>The only kind of harm that it takes, with those that belong to it, or null for all.</summary>
    public DefinitionId? Kind { get; init; }

    /// <summary>The share of the harm that it takes, above 0 and up to 1. The rest is for the owner.</summary>
    public double Share { get; init; } = 1;
}

/// <summary>A shield of <see cref="Absorbs"/> is used up. It is not told of one that ends for another reason, such as its time.</summary>
/// <param name="Who">Whom it shielded.</param>
/// <param name="Source">Who gave it, or the default for nobody. They may be gone.</param>
/// <param name="Rule">The rule, which ends with this.</param>
public readonly record struct ShieldBroken(EntityId Who, EntityId Source, EntityId Rule);

/// <summary>What the shields of somebody still take, see <see cref="WorldView.GetShield"/>.</summary>
/// <param name="Left">How much they still take.</param>
/// <param name="Whole">How much those that are left took when they were whole.</param>
public readonly record struct ShieldLeft(double Left, double Whole);

/// <param name="Left">How much it still takes.</param>
/// <param name="Whole">How much it took at first.</param>
internal readonly record struct AbsorbsState(double Left, double Whole);
