// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

internal enum WardTimer
{
    Look,
}

/// <summary>Lets its owner <see cref="Guard"/> somebody whom content cannot name by an entity, as often as that one is there.</summary>
internal abstract class WardRule<TParameters>(StackId stack) : Rule<TParameters>, IReactTo<Attached>, IReactTo<StartedRuleEnded>, IReactToTimer<WardTimer>
    where TParameters : RuleParameters
{
    private const float SecondsBetweenLooks = 1;

    private readonly StackId _stack = stack;

    protected override StackId? GetStack(TParameters parameters) => _stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<TParameters> arriving) => StackAnswer.Replace;

    protected override string? FindFault(TParameters parameters) =>
        ShareOf(parameters) >= 0 && double.IsFinite(ShareOf(parameters)) ? null : "'share' is not below 0";

    protected abstract double ShareOf(TParameters parameters);

    /// <summary>Finds whom the owner guards, if they are in the world now.</summary>
    protected abstract bool TryFindWard(WorldView world, EntityId owner, TParameters parameters, out EntityId who);

    public void React(RuleContext rule, in Attached happened) => Look(rule);

    // They went down, died or are gone.
    public void React(RuleContext rule, in StartedRuleEnded happened) => rule.StartTimer(WardTimer.Look, SecondsBetweenLooks);

    // Somebody whom something else gave them to guard since then comes first, until that is over.
    public void ReactToTimer(RuleContext rule, WardTimer timer, int times)
    {
        if (rule.World.FindParameters<Guard>(rule.Owner) is not null)
        {
            rule.StartTimer(WardTimer.Look, SecondsBetweenLooks);
        }
        else
        {
            Look(rule);
        }
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Guard GuardOf(EntityId who, double share) => new(who, share);

    private void Look(RuleContext rule)
    {
        if (!TryFindWard(rule.World, rule.Owner, Parameters(rule), out EntityId who) || who == rule.Owner || rule.World.IsAway(who))
        {
            rule.StartTimer(WardTimer.Look, SecondsBetweenLooks);
            return;
        }
        rule.Attach(new Attach(rule.Owner, GuardOf(who, ShareOf(Parameters(rule)))), out _).IfRefused(static (rule, _) => rule.StartTimer(WardTimer.Look, SecondsBetweenLooks));
    }
}
