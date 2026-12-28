// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>A question for a path.</summary>
public readonly ref struct PathRequest
{
    /// <summary>The walker's kind, from <see cref="INavigator.AddAgentType"/>.</summary>
    public required int AgentType { get; init; }

    /// <summary>Where the walker is. Closed ground is a valid start: a walker caught on it finds a way out.</summary>
    public required NavigationPlace Start { get; init; }

    /// <summary>The places to choose from.</summary>
    public required ReadOnlySpan<NavigationPlace> Goals { get; init; }

    /// <summary>Which of the goals to lead to. It is the shortest walk unless it says otherwise.</summary>
    public GoalChoice GoalChoice { get; init; }

    /// <summary>
    /// The path ends where it first comes this near to the goal, in metres and in three dimensions. A goal above the
    /// ground needs a range.
    /// </summary>
    public float Range { get; init; }

    /// <summary>
    /// The longest walk in metres. If every way is longer, the answer is <see cref="PathStatus.TooLong"/>, and the
    /// corners end after this length.
    /// </summary>
    public float MaxLength { get; init; } = float.PositiveInfinity;

    /// <summary>
    /// Whether to lead to the nearest reachable place when no goal can be reached. It is the one nearest to any goal,
    /// or to the first goal when their order counts.
    /// </summary>
    public bool AllowNearestReachable { get; init; }

    /// <summary>A search to take the way from, if it has reached the start and leads to the ground of the goal. Otherwise the request is searched alone.</summary>
    public ISharedPathSearch? SharedSearch { get; init; }

    /// <summary>Makes a request with the defaults; its required members still have to be set.</summary>
    public PathRequest()
    {
    }
}
