// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>What came of <see cref="SetFact"/>.</summary>
public readonly record struct FactSet(FactDefinition Fact, EntityId Of, float Before, float After)
{
    /// <summary>Whether it has another value now. Otherwise nobody is told.</summary>
    public bool HasChanged => Before != After;
}
