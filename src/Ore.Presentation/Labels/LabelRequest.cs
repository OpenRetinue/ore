// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Presentation.Labels;

/// <summary>Somebody or something whose name is to be on the screen.</summary>
/// <param name="Entity">Who or what it is. Each comes once in a frame.</param>
/// <param name="Anchor">Where the middle of the box belongs, in pixels from the top left of the screen. What is behind the camera has none and is left out.</param>
/// <param name="Size">How large the box is, in pixels.</param>
/// <param name="IsPinned">Whether it goes before all others and may push them away, such as what the pointer is on.</param>
public readonly record struct LabelRequest(EntityId Entity, Vector2 Anchor, Vector2 Size, bool IsPinned = false);
