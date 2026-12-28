// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <param name="Status">
/// What was found. If no goal can be reached, it is the failure that came closest:
/// <see cref="PathStatus.TooLong"/>, then <see cref="PathStatus.NoWay"/>, then
/// <see cref="PathStatus.NoGroundAtGoal"/>.
/// </param>
/// <param name="Goal">The index of the goal that the path leads to or towards, or -1 without a path.</param>
/// <param name="Length">The length of the walk in metres, beyond the corners too if it is too long. It is 0 without a
/// path.</param>
/// <param name="Cost">What the walk costs, in metres of plain ground. It is the length on ground without a price, see <see cref="INavigator.SetTerrainCost"/>.</param>
public readonly record struct PathResult(PathStatus Status, int Goal, float Length, float Cost);
