// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Keeps the region that each of those is in whom somebody asks about. Which one it is depends on where they were, so it is in the save.</summary>
internal sealed class RegionFollower(World world, RegionMap map, ISpatialIndex pieces)
{
    private readonly World _world = world;
    private readonly RegionMap _map = map;
    private readonly ISpatialIndex _pieces = pieces;
    private readonly Dictionary<EntityId, int> _regions = [];
    private readonly Dictionary<EntityId, int> _expected = [];

    public bool TryGet(EntityId who, out int region) => _regions.TryGetValue(who, out region);

    /// <summary>Finds the region of somebody whose feet are here now, and tells if it is another one.</summary>
    /// <param name="who">Who it is.</param>
    /// <param name="feet">Where they are.</param>
    /// <param name="deck">The region of the stop at which the platform below them is or arrives, if it names its piece, or -1. It is theirs once its pieces hold their feet, and on
    /// the way they enter none that is never there together with it.</param>
    /// <returns>The region, or -1 as long as they have been in none.</returns>
    public int Update(EntityId who, Vector3 feet, int deck)
    {
        int before = _regions.GetValueOrDefault(who, -1);
        if (_expected.TryGetValue(who, out int expected) && _map.FindRegionAt(feet, expected, _pieces, out bool isInOne) == expected && isInOne)
        {
            Enter(who, before, expected);
            return expected;
        }
        int region = _map.FindRegionAt(feet, before, _pieces, out _);
        if (deck >= 0 && region != deck)
        {
            region = _map.FindRegionAt(feet, deck, _pieces, out bool isAtStop) == deck && isAtStop ? deck : _map.AreApart(region, deck) ? before : region;
        }
        Enter(who, before, region);
        return region;
    }

    /// <summary>Tells that somebody is on the way to a region without walking there. It is theirs once they stand in it, also where the one that they
    /// come from holds that place too.</summary>
    public void Expect(EntityId who, int region) => _expected[who] = region;

    /// <summary>Tells that they have arrived, also if they stand beside the pieces of the region.</summary>
    public void Arrive(EntityId who)
    {
        if (_expected.Remove(who, out int region))
        {
            Enter(who, _regions.GetValueOrDefault(who, -1), region);
        }
    }

    public void Forget(EntityId who)
    {
        _expected.Remove(who);
        if (_regions.Remove(who) && _world.View.Exists(who))
        {
            _world.Store.Clear(who, _map.States.In);
        }
    }

    /// <summary>Takes up what the save says. A region that the content no longer has is worked out anew.</summary>
    public void Restore()
    {
        foreach (EntityId who in _world.Store.With(_map.States.In))
        {
            if (_map.FindRegion(_world.Store.Get(who, _map.States.In).Region) is >= 0 and int region)
            {
                _regions[who] = region;
            }
        }
    }

    private void Enter(EntityId who, int before, int region)
    {
        if (region == before || region < 0)
        {
            return;
        }
        _regions[who] = region;
        _world.Store.Set(who, _map.States.In, new SavedIn(_map.GetRegionName(region)));
        _world.Events.Note(who, rule: default, new RegionEntered(who, before < 0 ? null : _map.GetRegionName(before), _map.GetRegionName(region)));
    }
}
