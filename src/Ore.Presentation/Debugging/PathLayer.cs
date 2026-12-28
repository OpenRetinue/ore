// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Movement;

namespace Ore.Presentation.Debugging;

/// <summary>The way ahead of whoever is selected: the corners that they have yet to pass and the goal that they want to come to, which lies elsewhere where no way
/// leads to it. It is grey while something holds them up.</summary>
public sealed class PathLayer() : DebugLayer("paths")
{
    private const float CornerMeters = 0.12f;

    // So that the ground does not hide it.
    private static readonly Vector3 Above = new(0, 0.1f, 0);
    private static readonly DebugColor Way = new(0.2f, 0.9f, 1), Goal = new(1, 0.85f, 0.2f);

    private readonly List<NavigationPlace> _corners = [];

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        if (!world.Exists(focus.Selected) || !world.TryGetPlace(focus.Selected, out NavigationPlace place) || !world.TryGetWalk(focus.Selected, out CurrentWalk walk))
        {
            return;
        }
        DebugColor color = world.IsAwake(walk.Walk) ? Way : DebugColor.Grey;
        world.GetPathAhead(walk.Walk, _corners);
        Vector3 before = place.Position + Above;
        foreach (NavigationPlace corner in _corners)
        {
            drawing.Line(before, corner.Position + Above, color);
            drawing.Circle(corner.Position + Above, CornerMeters, color);
            before = corner.Position + Above;
        }
        if (walk.Goal is { } goal)
        {
            drawing.Circle(goal.Position + Above, 2 * CornerMeters, Goal);
            drawing.Text(goal.Position + (6 * Above), _corners.Count == 0 ? "no path yet" : $"{walk.Speed:0.0} m/s", Goal);
        }
    }
}
