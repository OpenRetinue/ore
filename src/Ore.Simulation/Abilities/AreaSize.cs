// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Physics.Shapes;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>How far an area reaches with the numbers of its user.</summary>
/// <param name="Reach">The radius of a sphere or the length of a lane, in metres.</param>
/// <param name="Width">How wide a lane is, or null for a sphere.</param>
/// <param name="Height">How high a lane is.</param>
[method: JsonConstructor]
internal readonly record struct AreaSize(float Reach, float? Width, float Height)
{
    /// <summary>Finds whoever is touched, the nearest to the beginning first.</summary>
    /// <param name="world">The world.</param>
    /// <param name="middle">The middle of a sphere, or where a lane begins.</param>
    /// <param name="way">Where a lane goes, of length 1.</param>
    /// <param name="edge">How far it has come by now, in metres.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindTargets(WorldView world, Vector3 middle, Vector3 way, float edge, List<EntityId> found)
    {
        float reach = Math.Min(edge, Reach);
        if (Width is not { } width)
        {
            world.FindTargets(middle, reach, found);
            return;
        }
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(way.X, way.Z), -MathF.Asin(Math.Clamp(way.Y, -1, 1)), 0);
        world.FindTargets(new BoxShape(new(width, Height, reach), turn), middle + (way * reach / 2), middle, found);
    }
}
