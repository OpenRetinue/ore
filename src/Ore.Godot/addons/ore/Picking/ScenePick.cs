// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>What kind of thing is under the pointer.</summary>
public enum ScenePickKind
{
    None,
    /// <summary>A body of the world, which the host draws.</summary>
    Body,
    /// <summary>One of the nodes that the game named, such as a door or an item.</summary>
    Drawn,
    /// <summary>The ground alone.</summary>
    Ground,
}

/// <summary>What a <see cref="ScenePicker"/> found under the pointer.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Who">Who it is, or the default for the ground.</param>
/// <param name="DistanceMeters">How far from the camera, where the ray meets it as it is drawn, or its middle if the pointer is beside it.</param>
/// <param name="IsBeside">Whether the pointer is only beside it, within the margin.</param>
/// <param name="Ground">The point of the ground under the pointer, also behind a body or a thing, or null if there is none.</param>
public readonly record struct ScenePick(ScenePickKind Kind, EntityId Who, float DistanceMeters, bool IsBeside, NavigationPlace? Ground);
