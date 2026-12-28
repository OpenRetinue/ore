// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>Somebody living who is limp, see <see cref="Ragdoll"/>.</summary>
/// <param name="Rule">The rule that keeps them so.</param>
/// <param name="IsHeld">Whether something moves the body, such as a lift, a throw or a fall. Otherwise it falls on freely, or lies.</param>
/// <param name="HasBones">Whether <see cref="WorldView.TryReadBones"/> reads its bones. Otherwise the body is moved stiff.</param>
public readonly record struct CurrentRagdoll(EntityId Rule, bool IsHeld, bool HasBones);
