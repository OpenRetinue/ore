// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Triggers;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Narrative.Scenes;

/// <summary>What the scenes of a game need.</summary>
public sealed record SceneOptions
{
    /// <summary>The folder of the scenes.</summary>
    public string Folder { get; init; } = "scenes";

    /// <summary>The folder of the <see cref="Shot"/>s.</summary>
    public string ShotFolder { get; init; } = "shots";

    /// <summary>The folder of the <see cref="Lighting"/>s.</summary>
    public string LightFolder { get; init; } = "lights";

    /// <summary>The folder of the <see cref="TimelineDefinition"/>s.</summary>
    public string TimelineFolder { get; init; } = "timelines";

    /// <summary>The things that scenes name.</summary>
    public required Levels Levels { get; init; }

    /// <summary>Who can be in a scene besides the things of a level and whoever set it off, such as the leader of a party: the name of the role,
    /// and who has it, found from whoever set the scene off. The default is nobody.</summary>
    public IReadOnlyDictionary<string, Func<WorldView, EntityId, EntityId>> Roles { get; init; } = new Dictionary<string, Func<WorldView, EntityId, EntityId>>();

    /// <summary>Why a scene cannot take somebody now, such as since they talk or are stunned.</summary>
    public Func<WorldView, EntityId, Refusal?>? Refuse { get; init; }

    /// <summary>After how many seconds a step that waits without a limit is reported, once, or infinity for never. It goes on waiting. One with <see cref="SceneStep.NoReport"/> is not reported.</summary>
    public float ReportsWaitAfter { get; init; } = 120;

    /// <summary>The roles of whoever sets a scene off with the command <c>play</c>. The first that somebody has counts.</summary>
    public IReadOnlyList<string>? StartedBy { get; init; }
}
