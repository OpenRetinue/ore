// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>Where a prop of a scene is. It is a rule of the world, bound to the prop, and the next one takes its place.</summary>
/// <param name="Prop">The prop.</param>
internal sealed record StagedProp(EntityId Prop) : RuleParameters, IOnlyInPlay
{
    public const float UsualTurnRate = 2;

    /// <summary>From where it comes, or null for nowhere, so that it is there at once.</summary>
    public PlaceOnBody? From { get; init; }

    /// <summary>Where it goes and stays, or null to fall to the ground.</summary>
    public PlaceOnBody? To { get; init; }

    /// <summary>How long it is on its way.</summary>
    public float Seconds { get; init; }

    /// <summary>What bends its way, in metres per second squared.</summary>
    public float Gravity { get; init; }

    /// <summary>How fast it falls at first, in metres per second.</summary>
    public float Speed { get; init; }

    /// <summary>How fast it turns end over end as it is let go, in radians per second.</summary>
    public float TurnRate { get; init; } = UsualTurnRate;

    /// <summary>How it was turned before, as the simulation has it, which knows no bones. Null if it was nowhere.</summary>
    public Quaternion? Turn { get; init; }

    /// <summary>Whether it is back where its wearer has it once it arrives, so that it is no longer seen as a prop.</summary>
    public bool GoesBack { get; init; }

    /// <summary>What it does to whoever it comes to, or null for nothing.</summary>
    public StagedBlow? Blow { get; init; }

    /// <summary>Whose blow that is.</summary>
    public EntityId Source { get; init; }
}

/// <summary>Since when a prop is on its way.</summary>
/// <param name="Since">The tick.</param>
/// <param name="Falls">How it goes on once it has met somebody or was let go, or null before.</param>
/// <param name="Tumble">Its fall as a body, or null if it does not fall so.</param>
/// <param name="Turn">How it was turned then, or null if it was nowhere.</param>
/// <param name="Arrived">What <see cref="StagedFlight.GetArrived"/> gave as it arrived, or null before.</param>
internal readonly record struct StagedPropState(long Since, StagedFall? Falls, StagedTumble? Tumble = null, Quaternion? Turn = null, Quaternion? Arrived = null);

internal enum StagedPropTimer
{
    Arrives,
    Gone,
    Falls,
}

internal sealed class StagedPropRule(StagedProps props, StagedBlows blows, StagedTumbles tumbles) : Rule<StagedProp, StagedPropState>, IReactTo<Attached>, IReactToTimer<StagedPropTimer>
{
    public const string Name = "abilities:staged-prop";

    private readonly StagedProps _props = props;
    private readonly StagedBlows _blows = blows;
    private readonly StagedTumbles _tumbles = tumbles;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(StagedProp parameters) => Lifetime.UntilRemoved;

    // This and the next once for each way of a prop.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        StagedProp prop = Parameters(rule);
        if (rule.World.FindParameters<StandsFor>(prop.Prop) is { } stands)
        {
            if (prop.GoesBack && prop.Seconds <= 0)
            {
                PutBack(rule, stands, prop.Prop);
                return;
            }
            if (StagedProps.FindApart(rule.World, stands, prop.Prop) == default && StagedProps.FindWorn(rule.World, stands) is var item && item != default)
            {
                rule.Attach(new Attach(item, new ShownApart(prop.Prop)) { Lasts = Lasts.ByItself, BoundTo = [prop.Prop] }, out _);
            }
        }
        if (prop is { To: null, From: { } let } && _props.TryFindPosition(rule.World, let, out Vector3 at) && _tumbles.TryBegin(rule.World, prop, at, prop.Turn ?? Quaternion.Identity, new(0, -prop.Speed, 0), out StagedTumble tumble))
        {
            Tumble(rule, tumble);
            return;
        }
        StagedFall? falls = prop is { To: null, From: { } held } && _props.TryFindPosition(rule.World, held, out Vector3 from)
            ? StagedFlight.Drop(rule.World, held.Point is null ? held.First.Of : default, from, prop.Speed) : null;
        SetState(rule, new(rule.Tick, falls, Turn: prop.Turn));
        if (prop.To is not null && (prop.Seconds > 0 || prop.Blow is not null))
        {
            rule.StartTimer(StagedPropTimer.Arrives, prop.Seconds);
        }
    }

    [IgnoreAllocation]
    public void ReactToTimer(RuleContext rule, StagedPropTimer timer, int times)
    {
        if (timer == StagedPropTimer.Falls)
        {
            FallOn(rule);
            return;
        }
        StagedProp prop = Parameters(rule);
        WorldView world = rule.World;
        if (prop.GoesBack && world.FindParameters<StandsFor>(prop.Prop) is { } stands)
        {
            PutBack(rule, stands, prop.Prop);
            return;
        }
        if (timer == StagedPropTimer.Arrives && prop.Blow is null)
        {
            if (_props.TryFindWay(world, prop, State(rule), out StagedFall come))
            {
                SetState(rule, State(rule) with { Arrived = _props.FindArrived(world, prop, come) });
            }
            return;
        }
        if (timer == StagedPropTimer.Gone || !_props.TryFindWay(world, prop, State(rule), out StagedFall way))
        {
            rule.End();
            return;
        }
        StagedBlow blow = prop.Blow!;
        Quaternion turn = _props.FindTurn(world, prop.Prop) ?? Quaternion.Identity;
        bool met = _blows.Land(rule, prop.Source, blow, way.To, isShot: true);
        if (met && blow.Outcome == StagedOutcome.Hit)
        {
            rule.End();
            return;
        }
        Vector3 velocity = StagedFlight.GetVelocity(way.From, way.To, way.Seconds, way.Gravity, way.Seconds);
        if (met && blow.Outcome == StagedOutcome.Blocked)
        {
            StagedFall back = StagedFlight.BounceBack(world, blow.Target, way.To, velocity);
            if (_tumbles.TryBegin(world, prop, way.To, turn, StagedFlight.GetVelocity(back.From, back.To, back.Seconds, back.Gravity, 0), out StagedTumble tumble))
            {
                Tumble(rule, tumble);
                return;
            }
            SetState(rule, new(rule.Tick, back, Turn: turn));
            return;
        }
        (StagedFall past, bool isStopped) = StagedFlight.FlyOn(world, way.To, velocity, way.Gravity, StagedFlight.LongestSecondsPast);
        SetState(rule, new(rule.Tick, past, Turn: turn));
        if (!isStopped)
        {
            rule.StartTimer(StagedPropTimer.Gone, past.Seconds);
        }
    }

    private static void Tumble(RuleContext rule, in StagedTumble tumble)
    {
        SetState(rule, new(rule.Tick, null, tumble));
        rule.StartTimer(StagedPropTimer.Falls, 1f / rule.World.TicksPerSecond, repeat: true);
    }

    private void FallOn(RuleContext rule)
    {
        StagedPropState state = State(rule);
        if (!_tumbles.TryFallOn(rule, Parameters(rule).Prop, state, out StagedTumble tumble))
        {
            rule.End();
            return;
        }
        SetState(rule, state with { Tumble = tumble });
        if (tumble.Lies)
        {
            rule.StopTimer(StagedPropTimer.Falls);
        }
    }

    private static void PutBack(RuleContext rule, StandsFor stands, EntityId prop)
    {
        WorldView world = rule.World;
        if (StagedProps.FindApart(world, stands, prop) is var item && item != default && world.TryFindRule<ShownApart>(item, out EntityId apart, out _))
        {
            rule.End(apart);
        }
        if (StagedProps.FindScaleOf(world, prop) is var scale && scale != default)
        {
            rule.End(scale);
        }
        rule.End();
    }
}

/// <summary>How large a prop of a scene is seen. It is a rule of the world, bound to the prop, and the next one takes its place.</summary>
/// <param name="Prop">The prop.</param>
/// <param name="From">How large it was, as a share of its size.</param>
/// <param name="To">How large it gets.</param>
/// <param name="Seconds">How long that takes.</param>
internal sealed record StagedPropScale(EntityId Prop, float From, float To, float Seconds) : RuleParameters, IOnlyInPlay;

/// <param name="Since">The tick in which it began.</param>
internal readonly record struct StagedPropScaleState(long Since);

internal sealed class StagedPropScaleRule : Rule<StagedPropScale, StagedPropScaleState>, IReactTo<Attached>
{
    public const string Name = "abilities:staged-prop-scale";

    protected internal override Lifetime? GetLifetime(StagedPropScale parameters) => Lifetime.UntilRemoved;

    public void React(RuleContext rule, in Attached happened) => SetState(rule, new(rule.Tick));
}
