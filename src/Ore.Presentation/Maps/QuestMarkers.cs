// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Quests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Regions;
using Ore.Simulation.State;

namespace Ore.Presentation.Maps;

/// <summary>Where the open tasks of the quests lead, however far that is, also while its region is away.</summary>
/// <param name="log">The quests.</param>
/// <param name="kindOf">What a place is shown as, for the one whose map it is, or the default to leave it out, such as for a quest that is not followed.</param>
/// <param name="ways">Finds the way to other regions, for <see cref="MapMarker.WalkTo"/>. Without it that is always null.</param>
/// <param name="name">What the source is called.</param>
public sealed class QuestMarkers(QuestLog log, Func<WorldView, EntityId, QuestPlace, DefinitionId> kindOf, RegionWays? ways = null, string name = "quests") : MapMarkerSource(name)
{
    private readonly QuestLog _log = log ?? throw new ArgumentNullException(nameof(log));
    private readonly Func<WorldView, EntityId, QuestPlace, DefinitionId> _kindOf = kindOf ?? throw new ArgumentNullException(nameof(kindOf));
    private readonly RegionWays? _ways = ways;
    private readonly List<QuestPlace> _found = [];

    /// <inheritdoc/>
    public override void AddMarkers(WorldView world, in MapFocus focus, List<MapMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(markers);
        // A large map may look at another place than where they stand.
        Vector3 from = world.Exists(focus.Who) && world.TryGetPlace(focus.Who, out NavigationPlace stands) ? stands.Position : focus.Middle;
        _log.FindPlaces(world, _found);
        foreach (QuestPlace found in _found)
        {
            NamedPlace place = found.Place;
            if (!place.IsHidden && _kindOf(world, focus.Who, found) is { Value.Length: > 0 } kind)
            {
                MapMarkerKey key = new(Name, Name: place.Name, Quest: found.Quest.Id, Task: found.Task.Id);
                markers.Add(new MapMarker(key, kind, place.Who, place.At) { WalkTo = _ways is not null && _ways.TryFindFirst(from, place, out Vector3 first) ? first : null });
            }
        }
    }
}
