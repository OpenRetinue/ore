// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Presentation.Cues;

/// <summary>What is seen and heard when something happens (<see cref="On"/>) or while something holds (<see cref="While"/>). A channel that
/// is left out is not named, and one that is null is silent.</summary>
public sealed record CueDefinition : IDefinition
{
    /// <summary>The id that the cue is found by in its folder.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>The kind of moment, such as <c>ability.started</c>. Plays once.</summary>
    public string? On { get; init; }

    /// <summary>What holds, such as <c>rule:burning</c>. Compared with the state after each step, and not switched by events.</summary>
    public string? While { get; init; }

    /// <summary>What it happens with, such as an ability or a thing, or a mark of one.</summary>
    public DefinitionId? Of { get; init; }

    /// <summary>What does it, such as a kind of harm or a weapon, or a mark of one.</summary>
    public DefinitionId? By { get; init; }

    /// <summary>Whom it happens to, by what they are or a mark of it.</summary>
    public DefinitionId? Against { get; init; }

    /// <summary>What the cue names for the clip that the body plays. Null leaves it unnamed, and a silent channel stops a cue that is farther away from naming one.</summary>
    [NullHasMeaning]
    [JsonConverter(typeof(CueChannelConverter))]
    public CueChannel? Clip { get; init; }

    /// <summary>What the cue names for the sound. Null leaves it unnamed, and a silent channel stops a cue that is farther away from naming one.</summary>
    [NullHasMeaning]
    [JsonConverter(typeof(CueChannelConverter))]
    public CueChannel? Sound { get; init; }

    /// <summary>What the cue names for the effect. Null leaves it unnamed, and a silent channel stops a cue that is farther away from naming one.</summary>
    [NullHasMeaning]
    [JsonConverter(typeof(CueChannelConverter))]
    public CueChannel? Effect { get; init; }

    /// <summary>What is wrong with a cue beyond its form, for <c>check</c> of <see cref="ContentCatalog.AddDefinitions"/>.</summary>
    public static IEnumerable<DefinitionFault> Check(CueDefinition cue)
    {
        ArgumentNullException.ThrowIfNull(cue);
        if ((cue.On is null) == (cue.While is null))
        {
            yield return new DefinitionFault("$", "A cue has either 'on' or 'while'.");
        }
        if (cue.While is not null && (cue.Of is not null || cue.By is not null || cue.Against is not null))
        {
            yield return new DefinitionFault("$.while", "A cue that lasts does not choose by 'of', 'by' or 'against'.");
        }
        if (cue.Clip is null && cue.Sound is null && cue.Effect is null)
        {
            yield return new DefinitionFault("$", "A cue names a clip, a sound or an effect.");
        }
    }
}
