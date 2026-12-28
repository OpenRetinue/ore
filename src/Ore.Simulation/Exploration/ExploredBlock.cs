// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Exploration;

/// <summary>The squares of a layer are kept in blocks of 8 by 8, each square with a level from 0 to 15.</summary>
/// <param name="Region">The region of the layer.</param>
/// <param name="Floor">Its floor, or null for the one without a name.</param>
/// <param name="X">Which block it is along X.</param>
/// <param name="Z">Which block it is along Z.</param>
/// <param name="Rows01">The levels of the first two rows, 4 bits each.</param>
/// <param name="Rows23">Those of the next two.</param>
/// <param name="Rows45">Those of the next two.</param>
/// <param name="Rows67">Those of the last two.</param>
internal readonly record struct ExploredBlock(string Region, string? Floor, int X, int Z, ulong Rows01 = 0, ulong Rows23 = 0, ulong Rows45 = 0, ulong Rows67 = 0)
{
    public const int Side = 8;
    public const int Whole = 15;

    public int GetLevel(int x, int z) => (int)(RowsAt(z) >> ShiftOf(x, z)) & Whole;

    public ExploredBlock Raise(int x, int z, int level)
    {
        if (GetLevel(x, z) >= level)
        {
            return this;
        }
        ulong rows = (RowsAt(z) & ~((ulong)Whole << ShiftOf(x, z))) | ((ulong)level << ShiftOf(x, z));
        return (z >> 1) switch
        {
            0 => this with { Rows01 = rows },
            1 => this with { Rows23 = rows },
            2 => this with { Rows45 = rows },
            _ => this with { Rows67 = rows },
        };
    }

    public bool IsAt(in ExploredBlock other) => X == other.X && Z == other.Z && Region == other.Region && Floor == other.Floor;

    private ulong RowsAt(int z) => (z >> 1) switch { 0 => Rows01, 1 => Rows23, 2 => Rows45, _ => Rows67 };

    private static int ShiftOf(int x, int z) => (((z & 1) * Side) + x) * 4;
}

/// <summary>How far an explorer has come with looking around.</summary>
/// <param name="HasBegun">Whether they have looked at all.</param>
/// <param name="IsAgain">Whether something that hid a part has changed since, so that they look once more.</param>
/// <param name="StartedAt">The tick at which the look began.</param>
/// <param name="Next">The next square of the order from near to far, or their number once the look is over.</param>
/// <param name="Layer">The number of the layer that they were on.</param>
/// <param name="X">Where their feet were, as the Y and Z.</param>
/// <param name="Y"></param>
/// <param name="Z"></param>
/// <param name="EyesAbove">How high their eyes are above that.</param>
/// <param name="SlopeX">How much the ground rises there for each metre along X.</param>
/// <param name="SlopeZ">The same along Z.</param>
/// <param name="SightChanges">The number of <see cref="WorldView.SightChanges"/> that they have seen.</param>
internal readonly record struct Look(
    bool HasBegun, bool IsAgain, long StartedAt, int Next, int Layer, float X, float Y, float Z, float EyesAbove, float SlopeX, float SlopeZ, long SightChanges);

[JsonSerializable(typeof(ExploredBlock))]
[JsonSerializable(typeof(Look))]
internal sealed partial class ExplorationForms : JsonSerializerContext;
