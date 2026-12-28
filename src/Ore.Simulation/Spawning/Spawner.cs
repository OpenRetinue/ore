// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Timing;

namespace Ore.Simulation.Spawning;

/// <summary>Creates entities one after the other: goblins from a hole, spiders from a nest, the helpers of a boss. Content calls it
/// <c>entities:spawner</c>. Whatever it has created counts as its own until it dies, is removed, or the game ends its rule
/// <see cref="Spawned"/>. One that is away still counts.</summary>
/// <remarks>
/// <para>Where nobody has room it tries again, and uses nothing up.</para>
/// <para>While it is away its clocks go on, and what was missed comes as one turn. Its death ends it for good.</para>
/// </remarks>
public sealed record Spawner : RuleParameters, IRunsByItself
{
    // Made of the settings that are given here, or null with several waves.
    [JsonIgnore]
    private readonly SpawnWave? _only;

    /// <summary>With one wave, whose settings are written beside those of the spawner.</summary>
    /// <param name="waves">Several, one after the other, in place of the settings of one.</param>
    /// <param name="at">The things of the level where they appear, used in turn. Without it they appear at the spawner.</param>
    /// <param name="within">How far from there somebody may come to stand, in metres, or null for what the command <c>spawn</c> uses.</param>
    /// <param name="startsOff">Whether it waits until something starts it.</param>
    /// <param name="waitsWhileNear">Nothing appears at a place while somebody who counts as near is within so many metres of it.</param>
    /// <param name="firstAtOnce">Whether <paramref name="waitsWhileNear"/> counts only once it has lost one of its own.</param>
    /// <param name="childrenDie">Whether its own die when it dies or is removed. What cannot die is removed.</param>
    /// <param name="respawnsAfter">How many seconds after its last loss it begins anew with its first wave, for which those that are left count. Without it, what was killed
    /// stays killed.</param>
    /// <param name="what">As in <see cref="SpawnWave"/>, like all that follow.</param>
    /// <param name="table"></param>
    /// <param name="alive"></param>
    /// <param name="inAll"></param>
    /// <param name="atOnce"></param>
    /// <param name="every"></param>
    /// <param name="startsAfter"></param>
    /// <param name="replacesAfter"></param>
    /// <param name="keepsBeat"></param>
    /// <param name="gives"></param>
    /// <exception cref="ArgumentException">There are both waves and settings of one, a wave that has no end before another one, or a number
    /// that does not fit.</exception>
    [JsonConstructor]
    public Spawner(
        IReadOnlyList<SpawnWave>? waves = null,
        IReadOnlyList<DefinitionReference<PlacedThing>>? at = null,
        float? within = null,
        bool startsOff = false,
        float waitsWhileNear = 0,
        bool childrenDie = false,
        DefinitionReference<EntityDefinition>? what = null,
        DefinitionReference<LootTable<EntityDefinition>>? table = null,
        int? alive = null,
        int? inAll = null,
        int? atOnce = null,
        float? every = null,
        float? startsAfter = null,
        float? replacesAfter = null,
        bool? keepsBeat = null,
        IReadOnlyList<RuleParameters>? gives = null,
        float? respawnsAfter = null,
        bool firstAtOnce = false)
    {
        if (waves is null)
        {
            (What, Table, Alive, InAll, AtOnce, Every, StartsAfter, ReplacesAfter, KeepsBeat, Gives) =
                (what, table, alive, inAll, atOnce, every, startsAfter, replacesAfter, keepsBeat, gives);
            _only = new(what, table, alive, inAll, atOnce, every ?? 0, startsAfter ?? 0, replacesAfter, keepsBeat ?? false, gives);
        }
        else if (new object?[] { what, table, alive, inAll, atOnce, every, startsAfter, replacesAfter, keepsBeat, gives }.Any(static one => one is not null))
        {
            throw new ArgumentException("With 'waves', what comes is written in each wave.", nameof(waves));
        }
        else if (waves.Count == 0 || waves.SkipLast(1).Any(static wave => wave.InAll is null && wave.NextAfter is null))
        {
            throw new ArgumentException("There is one wave at least, and each but the last needs 'inAll' or 'nextAfter'.", nameof(waves));
        }
        if (!(waitsWhileNear >= 0 && float.IsFinite(waitsWhileNear)) || !(within is null or >= 0 && float.IsFinite(within ?? 0)))
        {
            throw new ArgumentException("'within' and 'waitsWhileNear' are not below 0.", nameof(within));
        }
        if (firstAtOnce && waitsWhileNear <= 0)
        {
            throw new ArgumentException("'firstAtOnce' needs 'waitsWhileNear', without which nobody waits.", nameof(firstAtOnce));
        }
        if (respawnsAfter is { } seconds && (!(seconds > 0 && float.IsFinite(seconds)) || (waves is null ? inAll : waves[^1].InAll) is null))
        {
            throw new ArgumentException("'respawnsAfter' is above 0 and needs 'inAll' in the last wave, which goes on for good without it.", nameof(respawnsAfter));
        }
        (Waves, At, Within, StartsOff, WaitsWhileNear, FirstAtOnce, ChildrenDie, RespawnsAfter) =
            (waves, at ?? [], within, startsOff, waitsWhileNear, firstAtOnce, childrenDie, respawnsAfter);
    }

    /// <summary>The waves, one after the other, or null if the settings of one are given here.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SpawnWave>? Waves { get; }

    /// <summary>The things of the level where they appear, used in turn. If it is empty they appear at the spawner.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<DefinitionReference<PlacedThing>>))]
    public IReadOnlyList<DefinitionReference<PlacedThing>> At { get; }

    /// <summary>How far from there somebody may come to stand, in metres, or null for what the command <c>spawn</c> uses.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Within { get; }

    /// <summary>Whether it waits until something starts it.</summary>
    public bool StartsOff { get; }

    /// <summary>Within how many metres of a place somebody who counts as near keeps anything from appearing there. With 0 nobody does.</summary>
    public float WaitsWhileNear { get; }

    /// <summary>Whether <see cref="WaitsWhileNear"/> counts only once it has lost one of its own, so that somebody who comes near finds the first ones there.</summary>
    public bool FirstAtOnce { get; }

    /// <summary>Whether its own die when it dies or is removed. What cannot die is removed.</summary>
    public bool ChildrenDie { get; }

    /// <summary>How many seconds after its last loss it begins anew with its first wave, or null if what was killed stays killed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? RespawnsAfter { get; }

    /// <inheritdoc cref="SpawnWave.What"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DefinitionReference<EntityDefinition>? What { get; }

    /// <inheritdoc cref="SpawnWave.Table"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DefinitionReference<LootTable<EntityDefinition>>? Table { get; }

    /// <inheritdoc cref="SpawnWave.Alive"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Alive { get; }

    /// <inheritdoc cref="SpawnWave.InAll"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? InAll { get; }

    /// <inheritdoc cref="SpawnWave.AtOnce"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AtOnce { get; }

    /// <summary>The seconds between two turns, or null if none is given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Every { get; }

    /// <summary>The seconds before the first turn, or null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? StartsAfter { get; }

    /// <inheritdoc cref="SpawnWave.ReplacesAfter"/>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? ReplacesAfter { get; }

    /// <summary>Whether a turn comes each <see cref="Every"/> seconds, also when nobody is missing, or null for no.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? KeepsBeat { get; }

    /// <summary>The rules that each one gets besides its own, or null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<RuleParameters>? Gives { get; }

    internal int WaveCount => Waves?.Count ?? 1;

    internal SpawnWave WaveAt(int index) => _only ?? Waves![index];
}
