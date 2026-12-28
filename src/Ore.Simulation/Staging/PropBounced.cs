// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>A prop of a scene that falls as a body has struck something solid. Weak strikes, and those right after another, are not told.</summary>
/// <param name="Prop">The prop.</param>
/// <param name="What">From what it is made, or the item that it stands for.</param>
/// <param name="Point">Where it struck.</param>
/// <param name="Normal">The direction away from the surface, of length 1.</param>
/// <param name="Speed">How fast it came towards the surface there, in metres per second.</param>
public readonly record struct PropBounced(EntityId Prop, DefinitionId What, Vector3 Point, Vector3 Normal, float Speed);

/// <summary>A prop of a scene that fell as a body lies still.</summary>
/// <param name="Prop">The prop.</param>
/// <param name="Point">Where the middle of it lies.</param>
public readonly record struct PropSettled(EntityId Prop, Vector3 Point);
