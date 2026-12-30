// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Abilities;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>On an item: adds a part to the harm of the blows that are struck with this very item, or with the one that it is set into, and to no other blow of whoever wears it. The
/// formulas read whoever wears it, without a role, at the moment in which the blow leaves them. Content calls it <c>ore:weapon-harm</c>, which <see cref="CombatRules.AddHarmBonuses"/>
/// adds.</summary>
/// <remarks>The bounds of all such rules are added up each for itself. Only then does a most below the least count as the least.</remarks>
public sealed record WeaponHarm : RuleParameters, INamesHarmKind
{
    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];

    /// <summary>The kind of harm, or null for harm without one.</summary>
    public DefinitionId? Kind { get; init; }

    /// <summary>What it adds to the least, or null for nothing, which needs a <see cref="Share"/>.</summary>
    public Formula? Least { get; init; }

    /// <summary>What it adds to the most, or null for as much as <see cref="Least"/>.</summary>
    public Formula? Most { get; init; }

    /// <summary>The share that it adds of the harm of this kind in <see cref="EntityDefinition.Weapon"/> of the weapon that strikes, without what rules add to that, or null for none. The share of the
    /// least goes to the least, and that of the most to the most.</summary>
    public Formula? Share { get; init; }

    /// <inheritdoc cref="Abilities.AbilityHarm.Chance"/>
    public double Chance { get; init; } = 1;
}

internal sealed class WeaponHarmRule(FactNames names, Func<EntityDefinitions?> getEntities) : Rule<WeaponHarm>, IAddHarm
{
    internal const string Name = "ore:weapon-harm";

    private readonly FactNames _names = names;
    private readonly Func<EntityDefinitions?> _getEntities = getEntities;

    protected internal override string? FindFault(WeaponHarm parameters) =>
        !(parameters.Chance is >= 0 and <= 1) ? "its 'chance' is from 0 to 1"
            : parameters.Least is null && parameters.Share is null ? "it needs a 'least' or a 'share'"
            : FindFaultOfReader(_names, parameters.Least) ?? FindFaultOfReader(_names, parameters.Most) ?? FindFaultOfReader(_names, parameters.Share);

    // Asked when content loads and when an item gets the rule.
    [IgnoreAllocation]
    internal static string? FindFaultOfReader(FactNames names, Formula? formula) =>
        formula is not null && names.RolesIn(formula).Any(static role => role != FactNames.Owner) ? $"'{formula}' reads somebody else than whoever strikes, who is read without a role" : null;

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
            double least = Math.Max(0, harm.Least?.Evaluate(scope) ?? 0);
            HarmRange added = new(harm.Kind ?? default, least, Math.Max(0, harm.Most?.Evaluate(scope) ?? least), harm.Chance);
            bool adds = harm.Least is not null || harm.Most is not null;
            if (harm.Share is { } share && _getEntities()?.TryGet(rule.World, context.Means, out EntityDefinition? definition) == true && definition.Weapon is { } weapon)
            {
                double factor = Math.Max(0, share.Evaluate(scope));
                for (int index = 0; index < weapon.Harm.Count; index++)
                {
                    AbilityHarm part = weapon.Harm[index];
                    if (part.Kind != added.Kind)
                    {
                        continue;
                    }
                    float partLeast = part.Least.Evaluate(scope);
                    HarmRange own = new HarmRange(part.Kind, partLeast, part.Most?.Evaluate(scope) ?? partLeast, part.Chance).Raised();
                    if (own.IsAlwaysThere)
                    {
                        added = added with { Least = added.Least + (factor * own.Least), Most = added.Most + (factor * own.Most) };
                        adds = true;
                    }
                    else
                    {
                        additions.TryAdd(own with { Least = factor * own.Least, Most = factor * own.Most, Chance = own.Chance * harm.Chance });
                    }
                }
            }
            if (adds)
            {
                additions.TryAdd(added);
            }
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
