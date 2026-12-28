// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>An order to jump, which ends as finished with the landing, or once its <see cref="RecoverySeconds"/> are over. Whoever is in the air when it ends still lands. Content calls it <c>ore:jump-to</c>.</summary>
/// <remarks>
/// What refuses the <see cref="Movement.Jump"/> is asked as the order begins and again at the takeoff. A hold such as a stun during the wind-up lets it begin anew afterwards. A push does not stop the time, and
/// the order fails if it still lasts at the takeoff. Another order in the wind-up ends it, and nobody jumps. One in the recovery takes its place at once, but the next ability waits, as after an ability.
/// </remarks>
/// <param name="Jump">The jump.</param>
public sealed record JumpTo(Jump Jump) : RuleParameters
{
    /// <summary>How long they stand before the takeoff, in seconds. They turn to the landing meanwhile, or to <see cref="Movement.Jump.Facing"/>, and take off on time also if they have not turned all the way.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is negative or not finite.</exception>
    public float WindUpSeconds
    {
        get;
        init => field = CheckSeconds(value);
    }

    /// <summary>How long they stand after the landing, in seconds.</summary>
    /// <inheritdoc cref="WindUpSeconds" path="/exception"/>
    public float RecoverySeconds
    {
        get;
        init => (field, Recovery) = (CheckSeconds(value), value > 0 ? new JumpRecovery(value) : null);
    }

    // Made with the order, so that the landing makes nothing.
    [JsonIgnore]
    internal JumpRecovery? Recovery { get; private init; }

    private static float CheckSeconds(float seconds) => seconds >= 0 && float.IsFinite(seconds) ? seconds
        : throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Whoever jumps stands for 0 seconds or more.");
}

internal enum JumpToTimer
{
    TakesOff,
    Recovers,
}

internal sealed class JumpToRule(StackId line) : Rule<JumpTo>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Landed>, IReactTo<StartedRuleEnded>, IReactToTimer<JumpToTimer>
{
    private static readonly Refusal CutShort = new("the jump was cut short") { Kind = new("ore:ended") };

    private readonly StackId _line = line;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(JumpTo parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(JumpTo parameters) => _line;

    public void React(RuleContext rule, in Attached happened) => Begin(rule);

    public void React(RuleContext rule, in Awoke happened)
    {
        if (rule.StopTimer(JumpToTimer.TakesOff))
        {
            Begin(rule);
        }
        else if (rule.StopTimer(JumpToTimer.Recovers))
        {
            rule.End();
        }
    }

    public void ReactToTimer(RuleContext rule, JumpToTimer timer, int times)
    {
        if (timer == JumpToTimer.TakesOff)
        {
            TakeOff(rule);
        }
        else
        {
            rule.End();
        }
    }

    // The jump itself can last longer, while it leads them out of others.
    public void React(RuleContext rule, in Landed happened)
    {
        if (Parameters(rule).Recovery is { } recovery && rule.World.GetAttachedBy(happened.Jump) == rule.Id)
        {
            rule.StartTimer(JumpToTimer.Recovers, recovery.Seconds);
            rule.Attach(new Attach(rule.Owner, recovery), out _).MayBeRefused();
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        // The turning can end before the jump does, and in the recovery its own timer ends the order.
        if (rule.World.GetSecondsOfTimer(rule.Id, JumpToTimer.TakesOff) is not null || rule.World.GetSecondsOfTimer(rule.Id, JumpToTimer.Recovers) is not null
            || (rule.World.TryFindRule(rule.Owner, out EntityId jump, out Jump? _) && rule.World.GetAttachedBy(jump) == rule.Id))
        {
            return;
        }
        if (happened.Reason == EndReason.Finished)
        {
            rule.End();
        }
        else
        {
            rule.Fail(happened.Why ?? CutShort);
        }
    }

    private static void Begin(RuleContext rule)
    {
        JumpTo order = Parameters(rule);
        if (order.WindUpSeconds == 0)
        {
            TakeOff(rule);
        }
        else if (rule.World.Check(new Attach(rule.Owner, order.Jump)) is { } refusal)
        {
            rule.Fail(refusal);
        }
        else
        {
            rule.StartTimer(JumpToTimer.TakesOff, order.WindUpSeconds);
            Face turn = rule.World.PerWorld<SharedParameters<TurnOfJump, Face>>().Get(new(order.Jump.To, order.Jump.Facing));
            rule.Attach(new Attach(rule.Owner, turn) { Lasts = Lasts.WhileAwake }, out _).MayBeRefused();
        }
    }

    private static void TakeOff(RuleContext rule)
    {
        rule.Attach(new Attach(rule.Owner, Parameters(rule).Jump), out _).IfRefused(static (rule, refusal) => rule.Fail(refusal));
        // After the jump has begun, since the end of the turning is told at once.
        EndTurn(rule);
    }

    // The flight turns them on by itself. After it the place would be under their feet.
    private static void EndTurn(RuleContext rule)
    {
        using RentedList<EntityId> attached = new();
        rule.World.FindRulesAttachedBy(rule.Id, attached.List);
        foreach (EntityId one in attached.List)
        {
            if (rule.World.GetParameters(one) is Face)
            {
                rule.End(one);
            }
        }
    }

    private readonly record struct TurnOfJump(NavigationPlace To, float? Facing) : IMakesParameters<Face>
    {
        // Above that of an ability, which goes on after the takeoff.
        public Face Make() => Facing is { } facing ? new(facing: facing) { Priority = 1 } : new(place: To) { Priority = 1 };
    }
}

/// <summary>Lets the next ability wait until whoever has jumped is done with it. A walk begins at once and leaves it as it is.</summary>
internal sealed record JumpRecovery(float Seconds) : RuleParameters, IOnlyInPlay;

internal sealed class JumpRecoveryRule(ActorOrders orders) : Rule<JumpRecovery>, IAction
{
    private readonly ActorOrders _orders = orders;

    protected internal override StackId? GetStack(JumpRecovery parameters) => _orders.Actions;

    protected internal override float GetDuration(JumpRecovery parameters) => parameters.Seconds;

    // Beside the recovery of an ability that has made them jump both run at once.
    protected internal override bool DurationCountsWhileAsleep(JumpRecovery parameters) => true;

    public bool EndsFor(PresentRule action, in Attach order) => false;
}
