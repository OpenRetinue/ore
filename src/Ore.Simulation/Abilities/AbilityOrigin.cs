// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Which use of an ability a shot, or an entity that was left behind, comes from.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="User">Who has used it. They may be gone.</param>
/// <param name="IsReaction">Whether an event has started it, and not an order.</param>
public readonly record struct AbilityOrigin(DefinitionId Ability, EntityId User, bool IsReaction)
{
    /// <summary>Whose deed it is: the maker with <see cref="AbilitySource.Maker"/>, and otherwise <see cref="User"/>. What asks for whom a shot is an enemy or a friend, such as
    /// <see cref="Projectiles.ProjectileOptions.Meets"/>, asks this. They may be gone.</summary>
    public EntityId Source { get; init; } = User;

    /// <summary>For a shot of a weapon blow: the weapon that has shot it, such as a bow, or the default. It may be gone.</summary>
    public EntityId Weapon { get; init; }
}
