// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions.Incoming;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Formations;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Choices;

internal sealed class AvoidTelegraphsChoice : Choice<AvoidTelegraphs>
{
    // In metres. Nobody goes farther to get out of a sign, which also bounds the search.
    private const float MostWay = 10;
    private const float RingStep = 0.5f;
    private const int Directions = 16;

    // In metres. A straight way that ends farther from a place does not lead there.
    private const float Reached = 0.1f;

    // In metres. Whoever stands farther from a place than this is not asked whether they walk there.
    private const float OthersWithin = 5;

    // In seconds. It takes a moment to turn and to set out.
    private const float SetsOut = 0.15f;

    public override ChoiceEvents WakesOn => ChoiceEvents.TelegraphAppeared;

    protected override Chosen Choose(in DecisionContext context, AvoidTelegraphs settings)
    {
        WorldView world = context.World;
        EntityId actor = context.Actor;
        NavigationPlace place = world.GetPlace(actor);
        using RentedList<AbilityTelegraphed> signs = new();
        FindSigns(context, place.Position, MostWay + settings.Margin, signs.List);
        if (signs.List.Count == 0)
        {
            return DecisionContext.No("no sign of an enemy is near");
        }
        float given = SpeedOf(context, settings);
        float speed = world.GetMoveSpeed(new MoveSpeed(actor, context.Rule, given));
        Way way = new(world, actor, place.Position, speed);
        MoveTo? present = speed > 0 ? context.Present as MoveTo : null;
        if (present is not null && !way.EndsBadly(signs.List, present.Walk.Goals[0].Position, SetsOut, settings.Margin))
        {
            return DecisionContext.Order(present);
        }
        if (!IsInOne(world, actor, place.Position, signs.List))
        {
            // Their own way would lead them into one, so they stop.
            return present is null ? DecisionContext.No("they are in no sign") : DecisionContext.Order(WalkTo(place, given), isRenewed: true);
        }
        return speed > 0 && TryFindWayOut(context, signs.List, way, settings.Margin, out NavigationPlace found)
            ? DecisionContext.Order(WalkTo(found, given), isRenewed: true)
            : DecisionContext.No("they cannot get out in time");
    }

    protected override string? FindObjection(in DecisionContext context, AvoidTelegraphs settings, RuleParameters order) =>
        settings.Waits && LeadsIntoOne(context, settings, order) ? "they wait beside a sign" : null;

    // Whether an order would have somebody walk to where a sign ends upon them. Whoever is in one already is not held back.
    private static bool LeadsIntoOne(in DecisionContext context, AvoidTelegraphs settings, RuleParameters order)
    {
        WorldView world = context.World;
        EntityId actor = context.Actor;
        if (order is not (MoveTo or KeepPlace or UseAbility { Ability.Definition.IsImmediate: false }))
        {
            return false;
        }
        Vector3 place = world.GetPlace(actor).Position;
        if (FindGoal(context, order, place) is not { } goal)
        {
            return false;
        }
        using RentedList<AbilityTelegraphed> signs = new();
        FindSigns(context, place, Math.Max(MostWay, Vector3.Distance(place, goal)) + settings.Margin, signs.List);
        if (signs.List.Count == 0 || IsInOne(world, actor, place, signs.List))
        {
            return false;
        }
        float speed = world.GetMoveSpeed(new MoveSpeed(actor, context.Rule, SpeedOf(context, settings)));
        return speed > 0 && new Way(world, actor, place, speed).EndsBadly(signs.List, goal, setsOut: 0, settings.Margin);
    }

    // Where the order has them walk, or null if they stay.
    private static Vector3? FindGoal(in DecisionContext context, RuleParameters order, Vector3 place)
    {
        WorldView world = context.World;
        switch (order)
        {
            case MoveTo to:
                return to.Walk.Goals[0].Position;
            case UseAbility use:
                TargetShape target = default;
                if (use.Target.Point is { } point)
                {
                    target = new(default, point.Position);
                }
                else if (use.Target.Who == default || !world.TryGetTarget(use.Target.Who, out target))
                {
                    return null;
                }
                world.TryGetBody(context.Actor, out CylinderShape body);
                float left = target.GetDistanceAlongGround(place, body.Radius) - (context.Options.Abilities?.GetRange(world, context.Actor, use.Ability.Definition, use.Target) ?? float.PositiveInfinity);
                Vector3 way = (target.GetClosestPoint(place) - place) with { Y = 0 };
                return left > 0 && way.Length() is > 0 and var length ? place + (way * Math.Min(1, left / length)) : null;
            case KeepPlace when world.TryGetFormationPlace(context.Actor, out NavigationPlace own):
                return own.Position;
            default:
                return context.TryGetAnchor(out _, out NavigationPlace anchor) ? anchor.Position : null;
        }
    }

    private static void FindSigns(in DecisionContext context, Vector3 place, float within, List<AbilityTelegraphed> signs)
    {
        Abilities.FindTelegraphs(context.World, place, within + context.World.GetReachOf(context.Actor), signs);
        int kept = 0;
        for (int index = 0; index < signs.Count; index++)
        {
            if (IncomingImpacts.IsOfEnemy(context.Options, context.World, signs[index], context.Actor))
            {
                signs[kept++] = signs[index];
            }
        }
        signs.RemoveRange(kept, signs.Count - kept);
    }

    private static bool IsInOne(WorldView world, EntityId actor, Vector3 place, List<AbilityTelegraphed> signs)
    {
        foreach (AbilityTelegraphed sign in signs)
        {
            if (world.GetDistanceToVolume(sign.Sign, actor, place) <= 0)
            {
                return true;
            }
        }
        return false;
    }

    // The nearest ring with a free place wins, and in it the place nearest to whom they fight, or else to where they belong.
    private static bool TryFindWayOut(in DecisionContext context, List<AbilityTelegraphed> signs, in Way way, float margin, out NavigationPlace found)
    {
        WorldView world = context.World;
        EntityId actor = context.Actor;
        Vector3? toward = context.Target != default && world.TryGetPlace(context.Target, out NavigationPlace target) ? target.Position
            : context.TryGetAnchor(out _, out NavigationPlace anchor) ? anchor.Position
            : null;
        float last = 0;
        foreach (AbilityTelegraphed sign in signs)
        {
            last = Math.Max(last, sign.Seconds);
        }
        float most = Math.Min(MostWay, way.Speed * last);
        found = default;
        // One bit for each direction in which something is in the way, and so of all that is behind it.
        uint blocked = 0;
        for (int ring = 1; ring * RingStep <= most; ring++)
        {
            float nearest = float.PositiveInfinity;
            for (int step = 0; step < Directions; step++)
            {
                if ((blocked >> step & 1) != 0)
                {
                    continue;
                }
                float angle = MathF.Tau * (float)(step + context.Draw) / Directions;
                Vector3 there = way.From + (new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * (ring * RingStep));
                float distance = toward is { } end ? Vector3.Distance(there, end) : 0;
                if (distance >= nearest || way.EndsBadly(signs, there, SetsOut, margin))
                {
                    continue;
                }
                NavigationPlace reached = world.MoveAlong(actor, there);
                if (((reached.Position - there) with { Y = 0 }).Length() > Reached)
                {
                    blocked |= 1u << step;
                }
                else if (FleeChoice.IsFree(world, actor, reached, OthersWithin))
                {
                    (nearest, found) = (distance, reached);
                }
            }
            if (!float.IsPositiveInfinity(nearest))
            {
                return true;
            }
        }
        return false;
    }

    private static float SpeedOf(in DecisionContext context, AvoidTelegraphs settings) =>
        settings.Speed ?? context.Options.Orders.GetSpeed?.Invoke(context.World, context.Actor) ?? context.Options.Abilities?.GetSpeed(context.World, context.Actor) ?? throw NoSpeed();

    // Text only for the exception that it throws.
    [IgnoreAllocation]
    private static InvalidOperationException NoSpeed() => new("'ai:avoid-telegraphs' needs a 'speed', since the game gives none in OrderOptions.GetSpeed and has no abilities.");

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static MoveTo WalkTo(NavigationPlace goal, float speed) => new(new Walk(goal, speed));

    /// <summary>Somebody who sets out now, straight ahead.</summary>
    private readonly record struct Way(WorldView World, EntityId Actor, Vector3 From, float Speed)
    {
        /// <summary>Whether a sign ends while they are in it, on the way or at the goal.</summary>
        public bool EndsBadly(List<AbilityTelegraphed> signs, Vector3 goal, float setsOut, float margin)
        {
            float length = Vector3.Distance(From, goal);
            foreach (AbilityTelegraphed sign in signs)
            {
                float gone = Speed * Math.Max(0, sign.Seconds - setsOut);
                bool hasArrived = gone >= length;
                Vector3 there = hasArrived ? goal : Vector3.Lerp(From, goal, gone / length);
                if (World.GetDistanceToVolume(sign.Sign, Actor, there) <= (hasArrived ? margin : 0))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
