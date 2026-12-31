// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation;
using Ore.Simulation.Regions;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;

namespace Ore.AI.Routines;

/// <summary>What the game says about <see cref="Routine"/>.</summary>
public sealed record RoutineOptions
{
    /// <summary>What time it is.</summary>
    public required WorldClock Clock { get; init; }

    /// <summary>The levels, which make the people and have the things of <see cref="RoutineEntry.Thing"/>.</summary>
    public required Levels Levels { get; init; }

    /// <summary>The pieces of the levels, or null for a game without regions. With them a place in another region than that of the person is a problem as the content loads.</summary>
    public RegionMap? Regions { get; init; }

    /// <summary>Whether the player may see somebody who stands at a point, such as one within 40 m of the party or in the picture of a scene. Nobody is put away from or to such a point, but
    /// walks. It is asked only about people who sleep, have just come or were left
    /// behind by a jump of the clock. Whoever is awake at an hour walks, also out of sight.</summary>
    public required Func<WorldView, Vector3, bool> MayBeSeen { get; init; }
}
