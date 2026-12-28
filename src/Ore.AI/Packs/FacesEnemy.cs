// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.AI.Packs;

/// <summary>A rule on a group whose formation faces the enemy while its leader is on no walk. Content calls it <c>ai:faces-enemy</c>.</summary>
/// <remarks>It is whoever is the greatest threat to the leader, of those who are nearly equal the nearer one, or without a threat to them the nearest whom any member knows. Once there is nobody, the places stay as they are until the
/// leader goes on.</remarks>
public sealed record FacesEnemy : RuleParameters
{
    /// <summary>How often the group looks where the enemy is, in seconds.</summary>
    public float Every { get; init; } = 1;
}
