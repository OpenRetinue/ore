// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>A choice that goes against an enemy, for a game that chooses them by something else than their threat, or gives another order. Who counts as an enemy is
/// the same as for <see cref="AttackThreat"/>: whom the actor knows, within <see cref="AgainstEnemies.Within"/> and the leash, and does not ignore. Their
/// <see cref="Targets.ForcedTarget"/> comes before all others, whatever the score.</summary>
[NoAllocation]
public abstract class ChoiceAgainstEnemies<TSettings> : Choice<TSettings>, IScoresEnemies
    where TSettings : AgainstEnemies
{
    /// <summary>How much an enemy is worth attacking, or null for the usual score, see <see cref="AgainstEnemies.Prefers"/>. Answer the same way for all enemies of an actor. The
    /// highest goes first, and the nearest among those with the same. The present target is kept until another is better by <see cref="AgainstEnemies.SwitchMargin"/>, so a score
    /// that changes with each step does not make the actor turn back and forth. With <see cref="AgainstEnemies.Prefers"/> it is not asked.</summary>
    /// <param name="context">The actor, and the world to read.</param>
    /// <param name="settings">The numbers of the choice.</param>
    /// <param name="enemy">Whom.</param>
    /// <param name="threat">How much of a threat they are to the actor.</param>
    protected virtual double? GetScore(in DecisionContext context, TSettings settings, EntityId enemy, double threat) => null;

    /// <summary>The order against an enemy, or null if there is none, so that the next enemy is tried, or with <see cref="AgainstEnemies.OnlyFirst"/> the next choice.
    /// It is asked with each decision, also while the order goes on: give <see cref="DecisionContext.Present"/> back if it still fits, and make an order that is the same for all once and keep it. For the same enemy only an
    /// order of another kind, or with another ability, takes the place of the present one, once an ability under way has ended.</summary>
    /// <param name="context">The actor, and the world to read.</param>
    /// <param name="settings">The numbers of the choice.</param>
    /// <param name="enemy">Whom it is for. The order ends when they die or are removed.</param>
    protected abstract RuleParameters? MakeOrder(in DecisionContext context, TSettings settings, EntityId enemy);

    /// <inheritdoc/>
    protected sealed override Chosen Choose(in DecisionContext context, TSettings settings)
    {
        using RentedList<EntityId> enemies = new();
        string why = settings.FindEnemies(context, enemies.List, this);
        foreach (EntityId enemy in enemies.List)
        {
            if (MakeOrder(context, settings, enemy) is { } order)
            {
                return DecisionContext.Order(order, enemy, isRenewed: context.Present is { } present && IsAnother(order, present)) with { IsNext = true };
            }
            why = settings.OnlyFirst ? "they cannot attack the first enemy from here, and no other counts" : "they cannot attack the enemies from here";
        }
        return DecisionContext.No(why);
    }

    // One that differs only in its aim would begin the attack anew with each decision.
    private static bool IsAnother(RuleParameters order, RuleParameters present) =>
        order is UseAbility use && present is UseAbility before ? use.Ability.Id != before.Ability.Id : order.GetType() != present.GetType();

    double? IScoresEnemies.GetScore(in DecisionContext context, AgainstEnemies settings, EntityId enemy, double threat) =>
        GetScore(context, (TSettings)settings, enemy, threat);
}

internal interface IScoresEnemies
{
    double? GetScore(in DecisionContext context, AgainstEnemies settings, EntityId enemy, double threat);
}
