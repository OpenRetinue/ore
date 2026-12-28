// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>Makes an array in code that must allocate nothing: a result or a state that is read later and never changed, or a buffer for
/// more than fits on the stack. It is meant for what does not happen on a steady step; the arrays made on one that still go through it
/// are known allocations to remove, which the check of a step at run time counts.</summary>
internal static class Allocate
{
    [IgnoreAllocation]
    public static T[] Array<T>(int count) => new T[count];
}
