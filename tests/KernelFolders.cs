// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

/// <summary>The folders of <c>Ore.Simulation</c> that are its kernel, together with the files outside a folder: what its rules ask in the middle of a step, and the markers
/// that every part may put in it. Every other folder is a mechanism, also one within these, such as <c>Items/Modifiers</c>.</summary>
internal static class KernelFolders
{
    public static readonly string[] Names =
    [
        "Actors", "Combat", "Facts", "Formations", "Groups", "Items", "Movement", "Orders", "Profiling", "Projectiles", "Ragdolls", "Rules", "State", "Volumes",
    ];
}
