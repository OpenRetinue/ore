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

internal sealed class KeepPlaceRule(StackId line, ConditionKind moves, FormationOptions options)
    : Rule<KeepPlace, OrderedWalk>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<WalkEnded>, IReactTo<RideBegan>, IReactToTimer<FormationTimer>
{
    private static readonly Refusal OnTheirWay = new("they are on their way to their place") { Kind = new("ore:same-as-present") };
    private static readonly Refusal NoPlaceInFormation = new("they have no place in a formation") { Kind = new("ore:no-place") };

    public const string Name = "ore:keep-place";

    private const float LookSeconds = 0.25f;

    // In metres.
    private const float AtPlace = 0.25f;

    private const float MostAhead = 0.5f;

    // As a share of the speed. A new speed takes a new walk.
    private const float LeastFaster = 0.1f;

    private readonly StackId _line = line;
    private readonly ConditionKind _moves = moves;
    private readonly FormationOptions _options = options;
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
        rule.StartTimer(FormationTimer.Look, LookSeconds, repeat: true);
        Go(rule, isNew: true);
    }

    public void React(RuleContext rule, in Awoke happened)
    {
        SetState(rule, default);
        Go(rule, isNew: true);
    }

    public void ReactToTimer(RuleContext rule, FormationTimer timer, int times) => Go(rule, isNew: false);

    // Nobody has moved, so nobody forms up, unless the leader walks on on the deck.
    public void React(RuleContext rule, in RideBegan happened)
    {
        if (!rule.World.TryGetGroup(rule.Owner, out EntityId group) || !WalksOn(rule.World, rule.Owner) || !WalksOn(rule.World, rule.World.GetLeader(group)))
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
            case WalkResult.StoppedNearGoal:
                rule.End();
                break;
            default:
                rule.Fail(WalkFailure.Of(happened.Result));
                break;
        }
    }

    private static float WayLeftOfLeader(WorldView world, EntityId follower)
    {
        if (!world.TryGetGroup(follower, out EntityId group)
            || world.GetLeader(group) is var leader && leader == default
            || !world.TryGetWalk(leader, out CurrentWalk walk))
        {
            return 0;
        }
        using RentedList<NavigationPlace> path = new();
        world.GetPathAhead(walk.Walk, path.List);
        float length = 0;
        Vector3 from = world.GetPlace(leader).Position;
        foreach (NavigationPlace corner in path.List)
        {
            length += Vector3.Distance(from, corner.Position);
            from = corner.Position;
        }
        return length;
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
        if (!world.TryGetFormationPlace(rule.Owner, out NavigationPlace place))
        {
            rule.Fail(NoPlaceInFormation);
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
        if (present is null && wayLeft <= AtPlace)
        {
            rule.End();
            return;
        }
        float behind = wayLeft - WayLeftOfLeader(world, rule.Owner);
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
