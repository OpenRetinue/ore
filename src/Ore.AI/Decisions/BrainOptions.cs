// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>What the game says about deciding.</summary>
public sealed record BrainOptions
{
    /// <summary>The life of the actors. Whoever cannot act decides nothing.</summary>
    public required Life Life { get; init; }

    /// <summary>Whom the actors notice and know. A brain decides by what its actor knows.</summary>
    public required Awareness Awareness { get; init; }

    /// <summary>The line that orders go into.</summary>
    public required ActorOrders Orders { get; init; }

    /// <summary>Whether the first would fight the second.</summary>
    public required Func<WorldView, EntityId, EntityId, bool> IsHostile { get; init; }

    /// <summary>The order with which an actor, the first, attacks a target, the second, or null if they cannot, such as somebody who
    /// holds their position and does not reach them from there. It is asked with each decision, and another ability takes the place of the
    /// present one. So its answer comes from what holds in the world, such as the weapon in hand. Without it there is no choice
    /// <see cref="AttackThreat"/>, and there have to be <see cref="Abilities"/>.</summary>
    public Func<WorldView, EntityId, EntityId, RuleParameters?>? MakeAttack { get; init; }

    /// <summary>The abilities of the game, for the choice <see cref="UseAbilities"/>. Without them there is no such choice, and an ability that <see cref="MakeAttack"/> orders ends with the brain, also in its wind-up.</summary>
    public Abilities? Abilities { get; init; }

    /// <summary>Whether an ability that has come to its wind-up goes on to its end when the brain that ordered it ends or another one takes over, which is the default. If not, it ends
    /// at once, as every other order of that brain does.</summary>
    public bool FinishesAbilities { get; init; } = true;

    /// <summary>Whom an order attacks, or the default for nobody, so that guards can help somebody who is under orders of a player. Without
    /// this they help only those who have a brain.</summary>
    public Func<RuleParameters, EntityId>? GetTarget { get; init; }

    /// <summary>How far from where they belong an attack may lead somebody, in metres. Beyond it they let go, and no attack begins. It can
    /// differ by threat and distance, and between an attack that begins and one under way. Without this nobody lets go.</summary>
    public Func<WorldView, Pursuit, float>? GetLeash { get; init; }

    /// <summary>Whether a decision may take the place of an order that the brain did not give, such as one of a player. Without this it never
    /// does.</summary>
    public Func<WorldView, EntityId, bool>? MayReplace { get; init; }

    /// <summary>Whether an order that the brain did not give waits for an ability that takes time, for an order that <see cref="BetweenOrders"/> does not name, such as one of the
    /// game's own. Without this only those wait that it names.</summary>
    public Func<WorldView, EntityId, bool>? MayWait { get; init; }

    /// <summary>Of what brains are warned at once. What is left out costs nothing.</summary>
    public BrainWarnings Warnings { get; init; } = BrainWarnings.Shots | BrainWarnings.Telegraphs | BrainWarnings.EnteredTelegraphs;

    /// <summary>How much later brains react to what happens farther away. Without it, the distance does not matter.</summary>
    public ReactionDelay? DelayByDistance { get; init; }

    /// <summary>For how many seconds somebody ignores a target that they let go or could not attack, unless <see cref="GetIgnoreSeconds"/> says it.
    /// <see cref="RetrySeconds"/> can be shorter for the second.</summary>
    public float IgnoreSeconds { get; init; } = 5;

    /// <summary>The same for each actor, above 0. Without it all take <see cref="IgnoreSeconds"/>.</summary>
    public Func<WorldView, EntityId, float>? GetIgnoreSeconds { get; init; }

    /// <summary>After how many seconds somebody may try a target again that they could not attack, such as since no way led there, if they have no
    /// other enemy to attack, unless <see cref="GetRetrySeconds"/> says it. Without either it is as long as they ignore them.</summary>
    public float? RetrySeconds { get; init; }

    /// <summary>The same for each actor, above 0. Without it all take <see cref="RetrySeconds"/>.</summary>
    public Func<WorldView, EntityId, float>? GetRetrySeconds { get; init; }

    /// <summary>Which of their abilities somebody tries first at a beat of <see cref="UseAbilities.Every"/>, the one with the greatest number first. Those with the same go round
    /// from a random one on, as all do without it.</summary>
    public Func<WorldView, EntityId, AbilityDefinition, double>? GetPriority { get; init; }
}
