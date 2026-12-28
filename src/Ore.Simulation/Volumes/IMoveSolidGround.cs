// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Volumes;

/// <summary>A rule that says where a piece of the solid ground is because of its owner, such as the deck of a platform, or whether it is there at all. Once no rule says so any
/// more, such as when the owner is removed, the piece is taken away.</summary>
/// <remarks>It is asked as <see cref="IOpenGround"/> is, and each time that its owner is moved as a platform. So it works this out from the state and changes nothing.</remarks>
public interface IMoveSolidGround
{
    /// <returns>Where the piece is now, or null for none, which is as if no rule spoke of it. A piece that the ground does not have is left out.</returns>
    SolidPiece? GetSolidGround(RuleAnswer rule);
}

/// <summary>A piece of the solid ground at its place.</summary>
/// <param name="Key">Names it, as in <see cref="ISolidGround.Move"/>. It is below 2^63, for the keys from there on are those of the world.</param>
/// <param name="Position">Where it is.</param>
/// <param name="Orientation">How it is turned.</param>
public readonly record struct SolidPiece(ulong Key, Vector3 Position, Quaternion Orientation)
{
    /// <summary>Whether it is away now, as in <see cref="ISolidGround.SetAway"/>, so that nothing touches or finds it.</summary>
    public bool IsAway { get; init; }
}
