// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>A part of space that notices who is in it, such as a trap or a fire on the ground. An entity can be one, and its rules say
/// what that does.</summary>
/// <remarks>
/// Somebody is inside if the point on which they stand is in the shape or on its edge, also in height. So whoever jumps over a low
/// volume is not in it. A volume on the ground should reach below the ground too, since nobody stands exactly on it and the ground
/// may slope, but not as far as the floor below.
/// <para>A rule of a volume is asked and told about whatever concerns somebody inside, with <see cref="Rules.Role.IsPlace"/> and
/// <see cref="Rules.AsPlace"/>. So mud can contribute to how fast they move, and a sanctuary can refuse every blow.</para>
/// </remarks>
public readonly record struct Volume
{
    /// <summary>One that stays where it is.</summary>
    /// <param name="shape">Its shape.</param>
    /// <param name="position">The middle of the shape, also in height, in world coordinates.</param>
    public Volume(VolumeShape shape, Vector3 position)
    {
        Shape = shape;
        Position = position;
    }

    /// <summary>One that somebody carries, such as an aura. The middle of the shape is the point on which they stand, and they are
    /// inside too. It leaves the active world and returns with its carrier, and is removed with them. Their death changes nothing, so
    /// a rule that creates it with <see cref="Rules.Lasts.WhileAwake"/> creates it again when it awakes.</summary>
    /// <param name="shape">Its shape. A box does not turn with the carrier.</param>
    /// <param name="carrier">Who carries it. It has to have a place.</param>
    /// <exception cref="ArgumentException">The carrier is the default.</exception>
    public Volume(VolumeShape shape, EntityId carrier)
    {
        Shape = shape;
        Carrier = carrier != default ? carrier : throw new ArgumentException("The default identifier carries nothing.", nameof(carrier));
    }

    /// <summary>Its shape, around <see cref="Position"/>.</summary>
    public VolumeShape Shape { get; init; }

    /// <summary>The middle of the shape, also in height, in world coordinates. For one that is carried it is known once it exists.
    /// </summary>
    public Vector3 Position { get; internal init; }

    /// <summary>Who carries it, or the default for nobody.</summary>
    public EntityId Carrier { get; }

    /// <summary>Whether it is on the ground, such as a trap or a fire, so that nobody who hovers (<see cref="Movement.Hover"/>) is inside.</summary>
    public bool IsOnGround { get; init; }

    /// <summary>Whether nobody is inside for now.</summary>
    public bool IsOff { get; init; }
}
