// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <summary>Plays a scene once its people are there that was on when a save at a waypoint was taken, or that waits while they are away.</summary>
/// <param name="Scene">The scene.</param>
/// <param name="Activator">The name of who set it off, or null for nobody.</param>
/// <param name="Origin">As <see cref="PlayScene.Origin"/>.</param>
/// <param name="Place">Where it goes on, or null for its first step.</param>
internal sealed record PlayAgain(DefinitionId Scene, DefinitionId? Activator, PlaceOrigin? Origin, ScenePlace? Place) : RuleParameters
{
    /// <summary>Whether it was on in a save at a waypoint, and not in this world.</summary>
    public bool IsOfSave { get; init; }
}

/// <param name="Who">Who set it off in this world, also without a name.</param>
internal readonly record struct PlayAgainState(WeakId Who);

/// <param name="On">In the order in which they were asked for.</param>
internal sealed record SavedScenes(IReadOnlyList<SavedScene> On);

/// <param name="Scene">The scene.</param>
/// <param name="Activator">The name of who set it off, or null for nobody.</param>
/// <param name="Origin">As <see cref="PlayScene.Origin"/>.</param>
/// <param name="Place">As <see cref="PlayAgain.Place"/>.</param>
internal sealed record SavedScene(DefinitionId Scene, DefinitionId? Activator, PlaceOrigin? Origin, ScenePlace? Place);
