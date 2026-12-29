// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Makes its owner a platform that carries whoever stands on it between the positions of its <see cref="Mechanism"/>, such as a lift or a ferry. Content calls
/// it <c>things:platform</c>. The owner is a thing of a level with a volume, which is the space on the deck, and there is ground on it while it stands at a stop, see
/// <see cref="Levels.FindStops"/>.</summary>
/// <param name="Stops">Where it is in each position of the mechanism. One that is left out is like one without any field.</param>
/// <param name="Easing">How it gains and loses speed on the way.</param>
/// <param name="Carries">Whether it has a deck that carries whoever stands on it. If not, such as for a rock that sinks or a wall that rises, only its piece of the solid ground
/// moves. It needs no volume then, and one that it has stays where the level places it.</param>
public sealed record Platform(IReadOnlyDictionary<string, PlatformStop> Stops, Easing Easing = Easing.Linear, bool Carries = true) : RuleParameters, IPlatform
{
    private static readonly PlatformStop AtTheThing = new();

    internal PlatformStop StopAt(string position) => Stops.TryGetValue(position, out PlatformStop? stop) ? stop : AtTheThing;
}

/// <summary>Where a <see cref="Platform"/> is in one position of its mechanism.</summary>
/// <param name="At">Where the thing is then, or null for where the level places it.</param>
/// <param name="Joins">Whether its deck is to join other ground there. If not, such as in a pit, nobody is told that it does not.</param>
/// <param name="Piece">The piece in which the thing is then. Without, the stop belongs to every region with a piece that holds <paramref name="At"/>. Where the level places the thing,
/// <see cref="PlacedThing.Piece"/> says it.</param>
/// <param name="Terrain">The terrain of its deck there, or null for plain ground.</param>
public sealed record PlatformStop(Vector3? At = null, bool Joins = true, DefinitionReference<Piece>? Piece = null, DefinitionReference<TerrainDefinition>? Terrain = null);
