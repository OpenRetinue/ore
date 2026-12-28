// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Simulation.Definitions;

/// <summary>Where a formula that reads nothing is worked out when the content loads.</summary>
internal sealed class NoNames : IFormulaScope
{
    public static NoNames Instance { get; } = new();

    public float ValueOf(int variable) => throw new NotSupportedException("A formula without names is asked for one.");
}
