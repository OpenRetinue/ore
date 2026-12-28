// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A walk is over, and nothing of it moves the body any more. Each walk that was attached tells this once, unless its body
/// was removed. All bodies have moved by then, and the other walks that ended in this step have ended.</summary>
/// <param name="Body">Who walked.</param>
/// <param name="Walk">The use of the rule, to tell it from a walk that has begun since.</param>
/// <param name="Result">How it ended.</param>
/// <param name="NewWalk">The walk that has replaced it, or the default.</param>
// In the order of declaration the speed would make it larger for every walk.
[StructLayout(LayoutKind.Auto)]
public readonly record struct WalkEnded(EntityId Body, EntityId Walk, WalkResult Result, EntityId NewWalk = default)
{
    /// <summary>How fast it went at most to arrive in time, for the walk that goes on after it, or 0 for one without a time.</summary>
    internal float MostSpeed { get; init; }
}
