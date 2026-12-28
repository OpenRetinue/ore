// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>What a <see cref="LocalPathPlanner"/> remembers of a walk. Save it with the walker.</summary>
/// <param name="IsOnWayAround">Whether the path is a way around that was found.</param>
/// <param name="Searches">How many ways around were found since the walker last came nearer to its goal.</param>
/// <param name="LeastMetersLeft">The length of the shortest of them.</param>
/// <param name="CountedAt">Where the last one that counts was found.</param>
/// <param name="HasMoved">Whether the walker has been farther than a metre from there since.</param>
/// <param name="SecondsCounted">How long ago that was.</param>
/// <param name="Goal">The <see cref="LocalPathRequest.Goal"/> that they were for.</param>
/// <param name="SearchedAt">Where the last search was, whether or not it found a way.</param>
/// <param name="SecondsToSearch">How long no new search starts, unless the walker is a metre away from there.</param>
/// <param name="HasOtherEnd">Whether the way around ends elsewhere within the range, since somebody stood at the end of the path.</param>
public readonly record struct LocalPathProgress(
    bool IsOnWayAround,
    int Searches,
    float LeastMetersLeft,
    Vector3 CountedAt,
    bool HasMoved,
    float SecondsCounted,
    Vector3 Goal,
    Vector3 SearchedAt,
    float SecondsToSearch,
    bool HasOtherEnd = false)
{
    /// <summary>For a new order.</summary>
    public static LocalPathProgress Start => default;
}
