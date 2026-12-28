// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What came of a request that nobody in the world waits for.</summary>
internal sealed class RequestAnswer<TOutcome>
    where TOutcome : struct
{
    public TOutcome Outcome { get; set; }

    public Refusal? Refusal { get; set; }
}
