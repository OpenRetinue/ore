// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Things;

/// <summary>From where it is measured how far away a shake is.</summary>
public enum ShakeDistance
{
    /// <summary>The camera itself, also while a shot shows something else.</summary>
    Camera,

    /// <summary>Whom the camera of the player follows, also while a shot shows something else.</summary>
    Focus,
}
