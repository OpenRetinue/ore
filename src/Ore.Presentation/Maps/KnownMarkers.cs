// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.AI;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Presentation.Maps;

/// <summary>Whom the party has noticed: where they are while one of the party sees them, and then where they were last known. Of whom it is only known that somebody is there, there is no marker.</summary>
/// <remarks>A game usually shows its enemies by this source and all others by <see cref="NearMarkers"/>. If both show enemies, each of them has two markers.</remarks>
/// <param name="awareness">What actors know of each other.</param>
/// <param name="findObservers">Finds those whose knowledge counts for the one whose map it is, such as the members of the group. It gets an empty list. Of several who only remember somebody, the first counts.</param>
/// <param name="kindOf">What somebody is shown as, for the one whose map it is, or the default to leave them out.</param>
/// <param name="name">What the source is called.</param>
public sealed class KnownMarkers(
    Awareness awareness, Action<WorldView, EntityId, List<EntityId>> findObservers, Func<WorldView, EntityId, KnownOther, DefinitionId> kindOf, string name = "known")
    : MapMarkerSource(name)
{
    private readonly Awareness _awareness = awareness ?? throw new ArgumentNullException(nameof(awareness));
    private readonly Action<WorldView, EntityId, List<EntityId>> _findObservers = findObservers ?? throw new ArgumentNullException(nameof(findObservers));
    private readonly Func<WorldView, EntityId, KnownOther, DefinitionId> _kindOf = kindOf ?? throw new ArgumentNullException(nameof(kindOf));
    private readonly List<EntityId> _observers = [];
    private readonly List<KnownOther> _known = [];
    private readonly List<KnownOther> _all = [];
    private readonly Dictionary<EntityId, int> _indexOf = [];

    /// <inheritdoc/>
    public override void AddMarkers(WorldView world, in MapFocus focus, List<MapMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(markers);
        FindAll(world, focus.Who);
        foreach (KnownOther known in _all)
        {
            EntityId who = known.Other;
            if (!world.Exists(who) || world.IsAway(who) || world.IsHidden(who))
            {
                continue;
            }
            bool isSeen = known.IsSeen && world.TryGetPlace(who, out _);
            Vector3 at = isSeen ? world.GetPlace(who).Position : known.Place.Position;
            if (Vector3.DistanceSquared(at, focus.Middle) <= focus.Radius * focus.Radius && _kindOf(world, focus.Who, known) is { Value.Length: > 0 } kind)
            {
                markers.Add(new MapMarker(new MapMarkerKey(Name, who), kind, who, at) { Facing = isSeen ? world.GetFacing(who) : null, IsRemembered = !isSeen });
            }
        }
    }

    private void FindAll(WorldView world, EntityId forWhom)
    {
        _observers.Clear();
        _all.Clear();
        _indexOf.Clear();
        _findObservers(world, forWhom, _observers);
        foreach (EntityId observer in _observers)
        {
            _awareness.FindKnown(world, observer, _known);
            foreach (KnownOther known in _known)
            {
                if (known.Other == default)
                {
                    continue;
                }
                ref int index = ref CollectionsMarshal.GetValueRefOrAddDefault(_indexOf, known.Other, out bool isThere);
                if (!isThere)
                {
                    index = _all.Count;
                    _all.Add(known);
                }
                else if (known.IsSeen && !_all[index].IsSeen)
                {
                    _all[index] = known;
                }
            }
        }
    }
}
