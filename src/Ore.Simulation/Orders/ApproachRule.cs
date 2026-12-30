// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

internal sealed class ApproachRule(
    ConditionKind moves,
    ClaimKind<BodyBlocking> blocking,
    ClaimKind<PlaceAround> places,
    ClaimKind<PlaceAround> overlaps,
    ClaimKind<double> attackers,
    ClaimKind<double> coming,
    ConditionKind waiting,
    ConditionKind waitingForTurn,
    TellOperation<ReachChanged> reach,
    RedirectWalkOperation redirect,
    ApproachStyleRule styles,
    float? claimDistance,
    bool hasAttackLimit)
    : Rule<Approach, ApproachState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<WalkEnded>, IReactTo<ClaimLost>,
        IReactToWatched<ClaimReleased>, IReactToTimer<ApproachTimer>, IPartOfOrder
{
    private static readonly Refusal NoPlace = new("nobody can stand there") { Kind = new("ore:no-place") };

    public const string Name = "ore:approach";

    private const float LookSeconds = 0.2f;
    private const float RetrySeconds = 2;

    // Whoever was stopped by others who were on their way, such as a crowd, sees no change once they are gone.
    private const float StoppedSeconds = 20;

    // In metres.
    private const float AtPlace = 0.1f;

    // So much farther away than where they claimed their turn they give it back. A push to and fro across the edge wakes nobody who waits.
    private const float ClaimMargin = 1;

    // Taken off what a blow allows, since the target can go on a step longer than was asked for.
    private const float LandingMargin = 0.1f;

    // Whoever comes nearer by less than this in a look is as near as they get.
    private const float LeastGain = 0.05f;

    // For a target that goes on without a walk, such as one that is steered.
    private const float MostSecondsAhead = 3;

    private const float LeastMetersToNewPath = 0.25f;
    private const float ShareOfWayToNewPath = 0.2f;

    private readonly ConditionKind _moves = moves;
    private readonly ClaimKind<BodyBlocking> _blocking = blocking;
    private readonly ClaimKind<PlaceAround> _places = places;
    private readonly ClaimKind<double> _attackers = attackers;
    private readonly ApproachPlaces _around = new(places, overlaps, attackers);

    // Held on the target by those who come without a turn, so that a pack does not run to the same one from afar. It keeps nobody out.
    private readonly ClaimKind<double> _coming = coming;

    // Held by those who stand between others, so that the next one goes elsewhere. It takes no place from anybody.
    private readonly ClaimKind<PlaceAround> _overlaps = overlaps;

    // Held on the target by those for whom there is no room, so that somebody who has settled can give them some.
    private readonly ConditionKind _waiting = waiting;

    // Held on the target by those who would be above the limit of attackers.
    private readonly ConditionKind _waitingForTurn = waitingForTurn;
    private readonly TellOperation<ReachChanged> _reach = reach;
    private readonly RedirectWalkOperation _redirect = redirect;
    private readonly ApproachStyleRule _styles = styles;
    private readonly float? _claimDistance = claimDistance;
    private readonly bool _hasAttackLimit = hasAttackLimit;

    // The handlers are made once, since a lambda that uses this rule would be made again with each request.
    private Action<RuleContext, Claimed>? _chooseAfterClaim;
    private Action<RuleContext, Refusal>? _waitAfterRefusal;
    private Action<RuleContext, Refusal>? _chooseAfterRefusal;
    private Action<RuleContext, Claimed>? _overlapAfterClaim;
    private Action<RuleContext, Claimed>? _followAfterClaim;
    private Action<RuleContext, Claimed>? _standAfterClaim;
    private Action<RuleContext, Refusal>? _walkRefused;
    private Action<RuleContext, Claimed>? _giveRoomAfterClaim;
    private Action<RuleContext, Refusal>? _stayAfterRefusal;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(Approach parameters) => Lifetime.UntilDown;

    protected internal override string? FindFault(Approach parameters) =>
        parameters is { SeenFrom: not null, NeedsSight: false } ? "'seenFrom' says from where they see, so it needs 'needsSight'." : null;

    protected internal override bool SleepsWhileHeld(Approach parameters) => true;

    protected internal override Refusal? Check(Approach parameters, EntityId owner, WorldView world) =>
        !(parameters.Distance > 0 && float.IsFinite(parameters.Distance)) || !(parameters.Speed > 0 && float.IsFinite(parameters.Speed))
            || !(parameters.Spare >= 0 && float.IsFinite(parameters.Spare))
            || !(parameters.LeastDistance >= 0 && float.IsFinite(parameters.LeastDistance))
            || !(parameters.LandsAfterSeconds >= 0 && float.IsFinite(parameters.LandsAfterSeconds)) || !(parameters.LandsWithin >= 0 && float.IsFinite(parameters.LandsWithin))
            || !(parameters.AttackWeight >= 0 && double.IsFinite(parameters.AttackWeight))
            || parameters.SettleSeconds is { } seconds && !(seconds >= 0 && float.IsFinite(seconds))
            || parameters.OverlapAfterSeconds is { } after && !(after >= 0 && float.IsFinite(after))
            ? Refusal.Mistake("nobody approaches like {Subject}", subject: parameters)
            : parameters.Point is { } point && (parameters.Target != default || parameters.TakesPlace || !BodyBounds.IsFinite(point.Position))
                ? Refusal.Mistake("a point has no places around it and is nobody")
            : owner == parameters.Target ? Refusal.Mistake("nobody approaches themselves")
            : !IsThere(parameters, owner, world) ? Refusal.Gone
            : null;

    public void React(RuleContext rule, in Attached happened)
    {
        rule.StartTimer(ApproachTimer.Look, LookSeconds, repeat: true);
        Begin(rule);
    }

    // The place is still there after a stun. Its walk is not.
    public void React(RuleContext rule, in Awoke happened)
    {
        SetState(rule, State(rule) with { Walk = default, Blow = default, Gap = null });
        if (!IsThere(Parameters(rule), rule.Owner, rule.World))
        {
            rule.Fail(Refusal.Gone);
        }
        else if (State(rule).Step == ApproachStep.Follows)
        {
            Follow(rule);
        }
        else
        {
            Begin(rule);
        }
    }

    public void React(RuleContext rule, in ClaimLost happened)
    {
        if (happened.Kind == _places || happened.Kind == _attackers)
        {
            Wait(rule);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ClaimReleased happened)
    {
        // Without a limit whoever gives back their turn makes room for nobody.
        if (State(rule).Step == ApproachStep.Waits && happened.Rule != rule.Id && (happened.Kind == _places || (_hasAttackLimit && happened.Kind == _attackers)))
        {
            // In the next step, or those who wait could wake each other without end in this one. The others look one step after whoever is nearest.
            rule.StartTimer(ApproachTimer.Retry, IsAnotherNearer(rule) ? 2f / rule.World.TicksPerSecond : 0);
        }
    }

    private bool IsAnotherNearer(RuleContext rule)
    {
        EntityId target = Parameters(rule).Target;
        Vector3 middle = MiddleOf(rule);
        float own = GroundRunner.LengthAlongGround(middle - rule.World.GetPlace(rule.Owner).Position);
        return IsAnyNearer(rule.World, rule.World.GetClaims(target, _waiting), middle, own)
            || IsAnyNearer(rule.World, rule.World.GetClaims(target, _waitingForTurn), middle, own);
    }

    private static bool IsAnyNearer(WorldView world, ReadOnlySpan<HeldClaim> waiting, Vector3 middle, float distance)
    {
        foreach (HeldClaim claim in waiting)
        {
            if (GroundRunner.LengthAlongGround(middle - world.GetPlace(claim.Owner).Position) < distance)
            {
                return true;
            }
        }
        return false;
    }

    public void ReactToTimer(RuleContext rule, ApproachTimer timer, int times)
    {
        if (!IsThere(Parameters(rule), rule.Owner, rule.World))
        {
            rule.Fail(Refusal.Gone);
            return;
        }
        switch (timer)
        {
            case ApproachTimer.Look when State(rule).Step == ApproachStep.Follows:
                Follow(rule);
                break;
            case ApproachTimer.Look when State(rule).Step == ApproachStep.Waits && HasTargetComeNear(rule):
                Begin(rule);
                break;
            case ApproachTimer.Sooner when StandsStill(rule, rule.World.FindAction(rule.Owner)):
                rule.StartTimer(ApproachTimer.Sooner, 0);
                break;
            case ApproachTimer.Sooner when State(rule).Step == ApproachStep.Follows:
                Follow(rule);
                break;
            case ApproachTimer.Blow when State(rule) is { Step: ApproachStep.Follows, Place: not null }:
                GiveRoomAfterBlow(rule);
                break;
            case ApproachTimer.Choice when State(rule).Step == ApproachStep.Chooses:
                TakeChoice(rule);
                break;
            case ApproachTimer.Retry when State(rule).Step == ApproachStep.Waits:
                Begin(rule);
                break;
        }
    }

    public void React(RuleContext rule, in WalkEnded happened)
    {
        ApproachState state = State(rule);
        if (happened.Walk != state.Walk.Target)
        {
            return;
        }
        SetState(rule, state with { Walk = default });
        if (!IsThere(Parameters(rule), rule.Owner, rule.World))
        {
            rule.Fail(Refusal.Gone);
            return;
        }
        // The next look goes on.
        if (state.Step == ApproachStep.Follows && StandsStill(rule, rule.World.FindAction(rule.Owner)))
        {
            return;
        }
        switch (happened.Result)
        {
            case WalkResult.Replaced:
            case WalkResult.Taken when BodyHolders.Find(rule.World, rule.Owner, _moves, own: default) == BodyHolder.Mover:
                rule.Fail(WalkFailure.Taken);
                break;
            case WalkResult.Arrived when state.Step == ApproachStep.Chooses:
                ClaimPlace(rule, rule.World.GetPlace(rule.Owner).Position, hasArrived: true);
                break;
            // From the end of the way a point or a box is not in sight, or too high, and will not be.
            case WalkResult.Arrived when (Parameters(rule).Point is not null || TryGetBox(rule, out _)) && !IsNear(rule, state, MiddleOf(rule)):
                rule.Fail(WalkFailure.NoWay);
                break;
            case WalkResult.Arrived:
                Follow(rule);
                break;
            // Nothing was free, so there is no other place to try.
            case WalkResult.NoPath when state.Stance == ApproachStance.Overlaps:
                rule.Fail(WalkFailure.NoWay);
                break;
            // The target has gone where there is no room on this side of it.
            case WalkResult.NoPath when state is { Step: ApproachStep.Follows, Place: not null }:
                Choose(rule);
                break;
            // From where the way ends they may reach it all the same, such as over a river.
            case WalkResult.NoPath when IsNear(rule, state, MiddleOf(rule)):
                Follow(rule);
                break;
            case WalkResult.NoPath:
                rule.Fail(WalkFailure.NoWay);
                break;
            case WalkResult.StoppedNearGoal when state is { Step: ApproachStep.Follows, Place: not null }:
                if (GroundRunner.LengthAlongGround(state.Place.Value.GetPosition(MiddleOf(rule)) - rule.World.GetPlace(rule.Owner).Position) <= ApproachPlaces.NearPlace)
                {
                    Follow(rule);
                }
                else
                {
                    TryAnother(rule);
                }
                break;
            case WalkResult.StoppedNearGoal or WalkResult.GaveUp when state.Stance == ApproachStance.ComesNear:
                WaitWhereStopped(rule);
                break;
            case WalkResult.StoppedNearGoal or WalkResult.GaveUp:
                TryAnother(rule);
                break;
            // Anything else has moved the body, and the next look goes on from there.
            default:
                if (state.Step == ApproachStep.Chooses)
                {
                    Wait(rule);
                }
                break;
        }
    }

    // Whoever hides from the owner is as good as gone.
    private static bool IsThere(Approach approach, EntityId owner, WorldView world) =>
        approach.Point is not null || (IsThere(approach.Target, world) && world.CanTarget(owner, approach.Target));

    private static bool IsThere(EntityId target, WorldView world) =>
        world.Exists(target) && !world.IsAway(target) && world.TryGetTarget(target, out _);

    private static Approacher Of(RuleContext rule) => new(rule.World, rule.Id, rule.Owner, Parameters(rule));

    private static NavigationPlace PlaceOf(RuleContext rule) => Of(rule).Goal;

    private static bool TryGetBox(RuleContext rule, out TargetShape box) => Of(rule).TryGetBox(out box);

    // There are no places around a box that somebody could claim.
    private static bool TakesPlace(RuleContext rule) => Parameters(rule).TakesPlace && !TryGetBox(rule, out _);

    private static Vector3 MiddleOf(RuleContext rule) => PlaceOf(rule).Position;

    private static bool IsNear(RuleContext rule, in ApproachState state, Vector3 middle) => IsNear(Of(rule), state, middle);

    private static bool IsNear(in Approacher who, in ApproachState state, Vector3 middle)
    {
        Approach approach = who.Approach;
        Vector3 position = who.World.GetPlace(who.Owner).Position;
        return GroundRunner.LengthAlongGround(middle - position) <= approach.Distance + Math.Min(approach.Spare, state.IsInReach ? float.MaxValue : state.Place is null ? AtPlace : ApproachPlaces.NearPlace)
            && Math.Abs(middle.Y - position.Y) <= approach.MaxHeight
            && IsClearFrom(who.World, who.Owner, position, approach, middle);
    }

    /// <summary>Whether somebody who is in reach would still be at a look now.</summary>
    internal static bool IsInReachNow(WorldView world, EntityId rule)
    {
        if (world.GetParameters(rule) is not Approach approach || !world.TryGetState(rule, out ApproachState state))
        {
            return false;
        }
        Approacher who = new(world, rule, world.GetOwner(rule), approach);
        return IsThere(approach, who.Owner, world) && IsNear(who, state, who.Middle)
            // In reach with a gap is whoever gave up to come nearer.
            && (state is { IsInReach: true, Gap: not null } || WillLand(who, who.Middle) || IsAsNearAsBodies(who, who.Middle));
    }

    // Whether the target, as it goes on now, is still where the blow lands by the time it does.
    private static bool WillLand(in Approacher who, Vector3 middle)
    {
        Approach approach = who.Approach;
        return approach.LandsAfterSeconds == 0 || approach.Point is not null
            || FindWayOfTarget(who, approach.LandsAfterSeconds) is var way && (way == default
                || GroundRunner.LengthAlongGround(middle + way - who.World.GetPlace(who.Owner).Position) <= approach.LandsWithin - LandingMargin);
    }

    private static bool IsAsNearAsBodies(in Approacher who, Vector3 middle)
    {
        who.World.TryGetBody(who.Owner, out CylinderShape own);
        who.World.TryGetBody(who.Approach.Target, out CylinderShape other);
        return GroundRunner.LengthAlongGround(middle - who.World.GetPlace(who.Owner).Position) <= own.Radius + other.Radius + AtPlace;
    }

    // How far the target gets in a time if it goes on as now. It stops at the end of its walk.
    private static Vector3 FindWayOfTarget(in Approacher who, float seconds)
    {
        EntityId target = who.Approach.Target;
        if (who.World.GetVelocity(target) == default)
        {
            return default;
        }
        using RentedList<NavigationPlace> course = new();
        float speed = who.World.GetCourse(target, seconds, course.List, withHeights: false);
        return ProjectileAim.GetPointAhead(CollectionsMarshal.AsSpan(course.List), speed * seconds) - course.List[0].Position;
    }

    // Nobody runs beside a target for good: whoever comes no nearer strikes all the same.
    private static bool ComesNearerFirst(RuleContext rule, ref ApproachState state, bool isNear, Vector3 middle)
    {
        Approacher who = Of(rule);
        if (!isNear || WillLand(who, middle) || IsAsNearAsBodies(who, middle))
        {
            if (state.Gap is not null)
            {
                state = state with { Gap = null };
                SetState(rule, state);
            }
            return false;
        }
        float distance = GroundRunner.LengthAlongGround(middle - rule.World.GetPlace(rule.Owner).Position);
        if (state.Gap is not { } gap || rule.Tick - gap.Since >= LookSeconds * rule.World.TicksPerSecond)
        {
            if (state.Gap is { } before && before.Distance - distance < LeastGain)
            {
                // From the farthest, so that a later look finds that they gain again.
                state = state with { Gap = before with { Distance = Math.Max(before.Distance, distance) } };
                SetState(rule, state);
                return false;
            }
            state = state with { Gap = new(distance, rule.Tick) };
            SetState(rule, state);
        }
        return true;
    }

    // During an action of their own order, or of one that has come before it. An order given since then may walk in the recovery.
    private static bool StandsStill(RuleContext rule, EntityId action)
    {
        if (action == default || rule.World.GetParameters(action) is not IStandsStill { StandsStill: true })
        {
            return false;
        }
        EntityId order = rule.World.GetAttachedBy(rule.Id);
        return rule.World.Exists(order) && (order == rule.World.GetAttachedBy(action) || !rule.World.IsAwake(order));
    }

    // They keep their place and their turn, and tell whether the target is in reach.
    private void StandStill(RuleContext rule, in ApproachState state, Vector3 middle)
    {
        if (state.Walk != default)
        {
            EndWalk(rule);
        }
        if (!HoldsPlace(rule))
        {
            rule.Claim(_blocking.On(rule.Owner, BodyBlocking.KeepsPlace)).MayBeRefused();
        }
        if (state.Gap is not null)
        {
            SetState(rule, State(rule) with { Gap = null });
        }
        bool willLand = IsNear(rule, state, middle) && WillLand(Of(rule), middle);
        if (!willLand)
        {
            rule.StartTimer(ApproachTimer.Sooner, 0);
        }
        Tell(rule, willLand);
    }

    // As they look at the target from a place. A point is only asked for from where they are.
    private static bool IsClearFrom(WorldView world, EntityId who, Vector3 place, Approach approach, Vector3 middle) =>
        approach.KeptOffBy == SolidFor.None
            || (approach.SeenFrom is { } start ? start.IsClear(world, who, place, approach.Target, middle)
                : approach.Point is not null ? world.IsClearTo(who, middle, approach.KeptOffBy)
                : approach.SeesHitbox ? world.IsClearFrom(who, place, approach.Target, approach.KeptOffBy)
                : world.IsBodyClearFrom(who, place, approach.Target, approach.KeptOffBy));

    // Whoever could not go on claims nothing, since a release wakes the others who wait.
    private void Begin(RuleContext rule, bool hasTurn = false)
    {
        if (StandsStill(rule, rule.World.FindAction(rule.Owner)))
        {
            Wait(rule);
            rule.StartTimer(ApproachTimer.Retry, LookSeconds);
            return;
        }
        StartRun(rule);
        if (Parameters(rule).Point is not null)
        {
            Choose(rule);
            return;
        }
        SetState(rule, State(rule) with { Middle = MiddleOf(rule) });
        // Those who wait push each other a little apart, and would walk up again each time.
        if (!hasTurn && IsBeyondClaim(rule, State(rule).Stance == ApproachStance.CameNear ? ClaimMargin : 0))
        {
            if (State(rule) is { Step: ApproachStep.Waits, Stance: ApproachStance.ComesNear, Vain: { } vain, VainSince: var since }
                && rule.Tick - since < StoppedSeconds * rule.World.TicksPerSecond && ApproachPlaces.HasSameStanders(Of(rule), vain) && ApproachPlaces.CountBeside(Of(rule)) == State(rule).Beside)
            {
                Wait(rule, wasStopped: true);
                return;
            }
            ComeNear(rule);
            return;
        }
        EntityId target = Parameters(rule).Target;
        if (TakesPlace(rule))
        {
            if (BodyHolders.Find(rule.World, rule.Owner, _moves, own: default) == BodyHolder.Passing)
            {
                Wait(rule);
                return;
            }
            if (!CanStandNearer(rule) && !HasPlaceToTry(rule))
            {
                return;
            }
        }
        SetState(rule, State(rule) with { ClaimedAt = MiddleOf(rule) });
        rule.Claim(_attackers.On(target, Parameters(rule).AttackWeight))
            .Then(_chooseAfterClaim ??= ChooseAfterClaim())
            .IfRefused(_waitAfterRefusal ??= WaitAfterRefusal());
    }

    // Whoever has none waits.
    private bool HasPlaceToTry(RuleContext rule)
    {
        using RentedList<PlaceAround> rented = new();
        _around.FindFree(Of(rule), rented.List);
        if (rented.List.Count == 0)
        {
            WaitForRoom(rule);
            return false;
        }
        if (State(rule).Tried > 0
            && ApproachPlaces.IsInVain(Of(rule), State(rule), ApproachPlaces.LeaveOutTaken(Of(rule), MiddleOf(rule), rented.List), rented.List.Count))
        {
            WaitOrOverlap(rule);
            return false;
        }
        return true;
    }

    // Whether they are nearer than the places around the target and in nobody's way, so that they strike from there. With a target that walks away from them they go along.
    private bool CanStandNearer(RuleContext rule)
    {
        Approach approach = Parameters(rule);
        if (approach.SettleSeconds is null || !TakesPlace(rule))
        {
            return false;
        }
        Approacher who = Of(rule);
        Vector3 middle = who.Middle;
        NavigationPlace place = rule.World.GetPlace(rule.Owner);
        Vector3 position = place.Position;
        float distance = GroundRunner.LengthAlongGround(position - middle);
        return distance < approach.Distance - AtPlace
            && distance >= ApproachPlaces.LeastToStand(who)
            && Vector3.Dot(rule.World.GetVelocity(approach.Target), position - middle) >= 0
            && IsNear(who, State(rule), middle)
            && (WillLand(who, middle) || IsAsNearAsBodies(who, middle))
            && BodyHolders.Find(rule.World, rule.Owner, _moves, State(rule).Walk.Target) == BodyHolder.None
            && _around.StandsFree(who, position)
            // The target can be behind a thin wall.
            && rule.World.TryStandNear(rule.Owner, who.Goal, ref place);
    }

    // For somebody who waits.
    private bool HasTargetComeNear(RuleContext rule)
    {
        Vector3 before = State(rule).Middle;
        Vector3 middle = MiddleOf(rule);
        if (!TakesPlace(rule) || Vector3.Distance(middle, before) <= ApproachPlaces.LeastMove)
        {
            return false;
        }
        SetState(rule, State(rule) with { Middle = middle });
        return IsNearer(middle, before, rule.World.GetPlace(rule.Owner).Position) && CanStandNearer(rule);
    }

    private static bool IsNearer(Vector3 middle, Vector3 before, Vector3 position) =>
        GroundRunner.LengthAlongGround(middle - position) < GroundRunner.LengthAlongGround(before - position);

    private void StandNearer(RuleContext rule)
    {
        Vector3 middle = MiddleOf(rule);
        Vector3 position = rule.World.GetPlace(rule.Owner).Position;
        PlaceAround place = PlaceWhereTheyStand(rule, middle, position);
        Enter(rule, ApproachStep.Follows, place);
        SetState(rule, State(rule) with { Middle = middle, Stance = ApproachStance.Settled });
        rule.Claim(_places.On(Parameters(rule).Target, place))
            .Then(_standAfterClaim ??= StandAfterClaim())
            .IfRefused(_waitAfterRefusal ??= WaitAfterRefusal());
    }

    // Without a turn or a place, which whoever is nearer can have until then.
    private void ComeNear(RuleContext rule)
    {
        EntityId target = Parameters(rule).Target;
        rule.Release(_places, target);
        rule.Release(_attackers, target);
        rule.Claim(_coming.On(target, Parameters(rule).AttackWeight)).MayBeRefused();
        Enter(rule, ApproachStep.Follows, place: null);
        SetState(rule, State(rule) with { Stance = ApproachStance.ComesNear });
        Follow(rule, isNew: BodyHolders.Find(rule.World, rule.Owner, _moves, own: default) != BodyHolder.Passing);
    }

    // The way around the target to a place behind it can lead far away. A throw ends the walk.
    private static bool IsOnTheirWay(RuleContext rule, Vector3 middle) =>
        rule.World.TryGetWalk(rule.Owner, out CurrentWalk walk) && walk.Walk == State(rule).Walk.Target && GroundRunner.LengthAlongGround(middle - State(rule).ClaimedAt) <= ClaimMargin;

    private bool IsBeyondClaim(RuleContext rule, float margin)
    {
        Approach approach = Parameters(rule);
        // The run that belongs to a blow has its turn from the beginning.
        if (approach.Point is not null || !approach.FollowsStyle || (ApproachStyleRule.Find(rule.World, rule.Owner)?.ClaimDistance ?? _claimDistance) is not { } beyond)
        {
            return false;
        }
        // Nobody is in reach without a turn.
        return GroundRunner.LengthAlongGround(MiddleOf(rule) - rule.World.GetPlace(rule.Owner).Position) > approach.Distance + Math.Max(beyond, approach.Spare) + margin;
    }

    // Somebody who stands in the way may stay there.
    private void TryAnother(RuleContext rule)
    {
        SetState(rule, State(rule) with { Tried = State(rule).Tried + 1 });
        Wait(rule);
    }

    // This and Choose also answer a refused claim, which may come once the rule has ended.
    private void Wait(RuleContext rule, ConditionKind? waitsFor = null, bool wasStopped = false)
    {
        if (!rule.Exists(rule.Id))
        {
            return;
        }
        EntityId target = Parameters(rule).Target;
        if (Parameters(rule).Point is null)
        {
            rule.Release(_places, target);
            rule.Release(_attackers, target);
            if (waitsFor != _waiting)
            {
                rule.Release(_waiting, target);
            }
            if (waitsFor != _waitingForTurn)
            {
                rule.Release(_waitingForTurn, target);
            }
            if (waitsFor is not null)
            {
                rule.Claim(waitsFor.On(target)).MayBeRefused();
            }
            if (waitsFor == _waiting)
            {
                // They were held up since there was no room. Once they get some, they first try to go there.
                SetState(rule, State(rule) with { StayedSince = null });
            }
            rule.Watch(target);
        }
        ApproachStance stance = State(rule).Stance is not (ApproachStance.ComesNear or ApproachStance.CameNear) ? default
            : wasStopped ? ApproachStance.ComesNear : ApproachStance.CameNear;
        if (stance != default)
        {
            // They can have stopped in somebody whom they pass through.
            rule.Claim(_blocking.On(rule.Owner, BodyBlocking.MayBeMoved)).MayBeRefused();
        }
        else
        {
            rule.Release(_blocking, rule.Owner);
        }
        rule.StartTimer(ApproachTimer.Retry, RetrySeconds);
        EndWalk(rule);
        Enter(rule, ApproachStep.Waits, place: null);
        SetState(rule, State(rule) with { Stance = stance });
    }

    private void WaitWhereStopped(RuleContext rule)
    {
        NoteVain(rule);
        SetState(rule, State(rule) with { Beside = ApproachPlaces.CountBeside(Of(rule)) });
        Wait(rule, wasStopped: true);
    }

    private void Choose(RuleContext rule)
    {
        if (!rule.Exists(rule.Id))
        {
            return;
        }
        Approach approach = Parameters(rule);
        if (approach.Point is null)
        {
            rule.Release(_coming, approach.Target);
        }
        if (!TakesPlace(rule))
        {
            Enter(rule, ApproachStep.Follows, place: null);
            Follow(rule, isNew: true);
            return;
        }
        if (CanStandNearer(rule))
        {
            StandNearer(rule);
            return;
        }
        NavigationPlace middle = rule.World.GetPlaceOnGround(approach.Target);
        using RentedList<PlaceAround> rented = new();
        List<PlaceAround> free = rented.List;
        _around.FindFree(Of(rule), free);
        if (free.Count == 0)
        {
            WaitForRoom(rule);
            return;
        }
        if (ApproachPlaces.IsInVain(Of(rule), State(rule), ApproachPlaces.LeaveOutTaken(Of(rule), middle.Position, free), free.Count))
        {
            WaitOrOverlap(rule);
            return;
        }
        if (State(rule).Tried >= free.Count)
        {
            SetState(rule, State(rule) with { Tried = 0 });
            NoteVain(rule);
        }
        free.RemoveRange(0, State(rule).Tried);
        rule.Release(_places, approach.Target);
        SetState(rule, State(rule) with { Middle = middle.Position });
        Enter(rule, ApproachStep.Chooses, place: null);
        using RentedList<NavigationPlace> goals = new();
        for (int index = 0; index < free.Count; index++)
        {
            goals.List.Add(middle with { Position = free[index].GetPosition(middle.Position) });
        }
        WalkTo(rule, CollectionsMarshal.AsSpan(goals.List), range: 0);
        rule.StartTimer(ApproachTimer.Choice, 0);
    }

    // Somebody has come to stand in the place that they are on the way to, and another one is open. Each such change needs somebody who has
    // come to stand, so it ends, and two who walk are never in the place of each other.
    private bool HasToChooseAnew(RuleContext rule, Vector3 middle, Vector3 goal)
    {
        Approacher who = Of(rule);
        if (!ApproachPlaces.IsTaken(who, goal) || ApproachPlaces.HasSameStanders(who, State(rule).Vain, isOnTheWay: true))
        {
            return false;
        }
        if (_around.HasOpenPlace(who, middle))
        {
            return true;
        }
        NoteVain(rule, isOnTheWay: true);
        return false;
    }

    private static void NoteVain(RuleContext rule, bool isOnTheWay = false) =>
        SetState(rule, State(rule) with { Vain = ApproachPlaces.FindStanders(Of(rule), isOnTheWay), VainSince = rule.Tick });

    // Whether those who stand around the target leave no way to the place. The walk has to look for one again after they were noted, or somebody who
    // leaves in between, or a door that opens, would be missed for good. Whoever still comes nearer goes on up to them.
    private static bool IsShutOff(RuleContext rule, EntityId walk, Vector3 goal)
    {
        if (!rule.World.FindsNoWay(walk, out bool isStuck))
        {
            return false;
        }
        bool isOnTheWay = ApproachPlaces.IsTaken(Of(rule), goal);
        if (!ApproachPlaces.HasSameStanders(Of(rule), State(rule).Vain, isOnTheWay))
        {
            NoteVain(rule, isOnTheWay);
            return false;
        }
        return isStuck && rule.Tick - State(rule).VainSince > LocalPathPlanner.SecondsAfterFailure * rule.World.TicksPerSecond;
    }

    private void WaitForRoom(RuleContext rule)
    {
        if (rule.World.GetClaims(Parameters(rule).Target, _places).IsEmpty)
        {
            rule.Fail(NoPlace);
        }
        else
        {
            WaitOrOverlap(rule);
        }
    }

    private void WaitOrOverlap(RuleContext rule)
    {
        long since = State(rule).WaitsSince ?? rule.Tick;
        SetState(rule, State(rule) with { WaitsSince = since });
        if (OverlapAfterSecondsOf(rule) is not { } seconds)
        {
            Wait(rule, _waiting);
            return;
        }
        float left = seconds - ((rule.Tick - since) / (float)rule.World.TicksPerSecond);
        if (left <= 0)
        {
            SetState(rule, State(rule) with { ClaimedAt = MiddleOf(rule) });
            rule.Claim(_attackers.On(Parameters(rule).Target, Parameters(rule).AttackWeight))
                .Then(_overlapAfterClaim ??= OverlapAfterClaim())
                .IfRefused(_waitAfterRefusal ??= WaitAfterRefusal());
            return;
        }
        Wait(rule, _waiting);
        if (left < RetrySeconds)
        {
            rule.StartTimer(ApproachTimer.Retry, left);
        }
    }

    private static float? OverlapAfterSecondsOf(RuleContext rule) =>
        Parameters(rule).OverlapAfterSeconds
            ?? (Parameters(rule).FollowsStyle ? ApproachStyleRule.Find(rule.World, rule.Owner)?.OverlapAfterSeconds : null);

    private void Overlap(RuleContext rule)
    {
        if (!rule.Exists(rule.Id))
        {
            return;
        }
        rule.Release(_coming, Parameters(rule).Target);
        PlaceAround place = _around.FindPlaceBetweenOthers(Of(rule));
        SetState(rule, State(rule) with { Middle = MiddleOf(rule) });
        rule.Release(_places, Parameters(rule).Target);
        Enter(rule, ApproachStep.Follows, place);
        SetState(rule, State(rule) with { Stance = ApproachStance.Overlaps });
        // It lands before the next one looks for a gap.
        rule.Claim(_overlaps.On(Parameters(rule).Target, place)).MayBeRefused();
        WalkToPlace(rule, place);
    }

    private void WalkToPlace(RuleContext rule, in PlaceAround place) =>
        WalkTo(rule, [PlaceOf(rule) with { Position = place.GetPosition(State(rule).Middle) }], range: 0);

    private void TakeChoice(RuleContext rule)
    {
        if (!rule.World.TryGetWalk(rule.Owner, out CurrentWalk walk) || walk.Walk != State(rule).Walk.Target || walk.Goal is not { } goal)
        {
            rule.StartTimer(ApproachTimer.Choice, 0);
            return;
        }
        ClaimPlace(rule, goal.Position);
    }

    private void ClaimPlace(RuleContext rule, Vector3 position, bool hasArrived = false)
    {
        Approach approach = Parameters(rule);
        rule.World.TryGetBody(rule.Owner, out CylinderShape body);
        PlaceAround place = _around.FitBesideOthers(Of(rule), State(rule).Middle, PlaceAround.Toward(State(rule).Middle, position, approach.Distance, body.Radius + ApproachPlaces.SpareRoom), hasArrived);
        rule.Claim(_places.On(approach.Target, place))
            .Then(_followAfterClaim ??= FollowAfterClaim())
            // Somebody else has chosen it in the same step.
            .IfRefused(_chooseAfterRefusal ??= ChooseAfterRefusal());
    }

    // Somebody else can have the place that they did not get to. Only a place that is free now wakes those who wait.
    private PlaceAround ClaimWhereTheyStand(RuleContext rule, Vector3 middle, Vector3 before, Vector3 position)
    {
        EntityId target = Parameters(rule).Target;
        PlaceAround place = PlaceWhereTheyStand(rule, middle, position);
        if (GroundRunner.LengthAlongGround(place.GetPosition(middle) - before) >= 2 * place.Radius)
        {
            rule.Release(_places, target);
        }
        rule.Claim(_places.On(target, place)).MayBeRefused();
        return place;
    }

    private static PlaceAround PlaceWhereTheyStand(RuleContext rule, Vector3 middle, Vector3 position)
    {
        rule.World.TryGetBody(rule.Owner, out CylinderShape body);
        return PlaceAround.Toward(middle, position, Parameters(rule).Distance, body.Radius + ApproachPlaces.SpareRoom) with { StandsThere = true };
    }

    // Whoever stands there may leave gaps on both sides that are too narrow, where one more would fit if they stood elsewhere.
    // They go there only if somebody waits for room, and not in the middle of a blow. Gives whether they do.
    private bool LooksForRoomToGive(RuleContext rule)
    {
        ApproachState state = State(rule);
        if (state.Blow != default || !IsRoomWanted(rule))
        {
            return false;
        }
        EntityId blow = rule.World.FindAction(rule.Owner);
        if (blow == default)
        {
            return TryGiveRoom(rule);
        }
        if (_around.FindPlaceThatGivesRoom(Of(rule)) is null)
        {
            SetState(rule, state with { Ring = _around.RingOf(Of(rule)) });
            return false;
        }
        SetState(rule, state with { Blow = new WeakId(blow) });
        rule.StartTimer(ApproachTimer.Blow, 0);
        return false;
    }

    // The next blow may begin in the step in which the last one ends.
    private void GiveRoomAfterBlow(RuleContext rule)
    {
        EntityId blow = rule.World.FindAction(rule.Owner);
        bool isWanted = IsRoomWanted(rule) && !rule.World.TryGetWalk(rule.Owner, out _);
        if (isWanted && blow != default && new WeakId(blow) == State(rule).Blow)
        {
            rule.StartTimer(ApproachTimer.Blow, 0);
            return;
        }
        SetState(rule, State(rule) with { Blow = default });
        if (isWanted && !StandsStill(rule, blow))
        {
            TryGiveRoom(rule);
        }
    }

    // As long as the others do the same as at the last try, on the same ground, another one would end like it.
    private bool IsRoomWanted(RuleContext rule) =>
        rule.World.Has(Parameters(rule).Target, _waiting) && State(rule).Ring != _around.RingOf(Of(rule))
        && ApproachStyleRule.Find(rule.World, rule.Owner) is not { GivesRoom: false };

    private bool TryGiveRoom(RuleContext rule)
    {
        SetState(rule, State(rule) with { Ring = _around.RingOf(Of(rule)) });
        if (_around.FindPlaceThatGivesRoom(Of(rule)) is not { } place)
        {
            return false;
        }
        EntityId target = Parameters(rule).Target;
        // Whoever waits hears of the release.
        rule.Release(_places, target);
        rule.Claim(_places.On(target, place))
            .Then(_giveRoomAfterClaim ??= GiveRoomAfterClaim())
            .IfRefused(_stayAfterRefusal ??= StayAfterRefusal());
        return true;
    }

    // A new order takes the body from whatever walks or steers it, and later that takes it from the order.
    private void Follow(RuleContext rule, bool isNew = false)
    {
        Approach approach = Parameters(rule);
        ApproachState state = State(rule);
        Vector3 middle = MiddleOf(rule);
        Vector3 position = rule.World.GetPlace(rule.Owner).Position;
        switch (isNew ? BodyHolder.None : BodyHolders.Find(rule.World, rule.Owner, _moves, state.Walk.Target))
        {
            case BodyHolder.Mover:
                rule.Fail(WalkFailure.Taken);
                return;
            case BodyHolder.Passing:
                return;
        }
        EntityId action = rule.World.FindAction(rule.Owner);
        if (StandsStill(rule, action))
        {
            StandStill(rule, state, middle);
            return;
        }
        if (state.Stance == ApproachStance.ComesNear)
        {
            if (!IsBeyondClaim(rule, margin: 0))
            {
                Begin(rule);
                return;
            }
        }
        else if (action == default && IsBeyondClaim(rule, ClaimMargin) && !IsOnTheirWay(rule, middle))
        {
            ComeNear(rule);
            return;
        }
        bool hasMoved = Vector3.Distance(middle, state.Middle) > ApproachPlaces.LeastMove;
        bool hasComeNear = hasMoved && IsNearer(middle, state.Middle, position);
        bool isTooNear = hasMoved && GroundRunner.LengthAlongGround(middle - position) < ApproachPlaces.LeastToStand(Of(rule));
        if (hasMoved)
        {
            state = state with { Middle = middle, Ring = null };
            SetState(rule, state);
        }
        // They only gave up a place of their own for as long as they strike from there.
        if (state is { Stance: ApproachStance.Overlaps, IsInReach: true } && !IsNear(rule, state, middle))
        {
            Begin(rule, hasTurn: true);
            return;
        }
        Vector3 goal = state.Place?.GetPosition(middle) ?? middle;
        float wayLeft = GroundRunner.LengthAlongGround(goal - position);
        bool isNear = IsNear(rule, state, middle);
        bool comesNearer = ComesNearerFirst(rule, ref state, isNear, middle);
        bool isWalking = rule.World.TryGetWalk(rule.Owner, out CurrentWalk walk);
        if (state is { Place: not null, Stance: not ApproachStance.Overlaps })
        {
            bool wasSettled = state.Stance == ApproachStance.Settled;
            state = NoteStay(rule, state, isStuck: isNear && isWalking && wayLeft > ApproachPlaces.NearPlace, staysSettled: isNear && !isTooNear, position);
            if (hasComeNear && state.Stance == ApproachStance.AtPlace && !comesNearer && CanStandNearer(rule))
            {
                state = state with { Stance = ApproachStance.Settled };
            }
            bool isSettled = state.Stance == ApproachStance.Settled;
            if (isSettled && !wasSettled)
            {
                state = state with { Place = ClaimWhereTheyStand(rule, middle, goal, position) };
            }
            SetState(rule, state);
            if (isNear && !comesNearer && state.IsInReach && !isWalking && !hasMoved && (isSettled ? wasSettled : wayLeft <= ApproachPlaces.NearPlace) && LooksForRoomToGive(rule))
            {
                return;
            }
            if (wasSettled && !isSettled && state.Place is { } own && _around.IsShared(Of(rule), own) && _around.HasOpenPlace(Of(rule), middle))
            {
                Choose(rule);
                return;
            }
        }
        // Within reach they settle instead, and the places around a target that walks on lie elsewhere at the next look.
        if (state is { Place: not null, Stance: not ApproachStance.Overlaps } && isWalking && !isNear && !hasMoved && HasToChooseAnew(rule, middle, goal))
        {
            Choose(rule);
            return;
        }
        // Whoever is near enough settles instead.
        if (state is { Place: not null, Stance: not ApproachStance.Overlaps } or { Stance: ApproachStance.ComesNear }
            && isWalking && walk.Walk == state.Walk.Target && !hasMoved && !(isNear && approach.SettleSeconds is not null) && IsShutOff(rule, walk.Walk, goal))
        {
            if (state.Stance == ApproachStance.ComesNear)
            {
                WaitWhereStopped(rule);
            }
            else
            {
                TryAnother(rule);
            }
            return;
        }
        // Around a target that walks on nobody is ever at their place.
        bool goesOn = approach.LandsAfterSeconds > 0 && rule.World.GetVelocity(approach.Target) != default;
        bool isInReach = isNear && !comesNearer && (state.IsInReach || state.Place is null || wayLeft <= ApproachPlaces.NearPlace || hasMoved || state.Stance == ApproachStance.Settled || goesOn);
        // Whoever has settled and could come no nearer strikes, and runs on after the target until then.
        bool goesAfter = comesNearer || state is { Stance: ApproachStance.Settled, Gap: not null };
        bool isThere = !goesAfter && (state.Place is null ? isInReach : state.Stance == ApproachStance.Settled || wayLeft <= (isWalking ? AtPlace : ApproachPlaces.NearPlace));
        bool cutsOff = !goesAfter && !isThere && approach.FollowsStyle && approach.Point is null && rule.World.GetVelocity(approach.Target) != default
            && ApproachStyleRule.Find(rule.World, rule.Owner) is { CutsOff: true };
        Vector3 lead = isThere ? default : goesAfter ? FindLeadToLand(rule, goal, middle, position) : FindLead(rule, goal - position, cutsOff);
        bool startsToRun = !isThere && StartRun(rule);
        if (isThere)
        {
            if (state.Stance == ApproachStance.GivesRoom)
            {
                SetState(rule, State(rule) with { Stance = ApproachStance.AtPlace });
            }
            if (state.Place is null || state.Stance == ApproachStance.Settled)
            {
                EndWalk(rule);
            }
            if (!rule.World.TryGetWalk(rule.Owner, out _) && !HoldsPlace(rule))
            {
                rule.Claim(_blocking.On(rule.Owner, BodyBlocking.KeepsPlace)).MayBeRefused();
            }
        }
        else if (TryGetBox(rule, out TargetShape box))
        {
            if (!isWalking || walk.Walk != state.Walk.Target || startsToRun || (approach.TakesPlace && walk.Goal is { } place && IsOccupied(rule, box, place.Position)))
            {
                WalkToBox(rule, box);
            }
        }
        // A walk that somebody else has begun, such as a scene, may lead to the same place, and would count as theirs at the next look.
        else if (!isWalking
            || walk.Walk != state.Walk.Target
            || walk.Goal is not { } present
            || startsToRun
            || LeadsElsewhere(present.Position, goal, lead, goesAfter || cutsOff, Math.Max(LeastMetersToNewPath, ShareOfWayToNewPath * wayLeft)))
        {
            rule.World.TryGetBody(rule.Owner, out CylinderShape body);
            CylinderShape other = default;
            if (approach.Point is null)
            {
                rule.World.TryGetBody(approach.Target, out other);
            }
            // Whoever cuts off without a place goes on up to the meeting point, where the target can have come to stand.
            float range = state.Place is not null ? 0
                : cutsOff || (approach.KeptOffBy != SolidFor.None && state.Stance != ApproachStance.ComesNear) ? Math.Min(approach.Distance, body.Radius + other.Radius + AtPlace)
                : approach.Distance;
            NavigationPlace to = PlaceOf(rule) with { Position = goal };
            NavigationPlace ahead = to with { Position = goal + lead };
            if (ahead != to && rule.World.TryStandNear(rule.Owner, cutsOff ? PlaceOf(rule) with { Position = middle + lead } : PlaceOf(rule), ref ahead))
            {
                to = ahead;
            }
            if (isWalking && walk.Walk == state.Walk.Target)
            {
                if (state.Stance != ApproachStance.Overlaps)
                {
                    rule.Release(_blocking, rule.Owner);
                }
                rule.Request(_redirect, new WalkRedirect(rule.Owner, walk.Walk, to, range, SpeedOf(rule))).MayBeRefused();
            }
            else
            {
                WalkTo(rule, [to], range);
            }
        }
        if (isInReach && state.Stance != ApproachStance.Overlaps && (state.Tried > 0 || state.WaitsSince is not null))
        {
            SetState(rule, State(rule) with { Tried = 0, WaitsSince = null });
        }
        if (!isInReach && goesOn)
        {
            LookAsItLands(rule, middle);
        }
        Tell(rule, isInReach);
    }

    // Whoever stands during a blow loses ground with each step that they begin it later than they could.
    private static void LookAsItLands(RuleContext rule, Vector3 middle)
    {
        Approach approach = Parameters(rule);
        Vector3 way = middle - rule.World.GetPlace(rule.Owner).Position;
        float beyond = Math.Max(
            GroundRunner.LengthAlongGround(way) - approach.Distance - Math.Min(approach.Spare, ApproachPlaces.NearPlace),
            GroundRunner.LengthAlongGround(way + FindWayOfTarget(Of(rule), approach.LandsAfterSeconds)) - approach.LandsWithin + LandingMargin);
        float gain = SpeedOf(rule) - (Vector3.Dot(rule.World.GetVelocity(approach.Target), way) / Math.Max(way.Length(), AtPlace));
        if (beyond > 0 && beyond < gain * LookSeconds)
        {
            rule.StartTimer(ApproachTimer.Sooner, beyond / gain);
        }
    }

    // How far a target that walks away takes the place along until the next look. Whoever goes to where the place is now arrives behind it each time.
    // A target that is thrown or carried has no velocity of its own, and leads nobody.
    private static Vector3 FindLead(RuleContext rule, Vector3 way, bool cutsOff)
    {
        Approach approach = Parameters(rule);
        Vector3 velocity = rule.World.GetVelocity(approach.Target);
        bool walksAway = State(rule).Place is not null && Vector3.Dot(velocity, way) > 0;
        float seconds = !walksAway ? 0 : approach.LandsAfterSeconds > 0 ? approach.LandsAfterSeconds + LookSeconds : LookSeconds;
        return cutsOff ? FindWayToMeet(rule, way, seconds)
            : approach.LandsAfterSeconds > 0 && walksAway ? FindWayOfTarget(Of(rule), seconds)
            : velocity * seconds;
    }

    // How far the target gets on its walk until somebody who goes straight to it is there, or has it within reach if they take no place, or to the end of the walk if they never are before.
    private static Vector3 FindWayToMeet(RuleContext rule, Vector3 way, float leastSeconds)
    {
        using RentedList<NavigationPlace> course = new();
        float speed = rule.World.GetCourse(Parameters(rule).Target, MostSecondsAhead, course.List, withHeights: false);
        float own = rule.World.TryGetWalk(rule.Owner, out CurrentWalk walk) && walk.Walk == State(rule).Walk.Target ? walk.Speed : SpeedOf(rule);
        float reach = Parameters(rule).TakesPlace ? 0 : Parameters(rule).Distance;
        Vector3 start = course.List[0].Position;
        float before = 0;
        for (int index = 1; index < course.List.Count; index++)
        {
            Vector3 from = course.List[index - 1].Position;
            Vector3 part = course.List[index].Position - from;
            float length = part.Length();
            if (FindMeeting(way + from - start, part / Math.Max(length, float.Epsilon), reach + (own / speed * before), own / speed) is { } meters && meters <= length)
            {
                before += meters;
                break;
            }
            before += length;
        }
        return ProjectileAim.GetPointAhead(CollectionsMarshal.AsSpan(course.List), Math.Max(before, speed * leastSeconds)) - start;
    }

    // The least x for which |way + x * heading| is no more than near + share * x, or null if there is none.
    private static float? FindMeeting(Vector3 way, Vector3 heading, float near, float share)
    {
        way.Y = heading.Y = 0;
        float a = heading.LengthSquared() - (share * share);
        float half = Vector3.Dot(way, heading) - (share * near);
        float c = way.LengthSquared() - (near * near);
        if (c <= 0)
        {
            return 0;
        }
        float root = (half * half) - (a * c);
        // This form of the solution stands an a of 0, where both are as fast.
        return root >= 0 && MathF.Sqrt(root) - half is > 0 and var divisor ? c / divisor : null;
    }

    // Whoever is near enough for a blow that would not land goes to the nearest point from which it does, whichever place is theirs. A look later it still has to be ahead of them.
    private static Vector3 FindLeadToLand(RuleContext rule, Vector3 goal, Vector3 middle, Vector3 position)
    {
        Vector3 later = middle + FindWayOfTarget(Of(rule), Parameters(rule).LandsAfterSeconds + LookSeconds);
        Vector3 outward = (position - later) with { Y = 0 };
        return later + (outward * (Parameters(rule).Distance / Math.Max(outward.Length(), AtPlace))) - goal;
    }

    // A walk to where the place is now is as good as one to where it will be, so that nobody asks for a new way at each look.
    private static bool LeadsElsewhere(Vector3 present, Vector3 goal, Vector3 lead, bool hasToLead, float most) =>
        (hasToLead || Vector3.Distance(present, goal) > most) && Vector3.Distance(present, goal + lead) > most;

    private static float SpeedOf(RuleContext rule) => State(rule).RunSpeed ?? Parameters(rule).Speed;

    // True if they have just begun.
    private bool StartRun(RuleContext rule)
    {
        ApproachState state = State(rule);
        if (!Parameters(rule).FollowsStyle
            || state.RunSpeed is not null
            || ApproachStyleRule.Find(rule.World, rule.Owner) is not { RunsWithin: { } within, RunSpeed: { } speed }
            || GroundRunner.LengthAlongGround(MiddleOf(rule) - rule.World.GetPlace(rule.Owner).Position) >= within)
        {
            return false;
        }
        SetState(rule, state with { RunSpeed = _styles.GetRunSpeed(rule.World, rule.Owner, speed) ?? ReportNoSpeed(rule, speed) });
        return true;
    }

    // Text only for a fault in what content asks for.
    [IgnoreAllocation]
    private static float ReportNoSpeed(RuleContext rule, Formula formula)
    {
        rule.ReportError($"'{formula}' gives no speed above 0, so they do not run.");
        return Parameters(rule).Speed;
    }

    // It never moves, so its places are looked for only at the beginning, and again when somebody else has come to stand at the one that was chosen.
    private void WalkToBox(RuleContext rule, in TargetShape box)
    {
        const float MostAway = 0.5f;
        WorldView world = rule.World;
        Approach approach = Parameters(rule);
        world.TryGetBody(rule.Owner, out CylinderShape body);
        float beyond = Math.Clamp((approach.Distance - body.Radius) / 2, 0, MostAway);
        using RentedList<NavigationPlace> goals = new();
        goals.List.AddRange(FindPlacesBefore(world, rule.Owner, approach, box, body.Radius + beyond));
        if (goals.List.Count == 0)
        {
            goals.List.Add(PlaceOf(rule));
        }
        else if (approach.TakesPlace)
        {
            for (int index = goals.List.Count - 1; index >= 0; index--)
            {
                if (IsOccupied(rule, box, goals.List[index].Position))
                {
                    goals.List.RemoveAt(index);
                }
            }
            if (goals.List.Count == 0)
            {
                Wait(rule);
                return;
            }
            LeaveOutTried(rule, goals.List);
        }
        EndWalk(rule);
        WalkTo(rule, CollectionsMarshal.AsSpan(goals.List), approach.KeptOffBy != SolidFor.None || approach.TakesPlace ? 0 : Math.Max(0, approach.Distance - body.Radius - beyond));
    }

    // Others can shut off the nearest place without standing at it.
    private static void LeaveOutTried(RuleContext rule, List<NavigationPlace> goals)
    {
        int tried = State(rule).Tried;
        if (tried >= goals.Count)
        {
            SetState(rule, State(rule) with { Tried = 0 });
            return;
        }
        Vector3 position = rule.World.GetPlace(rule.Owner).Position;
        for (; tried > 0; tried--)
        {
            int nearest = 0;
            for (int index = 1; index < goals.Count; index++)
            {
                nearest = GroundRunner.LengthAlongGround(goals[index].Position - position) < GroundRunner.LengthAlongGround(goals[nearest].Position - position) ? index : nearest;
            }
            goals.RemoveAt(nearest);
        }
    }

    // Before a box nobody claims a place, so whoever stands there has it.
    private static bool IsOccupied(RuleContext rule, in TargetShape box, Vector3 position)
    {
        WorldView world = rule.World;
        world.TryGetBody(rule.Owner, out CylinderShape body);
        using RentedList<EntityId> near = new();
        world.FindNear(position, 2 * body.Radius, near.List);
        near.List.Remove(rule.Owner);
        foreach (EntityId other in near.List)
        {
            world.TryGetBody(other, out CylinderShape shape);
            if (!world.TryGetWalk(other, out _)
                && box.GetDistanceAlongGround(world.GetPlace(other).Position, shape.Radius) <= Parameters(rule).Distance
                && GroundRunner.LengthAlongGround(world.GetPlace(other).Position - position) < body.Radius + shape.Radius - ApproachPlaces.Touch)
            {
                return true;
            }
        }
        return false;
    }

    // Once for each walk to a box.
    [IgnoreAllocation]
    private static IReadOnlyList<NavigationPlace> FindPlacesBefore(WorldView world, EntityId who, Approach approach, TargetShape box, float away) =>
        PlacesAlongEdge.Find(world, who, box.Box, box.Bottom, PlacesAlongEdge.Around(box.Box, box.Bottom, away), place =>
            box.GetDistanceAlongGround(place, 0) <= approach.Distance
                && Math.Abs(box.Bottom.Y - place.Y) <= approach.MaxHeight
                && IsClearFrom(world, who, place, approach, box.Middle));

    // Others who stand at their places can shut somebody in beside the target, whose own place is then out of their reach and the target is not.
    private ApproachState NoteStay(RuleContext rule, in ApproachState state, bool isStuck, bool staysSettled, Vector3 position)
    {
        if (state.Stance == ApproachStance.Settled && staysSettled)
        {
            return state;
        }
        ApproachStance unsettled = state.Stance == ApproachStance.Settled ? ApproachStance.AtPlace : state.Stance;
        if (!isStuck || Parameters(rule).SettleSeconds is not { } seconds)
        {
            return state with { StayedSince = null, Stance = unsettled };
        }
        if (state.Stance == ApproachStance.GivesRoom)
        {
            seconds = MathF.Max(seconds, RetrySeconds);
        }
        if (seconds == 0)
        {
            return state with { Stance = _around.StandsFree(Of(rule), position) ? ApproachStance.Settled : unsettled };
        }
        // Whoever comes on at half their speed is not held up.
        return state.StayedSince is not { } since || GroundRunner.LengthAlongGround(position - state.StayedAt) > MathF.Max(ApproachPlaces.LeastMove, 0.5f * Parameters(rule).Speed * seconds)
            ? state with { StayedAt = position, StayedSince = rule.Tick, Stance = unsettled }
            : state with { Stance = rule.Tick - since >= seconds * rule.World.TicksPerSecond && _around.StandsFree(Of(rule), position) ? ApproachStance.Settled : unsettled };
    }

    private bool HoldsPlace(RuleContext rule)
    {
        ReadOnlySpan<HeldClaim> claims = rule.World.GetClaims(rule.Owner, _blocking);
        for (int index = 0; index < claims.Length; index++)
        {
            if (claims[index].Rule == rule.Id)
            {
                // Whoever waited can come into reach without a walk.
                return rule.World.GetClaimValues(rule.Owner, _blocking)[index] != BodyBlocking.MayBeMoved;
            }
        }
        return false;
    }

    private void WalkTo(RuleContext rule, ReadOnlySpan<NavigationPlace> goals, float range)
    {
        bool overlaps = State(rule).Stance == ApproachStance.Overlaps;
        if (overlaps)
        {
            rule.Claim(_blocking.On(rule.Owner, BodyBlocking.NotInTheWay)).MayBeRefused();
        }
        else
        {
            rule.Release(_blocking, rule.Owner);
        }
        Approach approach = Parameters(rule);
        rule.World.TryGetBody(rule.Owner, out CylinderShape body);
        // Whoever stands within reach, on this side of the ring, is where somebody has to stand.
        float pushRange = approach.TakesPlace ? approach.Distance + (2 * body.Radius) : 0;
        rule.Attach(new Attach(rule.Owner, WalkTo(goals, approach, SpeedOf(rule), range, pushRange, overlaps)) { Lasts = Lasts.WhileAwake }, out EntityId walk)
            .IfRefused(_walkRefused ??= WalkRefused());
        SetState(rule, State(rule) with { Walk = new WeakId(walk) });
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Walk WalkTo(ReadOnlySpan<NavigationPlace> goals, Approach approach, float speed, float range, float pushRange, bool overlaps) =>
        new(goals, speed, range) { IgnoresOthers = overlaps, AllowsPartialPath = !approach.TakesPlace && approach.KeptOffBy != SolidFor.None, GoalPushRange = pushRange };

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Claimed> ChooseAfterClaim() => (rule, _) => Choose(rule);

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Refusal> WaitAfterRefusal() => (rule, refusal) => Wait(rule, refusal.Claim?.Kind == _attackers ? _waitingForTurn : null);

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Claimed> OverlapAfterClaim() => (rule, _) => Overlap(rule);

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Claimed> FollowAfterClaim() => (rule, _) =>
    {
        // Another walk, which theirs has taken the body from, can have kept them from it before.
        if (CanStandNearer(rule))
        {
            StandNearer(rule);
            return;
        }
        Enter(rule, ApproachStep.Follows, _around.ClaimedPlace(Of(rule)));
        Follow(rule);
    };

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Claimed> StandAfterClaim() => (rule, _) => Follow(rule);

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Refusal> ChooseAfterRefusal() => (rule, _) => Choose(rule);

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Claimed> GiveRoomAfterClaim() => (rule, _) =>
    {
        SetState(rule, State(rule) with { Place = _around.ClaimedPlace(Of(rule)), StayedSince = null, Stance = ApproachStance.GivesRoom });
        Follow(rule);
    };

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Refusal> StayAfterRefusal() => (rule, _) =>
    {
        if (rule.Exists(rule.Id))
        {
            Vector3 position = rule.World.GetPlace(rule.Owner).Position;
            SetState(rule, State(rule) with { Place = ClaimWhereTheyStand(rule, MiddleOf(rule), position, position) });
        }
    };

    // Each handler is made once for each rule, and kept.
    [IgnoreAllocation]
    private Action<RuleContext, Refusal> WalkRefused() => (rule, refusal) =>
    {
        SetState(rule, State(rule) with { Walk = default });
        if (refusal.Claim?.Kind != _moves)
        {
            rule.Fail(refusal);
        }
        else if (State(rule).Step == ApproachStep.Chooses)
        {
            Wait(rule);
        }
    };

    private static void EndWalk(RuleContext rule)
    {
        if (rule.Exists(State(rule).Walk.Target))
        {
            rule.End(State(rule).Walk.Target);
        }
        SetState(rule, State(rule) with { Walk = default });
    }

    private void Enter(RuleContext rule, ApproachStep step, PlaceAround? place)
    {
        if (State(rule).Stance == ApproachStance.Overlaps)
        {
            rule.Release(_overlaps, Parameters(rule).Target);
            rule.Release(_blocking, rule.Owner);
        }
        SetState(rule, State(rule) with { Step = step, Place = place, Stance = default, Blow = default, Ring = null, Gap = null });
        if (step != ApproachStep.Follows)
        {
            Tell(rule, isInReach: false);
        }
        if (step != ApproachStep.Waits)
        {
            if (Parameters(rule).Point is null)
            {
                rule.StopWatching(Parameters(rule).Target);
                rule.Release(_waiting, Parameters(rule).Target);
                rule.Release(_waitingForTurn, Parameters(rule).Target);
            }
            rule.StopTimer(ApproachTimer.Retry);
        }
    }

    private void Tell(RuleContext rule, bool isInReach)
    {
        if (State(rule).IsInReach != isInReach)
        {
            SetState(rule, State(rule) with { IsInReach = isInReach });
            rule.Request(_reach, new ReachChanged(rule.Owner, rule.Id, Parameters(rule).Target, isInReach)).MayBeRefused();
        }
    }
}
