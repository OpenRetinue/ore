// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>What somebody does and why, see <see cref="Brains.Explain"/>.</summary>
/// <param name="Brain">What decides for them now. Of several brains that is the one that is awake.</param>
/// <param name="Present">Their present order, or null.</param>
/// <param name="IsOwn">Whether their brain gave it.</param>
/// <param name="Answers">What the choices say now, up to the one that wins. If the present order is not the brain's own, they count only
/// once it is over.</param>
public sealed record BrainReport(Brain Brain, RuleParameters? Present, bool IsOwn, IReadOnlyList<ChoiceAnswer> Answers);

/// <param name="Choice">The entry of the list.</param>
/// <param name="Order">The order that it would give, or null.</param>
/// <param name="Why">Why it gives none, or null.</param>
/// <param name="Abilities">What <see cref="UseAbilities"/> has weighed. For other choices it is empty.</param>
public readonly record struct ChoiceAnswer(ChoiceSettings Choice, RuleParameters? Order, string? Why, IReadOnlyList<AbilityAnswer> Abilities)
{
    /// <summary>The enemies that <see cref="AgainstEnemies.Only"/> has left out and that <see cref="AgainstEnemies.Prefers"/> has scored.</summary>
    public IReadOnlyList<EnemyAnswer> Enemies { get; init; } = [];
}

/// <param name="Who">The enemy.</param>
/// <param name="Score">The sum of the parts.</param>
/// <param name="Parts">What each formula of <see cref="AgainstEnemies.Prefers"/> gave.</param>
/// <param name="IsLeftOut">Whether <see cref="AgainstEnemies.Only"/> leaves them out. They have no score then.</param>
public readonly record struct EnemyAnswer(EntityId Who, double Score, IReadOnlyList<EnemyPart> Parts, bool IsLeftOut);

/// <param name="Name">Its name in the content.</param>
/// <param name="Score">What it adds.</param>
public readonly record struct EnemyPart(string Name, double Score);

/// <param name="Ability">The ability.</param>
/// <param name="Target">Whom it would be aimed at, or the default if it cannot be used at all.</param>
/// <param name="Why">Why it is not used at them, or null.</param>
/// <param name="Worth">What it is worth, if it could be used.</param>
public readonly record struct AbilityAnswer(DefinitionId Ability, EntityId Target, Refusal? Why, AbilityWorth Worth)
{
    /// <summary>The set of weapons to which they would change for it, or null for the one in hand.</summary>
    public int? Set { get; init; }
}
