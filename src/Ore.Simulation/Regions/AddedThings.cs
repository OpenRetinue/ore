// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Regions;

/// <summary>Asks the game once for each region what it adds to it, and adds that a part at a time. Which regions it was asked for is in the save, and after a load it is asked for them again.</summary>
/// <param name="world">The world.</param>
/// <param name="map">The pieces and regions.</param>
/// <param name="placed">What the regions hold, to which it is added, with the regions for which the game is still to be asked.</param>
/// <param name="ask">What the game adds to a region, or null if it adds nothing.</param>
internal sealed class AddedThings(World world, RegionMap map, PlacedThings placed, Func<WorldView, string, IReadOnlyList<PlacedThing>>? ask)
{
    // How many of those that the game adds are checked in a step, which takes less than 1 ms.
    private const int MostInAStep = 250;

    private readonly World _world = world;
    private readonly RegionMap _map = map;
    private readonly PlacedThings _placed = placed;
    private readonly Func<WorldView, string, IReadOnlyList<PlacedThing>>? _ask = ask;

    // Always a new one, since saves have it.
    private string[] _asked = [];
    private readonly HashSet<string> _answered = [];

    // What the game has answered and is not all added yet, and how many of it are. The region may be gone by now.
    private (int Region, PlacedThing[] Things, bool IsAgain)? _adding;
    private int _added;

    /// <summary>The regions for which the game was asked, in this order. What was given out never changes.</summary>
    public IReadOnlyList<string> Asked => _asked;

    /// <summary>The ground of a region is there, so the game is asked for it in one of the next steps, unless it has answered.</summary>
    public void NoteLoaded(int number)
    {
        if (_ask is not null && !_answered.Contains(_map.GetRegionName(number)) && !_placed.ToAsk.Contains(number))
        {
            _placed.AskFor(number);
        }
    }

    /// <summary>Asks and adds as much as one step may take.</summary>
    /// <param name="mostMade">How much is made in the step at most, which can be more than is checked in one otherwise.</param>
    public void GoOn(int mostMade)
    {
        for (int left = Math.Max(MostInAStep, mostMade); left > 0 && (_adding is not null || _placed.ToAsk.Count > 0);)
        {
            if (_adding is null && !TryAsk(_placed.ToAsk[0]))
            {
                _placed.ToAsk.RemoveAt(0);
                continue;
            }
            left -= AddSome(left);
        }
    }

    /// <summary>Takes up what the save says, and adds at once what the game says again.</summary>
    public void Restore()
    {
        List<SavedAsked> kept = [];
        _world.View.GetList(_world.Entity, _map.States.Asked, kept);
        _asked = [.. kept.Select(static asked => asked.Region)];
        // All of them, also those that are not loaded, since something of theirs may lie in another one.
        foreach (int number in _asked.Select(_map.FindRegion).Where(number => number >= 0 && _ask is not null))
        {
            if (TryAsk(number))
            {
                AddSome(int.MaxValue);
            }
        }
    }

    // Once for each region.
    [IgnoreAllocation]
    private bool TryAsk(int number)
    {
        string region = _map.GetRegionName(number);
        PlacedThing[] things;
        try
        {
            things = [.. _ask!(_world.View, region)];
        }
        catch (Exception error)
        {
            _world.ReportFailure($"What the game adds to the region '{region}'", default, error);
            return false;
        }
        bool isAgain = _asked.Contains(region);
        if (!isAgain)
        {
            // Before any of them is added, since a save can come before the last one is.
            _asked = [.. _asked, region];
            WorldRegions.SetList(_world.Store, _world.Entity, _map.States.Asked, [.. _asked.Select(static name => new SavedAsked(name))]);
        }
        _adding = (number, things, isAgain);
        _added = 0;
        return true;
    }

    // Adds so many of what the game has answered, and returns how many that were.
    [IgnoreAllocation]
    private int AddSome(int most)
    {
        (int number, PlacedThing[] things, bool isAgain) = _adding!.Value;
        int first = _added;
        for (; _added < things.Length && _added - first < most; _added++)
        {
            PlacedThing thing = things[_added];
            if (_placed.FindFaultOfAdded(_world.View, thing, number, isAgain) is { } fault)
            {
                _world.ReportFailure($"'{thing.Id}', which the game adds to the region '{_map.GetRegionName(number)}',", default, new ArgumentException(fault));
                continue;
            }
            _placed.Add(_world.View, thing, number);
        }
        int count = _added - first;
        if (_added == things.Length)
        {
            _answered.Add(_map.GetRegionName(number));
            _placed.ToAsk.Remove(number);
            _adding = null;
        }
        return count;
    }
}
