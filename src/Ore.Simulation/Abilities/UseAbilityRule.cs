// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

internal sealed partial class UseAbilityRule : Rule<UseAbility, AbilityOrderState>, IReactTo<Attached>, IReactTo<Ended>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<ReachChanged>, IReactTo<StartedRuleEnded>, IReactTo<AbilityEnded>, IReactTo<StopRepeating>, IReactTo<SetChosen>,
        IReactToTimer<AbilityOrderTimer>, IReactToWatched<Died>, IReactToWatched<Removed>, IReactToWatched<ItemMoved>, IReactToWatched<ConditionBegan>, IReactToWatched<ConditionEnded>, IReactTo<ConditionBegan>, IReactTo<ConditionEnded>, IReactInRole<AbilityPaid, AsSource>, IReactInRole<AbilityUsed, AsSource>
{
    private static readonly Refusal DoesThat = new("they do that already") { Kind = new("ore:same-as-present") };
    private static readonly Refusal Ended = new("something has ended it") { Kind = AbilityReasons.Interrupted };

    private readonly Abilities _abilities;
    private readonly TellOperation<AbilityRefused> _refused;
    private readonly Action<RuleContext, Refusal> _refuseHandler;

    // The handler is made once here, not for each use.
    [IgnoreAllocation]
    public UseAbilityRule(Abilities abilities, TellOperation<AbilityRefused> refused)
    {
        _abilities = abilities;
        _refused = refused;
        _refuseHandler = Refuse;
    }

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(UseAbility parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(UseAbility parameters) => parameters.Ability.Definition.IsImmediate && !parameters.IsStep ? null : _abilities.Options.Orders.Line;

    // With the order it is given back too, in whatever way that ends.
    protected internal override void AddClaims(UseAbility parameters, EntityId owner, ClaimList claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        if (parameters.InPlace && !parameters.Ability.Definition.IsImmediate)
        {
            claims.Add(_abilities.Options.Orders.Blocking.On(owner, BodyBlocking.KeepsPlace));
        }
    }

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<UseAbility> arriving) =>
        arriving.Parameters.IsNext ? present.Parameters is UseAbility { IsNext: true } || IsBehindOneThatRepeats(present) ? StackAnswer.Replace : StackAnswer.KeepBoth
            : present.Parameters is UseAbility other && other with { IsNext = false, IsStep = false } == arriving.Parameters
                ? StackAnswer.KeepPresent(DoesThat)
            : StackAnswer.KeepBoth;

    // Otherwise what was broken off would go on before the new order.
    private bool IsBehindOneThatRepeats(PresentRule waiting)
    {
        using RentedList<EntityId> line = new();
        waiting.World.FindStack(waiting.World.GetOwner(waiting.Id), _abilities.Options.Orders.Line, line.List);
        return line.List.Count > 0 && waiting.Id.WasCreatedBefore(line.List[0]) && waiting.World.GetParameters(line.List[0]) is UseAbility { RepeatsInFront: true };
    }

    protected internal override Refusal? Check(UseAbility parameters, EntityId owner, WorldView world) =>
        parameters.Set is { } set && Abilities.HasToChangeSet(world, owner, set)
            ? Abilities.CheckSet(world, owner, set) ?? CheckWithSet(world, owner, parameters, set)
            : _abilities.Orders.UnlessItWaits(world, owner, parameters, CheckStart(world, owner, parameters, parameters.Item));

    protected internal override Refusal? CheckAhead(UseAbility parameters, EntityId owner, WorldView world) =>
        (parameters.Item == default ? _abilities.CheckItem(world, owner, parameters.Ability.Definition, default) : _abilities.CheckThatItHasAUse(world, parameters.Item))
            ?? _abilities.CheckTargetAhead(world, owner, parameters.Ability.Definition, parameters.Target);

    protected internal override bool HasLostTarget(UseAbility parameters, EntityId owner, WorldView world) =>
        _abilities.IsLost(world, owner, parameters.Ability.Definition, parameters.Target.Who);

    // Only for an order that brings another set along.
    [IgnoreAllocation]
    private Refusal? CheckWithSet(WorldView world, EntityId owner, UseAbility order, int set) =>
        world.AsIf(new AsIf { Sets = [new(owner, set)] }, view => CheckStart(view, owner, order, order.Item));

    public void React(RuleContext rule, in Attached happened)
    {
        AbilityTarget target = Parameters(rule).Target;
        if (target.Who != default && target.Who != rule.Owner)
        {
            rule.Watch(target.Who);
        }
        if (Parameters(rule).Item is var item && item != default)
        {
            rule.Watch(item);
        }
        Begin(rule);
    }

    // An order to stop, for which the action would end with this one.
    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason == EndReason.Cancelled && rule.World.TryResolve(State(rule).Action, out EntityId action) && AbilityActionRule.LetsMovesWait(rule.World, action, _abilities))
        {
            rule.LetGo(action);
        }
    }

    // Behind a use that comes between the approach goes on, and whoever is still on the way would walk on.
    public void React(RuleContext rule, in FellAsleep happened)
    {
        if ((happened.Reasons & SleepReasons.NotStrongest) != SleepReasons.None && !State(rule).IsInReach)
        {
            EndApproach(rule);
        }
    }

    public void React(RuleContext rule, in Awoke happened)
    {
        // It did not hear whether the target has left the reach meanwhile.
        if (ActorOrders.TryGetApproach(rule.World, rule.Owner, out CurrentApproach approach) && new WeakId(approach.Rule) == State(rule).Approach)
        {
            SetState(rule, State(rule) with { IsInReach = approach.IsInReach });
        }
        if (State(rule).HasPaid && State(rule).Action == default)
        {
            GoOn(rule, why: null);
        }
        else
        {
            Begin(rule);
        }
    }

    public void React(RuleContext rule, in ReachChanged happened)
    {
        if (new WeakId(happened.Approach) == State(rule).Approach)
        {
            SetState(rule, State(rule) with { IsInReach = happened.IsInReach });
            if (happened.IsInReach && !IsAtWork(rule))
            {
                Arrive(rule);
            }
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        WeakId ended = new(happened.Rule);
        if (ended == State(rule).Change)
        {
            SetState(rule, State(rule) with { Change = default });
            // The set comes into use after this. A rule may refuse it even now, and then the next try says so.
            if (!State(rule).HasSet)
            {
                rule.StartTimer(AbilityOrderTimer.Again, 0);
            }
            return;
        }
        if (ended == State(rule).Approach && happened.Why is { } noWay)
        {
            if (noWay.Kind == Refusal.Gone.Kind)
            {
                EndWithTarget(rule);
            }
            else
            {
                Refuse(rule, noWay.Kind == Refusal.Failed.Kind ? noWay : noWay with { Kind = AbilityReasons.NoWay });
            }
        }
        else if (ended == State(rule).Action)
        {
            SetState(rule, State(rule) with { Action = default });
            GoOn(rule, happened.Why);
        }
    }

    public void React(RuleContext rule, in SetChosen happened)
    {
        if (Parameters(rule).Set == happened.After && !State(rule).HasSet)
        {
            SetState(rule, State(rule) with { HasSet = true });
            Begin(rule);
        }
    }

    // The recovery from the ability before is over. Whoever hears of both hears of that end first.
    public void React(RuleContext rule, in AbilityEnded happened)
    {
        // The change to its set goes on by itself, and what it has just asked for is not there yet.
        if (State(rule).Action != default || State(rule).Change != default || State(rule).Step == AbilityOrderStep.Pays)
        {
            return;
        }
        // An approach that it has just asked for is not there yet, and needs no second one.
        if (State(rule).Approach == default)
        {
            Begin(rule);
        }
        else if (State(rule).IsInReach && !HasLeftReach(rule))
        {
            Arrive(rule);
        }
    }

    public void React(RuleContext rule, in StopRepeating happened)
    {
        if (happened.Order == rule.Id && !IsAtWork(rule) && State(rule).Step != AbilityOrderStep.Runs)
        {
            EndIfDone(rule);
        }
    }

    public void ReactToTimer(RuleContext rule, AbilityOrderTimer timer, int times)
    {
        if (!IsAtWork(rule))
        {
            Begin(rule);
        }
    }

    public void ReactInRole(RuleContext rule, in AbilityPaid happened, AsSource role)
    {
        if (IsOfAction(rule, happened.Ability))
        {
            SetState(rule, State(rule) with { HasPaid = true });
            EndReplacing(rule);
        }
    }

    // So that a stun in the recovery does not make them do it again.
    public void ReactInRole(RuleContext rule, in AbilityUsed happened, AsSource role)
    {
        if (!happened.IsReaction && IsOfAction(rule, happened.Ability))
        {
            SetState(rule, State(rule) with { HadEffect = true, Uses = State(rule).Uses + 1 });
            // One that turns something off is not paid for.
            EndReplacing(rule);
        }
    }

    private static bool IsOfAction(RuleContext rule, DefinitionId ability) =>
        rule.World.TryResolve(State(rule).Action, out EntityId action) && rule.World.GetParameters(action) is AbilityAction present && present.Ability.Id == ability;

    private static void EndReplacing(RuleContext rule)
    {
        if (rule.World.TryResolve(State(rule).Replacing, out EntityId waiting))
        {
            rule.End(waiting);
        }
    }

    // While an action is at work, that one decides what becomes of it.
    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened)
    {
        if (watched == Parameters(rule).Target.Who && !IsAtWork(rule) && !_abilities.PlanOf(Parameters(rule).Ability.Definition).IsForTheDead)
        {
            EndWithTarget(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened)
    {
        if (watched == Parameters(rule).Target.Who && !IsAtWork(rule))
        {
            EndWithTarget(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ConditionBegan happened)
    {
        if (watched == Parameters(rule).Target.Who && !IsAtWork(rule) && !rule.World.CanTarget(rule.Owner, watched))
        {
            EndWithTarget(rule);
        }
        else
        {
            LookAtSides(rule, happened.Kind);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ConditionEnded happened) => LookAtSides(rule, happened.Kind);

    public void React(RuleContext rule, in ConditionBegan happened) => LookAtSides(rule, happened.Kind);

    public void React(RuleContext rule, in ConditionEnded happened) => LookAtSides(rule, happened.Kind);

    // Such as on the way to somebody who is a friend now.
    private void LookAtSides(RuleContext rule, ClaimKind changed)
    {
        UseAbility order = Parameters(rule);
        if (!rule.World.IsControl(changed) || IsAtWork(rule) || order.Target.Who == default
            || _abilities.CheckTarget(rule.World, rule.Owner, order.Ability.Definition, order.Target) is not { } why)
        {
            return;
        }
        if (State(rule).Uses > 0)
        {
            rule.End();
        }
        else
        {
            Refuse(rule, why);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ItemMoved happened)
    {
        if (Abilities.IsPoured(rule.World, happened) && watched == ItemOf(rule))
        {
            SetState(rule, State(rule) with { Item = new WeakId(happened.Became) });
            rule.Watch(happened.Became);
        }
    }

    private static EntityId ItemOf(RuleContext rule) => Abilities.ItemNow(rule.World, Parameters(rule).Item, State(rule).Item);

    private static bool IsAtWork(RuleContext rule) => rule.World.TryResolve(State(rule).Action, out _);

    private Refusal? CheckStart(WorldView world, EntityId user, UseAbility order, EntityId item, bool hasPaid = false, bool isInTheRun = false) =>
        CheckStart(world, user, order.Ability.Definition, order.Target, item, order.InPlace, hasPaid, isInTheRun);

    private Refusal? CheckStart(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, EntityId item, bool inPlace, bool hasPaid = false, bool isInTheRun = false)
    {
        // An order may wait through a stun, so it is not refused for one. Holds are asked for as its use begins.
        AbilityChecks leftOut = AbilityChecks.Holds;
        if (hasPaid || Abilities.TurnsOff(world, user, ability))
        {
            leftOut |= AbilityChecks.Item | AbilityChecks.Price | AbilityChecks.Missing | AbilityChecks.Room;
        }
        // The run or the first part of the use has brought them nearer.
        if (hasPaid || isInTheRun)
        {
            leftOut |= AbilityChecks.Least;
        }
        // Whoever may take steps goes there, and only they need a place among the attackers.
        leftOut |= ability.IsImmediate || inPlace ? AbilityChecks.Weight : AbilityChecks.Reach;
        return _abilities.CheckInOrder(new(world, user, ability, target) { Item = item, HasSpareRange = !ability.IsImmediate }, leftOut)
            ?? ((leftOut & AbilityChecks.Reach) == 0 || hasPaid ? null : _abilities.CheckSightFromPlace(world, user, ability, target));
    }

    /// <summary>Whether it can begin now. If not, it is refused, or waits for its cooldown or its price if it repeats.</summary>
    private bool CanStart(RuleContext rule, bool hasPaid, bool isInTheRun = false)
    {
        UseAbility order = Parameters(rule);
        Refusal? why = CheckStart(rule.World, rule.Owner, order, ItemOf(rule), hasPaid, isInTheRun);
        if (why?.Kind == AbilityReasons.CoolingDown && _abilities.Orders.Repeats(rule.World, rule.Id, order))
        {
            rule.StartTimer(AbilityOrderTimer.Again, (float)why.Number!.Value);
        }
        else if (why is not null && WaitsFor(rule, why))
        {
            WaitForPrice(rule, why);
        }
        else if (why is not null)
        {
            Refuse(rule, why);
        }
        return why is null;
    }

    private bool WaitsFor(RuleContext rule, Refusal why) =>
        Parameters(rule).WaitsForPrice && UseOrders.IsShort(why) && _abilities.Orders.Repeats(rule.World, rule.Id, Parameters(rule));

    private void WaitForPrice(RuleContext rule, Refusal why)
    {
        // It may be long until they can pay, so whatever comes after it does not wait for that.
        if (HasNext(rule))
        {
            if (State(rule).Uses > 0)
            {
                rule.End();
            }
            else
            {
                Refuse(rule, why);
            }
            return;
        }
        EndApproach(rule);
        SetState(rule, State(rule) with { Step = AbilityOrderStep.GetsThere });
        rule.StartTimer(AbilityOrderTimer.Again, _abilities.Options.PriceWaitSeconds);
    }

    private void GoOn(RuleContext rule, Refusal? why)
    {
        // One that has thrown would be paid for and throw again.
        if (why?.Kind == Refusal.Failed.Kind)
        {
            Refuse(rule, why);
            return;
        }
        UseAbility order = Parameters(rule);
        AbilityOrderState state = State(rule);
        bool repeats = _abilities.Orders.Repeats(rule.World, rule.Id, order) && !HasNext(rule);
        // What keeps the ability that took its place from its effect is no reason to give up the order.
        bool triesAgain = why is null || WaitsFor(rule, why) || (state.Replacing != default && repeats) || (why.Kind == AbilityReasons.TooFar && !HasNext(rule)) || why.Kind == AbilityReasons.NoSight
            || (why.Condition is { } hold && !_abilities.PlanOf(order.Ability.Definition).StoppedBy.Contains(hold));
        if ((state.HadEffect && !repeats) || (state.Uses > 0 && why?.Kind == AbilityReasons.TooFar && HasNext(rule)))
        {
            rule.End();
        }
        else if (state.HadEffect)
        {
            SetState(rule, state with { HasPaid = false, HadEffect = false, Replacing = default });
            Begin(rule);
        }
        else if (why?.Kind == Refusal.Gone.Kind)
        {
            EndWithTarget(rule);
        }
        // Nobody pays twice for one use.
        else if (triesAgain && (repeats || !state.HasPaid) && !_abilities.IsLetGo(rule.World, rule.Id))
        {
            SetState(rule, state with { HasPaid = false, Replacing = default });
            rule.StartTimer(AbilityOrderTimer.Again, 0);
        }
        else
        {
            Refuse(rule, why ?? Ended);
        }
    }

    // Told to repeat no more, it has nothing left to do after a use.
    private bool EndIfDone(RuleContext rule)
    {
        bool isDone = State(rule).Uses > 0 && !_abilities.Orders.Repeats(rule.World, rule.Id, Parameters(rule));
        if (isDone)
        {
            rule.End();
        }
        return isDone;
    }

    private bool HasNext(RuleContext rule) => HasNext(rule.World, rule.Id, rule.Owner, Parameters(rule), onlyAfterIt: false);

    private bool HasNext(WorldView world, EntityId order, EntityId owner, UseAbility parameters, bool onlyAfterIt)
    {
        using RentedList<EntityId> line = new();
        world.FindStack(owner, _abilities.Options.Orders.Line, line.List);
        EntityId target = parameters.Target.Who;
        bool hasEnd = target != default && target != owner;
        for (int index = onlyAfterIt ? line.List.IndexOf(order) + 1 : 0; index < line.List.Count; index++)
        {
            if (line.List[index] != order && !(hasEnd && RepeatsBefore(world, line.List[index], order, parameters)))
            {
                return true;
            }
        }
        return false;
    }

    private bool RepeatsBefore(WorldView world, EntityId other, EntityId order, UseAbility parameters) =>
        world.IsWaitingStep(other) ? parameters.RepeatsInFront || _abilities.Options.Orders.RepeatsBeforeAStep
            : parameters.RepeatsInFront && other.WasCreatedBefore(order);

    private void Begin(RuleContext rule)
    {
        // It hears how an action ended that ended while it slept.
        if (State(rule).Action != default)
        {
            return;
        }
        if (EndIfDone(rule))
        {
            return;
        }
        UseAbility order = Parameters(rule);
        if ((order.IsNext || order.IsStep) && IsAtAnotherAbility(rule))
        {
            return;
        }
        rule.StopTimer(AbilityOrderTimer.Again);
        if (order.Set is { } set && !State(rule).HasSet)
        {
            if (Abilities.HasToChangeSet(rule.World, rule.Owner, set))
            {
                ChangeSet(rule, set);
                return;
            }
            SetState(rule, State(rule) with { HasSet = true });
        }
        if (State(rule).Uses > 0 && (_abilities.CheckTarget(rule.World, rule.Owner, order.Ability.Definition, order.Target)
            ?? _abilities.CheckItem(rule.World, rule.Owner, order.Ability.Definition, ItemOf(rule))
            ?? _abilities.CheckMissing(rule.World, rule.Owner, order.Ability.Definition, ItemOf(rule), order.Target)) is not null)
        {
            // Whoever they struck until now is dead, which was the aim, or the item is used up, or nothing is missing any more.
            rule.End();
            return;
        }
        if (!CanStart(rule, hasPaid: false))
        {
            return;
        }
        AbilityDefinition ability = order.Ability.Definition;
        if (ability.IsImmediate)
        {
            TakeEffectNow(rule, order);
            return;
        }
        if (ability.TakesPlace && ability.RunsIn is null && rule.World.TryResolve(State(rule).Approach, out _) && !LooksOtherwise(rule))
        {
            if (!State(rule).IsInReach)
            {
                return;
            }
            if (!HasLeftReach(rule))
            {
                Act(rule);
            }
            return;
        }
        EndApproach(rule);
        SetState(rule, State(rule) with { Step = AbilityOrderStep.GetsThere, HasPaid = false });
        if (order.InPlace || _abilities.IsInDirection(ability, order.Target) || _abilities.GetRange(rule.World, rule.Owner, ability) is not { } most || Abilities.IsForOneself(rule.Owner, order.Target))
        {
            Act(rule);
            return;
        }
        bool takesPlace = ability.TakesPlace && ability.RunsIn is null;
        if (!takesPlace && _abilities.CheckReach(rule.World, rule.Owner, ability, order.Target, isAtEffect: false, ItemOf(rule)) is null)
        {
            Arrive(rule);
            return;
        }
        bool needsSight = _abilities.WalksForSight(rule.World, rule.Owner, ability);
        ShotStart? seenFrom = needsSight ? _abilities.FindSightStart(rule.World, rule.Owner, ability, ItemOf(rule)) : null;
        Approach(rule, most, _abilities.GetLeastRange(rule.World, rule.Owner, ability), _abilities.Options.GetSpeed(rule.World, rule.Owner), takesPlace, needsSight, seenFrom, followsStyle: true);
    }

    // Whether they are out of reach since the last look of the approach, which does not look during a throw. Then it tries again in the next step. Whoever goes along with the
    // target may begin as long as the blow would still land now.
    private bool HasLeftReach(RuleContext rule)
    {
        UseAbility order = Parameters(rule);
        AbilityDefinition ability = order.Ability.Definition;
        if (!rule.World.TryResolve(State(rule).Approach, out EntityId approach)
            || (ability.StandsStill && ability.RunsIn is null ? ActorOrders.IsStillInReach(rule.World, approach)
                : _abilities.CheckReach(rule.World, rule.Owner, ability, order.Target, isAtEffect: true, ItemOf(rule))?.Kind != AbilityReasons.TooFar))
        {
            return false;
        }
        rule.StartTimer(AbilityOrderTimer.Again, 0);
        return true;
    }

    private void ChangeSet(RuleContext rule, int set)
    {
        if (rule.World.TryResolve(State(rule).Change, out _) || IsAtAnotherAbility(rule))
        {
            return;
        }
        float seconds = rule.World.GetSwitchSeconds(rule.Owner);
        if (seconds > 0)
        {
            rule.Attach(new Attach(rule.Owner, ChangeTo(set, seconds)), out EntityId id).IfRefused(_refuseHandler);
            SetState(rule, State(rule) with { Change = new WeakId(id) });
        }
        else
        {
            rule.ChooseSet(new ChooseSet(rule.Owner, set)).IfRefused(_refuseHandler);
        }
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static SwitchingSet ChangeTo(int set, float seconds) => new(set, seconds);

    // Whoever counts as in reach can finish if nobody moves: what the effect allows less than the approach is taken off the distance, and off the spare of the approach where
    // the range is too short for that.
    private void Approach(RuleContext rule, float most, float? least, float speed, bool takesPlace, bool needsSight, ShotStart? seenFrom, bool followsStyle)
    {
        AbilityTarget target = Parameters(rule).Target;
        AbilityDefinition ability = Parameters(rule).Ability.Definition;
        (float distance, float spare) = FindDistance(rule.World, rule.Owner, ability, target, most, least);
        // Whoever goes along with the target during the blow has no need to look ahead.
        float landsAfter = takesPlace && ability.StandsStill && _abilities.GetSettlesAt(ability) is > 0 and var settlesAt
            ? settlesAt * _abilities.GetTimes(rule.World, rule.Owner, ability, target.Who, swing: null).WindUp : 0;
        float leastDistance = takesPlace && least is { } from ? _abilities.FromBodyToBody(rule.World, rule.Owner, ability, target, from, isLeast: true) + AbilityReach.WidthOf(rule.World, rule.Owner, target) : 0;
        float landsWithin = landsAfter > 0 ? _abilities.FromBodyToBody(rule.World, rule.Owner, ability, target, most) + AbilityReach.WidthOf(rule.World, rule.Owner, target) + _abilities.GetSpareRange(rule.World, rule.Owner, ability, most) : 0;
        EntityId id = rule.Attach(rule.Owner, ApproachOf(rule, target, distance, leastDistance, spare, speed, takesPlace, needsSight, seenFrom, most, followsStyle, _abilities.GetAttackWeight(rule.World, rule.Owner, ability), needsSight && _abilities.SeesHitbox(ability), landsAfter, landsWithin), Lasts.WhileAwake);
        SetState(rule, State(rule) with { Approach = new WeakId(id), IsInReach = false });
    }

    private (float Distance, float Spare) FindDistance(WorldView world, EntityId owner, AbilityDefinition ability, AbilityTarget target, float most, float? least)
    {
        const float RoomFromLeast = 0.1f;
        float lacks = Math.Max(0, Orders.Approach.UsualSpare - _abilities.GetSpareRange(world, owner, ability, most));
        float within = _abilities.FromBodyToBody(world, owner, ability, target, most);
        float nearer = Math.Clamp(least is { } from ? within - _abilities.FromBodyToBody(world, owner, ability, target, from, isLeast: true) - RoomFromLeast : within, 0, lacks);
        return (within + AbilityReach.WidthOf(world, owner, target) - nearer, Orders.Approach.UsualSpare - (lacks - nearer));
    }

    private static Approach ApproachOf(RuleContext rule, AbilityTarget target, float distance, float leastDistance, float spare, float speed, bool takesPlace, bool needsSight, ShotStart? seenFrom, float most, bool followsStyle, double attackWeight, bool seesHitbox, float landsAfter, float landsWithin) =>
        rule.World.PerWorld<SharedParameters<ApproachValues, Approach>>().Get(new(target, distance, leastDistance, spare, speed, takesPlace, needsSight, seenFrom, most, followsStyle, attackWeight, seesHitbox, landsAfter, landsWithin));

    private readonly record struct ApproachValues(AbilityTarget Target, float Distance, float LeastDistance, float Spare, float Speed, bool TakesPlace, bool NeedsSight, ShotStart? SeenFrom, float Most, bool FollowsStyle, double AttackWeight, bool SeesHitbox, float LandsAfter, float LandsWithin) : IMakesParameters<Approach>
    {
        public Approach Make()
        {
            float height = AbilityReach.HeightFor(Most);
            return Target.Point is { } point
                ? new(point, Distance, Speed) { Spare = Spare, NeedsSight = NeedsSight, SeenFrom = SeenFrom, MaxHeight = height, FollowsStyle = FollowsStyle }
                : new(Target.Who, Distance, Speed) { LeastDistance = LeastDistance, Spare = Spare, TakesPlace = TakesPlace, NeedsSight = NeedsSight, SeenFrom = SeenFrom, SeesHitbox = SeesHitbox, MaxHeight = height, FollowsStyle = FollowsStyle, AttackWeight = AttackWeight, LandsAfterSeconds = LandsAfter, LandsWithin = LandsWithin };
        }
    }

    // Whether the approach was told something else about the sight than what counts by now, such as after a change of the weapon or of who leads the user. A run asks for none.
    private bool LooksOtherwise(RuleContext rule)
    {
        if (State(rule).Step == AbilityOrderStep.Runs || !rule.World.TryResolve(State(rule).Approach, out EntityId approach) || rule.World.GetParameters(approach) is not Approach present)
        {
            return false;
        }
        AbilityDefinition ability = Parameters(rule).Ability.Definition;
        bool needsSight = _abilities.WalksForSight(rule.World, rule.Owner, ability);
        return present.NeedsSight != needsSight || (needsSight && present.SeenFrom != _abilities.FindSightStart(rule.World, rule.Owner, ability, ItemOf(rule)));
    }

    private void Arrive(RuleContext rule)
    {
        if (LooksOtherwise(rule))
        {
            Begin(rule);
            return;
        }
        UseAbility order = Parameters(rule);
        AbilityDefinition ability = order.Ability.Definition;
        AbilityOrderState state = State(rule);
        if (!CanStart(rule, state.HasPaid, isInTheRun: state.Step == AbilityOrderStep.Runs))
        {
            return;
        }
        if (ability.RunsIn is not { } run || state.Step == AbilityOrderStep.Runs)
        {
            Act(rule);
        }
        else if (ability.PaysAt == AbilityPayment.Start && !Abilities.TurnsOff(rule.World, rule.Owner, ability))
        {
            SetState(rule, State(rule) with { Step = AbilityOrderStep.Pays });
            RunAfterPaying(rule.Request(_abilities.TakeEffect, new TakeEffect(rule.Owner, ability, order.Target, Pays: true, HasEffect: false, IsReaction: false) { Rule = rule.Id, Group = Abilities.GroupOf(rule.World, rule.Owner), Item = ItemOf(rule) }), ability, run);
        }
        else
        {
            Run(rule, run);
        }
    }

    private void RunAfterPaying(Request<EffectTaken> request, AbilityDefinition ability, AbilityRun run) =>
        request
            .Then((Order: this, Ability: ability, Run: run), static (rule, _, state) =>
            {
                state.Order._abilities.Prices.BeginCooldowns(rule, rule.Owner, state.Ability);
                SetState(rule, State(rule) with { HasPaid = true });
                state.Order.Run(rule, state.Run);
            })
            .IfRefused(this, static (rule, why, order) =>
            {
                // While it sleeps it only waits.
                if (!rule.Exists(rule.Id) || !rule.World.IsAwake(rule.Id))
                {
                    return;
                }
                if (order.WaitsFor(rule, why))
                {
                    order.WaitForPrice(rule, why);
                }
                else
                {
                    order.Refuse(rule, why);
                }
            });

    private void TakeEffectNow(RuleContext rule, UseAbility order)
    {
        AbilityDefinition ability = order.Ability.Definition;
        if (!ability.UsableWhileHeld && rule.World.CheckHolds(new Attach(rule.Owner, _abilities.PlanOf(ability).HoldProbe), rule.Id) is { } held)
        {
            Refuse(rule, held);
            return;
        }
        bool turnsOff = Abilities.TurnsOff(rule.World, rule.Owner, ability);
        rule.Request(_abilities.TakeEffect, new TakeEffect(rule.Owner, ability, _abilities.FindTargetNow(rule.World, rule.Owner, ability, order.Target), Pays: !turnsOff, HasEffect: true, order.IsReaction) { TurnsOff = turnsOff, Rule = rule.Id, Group = Abilities.GroupOf(rule.World, rule.Owner), Item = ItemOf(rule) })
            .Then((Abilities: _abilities, Order: order), static (rule, taken, use) =>
            {
                use.Abilities.CarryOut(rule, rule.Owner, use.Order.Ability.Definition, taken, use.Order.IsReaction);
                // It does not hear of its use any more, but whoever waits for this step asks whether there was one.
                SetState(rule, State(rule) with { Uses = 1 });
                rule.End();
            })
            .IfRefused(_refuseHandler);
    }

    private void Run(RuleContext rule, AbilityRun run)
    {
        EndApproach(rule);
        SetState(rule, State(rule) with { Step = AbilityOrderStep.Runs });
        Approach(rule, run.To, least: null, run.Speed, Parameters(rule).Ability.Definition.TakesPlace, needsSight: false, seenFrom: null, followsStyle: false);
    }

    private void Act(RuleContext rule)
    {
        UseAbility order = Parameters(rule);
        AbilityDefinition ability = order.Ability.Definition;
        if (IsAtAnotherAbility(rule))
        {
            return;
        }
        EntityId replacing = FindReplacing(rule, order, out DefinitionReference<AbilityDefinition> used);
        // Nobody asks again later. The last look of the approach can be a little old, and that of a run asks for no sight.
        if (_abilities.GetSettlesAt(used.Definition) == 0 && _abilities.CheckReach(rule.World, rule.Owner, used.Definition, order.Target, isAtEffect: true, replacing == default ? ItemOf(rule) : default) is { } why)
        {
            if (State(rule).Step == AbilityOrderStep.Runs)
            {
                GoOn(rule, why);
            }
            else
            {
                rule.StartTimer(AbilityOrderTimer.Again, 0);
            }
            return;
        }
        // Whoever has a place keeps it. All others stand still.
        if (!ability.TakesPlace)
        {
            EndApproach(rule);
        }
        if (used.Definition.StandsStill)
        {
            EndWalkOfApproach(rule);
        }
        EntityId item = replacing == default ? ItemOf(rule) : default;
        WeaponSwing? swing = _abilities.DrawSwing(rule.World, rule.Random, rule.Owner, used.Definition);
        AbilityAction action = ActionOf(rule, used, order.Target, item, _abilities.GetTimes(rule.World, rule.Owner, used.Definition, order.Target.Who, swing), State(rule).HasPaid, swing?.Id, _abilities.WorkOutBlows(rule.World, rule.Owner, used.Definition, swing), _abilities.FindSwungWith(rule.World, rule.Owner, used.Definition, swing));
        rule.Attach(new Attach(rule.Owner, action) { Placing = Placing.AtEnd }, out EntityId id).IfRefused(_refuseHandler);
        SetState(rule, State(rule) with { Action = new WeakId(id), Replacing = replacing == default ? default : new WeakId(replacing) });
    }

    /// <summary>What waits to take the place of this use and can be used on its target now, or the default.</summary>
    /// <param name="rule">The order.</param>
    /// <param name="order">What it says.</param>
    /// <param name="used">Gets the ability with which the use is made.</param>
    private EntityId FindReplacing(RuleContext rule, UseAbility order, out DefinitionReference<AbilityDefinition> used)
    {
        used = order.Ability;
        if (State(rule).HasPaid || UseOrders.FindNextUse(rule.World, rule.Owner, out EntityId waiting) is not { } next
            || !_abilities.Orders.Repeats(rule.World, rule.Id, order)
            || (next.OnlyOrdered && rule.World.GetAttachedBy(rule.Id) != default)
            || (next.Of.Count > 0 && !order.Ability.Definition.HasAnyMark(next.Of))
            || CheckStart(rule.World, rule.Owner, next.Ability.Definition, order.Target, item: default, inPlace: true) is not null)
        {
            return default;
        }
        used = next.Ability;
        return waiting;
    }

    private static AbilityAction ActionOf(RuleContext rule, DefinitionReference<AbilityDefinition> ability, AbilityTarget target, EntityId item, in AbilityTimes times, bool hasPaid, DefinitionId? swing, in HarmList<SwungBlow> blows, EntityId swungWith) =>
        rule.World.PerWorld<SharedParameters<ActionValues, AbilityAction>>().Get(new(ability, target, item, times, hasPaid, swing, blows, swungWith));

    private readonly record struct ActionValues(DefinitionReference<AbilityDefinition> Ability, AbilityTarget Target, EntityId Item, AbilityTimes Times, bool HasPaid, DefinitionId? Swing, HarmList<SwungBlow> Blows, EntityId SwungWith) : IMakesParameters<AbilityAction>
    {
        public AbilityAction Make() => new(Ability, Target, Times.WindUp, Times.Lasts, Times.Recovery, HasPaid) { Item = Item, Swing = Swing, Blows = [.. Blows.AsSpan()], SwungWith = SwungWith };
    }

    private static bool IsAtAnotherAbility(RuleContext rule) => rule.World.TryFindRule(rule.Owner, out _, out AbilityAction? _);

    // The approach itself goes on, also that of an order that this one has come between.
    private static void EndWalkOfApproach(RuleContext rule)
    {
        if (rule.World.TryGetWalk(rule.Owner, out CurrentWalk walk) && rule.World.GetAttachedBy(walk.Walk) is var by && rule.World.Exists(by) && rule.World.GetParameters(by) is Approach)
        {
            rule.End(walk.Walk);
        }
    }

    private static void EndApproach(RuleContext rule)
    {
        WeakId approach = State(rule).Approach;
        SetState(rule, State(rule) with { Approach = default, IsInReach = false });
        if (rule.World.TryResolve(approach, out EntityId present))
        {
            rule.End(present);
        }
    }

    private void EndWithTarget(RuleContext rule)
    {
        if (State(rule).Uses > 0)
        {
            rule.End();
        }
        else
        {
            Refuse(rule, Refusal.Gone);
        }
    }

    private void Refuse(RuleContext rule, Refusal why)
    {
        UseAbility order = Parameters(rule);
        // A hold has no kind of its own.
        why = why.Kind == default || why.Condition is not null ? why with { Kind = AbilityReasons.CannotAct } : why;
        rule.Request(_refused, new AbilityRefused(rule.Owner, order.Ability.Id, order.Target, why)).MayBeRefused();
        rule.Fail(why);
    }
}
