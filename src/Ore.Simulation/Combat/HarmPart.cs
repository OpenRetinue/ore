// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>What came of one part of some harm.</summary>
/// <param name="Kind">The game's kind of harm, such as fire.</param>
/// <param name="BeforeResistance">The amount that was drawn.</param>
/// <param name="AfterResistance">What the target did not resist of it.</param>
/// <param name="Absorbed">What rules took away from that.</param>
public readonly record struct HarmPart(DefinitionId Kind, double BeforeResistance, double AfterResistance, double Absorbed)
{
    /// <summary>What is neither resisted nor absorbed.</summary>
    public double Left => AfterResistance - Absorbed;
}
