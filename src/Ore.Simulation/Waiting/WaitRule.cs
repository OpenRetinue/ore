// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Waiting;

/// <summary>A wait in the line of its owner.</summary>
/// <param name="Memory">The <see cref="Awaits"/> that remembers what became of the step of somebody else, or the default for a state or a time.</param>
/// <param name="Target">Whose state it is about, or the target of that step, or the default.</param>
/// <param name="Seconds">How long it lasts at most, or for a time its length.</param>
internal sealed record WaitStep(EntityId Memory, EntityId Target, float Seconds) : RuleParameters, IOnlyInPlay, ITakenOutAnyTime
{
    public NamedState? TargetHas { get; init; }
}

internal enum WaitTimer
{
    Over,
}

internal sealed class WaitRule(StackId line, IReadOnlyList<ConditionKind> conditions)
    : Rule<WaitStep>, IReactTo<Attached>, IReactTo<Awoke>, IReactToTimer<WaitTimer>, IReactToWatched<Ended>, IReactToWatched<StatusBegan>, IReactToWatched<ConditionBegan>,
        IReactToWatched<Died>, IReactToWatched<Removed>, IPreviewStep<WaitStep>
{
    public const string Name = "ore:wait";

    private readonly StackId _line = line;
    private readonly IReadOnlyList<ConditionKind> _conditions = conditions;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(WaitStep parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(WaitStep parameters) => _line;

    protected internal override Refusal? Check(WaitStep parameters, EntityId owner, WorldView world) => IsOver(world, parameters, out Refusal? why) ? why : null;

    public void React(RuleContext rule, in Attached happened)
    {
        WaitStep wait = Parameters(rule);
        rule.StartTimer(WaitTimer.Over, wait.Seconds, countsWhileAsleep: true);
        EntityId watched = wait.Memory == default ? wait.Target : wait.Memory;
        if (watched != default && !rule.Watch(watched))
        {
            rule.Fail(wait.Memory == default ? Refusal.Gone : WaitRefusals.Failed);
            return;
        }
        Look(rule);
    }

    // It hears nothing while it sleeps.
    public void React(RuleContext rule, in Awoke happened) => Look(rule);

    public void ReactToTimer(RuleContext rule, WaitTimer timer, int times)
    {
        if (IsForATime(Parameters(rule)))
        {
            rule.End();
        }
        else if (!Look(rule))
        {
            rule.Fail(WaitRefusals.TooLong);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Ended happened)
    {
        if (watched == Parameters(rule).Memory)
        {
            EndWith(rule, happened.Reason == EndReason.Finished ? FindLack(rule.World, Parameters(rule)) : happened.Why ?? WaitRefusals.Failed);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in StatusBegan happened) => Look(rule);

    public void ReactToWatched(RuleContext rule, EntityId watched, in ConditionBegan happened) => Look(rule);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => Look(rule);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => EndWith(rule, Refusal.Gone);

    public StepOutline Preview(EntityId order, WaitStep parameters, EntityId owner, WorldView world)
    {
        double left = Math.Max(0, parameters.Seconds - (world.GetSecondsOfTimer(order, WaitTimer.Over) ?? 0));
        if (IsForATime(parameters))
        {
            return new() { Seconds = left };
        }
        if (IsOver(world, parameters, out _))
        {
            return new() { Target = parameters.Target, Seconds = 0 };
        }
        return parameters.Memory != default && world.Exists(parameters.Memory) && world.GetParameters(parameters.Memory) is Awaits awaits
            ? new() { Target = parameters.Target, Awaits = new AwaitedStep(awaits.Order, left, WaitRefusals.Failed, WaitRefusals.TooLong), Unforeseen = Unforeseen.WaitsForOther }
            : new() { Target = parameters.Target, Unforeseen = Unforeseen.WaitsForState };
    }

    private static bool IsForATime(WaitStep wait) => wait.Memory == default && wait.Target == default;

    private bool Look(RuleContext rule)
    {
        bool isOver = IsOver(rule.World, Parameters(rule), out Refusal? why);
        if (isOver)
        {
            EndWith(rule, why);
        }
        return isOver;
    }

    private static void EndWith(RuleContext rule, Refusal? why)
    {
        if (why is null)
        {
            rule.End();
        }
        else
        {
            rule.Fail(why);
        }
    }

    private bool IsOver(WorldView world, WaitStep wait, out Refusal? why)
    {
        why = null;
        if (wait.Memory != default)
        {
            if (!world.Exists(wait.Memory) || !world.TryGetState(wait.Memory, out AwaitsState state) || state.Outcome == AwaitedOutcome.Open)
            {
                return false;
            }
            why = state.Outcome == AwaitedOutcome.Done ? FindLack(world, wait) : AwaitsRule.RefusalOf(state.Outcome);
            return true;
        }
        if (IsForATime(wait))
        {
            return false;
        }
        why = AwaitsRule.IsLost(world, wait.Target) ? Refusal.Gone : null;
        return why is not null || Has(world, wait);
    }

    // Why the step that is done was not enough, or null.
    private Refusal? FindLack(WorldView world, WaitStep wait) =>
        wait.TargetHas is not { } state ? null
            : AwaitsRule.IsLost(world, wait.Target) ? Refusal.Gone
            : Has(world, wait) ? null
            : WaitRefusals.LacksState(state);

    private bool Has(WorldView world, WaitStep wait)
    {
        if (wait.TargetHas is not { IsCondition: true } state)
        {
            return wait.TargetHas is { } status && GameStatuses.Has(world, wait.Target, status.Name);
        }
        for (int index = 0; index < _conditions.Count; index++)
        {
            if (_conditions[index].Name == state.Name.Value)
            {
                return world.Has(wait.Target, _conditions[index]);
            }
        }
        return false;
    }
}
