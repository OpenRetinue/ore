// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>When a rule replaces an outcome. Within a stage the rules of the targets come first, and then the order is that
/// of attachment.</summary>
public enum ReplaceStage
{
    /// <summary>Nothing comes of it at all.</summary>
    Cancel,

    /// <summary>A part of it is taken away, such as by a shield.</summary>
    Absorb,

    /// <summary>Something is kept from falling below a minimum, such as life.</summary>
    Floor,
}
