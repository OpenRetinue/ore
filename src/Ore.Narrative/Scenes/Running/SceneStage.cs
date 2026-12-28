// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <summary>Makes the actors of a scene, has everybody leave who has no part, and brings all back at the end. It belongs to the world and outlives the scene until everybody is back.</summary>
/// <param name="Scene">The scene.</param>
/// <param name="Play">The <see cref="PlayScene"/> that it is for.</param>
/// <param name="Activator">Who set it off, or the default.</param>
/// <param name="Origin">As <see cref="ScenePlan.FindOrigin"/> gives it.</param>
internal sealed record SceneStage(DefinitionId Scene, EntityId Play, EntityId Activator, PlaceOrigin? Origin) : RuleParameters;

internal enum StagePhase
{
    /// <summary>The places of the actors are being loaded, and the actors made. They are away.</summary>
    Preparing,

    /// <summary>It waits until the scene can begin.</summary>
    Ready,

    /// <summary>There are more to leave than one step takes.</summary>
    Opening,

    /// <summary>The scene is on.</summary>
    Open,

    /// <summary>The scene is over, and some are not back yet.</summary>
    Closing,

    Done,
}

/// <param name="Phase">How far it is.</param>
/// <param name="Since">The tick in which that began.</param>
/// <param name="Checked">For how many of <see cref="ScenePlan.StandingPlaces"/> there is ground.</param>
internal readonly record struct StageState(StagePhase Phase, long Since, int Checked = 0);

internal enum StagePart
{
    /// <summary>Made for the scene.</summary>
    Actor,

    /// <summary>A real one who has a part.</summary>
    Stays,

    /// <summary>Sent off, and to be brought back.</summary>
    SentOff,
}

/// <summary>What a stage knows of somebody or something.</summary>
internal readonly record struct StageEntry(WeakId Who, StagePart Part)
{
    public static bool Has(List<StageEntry> entries, EntityId who, StagePart part) => entries.Contains(new(new WeakId(who), part));
}
