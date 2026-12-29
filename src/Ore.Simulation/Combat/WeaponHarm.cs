// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>On an item: adds a part to the harm of the blows that are struck with this very item, or with the one that it is set into, and to no other blow of whoever wears it. The
/// formulas read whoever wears it, without a role, at the moment in which the blow leaves them. Content calls it <c>ore:weapon-harm</c>, which <see cref="CombatRules.AddHarmBonuses"/>
/// adds.</summary>
public sealed record WeaponHarm : RuleParameters, INamesHarmKind
{
    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];

    /// <summary>The kind of harm, or null for harm without one.</summary>
    public DefinitionId? Kind { get; init; }

    /// <inheritdoc cref="Abilities.AbilityHarm.Least"/>
    public required Formula Least { get; init; }

    /// <inheritdoc cref="Abilities.AbilityHarm.Most"/>
    public Formula? Most { get; init; }

    /// <inheritdoc cref="Abilities.AbilityHarm.Chance"/>
    public double Chance { get; init; } = 1;
}

internal sealed class WeaponHarmRule(FactNames names) : Rule<WeaponHarm>, IAddHarm
{
    internal const string Name = "ore:weapon-harm";

    private readonly FactNames _names = names;

    protected internal override string? FindFault(WeaponHarm parameters) =>
        !(parameters.Chance is >= 0 and <= 1) ? "its 'chance' is from 0 to 1"
            : FindFaultOfReader(_names, parameters.Least) ?? (parameters.Most is { } most ? FindFaultOfReader(_names, most) : null);

    // Asked when content loads and when an item gets the rule.
    [IgnoreAllocation]
    internal static string? FindFaultOfReader(FactNames names, Formula formula) =>
        names.RolesIn(formula).Any(static role => role != FactNames.Owner) ? $"'{formula}' reads somebody else than whoever strikes, who is read without a role" : null;

    public void AddHarm(RuleAnswer rule, in HarmContext context, Role role, HarmAdditions additions)
    {
        if (!IsPartOf(rule.World, rule.Owner, context.Means))
        {
            return;
        }
        WeaponHarm harm = Parameters(rule);
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, rule.Wearer);
        scope.Rule = rule.Id;
        try
        {
            float least = Math.Max(0, harm.Least.Evaluate(scope));
            additions.TryAdd(new HarmRange(harm.Kind ?? default, least, Math.Max(0, harm.Most?.Evaluate(scope) ?? least), harm.Chance));
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>Whether an item is a weapon, or is set into it, such as a gem.</summary>
    internal static bool IsPartOf(WorldView world, EntityId item, EntityId weapon)
    {
        EntityId at = item;
        while (at != weapon && world.IsItem(at))
        {
            at = world.WhereInUse(at).Holder;
        }
        return at == weapon && weapon != default;
    }
}
