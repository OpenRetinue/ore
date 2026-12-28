// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Setup;

/// <summary>What is different with a source since a save was made.</summary>
public enum SourceChange
{
    /// <summary>The save was made with it, and the game runs without it.</summary>
    Missing,

    /// <summary>The save was made without it.</summary>
    New,

    /// <summary>It has another version. Which of the two is newer is not known.</summary>
    OtherVersion,

    /// <summary>It has another place among the mods that are in both.</summary>
    OtherPlace,
}
