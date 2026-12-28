// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Where an actor belongs who guards nobody and follows no leader. Content calls it <c>ai:home</c>.</summary>
/// <param name="Place">The place, or null for where the actor first stands.</param>
public sealed record Home(NavigationPlace? Place = null) : RuleParameters
{
    /// <summary>When another place becomes their home.</summary>
    public HomeMoves Moves { get; init; }

    /// <summary>Whether it counts before the leader of their group, such as for somebody who is to hold a spot.</summary>
    public bool BeforeLeader { get; init; }
}

/// <summary>When the <see cref="Home"/> of an actor moves.</summary>
public enum HomeMoves
{
    /// <summary>Never, as for a post.</summary>
    Never,

    /// <summary>To where they stand when an enemy in sight strikes at them while they are in no fight.</summary>
    Fight,

    /// <summary>To where they stand when an order ends that their brain has not given, and to where they are put.</summary>
    /// <remarks>Each of them looks in every step whether such an order is under way, which is meant for a few companions and not for hundreds.</remarks>
    Order,
}

/// <param name="Place">Where the home is, or null as long as that is what the parameters say.</param>
/// <param name="FollowsOrder">Whether an order of others was under way, so that the home is where they stand until it moves there.</param>
internal readonly record struct HomeState(KeptPlace? Place, bool FollowsOrder = false);

internal enum HomeTimer
{
    /// <summary>Whether an order of others is under way is looked at again.</summary>
    Look,
}

internal sealed class HomeRule(BrainOptions options, Brains brains) : Rule<Home, HomeState>, IReactTo<Attached>, IReactTo<BodyPut>, IReactTo<Attacked>, IReactTo<RideBegan>, IReactTo<RideEnded>, IReactToTimer<HomeTimer>
{
    internal static readonly StackId Stack = new("ai:home");

    private readonly BrainOptions _options = options;
    private readonly Brains _brains = brains;

    protected override StackId? GetStack(Home parameters) => Stack;

    protected override bool IsLasting(Home parameters) => true;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Home> arriving) => StackAnswer.Replace;

    /// <summary>Where the home of a use of the rule is now, if it has a place yet.</summary>
    internal static NavigationPlace? PlaceOf(WorldView world, EntityId actor, EntityId rule, Home home) =>
        !world.TryGetState(rule, out HomeState state) ? home.Place
            : state.FollowsOrder && world.TryGetPlaceOnGround(actor, out NavigationPlace own) ? own
            : state.Place is { } kept ? InWorld(world, actor, kept)
            : home.Place;

    // Another world knows nothing of the platform.
    protected override HomeState GetLasting(WorldView world, EntityId rule, in HomeState state) =>
        state.Place is { } kept && kept.Platform != default
            ? state with { Place = InWorld(world, world.GetOwner(rule), kept) is { } place ? new(place) : null }
            : state;

    public void React(RuleContext rule, in Attached happened)
    {
        if (Parameters(rule).Place is null)
        {
            Settle(rule);
        }
        if (Parameters(rule).Moves == HomeMoves.Order)
        {
            rule.StartTimer(HomeTimer.Look, 1f / rule.World.TicksPerSecond, repeat: true);
        }
    }

    public void ReactToTimer(RuleContext rule, HomeTimer timer, int times)
    {
        HomeState state = State(rule);
        bool isUnderWay = _brains.HasOrderOfOthers(rule.World, rule.Owner);
        if (isUnderWay && !state.FollowsOrder)
        {
            SetState(rule, state with { FollowsOrder = true });
        }
        else if (!isUnderWay && state.FollowsOrder)
        {
            Settle(rule);
        }
    }

    // It goes along only if it is on the deck.
    public void React(RuleContext rule, in RideBegan happened)
    {
        HomeState state = State(rule);
        if (state.Place?.Platform != happened.Platform
            && (state.Place is { } present ? InWorld(rule.World, rule.Owner, present) : Parameters(rule).Place) is { } home
            && happened.TryKeep(rule.World, home, out KeptPlace kept))
        {
            SetState(rule, state with { Place = kept });
        }
    }

    // Whoever has left the deck on the way still belongs there.
    public void React(RuleContext rule, in RideEnded happened)
    {
        if (State(rule).Place is not { } kept || kept.Platform != happened.Platform)
        {
            return;
        }
        if (!rule.World.TryGetKeptPlace(kept, out NavigationPlace place))
        {
            Settle(rule);
        }
        else if (happened.HasArrived)
        {
            SetState(rule, State(rule) with { Place = new(place) });
        }
    }

    // Whoever stood nowhere until now is at home where they are put first, and so is whoever had their home on a platform that is gone.
    public void React(RuleContext rule, in BodyPut happened)
    {
        if (Parameters(rule).Moves == HomeMoves.Order || (State(rule).Place is { } kept ? !rule.World.TryGetKeptPlace(kept, out _) : Parameters(rule).Place is null))
        {
            Settle(rule);
        }
    }

    // Somebody hidden does not move it, or one could be drawn away from it shot by shot.
    public void React(RuleContext rule, in Attacked happened)
    {
        WorldView world = rule.World;
        EntityId source = happened.Outcome.Context.Source;
        if (Parameters(rule).Moves == HomeMoves.Fight && world.Exists(source) && world.TryGetPlace(source, out _) && _options.IsHostile(world, rule.Owner, source)
            && !_brains.IsInFight(world, rule.Owner) && world.IsClear(rule.Owner, source, SolidFor.Sight))
        {
            Settle(rule);
        }
    }

    private static void Settle(RuleContext rule)
    {
        if (rule.World.TryGetPlaceOnGround(rule.Owner, out NavigationPlace place))
        {
            SetState(rule, new HomeState(new KeptPlace(place)));
        }
    }

    // Where they stand if the platform is gone.
    private static NavigationPlace? InWorld(WorldView world, EntityId actor, in KeptPlace kept) =>
        world.TryGetKeptPlace(kept, out NavigationPlace place) || world.TryGetPlaceOnGround(actor, out place) ? place : null;
}
