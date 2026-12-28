// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets many who wait for a path to the same ground share one search.</content>
internal sealed partial class GroundRunner
{
    // Fewer are served sooner if each searches alone, since a shared search looks all around its goal.
    private const int LeastToShare = 8;
    private const int MostGoalsToKeep = 1024;

    // Those who wait for a path in this step by the ground they go to, and the searches that go on from step to step.
    private readonly Dictionary<(int AgentType, long Goal), Sharing> _sharings = [];
    private readonly Dictionary<EntityId, SharedGoal> _sharedGoals = [];
    private readonly Dictionary<(int AgentType, NavigationPlace Goal, float Range), long> _goalsFound = [];
    private readonly Dictionary<EntityId, SharedSearchSeen> _searchesSeen = [];
    private readonly List<(int AgentType, long Goal)> _unshared = [];
    private GroundSeen _goalsFoundOn;
    private ISharedPathSearch? _sharedSearch;

    // It was lost if the goal or the ground has changed while somebody waited. Until it is done, somebody sets off in each step.
    private record struct Sharing(int Waiting, long Nodes, bool HasBegun, bool WasLost, bool HasServed, ISharedPathSearch? Search);

    private readonly record struct SharedGoal((int AgentType, long Goal) Key, NavigationPlace Place, float Range);

    // What the walks remember decides, and not which searches there are, so that a loaded world does the same.
    private void GroupBySharedGoal()
    {
        _sharedGoals.Clear();
        // The answers hold until the ground changes. A goal that walks leaves many behind.
        if (_goalsFoundOn != GroundOfNavigator || _goalsFound.Count > MostGoalsToKeep)
        {
            _goalsFound.Clear();
            _goalsFoundOn = GroundOfNavigator;
        }
        foreach ((int, long) goal in _sharings.Keys)
        {
            ref Sharing sharing = ref CollectionsMarshal.GetValueRefOrNullRef(_sharings, goal);
            sharing = new Sharing(Waiting: 0, Nodes: 0, HasBegun: false, WasLost: false, HasServed: false, sharing.Search);
        }
        if (_searchesSeen.Count > 0 || _pathless.Count >= LeastToShare)
        {
            foreach (Pathless one in _pathless)
            {
                NoteSharedGoal(one.Walk, one.AgentType);
            }
        }
        _unshared.Clear();
        foreach ((int, long) goal in _sharings.Keys)
        {
            ref Sharing sharing = ref CollectionsMarshal.GetValueRefOrNullRef(_sharings, goal);
            if (!sharing.HasBegun && sharing.Waiting < LeastToShare)
            {
                _unshared.Add(goal);
            }
            else if (sharing.Search is { } search && (!search.IsCurrent || search.Nodes != sharing.Nodes))
            {
                search.Dispose();
                sharing.Search = null;
            }
        }
        EndSharings();
    }

    private void NoteSharedGoal(EntityId walk, int agentType)
    {
        var goals = (Walk)_runner.Store.Get(walk, _schema.Rule).Parameters;
        WalkGoal? redirect = _runner.Store.Get(walk, _schema.Movement!.Walk).Redirect;
        // Which of several goals is the nearest is known only after a search to each. Few walk on a deck, and a search there is short.
        if (redirect is { } sent ? sent.Place.Platform != default : goals.Goals.Count > 1)
        {
            return;
        }
        NavigationPlace place = redirect?.Place.Place ?? goals.Goals[0];
        float range = redirect?.Range ?? goals.Range;
        long goal = FindSharedGoal(agentType, place, range);
        if (goal == 0)
        {
            return;
        }
        _sharedGoals.Add(walk, new((agentType, goal), place, range));
        ref Sharing sharing = ref CollectionsMarshal.GetValueRefOrAddDefault(_sharings, (agentType, goal), out _);
        sharing.Waiting++;
        if (_searchesSeen.TryGetValue(walk, out SharedSearchSeen seen))
        {
            sharing.WasLost |= seen.WasLost;
            if (seen.Ground == GroundNow && FindSharedGoal(agentType, seen.Goal, seen.Range) == goal)
            {
                sharing.HasBegun = true;
                sharing.Nodes = Math.Max(sharing.Nodes, seen.Nodes);
            }
            else
            {
                sharing.WasLost = true;
            }
        }
    }

    // Many ask for the same place.
    private long FindSharedGoal(int agentType, NavigationPlace place, float range)
    {
        ref long goal = ref CollectionsMarshal.GetValueRefOrAddDefault(_goalsFound, (agentType, place, range), out bool isKnown);
        if (!isKnown)
        {
            goal = Navigator!.FindSharedGoal(agentType, place, range);
        }
        return goal;
    }

    // Goes on with the search that a walk shares, if it shares one. Answers whether the walk can have its path now.
    private bool ReachBySharing(EntityId body, EntityId walk, long mostNodes)
    {
        _sharedSearch = null;
        if (!_sharedGoals.TryGetValue(walk, out SharedGoal shared) || !_sharings.TryGetValue(shared.Key, out Sharing sharing))
        {
            return true;
        }
        (int AgentType, long Goal) goal = shared.Key;
        if (sharing.Search is null)
        {
            sharing.Search = Navigator!.BeginSharedSearch(goal.AgentType, goal.Goal);
            sharing.Search?.GoOnTo(sharing.Nodes);
            _sharings[goal] = sharing;
        }
        _sharedSearch = sharing.Search;
        if (_sharedSearch?.Reach(_runner.Store.Get(body, _schema.Place), mostNodes) != false)
        {
            return true;
        }
        if (!sharing.WasLost || sharing.HasServed)
        {
            return false;
        }
        // It may be lost again and again, behind a goal that never stands still or among many doors. Whoever is first in the queue does not wait for it.
        _sharings[goal] = sharing with { HasServed = true };
        _sharedSearch = null;
        return true;
    }

    // Notes for those who still wait how far their searches have come, and ends those that nobody waits for.
    private void KeepSharedSearches()
    {
        _sharedSearch = null;
        _unshared.Clear();
        foreach ((int, long) goal in _sharings.Keys)
        {
            _unshared.Add(goal);
        }
        foreach (Pathless one in _pathless)
        {
            EntityId walk = one.Walk;
            if (_sharedGoals.TryGetValue(walk, out SharedGoal goal)
                && _sharings.TryGetValue(goal.Key, out Sharing sharing)
                && _runner.Store.Has(walk, _schema.Movement!.WaitsForPath))
            {
                _runner.Store.Set(walk, _schema.Movement.SharedSearch, new SharedSearchSeen(sharing.Search?.Nodes ?? sharing.Nodes, GroundNow, goal.Place, goal.Range, sharing.WasLost));
                _unshared.Remove(goal.Key);
            }
        }
        EndSharings();
    }

    private void EndSharings()
    {
        foreach ((int, long) goal in _unshared)
        {
            _sharings.Remove(goal, out Sharing sharing);
            sharing.Search?.Dispose();
        }
    }
}
