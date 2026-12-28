// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>Knows how long the clips of a body are, for whoever finds which one it plays.</summary>
public interface IClipLengths
{
    /// <summary>How long a clip is, or null if there is none of the name.</summary>
    float? GetSeconds(string clip);
}
