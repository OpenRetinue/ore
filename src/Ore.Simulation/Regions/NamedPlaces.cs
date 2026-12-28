// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Regions;

/// <summary>Finds where the things of the levels and the arrivals are that content names, also in a region that is not loaded.</summary>
/// <param name="levels">The things that content can name, also the people whom a level places.</param>
/// <param name="arrivals">The arrivals that it can name, or null for none.</param>
public sealed class NamedPlaces(Levels levels, Arrivals? arrivals = null)
{
    private readonly Levels _levels = levels ?? throw new ArgumentNullException(nameof(levels));

    // The name of a region is made from a path each time. Worlds on several threads can share this.
    private readonly ConcurrentDictionary<DefinitionId, string> _regionOfArrival = [];

    /// <summary>What is wrong with a name in content, or null. Ask once all content is loaded, such as in <see cref="Setup.GameSetup.AddLastStep"/>.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public string? FindFault(DefinitionId name) => (_levels.Find(name), arrivals?.Find(name)) switch
    {
        (null, null) => $"'{name}' is not a thing of a level or an arrival.",
        (not null, not null) => $"'{name}' is both a thing of a level and an arrival, so nobody knows which is meant.",
        _ => null,
    };

    /// <summary>Finds where something is. It has no place while it is dead, gone for good, carried by somebody or out of the active world, such as on a journey. Who only sleeps since
    /// nobody is near has the place where they sleep.</summary>
    /// <remarks>Somebody alive whom a level places is made again there, so that is their place while they are not in the world, and so is that of a platform. Anything else is where it was
    /// left. An arrival has a place also while nobody can travel there.</remarks>
    public bool TryFind(WorldView world, DefinitionId name, out NamedPlace place)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (arrivals?.Find(name) is { } arrival)
        {
            place = new(name, default, arrival.At, _regionOfArrival.GetOrAdd(name, static (_, of) => of.arrivals.RegionOf(of.arrival), (arrivals, arrival)), IsHidden: false);
            return true;
        }
        return world.TryFind(name, out EntityId who) ? TryFindOf(world, name, who, out place) : WorldRegions.TryFindPlaceKept(world, name, out place);
    }

    /// <summary>Finds where somebody or something in the world is, for a name that is not in a level, such as a role.</summary>
    /// <returns>Whether it has a place, as <see cref="TryFind"/> says. Nobody has none.</returns>
    public static bool TryFindOf(WorldView world, DefinitionId name, EntityId who, out NamedPlace place)
    {
        ArgumentNullException.ThrowIfNull(world);
        place = default;
        if (!world.Exists(who) || world.IsDead(who) || (world.IsAway(who) && !world.StaysInVolumes(who)))
        {
            return false;
        }
        Vector3 at;
        if (world.IsVolume(who))
        {
            at = world.GetVolume(who).Position;
        }
        else if (world.TryGetPlace(who, out NavigationPlace stands) || world.TryGetGround(who, out stands))
        {
            at = stands.Position;
        }
        else
        {
            return false;
        }
        place = new(name, who, at, Region: null, world.IsHidden(who));
        return true;
    }
}
