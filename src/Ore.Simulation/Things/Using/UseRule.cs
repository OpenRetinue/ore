// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Using;

internal enum UseTimer
{
    Turned,
    Done,

    /// <summary>Looks whether whoever stays is still in reach, or whether the others are where they were sent.</summary>
    Look,

    /// <summary>Looks whether the platform was sent.</summary>
    Sent,
}

internal sealed class UseRule : Rule<Use, UseState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<WalkEnded>, IReactTo<ClaimReleased>, IReactTo<Faced>,
        IReactToTimer<UseTimer>, IReactToWatched<MechanismSent>, IReactToWatched<MechanismMoved>, IReactToWatched<Used>,
        IReactToWatched<PlatformMoved>, IReactToWatched<Left>, IReactToWatched<Removed>, IPreviewStep<Use>
{
    private static readonly Occupied Taken = new();
    private static readonly Refusal DoesThat = new("they do that already") { Kind = new("ore:same-as-present") };

    private const float GoalRange = 0.1f;
    private const float SecondsBetweenLooks = 0.25f;

    // Whoever is held by something cannot turn.
    private const float MostSecondsToTurn = 2;

    // After the use. A trigger may send the platform a little later than the lever moves.
    private const float MostSecondsUntilSent = 5;

    private static readonly Action<RuleContext, Used> StayAfterUse = static (rule, used) => Stay(rule, used.Thing);
    private static readonly Action<RuleContext, Used> EndAfterUse = static (rule, _) => rule.End();
    private static readonly Action<RuleContext, Used> WaitForLeaving = static (rule, _) => rule.StartTimer(UseTimer.Sent, MostSecondsUntilSent, repeat: true);

    private readonly StackId _line;
    private readonly ConditionKind _moves;
    private readonly ActorOrders _orders;
    private readonly Usables _usables;
    private readonly TellOperation<UseRefused> _refuse;
    private readonly Action<RuleContext, Refusal> _refuseHandler;
    private readonly Action<RuleContext, Refusal> _walkRefused;

    // The handler is made once here, not for each use.
    [IgnoreAllocation]
    public UseRule(UsableOptions options, Usables usables, TellOperation<UseRefused> refuse)
    {
        _line = options.Orders.Line;
        _moves = options.Movement.Moves;
        _orders = options.Orders;
        _usables = usables;
        _refuse = refuse;
        _refuseHandler = Refuse;
        _walkRefused = WalkRefused;
    }

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(Use parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(Use parameters) => _line;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Use> arriving) =>
        present.AttachedBy == arriving.AttachedBy && arriving.Parameters.Equals(present.Parameters)
            ? StackAnswer.KeepPresent(DoesThat)
            : StackAnswer.KeepBoth;

    protected internal override Refusal? Check(Use parameters, EntityId owner, WorldView world) =>
        !(parameters.Speed > 0 && float.IsFinite(parameters.Speed)) || owner == parameters.Thing
            ? Refusal.Mistake("nobody uses something like this")
            : _usables.CheckForGood(world, parameters.Thing, parameters.Position);

    // What is left of one that has begun to use the thing counts as a whole use, since only the timer knows more.
    [IgnoreAllocation]
    public StepOutline Preview(EntityId order, Use parameters, EntityId owner, WorldView world)
    {
        Usable? usable = Usables.Find(world, parameters.Thing);
        UseReach? reach = UseReach.Find(world, owner, parameters.Thing);
        IReadOnlyList<NavigationPlace> goals = reach is null || reach.Contains(world.GetPlace(owner).Position) ? [] : reach.FindGoals();
        // Where a platform takes them is not known.
        bool isKnown = usable is { Boards: null } && reach is not null;
        return new()
        {
            Target = parameters.Thing,
            Walk = goals.Count > 0 ? WalkTo(goals, parameters.Speed) : null,
            Seconds = usable is null or { StaysWithUser: true } ? null : usable.Seconds,
            MayOpenAWay = true,
            Unforeseen = isKnown ? Unforeseen.None : Unforeseen.NotSaid,
        };
    }

    public void React(RuleContext rule, in Attached happened)
    {
        rule.Watch(Parameters(rule).Thing);
        Begin(rule);
    }

    // Whoever stayed at it was called away.
    public void React(RuleContext rule, in Awoke happened)
    {
        if (State(rule).Step is UseStep.Stays or UseStep.Leaves)
        {
            rule.End();
        }
        else
        {
            // Those who were sent are free since it fell asleep.
            SetState(rule, State(rule) with { HasGathered = false });
            Begin(rule);
        }
    }

    public void React(RuleContext rule, in ClaimReleased happened)
    {
        if (happened.Kind != _moves || State(rule).Part != default)
        {
            return;
        }
        if (State(rule).Step == UseStep.Walks)
        {
            Begin(rule);
        }
        else if (State(rule).Step == UseStep.Comes)
        {
            WalkToPlace(rule, State(rule).Place!.Value);
        }
    }

    public void React(RuleContext rule, in WalkEnded happened)
    {
        if (State(rule).Step is not (UseStep.Walks or UseStep.Comes) || happened.Walk != State(rule).Part.Target)
        {
            return;
        }
        bool comes = State(rule).Step == UseStep.Comes;
        switch (happened.Result)
        {
            // Others can stand in the way of the very place. In front of a thing it is no matter how near they came, since they go on to the thing if they have to.
            case not WalkResult.Taken when comes && State(rule).HasGathered:
            case WalkResult.Arrived or WalkResult.StoppedNearGoal or WalkResult.GaveUp when comes && IsAboard(rule):
                WaitForAll(rule);
                break;
            case WalkResult.Arrived or WalkResult.StoppedNearGoal when !comes && IsInReach(rule):
                Turn(rule);
                break;
            case WalkResult.Arrived:
                rule.Fail(CheckForGood(rule) ?? WalkFailure.NoWay);
                break;
            case WalkResult.Taken:
                NavigationPlace? place = State(rule).Place;
                SetState(rule, State(rule) with { Part = default });
                switch (BodyHolders.Find(rule.World, rule.Owner, _moves, own: default))
                {
                    case BodyHolder.Mover:
                        rule.Fail(WalkFailure.Taken);
                        break;
                    // Whatever took it is over already.
                    case BodyHolder.None when comes:
                        WalkToPlace(rule, place!.Value);
                        break;
                    case BodyHolder.None:
                        Begin(rule);
                        break;
                }
                break;
            default:
                rule.Fail(CheckForGood(rule) ?? WalkFailure.Of(happened.Result));
                break;
        }
    }

    public void React(RuleContext rule, in Faced happened)
    {
        if (State(rule).Step == UseStep.Turns && new WeakId(happened.Face) == State(rule).Part)
        {
            rule.StopTimer(UseTimer.Turned);
            StartOrWait(rule);
        }
        else if (State(rule).Step == UseStep.Gathers && new WeakId(happened.Face) == State(rule).Part)
        {
            SetState(rule, State(rule) with { Part = default });
        }
    }

    public void ReactToTimer(RuleContext rule, UseTimer timer, int times)
    {
        if (timer == UseTimer.Turned && State(rule).Step == UseStep.Turns)
        {
            StartOrWait(rule);
        }
        else if (timer == UseTimer.Done && State(rule).Step == UseStep.Uses)
        {
            Finish(rule);
        }
        else if (timer == UseTimer.Turned && State(rule).Step == UseStep.Gathers)
        {
            SetState(rule, State(rule) with { Part = default });
        }
        else if (timer == UseTimer.Sent && !IsPlatformGoing(rule))
        {
            rule.End();
        }
        else if (timer == UseTimer.Look)
        {
            Look(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in MechanismSent happened)
    {
        // Somebody else sent the platform, perhaps while it still waits for whoever is in its way. The use would call it back.
        if (!EndIfDone(rule) && State(rule) is { Place: not null, Step: not UseStep.Leaves } && watched != Parameters(rule).Thing)
        {
            rule.End();
        }
    }

    // Until then they keep their places. From then on they ride, or stayed behind.
    public void ReactToWatched(RuleContext rule, EntityId watched, in PlatformMoved happened)
    {
        if (happened.HasLeft && State(rule).Place is not null)
        {
            rule.End();
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in MechanismMoved happened)
    {
        if (!EndIfDone(rule) && happened.HasArrived && State(rule).Step == UseStep.Waits)
        {
            Start(rule);
        }
    }

    // Somebody else may have used it up.
    public void ReactToWatched(RuleContext rule, EntityId watched, in Used happened)
    {
        Use use = Parameters(rule);
        if (happened.User != rule.Owner && State(rule).Step != UseStep.Leaves && !EndIfDone(rule) && _usables.CheckForGood(rule.World, use.Thing, use.Position) is { } why)
        {
            rule.Fail(why);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened) => rule.Fail(Refusal.Gone);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => rule.Fail(Refusal.Gone);

    private void Begin(RuleContext rule)
    {
        Use use = Parameters(rule);
        rule.StopTimer(UseTimer.Turned);
        rule.StopTimer(UseTimer.Done);
        rule.StopTimer(UseTimer.Look);
        if (EndIfDone(rule))
        {
            return;
        }
        if (_usables.CheckForGood(rule.World, use.Thing, use.Position) is { } why)
        {
            rule.Fail(why);
        }
        else if (!State(rule).HasGathered && UseGathering.TryFind(rule.World, _usables.Mechanisms, rule.Owner, use.Thing, out UseGathering gathering))
        {
            SendAll(rule, gathering);
        }
        else
        {
            GoToThing(rule);
        }
    }

    private void SendAll(RuleContext rule, UseGathering gathering)
    {
        if (gathering.AsksFirst && _usables.CheckNow(rule.World, RequestOf(rule)) is { } why)
        {
            Refuse(rule, why);
            return;
        }
        IReadOnlyList<(EntityId Who, NavigationPlace Place)> shared = gathering.Places;
        int own = -1;
        for (int index = 0; index < shared.Count; index++)
        {
            own = shared[index].Who == rule.Owner ? index : own;
        }
        bool boards = gathering.Deck != default;
        if (boards && own < 0)
        {
            rule.Fail(WalkFailure.NoWay);
            return;
        }
        if (boards)
        {
            rule.Watch(gathering.Deck);
        }
        foreach ((EntityId who, NavigationPlace place) in shared)
        {
            if (who != rule.Owner)
            {
                Gathering.Send(rule, who, OrderTo(place, SpeedOf(rule, who), gathering.Deck));
            }
        }
        SetState(rule, State(rule) with { HasGathered = !boards });
        if (own >= 0)
        {
            WalkToPlace(rule, shared[own].Place);
        }
        else
        {
            GoToThing(rule);
        }
    }

    private void GoToThing(RuleContext rule)
    {
        if (IsInReach(rule))
        {
            Turn(rule);
        }
        else
        {
            Walk(rule);
        }
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Gather OrderTo(NavigationPlace place, float speed, EntityId deck) => new(place, speed, deck);

    private float SpeedOf(RuleContext rule, EntityId who) => _orders.GetSpeed?.Invoke(rule.World, who) ?? Parameters(rule).Speed;

    private void WalkToPlace(RuleContext rule, NavigationPlace place)
    {
        rule.Attach(new Attach(rule.Owner, WalkTo([place], Parameters(rule).Speed)) { Lasts = Lasts.WhileAwake }, out EntityId part).IfRefused(_walkRefused);
        SetState(rule, State(rule) with { Step = UseStep.Comes, Part = new WeakId(part), Place = place });
    }

    private void WaitForAll(RuleContext rule)
    {
        if (!TryFace(rule, out EntityId part))
        {
            return;
        }
        SetState(rule, State(rule) with { Step = UseStep.Gathers, Part = new WeakId(part) });
        rule.StartTimer(UseTimer.Turned, MostSecondsToTurn);
        rule.StartTimer(UseTimer.Look, SecondsBetweenLooks, repeat: true);
    }

    private void Look(RuleContext rule)
    {
        switch (State(rule).Step)
        {
            case UseStep.Stays when !IsInReach(rule):
                rule.End();
                break;
            case UseStep.Gathers when CheckForGood(rule) is { } why:
                rule.Fail(why);
                break;
            case UseStep.Gathers when !Gathering.IsAnybodyOnTheWay(rule, _orders) && State(rule).Part == default:
                rule.StopTimer(UseTimer.Look);
                rule.StopTimer(UseTimer.Turned);
                if (State(rule).HasGathered && !IsInReach(rule))
                {
                    Walk(rule);
                }
                else
                {
                    Start(rule);
                }
                break;
        }
    }

    // Also one that was sent and waits for somebody in its way.
    private bool IsPlatformGoing(RuleContext rule) =>
        UseGathering.TryFindPlatform(rule.World, Parameters(rule).Thing, out _, out EntityId platform)
            && _usables.Mechanisms.TryGet(rule.World, platform, out MechanismStatus status) && (status.IsMoving || status.Wanted != status.To);

    private static bool IsAboard(RuleContext rule) =>
        State(rule).Place is not null && UseGathering.Rides(rule.World, rule.Owner, Parameters(rule).Thing);

    private void Walk(RuleContext rule)
    {
        IReadOnlyList<NavigationPlace> goals = UseReach.Find(rule.World, rule.Owner, Parameters(rule).Thing)?.FindGoals() ?? [];
        if (goals.Count == 0)
        {
            rule.Fail(WalkFailure.NoWay);
            return;
        }
        rule.Attach(new Attach(rule.Owner, WalkTo(goals, Parameters(rule).Speed)) { Lasts = Lasts.WhileAwake }, out EntityId part).IfRefused(_walkRefused);
        SetState(rule, State(rule) with { Step = UseStep.Walks, Part = new WeakId(part), Place = null });
    }

    private void WalkRefused(RuleContext rule, Refusal refusal)
    {
        if (refusal.Claim?.Kind == _moves)
        {
            SetState(rule, State(rule) with { Part = default });
        }
        else
        {
            rule.Fail(refusal);
        }
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Walk WalkTo(IReadOnlyList<NavigationPlace> goals, float speed) => new(goals, speed, GoalRange);

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Face FaceTo(System.Numerics.Vector3 middle) => new(place: new NavigationPlace(middle));

    private void Turn(RuleContext rule)
    {
        if (TryFace(rule, out EntityId part))
        {
            SetState(rule, State(rule) with { Step = UseStep.Turns, Part = new WeakId(part), Place = null });
            rule.StartTimer(UseTimer.Turned, MostSecondsToTurn);
        }
    }

    // The condition of the thing can fail while they are on the way to it. Then the use ends.
    private bool TryFace(RuleContext rule, out EntityId part)
    {
        if (UseReach.Find(rule.World, rule.Owner, Parameters(rule).Thing) is { } reach)
        {
            rule.Attach(new Attach(rule.Owner, FaceTo(reach.Middle)) { Lasts = Lasts.WhileAwake }, out part).MayBeRefused();
            return true;
        }
        part = default;
        rule.Fail(CheckForGood(rule) ?? Refusal.Gone);
        return false;
    }

    private Refusal? CheckForGood(RuleContext rule) => _usables.CheckForGood(rule.World, Parameters(rule).Thing, Parameters(rule).Position);

    private void StartOrWait(RuleContext rule)
    {
        if (State(rule).HasGathered && Gathering.IsAnybodyOnTheWay(rule, _orders))
        {
            WaitForAll(rule);
        }
        else
        {
            Start(rule);
        }
    }

    private void Start(RuleContext rule)
    {
        Use use = Parameters(rule);
        if (_usables.Mechanisms.TryGet(rule.World, use.Thing, out MechanismStatus status) && status.IsMoving)
        {
            SetState(rule, State(rule) with { Step = UseStep.Waits });
        }
        else if (_usables.CheckForGood(rule.World, use.Thing, use.Position) is { } gone)
        {
            rule.Fail(gone);
        }
        else if (_usables.CheckNow(rule.World, RequestOf(rule)) is { } why)
        {
            Refuse(rule, why);
        }
        else if (Usables.Find(rule.World, use.Thing) is { Seconds: > 0 and var seconds })
        {
            SetState(rule, State(rule) with { Step = UseStep.Uses });
            rule.StartTimer(UseTimer.Done, seconds);
        }
        else
        {
            Finish(rule);
        }
    }

    private void Finish(RuleContext rule)
    {
        if (!IsInReach(rule))
        {
            Begin(rule);
            return;
        }
        if (IsAboard(rule))
        {
            SetState(rule, State(rule) with { Step = UseStep.Leaves });
            rule.Request(_usables.Use, RequestOf(rule)).Then(WaitForLeaving).IfRefused(_refuseHandler);
        }
        else if (Usables.Find(rule.World, Parameters(rule).Thing) is { StaysWithUser: true })
        {
            SetState(rule, State(rule) with { Step = UseStep.Stays });
            rule.Request(_usables.Use, RequestOf(rule)).Then(StayAfterUse).IfRefused(_refuseHandler);
        }
        else
        {
            rule.Request(_usables.Use, RequestOf(rule)).Then(EndAfterUse).IfRefused(_refuseHandler);
        }
    }

    private static void Stay(RuleContext rule, EntityId thing)
    {
        Gathering.Release(rule);
        rule.Attach(new Attach(thing, Taken) { Lasts = Lasts.WhileAwake, Source = rule.Owner }, out _)
            .IfRefused(static (rule, why) => rule.Fail(why));
        rule.StartTimer(UseTimer.Look, SecondsBetweenLooks, repeat: true);
    }

    private void Refuse(RuleContext rule, Refusal why)
    {
        rule.Request(_refuse, new UseRefused(rule.Owner, Parameters(rule).Thing, why));
        rule.Fail(why);
    }

    // Whether the thing is where they want it or goes there, whoever did that.
    private bool EndIfDone(RuleContext rule)
    {
        if (State(rule).Step == UseStep.Leaves)
        {
            return false;
        }
        Use use = Parameters(rule);
        // It being open is of no use to whoever wants to choose from it.
        if (use.Position is null || Usables.Find(rule.World, use.Thing) is null or { StaysWithUser: true } || !_usables.Mechanisms.TryGet(rule.World, use.Thing, out MechanismStatus status)
            || status.To != use.Position || status.Wanted != use.Position)
        {
            return false;
        }
        rule.End();
        return true;
    }

    private static UseThing RequestOf(RuleContext rule) => new(rule.Owner, Parameters(rule).Thing, Parameters(rule).Position);

    // The lever can stand farther from the platform than its reach.
    private static bool IsInReach(RuleContext rule) =>
        IsAboard(rule) || UseReach.Find(rule.World, rule.Owner, Parameters(rule).Thing)?.Contains(rule.World.GetPlace(rule.Owner).Position) == true;
}
