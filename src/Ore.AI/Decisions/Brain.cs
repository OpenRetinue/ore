// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor decide what to do. The first choice in the list that has an order wins. Content calls it <c>ai:brain</c>. Of several
/// that an actor has, the one with the highest <see cref="Priority"/> decides, and the others go on when it ends. A new one takes the place of one with the
/// same priority.</summary>
/// <remarks>
/// <para>It decides when somebody is noticed, comes near or becomes more of a threat, when its order ends, as it does if its target is forgotten, when the leader
/// changes, when the actor can act again, and after each period. However much happens in a step, it decides once.</para>
/// <para>An order that it gave goes on until it ends, unless a choice further up the list has one, or the same choice has another target.
/// Orders that somebody else gave are left alone, see <see cref="BrainOptions.MayReplace"/>. When another brain of the actor takes over, the order ends,
/// but an ability that has come to its wind-up goes on to its end.</para>
/// </remarks>
public sealed record Brain : RuleParameters
{
    /// <param name="choices">What to do, the most important first.</param>
    /// <exception cref="ArgumentException">There is no choice.</exception>
    [JsonConstructor]
    public Brain(IReadOnlyList<ChoiceSettings> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Choices = [.. choices];
        if (Choices.Count == 0 || Choices.Contains(null!))
        {
            throw new ArgumentException("A brain needs choices.", nameof(choices));
        }
        // Read in each decision, and the choices never change.
        foreach (ChoiceSettings choice in Choices)
        {
            Investigates |= choice is Investigate { Status: null };
            CountsFromOrder |= choice is AgainstEnemies { CountsFromOrder: true };
            SecondsPerRank ??= (choice as KeepNear)?.SecondsPerRank;
            LastKeepNear = choice as KeepNear ?? LastKeepNear;
            if (choice is UseAbilities { Every: { } every } atBeats)
            {
                BeatsInFight = atBeats.Beats == AbilityBeats.InFight ? atBeats : null;
                Every = Every is null ? every : throw new ArgumentException("Only one choice of a brain can have 'every'.", nameof(choices));
            }
            if (choice is UseAbilities { OtherSets.LeastSeconds: var seconds })
            {
                LeastSecondsOfSet = Math.Max(LeastSecondsOfSet ?? 0, seconds);
            }
        }
    }

    /// <summary>What to do, the most important first.</summary>
    public IReadOnlyList<ChoiceSettings> Choices { get; }

    /// <summary>The seconds after which it decides again although nothing happened. Not all decide in the same step.</summary>
    public float Period { get; init; } = 0.5f;

    /// <summary>The seconds between something that happens and the decision.</summary>
    public float ReactionSeconds { get; init; }

    /// <summary>Up to how many seconds more it may take, drawn each time. So those whom one event affects do not all react at once.
    /// It also counts, without <see cref="ReactionSeconds"/>, when the target of its order has died, went down or is gone.</summary>
    public float ReactionSpreadSeconds { get; init; }

    /// <summary>How much later they react to news of a friend who is farther away, or null for no later.</summary>
    public NewsDelay? NewsDelay { get; init; }

    /// <summary>How likely they notice a blow of an enemy while the enemy winds up for it, where 1 is always. It is drawn once for each blow, and only if something in the brain answers one.</summary>
    public float BlowNoticeChance { get; init; } = 1;

    /// <summary>Of several brains of one actor the one with the highest priority decides, and the others sleep until it ends.</summary>
    public int Priority { get; init; }

    /// <summary>Whether a choice goes to look where a blow came from.</summary>
    [JsonIgnore]
    internal bool Investigates { get; }

    /// <summary>Whether a choice counts enemies from their order on, and so wants to be asked again once one is given.</summary>
    [JsonIgnore]
    internal bool CountsFromOrder { get; }

    /// <summary>The first <see cref="KeepNear.SecondsPerRank"/> of the choices, or null.</summary>
    [JsonIgnore]
    internal float? SecondsPerRank { get; }

    /// <summary>The last <see cref="KeepNear"/> of the choices, which leads to where they belong, or null. Those before it break off a fight.</summary>
    [JsonIgnore]
    internal KeepNear? LastKeepNear { get; }

    /// <summary>The <see cref="UseAbilities.Every"/> of the choice that has one, or null.</summary>
    [JsonIgnore]
    internal float? Every { get; }

    /// <summary>The choice whose beats pass only in a fight, or null.</summary>
    [JsonIgnore]
    internal UseAbilities? BeatsInFight { get; }

    /// <summary>The longest time for which a choice keeps a set of weapons, or null if none changes them.</summary>
    [JsonIgnore]
    internal float? LeastSecondsOfSet { get; }

    /// <summary>Whether the other has the same choices in the same order.</summary>
    public bool Equals(Brain? other) =>
        other is not null && Choices.SequenceEqual(other.Choices) && Period == other.Period && ReactionSeconds == other.ReactionSeconds
            && ReactionSpreadSeconds == other.ReactionSpreadSeconds && NewsDelay == other.NewsDelay && BlowNoticeChance == other.BlowNoticeChance && Priority == other.Priority;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Choices[0], Choices.Count, Period, ReactionSeconds, ReactionSpreadSeconds, NewsDelay, BlowNoticeChance, Priority);
}

/// <summary>Asks an actor to decide again, see <see cref="Brains.Rethink"/>.</summary>
/// <param name="Actor">Who decides.</param>
/// <param name="HeardFrom">Where the friend is of whom it is news, or null if it is none. The farther away that is, the later they react, see <see cref="Brain.NewsDelay"/>.</param>
/// <remarks>They decide soon, and not after an exact time: first comes the time that they need to react, and where many have to decide it can be later still.</remarks>
public readonly record struct Rethink(EntityId Actor, Vector3? HeardFrom = null);

/// <summary>Asks that the beat of an actor is there now, see <see cref="Brains.BeginBeats"/>.</summary>
/// <param name="Actor">Whose beats begin anew.</param>
public readonly record struct BeginBeats(EntityId Actor);
