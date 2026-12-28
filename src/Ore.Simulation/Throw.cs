// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;

namespace Ore.Simulation;

/// <summary>Throws from code that must allocate nothing: only a failure allocates, and the value is boxed here instead of where it is
/// passed.</summary>
internal static class Throw
{
    [DoesNotReturn]
    [IgnoreAllocation]
    public static void OutOfRange<T>(string parameter, T actual, string message) =>
        throw new ArgumentOutOfRangeException(parameter, actual, message);
}
