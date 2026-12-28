// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes;

/// <summary>What happens at which second, for a step of a scene that plays it, see <see cref="SceneStep.Timeline"/>.</summary>
public sealed record TimelineDefinition : IDefinition
{
    /// <summary>The name that steps call it by.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>How long it lasts, above 0. What still goes on then is ended.</summary>
    public required float Seconds { get; init; }

    /// <summary>What happens, in any order. It is not empty.</summary>
    public required IReadOnlyList<TimelineEntry> Entries { get; init; }
}

/// <summary>A step that is done at its time, whatever the others do.</summary>
public sealed record TimelineEntry : SceneStep
{
    /// <summary>The second at which it begins, counted from the beginning of the timeline: a number, or a formula that reads the moments of the timeline, such as <c>hit + 0.3</c>.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? Time { get; init; }

    /// <summary>The second at which it counts, written as <see cref="Time"/>: a walk arrives then, a blow lands, a shot arrives, a jump or a flight of the camera ends, or a clip is at its
    /// <c>hitAt</c>. It begins as early as that needs. Only a walk can have both, and then goes as fast as it has to.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? EffectTime { get; init; }

    /// <summary>Whether it is a walk that arrives at its <see cref="EffectTime"/>.</summary>
    internal bool IsTimedWalk(GameCommands commands) => EffectTime is not null && commands.FindMovement(Command) is { Kind: MovementKind.Walk };

    /// <summary>Whether it is a command that begins only once there is no more time to spare until its <see cref="EffectTime"/>.</summary>
    internal bool AwaitsItsBegin(GameCommands commands) => EffectTime is not null && Command is not null && !IsTimedWalk(commands);
}

/// <summary>The timeline that a step plays: the name of one, or <see cref="Seconds"/> and <see cref="Entries"/> written in place.</summary>
[ShortForm("id")]
public sealed record PlayedTimeline
{
    /// <summary>The name of a <see cref="TimelineDefinition"/>, without the other two.</summary>
    public DefinitionReference<TimelineDefinition>? Id { get; init; }

    /// <summary>As <see cref="TimelineDefinition.Seconds"/>.</summary>
    public float? Seconds { get; init; }

    /// <summary>As <see cref="TimelineDefinition.Entries"/>.</summary>
    public IReadOnlyList<TimelineEntry>? Entries { get; init; }

    /// <summary>Whether it has either a name or the rest.</summary>
    [JsonIgnore]
    internal bool IsWhole => Id is null ? Seconds is not null && Entries is not null : Seconds is null && Entries is null;
}
