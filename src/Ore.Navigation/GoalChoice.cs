// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>Which of several goals a path leads to. One within the longest length goes before one beyond it.</summary>
public enum GoalChoice
{
    /// <summary>The goal whose path is the shortest.</summary>
    ShortestWalk,

    /// <summary>The first goal in the caller's order that can be reached.</summary>
    FirstInOrder,
}
