// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;

namespace Ore.Simulation.Movement;

/// <summary>What a walk remembers beside its path.</summary>
/// <param name="Progress">How far it has come. Before the first path only the time that it has stayed counts.</param>
/// <param name="Around">What it remembers of ways around others.</param>
/// <param name="Goal">The index of the goal that its path leads to, or null before the first path and since it was redirected, while its
/// path still leads to where it went before.</param>
/// <param name="Result">How it ends, once that is known.</param>
/// <param name="IsPartial">Whether its path ends before the goal, since none leads there.</param>
/// <param name="MostSpeed">How fast it goes at most to arrive in time, once it has a path, or 0 before that and for a walk without <see cref="Walk.ArrivesAt"/>.</param>
/// <param name="Redirect">Where it goes in place of its goals since it was redirected, or null.</param>
internal readonly record struct WalkState(
    PathProgress Progress, LocalPathProgress Around, int? Goal, WalkResult? Result, bool IsPartial, float MostSpeed = 0, WalkGoal? Redirect = null);

/// <summary>A goal of a walk that takes the place of those it began with.</summary>
/// <param name="Place">Where to.</param>
/// <param name="Range">How near is near enough, in metres.</param>
/// <param name="Speed">The speed that takes the place of the one it was given.</param>
internal readonly record struct WalkGoal(NavigationPlace Place, float Range, float Speed);
