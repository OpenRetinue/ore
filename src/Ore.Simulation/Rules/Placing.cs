// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Where a rule goes that arrives in a line, as <see cref="StackId.IsLine"/> says.</summary>
public enum Placing
{
    /// <summary>It takes the place of all that are in the line.</summary>
    Replace,

    /// <summary>It comes before the present one, which sleeps until then and goes on afterwards.</summary>
    InFront,

    /// <summary>It comes after all the others. The present one is not asked, since nothing interrupts it.</summary>
    AtEnd,

    /// <summary>As <see cref="AtEnd"/>, but <see cref="Rule{TParameters}.Meet"/> is asked about each that waits, so that it can take the place
    /// of one.</summary>
    AtEndOrReplace,

    /// <summary>As a step after the orders that a player or the game has given, or as <see cref="Replace"/> if there are none. While it waits, <see cref="Rule{TParameters}.CheckAhead"/> has
    /// been asked in place of <see cref="Rule{TParameters}.Check"/>, which follows when its turn comes. If one before it fails, it ends with that, see
    /// <see cref="Orders.OrderOptions.WhenAStepFails"/>. An order of a player or the game that waits by <see cref="AtEndOrReplace"/> takes the place of all such steps.</summary>
    AsStep,
}
