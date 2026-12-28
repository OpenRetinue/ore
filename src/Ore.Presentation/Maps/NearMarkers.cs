// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Presentation.Maps;

/// <summary>Whoever and whatever is near, whether or not anybody has noticed it.</summary>
/// <remarks>A game usually shows its friends, corpses and things by this source and its enemies by <see cref="KnownMarkers"/>. If both show enemies, each of them has two markers, and this
/// one also gives away those whom the party has not noticed.</remarks>
/// <param name="kindOf">What somebody or something is shown as, for the one whose map it is, or the default to leave them out. Asked for the dead too.</param>
/// <param name="name">What the source is called.</param>
public sealed class NearMarkers(Func<WorldView, EntityId, EntityId, DefinitionId> kindOf, string name = "near") : MapMarkerSource(name)
{
    private readonly Func<WorldView, EntityId, EntityId, DefinitionId> _kindOf = kindOf ?? throw new ArgumentNullException(nameof(kindOf));
    private readonly List<EntityId> _found = [];

    /// <summary>Whether items on the ground are among them.</summary>
    public bool ShowsItems { get; init; }

    /// <summary>Whether volumes are among them, such as doors, chests and exits, also those that are off.</summary>
    public bool ShowsVolumes { get; init; }

    /// <inheritdoc/>
    public override void AddMarkers(WorldView world, in MapFocus focus, List<MapMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(markers);
        world.FindNear(focus.Middle, focus.Radius, _found);
        AddFound(world, focus.Who, markers, areVolumes: false);
        if (ShowsItems)
        {
            world.FindItemsNear(focus.Middle, focus.Radius, _found);
            AddFound(world, focus.Who, markers, areVolumes: false);
        }
        if (ShowsVolumes)
        {
            world.FindVolumes(focus.Middle, focus.Radius, _found);
            AddFound(world, focus.Who, markers, areVolumes: true);
        }
    }

    private void AddFound(WorldView world, EntityId forWhom, List<MapMarker> markers, bool areVolumes)
    {
        foreach (EntityId who in _found)
        {
            if (world.IsHidden(who) || _kindOf(world, forWhom, who) is not { Value.Length: > 0 } kind)
            {
                continue;
            }
            MapMarkerKey key = new(Name, who);
            markers.Add(areVolumes
                ? new MapMarker(key, kind, who, world.GetVolume(who).Position)
                : new MapMarker(key, kind, who, world.TryGetGround(who, out NavigationPlace ground) ? ground.Position : world.GetPlace(who).Position) { Facing = world.GetFacing(who) });
        }
    }
}
