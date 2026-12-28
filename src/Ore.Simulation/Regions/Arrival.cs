// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Regions;

/// <summary>
/// Where travellers arrive, such as the foot of the stairs to a cellar or a waypoint. The region is the name of its file or folder, as in
/// <c>arrivals/cellar.json</c>.
/// </summary>
/// <param name="Id">Its id, which no other arrival of the game has.</param>
/// <param name="At">Where the first traveller stands. The others stand around.</param>
/// <param name="Facing">How they face there, as in <see cref="Movement.Turning"/>.</param>
/// <param name="OpensWith">For a waypoint, what has to hold before anybody can travel to it, such as a fact that the content sets
/// when it is found. Without, it is always open.</param>
public sealed record Arrival(DefinitionId Id, Vector3 At, float Facing = 0, Condition? OpensWith = null) : IDefinition;

/// <summary>What starts a journey through an exit.</summary>
public enum ExitWhen
{
    /// <summary>Somebody uses the thing, such as a door with <see cref="Things.Usable"/>.</summary>
    Use,

    /// <summary>Somebody walks into its volume, such as a passage or a portal. Who arrives inside it does not leave again.</summary>
    Enter,
}
