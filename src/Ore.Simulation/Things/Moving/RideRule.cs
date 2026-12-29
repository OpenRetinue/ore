// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Moving;

/// <summary>One way of a platform. It is there only on the way.</summary>
/// <param name="From">Where the middle of its volume was at the stop that it left.</param>
/// <param name="To">Where it is at the stop to which it goes.</param>
/// <param name="Easing">How it gains and loses speed.</param>
internal sealed record Ride(Vector3 From, Vector3 To, Easing Easing) : RuleParameters;

internal sealed class RideRule(Mechanisms mechanisms) : Rule<Ride>, IRunEachStep, IReactTo<MechanismMoved>, IReactTo<Ended>
{
    // From the edge of the deck to the ground beside it, with room for those who stand there.
    private const float MetersToLanding = 3;
    private const float MostMetersToGround = 50;

    private static readonly Refusal WithoutMechanism = Refusal.Mistake("its mechanism is gone");

    private readonly Mechanisms _mechanisms = mechanisms;

    public StepPhase Phase => StepPhase.RunningOrders;

    public static void Move(RuleContext rule, Ride ride, float fraction) =>
        rule.MovePlatform(new(rule.Owner, Vector3.Lerp(ride.From, ride.To, ride.Easing.Ease(fraction)), rule.World.GetVolume(rule.Owner).Shape.Facing));

    public static void Arrive(RuleContext rule, Vector3 at) =>
        rule.MovePlatform(new(rule.Owner, at, rule.World.GetVolume(rule.Owner).Shape.Facing) { HasArrived = true });

    protected internal override Lifetime? GetLifetime(Ride parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(Ride parameters) => SleepReasons.OwnerAway;

    protected internal override StackId? GetStack(Ride parameters) => new("things:ride");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Ride> arriving) => StackAnswer.Replace;

    [NoAllocation]
    public void Run(RuleContext rule)
    {
        if (!_mechanisms.TryGet(rule.World, rule.Owner, out MechanismStatus status))
        {
            rule.Fail(WithoutMechanism);
        }
        else if (status.IsMoving)
        {
            Move(rule, Parameters(rule), status.Fraction);
        }
        else
        {
            // A mechanism that is away tells of its arrival only once it is back.
            Arrive(rule, Parameters(rule).To);
            rule.End();
        }
    }

    public void React(RuleContext rule, in MechanismMoved happened)
    {
        if (happened.HasArrived)
        {
            Arrive(rule, Parameters(rule).To);
            rule.End();
        }
    }

    // There is no ground on the deck afterwards, so whoever rides is put beside it.
    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason is EndReason.Finished or EndReason.Replaced)
        {
            return;
        }
        Ride ride = Parameters(rule);
        Volume deck = rule.World.GetVolume(rule.Owner);
        float within = (new Vector2(deck.Shape.Size.X, deck.Shape.Size.Z).Length() / 2) + MetersToLanding;
        List<EntityId> riders = [];
        rule.World.FindRiders(rule.Owner, riders);
        List<BodyPlacement> bodies = [];
        List<ItemMove> items = [];
        foreach (EntityId rider in riders)
        {
            if (rule.World.TryGetGround(rider, out NavigationPlace lies))
            {
                items.Add(new(rider, default, default)
                {
                    Place = LootScatter.FindPlaces(rule.World, rider, new(lies.Position + ride.To - deck.Position), 1, 0, LootScatter.DefaultSpacing)[0],
                });
            }
            else if (rule.World.TryGetPlaceOnGround(rider, out NavigationPlace stands))
            {
                bodies.Add(new(rider, FindGround(rule.World, rider, stands.Position - deck.Position, ride, within)));
            }
        }
        if (rule.Exists(rule.Owner))
        {
            Arrive(rule, ride.To);
        }
        foreach (BodyPlacement body in bodies)
        {
            rule.PutBodies([body], within);
        }
        if (items.Count > 0)
        {
            rule.MoveItems(new(items));
        }
    }

    private static NavigationPlace FindGround(WorldView world, EntityId rider, Vector3 onDeck, Ride ride, float within)
    {
        NavigationPlace goal = new(ride.To + onDeck);
        return world.TryFindRoomOffDeck(rider, goal, within, out NavigationPlace found) || world.TryFindRoomOffDeck(rider, new(ride.From + onDeck), within, out found)
            || world.TryFindRoomOffDeck(rider, goal, MostMetersToGround, out found) ? found : goal;
    }
}
