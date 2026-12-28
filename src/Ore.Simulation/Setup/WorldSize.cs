// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;

namespace Ore.Simulation.Setup;

// How far from the origin content may lie. Farther, positions in single precision are too coarse for walking and for a picture.
internal static class WorldSize
{
    public const float MostMeters = 8192;

    public static bool Holds(Vector3 point) =>
        Math.Abs(point.X) <= MostMeters && Math.Abs(point.Y) <= MostMeters && Math.Abs(point.Z) <= MostMeters;

    public static string Fault => $"It lies farther than {MostMeters} m from the origin, where positions are too coarse.";
}
