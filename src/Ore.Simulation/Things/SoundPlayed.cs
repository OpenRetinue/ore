// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Content has asked for a sound, for whatever plays sounds.</summary>
/// <param name="At">Who or what makes it, or the entity of the world for nobody.</param>
/// <param name="Sound">What it is called where sounds are played.</param>
/// <param name="Point">Where it is, if nobody makes it. Without it such a sound is heard everywhere.</param>
public readonly record struct SoundPlayed(EntityId At, string Sound, Vector3? Point)
{
    /// <summary>How loud it is, as a factor beside what the game says of the sound. Whatever plays it draws from the range.</summary>
    public NumberRange Volume { get; init; } = NumberRange.One;

    /// <summary>How high and fast it is, as a factor of the same kind. 2 is an octave higher.</summary>
    public NumberRange Pitch { get; init; } = NumberRange.One;
}
