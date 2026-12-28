// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>
/// Answers questions about the ground that walkers use. The same question on the same ground has the same answer, but for which
/// of two equally long paths it finds, which can depend on the order in which the ground was built, and a
/// change is seen by the next question. Other walkers are not in the way.
/// </summary>
/// <remarks>
/// A navigator saves nothing. After loading, whoever owns an obstacle sets or closes it again. A position that is not
/// finite is refused with an <see cref="ArgumentException"/>. One far outside the level has no ground.
/// </remarks>
public interface INavigator
{
    /// <summary>
    /// Changes when a path that was found may no longer hold, because ground was closed or taken away. Opened or added
    /// ground changes <see cref="Additions"/>. It is not comparable after loading.
    /// </summary>
    long Revision { get; }

    /// <summary>
    /// Changes when ground was added or opened, so that a walker who got only as near as the ground allowed can try again.
    /// </summary>
    long Additions => 0;

    /// <summary>Changes when <see cref="SetTerrainCost"/> gives a terrain another cost. It is not comparable after loading.</summary>
    long CostChanges => 0;

    /// <summary>
    /// How many pieces of ground all path searches have looked at together, from any start. What a search adds is its work, and the same on each
    /// machine. It stays 0 in a navigator that does not count.
    /// </summary>
    long VisitedNodes => 0;

    /// <summary>Whether a point lies over ground that is loaded, such as a region that is there. A navigator of one level counts
    /// everywhere.</summary>
    bool IsLoaded(Vector3 point) => true;

    /// <summary>The pieces of ground that it has, such as the regions of a world, so that a save or a check can compare them.</summary>
    IReadOnlyCollection<string> Pieces => [];

    /// <summary>The names of all terrains on its ground, such as to compare them with those of the content.</summary>
    IReadOnlyCollection<string> Terrains => [];

    /// <summary>
    /// Sets what a metre on a terrain costs a path, where a metre of plain ground costs 1. A path is the cheapest, so it leads round dear ground where that costs less. Do it between
    /// steps. The ground may come later, and paths that were found before stay as they are. A navigator that knows no terrains leaves it.
    /// </summary>
    /// <param name="terrain">The name of the terrain, as in <see cref="Terrains"/>.</param>
    /// <param name="cost">At least 1.</param>
    void SetTerrainCost(string terrain, float cost)
    {
    }

    /// <summary>
    /// Declares a kind of walker. This may take long, so do it between steps and before its first question.
    /// </summary>
    /// <returns>
    /// The number that names it in questions, the same one if the kind is known already, such as from a world that was loaded
    /// before. It follows the order of the calls, so it does not belong in a save.
    /// </returns>
    /// <exception cref="ArgumentException">No ground was prepared for walkers of this size.</exception>
    int AddAgentType(NavigationAgentType agentType);

    /// <summary>Finds the ground under a walker, whether or not it is closed or the walker may stand there.</summary>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="place">Where the walker is. Its region goes first, as long as that has ground at this
    /// point.</param>
    /// <param name="ground">The place on the ground, with its region.</param>
    /// <returns>Whether there is ground near the height of the place.</returns>
    bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground);

    /// <summary>The terrain of the ground at a place, such as a swamp or a road, whether or not it is closed. On the
    /// edge of two the one that costs less counts.</summary>
    /// <returns>Its name, or null for plain ground and where there is no ground near the height of the place.</returns>
    string? GetTerrain(NavigationPlace place) => null;

    /// <summary>Whether something may be put here: the ground is open, and the walker may stand on it.</summary>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="place">The centre.</param>
    /// <param name="radius">The radius of the disc that has to be free, in metres. Zero asks for the point.</param>
    bool CanStand(int agentType, NavigationPlace place, float radius);

    /// <summary>Whether a path leads to within a range of the goal. This is cheaper than finding it.</summary>
    bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range);

    /// <summary>Finds the place nearest to a point among those that a path leads to, such as for a click on a roof or on the far bank of a river.</summary>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="start">Where the walker is.</param>
    /// <param name="wanted">The point. It needs no ground.</param>
    /// <param name="within">How far from the point the place may be, in metres and in three dimensions.</param>
    /// <param name="found">The place.</param>
    /// <returns>Whether there is one. False also where a navigator cannot tell.</returns>
    bool TryFindNearestReachable(int agentType, NavigationPlace start, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        found = default;
        return false;
    }

    /// <summary>Finds the place nearest to a point where a walker can stand, for a point that <see cref="TryLocate"/> finds no ground for, such as the top of a crate or a spot on a
    /// wall.</summary>
    /// <remarks>Ground that is more than about a step above the point does not count, so nobody comes to the floor above.</remarks>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="wanted">The point.</param>
    /// <param name="within">How far from the point the place may be, in metres and in three dimensions.</param>
    /// <param name="found">The place.</param>
    /// <returns>Whether there is one. False also where a navigator cannot tell.</returns>
    bool TryFindNearestGround(int agentType, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        found = default;
        return false;
    }

    /// <summary>Finds the highest ground exactly under a point on which a walker can stand, such as at the foot of a cliff that somebody falls from.</summary>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="place">The point. Ground up to about a step above it counts too.</param>
    /// <param name="depth">How far below the point the ground may be, in metres.</param>
    /// <param name="ground">The place on the ground.</param>
    /// <returns>Whether there is any. False also where a navigator cannot tell.</returns>
    bool TryFindGroundBelow(int agentType, NavigationPlace place, float depth, out NavigationPlace ground)
    {
        ground = default;
        return false;
    }

    /// <summary>
    /// Finds a path. While a goal that could still win is not decided, the answer is <see cref="PathStatus.NotYet"/>.
    /// </summary>
    /// <param name="request">The question.</param>
    /// <param name="corners">Is cleared and takes the places to walk to in a straight line, with the start first. It
    /// stays empty without a path. They lie at borders, so a walker has to reach each before it turns to the next: 5 cm
    /// too early can already lead into a wall.</param>
    PathResult FindPath(in PathRequest request, List<NavigationPlace> corners);

    /// <summary>
    /// Whether a walker can still walk from corner to corner. It is true for a path that <see cref="FindPath"/> has
    /// just returned on unchanged ground. Check a path from a save once.
    /// </summary>
    bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners);

    /// <inheritdoc cref="IsClear(int, ReadOnlySpan{NavigationPlace})"/>
    /// <param name="agentType">The kind of walker.</param>
    /// <param name="corners">The places to walk to in a straight line, with the start first.</param>
    /// <param name="cost">What the way costs, in metres of plain ground, or 0 if it is not clear. It is the sum of the distances between the corners where no ground has a price. A line along the
    /// border of two terrains costs what the cheaper one does.</param>
    bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners, out float cost)
    {
        cost = 0;
        if (!IsClear(agentType, corners))
        {
            return false;
        }
        for (int i = 1; i < corners.Length; i++)
        {
            cost += Vector3.Distance(corners[i - 1].Position, corners[i].Position);
        }
        return true;
    }

    /// <summary>
    /// Puts the corners of a path on the ground and adds one wherever the ground between two of them leaves the straight line, for whoever reads
    /// where somebody will walk, such as to stand behind them or to aim ahead. A walker does not need them.
    /// </summary>
    /// <param name="agentType">The kind of walker.</param>
    /// <param name="corners">A path, with its start first.</param>
    /// <remarks>A navigator without hills, or one that cannot tell how high the ground is on the way, leaves the corners as they are.</remarks>
    void AddHeights(int agentType, List<NavigationPlace> corners);

    /// <summary>
    /// Walks in a straight line along the ground. Steps of any length get to the end of a clear way, and a walker that
    /// was caught on closed ground can leave it. On its way out it may cross the obstacles that it stands in, and no others.
    /// </summary>
    /// <returns>The last place reached, which is the target if nothing is in the way.</returns>
    NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target);

    /// <summary>
    /// Whether <see cref="MoveAlong"/> gets from a place to every point within a radius. It is one question in place of one for each point.
    /// </summary>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="place">The centre.</param>
    /// <param name="radius">How far around it, in metres.</param>
    /// <returns>False also where a navigator cannot tell, and then each point has to be asked for.</returns>
    bool IsOpen(int agentType, NavigationPlace place, float radius) => false;

    /// <summary>Finds the borders of the ground near a place, for keeping walkers on it.</summary>
    /// <param name="agentType">The walker's kind, from <see cref="AddAgentType"/>.</param>
    /// <param name="place">The centre.</param>
    /// <param name="radius">How far to look, in metres.</param>
    /// <param name="edges">Takes the edges, the nearest first.</param>
    /// <returns>How many edges were written. Those that do not fit are left out.</returns>
    int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges);

    /// <summary>Finds the lines that the ground near a point is made of, for whoever draws it. It is of no use to walkers: it says nothing of who may stand where. To
    /// ask changes no later answer, so a change of the ground may show only once another question has been asked.</summary>
    /// <param name="middle">The point.</param>
    /// <param name="radius">How far to look, in metres.</param>
    /// <param name="found">Gets the lines in place of what it has. A navigator that has none to show leaves it empty.</param>
    void FindLines(Vector3 middle, float radius, List<GroundLine> found) => found.Clear();

    /// <summary>
    /// Closes the ground in a box, or moves the box if the key is in use. Ground stays closed until every obstacle on
    /// it is removed. The box may lie where no ground is loaded, and counts once it is.
    /// For a tilted object, give the upright box around it.
    /// </summary>
    /// <remarks>
    /// The ground is closed as far around the box as a walker's radius. For somebody who stands, take a box of about
    /// half the width of the body, or a gap beside them closes too.
    /// Where the ground was not prepared for the box, each call can build the ground below it anew, which takes milliseconds.
    /// </remarks>
    /// <param name="key">Names the box. These keys are separate from those of <see cref="SetClosed"/>.</param>
    /// <param name="obstacle">The box.</param>
    /// <returns>Whether the ground was prepared for a box like this, so that closing and opening it costs next to nothing.</returns>
    bool SetObstacle(ulong key, in NavigationObstacle obstacle);

    /// <returns>Whether the key was in use.</returns>
    bool RemoveObstacle(ulong key);

    /// <summary>
    /// Closes or opens an obstacle that the ground was prepared for, such as a door. This is cheaper than a box. The
    /// ground may be loaded later.
    /// </summary>
    /// <param name="key">
    /// The name that the obstacle has in the level. These keys are separate from those of <see cref="SetObstacle"/>.
    /// </param>
    /// <param name="closed">Whether the ground is closed. Prepared obstacles are open at first, and ground that is there only at times, such as a platform at one of its
    /// stops, is closed.</param>
    void SetClosed(ulong key, bool closed);

    /// <summary>Finds which ground the deck of a <see cref="NavigationStop"/> has by itself.</summary>
    /// <param name="key">The key of the stop, as in <see cref="SetClosed"/>.</param>
    /// <returns>The ground, or null if the stop is not loaded, has no rim, or nobody can stand on it. Null also in a navigator that has no decks.</returns>
    DeckGround? FindDeck(ulong key) => null;

    /// <summary>Makes the ground of a deck by itself, for whoever walks on it while its platform is on the way. It answers in the frame of the <see cref="NavigationStop"/>, ends a walker's
    /// radius before the edge and joins nothing. It knows the kinds of walkers of this navigator by the same numbers, and changes alone: what is closed on the one stays open on the
    /// other.</summary>
    /// <remarks>Its ground was built ahead, so this takes little. It stays after the ground of the stops is taken away.</remarks>
    /// <param name="shape">The <see cref="DeckGround.Shape"/>.</param>
    /// <returns>The ground, or null if no stop with it is loaded.</returns>
    INavigator? MakeDeck(ulong shape) => null;

    /// <summary>Names the ground on which a goal lies, so that those who go to the same ground can share a search. Ask between changes of the ground.</summary>
    /// <param name="agentType">The number of the kind of walker.</param>
    /// <param name="goal">Where a walker goes.</param>
    /// <param name="range">How near it has to come, as in <see cref="PathRequest.Range"/>.</param>
    /// <returns>The same number for the same ground, or 0 if no search can be shared. It is not comparable after loading or a change of the ground.</returns>
    long FindSharedGoal(int agentType, NavigationPlace goal, float range) => 0;

    /// <summary>Begins a search that many can take their ways from, with <see cref="PathRequest.SharedSearch"/>. Dispose of it when nobody waits for it.</summary>
    /// <param name="agentType">The number of the kind of walker.</param>
    /// <param name="goal">What <see cref="FindSharedGoal"/> gave.</param>
    /// <returns>The search, or null in a navigator that shares none.</returns>
    ISharedPathSearch? BeginSharedSearch(int agentType, long goal) => null;
}
