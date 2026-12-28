// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Debugging;

/// <summary>Whom the one who is selected approaches, from how far they are in reach and what they wait for, and the places that attackers have around both of
/// them. It is grey while something holds the approach up.</summary>
/// <param name="orders">What the orders of the world share.</param>
public sealed class PlaceLayer(ActorOrders orders) : DebugLayer("places")
{
    // So that the ground does not hide it.
    private static readonly Vector3 Above = new(0, 0.1f, 0);
    private static readonly DebugColor InReach = new(0.3f, 1, 0.4f), Outside = new(1, 0.6f, 0.2f), Taken = new(1, 0.35f, 0.5f);

    private readonly ActorOrders _orders = orders;

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        EntityId selected = focus.Selected;
        if (!world.Exists(selected) || !world.TryGetPlace(selected, out _))
        {
            return;
        }
        DrawTaken(world, selected, drawing);
        if (!ActorOrders.TryGetApproach(world, selected, out CurrentApproach approach))
        {
            return;
        }
        Approach wanted = approach.Wanted;
        if (wanted.Point is null && (!world.Exists(wanted.Target) || !world.TryGetPlace(wanted.Target, out _)))
        {
            return;
        }
        Vector3 middle = (wanted.Point ?? world.GetPlaceOnGround(wanted.Target)).Position + Above;
        DebugColor color = !world.IsAwake(approach.Rule) ? DebugColor.Grey : approach.IsInReach ? InReach : Outside;
        drawing.Circle(middle, wanted.Distance, color);
        if (approach.Place is { } place)
        {
            drawing.Line(world.GetPlace(selected).Position + Above, place.GetPosition(middle), color);
        }
        drawing.Text(middle + (4 * Above), approach.Step switch
        {
            ApproachStep.Waits => "waits for room",
            ApproachStep.Chooses => "chooses a place",
            _ => approach.IsInReach ? "in reach" : "on the way",
        }, color);
        if (wanted.Point is null)
        {
            DrawTaken(world, wanted.Target, drawing);
        }
    }

    private void DrawTaken(WorldView world, EntityId target, DebugDrawing drawing)
    {
        ReadOnlySpan<PlaceAround> places = world.GetClaimValues(target, _orders.Places);
        Vector3 middle = world.GetPlaceOnGround(target).Position + Above;
        foreach (PlaceAround place in places)
        {
            drawing.Circle(place.GetPosition(middle), place.Radius, Taken);
        }
        if (!places.IsEmpty)
        {
            drawing.Text(middle + (12 * Above), $"{places.Length} around", Taken);
        }
    }
}
