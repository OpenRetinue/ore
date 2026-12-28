// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>A role or a thing of a level, as a function such as <c>distance(captain, activator)</c> names it.</summary>
public sealed record RoleOrThing(DefinitionId Id) : IDefinition
{
    private bool IsPoint => Id.Value == PlaceName.Point;

    /// <summary>Who or what it is now, or null if nobody has the role or the thing is not there. A <see cref="FactScope.Point"/> is nobody.</summary>
    public EntityId? Find(FactScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return IsPoint ? null
            : scope.Has(Id.Value) ? scope.World.Exists(scope[Id.Value]) ? scope[Id.Value] : null
            : scope.World.TryFind(Id, out EntityId thing) ? thing
            : null;
    }

    /// <summary>The metres between two, or <see cref="float.NaN"/> if one of them is not there.</summary>
    public static float DistanceBetween(FactScope scope, RoleOrThing first, RoleOrThing second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return first.FindPosition(scope) is { } from && second.FindPosition(scope) is { } to ? Vector3.Distance(from, to) : float.NaN;
    }

    /// <summary>What is wrong with it for a function that asks about somebody, or null. It is for the check of such a <see cref="GameFunction"/>.</summary>
    public string? FindFaultAsSomebody() => IsPoint ? $"'{PlaceName.Point}' is a place, so only 'distance' can be asked about it" : null;

    private Vector3? FindPosition(FactScope scope) =>
        IsPoint ? scope.Point
            : Find(scope) is not { } who ? null
            : scope.World.TryGetPlace(who, out NavigationPlace place) ? place.Position
            : scope.World.IsVolume(who) ? scope.World.GetVolume(who).Position
            : null;
}
