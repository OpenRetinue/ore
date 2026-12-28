// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Physics;

/// <summary>Makes the spatial indexes of a world.</summary>
public interface ISpatialIndexProvider
{
    /// <summary>Makes an empty index of its own.</summary>
    ISpatialIndex CreateIndex();
}
