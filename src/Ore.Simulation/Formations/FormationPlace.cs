// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Formations;

/// <summary>A place beside or behind the leader, in metres and as the leader looks.</summary>
/// <param name="Right">How far to the right, or to the left if it is negative.</param>
/// <param name="Behind">How far behind, or before them if it is negative.</param>
[method: JsonConstructor]
public readonly record struct FormationPlace(float Right, float Behind)
{
    internal float Distance => new Vector2(Right, Behind).Length();

    internal Vector3 GetPosition(Vector3 middle, float facing)
    {
        (float sin, float cos) = MathF.SinCos(facing);
        return middle + (new Vector3(-cos, 0, sin) * Right) - (new Vector3(sin, 0, cos) * Behind);
    }
}
