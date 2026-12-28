// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Sends somebody somewhere by a <see cref="MoveTo"/>, see <see cref="ActorOrders.Walk"/>.</summary>
/// <param name="To">Where to, such as the point under the pointer.</param>
/// <param name="Speed">In metres per second.</param>
/// <param name="Within">How far from the point the walk may end, in metres, as <see cref="WorldView.TryFindRoom(EntityId, NavigationPlace, float, out NavigationPlace)"/> chooses. A large one also takes a point where nobody can
/// stand as the way to go.</param>
public readonly record struct WalkOrder(NavigationPlace To, float Speed, float Within = 1)
{
    /// <inheritdoc cref="Movement.Walk.Precedence"/>
    public int Precedence { get; init; }

    /// <summary>Whether it is a step after the orders that they have from a player or the game, and not in place of them, see <see cref="Placing.AsStep"/>.</summary>
    public bool IsAdded { get; init; }
}

internal sealed class WalkOrders() : RuleOrderKind<WalkOrder>(new("ore:walk"))
{
    internal static readonly Refusal NoPlace = new("nobody can stand there") { Kind = new("ore:no-place") };

    protected override Refusal? TryMake(WorldView world, EntityId who, in WalkOrder order, out Attach attach)
    {
        attach = default;
        if (!TryFindGoal(world, who, order.To, order.Within, order.IsAdded, out NavigationPlace goal))
        {
            return NoPlace;
        }
        attach = new Attach(who, new MoveTo(new Walk(goal, order.Speed) { Precedence = order.Precedence }))
        {
            Placing = order.IsAdded ? Placing.AsStep : Placing.Replace,
        };
        return null;
    }

    // Whoever is in the way now may be gone when the turn of a step comes, and a door may be open.
    internal static bool TryFindGoal(WorldView world, EntityId who, NavigationPlace to, float within, bool isAdded, out NavigationPlace goal) =>
        world.TryFindRoom(who, to, within, out goal) || (isAdded && world.TryLocate(who, to, out goal));

    protected internal override OrderNote Describe(WorldView world, in WalkOrder order) => new(Place: order.To.Position);
}
