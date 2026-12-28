// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>A view of a camera, laid out, with what its shot says.</summary>
internal sealed record PlannedView(WrittenPlace At, WrittenPlace? From, float? FieldOfView, float Roll, WrittenPlace? FocusOn, SceneFocus? Focus, float? ShareOfTime)
{
    /// <summary>Where a camera can be, and what it can show, while its step lasts.</summary>
    public const PlaceForms Along = PlaceForms.Name | PlaceForms.Point | PlaceForms.Bone | PlaceForms.Meters;

    /// <summary>At what somebody can look, to what they can reach and where a lamp can be. Of these only a place between two goes along with both.</summary>
    public const PlaceForms Aims = Followed | PlaceForms.Before;

    /// <summary>What a script can be told of. The state of a scene has no room for one that is found as the step begins.</summary>
    public const PlaceForms Followed = Along | PlaceForms.BetweenBodies | PlaceForms.Moment;

    /// <summary>What <see cref="At"/> and <see cref="From"/> are among <see cref="PlannedStep.KeptArguments"/>.</summary>
    public const string Look = "look";

    /// <inheritdoc cref="Look"/>
    public const string Origin = "from";

    public IEnumerable<string> Names => new[] { At, From, FocusOn }.OfType<WrittenPlace>().SelectMany(static place => place.Names);
}
