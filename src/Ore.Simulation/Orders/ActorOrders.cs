// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>What the orders of a world share, from <see cref="RuleSchemaBuilder.AddOrders"/>.</summary>
public sealed class ActorOrders
{
    private readonly Func<WorldView, EntityId, double>? _attackLimit;
    private readonly ClaimKind<double> _coming;

    internal ActorOrders(StackId line, ClaimKind<PlaceAround> places, ClaimKind<double> attackers, ClaimKind<double> coming, ClaimKind<BodyBlocking> blocking, ConditionKind moves, OrderOptions options)
    {
        Line = line;
        Places = places;
        Attackers = attackers;
        _coming = coming;
        Blocking = blocking;
        Moves = moves;
        GetSpeed = options.GetSpeed;
        RepeatsBeforeAStep = options.RepeatsBeforeAStep;
        _attackLimit = options.AttackLimit;
        Walk = new WalkOrders();
        Stop = new StopOrders(line);
        Steer = new SteerOrders(line);
        TakeOut = new TakeOutOrders();
    }

    /// <summary>The order of a player to walk somewhere, for <see cref="PlayerOrders"/>.</summary>
    public OrderKind<WalkOrder> Walk { get; }

    /// <summary>The order of a player to stop, for <see cref="PlayerOrders"/>.</summary>
    public OrderKind<StopOrder> Stop { get; }

    /// <summary>The order of a player to go in a direction while a stick or a key is held, for <see cref="PlayerOrders"/>. It ends all other orders, also those of a rule.</summary>
    public OrderKind<SteerOrder> Steer { get; }

    /// <summary>The order of a player to take one step out of the line that has not begun, or a wait, for <see cref="PlayerOrders"/>.</summary>
    public OrderKind<TakeOutOrder> TakeOut { get; }

    /// <summary>The line for <see cref="Rule{TParameters}.GetStack"/> of an order.</summary>
    public StackId Line { get; }

    /// <summary>The line in which the actions of somebody take turns, so that the next one waits for the <see cref="JumpTo.RecoverySeconds"/> of a jump, or null if none does. Adding abilities sets it to theirs.</summary>
    public StackId? Actions { get; set; }

    /// <inheritdoc cref="OrderOptions.RepeatsBeforeAStep"/>
    public bool RepeatsBeforeAStep { get; }

    /// <summary>The claim on somebody for a place around them.</summary>
    public ClaimKind<PlaceAround> Places { get; }

    /// <summary>The claim on somebody for attacking them, with what it counts for.</summary>
    public ClaimKind<double> Attackers { get; }

    /// <summary>The claim on somebody for how they are in the way while an order lasts, as <see cref="BodyMovement.Blocking"/>.</summary>
    public ClaimKind<BodyBlocking> Blocking { get; }

    /// <summary>The claim on somebody for moving them, as <see cref="BodyMovement.Moves"/>. An order to walk waits while something else than a walk has it.</summary>
    public ConditionKind Moves { get; }

    /// <summary>What <see cref="OrderOptions.AttackLimit"/> leaves of somebody for an attacker once all others who have a turn there are taken off, and those who are still on
    /// the way and nearer than the attacker, in the measure of <see cref="Approach.AttackWeight"/>. It is below 0 where the others are above the limit, and infinite without one. What the attacker takes there already is not taken
    /// off, so they find room where they are.</summary>
    public double GetAttackRoom(WorldView world, EntityId target, EntityId attacker)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (_attackLimit is null)
        {
            return double.PositiveInfinity;
        }
        double room = _attackLimit(world, target);
        ReadOnlySpan<HeldClaim> holders = world.GetClaims(target, Attackers);
        ReadOnlySpan<double> weights = world.GetClaimValues(target, Attackers);
        for (int index = 0; index < weights.Length; index++)
        {
            if (holders[index].Owner != attacker)
            {
                room -= weights[index];
            }
        }
        return room - SumNearer(world, target, attacker);
    }

    // Those who are nearer get a turn first. Where two are as near, the older one counts as nearer, so that not both turn away.
    private double SumNearer(WorldView world, EntityId target, EntityId attacker)
    {
        ReadOnlySpan<HeldClaim> coming = world.GetClaims(target, _coming);
        if (coming.IsEmpty)
        {
            return 0;
        }
        ReadOnlySpan<double> weights = world.GetClaimValues(target, _coming);
        float own = DistanceTo(attacker);
        double sum = 0;
        for (int index = 0; index < coming.Length; index++)
        {
            EntityId other = coming[index].Owner;
            float distance = DistanceTo(other);
            if (other != attacker && (distance < own || (distance == own && other.Serial < attacker.Serial)))
            {
                sum += weights[index];
            }
        }
        return sum;

        float DistanceTo(EntityId who) => GroundRunner.LengthAlongGround(world.GetPlace(target).Position - world.GetPlace(who).Position);
    }

    /// <summary>Finds the approach that somebody is on, such as for a view of why they do not strike. One that sleeps, such as during a stun, counts if no other is
    /// awake.</summary>
    public static bool TryGetApproach(WorldView world, EntityId actor, out CurrentApproach approach)
    {
        ArgumentNullException.ThrowIfNull(world);
        approach = default;
        using RentedList<EntityId> rules = new();
        world.FindRules(actor, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is Approach wanted && world.TryGetState(rule, out ApproachState state) && (approach.Rule == default || world.IsAwake(rule)))
            {
                approach = new(rule, wanted, state.Step, state.Place, state.IsInReach);
                if (world.IsAwake(rule))
                {
                    break;
                }
            }
        }
        return approach.Rule != default;
    }

    /// <summary>Whether an <see cref="Approach"/> that is in reach would still be if it looked now. It looks a few times in a second, so its <see cref="ReachChanged"/> can come a little late.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="approach">The use of the rule, which exists.</param>
    public static bool IsStillInReach(WorldView world, EntityId approach)
    {
        ArgumentNullException.ThrowIfNull(world);
        return ApproachRule.IsInReachNow(world, approach);
    }

    /// <summary>What <see cref="OrderOptions.GetSpeed"/> says, if the game gave it.</summary>
    public Func<WorldView, EntityId, float>? GetSpeed { get; }
}
