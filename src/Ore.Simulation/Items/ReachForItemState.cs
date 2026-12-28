// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal readonly record struct ReachForItemState(ReachForItemStep Step, WeakId Approach, WeakId Face);

internal enum ReachForItemStep
{
    Walks,
    Turns,
    ClosesHand,

    /// <summary>The item was asked for, and its answer comes in the same step.</summary>
    Takes,
}

internal enum ReachForItemTimer
{
    Turned,
    HasIt,
}

/// <summary>How the state of picking up and handing over is saved.</summary>
[JsonSerializable(typeof(ReachForItemState))]
internal sealed partial class ReachForItemForms : JsonSerializerContext;
