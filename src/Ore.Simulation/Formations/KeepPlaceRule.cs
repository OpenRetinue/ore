// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Formations;

internal enum KeepPlaceTimer
{
    Look,

    /// <summary>They ask again whether it is their turn to search.</summary>
    Turn,

    /// <summary>They have searched and wait for the leader, and do not search again before it is over.</summary>
    Searched,
}

internal sealed class KeepPlaceRule(StackId line, ConditionKind moves, FormationOptions options, TurnKind searches)
    : Rule<KeepPlace, OrderedWalk>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<WalkEnded>, IReactTo<RideBegan>, IReactToTimer<KeepPlaceTimer>
{
    private static readonly Refusal OnTheirWay = new("they are on their way to their place") { Kind = new("ore:same-as-present") };
    private static readonly Refusal NoPlaceInFormation = new("they have no place in a formation") { Kind = new("ore:no-place") };

    public const string Name = "ore:keep-place";

    private const float LookSeconds = 0.25f;

    private const float SecondsBetweenSearches = 1;

    // In metres.
    private const float AtPlace = 0.25f;

    private const float MostAhead = 0.5f;

    // Whoever comes by another way meets the leader head-on if they are there at the same time.
    private const float LeastBehindElsewhere = 1;

    // As a share of the speed. A new speed takes a new walk.
    private const float LeastFaster = 0.1f;

    private readonly StackId _line = line;
    private readonly ConditionKind _moves = moves;
    private readonly FormationOptions _options = options;
    private readonly TurnKind _searches = searches;
    private Action<RuleContext, Refusal>? _onRefused;

    protected internal override Lifetime? GetLifetime(KeepPlace parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(KeepPlace parameters) => _line;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<KeepPlace> arriving) =>
        present.AttachedBy == arriving.AttachedBy && arriving.Parameters.Equals(present.Parameters)
            ? StackAnswer.KeepPresent(OnTheirWay)
            : StackAnswer.KeepBoth;

    protected internal override string? FindFault(KeepPlace parameters) =>
        parameters.Speed > 0 && float.IsFinite(parameters.Speed) ? null : Fault(parameters);

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Fault(KeepPlace parameters) => $"nobody walks {parameters.Speed} m/s";

    public void React(RuleContext rule, in Attached happened)
    {
        rule.StartTimer(KeepPlaceTimer.Look, LookSeconds, repeat: true);
        Go(rule, isNew: true);
    }

    public void React(RuleContext rule, in Awoke happened)
    {
        SetState(rule, default);
        Go(rule, isNew: true);
    }

    public void ReactToTimer(RuleContext rule, KeepPlaceTimer timer, int times) => Go(rule, isNew: false);

    // Nobody has moved, so whoever stands stays there.
    public void React(RuleContext rule, in RideBegan happened)
    {
        if (!WalksOn(rule.World, rule.Owner))
        {
            rule.End();
        }
    }

    public void React(RuleContext rule, in WalkEnded happened)
    {
        if (happened.Walk != State(rule).Walk.Target)
        {
            return;
        }
        SetState(rule, default);
        switch (happened.Result)
        {
            // The place can have moved since.
            case WalkResult.Arrived or WalkResult.Taken:
                Go(rule, isNew: false);
                break;
            // Until the next look the places are laid where the leader is now.
            case WalkResult.Put:
                break;
            case WalkResult.StoppedNearGoal:
                rule.End();
                break;
            default:
                rule.Fail(WalkFailure.Of(happened.Result));
                break;
        }
    }

    // How much farther it is to their place than the leader has to go, both along the ground.
    private float FindBehind(RuleContext rule, EntityId ownWalk, NavigationPlace place)
    {
        WorldView world = rule.World;
        EntityId follower = rule.Owner;
        Vector3 from = world.GetPlace(follower).Position;
        float straight = GroundRunner.LengthAlongGround(place.Position - from);
        using RentedList<NavigationPlace> ownPath = new();
        if (ownWalk != default)
        {
            world.GetLevelPathAhead(ownWalk, ownPath.List);
        }
        EntityId leader = world.TryGetGroup(follower, out EntityId group) ? world.GetLeader(group) : default;
        using RentedList<NavigationPlace> pathOfLeader = new();
        if (leader != default && world.TryGetWalk(leader, out CurrentWalk walk))
        {
            world.GetLevelPathAhead(walk.Walk, pathOfLeader.List);
        }
        if (pathOfLeader.List.Count == 0)
        {
            return ownPath.List.Count > 0 ? WayLeft(from, ownPath.List, place.Position) : straight;
        }
        Vector3 leaderAt = world.GetPlace(leader).Position;
        float leaderHasLeft = WayLeft(leaderAt, pathOfLeader.List, pathOfLeader.List[^1].Position);
        if (ownPath.List.Count > 0)
        {
            return WayLeft(from, ownPath.List, place.Position) - leaderHasLeft;
        }
        if (FindWayWithLeader(world, follower, from, leaderAt, pathOfLeader.List, place.Position) is { } shared)
        {
            return shared - leaderHasLeft;
        }
        // A search costs much, so only whoever can join the leader nowhere has one, and only where they may be before them by another way.
        if (ownWalk == default && straight - leaderHasLeft < -MostAhead)
        {
            if (world.GetSecondsOfTimer(rule.Id, KeepPlaceTimer.Searched) is not null)
            {
                return straight - leaderHasLeft;
            }
            // All of a group look in the same step.
            if (!rule.TryTakeTurn(_searches))
            {
                rule.StartTimer(KeepPlaceTimer.Turn, 1f / world.TicksPerSecond);
                return straight - leaderHasLeft;
            }
            if (world.TryFindLevelPath(follower, place, ownPath.List))
            {
                float behind = WayLeft(from, ownPath.List, place.Position) - leaderHasLeft;
                if (behind >= LeastBehindElsewhere)
                {
                    return behind;
                }
                rule.StartTimer(KeepPlaceTimer.Searched, SecondsBetweenSearches);
                return straight - leaderHasLeft;
            }
        }
        return GroundRunner.LengthAlongGround(leaderAt - from) + WayLeft(leaderAt, pathOfLeader.List, place.Position) - leaderHasLeft;
    }

    // The place counts in place of the last corner, since it can have moved since the path was found.
    private static float WayLeft(Vector3 from, List<NavigationPlace> path, Vector3 place)
    {
        float length = 0;
        for (int index = 0; index < path.Count - 1; index++)
        {
            length += GroundRunner.LengthAlongGround(path[index].Position - from);
            from = path[index].Position;
        }
        return length + GroundRunner.LengthAlongGround(place - from);
    }

    // The way of whoever walks straight to the last leg of the leader's path that they can get to so, and on along it.
    private static float? FindWayWithLeader(WorldView world, EntityId follower, Vector3 from, Vector3 leaderAt, List<NavigationPlace> path, Vector3 place)
    {
        float length = 0;
        Vector3 end = place;
        for (int index = path.Count - 1; index >= 0; index--)
        {
            Vector3 begin = index > 0 ? path[index - 1].Position : leaderAt;
            if (world.CanJoinLeg(follower, begin, path[index]))
            {
                return length + GroundRunner.LengthAlongGround(end - from);
            }
            length += GroundRunner.LengthAlongGround(end - begin);
            end = begin;
        }
        return null;
    }

    // Such as while the leader is away, or before the formation has looked at who came back.
    private static bool GetsPlaceLater(WorldView world, EntityId group)
    {
        if (group == default || world.GetLeader(group) == default)
        {
            return false;
        }
        using RentedList<EntityId> formations = new();
        world.FindStack(group, new StackId(FormationRule.Name), formations.List);
        foreach (EntityId formation in formations.List)
        {
            if (world.IsAwake(formation))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether somebody is on a walk that no ride holds up.</summary>
    internal static bool WalksOn(WorldView world, EntityId who) => world.TryGetWalk(who, out CurrentWalk walk) && walk.WaitsFor == WalkWait.Nothing;

    // A walk on a deck goes along with it.
    private static Vector3 EndOf(WorldView world, EntityId follower, EntityId walk, Walk parameters) =>
        (world.TryGetWalk(follower, out CurrentWalk present) && present.Walk == walk && present.Goal is { } goal ? goal : parameters.Goals[0]).Position;

    private void Go(RuleContext rule, bool isNew)
    {
        WorldView world = rule.World;
        bool rides = world.TryGetPlatform(rule.Owner, out _);
        if (world.TryGetGroup(rule.Owner, out EntityId group) ? !world.AreOnSameGround(rule.Owner, world.GetLeader(group)) : rides)
        {
            rule.End();
            return;
        }
        // Such as while the one whom they followed is away.
        if (group != default && world.GetLeader(group) == rule.Owner)
        {
            rule.End();
            return;
        }
        if (!world.TryGetFormationPlace(rule.Owner, out NavigationPlace place))
        {
            if (!GetsPlaceLater(world, group))
            {
                rule.Fail(NoPlaceInFormation);
            }
            return;
        }
        switch (isNew ? BodyHolder.None : BodyHolders.Find(world, rule.Owner, _moves, State(rule).Walk.Target))
        {
            case BodyHolder.Mover:
                rule.Fail(WalkFailure.Taken);
                return;
            case BodyHolder.Passing:
                return;
        }
        Vector3 way = place.Position - world.GetPlace(rule.Owner).Position;
        float wayLeft = new Vector2(way.X, way.Z).Length();
        Walk? present = rule.Exists(State(rule).Walk.Target) ? (Walk)world.GetParameters(State(rule).Walk.Target) : null;
        if (present is null && wayLeft <= AtPlace && Math.Abs(way.Y) <= MoveToRule.MostHeight)
        {
            rule.End();
            return;
        }
        float behind = FindBehind(rule, present is null ? default : State(rule).Walk.Target, place);
        // Whoever is before the leader lets them pass, or all would be in the next door together.
        if (present is null && behind < -MostAhead)
        {
            return;
        }
        float speed = Parameters(rule).Speed * (_options.SpeedFactor?.Invoke(world, rule.Owner, Math.Max(0, behind)) ?? 1);
        if (present is not null
            && Vector3.Distance(EndOf(world, rule.Owner, State(rule).Walk.Target, present), place.Position) <= AtPlace
            && Math.Abs(speed - present.Speed) <= LeastFaster * present.Speed)
        {
            return;
        }
        // Such as to where they stood before a push, beside the ground of the deck. The walk would wait for the arrival.
        if (rides && !world.CanWalkTo(rule.Owner, place, 0))
        {
            rule.End();
            return;
        }
        rule.Attach(
                new Attach(rule.Owner, WalkTo(place, speed, Parameters(rule).Precedence)) { Lasts = Lasts.WhileAwake },
                out EntityId walk)
            .IfRefused(_onRefused ??= OnRefused);
        SetState(rule, new OrderedWalk(new WeakId(walk)));
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Walk WalkTo(NavigationPlace place, float speed, int precedence) => new(place, speed) { Precedence = precedence };

    private void OnRefused(RuleContext rule, Refusal refusal)
    {
        SetState(rule, default);
        if (refusal.Claim?.Kind != _moves)
        {
            rule.Fail(refusal);
        }
    }
}
