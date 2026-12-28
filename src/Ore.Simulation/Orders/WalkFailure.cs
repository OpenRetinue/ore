// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Orders;

/// <summary>Why an order fails when its walk does. An order of a game that walks somewhere fails with these, so that texts, the brain and whoever gave the order know the
/// reason as they do for the orders of the engine.</summary>
public static class WalkFailure
{
    /// <summary>No way leads to where it has to go.</summary>
    public static Refusal NoWay { get; } = new("no way leads there") { Kind = new("ore:no-way") };

    /// <summary>Something else moves the walker, such as another walk.</summary>
    public static Refusal Taken { get; } = new("something else moves them") { Kind = new("ore:moved") };

    /// <summary>The walker comes no further, such as where others stand in the way.</summary>
    public static Refusal Stuck { get; } = new("they come no further") { Kind = new("ore:stuck") };

    /// <summary>The walker was put somewhere else, as by <see cref="PutBodies"/>, and does not go on from there.</summary>
    public static Refusal Put { get; } = new("they were put somewhere else") { Kind = new("ore:put-elsewhere") };

    private static readonly Refusal Cancelled = new("the walk was ended") { Kind = new("ore:walk-ended") };

    /// <summary>Why an order fails whose walk ended like that.</summary>
    /// <param name="result">How it ended, from <see cref="WalkEnded"/>.</param>
    public static Refusal Of(WalkResult result) => result switch
    {
        WalkResult.NoPath => NoWay,
        WalkResult.StoppedNearGoal or WalkResult.GaveUp => Stuck,
        WalkResult.Replaced => Taken,
        WalkResult.Put => Put,
        _ => Cancelled,
    };
}
