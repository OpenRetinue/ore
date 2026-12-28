// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Waiting;

internal static class WaitRefusals
{
    public static readonly Refusal Nothing = new("there is no such step to wait for") { Kind = new("ore:nothing-to-wait-for") };
    public static readonly Refusal Circle = new("they would wait for each other") { Kind = new("ore:waits-in-circle") };
    public static readonly Refusal Failed = new("the step that they waited for has failed") { Kind = new("ore:awaited-failed") };
    public static readonly Refusal Missed = new("the step that they waited for has missed") { Kind = new("ore:awaited-missed") };
    public static readonly Refusal OwnerGone = new("whoever they waited for is gone") { Kind = new("ore:awaited-gone") };
    public static readonly Refusal TooLong = new("they have waited too long") { Kind = new("ore:waited-too-long") };

    [IgnoreAllocation]
    public static Refusal LacksState(NamedState state) =>
        new("the step that they waited for is done, but without '{Subject}'") { Kind = new("ore:awaited-lacks-state"), Subject = state.Name };
}
