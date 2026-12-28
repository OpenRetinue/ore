// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Formations;

/// <summary>Sends several to one point, each to a place of their own as <see cref="FormationPlaces.TryFind"/> finds them, see <see cref="FormationOrders.Walk"/>. The first of them who
/// can walk leads: the formation is turned the way from there to the point, or as that one looks if they stand there already. For a step it is the
/// way from where the orders before it end.</summary>
/// <param name="To">Where to, such as the point under the pointer.</param>
/// <param name="Speed">In metres per second.</param>
/// <param name="Formation">The places around the point, such as <see cref="Formation.Places"/>, or none.</param>
/// <param name="Within">As <see cref="WalkOrder.Within"/>, for the middle of the formation.</param>
public readonly record struct FormationWalkOrder(NavigationPlace To, float Speed, IReadOnlyList<FormationPlace> Formation, float Within = 1)
{
    /// <summary>The <see cref="Movement.Walk.Precedence"/> of the one who leads, such as 1 so that the others step aside. Theirs is 0.</summary>
    public int PrecedenceOfLeader { get; init; }

    /// <inheritdoc cref="WalkOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

/// <summary>The orders of a player for several together, for <see cref="PlayerOrders"/>.</summary>
public static class FormationOrders
{
    /// <summary>To walk to one point in a formation. Whoever cannot walk is left out, and nobody goes if there is no room for all others.</summary>
    public static SharedOrderKind<FormationWalkOrder> Walk { get; } = new FormationWalkOrders();
}

internal sealed class FormationWalkOrders() : SharedOrderKind<FormationWalkOrder>(new("ore:walk-together"))
{
    private static readonly Refusal NoRoom = new("there is no room for all of them there") { Kind = new("ore:no-room-for-all") };

    internal override Refusal? Give(World world, IReadOnlyList<EntityId> who, in FormationWalkOrder order, Span<SharedOrderAnswer> answers)
    {
        WorldView view = world.View;
        List<EntityId> able = [];
        for (int index = 0; index < who.Count; index++)
        {
            if (answers[index].Refusal is null)
            {
                answers[index] = new(default, CheckWalk(view, who[index], order));
                if (answers[index].Refusal is null)
                {
                    able.Add(who[index]);
                }
            }
        }
        if (able.Count == 0)
        {
            return null;
        }
        if (!WalkOrders.TryFindGoal(view, able[0], order.To, order.Within, order.IsAdded, out NavigationPlace goal))
        {
            return WalkOrders.NoPlace;
        }
        LeaveOutWhoeverIsNotAboard(view, goal, who, answers, able);
        if (able.Count == 0)
        {
            return null;
        }
        MoveTo walk = new(new Walk(goal, order.Speed));
        (Vector3 from, float looks) = order.IsAdded ? FindEndOfLine(view, able[0], walk) : (view.GetPlace(able[0]).Position, view.GetFacing(able[0]));
        float facing = FacingAlong(goal.Position - from, looks);
        List<NavigationPlace> places = [];
        if (!FormationPlaces.TryFind(view, goal, facing, order.Formation, able, places))
        {
            return NoRoom;
        }
        int next = 0;
        for (int index = 0; index < who.Count; index++)
        {
            if (answers[index].Refusal is null)
            {
                Refusal? refusal = RuleOrder.Give(world, Make(who[index], order, places[next], next == 0 ? order.PrecedenceOfLeader : 0), out EntityId started);
                answers[index] = new(started, refusal);
                next++;
            }
        }
        return null;
    }

    // Nobody walks onto a deck that is on the way.
    private static void LeaveOutWhoeverIsNotAboard(WorldView world, in NavigationPlace goal, IReadOnlyList<EntityId> who, Span<SharedOrderAnswer> answers, List<EntityId> able)
    {
        EntityId deck = KeptPlace.PlatformOf(goal.Region);
        if (deck == default || !world.Exists(deck) || !world.IsOnTheWay(deck))
        {
            return;
        }
        for (int index = 0; index < who.Count; index++)
        {
            if (answers[index].Refusal is null && !(world.TryGetPlatform(who[index], out EntityId below) && below == deck))
            {
                answers[index] = new(default, WalkOrders.NoPlace);
                able.Remove(who[index]);
            }
        }
    }

    internal override OrderNote Describe(in FormationWalkOrder order) => new(Place: order.To.Position);

    private static float FacingAlong(Vector3 way, float otherwise) =>
        GroundRunner.LengthAlongGround(way) > FormationRule.LeastStretch ? MathF.Atan2(way.X, way.Z) : otherwise;

    // Where somebody stands and looks after the orders before a step, as if each walk went in a straight line.
    private static (Vector3 At, float Facing) FindEndOfLine(WorldView world, EntityId who, MoveTo step)
    {
        List<EntityId> line = [];
        LinePreview.FindLine(world, who, world.FindStackFor(step)!.Value, line);
        NavigationPlace at = world.GetPlace(who);
        float facing = world.GetFacing(who);
        foreach (EntityId order in line)
        {
            if (world.AsIf(new AsIf { Places = [new(who, at)] }, order, static (view, asked) => view.PreviewStep(asked))?.Walk is not { } walk)
            {
                continue;
            }
            NavigationPlace goal = walk.Goals.MinBy(one => Vector3.Distance(one.Position, at.Position));
            Vector3 way = goal.Position - at.Position;
            if (way.Length() > walk.Range)
            {
                at = goal with { Position = goal.Position - (way * (walk.Range / way.Length())) };
                facing = FacingAlong(way, facing);
            }
        }
        return (at.Position, facing);
    }

    private static Refusal? CheckWalk(WorldView world, EntityId who, in FormationWalkOrder order) =>
        world.Exists(who) && world.TryGetBody(who, out _) && world.TryGetPlace(who, out _) ? RuleOrder.Check(world, Make(who, order, order.To, 0)) : Refusal.Gone;

    private static Attach Make(EntityId who, in FormationWalkOrder order, in NavigationPlace to, int precedence) =>
        new(who, new MoveTo(new Walk(to, order.Speed) { Precedence = precedence })) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
}
