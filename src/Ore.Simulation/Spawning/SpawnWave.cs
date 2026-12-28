// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Spawning;

/// <summary>What a <see cref="Spawner"/> creates until its next wave begins, or for good.</summary>
public record SpawnWave
{
    /// <param name="what">What it creates. Either this or <paramref name="table"/> is given.</param>
    /// <param name="table">Draws what each one is. Of several things that it gives, only the first is created.</param>
    /// <param name="alive">How many of the spawner's own there can be at once, from all waves together, or null for any number.</param>
    /// <param name="inAll">How many it creates, or null for any number.</param>
    /// <param name="atOnce">How many come in one turn. Without it that is 1 if there is <paramref name="every"/>, and otherwise as many as
    /// there can be.</param>
    /// <param name="every">The seconds between two turns.</param>
    /// <param name="startsAfter">The seconds before the first turn.</param>
    /// <param name="replacesAfter">How many seconds after a loss its place in <paramref name="alive"/> is free again. Each loss counts by
    /// itself. Without it that is <paramref name="every"/>.</param>
    /// <param name="keepsBeat">Whether a turn comes each <paramref name="every"/> seconds, also when nobody is missing. A loss then waits for the next turn, so
    /// those who fall shortly before it are replaced soon, and all who are missing come together as far as <paramref name="atOnce"/> goes.</param>
    /// <param name="gives">Rules that each one gets besides its own, such as a home or an order.</param>
    /// <param name="nextAtLeft">The next wave begins when all of this one have been created and only so many of the spawner's own are left.
    /// </param>
    /// <param name="nextAfter">The next wave begins so many seconds after this one at the latest, and what is missing of this one does not
    /// come any more.</param>
    /// <exception cref="ArgumentException">There is not one of <paramref name="what"/> and <paramref name="table"/>, no limit, or a number
    /// that does not fit.</exception>
    [JsonConstructor]
    public SpawnWave(
        DefinitionReference<EntityDefinition>? what = null,
        DefinitionReference<LootTable<EntityDefinition>>? table = null,
        int? alive = null,
        int? inAll = null,
        int? atOnce = null,
        float every = 0,
        float startsAfter = 0,
        float? replacesAfter = null,
        bool keepsBeat = false,
        IReadOnlyList<RuleParameters>? gives = null,
        int nextAtLeft = 0,
        float? nextAfter = null)
    {
        if (what is null == table is null)
        {
            throw new ArgumentException("It creates either 'what' or something from a 'table'.", nameof(what));
        }
        if (alive is null && inAll is null)
        {
            throw new ArgumentException("It needs 'alive', 'inAll' or both, or there would be no end.", nameof(alive));
        }
        if (alive < 1 || inAll < 1 || atOnce < 1 || nextAtLeft < 0)
        {
            throw new ArgumentException("'alive', 'inAll' and 'atOnce' are 1 at least, and 'nextAtLeft' is not below 0.", nameof(alive));
        }
        if (!IsTime(every) || !IsTime(startsAfter) || !IsTime(replacesAfter ?? 0) || !IsTime(nextAfter ?? 0))
        {
            throw new ArgumentException("No time is below 0.", nameof(every));
        }
        if (keepsBeat && (every <= 0 || replacesAfter is not null))
        {
            throw new ArgumentException("'keepsBeat' needs 'every' and excludes 'replacesAfter', since the turns alone say when a loss is made good.", nameof(keepsBeat));
        }
        (What, Table, Alive, InAll, AtOnce, Every, StartsAfter, ReplacesAfter) = (what, table, alive, inAll, atOnce, every, startsAfter, replacesAfter);
        (KeepsBeat, Gives, NextAtLeft, NextAfter) = (keepsBeat, gives ?? [], nextAtLeft, nextAfter);
    }

    /// <summary>What it creates, or null if <see cref="Table"/> says so.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DefinitionReference<EntityDefinition>? What { get; }

    /// <summary>The table that says what each one is, or null if <see cref="What"/> does.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DefinitionReference<LootTable<EntityDefinition>>? Table { get; }

    /// <summary>How many of the spawner's own there can be at once, from all waves together, or null for any number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Alive { get; }

    /// <summary>How many it creates in all, or null for any number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? InAll { get; }

    /// <summary>How many come in one turn, or null for 1 if there is <see cref="Every"/> and otherwise as many as there can be.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AtOnce { get; }

    /// <summary>The seconds between two turns.</summary>
    public float Every { get; }

    /// <summary>The seconds before the first turn.</summary>
    public float StartsAfter { get; }

    /// <summary>How many seconds after a loss its place is free again, or null for <see cref="Every"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? ReplacesAfter { get; }

    /// <summary>Whether a turn comes each <see cref="Every"/> seconds, also when nobody is missing.</summary>
    public bool KeepsBeat { get; }

    /// <summary>The rules that each one gets besides its own.</summary>
    public IReadOnlyList<RuleParameters> Gives { get; }

    /// <summary>How few of the spawner's own have to be left for the next wave to begin, once all of this one have been created.</summary>
    public int NextAtLeft { get; }

    /// <summary>After how many seconds the next wave begins at the latest, or null if it waits for <see cref="NextAtLeft"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? NextAfter { get; }

    private static bool IsTime(float seconds) => seconds >= 0 && float.IsFinite(seconds);
}
