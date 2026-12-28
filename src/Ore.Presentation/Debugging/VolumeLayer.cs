// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Debugging;

/// <summary>The volumes near by, such as traps, auras and exits, with how many are inside. Those that are off are grey.</summary>
public sealed class VolumeLayer() : DebugLayer("volumes")
{
    private static readonly DebugColor On = new(0.3f, 1, 0.4f);

    private readonly List<EntityId> _found = [];
    private readonly List<EntityId> _inside = [];

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        world.FindVolumes(focus.Around, focus.Radius, _found);
        foreach (EntityId id in _found)
        {
            Volume volume = world.GetVolume(id);
            DebugColor color = volume.IsOff ? DebugColor.Grey : On;
            drawing.Shape(volume.Shape, volume.Position, color);
            world.FindInside(id, _inside);
            string name = NameOf(world, id);
            drawing.Text(volume.Position, _inside.Count == 0 ? name : $"{name}: {_inside.Count}", color);
        }
    }
}
