// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text;

namespace Ore.Simulation.Orders;

/// <summary>A step of a <see cref="ScriptedPlayer"/>: an order that is given until a goal is reached.</summary>
/// <param name="Name">What the rows and the list of the orders call it.</param>
/// <param name="MostCalls">After how many calls of <see cref="ScriptedPlayer.Update"/> it is given up. They are counted and not the steps of the world, which a talk may stop.</param>
/// <param name="Order">Gives one order, such as to attack the nearest enemy, or gives none and returns the default. It finds whom it tells and what it names anew each time, since entities do
/// not outlive a load.</param>
public sealed record ScriptedStep(string Name, int MostCalls, Func<World, PlayerOrders, OrderReply> Order)
{
    /// <summary>Whether the goal is reached. Without it the step is over with its first order, however that ends.</summary>
    public Func<WorldView, bool>? IsReached { get; init; }
}

/// <summary>How a step of a script ended.</summary>
public enum ScriptedStepEnd
{
    /// <summary>The goal was reached, or a step without one is over.</summary>
    Done,

    /// <summary>It took too many calls.</summary>
    Limit,

    /// <summary>The same reason came too often in a row.</summary>
    Stuck,
}

/// <summary>What came of a <see cref="ScriptedStep"/>.</summary>
/// <param name="Name">The name of the step.</param>
/// <param name="End">How it ended.</param>
/// <param name="Calls">After how many calls.</param>
/// <param name="Reasons">How often each reason came why an order was refused or did not end well: the kind of the refusal, or else its words or how the order ended.</param>
public sealed record ScriptedStepResult(string Name, ScriptedStepEnd End, int Calls, IReadOnlyDictionary<string, int> Reasons)
{
    /// <summary>The order that was under way when a step that failed was given up, or null for none.</summary>
    public OrderEntry? UnderWay { get; init; }

    /// <summary>For a step that failed, what was noted in the list since it began.</summary>
    public IReadOnlyList<OrderEntry> Lines { get; init; } = [];

    /// <summary>The row for a report, without the <see cref="Lines"/>, such as <c>to the gate: stuck after 270 calls, ore:no-place 10</c>.</summary>
    public override string ToString()
    {
        StringBuilder row = new();
        row.Append(CultureInfo.InvariantCulture, $"{Name}: {(End == ScriptedStepEnd.Done ? "done" : End == ScriptedStepEnd.Limit ? "limit" : "stuck")} after {Calls} calls");
        foreach ((string reason, int count) in Reasons)
        {
            row.Append(CultureInfo.InvariantCulture, $", {reason} {count}");
        }
        if (UnderWay is { } order)
        {
            row.Append(CultureInfo.InvariantCulture, $", under way: {order}");
        }
        return row.ToString();
    }
}
