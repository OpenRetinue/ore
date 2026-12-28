// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Abilities;

/// <content>Says what an ability can leave on its target.</content>
public sealed partial class Abilities
{
    /// <summary>Finds the statuses and conditions that an ability can bring about on its target, at its effect or where its shot strikes them, such as for a screen that offers to wait for one.
    /// What comes later, after a delay or in an area that spreads, is left out. Each may still depend on a chance or be resisted.</summary>
    /// <param name="ability">The ability.</param>
    /// <returns>Each once, in the order of the effects. What a status itself gives is not among them.</returns>
    public IReadOnlyList<NamedState> FindStatesOnTarget(AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        AbilityPlan plan = PlanOf(ability);
        List<NamedState> found = [];
        AddStates(plan.Do, found);
        AddStates(plan.OnHit, found);
        if (ability.Leaves is { Attach: { } left, To: AbilityPlan.Target, After: null })
        {
            AddState(left, found);
        }
        return found;
    }

    private static void AddStates(IReadOnlyList<PlannedEffect> effects, List<NamedState> found)
    {
        foreach (PlannedEffect planned in effects)
        {
            AbilityEffect effect = planned.Effect;
            if (effect.Delayed is not null || effect.Area?.Speed is not null)
            {
                continue;
            }
            if (effect.Attach is { } rule && effect.To == AbilityPlan.Target)
            {
                AddState(rule, found);
            }
            if (effect.Command == StatusRules.GiveStatus && TextOf(effect, "who") == AbilityPlan.Target && TextOf(effect, "status") is { } status)
            {
                AddOnce(NamedState.Status(new DefinitionId(status)), found);
            }
            AddStates(planned.Inner, found);
        }
    }

    private static string? TextOf(AbilityEffect effect, string argument) =>
        effect.Arguments.TryGetValue(argument, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static void AddState(RuleParameters rule, List<NamedState> found)
    {
        if (rule is ActiveStatus status)
        {
            AddOnce(NamedState.Status(status.Status.Id), found);
        }
        else if (rule is Hold hold)
        {
            AddOnce(NamedState.Condition(hold.Condition), found);
        }
    }

    private static void AddOnce(NamedState state, List<NamedState> found)
    {
        if (!found.Contains(state))
        {
            found.Add(state);
        }
    }
}
