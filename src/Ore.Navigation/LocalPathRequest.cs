// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>Who asks a <see cref="LocalPathPlanner"/> for a way around others.</summary>
public readonly record struct LocalPathRequest
{
    /// <summary>The walker's kind, from <see cref="INavigator.AddAgentType"/>.</summary>
    public required int AgentType { get; init; }

    /// <summary>Where the walker is.</summary>
    public required NavigationPlace Place { get; init; }

    /// <summary>The radius of the walker's body, in metres.</summary>
    public required float Radius { get; init; }

    /// <summary>The height of its body, in metres. Who stands this much higher or lower is on another floor.</summary>
    public required float Height { get; init; }

    /// <summary>
    /// What tells one walk from the next. It stays the same as long as the walker wants to get to the same place, also where
    /// its path ends somewhere else after each search, such as one that only leads near the goal. If it changes, the
    /// searches are counted anew.
    /// </summary>
    public required Vector3 Goal { get; init; }

    /// <summary>
    /// How near to <see cref="RangeCenter"/> the walk may end, in metres. If somebody stands at the end of the path, the way leads to
    /// another place within this range. 0 for a walk that ends only there.
    /// </summary>
    public float Range { get; init; }

    /// <summary>The goal that the path leads to, as in <see cref="PathRequest.Goals"/>.</summary>
    public Vector3 RangeCenter { get; init; }

    /// <summary>The corner of the path that the walker goes to.</summary>
    public required int NextCorner { get; init; }

    /// <summary>How long a step is.</summary>
    public required float StepSeconds { get; init; }
}
