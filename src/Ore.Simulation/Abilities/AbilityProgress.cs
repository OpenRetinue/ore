// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;

namespace Ore.Simulation.Abilities;

/// <summary>What somebody does with an ability now, such as for the clip that a body shows after a load.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="Stage">How far it has come.</param>
/// <param name="Seconds">The seconds it has been in this stage. Time asleep does not count.</param>
/// <param name="StageSeconds">The seconds that the stage takes. A stage of <see cref="AbilityStage.Lasts"/> can end earlier.</param>
public readonly record struct AbilityProgress(DefinitionId Ability, AbilityStage Stage, float Seconds, float StageSeconds)
{
    /// <summary>The seconds from the beginning to the effect.</summary>
    public float WindUp { get; init; }

    /// <summary>The seconds for which it goes on after the effect, as it was meant to, or until its last shot has left or its last blow has come if that is later.</summary>
    public float Lasts { get; init; }

    /// <summary>The seconds from there to the end.</summary>
    public float Recovery { get; init; }

    /// <inheritdoc cref="AbilityStarted.Swing"/>
    public DefinitionId? Swing { get; init; }

    /// <inheritdoc cref="AbilityInUse.Blows"/>
    /// <remarks>They come in <see cref="Lasts"/>. It is the list of the use itself, which never changes, or null if nobody uses anything.</remarks>
    public IReadOnlyList<SwungBlow> Blows { get; init; } = [];
}
