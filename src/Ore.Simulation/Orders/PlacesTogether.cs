// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Finds places for several whom content sends to one place together. The first of them goes there, and the others keep the places that they have to the first now. These do
/// not turn with the way.</summary>
public static class PlacesTogether
{
    // In metres. Whoever is farther from the first than this is not with them.
    private const float Near = 8;

    // How far from somebody a walk to them ends, and how much room is between two who are put side by side.
    internal const float Beside = 0.5f;

    /// <summary>Finds where a walk of the first of them to somebody or something ends: beside a body, on the side from which they come, and otherwise at the place.</summary>
    /// <param name="world">The world.</param>
    /// <param name="all">Who goes there. Whoever has no place does not count.</param>
    /// <param name="to">To whom, or to what.</param>
    /// <returns>The point, or null if nobody goes or the goal is nowhere.</returns>
    public static Vector3? FindEnd(WorldView world, IReadOnlyList<EntityId> all, EntityId to)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (FindFirst(world, all) is not { } first || !world.Exists(to) || !(world.TryGetPlaceOnGround(to, out _) || world.IsVolume(to)))
        {
            return null;
        }
        (Vector3 from, Vector3 place) = (world.GetPlace(first).Position, EntityMaker.PlaceAt(world, to).Place.Position);
        (float length, float range) = (Vector3.Distance(from, place), GetRange(world, first, to));
        return range == 0 ? place : length > range ? Vector3.Lerp(place, from, range / length) : from;
    }

    /// <summary>Finds the place of each: for the first the goal, and for the others as far from it, and on the same side, as they are from the first now. Behind a wall or without ground it is as near
    /// to that as the straight way from the goal leads.</summary>
    /// <param name="world">The world.</param>
    /// <param name="all">Who goes there.</param>
    /// <param name="goal">Where the first goes.</param>
    /// <returns>The points in the order of <paramref name="all"/>, with null for whoever has no place.</returns>
    public static IReadOnlyList<Vector3?> Keep(WorldView world, IReadOnlyList<EntityId> all, Vector3 goal)
    {
        ArgumentNullException.ThrowIfNull(world);
        EntityId? first = FindFirst(world, all);
        return [.. all.Select(who => who == first ? goal : HasPlace(world, who) ? Move(world, new(goal), goal + OffsetOf(world, first!.Value, who)).Position : (Vector3?)null)];
    }

    /// <summary>Finds places for all of them at once: as they stand now if all are near the first, and otherwise side by side, in turn right and left of the first.</summary>
    internal static NavigationPlace[] Arrange(WorldView world, IReadOnlyList<EntityId> all, NavigationPlace goal, float facing)
    {
        if (all.All(who => OffsetOf(world, all[0], who).Length() <= Near))
        {
            return [.. all.Select((who, index) => index == 0 ? goal : Move(world, goal, goal.Position + OffsetOf(world, all[0], who)))];
        }
        float apart = (2 * all.Max(who => world.TryGetBody(who, out CylinderShape body) ? body.Radius : 0)) + Beside;
        return [.. all.Select((_, index) => index == 0 ? goal
            : Move(world, goal, new FormationPlace((index + 1) / 2 * (index % 2 == 0 ? -apart : apart), 0).GetPosition(goal.Position, facing)))];
    }

    /// <summary>How near a walk to somebody ends, or 0 for a thing without a body.</summary>
    internal static float GetRange(WorldView world, EntityId who, EntityId to) =>
        world.TryGetBody(to, out CylinderShape other) && world.TryGetBody(who, out CylinderShape own) ? own.Radius + other.Radius + Beside : 0;

    private static EntityId? FindFirst(WorldView world, IReadOnlyList<EntityId> all) => all.Where(who => HasPlace(world, who)).Select(static who => (EntityId?)who).FirstOrDefault();

    private static bool HasPlace(WorldView world, EntityId who) => world.Exists(who) && world.TryGetPlace(who, out _);

    private static Vector3 OffsetOf(WorldView world, EntityId first, EntityId who) =>
        (world.GetPlace(who).Position - world.GetPlace(first).Position) with { Y = 0 };

    private static NavigationPlace Move(WorldView world, NavigationPlace goal, Vector3 point) =>
        world.TryMoveAlong(default, goal, point, out NavigationPlace reached) ? reached : goal;
}
