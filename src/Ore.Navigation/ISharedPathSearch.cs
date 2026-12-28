// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>
/// One path search for all who go to the same ground, see <see cref="INavigator.BeginSharedSearch"/>. It goes from the goal outwards, only as far as somebody
/// asks, and can stop at any time. What it finds for a start does not depend on who asked before, nor on where it stopped.
/// </summary>
public interface ISharedPathSearch : IDisposable
{
    /// <summary>How many pieces of ground it has looked at. A new search that goes on to the same number on the same ground knows the same.</summary>
    long Nodes { get; }

    /// <summary>Whether the ground is still as it was when the search began. If not, it has to begin anew.</summary>
    bool IsCurrent { get; }

    /// <summary>Goes on until it knows the way from a place, or that it has none.</summary>
    /// <param name="start">Where a walker is.</param>
    /// <param name="mostNodes">How many more pieces of ground it may look at, which count for <see cref="INavigator.VisitedNodes"/>.</param>
    /// <returns>Whether <see cref="INavigator.FindPath"/> can answer from there. False if the search has to go on later.</returns>
    bool Reach(NavigationPlace start, long mostNodes);

    /// <summary>Brings a new search to where one was before a load, which does not count for <see cref="INavigator.VisitedNodes"/>.</summary>
    /// <param name="nodes">The <see cref="Nodes"/> of that one.</param>
    void GoOnTo(long nodes);
}
