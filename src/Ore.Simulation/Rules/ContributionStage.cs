// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>How a contribution to a value counts, in the order in which the stages are applied.</summary>
public enum ContributionStage
{
    /// <summary>An amount that is added before all else.</summary>
    Add,

    /// <summary>A share that is added to the others, so +20% and +30% make +50%.</summary>
    Scale,

    /// <summary>A factor on what the first two have made. Each one multiplies.</summary>
    Multiply,

    /// <summary>A minimum. The highest of several counts.</summary>
    AtLeast,

    /// <summary>A maximum. The lowest of several counts, also against a higher minimum.</summary>
    AtMost,

    /// <summary>Takes the place of everything else.</summary>
    Set,
}
