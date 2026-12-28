// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Narrative.Scenes.Planning;

namespace Ore.Narrative.Scenes;

/// <summary>A moment of a scene, as conditions name it in <c>moment(arrived)</c>.</summary>
internal sealed record SceneMoment(DefinitionId Id) : IDefinition
{
    /// <summary>The moments that the steps of a scene say.</summary>
    public static IEnumerable<DefinitionId> FindIn(SceneDefinition scene) => scene.Steps
        .SelectMany(static step => step.WithInner()).SelectMany(static step => DefinitionId.TryCreate(step.Moment, out DefinitionId moment) ? [moment] : Array.Empty<DefinitionId>());

    /// <summary>The moments that the conditions of a step and the numbers of its command ask for.</summary>
    public static IEnumerable<string> FindAskedIn(PlannedStep step) => new[] { step.Step.When, step.Step.If, step.Step.Until, step.Step.While }
        .SelectMany(static condition => condition?.ArgumentsOf<SceneMoment>() ?? [])
        .Concat(step.Step.Chance?.ArgumentsOf<SceneMoment>() ?? [])
        .Concat(step.Action?.Command?.ArgumentsOf<SceneMoment>() ?? [])
        .Select(static moment => moment.Value);
}
