// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Abilities;

namespace Ore.Simulation.Combat;

/// <summary>What a blow with a weapon does, for a strike of an ability without harm of its own. The formulas read whoever strikes, without a role, as in
/// <c>8 + 0.5 * strength</c>, at the moment of the blow.</summary>
/// <param name="Harm">The harm, for each kind.</param>
public sealed record WeaponNumbers(IReadOnlyList<AbilityHarm> Harm)
{
    /// <summary>The number in <see cref="Numbers"/> that says how far it reaches, from body to body in metres, by the name that abilities share.</summary>
    public const string Range = "range";

    /// <summary>Other numbers of it by name, which the formulas of an ability read as <c>user.weapon(range)</c>. A weapon without the number gives 0.</summary>
    public OrderedDictionary<string, Formula> Numbers { get; init; } = [];

    /// <summary>The ways to strike with it, or none if all are alike.</summary>
    public IReadOnlyList<WeaponSwing> Swings { get; init; } = [];

    /// <summary>The chance to hit, or null for always.</summary>
    public Formula? HitChance { get; init; }

    /// <summary>The chance to be critical when it hits, or null for none.</summary>
    public Formula? CriticalChance { get; init; }

    /// <summary>What a critical blow does, as a factor of what was drawn, or null for twice as much.</summary>
    public Formula? CriticalFactor { get; init; }

    /// <summary>Whether it can be critical at all, whatever rules contribute to its chance.</summary>
    public bool CanBeCritical { get; init; } = true;

    /// <summary>Its formulas with the members that hold them, such as <c>.hitChance</c>, for the checks of content that has such numbers.</summary>
    public IEnumerable<(string Member, Formula Formula)> Formulas =>
        new (string Member, Formula? Formula)[] { (".hitChance", HitChance), (".criticalChance", CriticalChance), (".criticalFactor", CriticalFactor) }
            .Concat(Harm.SelectMany(static (part, index) => new (string Member, Formula? Formula)[] { ($".harm[{index}].least", part.Least), ($".harm[{index}].most", part.Most) }))
            .Concat(Numbers.Select(static number => (Member: $".numbers.{number.Key}", Formula: (Formula?)number.Value)))
            .Concat(Swings.SelectMany(static (swing, index) => swing.Numbers.Select(number => (Member: $".swings[{index}].numbers.{number.Key}", Formula: (Formula?)number.Value))))
            .Concat(Swings.SelectMany(static (swing, index) => swing.Blows.Select((blow, place) => (Member: $".swings[{index}].blows[{place}].after", Formula: blow.After))))
            .Where(static one => one.Formula is not null).Select(static one => (one.Member, one.Formula!));
}
