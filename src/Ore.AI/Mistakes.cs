// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.AI;

internal static class Mistakes
{
    // Made only for a mistake in what the game asks for.
    [IgnoreAllocation]
    public static Refusal Mistake(string template, object? subject = null, double? number = null) =>
        new(template) { Subject = subject, Number = number, IsMistake = true };
}
