// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets walks go on on the deck of a platform that is on the way. What a walk remembers is kept in the frame of the deck, and turned into places of the world for each step.
/// </content>
internal sealed partial class GroundRunner
{
    private readonly List<KeptPlace> _keptCorners = [];

    /// <summary>Lets the walk of somebody who has just come onto a deck with ground go on there. It goes to the nearest of its goals that is on the deck, and waits if none is.</summary>
    public void TakeWalkAlong(EntityId body)
    {
        ForgetPath(body);
        if (_schema.Movement is not null && FindWalk(body, except: default) is var walk && walk != default)
        {
            TakeGoalAlong(body, walk);
        }
    }

    /// <summary>The same for a walk that begins on the way, before it has a path.</summary>
    public void TakeGoalAlong(EntityId body, EntityId use)
    {
        if (!IsWalk(use) || !_runner.Store.TryGet(body, _schema.Place, out NavigationPlace place))
        {
            return;
        }
        var goals = (Walk)_runner.Store.Get(use, _schema.Rule).Parameters;
        WalkState state = _runner.Store.Get(use, _schema.Movement!.Walk);
        WalkGoal? nearest = null;
        float least = float.PositiveInfinity;
        for (int index = 0; index < (state.Redirect is null ? goals.Goals.Count : 1); index++)
        {
            WalkGoal goal = state.Redirect ?? new(new(goals.Goals[index]), goals.Range, goals.Speed);
            float distance = Vector3.DistanceSquared(goal.Place.Place.Position, place.Position);
            if (distance < least && _runner.Platforms.KeepGoal(body, goal.Place.Place, goal.Range) is var kept && kept.Platform != default)
            {
                (nearest, least) = (goal with { Place = kept }, distance);
            }
        }
        if (nearest is { } onDeck)
        {
            _runner.Store.Set(use, _schema.Movement.Walk, state with { Redirect = onDeck });
        }
    }

    /// <summary>Lets the walk of somebody who leaves a deck, or whose platform has arrived, go on over the ground of the world.</summary>
    public void LetWalkLeave(EntityId body, in PlatformFrame deck)
    {
        ForgetPath(body);
        if (_schema.Movement is { } movement && FindWalk(body, except: default) is var walk && walk != default
            && _runner.Store.Get(walk, movement.Walk) is { Redirect: { } goal } state && goal.Place.Platform != default)
        {
            _runner.Store.Set(walk, movement.Walk, state with { Redirect = goal with { Place = new(new NavigationPlace(deck.ToWorld(goal.Place.Place.Position))) } });
        }
    }

    /// <summary>Whether a way on the deck leads somebody to a goal, or nobody can say while no stop with its ground is loaded. A deck can have a hole or a notch.</summary>
    public bool MayWalkOnDeck(EntityId rider, EntityId platform, in NavigationPlace goal, float range) =>
        _decks?.HasGround(platform) != true || CanWalkTo(rider, goal, range);

    // A walk that leads off the deck waits, and so does everybody while no stop with the ground of the deck is loaded.
    private bool WalksOnDeck(EntityId use, EntityId body) =>
        IsWalk(use)
        && _runner.Store.Get(use, _schema.Movement!.Walk).Redirect is { } goal
        && goal.Place.Platform is var platform && platform != default
        && _decks?.HasGround(platform) == true
        && _runner.Platforms.IsOnDeck(body);

    private bool TryGetDeck(in NavigationPlace place, out EntityId platform, out PlatformFrame deck)
    {
        platform = KeptPlace.PlatformOf(place.Region);
        bool isOnDeck = platform != default;
        deck = isOnDeck ? PlatformFrame.Of(_runner.Volumes.VolumeOf(platform)) : default;
        return isOnDeck;
    }

    private NavigationPlace WhereNow(in KeptPlace kept) => _runner.View.TryGetKeptPlace(kept, out NavigationPlace place) ? place : kept.Place;

    // Read as they are kept, and so still in the frame of the deck.
    private static void TurnToWorld(List<NavigationPlace> corners, in NavigationPlace walker, in PlatformFrame deck)
    {
        foreach (ref NavigationPlace corner in CollectionsMarshal.AsSpan(corners))
        {
            corner = new(deck.ToWorld(corner.Position), walker.Region);
        }
    }

    private static void TurnToWorld(ref PathProgress progress, ref LocalPathProgress around, in PlatformFrame deck)
    {
        progress = progress with { StayedAt = deck.ToWorld(progress.StayedAt) };
        around = TurnToWorld(around, deck);
    }

    private static void TurnToDeck(ref PathProgress progress, ref LocalPathProgress around, in PlatformFrame deck)
    {
        progress = progress with { StayedAt = deck.ToDeck(progress.StayedAt) };
        around = TurnToDeck(around, deck);
    }

    private static LocalPathProgress TurnToWorld(in LocalPathProgress around, in PlatformFrame deck) => around with
    {
        CountedAt = deck.ToWorld(around.CountedAt),
        Goal = deck.ToWorld(around.Goal),
        SearchedAt = deck.ToWorld(around.SearchedAt),
    };

    private static LocalPathProgress TurnToDeck(in LocalPathProgress around, in PlatformFrame deck) => around with
    {
        CountedAt = deck.ToDeck(around.CountedAt),
        Goal = deck.ToDeck(around.Goal),
        SearchedAt = deck.ToDeck(around.SearchedAt),
    };

    // Goals can have been taken from the place of a rider, whose region says that they are kept on a deck.
    private void KeepCorners(EntityId walk, in NavigationPlace walker)
    {
        _keptCorners.Clear();
        bool rides = TryGetDeck(walker, out EntityId platform, out PlatformFrame deck);
        foreach (ref NavigationPlace corner in CollectionsMarshal.AsSpan(_corners))
        {
            corner = rides ? corner with { Region = walker.Region } : KeptPlace.OffDecks(corner);
            _keptCorners.Add(rides ? new(platform, deck.ToDeck(corner.Position)) : new(corner));
        }
        _runner.Store.ReplaceAll(walk, _schema.Movement!.Corners, CollectionsMarshal.AsSpan(_keptCorners));
    }
}
