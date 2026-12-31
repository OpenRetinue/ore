// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.Things;

namespace Ore.AI.Routines;

/// <summary>Where an actor belongs at which hour, for people with a day of their own. It counts like a <see cref="Decisions.Home"/>, and before it: a brain walks there with
/// <see cref="Decisions.KeepNear"/>. Whoever sleeps since nobody is near is put there. Content calls it <c>ai:routine</c>, and <see cref="RoutineRules.AddRoutines"/> adds it.</summary>
/// <param name="Entries">Where they belong, in the order of the hours. The present one is the last whose hour has come and whose condition holds, going back over midnight. If there is
/// none, the <see cref="Decisions.Home"/> counts.</param>
public sealed record Routine(IReadOnlyList<RoutineEntry> Entries) : RuleParameters;

/// <summary>Where somebody belongs from an hour on. Either a place or a thing is given.</summary>
/// <param name="At">The hour at which they set out, from 0 to below 24.</param>
/// <param name="Place">The place.</param>
/// <param name="Thing">A thing of the level, for the place at which the level has it.</param>
public sealed record RoutineEntry(float At, NavigationPlace? Place = null, DefinitionReference<PlacedThing>? Thing = null)
{
    /// <summary>How they face there, in radians as in <see cref="Simulation.Movement.Turning"/>, or null for as the thing does, and for a place for as they come.</summary>
    public float? Facing { get; init; }

    /// <summary>When it counts, or null for always. It reads the owner and the world.</summary>
    public Condition? When { get; init; }

    internal NavigationPlace Where => Place ?? new NavigationPlace(Thing!.Definition.At);

    internal float? FacingThere => Facing ?? Thing?.Definition.Facing;
}
