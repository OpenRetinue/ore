// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>What an ability counts as that nobody has switched on or off, see <see cref="UseAbilities.Autocast"/>.</summary>
public enum AutocastDefault
{
    /// <summary>Only what was switched on is used.</summary>
    Off,

    /// <summary>Everything is used but what was switched off, also what cannot be switched.</summary>
    On,
}
