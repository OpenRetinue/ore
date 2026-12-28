// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Decisions;

/// <summary>Uses one of the abilities that the actor knows, see <see cref="KnownAbilities"/>. Among those that are ready and of use one is
/// drawn, more often the greater its <see cref="AbilityAi.Weight"/>. Content calls it <c>ai:abilities</c>.</summary>
/// <remarks>What fits an enemy is used against enemies only. All else is for the actor, their group and whom they guard, and without
/// <see cref="AbilityAi.If"/> only while they know an enemy. With <see cref="Friends"/> it can be for others too. One with <see cref="AbilityAi.AimsAt"/> of
/// <see cref="AbilityAimsAt.Self"/> is used at the place of the actor.</remarks>
public sealed record UseAbilities : AgainstEnemies
{
    /// <summary>Only abilities that have one of these marks, or all if there are none. So one choice can heal and a later one fight.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>By what the weight is multiplied for the enemy whom most of their group attack, from 1 on. So they go for the same one.</summary>
    public double SameTarget { get; init; } = 1;

    /// <summary>Whether they take no step for it, so that only whoever is in reach counts, see <see cref="UseAbility.InPlace"/>.</summary>
    public bool InPlace { get; init; }

    /// <summary>For whom an ability counts that is for no enemy. Of two for whom it is worth as much, one of their own goes first, and then the nearer one.</summary>
    public AbilityFriends Friends { get; init; }

    /// <summary>When the actor changes to another of their sets of weapons for an ability that comes with it, or null to leave the set as it is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OtherSets? OtherSets { get; init; }

    /// <summary>Asks for the switches of <see cref="Decisions.Autocast"/>, and says what an ability counts as that nobody has switched. Null if the switches do not count.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AutocastDefault? Autocast { get; init; }

    /// <summary>Lets the choice use abilities also while the actor has an order of a player, and says which orders wait for one that takes time. They go on afterwards. Null if it
    /// is not asked then.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BetweenOrders? BetweenOrders { get; init; }

    /// <summary>The seconds from one beat to the next, or null to use an ability whenever one is of use. At a beat one goes round the abilities from a random one on, each draws its
    /// <see cref="AbilityAi.Chance"/>, and the first that passes and can be used is used. <see cref="Beats"/> says when the first comes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Every { get; init; }

    /// <summary>With <see cref="Every"/>, whether the beats pass all the time or only in a fight.</summary>
    public AbilityBeats Beats { get; init; }

    internal bool HasMarksOf(AbilityDefinition ability) => Marks.Count == 0 || ability.HasAnyMark(Marks);

    /// <inheritdoc/>
    protected internal override string? FindFault() =>
        base.FindFault() ?? (Every is { } every && !(every > 0 && float.IsFinite(every)) ? "'every' is a time in seconds, above 0"
            : Beats != AbilityBeats.Always && Every is null ? "'beats' counts only with 'every'"
            : Every is not null && OtherSets is not null ? "'otherSets' does not go with 'every', since it compares all abilities"
            : !(SameTarget >= 1 && double.IsFinite(SameTarget)) ? "'sameTarget' is 1 or more, and finite"
            : Friends == AbilityFriends.InSight && !float.IsFinite(Within) ? "'friends' with 'inSight' needs a 'within'"
            : BetweenOrders is not null && !InPlace ? "'betweenOrders' needs 'inPlace', since nobody takes a step that a player has not ordered"
            : BetweenOrders is not null && OtherSets is not null ? "'otherSets' does not go with 'betweenOrders', since the order that waits needs the set in hand"
            : OtherSets?.FindFault());

    /// <summary>Whether the other says the same, with the same marks in the same order.</summary>
    public bool Equals(UseAbilities? other) => base.Equals(other) && SameTarget == other.SameTarget && InPlace == other.InPlace && Friends == other.Friends && OtherSets == other.OtherSets
        && Autocast == other.Autocast && BetweenOrders == other.BetweenOrders && Every == other.Every && Beats == other.Beats && Marks.SequenceEqual(other.Marks);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), SameTarget, (InPlace, Friends), OtherSets, Autocast, BetweenOrders, (Every, Beats), Marks.Count);
}
