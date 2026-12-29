// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets walks go on on the deck of a platform that is on the way. What a walk remembers is kept in the frame of its ground, and turned into places of the world for each step.
/// </content>
internal sealed partial class GroundRunner
{
    private static readonly List<EntityId> NoUses = [];

    private readonly List<KeptPlace> _keptCorners = [];

    /// <summary>Lets the walk of somebody who has just come onto a deck with ground go on there, and so the orders to walk that wait for their turn. Each goes to the nearest of its goals that
    /// is on the deck. A walk without one waits.</summary>
    public void TakeGoalsAlong(EntityId body)
    {
        ForgetPath(body);
        foreach (EntityId use in _runner.OwnerRules.Of(body) ?? NoUses)
        {
            if (_runner.Exists(use))
            {
                TakeGoalAlong(body, use);
            }
        }
    }

    /// <summary>The same for a walk or an order that begins on the way, before it has a path.</summary>
    public void TakeGoalAlong(EntityId body, EntityId use)
    {
        if (!_runner.Store.TryGet(body, _schema.Place, out NavigationPlace place))
        {
            return;
        }
        switch (_runner.Store.Get(use, _schema.Rule).Parameters)
        {
            case Walk goals:
                WalkState state = _runner.Store.Get(use, _schema.Movement!.Walk);
                float range = state.Redirect?.Range ?? goals.Range;
                if (TryKeepNearest(body, place, goals, state.Redirect?.Place, range, out KeptPlace goal))
                {
                    _runner.Store.Set(use, _schema.Movement.Walk, state with { Redirect = new(goal, range, state.Redirect?.Speed ?? goals.Speed) });
                }
                break;
            case MoveTo { Walk: var walk }:
                KeptPlace? moved = _runner.Store.TryGet(use, _schema.MovedGoal, out KeptPlace known) ? known : null;
                if (TryKeepNearest(body, place, walk, moved, walk.Range, out KeptPlace kept))
                {
                    _runner.Store.Set(use, _schema.MovedGoal, kept);
                }
                break;
        }
    }

    /// <summary>Lets a walk begin to where the goal of its order has gone with a deck.</summary>
    public void TakeGoalOfOrder(EntityId use, EntityId order)
    {
        if (_runner.Store.TryGet(order, _schema.MovedGoal, out KeptPlace moved) && _runner.Store.Get(use, _schema.Rule).Parameters is Walk goals)
        {
            StateKind<WalkState> walk = _schema.Movement!.Walk;
            _runner.Store.Set(use, walk, _runner.Store.Get(use, walk) with { Redirect = new(moved, goals.Range, goals.Speed) });
        }
    }

    // In a straight line, and only of those on the deck.
    private bool TryKeepNearest(EntityId body, in NavigationPlace place, Walk goals, KeptPlace? moved, float range, out KeptPlace nearest)
    {
        nearest = default;
        // Such as of a walk whose order has sent it there.
        if (moved is { } known && known.Platform != default)
        {
            return false;
        }
        float least = float.PositiveInfinity;
        for (int index = 0; index < (moved is null ? goals.Goals.Count : 1); index++)
        {
            NavigationPlace goal = moved?.Place ?? goals.Goals[index];
            float distance = Vector3.DistanceSquared(goal.Position, place.Position);
            if (distance < least && _runner.Platforms.KeepGoal(body, goal, range) is var kept && kept.Platform != default)
            {
                (nearest, least) = (kept, distance);
            }
        }
        return nearest.Platform != default;
    }

    /// <summary>Lets the walk of somebody who leaves a deck, or whose platform has arrived, go on over the ground of the world, and so their orders to walk.</summary>
    public void LetGoalsLeave(EntityId body, in PlatformFrame deck)
    {
        ForgetPath(body);
        foreach (EntityId use in _runner.OwnerRules.Of(body) ?? NoUses)
        {
            if (!_runner.Exists(use))
            {
                continue;
            }
            if (_runner.Store.TryGet(use, _schema.MovedGoal, out KeptPlace moved) && moved.Platform != default)
            {
                _runner.Store.Set(use, _schema.MovedGoal, InWorld(moved, deck));
            }
            else if (IsWalk(use) && _runner.Store.Get(use, _schema.Movement!.Walk) is { Redirect: { } goal } state && goal.Place.Platform != default)
            {
                _runner.Store.Set(use, _schema.Movement.Walk, state with { Redirect = goal with { Place = InWorld(goal.Place, deck) } });
            }
        }
    }

    private static KeptPlace InWorld(in KeptPlace onDeck, in PlatformFrame deck) => new(new NavigationPlace(deck.ToWorld(onDeck.Place.Position)));

    /// <summary>Whether people can walk on the deck of a platform that is on the way.</summary>
    public bool HasGroundOnDeck(EntityId platform) => _decks?.HasGround(platform) == true;

    /// <summary>Whether a way on the deck leads somebody to a goal, or nobody can say while no stop with its ground is loaded. A deck can have a hole or a notch.</summary>
    public bool MayWalkOnDeck(EntityId rider, EntityId platform, in NavigationPlace goal, float range) =>
        !HasGroundOnDeck(platform) || CanWalkTo(rider, goal, range);

    /// <summary>Whether a platform carries somebody on whose deck nobody can walk, so that they stay in their place there. The ground of the world below is not theirs.</summary>
    public bool RidesWithoutGround(EntityId body) => _runner.Platforms.TryGetPlatform(body, out EntityId platform) && !HasGroundOnDeck(platform);

    // Whoever is steered needs ground alone, and a walk also a goal on the deck.
    private bool WaitsForRide(EntityId use, EntityId body) => _runner.Platforms.Rides(body) && (IsWalk(use) ? !WalksOnDeck(use, body) : RidesWithoutGround(body));

    // A walk that leads off the deck waits, and so does everybody while no stop with the ground of the deck is loaded.
    private bool WalksOnDeck(EntityId use, EntityId body) =>
        IsWalk(use)
        && _runner.Store.Get(use, _schema.Movement!.Walk).Redirect is { } goal
        && goal.Place.Platform is var platform && platform != default
        && HasGroundOnDeck(platform)
        && _runner.Platforms.IsOnDeck(body);

    private NavigationPlace WhereNow(in KeptPlace kept) => _runner.View.TryGetKeptPlace(kept, out NavigationPlace place) ? place : kept.Place;

    // Read as they are kept, and so still in the frame of the ground below the walker.
    private static void TurnToWorld(List<NavigationPlace> corners, in PlatformFrame ground)
    {
        if (ground.IsWorld)
        {
            return;
        }
        foreach (ref NavigationPlace corner in CollectionsMarshal.AsSpan(corners))
        {
            corner = corner with { Position = ground.ToWorld(corner.Position) };
        }
    }

    private static PathProgress TurnToWorld(in PathProgress progress, in PlatformFrame ground) =>
        ground.IsWorld ? progress : progress with { StayedAt = ground.ToWorld(progress.StayedAt) };

    private static PathProgress TurnToDeck(in PathProgress progress, in PlatformFrame ground) =>
        ground.IsWorld ? progress : progress with { StayedAt = ground.ToDeck(progress.StayedAt) };

    private static LocalPathProgress TurnToWorld(in LocalPathProgress around, in PlatformFrame ground) => ground.IsWorld ? around : around with
    {
        CountedAt = ground.ToWorld(around.CountedAt),
        Goal = ground.ToWorld(around.Goal),
        SearchedAt = ground.ToWorld(around.SearchedAt),
    };

    private static LocalPathProgress TurnToDeck(in LocalPathProgress around, in PlatformFrame ground) => ground.IsWorld ? around : around with
    {
        CountedAt = ground.ToDeck(around.CountedAt),
        Goal = ground.ToDeck(around.Goal),
        SearchedAt = ground.ToDeck(around.SearchedAt),
    };

    // Goals can have been taken from the place of a rider, whose region says that they are kept on a deck.
    private void KeepCorners(EntityId walk, in NavigationPlace walker)
    {
        _keptCorners.Clear();
        PlatformFrame ground = _runner.Platforms.FrameOf(walker);
        foreach (ref NavigationPlace corner in CollectionsMarshal.AsSpan(_corners))
        {
            corner = KeptPlace.OnGroundOf(walker, corner);
            _keptCorners.Add(new() { Place = corner with { Position = ground.ToDeck(corner.Position) } });
        }
        _runner.Store.ReplaceAll(walk, _schema.Movement!.Corners, CollectionsMarshal.AsSpan(_keptCorners));
    }
}
