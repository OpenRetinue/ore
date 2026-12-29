// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>How the bodies of a game move. The functions are asked on every step for each body that moves.</summary>
public sealed record MovementOptions
{
    /// <summary>When a walker that does not come forward gives up. Every walk ends, unless
    /// <see cref="WalkSettings.BlockedSeconds"/> is infinity.</summary>
    public required WalkSettings Walks { get; init; }

    /// <summary>How much ground the path searches of a step may look at, in pieces of the navigator (<see cref="INavigator.VisitedNodes"/>), or null for
    /// no limit. A search that has begun is finished. Once it is used up, the others wait for the next step. The higher <see cref="PathPriorityOf"/>
    /// searches first, then the higher <see cref="Walk.Precedence"/>, then whoever has waited longest, so those behind wait for as long as enough
    /// others before them keep asking. The default takes about a millisecond on a desktop computer.</summary>
    public int? PathNodesPerStep { get; init; } = 3_500;

    /// <summary>How fast somebody moves, before what rules contribute. Without it, that is the speed that the walk was given.</summary>
    public Value<MoveSpeed>? Speed { get; init; }

    /// <summary>The terrains whose factors count for the speed, after <see cref="Speed"/>. The ground can then name no others. Without it, terrain changes no speed.</summary>
    public Terrains? Terrains { get; init; }

    /// <summary>How far down somebody falls at most who is thrown over an edge, in metres. If the ground is deeper, they stop at the edge.</summary>
    public float MostMetersToFall { get; init; } = 20;

    /// <summary>Whether a platform carries whoever jumps or falls onto its deck already in the air, so that a jump on the deck looks as on still ground. Without it the deck goes on below them.
    /// They come down at the same place on it either way. Whoever jumps onto a deck that turns is swung around its middle from the takeoff on.</summary>
    public bool CarriesJumpers { get; init; }

    /// <summary>The kinds of walkers that the ground is prepared for.</summary>
    public required IReadOnlyList<NavigationAgentType> AgentTypes { get; init; }

    /// <summary>Gives a body one of <see cref="AgentTypes"/>, also one that is smaller than the body, such as for somebody large who
    /// has to leave through a door. Without it, or where it gives null, a body walks as the smallest kind that it fits in.</summary>
    public Func<WorldView, EntityId, NavigationAgentType?>? AgentTypeOf { get; init; }

    /// <summary>How a body is in the way as long as no rule claims <see cref="BodyMovement.Blocking"/> on it. Without it, all keep their
    /// place.</summary>
    public Func<WorldView, EntityId, BodyBlocking>? BlockingOf { get; init; }

    /// <summary>The <see cref="Walk.Precedence"/> that somebody has at least, whatever made them walk or steers them, such as 2 for whoever the player leads.
    /// The higher of it and of that of the walk counts. Asked once in a step for each who walks. Whoever stands counts as 0 all the same.
    /// Without it, only the walk counts.</summary>
    public Func<WorldView, EntityId, int>? PrecedenceOf { get; init; }

    /// <summary>The avoidance layers that a body is in, one bit for each. Asked once in a step for each who is near a walker. Without it, all are in the first.</summary>
    public Func<WorldView, EntityId, uint>? AvoidanceLayersOf { get; init; }

    /// <summary>The layers whose bodies somebody avoids, walks around and pushes on the way. They pass through all others, and still do not stop in them: whoever is where a
    /// walk ends counts for it, all count once it comes no nearer, and those who stand in each other part. Of two, each goes by their own. Asked once in a step for each who is near a walker. Without it, all count.</summary>
    public Func<WorldView, EntityId, uint>? AvoidanceMaskOf { get; init; }

    /// <summary>How hard a body is to push, above 0. Where two overlap, each gives way by the share that the weight of the other has in
    /// both. Without it, the square of its radius.</summary>
    public Func<WorldView, EntityId, float>? WeightOf { get; init; }

    /// <summary>Who searches a path first where more ask than <see cref="PathNodesPerStep"/> has room for, such as whoever the player leads. The
    /// higher goes first, whatever made the walk. Asked only for those who need a search. It changes nothing in who makes way. Without it, all are
    /// equal.</summary>
    public Func<WorldView, EntityId, int>? PathPriorityOf { get; init; }

    /// <summary>How fast a body turns, in radians per second. It walks at full speed at once, and turns on the way toward the next corner of its path. Without it, or
    /// with infinity, it turns at once.</summary>
    public Func<WorldView, EntityId, float>? TurnRateOf { get; init; }
}
