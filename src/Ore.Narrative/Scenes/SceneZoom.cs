// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;

namespace Ore.Narrative.Scenes;

/// <summary>When the field of view changes during a <see cref="SceneFlight"/>, if not along with the movement.</summary>
public sealed record SceneZoom
{
    /// <summary>How many seconds after the flight it begins.</summary>
    public float After { get; init; }

    /// <summary>How long it takes, above 0. It ends with the flight at the latest.</summary>
    public required float Seconds { get; init; }

    /// <summary>Where it is slow.</summary>
    public Easing Easing { get; init; }
}
