// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;

namespace Ore.Presentation.Debugging;

/// <summary>The ground for walkers near by: the pieces that it is made of, where it ends, and what an obstacle closes.</summary>
public sealed class GroundLayer() : DebugLayer("ground")
{
    // The lines would vanish in a floor of the same height.
    private const float LiftMeters = 0.05f;

    private static readonly DebugColor Within = new(0.2f, 0.45f, 0.5f), Border = new(0.3f, 0.9f, 1), Closed = new(1, 0.3f, 0.3f);

    private readonly List<GroundLine> _lines = [];

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        world.FindGroundLines(focus.Around, focus.Radius, _lines);
        Vector3 lift = new(0, LiftMeters, 0);
        foreach (GroundLine line in _lines)
        {
            DebugColor color = line.Kind switch
            {
                GroundLineKind.Border => Border,
                GroundLineKind.Closed => Closed,
                _ => Within,
            };
            drawing.Line(line.Start + lift, line.End + lift, color);
        }
    }
}
