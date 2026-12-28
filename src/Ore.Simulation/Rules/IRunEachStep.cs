// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Runs on every tick. Few rules need this; most wait for an event or a timer.</summary>
public interface IRunEachStep
{
    /// <summary>When in a step it runs. It may never change.</summary>
    StepPhase Phase { get; }

    /// <summary>Runs for a use that is awake. What it asks for lands before the next one runs.</summary>
    void Run(RuleContext rule);
}
