// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Gets its owner into reach of somebody and keeps them there. It is the part of an order, such as of an attack, that walks.
/// Content calls it <c>ore:approach</c>.</summary>
/// <remarks>
/// <para>The order attaches it to its own owner with <see cref="Lasts.WhileAwake"/>, hears <see cref="ReachChanged"/>, and strikes while they
/// are in reach. It never ends by itself while the target exists, so the order ends it by ending. It ends as failed if the target is gone
/// or away, if nobody can stand around it or no way leads there, and if another walk or <see cref="Steer"/> takes the body.
/// <see cref="StartedRuleEnded"/> tells the order, which fails too unless it knows better.</para>
/// <para>Whoever takes a place stands where nobody else does, as <see cref="ActorOrders.Places"/> has it, and moves along with the target. They claim it once they are near, see <see cref="OrderOptions.ClaimDistance"/>. If
/// no place is free, or as many attack as <see cref="OrderOptions.AttackLimit"/> allows, they wait where they are until there is room.
/// In reach they keep their place, so that others walk around them. It does not turn them, which <see cref="Face"/> does.</para>
/// <para>Whoever is nearer than <see cref="Distance"/> as it begins, or because the target comes to them, takes their place where they stand and is in reach
/// at once. They still go to the distance if they stand in the target or in somebody who has a place, or if the target walks away from them.</para>
/// </remarks>
/// <param name="Target">Whom to approach, or the default with a <see cref="Point"/>.</param>
/// <param name="Distance">How far the middle of one body is from that of the other in the end, along the ground and in metres.</param>
/// <param name="Speed">As for <see cref="Walk"/>.</param>
[method: JsonConstructor]
public sealed record Approach(EntityId Target, float Distance, float Speed) : RuleParameters
{
    internal const float UsualSpare = 0.3f;

    /// <summary>An approach to a point on the ground, where nobody takes a place.</summary>
    public Approach(NavigationPlace point, float distance, float speed)
        : this(default(EntityId), distance, speed) =>
        (Point, TakesPlace) = (point, false);

    /// <summary>The point that is approached in place of somebody. If it is out of reach from the end of the way, such as behind a wall, the
    /// approach ends as failed, since that will not change.</summary>
    public NavigationPlace? Point { get; init; }

    /// <summary>The walk by which somebody would come as near as this wants, or null if the target stands nowhere, such as for <see cref="StepOutline.Walk"/>.</summary>
    /// <param name="world">Reads the state.</param>
    public Walk? FindWalk(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Point is { } point ? new Walk([point], Speed, Distance)
            : world.Exists(Target) && world.TryGetPlace(Target, out _) ? new Walk([world.GetPlaceOnGround(Target)], Speed, Distance)
            : null;
    }

    /// <summary>Whether they stand at the distance, in a place of their own. Without it they stop as soon as they are within the distance,
    /// wherever that is, such as to shoot.</summary>
    public bool TakesPlace { get; init; } = true;

    /// <summary>Whether they are in reach only where nothing solid is between, as <see cref="WorldView.IsClear(EntityId, EntityId)"/> says.
    /// </summary>
    public bool NeedsSight { get; init; }

    /// <summary>How near they may be to strike from where they stand, from middle to middle, along the ground and in metres. Whoever is nearer goes out to their place first, such as for a blow
    /// that cannot begin so near. It counts only with <see cref="TakesPlace"/>.</summary>
    public float LeastDistance { get; init; }

    /// <summary>With <see cref="NeedsSight"/>: from where on their body it is asked, such as from the tip of the staff that shoots, or null for their eyes. Whoever gives it asks for
    /// it again when that can have changed, such as with another weapon.</summary>
    public ShotStart? SeenFrom { get; init; }

    /// <summary>With <see cref="NeedsSight"/>: whether it is the hitbox of the target that has to be in sight, such as for a shot, and not their body. With <see cref="SeenFrom"/> it always is.</summary>
    public bool SeesHitbox { get; init; }

    /// <summary>Whether they are in reach only where a hand could get there, as <see cref="WorldView.CanReach"/> says. With <see cref="NeedsSight"/> it adds
    /// nothing.</summary>
    public bool NeedsReach { get; init; }

    internal SolidFor KeptOffBy => NeedsSight ? SolidFor.Everything : NeedsReach ? SolidFor.Shots : SolidFor.None;

    /// <summary>How much higher or lower they may stand than the target, in metres.</summary>
    public float MaxHeight { get; init; } = 2;

    /// <summary>How far beyond the distance somebody still counts as in reach, in metres, so that a target that walks is not in and out of reach all the time. An order that
    /// checks the distance again when it acts has to allow at least the distance and this.</summary>
    public float Spare { get; init; } = UsualSpare;

    /// <summary>How long after they are in reach what they do there lands, in seconds, such as the wind-up of a blow during which they stand still. While the target, as it walks now, would be
    /// farther away than <see cref="LandsWithin"/> by then, they are not in reach yet and come nearer, until they come no nearer. With 0 nobody asks.</summary>
    public float LandsAfterSeconds { get; init; }

    /// <summary>With <see cref="LandsAfterSeconds"/>: how far from middle to middle it still lands, along the ground and in metres.</summary>
    public float LandsWithin { get; init; }

    /// <summary>How long somebody who is within the distance tries to get on to their place when others are in the way, in seconds. Then they
    /// stay where they stand and are in reach, until the target has left. With 0 they stop as soon as they are within the distance. With null they
    /// never do, and whoever is nearer than the distance goes out to it. It counts only with <see cref="TakesPlace"/>.
    /// </summary>
    public float? SettleSeconds { get; init; } = 2;

    /// <summary>How long they wait for a place while all are taken, in seconds. Then they walk through the others and stand between two of them, in nobody's way, until the target
    /// has left. With 0 they wait for none, null if they never overlap anybody, as long as their <see cref="ApproachStyle"/> says nothing else. Whoever waits for
    /// <see cref="OrderOptions.AttackLimit"/> goes on waiting. It counts only with <see cref="TakesPlace"/>.</summary>
    public float? OverlapAfterSeconds { get; init; }

    /// <summary>Whether they go as their <see cref="ApproachStyle"/> has it, if they have one. Without it they go at <see cref="Speed"/> all the way, such as for a run that belongs to a blow.</summary>
    public bool FollowsStyle { get; init; } = true;

    /// <summary>What it counts for in <see cref="OrderOptions.AttackLimit"/>, not below 0. With 0 it takes nothing of the limit and never waits for it.</summary>
    public double AttackWeight { get; init; } = 1;
}
