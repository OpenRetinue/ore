// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Statuses;

namespace Ore.AI.Moods;

/// <summary>A level of one actor, from 0 to <see cref="Most"/>, that events raise and time changes, such as fear or rage. Above a limit it gives them a status, and that does all
/// that the mood does. The rule <see cref="FeelsMood"/> lets somebody feel it.</summary>
public sealed record MoodDefinition : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>What changes the level.</summary>
    public IReadOnlyList<MoodRise> RaisedBy { get; init; } = [];

    /// <summary>By how much the level changes in a second by itself, below 0 if it fades. It is worked out at each event of <see cref="MoodEvent"/>, also one that raises nothing.</summary>
    public Formula? PerSecond { get; init; }

    /// <summary>The highest level.</summary>
    public double Most { get; init; } = 100;

    /// <summary>The limits, the lowest first. Only the highest that is reached holds.</summary>
    public required IReadOnlyList<MoodStage> Stages { get; init; }

    /// <summary>How much less the level rises after a stage, or null for as much as ever.</summary>
    public DiminishingRises? Diminishes { get; init; }

    /// <summary>Of the moods of one kind only one holds a stage, that of the highest <see cref="Rank"/>, or null for one that goes on beside all others.</summary>
    public DefinitionId? Kind { get; init; }

    /// <summary>Which mood of a <see cref="Kind"/> goes first. Of equal ones the present one stays.</summary>
    public int Rank { get; init; }

    /// <summary>Who feels it of those who have the rule.</summary>
    public MoodFeltBy FeltBy { get; init; }
}

/// <summary>An event that changes the level of a mood. It has <see cref="Add"/> or <see cref="To"/>. The formulas read the owner without a role and the other as <c>source</c>.</summary>
public sealed record MoodRise
{
    /// <summary>The event.</summary>
    public required MoodEvent On { get; init; }

    /// <summary>What is added to the level. Below 0 it calms.</summary>
    public Formula? Add { get; init; }

    /// <summary>The level to which it rises at least.</summary>
    public Formula? To { get; init; }

    /// <summary>When it counts, or null for always.</summary>
    public Condition? If { get; init; }

    /// <summary>For <see cref="MoodEvent.Threat"/>, by what the threat has to rise, such as <see cref="NoticedBy.Healing"/>, or null for anything.</summary>
    public IReadOnlyList<DefinitionId>? Kinds { get; init; }

    /// <summary>For <see cref="MoodEvent.FriendMood"/>, which mood the friend has to be in.</summary>
    public DefinitionReference<MoodDefinition>? Mood { get; init; }

    /// <summary>For an event of a friend, which of the group it has to be.</summary>
    public MoodFriend Who { get; init; }

    /// <summary>What the stage gives if this event begins it, or null for the status of the stage.</summary>
    public DefinitionReference<StatusDefinition>? Status { get; init; }

    /// <summary>The factor in place of <see cref="DiminishingRises.Factor"/> after a stage that this event began, or null for that one.</summary>
    public double? DiminishesBy { get; init; }
}

/// <summary>What happens to the owner of a mood.</summary>
public enum MoodEvent
{
    /// <summary>They have lost life. The source is who did it.</summary>
    Harmed,

    /// <summary>Somebody has become more of a threat to them.</summary>
    Threat,

    /// <summary>They have noticed somebody, or have them in sight again.</summary>
    Noticed,

    /// <summary>Somebody whom they know is out of sight.</summary>
    LostSight,

    /// <summary>They have killed somebody.</summary>
    Kills,

    /// <summary>One of their group has died. The source is who did it, and the formulas can also read the <c>friend</c>.</summary>
    FriendDied,

    /// <summary>One of their group has begun a stage of <see cref="MoodRise.Mood"/>. The source is that of their mood, and the formulas can also read the <c>friend</c>.</summary>
    FriendMood,
}

/// <summary>Of whom in the group an event tells.</summary>
public enum MoodFriend
{
    /// <summary>Anybody else.</summary>
    Any,

    /// <summary>The leader alone.</summary>
    Leader,
}

/// <summary>A limit of a mood, and what it does above it.</summary>
public sealed record MoodStage
{
    /// <summary>The level at which it begins. It reads the owner alone.</summary>
    public required Formula At { get; init; }

    /// <summary>The level at which it ends, below <see cref="At"/>, or null for 0.</summary>
    public Formula? Until { get; init; }

    /// <summary>What the owner has meanwhile, given by the source of the mood. If it ends by itself, the level falls to 0.</summary>
    public DefinitionReference<StatusDefinition>? Status { get; init; }

    /// <summary>What is done once as it begins from below, with the roles <c>user</c> for the owner and <c>source</c>.</summary>
    public IReadOnlyList<GameAction> Do { get; init; } = [];
}

/// <summary>Events count less after each time that somebody was in a mood. A command counts in full.</summary>
public sealed record DiminishingRises
{
    /// <summary>The share that is left after each time, from 0, with which nothing raises it.</summary>
    public required double Factor { get; init; }

    /// <summary>After how many seconds without a stage they count in full again, or null for never.</summary>
    public double? Seconds { get; init; }
}

/// <summary>Who feels a mood.</summary>
public enum MoodFeltBy
{
    /// <summary>Whoever does not belong to the party of a player.</summary>
    Others,

    /// <summary>They, and those of the party whom no player controls now.</summary>
    Companions,

    /// <summary>Everybody.</summary>
    Everybody,
}
