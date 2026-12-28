// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Presentation.Debugging;

/// <summary>The projectiles near by, each with the way that it sweeps in the next step if nothing turns or stops it.</summary>
public sealed class ProjectileLayer() : DebugLayer("projectiles")
{
    // One without a width is still to be seen.
    private const float LeastRadius = 0.03f;

    private static readonly DebugColor Flying = new(1, 0.4f, 0.2f);

    private readonly List<EntityId> _found = [];

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        world.FindProjectiles(focus.Around, focus.Radius, _found);
        float seconds = 1f / world.TicksPerSecond;
        foreach (EntityId id in _found)
        {
            Projectile projectile = world.GetProjectile(id);
            Vector3 fall = new(0, projectile.Gravity * seconds / 2, 0);
            Vector3 next = projectile.Position + ((projectile.Velocity - fall) * seconds);
            float radius = Math.Max(projectile.Radius, LeastRadius);
            drawing.Sphere(projectile.Position, radius, Flying);
            drawing.Circle(next, radius, Flying);
            drawing.Line(projectile.Position, next, Flying);
        }
    }
}
