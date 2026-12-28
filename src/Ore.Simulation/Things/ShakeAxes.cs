// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Things;

/// <summary>Along whose axes a shake moves the camera.</summary>
public enum ShakeAxes
{
    /// <summary>To the right of the picture, up and into it.</summary>
    Camera,

    /// <summary>The axes of the world, so that Y is up however the camera looks.</summary>
    World,
}
