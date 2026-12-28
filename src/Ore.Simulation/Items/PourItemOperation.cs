// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal sealed class PourItemOperation(StateKind<double> pile) : Operation<PourItem, ItemPoured>
{
    private static readonly Refusal HoldsSomethingElse = new("they do not hold the same") { Kind = ItemRefusals.DoesNotJoin };

    private static readonly Refusal IsElsewhere = new("nobody carries both") { Kind = ItemRefusals.Elsewhere };

    private static readonly Refusal IsNotTheirs = new("it is not for sale") { Kind = ItemRefusals.NotForSale };

    private static readonly Refusal IsEmpty = new("nothing is left in the item") { Kind = ItemRefusals.Empty };

    private static readonly Refusal IsFull = new("the item is full") { Kind = ItemRefusals.Full };

    private readonly StateKind<double> _pile = pile;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in PourItem request, OperationScope scope)
    {
        scope.AddTarget(request.From);
        scope.AddTarget(request.Into);
        // Whoever carries a bag can be drinking from what is in it.
        scope.AddHolders(request.From);
        scope.AddHolders(request.Into);
        scope.AllowChange(request.From, _pile);
        scope.AllowChange(request.Into, _pile);
        scope.SetSource(request.By);
    }

    protected internal override Refusal? Check(in PourItem request, WorldView world)
    {
        if (!world.IsItem(request.From) || !world.IsItem(request.Into) || request.From == request.Into)
        {
            return Refusal.Mistake("it takes two items to pour");
        }
        if (world.FindUse(request.From)?.Pours is not { } what || world.FindUse(request.Into)?.Pours != what)
        {
            return HoldsSomethingElse;
        }
        EntityId carrier = FindCarrier(request.From, world);
        return carrier == default || carrier != FindCarrier(request.Into, world) ? IsElsewhere
            : request.By != default && request.By != carrier && world.AsksForPayment(carrier) ? IsNotTheirs
            : !(world.GetLeft(request.From) > 0) ? IsEmpty
            : world.GetLeft(request.Into) >= MostIn(request.Into, world) ? IsFull
            : null;
    }

    protected internal override ItemPoured Resolve(in PourItem request, OperationRolls rolls)
    {
        WorldView world = rolls.World;
        double left = world.GetLeft(request.From);
        double amount = Math.Min(left, MostIn(request.Into, world) - world.GetLeft(request.Into));
        world.TryGetHolder(request.From, out EntityId from);
        world.TryGetHolder(request.Into, out EntityId into);
        return new(request.From, from, request.Into, into, amount, left - amount, request.By, request.Cause);
    }

    protected internal override void Apply(in PourItem request, in ItemPoured outcome, OperationChanges changes)
    {
        bool stays = changes.World.FindUse(request.From)?.Stays == true;
        changes.TakeFromItem(request.Into, -outcome.Amount, removesWhenEmpty: false);
        changes.TakeFromItem(request.From, outcome.Amount, removesWhenEmpty: !stays);
    }

    protected internal override void Tell(in PourItem request, in ItemPoured outcome, OperationEvents events)
    {
        // Once, or whoever listens would hear a splash for each who takes part.
        events.Tell(request.Into, outcome);
        events.TellTaken([], request.By, request.Cause, outcome.FromHolder);
        if (outcome.IntoHolder != outcome.FromHolder)
        {
            events.TellTaken([], request.By, request.Cause, outcome.IntoHolder);
        }
    }

    /// <summary>Who has an item in the end, also in a bag, or the default if it lies on the ground or is gone.</summary>
    internal static EntityId FindCarrier(EntityId item, WorldView world)
    {
        EntityId at = item;
        while (world.IsItem(at))
        {
            if (!world.TryGetHolder(at, out at))
            {
                return default;
            }
        }
        return at;
    }

    private static double MostIn(EntityId item, WorldView world) => world.GetCount(item) * world.GetCapacity(item);
}
