// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>On an item: adds to one of the <see cref="WeaponNumbers.Numbers"/> of this very item, or of the one that it is set into, also if that does not have the number itself. The formula reads
/// whoever wears it, without a role. Content calls it <c>ore:weapon-number</c>, which <see cref="CombatRules.AddHarmBonuses"/> adds.</summary>
/// <param name="Of">The number.</param>
public sealed record WeaponNumberBonus(DefinitionId Of) : RuleParameters
{
    /// <summary>What is added.</summary>
    public required Formula Add { get; init; }
}

/// <summary>Asks what rules add to a number of a weapon.</summary>
internal readonly record struct AddedToWeapon(EntityId Weapon, EntityId User, string Number);

internal sealed class AddedToWeaponValue : Value<AddedToWeapon>
{
    internal static readonly AddedToWeaponValue Instance = new();

    protected internal override void Describe(in AddedToWeapon question, QuestionScope scope)
    {
        scope.SetSource(question.User);
        scope.SetMeans(question.Weapon);
    }

    protected internal override double GetBase(in AddedToWeapon question, WorldView world) => 0;
}

internal sealed class WeaponNumberBonusRule(FactNames names) : Rule<WeaponNumberBonus>, IContribute<AddedToWeapon>
{
    internal const string Name = "ore:weapon-number";

    private readonly FactNames _names = names;

    protected internal override string? FindFault(WeaponNumberBonus parameters) => WeaponHarmRule.FindFaultOfReader(_names, parameters.Add);

    public void Contribute(RuleAnswer rule, in AddedToWeapon question, Role role, Contributions to)
    {
        WeaponNumberBonus bonus = Parameters(rule);
        if (bonus.Of.Value != question.Number || !WeaponHarmRule.IsPartOf(rule.World, rule.Owner, question.Weapon))
        {
            return;
        }
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, rule.Wearer);
        scope.Rule = rule.Id;
        try
        {
            to.Add(bonus.Add.Evaluate(scope));
        }
        finally
        {
            scope.Return();
        }
    }
}
