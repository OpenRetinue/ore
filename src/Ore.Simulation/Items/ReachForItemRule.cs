// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An order to walk up to something or somebody, turn to it, use the hand for a time and then move an item.</summary>
internal abstract class ReachForItemRule<TParameters> : Rule<TParameters, ReachForItemState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<ReachChanged>, IReactTo<StartedRuleEnded>,
        IReactTo<Faced>, IReactToTimer<ReachForItemTimer>, IReactToWatched<Left>, IReactToWatched<Removed>, IPreviewStep<TParameters>
    where TParameters : RuleParameters
{
    private static readonly Refusal DoesThat = new("they do that already") { Kind = new("ore:same-as-present") };

    // Whoever is held by something cannot turn.
    private const float MostSecondsToTurn = 2;

    private readonly StackId? _line;
    private readonly float _seconds;
    private readonly Action<RuleContext, ItemsMoved> _movedHandler;
    private readonly Action<RuleContext, Refusal> _refuseHandler;

    // The handlers are made once here, not for each use.
    [IgnoreAllocation]
    protected ReachForItemRule(ActorOrders orders, float seconds)
    {
        _line = orders.Line;
        _seconds = seconds;
        _movedHandler = EndWithItem;
        _refuseHandler = Refuse;
    }

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(TParameters parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(TParameters parameters) => _line;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<TParameters> arriving) =>
        present.AttachedBy == arriving.AttachedBy && arriving.Parameters.Equals(present.Parameters)
            ? StackAnswer.KeepPresent(DoesThat)
            : StackAnswer.KeepBoth;

    public StepOutline Preview(EntityId order, TParameters parameters, EntityId owner, WorldView world)
    {
        Walk? walk = CheckPlace(world, owner, parameters) is null ? ApproachOf(world, owner, parameters).FindWalk(world) : null;
        return new()
        {
            Target = TargetOf(parameters),
            Walk = walk,
            Seconds = _seconds,
            Unforeseen = walk is null ? Unforeseen.NotSaid : Unforeseen.None,
        };
    }

    /// <summary>What they walk up to.</summary>
    protected abstract EntityId TargetOf(TParameters parameters);

    /// <summary>Watches what the order cannot go on without.</summary>
    protected abstract void Watch(RuleContext rule);

    /// <summary>Why the item or whoever is to get it is not where it has to be, or null.</summary>
    protected abstract Refusal? CheckPlace(WorldView world, EntityId owner, TParameters parameters);

    /// <summary>The move of the item, with as many as the order asks for at most.</summary>
    protected abstract ItemMove MoveOf(WorldView world, EntityId owner, TParameters parameters);

    protected abstract Approach ApproachOf(WorldView world, EntityId owner, TParameters parameters);

    /// <summary>What they turn to, or null if it is not there any more.</summary>
    protected abstract Face? FaceOf(RuleContext rule);

    protected abstract void TellBegins(RuleContext rule);

    /// <summary>Tells that the item was moved.</summary>
    /// <param name="rule">The order.</param>
    /// <param name="count">How many went.</param>
    protected abstract void TellMoved(RuleContext rule, int count);

    protected abstract void TellRefused(RuleContext rule, Refusal why);

    public void React(RuleContext rule, in Attached happened)
    {
        Watch(rule);
        Begin(rule);
    }

    // What it had started ended when it fell asleep.
    public void React(RuleContext rule, in Awoke happened) => Begin(rule);

    public void React(RuleContext rule, in ReachChanged happened)
    {
        if (new WeakId(happened.Approach) != State(rule).Approach || IsTaking(rule))
        {
            return;
        }
        if (happened.IsInReach)
        {
            Turn(rule);
        }
        else
        {
            StopTimers(rule);
            SetState(rule, State(rule) with { Step = ReachForItemStep.Walks });
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        if (new WeakId(happened.Rule) == State(rule).Approach && happened.Why is { } why)
        {
            Refuse(rule, why);
        }
    }

    public void React(RuleContext rule, in Faced happened)
    {
        if (State(rule).Step == ReachForItemStep.Turns && new WeakId(happened.Face) == State(rule).Face)
        {
            CloseHand(rule);
        }
    }

    public void ReactToTimer(RuleContext rule, ReachForItemTimer timer, int times)
    {
        if (timer == ReachForItemTimer.Turned && State(rule).Step == ReachForItemStep.Turns)
        {
            CloseHand(rule);
        }
        else if (timer == ReachForItemTimer.HasIt && State(rule).Step == ReachForItemStep.ClosesHand)
        {
            Take(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened) => Refuse(rule, Refusal.Gone);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened)
    {
        if (!IsTaking(rule))
        {
            Refuse(rule, Refusal.Gone);
        }
    }

    protected static bool IsTaking(RuleContext rule) => State(rule).Step == ReachForItemStep.Takes;

    protected void Begin(RuleContext rule)
    {
        StopTimers(rule);
        if (rule.World.TryResolve(State(rule).Approach, out EntityId before))
        {
            rule.End(before);
        }
        SetState(rule, default);
        if (CheckNow(rule, out _) is { } refusal)
        {
            Refuse(rule, refusal);
        }
        else
        {
            EntityId approach = rule.Attach(rule.Owner, ApproachOf(rule.World, rule.Owner, Parameters(rule)), Lasts.WhileAwake);
            SetState(rule, new ReachForItemState(ReachForItemStep.Walks, new WeakId(approach), default));
        }
    }

    protected void Refuse(RuleContext rule, Refusal why)
    {
        TellRefused(rule, why);
        rule.Fail(why);
    }

    /// <summary>Why nothing can be moved now, or null.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="owner">Whose order it is.</param>
    /// <param name="parameters">The order.</param>
    /// <param name="move">The move with as many as find room.</param>
    protected Refusal? CheckMove(WorldView world, EntityId owner, TParameters parameters, out ItemMove move)
    {
        move = default;
        if (CheckPlace(world, owner, parameters) is { } elsewhere)
        {
            return elsewhere;
        }
        ItemMove wanted = MoveOf(world, owner, parameters);
        int fits = world.CountThatFits(wanted.Item, wanted.To, owner);
        int count = Math.Min(fits, wanted.Count ?? fits);
        // An amount takes what it has room for, and tells how many were left.
        int asked = world.FindPurse(wanted.Item, wanted.To) is null ? count : wanted.Count ?? 0;
        move = wanted with { Joins = true, Count = asked > 0 && asked < world.GetCount(wanted.Item) ? asked : null };
        if (count > 0)
        {
            return null;
        }
        using RentedList<ItemMove> moves = new();
        moves.List.Add(move);
        return world.Check(new MoveItems(moves.List) { By = owner });
    }

    private Refusal? CheckNow(RuleContext rule, out ItemMove move) => CheckMove(rule.World, rule.Owner, Parameters(rule), out move);

    private static void StopTimers(RuleContext rule)
    {
        rule.StopTimer(ReachForItemTimer.Turned);
        rule.StopTimer(ReachForItemTimer.HasIt);
    }

    private void Turn(RuleContext rule)
    {
        if (FaceOf(rule) is not { } wanted)
        {
            return;
        }
        rule.Attach(new Attach(rule.Owner, wanted) { Lasts = Lasts.WhileAwake }, out EntityId face).MayBeRefused();
        SetState(rule, State(rule) with { Step = ReachForItemStep.Turns, Face = new WeakId(face) });
        rule.StartTimer(ReachForItemTimer.Turned, MostSecondsToTurn);
    }

    private void CloseHand(RuleContext rule)
    {
        StopTimers(rule);
        if (CheckNow(rule, out _) is { } refusal)
        {
            Refuse(rule, refusal);
            return;
        }
        TellBegins(rule);
        if (_seconds > 0)
        {
            SetState(rule, State(rule) with { Step = ReachForItemStep.ClosesHand });
            rule.StartTimer(ReachForItemTimer.HasIt, _seconds);
        }
        else
        {
            Take(rule);
        }
    }

    private void Take(RuleContext rule)
    {
        if (CheckNow(rule, out ItemMove move) is { } refusal)
        {
            Refuse(rule, refusal);
            return;
        }
        SetState(rule, State(rule) with { Step = ReachForItemStep.Takes });
        using RentedList<ItemMove> moves = new();
        moves.List.Add(move);
        rule.MoveItems(new MoveItems(moves.List) { By = rule.Owner }).Then(_movedHandler).IfRefused(_refuseHandler);
    }

    private void EndWithItem(RuleContext rule, ItemsMoved moved)
    {
        int count = 0;
        for (int index = 0; index < moved.Moves.Count; index++)
        {
            count += moved.Moves[index].Count;
        }
        TellMoved(rule, count);
        rule.End();
    }
}
