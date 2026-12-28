// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What counts as the same when several rules are attached to one owner. Uses with an equal one form a stack, also those
/// of different rules.</summary>
/// <param name="Name">The name of the stack.</param>
/// <param name="IsPerSource">Whether each source has a stack of its own. All without a source share one then. The same name with
/// and without this are two stacks.</param>
public readonly record struct StackId(string Name, bool IsPerSource = false)
{
    /// <summary>Whether the uses wait in line, such as the orders of an actor. The first one is awake, together with one that it
    /// <see cref="Rule{TParameters}.LeavesRoomFor">leaves room for</see>, and the next has its turn when that has ended. <see cref="Attach.Placing"/> says where one goes that arrives, and its strength is not asked for. Only what
    /// ends by itself belongs in a line: behind somebody who stands idle, everything waits for ever.</summary>
    public bool IsLine { get; init; }
}
