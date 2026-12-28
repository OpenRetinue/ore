// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Physics;

/// <summary>Gets what an <see cref="ISpatialIndex"/> finds.</summary>
public interface ISpatialIndexFound
{
    /// <summary>Called once for each entry whose bounds overlap the box, with its key and its bounds.</summary>
    void Found(ulong key, in BoundingBox bounds);
}
