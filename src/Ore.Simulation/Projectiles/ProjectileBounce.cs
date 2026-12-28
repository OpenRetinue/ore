// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Projectiles;

/// <summary>How something that flies goes on after it has hit a wall or the ground.</summary>
public static class ProjectileBounce
{
    /// <summary>Turns a velocity off a surface. One that leads away from the surface only loses speed along it.</summary>
    /// <param name="velocity">At the hit.</param>
    /// <param name="normal">Of the surface. It has the length 1.</param>
    /// <param name="elasticity">The share of the speed towards the surface that comes back.</param>
    /// <param name="friction">The share of the speed along the surface that is lost.</param>
    public static Vector3 Reflect(Vector3 velocity, Vector3 normal, float elasticity, float friction)
    {
        float towards = Math.Min(0, Vector3.Dot(velocity, normal));
        Vector3 along = velocity - (towards * normal);
        return (along * (1 - friction)) - (towards * elasticity * normal);
    }
}
