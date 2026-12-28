// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Regions;

/// <summary>Areas that are joined to each other, numbered from 0. The areas and their links stay the same.</summary>
public interface IJoinedAreas
{
    /// <summary>How many areas there are, also those that no link joins.</summary>
    int Count { get; }

    /// <summary>How many links lead from an area to others.</summary>
    int GetLinkCount(int area);

    /// <summary>A link of an area, by its place from 0 to one less than <see cref="GetLinkCount"/>.</summary>
    AreaLink GetLink(int area, int index);
}
