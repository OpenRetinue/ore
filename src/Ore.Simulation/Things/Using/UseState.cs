// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Using;

/// <param name="Step">What it does now.</param>
/// <param name="Part">The walk or the turn, or the default while the order waits for the body.</param>
internal readonly record struct UseState(UseStep Step, WeakId Part)
{
    /// <summary>Where the user stands while the party gathers, or null if they do not go there.</summary>
    public NavigationPlace? Place { get; init; }

    /// <summary>Whether the party was sent to the places in front of the thing, so that it does not gather again when the user goes on to the thing.</summary>
    public bool HasGathered { get; init; }
}

internal enum UseStep
{
    Walks,
    Turns,

    /// <summary>The thing goes elsewhere, and they stand beside it.</summary>
    Waits,
    Uses,

    /// <summary>The thing was used, and they stay at it.</summary>
    Stays,

    /// <summary>They walk to their place among those who gather.</summary>
    Comes,

    /// <summary>They stand there until the others do.</summary>
    Gathers,

    /// <summary>The lever was used, and they stand there until the platform leaves.</summary>
    Leaves,
}
