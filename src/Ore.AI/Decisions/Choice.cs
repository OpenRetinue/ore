// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Answers for one kind of <see cref="ChoiceSettings"/>. One object serves all actors, so it keeps nothing between two
/// questions.</summary>
[NoAllocation]
public abstract class Choice<TSettings> : IChoice
    where TSettings : ChoiceSettings
{
    Chosen IChoice.Choose(in DecisionContext context, ChoiceSettings settings) => Choose(context, (TSettings)settings);

    string? IChoice.FindObjection(in DecisionContext context, ChoiceSettings settings, RuleParameters order) => FindObjection(context, (TSettings)settings, order);

    bool IChoice.ComesBetweenOrders(WorldView world, EntityId actor, ChoiceSettings settings) => ComesBetweenOrders(world, actor, (TSettings)settings);

    /// <summary>The events after which this choice wants to be asked again soon, rather than at the next period. This is not every event
    /// whose change the choice reads: one that can wait for the period is left out, so that the event does not wake every brain.</summary>
    public virtual ChoiceEvents WakesOn => ChoiceEvents.None;

    /// <summary>Says what the actor would do by this choice. It only reads, and is also asked when somebody wants an explanation.</summary>
    protected abstract Chosen Choose(in DecisionContext context, TSettings settings);

    /// <summary>Why the order of a choice further down the list is not to be given now, or null. The actor then waits, and no further choice is asked. It is asked with each decision,
    /// also about an order that goes on, which ends if there is an objection. Like <see cref="Choose"/> it only reads.</summary>
    /// <param name="context">The actor. <see cref="DecisionContext.Target"/> is whom the order under way is for.</param>
    /// <param name="settings">The numbers of this choice.</param>
    /// <param name="order">The order of the other choice.</param>
    protected virtual string? FindObjection(in DecisionContext context, TSettings settings, RuleParameters order) => null;

    /// <summary>Whether the choice is asked now although the actor has an order that the brain did not give, such as one of a player, or is steered.</summary>
    /// <param name="world">The world.</param>
    /// <param name="actor">Who has the order.</param>
    /// <param name="settings">The numbers of this choice.</param>
    protected virtual bool ComesBetweenOrders(WorldView world, EntityId actor, TSettings settings) => false;
}

internal interface IChoice
{
    ChoiceEvents WakesOn { get; }

    Chosen Choose(in DecisionContext context, ChoiceSettings settings);

    string? FindObjection(in DecisionContext context, ChoiceSettings settings, RuleParameters order);

    bool ComesBetweenOrders(WorldView world, EntityId actor, ChoiceSettings settings);
}
