// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

namespace Ore.Godot;

/// <summary>What a body does now, of which exactly one holds.</summary>
public enum BodyMode
{
    /// <summary>Stands, walks or runs by how fast it is drawn to move.</summary>
    Moving,
    Acting,
    /// <summary>Plays a clip that content names.</summary>
    Performing,
    Thrown,
    Lying,
    GettingUp,
    Reacting,
    /// <summary>Stands and repeats a clip for as long as something lasts, such as a talk.</summary>
    Lasting,
}
