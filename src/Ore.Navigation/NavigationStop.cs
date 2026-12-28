// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>Ground that is there only at times, such as the deck of a moving platform at one of its stops, for the build of a navigation mesh. It is closed until
/// <see cref="INavigator.SetClosed"/> opens it, and joins the ground around it then. While it is closed, everybody keeps away from its edge as from that of a hole,
/// also on another stop beside it.</summary>
public sealed record NavigationStop
{
    /// <summary>What a tool calls it that lists the stops which join nothing, such as the thing and its position.</summary>
    public required string Name { get; init; }

    /// <summary>The deck, in a frame of its own whose Y axis points up and in which the floor of the deck is at height 0. The build adds a rim around it, so that it
    /// joins ground that is up to 10 cm away, unless <see cref="HasRim"/> is false. A hole or a notch in it stays one if it is wider than 0.6 m, since the rim takes 0.3 m on each side.</summary>
    public required IReadOnlyList<Vector3> Vertices { get; init; }

    /// <summary>Three indices of vertices for each triangle, counter-clockwise when seen from above.</summary>
    public required IReadOnlyList<int> Triangles { get; init; }

    /// <summary>Boxes that can close the ground of the deck while its platform is on the way, in that frame, such as those of crates that ride along. With them the ground of
    /// <see cref="INavigator.MakeDeck"/> is prepared for <see cref="INavigator.SetObstacle"/>. They change nothing at the stop itself.</summary>
    public IReadOnlyList<NavigationObstacle> PreparedObstacles { get; init; } = [];

    /// <summary>Where the origin of that frame is, in world coordinates.</summary>
    public required Vector3 Position { get; init; }

    /// <summary>How the frame is turned about the vertical axis, as in <see cref="NavigationObstacle"/>.</summary>
    public float YawRadians { get; init; }

    /// <summary>Whether the build adds a flat rim. Without one the floor may be uneven, such as a rock bridge, and joins the ground beside it where the two meet. While it is
    /// closed, so is all other ground from about a walker's height below its lowest corner to 2 m above its highest.</summary>
    public bool HasRim { get; init; } = true;

    /// <summary>Whether the build leaves it out if its whole deck lies on or under floor of the geometry, at most 10 cm above it. The floor is then as if the stop did not exist,
    /// and whoever comes with the deck stands on the floor. What rises from the deck higher than a walker climbs does not count. Without this, the floor there is closed
    /// while the stop is.</summary>
    public bool GivesWayToFloor { get; init; }

    /// <summary>The layers of its ground.</summary>
    public uint Layers { get; init; } = 1;

    /// <summary>The terrain of its ground, as in <see cref="INavigator.Terrains"/>, or null for plain ground.</summary>
    public string? Terrain { get; init; }

    /// <summary>Whether it is to join other ground. If not, such as in a pit, nobody is told that it does not.</summary>
    public bool Joins { get; init; } = true;
}
