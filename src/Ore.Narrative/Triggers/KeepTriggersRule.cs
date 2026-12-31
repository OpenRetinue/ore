// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Quests;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Triggers;

/// <summary>Hears what happens in the world and passes it on to the triggers that wait for it, says when the others look, and does what a trigger does, since what a
/// rule of the world attaches comes from nobody.</summary>
[NoAllocation]
internal sealed class KeepTriggersRule(LevelTriggers triggers)
    : Rule<KeepTriggers>, IReactTo<TriggerTurned>, IReactTo<TriggerFired>, IReactTo<TriggerActs>, IReactTo<AllHaveLeft>, IReactTo<NextHasLeft>, IReactTo<QuestChanged>, IReactTo<TalkEnded>, IReactTo<HourStruck>,
        IReactInRole<EnteredVolume, AsPlace>, IReactInRole<LeftVolume, AsPlace>, IReactInRole<VolumeChanged, AsPlace>, IReactInRole<VolumeCreated, AsPlace>,
        IReactInRole<VolumeRemoved, AsPlace>, IReactInRole<Died, AsPlace>, IReactInRole<Harmed, AsPlace>,
        IReactInRole<Struck, AsPlace>, IReactInRole<Signal, AsPlace>,
        IReactInRole<UseRefused, AsPlace>, IReactInRole<SpawnedOne, AsPlace>, IReactInRole<SpawnedDied, AsPlace>, IReactInRole<SpawnerCleared, AsPlace>, IReactInRole<ItemMoved, AsPlace>, IReactInRole<FactChanged, AsPlace>,
        IRunEachStep
{
    public const string Name = "narrative:triggers";

    private const float SecondsBetweenLooks = 0.5f;

    private static readonly Refusal HasTriggers = new("the world has its triggers already") { Kind = new("ore:same-as-present") };

    private readonly LevelTriggers _triggers = triggers;

    // After everybody has crossed.
    public StepPhase Phase => StepPhase.Volumes;

    protected override Lifetime? GetLifetime(KeepTriggers parameters) => Lifetime.UntilRemoved;

    protected override StackId? GetStack(KeepTriggers parameters) => new(Name);

    protected override Refusal? Check(KeepTriggers parameters, EntityId owner, WorldView world) => owner == world.Entity ? null : NotTheWorld();

    // Made when the rule is put on something that is not the world.
    [IgnoreAllocation]
    private static Refusal NotTheWorld() => new("only the world has triggers") { IsMistake = true };

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<KeepTriggers> arriving) => StackAnswer.KeepPresent(HasTriggers);

    public void React(RuleContext rule, in TriggerTurned happened)
    {
        if (_triggers.Index.Get(happened.Trigger) is { } plan)
        {
            PassOn(rule, plan);
        }
    }

    public void React(RuleContext rule, in TriggerFired happened) => PassOn(rule, _triggers.Index.FindWaiting(Happening.Fired, happened.Trigger));

    public void React(RuleContext rule, in QuestChanged happened) => PassOn(rule, _triggers.Index.AskingForQuests);

    // A trigger that waits for both of them hears it once.
    public void React(RuleContext rule, in TalkEnded happened)
    {
        TriggerPlan[] waiting = FindWaiting(rule, Happening.TalkEnded, happened.Speaker);
        PassOn(rule, waiting);
        foreach (TriggerPlan plan in FindWaiting(rule, Happening.TalkEnded, happened.Listener))
        {
            if (Array.IndexOf(waiting, plan) < 0)
            {
                PassOn(rule, plan);
            }
        }
    }

    public void React(RuleContext rule, in HourStruck happened) => PassOn(rule, _triggers.Index.FindWaiting(Happening.Hour, _triggers.Index.FindHour(happened.Hour)));

    public void React(RuleContext rule, in TriggerActs happened)
    {
        if (_triggers.Index.Get(happened.Trigger) is { } plan)
        {
            plan.Actions.Start(rule, happened.Action, happened.People);
        }
    }

    public void ReactInRole(RuleContext rule, in EnteredVolume happened, AsPlace role) => PassOn(rule, Happening.Entered, happened.Volume);

    // Of all who leave at once it hears before anything lands. The first is taken now, since somebody who has died can be removed by what lands next.
    public void ReactInRole(RuleContext rule, in LeftVolume happened, AsPlace role)
    {
        if (!rule.World.TryGetName(happened.Volume, out DefinitionId name) || _triggers.Index.FindWaiting(Happening.Left, name) is not { Length: > 0 } waiting)
        {
            return;
        }
        WorldTriggers present = WorldTriggers.Of(rule.World, _triggers.Index);
        if (present.FirstToLeave == default)
        {
            present.FirstToLeave = happened.Who;
            rule.Request(_triggers.EndLeaving, new AllHaveLeft(rule.World.Entity));
        }
        if (present.FirstToLeave == happened.Who)
        {
            PassOn(rule, waiting);
        }
        else
        {
            rule.Request(_triggers.LeaveNext, new NextHasLeft(rule.World.Entity, name, happened.Who, happened.Reason));
        }
    }

    public void React(RuleContext rule, in AllHaveLeft happened) => WorldTriggers.Of(rule.World, _triggers.Index).FirstToLeave = default;

    public void React(RuleContext rule, in NextHasLeft happened) => PassOn(rule, _triggers.Index.FindWaiting(Happening.Left, happened.Volume));

    public void ReactInRole(RuleContext rule, in VolumeChanged happened, AsPlace role)
    {
        if (happened.Before.IsOff != happened.After.IsOff)
        {
            PassOn(rule, Happening.Switched, happened.Volume);
        }
    }

    public void ReactInRole(RuleContext rule, in VolumeCreated happened, AsPlace role) => PassOn(rule, Happening.Switched, happened.Volume);

    public void ReactInRole(RuleContext rule, in VolumeRemoved happened, AsPlace role) => PassOn(rule, Happening.Switched, happened.Volume);

    public void ReactInRole(RuleContext rule, in Died happened, AsPlace role) => PassOn(rule, Happening.Died, happened.Who);

    public void ReactInRole(RuleContext rule, in Harmed happened, AsPlace role) => PassOn(rule, Happening.Harmed, happened.Outcome.Context.Target);

    public void ReactInRole(RuleContext rule, in Struck happened, AsPlace role) => PassOn(rule, Happening.Struck, happened.Outcome.Context.Target);

    public void ReactInRole(RuleContext rule, in Signal happened, AsPlace role) => PassOn(rule, Happening.Signal, happened.Thing);

    public void ReactInRole(RuleContext rule, in UseRefused happened, AsPlace role) => PassOn(rule, Happening.Refused, happened.Thing);

    public void ReactInRole(RuleContext rule, in SpawnedOne happened, AsPlace role)
    {
        if (!happened.IsReturning)
        {
            PassOn(rule, Happening.Spawned, happened.Spawner);
        }
    }

    public void ReactInRole(RuleContext rule, in SpawnedDied happened, AsPlace role) => PassOn(rule, Happening.SpawnedDied, happened.Spawner);

    public void ReactInRole(RuleContext rule, in SpawnerCleared happened, AsPlace role) => PassOn(rule, Happening.Cleared, happened.Spawner);

    public void ReactInRole(RuleContext rule, in ItemMoved happened, AsPlace role)
    {
        if (happened.From == default && happened.To != default)
        {
            PassOn(rule, _triggers.Index.FindWaiting(Happening.Taken, happened.Name));
        }
    }

    public void ReactInRole(RuleContext rule, in FactChanged happened, AsPlace role) => PassOn(rule, _triggers.Index.FindReading(happened.Fact.Id.Value));

    public void Run(RuleContext rule)
    {
        WorldTriggers present = WorldTriggers.Of(rule.World, _triggers.Index);
        // A step with too many requests drops the one that does this.
        present.FirstToLeave = default;
        List<int> toLook = present.ToLook;
        toLook.Sort();

        // All new ones begin before the first of them looks, so that they hear what it leads to.
        for (int index = 0; index < toLook.Count; index++)
        {
            EntityId use = present.UseOf(_triggers.Index.All[toLook[index]]);
            if (rule.World.Exists(use) && rule.World.TryGetState(use, out TriggerMemory memory) && !memory.HasBegun)
            {
                rule.Request(_triggers.BeginOne, new TriggerBegins(rule.World.GetOwner(use)));
            }
        }
        for (int index = 0; index < toLook.Count; index++)
        {
            if (index == 0 || toLook[index] != toLook[index - 1])
            {
                AskToLook(rule, present.UseOf(_triggers.Index.All[toLook[index]]));
            }
        }
        toLook.Clear();
        _triggers.Waiting.Look(rule, present.Waiting);

        // Each has a step of its own among those between two looks, so that they never look all at once.
        int steps = Math.Max(1, (int)MathF.Round(SecondsBetweenLooks * rule.World.TicksPerSecond));
        TriggerPlan[] plans = _triggers.Index.MayNeedLooks;
        for (int index = (int)(rule.World.Tick % steps); index < plans.Length; index += steps)
        {
            if (_triggers.NeedsLook(rule.World, plans[index]))
            {
                AskToLook(rule, present.UseOf(plans[index]));
            }
        }
    }

    private void AskToLook(RuleContext rule, EntityId use)
    {
        if (rule.World.Exists(use))
        {
            rule.Request(_triggers.LookAgain, new TriggerLooksAgain(rule.World.GetOwner(use)));
        }
    }

    private void PassOn(RuleContext rule, Happening what, EntityId thing) => PassOn(rule, FindWaiting(rule, what, thing));

    private TriggerPlan[] FindWaiting(RuleContext rule, Happening what, EntityId thing) =>
        _triggers.Index.FindWaiting(what, rule.World.TryGetName(thing, out DefinitionId name) ? name : default);

    private void PassOn(RuleContext rule, TriggerPlan[] plans)
    {
        for (int index = 0; index < plans.Length; index++)
        {
            PassOn(rule, plans[index]);
        }
    }

    private void PassOn(RuleContext rule, TriggerPlan plan)
    {
        if (WorldTriggers.Of(rule.World, _triggers.Index).UseOf(plan) is var use && use != default)
        {
            rule.PassOn(use);
        }
    }
}
