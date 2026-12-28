// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Bodies;

/// <summary>A clip of walking or running on the spot.</summary>
/// <param name="Speed">How fast somebody of the size of the model goes, in metres per second, when the feet of the clip do not
/// slide.</param>
/// <param name="Seconds">How long one cycle takes, which is one step of each foot.</param>
public readonly record struct GaitClip(float Speed, float Seconds)
{
    /// <summary>How far one cycle goes, in metres.</summary>
    public float Stride => Speed * Seconds;
}
