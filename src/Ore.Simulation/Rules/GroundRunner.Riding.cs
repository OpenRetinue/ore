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
    private readonly List<KeptPlace> _keptGoals = [];

    /// <summary>Keeps all goals of a walk or an order to walk where they lie, if one of them is on a platform.</summary>
    /// <param name="use">The walk or the order, or any other rule, which has none.</param>
    /// <param name="parameters">Those of the rule.</param>
    /// <param name="asker">Who asked for it. The walk of an order goes to where the goals of that are by now.</param>
    public void KeepGoals(EntityId use, RuleParameters parameters, EntityId asker = default)
    {
        if (!_runner.Platforms.IsAny || GoalsOf(parameters) is not { } walk || _runner.Store.Entries(use, _schema.KeptGoals).Count > 0)
        {
            return;
        }
        _keptGoals.Clear();
        if (asker != default)
        {
            _runner.Store.AddTo(asker, _schema.KeptGoals, _keptGoals);
        }
        if (_keptGoals.Count > 0 || _runner.Platforms.TryKeepGoals(_runner.OwnerOf(use), walk.Goals, _keptGoals))
        {
            _runner.Store.ReplaceAll(use, _schema.KeptGoals, CollectionsMarshal.AsSpan(_keptGoals));
        }
    }

    private static Walk? GoalsOf(RuleParameters parameters) => parameters switch
    {
        Walk walk => walk,
        MoveTo order => order.Walk,
        _ => null,
    };

    /// <summary>Lets the walk of somebody who has just come onto a deck go on there, if it leads to a goal on it.</summary>
    public void TakeGoalsAlong(EntityId body)
    {
        ForgetPath(body);
        foreach (EntityId use in _runner.OwnerRules.Of(body) ?? NoUses)
        {
            if (_runner.Exists(use))
            {
                TakeGoalsAlong(body, use);
            }
        }
    }

    /// <summary>The same for a walk or an order that begins on the way, before it has a path.</summary>
    public void TakeGoalsAlong(EntityId body, EntityId use)
    {
        // They can be older than the platform.
        RuleParameters parameters = _runner.Store.Get(use, _schema.Rule).Parameters;
        KeepGoals(use, parameters);
        if (!IsWalk(use) || !_runner.Store.Has(body, _schema.Place))
        {
            return;
        }
        WalkState state = _runner.Store.Get(use, _schema.Movement!.Walk);
        if (state.Redirect is { } redirect)
        {
            if (redirect.Place.Platform == default)
            {
                redirect = redirect with { Place = _runner.Platforms.KeepGoal(body, redirect.Place.Place) };
                _runner.Store.Set(use, _schema.Movement.Walk, state with { Redirect = redirect });
            }
            if (!LeadsOffDeck(body, redirect.Place, redirect.Range))
            {
                return;
            }
        }
        else
        {
            foreach (ListEntry<KeptPlace> goal in _runner.Store.Entries(use, _schema.KeptGoals))
            {
                if (!LeadsOffDeck(body, goal.Value, ((Walk)parameters).Range))
                {
                    return;
                }
            }
        }
        _runner.Store.Set(use, _schema.Movement.LeadsOffDeck);
    }

    /// <summary>Whether a platform carries somebody, and no way on its deck leads them to a goal.</summary>
    public bool LeadsOffDeck(EntityId body, in KeptPlace goal, float range) =>
        _runner.Platforms.TryGetPlatform(body, out EntityId platform) && (goal.Platform != platform || !MayWalkOnDeck(body, platform, WhereNow(goal), range));

    /// <summary>Finds where the goals of a walk or an order to walk are now.</summary>
    /// <param name="use">The walk or the order.</param>
    /// <param name="walk">With the goals that it was given.</param>
    /// <param name="redirect">Where it was sent since, or null.</param>
    /// <param name="found">Gets them. It has to be empty.</param>
    public void FindGoals(EntityId use, Walk walk, WalkGoal? redirect, List<NavigationPlace> found)
    {
        if (redirect is not null)
        {
            found.Add(GoalOf(use, walk, redirect, 0));
            return;
        }
        if (_runner.Platforms.IsAny)
        {
            foreach (ListEntry<KeptPlace> goal in _runner.Store.Entries(use, _schema.KeptGoals))
            {
                found.Add(_runner.View.TryGetKeptPlace(goal.Value, out NavigationPlace kept) ? kept : _runner.Platforms.InWorld(walk.Goals[found.Count]));
            }
        }
        for (int index = found.Count; index < walk.Goals.Count; index++)
        {
            found.Add(_runner.Platforms.InWorld(walk.Goals[index]));
        }
    }

    // Of a platform that is gone nothing is left. Then a goal is where the walk was told, and one that it was sent to later is where the walker is.
    private NavigationPlace GoalOf(EntityId use, Walk walk, WalkGoal? redirect, int index)
    {
        if (redirect is { } elsewhere)
        {
            return _runner.View.TryGetKeptPlace(elsewhere.Place, out NavigationPlace sent) ? sent : _runner.Store.Get(_runner.OwnerOf(use), _schema.Place);
        }
        int at = 0;
        if (_runner.Platforms.IsAny)
        {
            foreach (ListEntry<KeptPlace> goal in _runner.Store.Entries(use, _schema.KeptGoals))
            {
                if (at++ == index && _runner.View.TryGetKeptPlace(goal.Value, out NavigationPlace kept))
                {
                    return kept;
                }
            }
        }
        return _runner.Platforms.InWorld(walk.Goals[index]);
    }

    /// <summary>Whether people can walk on the deck of a platform that is on the way.</summary>
    public bool HasGroundOnDeck(EntityId platform) => _decks?.HasGround(platform) == true;

    /// <summary>Whether a way on the deck leads somebody to a goal, or nobody can walk there. A deck can have a hole or a notch.</summary>
    public bool MayWalkOnDeck(EntityId rider, EntityId platform, in NavigationPlace goal, float range) =>
        !HasGroundOnDeck(platform) || CanWalkTo(rider, goal, range);

    /// <summary>Whether a platform carries somebody on whose deck nobody can walk, so that they stay in their place there. The ground of the world below is not theirs.</summary>
    public bool RidesWithoutGround(EntityId body) => _runner.Platforms.TryGetPlatform(body, out EntityId platform) && !HasGroundOnDeck(platform);

    // Whoever is steered needs ground alone, and a walk also a goal on the deck. Everybody waits while no stop with the ground of the deck is loaded.
    private bool WaitsForRide(EntityId use, EntityId body) =>
        _runner.Platforms.TryGetPlatform(body, out EntityId platform)
        && (!HasGroundOnDeck(platform) || (IsWalk(use) && _runner.Store.Has(use, _schema.Movement!.LeadsOffDeck)));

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
