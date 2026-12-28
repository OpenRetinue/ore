// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>An answer that counts only by chance.</summary>
internal interface IHasChance
{
    /// <summary>How likely it is, where 1 is always. Nothing is drawn for 0 or less, or for 1 or more.</summary>
    double Chance { get; }
}
