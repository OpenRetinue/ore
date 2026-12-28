// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Presentation.Labels;

/// <summary>Where the box of a <see cref="LabelRequest"/> is in this frame.</summary>
/// <param name="Entity">Who or what it is.</param>
/// <param name="Position">The top left of the box, in pixels.</param>
/// <param name="Size">How large the box is, in pixels.</param>
/// <param name="Anchor">Where the box belongs, such as for a line from a box that had to move away.</param>
/// <param name="IsShown">Whether it is shown. The other values mean nothing if not.</param>
/// <param name="More">How many on the screen that found no place are nearer to this one than to any other that is shown.</param>
public readonly record struct PlacedLabel(EntityId Entity, Vector2 Position, Vector2 Size, Vector2 Anchor, bool IsShown, int More);
