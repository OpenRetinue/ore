// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>What a scene does right now, for a tool that shows it.</summary>
/// <param name="Scene">The scene.</param>
/// <param name="WaitsFor">Why it has not begun yet, or null if it has.</param>
/// <param name="Cast">Who takes part, by role. An optional one who was never there is missing.</param>
/// <param name="Lines">Its steps at work, without the entries of a timeline that still wait for their begin. One that waits for others inside of it comes before them.</param>
public sealed record RunningScene(
    DefinitionId Scene, Refusal? WaitsFor, IReadOnlyDictionary<string, EntityId> Cast, IReadOnlyList<RunningStep> Lines);

/// <summary>A step at work.</summary>
/// <param name="Place">Its place in the content, such as <c>steps[2].all[1]</c>, and in a timeline its file and line, such as <c>timelines/ambush.json(4)</c>.</param>
/// <param name="Step">The step.</param>
/// <param name="Since">The tick in which it began.</param>
public sealed record RunningStep(string Place, SceneStep Step, long Since)
{
    /// <summary>Who gets an order in it, by role. Empty for a step that gives none.</summary>
    public IReadOnlyList<string> Actors { get; init; } = [];
}
