// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>A prop of a scene as it is now: on its way, or where the last one has ended.</summary>
/// <param name="Id">The prop.</param>
/// <param name="What">From what it is made.</param>
/// <param name="Way">Another one for each new way.</param>
/// <param name="Since">The tick in which it began.</param>
/// <param name="Seconds">How long it takes.</param>
/// <param name="Gravity">What bends it, in metres per second squared.</param>
public readonly record struct StagedPropInWorld(EntityId Id, DefinitionId What, EntityId Way, long Since, float Seconds, float Gravity)
{
    /// <summary>With what the place goes along from where it comes, or null if nothing moves it.</summary>
    public PlaceOnBody? From { get; init; }

    /// <summary>With what the place goes along to which it comes, or null if nothing moves it.</summary>
    public PlaceOnBody? To { get; init; }

    /// <summary>Where it comes from, in world coordinates, as the simulation has it, which knows no bones.</summary>
    public Vector3 Start { get; init; }

    /// <summary>Where it comes to, in the same way.</summary>
    public Vector3 End { get; init; }

    /// <summary>Whether it falls to the ground, where it lies.</summary>
    public bool Falls { get; init; }

    /// <summary>Its fall as a body over the last step, or null if it does not fall so. Where it is then is not on the way from <see cref="Start"/> to <see cref="End"/>, which are both where it is now.</summary>
    public PropTumble? Tumble { get; init; }

    /// <summary>Whether it points the way it flies, as what is shot does.</summary>
    public bool PointsAhead { get; init; }

    /// <summary>How it is turned at a point of the level, as it was when it arrived there. Null before, in a hand, and for what does not point ahead.</summary>
    public Quaternion? TurnThere { get; init; }

    /// <summary>For what somebody wears it stands, or null if it is a thing of its own.</summary>
    public StandsFor? StandsFor { get; init; }

    /// <summary>The marks of what it is made from, such as to find the bone in which a body holds that.</summary>
    public required IReadOnlyList<DefinitionId> Marks { get; init; }

    /// <summary>How large it was, as a share of its size.</summary>
    public float ScaleBefore { get; init; }

    /// <summary>How large it gets.</summary>
    public float ScaleAfter { get; init; }

    /// <summary>The tick in which that began.</summary>
    public long ScaleSince { get; init; }

    /// <summary>How long that takes.</summary>
    public float ScaleSeconds { get; init; }

    /// <summary>Where it is on its way between two places, such as those of two hands in the picture.</summary>
    /// <param name="start">From where.</param>
    /// <param name="end">To where.</param>
    /// <param name="seconds">After how many seconds.</param>
    public Vector3 GetPoint(Vector3 start, Vector3 end, float seconds) => StagedFlight.GetPoint(start, end, Seconds, Gravity, seconds);

    /// <summary>How it flies there, in metres per second.</summary>
    /// <inheritdoc cref="GetPoint" path="/param"/>
    public Vector3 GetVelocity(Vector3 start, Vector3 end, float seconds) => StagedFlight.GetVelocity(start, end, Seconds, Gravity, Math.Min(seconds, Seconds));

    /// <summary>How it is turned there, unless it <see cref="Falls"/> to the ground or falls as a body.</summary>
    /// <param name="start">From where.</param>
    /// <param name="end">To where.</param>
    /// <param name="seconds">After how many seconds.</param>
    /// <param name="before">How it was turned as this way began, or null if it was not there.</param>
    /// <param name="held">How whoever has it at the end is turned, or their bone. Null if nobody has it.</param>
    /// <param name="inHand">What <see cref="GetTurnInHand"/> gave as it arrived there, or null before.</param>
    public Quaternion GetTurn(Vector3 start, Vector3 end, float seconds, Quaternion? before, Quaternion? held, Quaternion? inHand) =>
        StagedFlight.GetTurn(new(start, end, Seconds, Gravity), PointsAhead, before, held, held is null ? TurnThere : inHand, seconds);

    /// <summary>How it is turned at the end of its way, as seen from the hand that has caught it. It keeps that. Null if it is turned as the hand.</summary>
    /// <param name="start">From where it came.</param>
    /// <param name="end">To where.</param>
    /// <param name="held">How the hand is turned.</param>
    public Quaternion? GetTurnInHand(Vector3 start, Vector3 end, Quaternion held) => StagedFlight.GetArrived(new(start, end, Seconds, Gravity), PointsAhead, held);

    /// <summary>How large it is.</summary>
    /// <param name="seconds">Seconds since <see cref="ScaleSince"/>.</param>
    public float GetScale(float seconds) => seconds < ScaleSeconds ? float.Lerp(ScaleBefore, ScaleAfter, seconds / ScaleSeconds) : ScaleAfter;
}

/// <summary>Where the origin of a prop was one step ago and is now, in world coordinates, while it falls as a body or lies.</summary>
/// <param name="PositionBefore">Where it was.</param>
/// <param name="OrientationBefore">How it was turned.</param>
/// <param name="Position">Where it is.</param>
/// <param name="Orientation">How it is turned.</param>
public readonly record struct PropTumble(Vector3 PositionBefore, Quaternion OrientationBefore, Vector3 Position, Quaternion Orientation);

/// <summary>The props of scenes: things without a body that hang on somebody or fly from one to another, only for show.</summary>
public sealed class StagedProps
{
    private readonly EntityDefinitions _entities;
    private readonly AttachmentPoints _points;

    internal StagedProps(EntityDefinitions entities, AttachmentPoints points) => (_entities, _points) = (entities, points);

    /// <summary>Whether something made from a definition can be a prop: it has no body and no volume. Of an item or a shot only the look counts.</summary>
    /// <param name="what">The definition.</param>
    public static bool CanBeProp(EntityDefinition what)
    {
        ArgumentNullException.ThrowIfNull(what);
        return what is { Body: null, Volume: null, IsGroup: false };
    }

    /// <summary>Whether an item that somebody wears is shown as a prop of a scene now, so that their body is shown without it.</summary>
    [NoAllocation]
    public static bool IsShownApart(WorldView world, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryFindRule<ShownApart>(item, out _, out _);
    }

    /// <summary>Finds all props that are anywhere now.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void Find(WorldView world, List<StagedPropInWorld> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> rules = new();
        world.FindRules(world.Entity, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is not StagedProp prop || !world.TryGetState(rule, out StagedPropState state) || world.IsAway(prop.Prop)
                || !TryFindWay(world, prop, state, out StagedFall way))
            {
                continue;
            }
            if (FindWhat(world, prop.Prop) is not { } what)
            {
                continue;
            }
            (float before, float after, long since, float seconds) = FindScale(world, prop.Prop, rules.List);
            found.Add(new(prop.Prop, what.Id, rule, state.Since, way.Seconds, way.Gravity)
            {
                From = state.Falls is null && state.Tumble is null ? prop.From ?? prop.To : null,
                To = state.Falls is null && state.Tumble is null ? prop.To : null,
                Start = way.From,
                End = way.To,
                Falls = way.IsToGround,
                Tumble = state.Tumble?.Seen,
                PointsAhead = what.Projectile is not null,
                TurnThere = prop.To?.Point is null ? null : state.Arrived,
                StandsFor = world.FindParameters<StandsFor>(prop.Prop),
                Marks = what.Marks,
                ScaleBefore = before,
                ScaleAfter = after,
                ScaleSince = since,
                ScaleSeconds = seconds,
            });
        }
    }

    /// <summary>Where a body or a bone of it is as the simulation has it: the middle of the body, so far from that as the <see cref="BodyAnchor.Offset"/> says, the <see cref="EntityDefinition.AttachmentPoints">attachment point</see> with the name of the bone,
    /// or else a little below the eyes. Null if they are away or nowhere. An end that is a point is there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="at">Who, and which bone.</param>
    public Vector3? FindPosition(WorldView world, BodyAnchor at)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (at.Point is { } fixedPoint)
        {
            return fixedPoint;
        }
        if (!world.Exists(at.Of) || world.IsAway(at.Of))
        {
            return null;
        }
        if (!world.TryGetPlace(at.Of, out _) || !world.TryGetAim(at.Of, out TargetShape shape))
        {
            return world.TryGetPosition(at.Of, out Vector3 position) ? position : null;
        }
        return at.Offset is { } offset ? shape.Middle + offset.Turn(DirectionOf(world.GetFacing(at.Of)))
            : at.Bone is not { } bone ? shape.Middle
            : _points.Find(world, at.Of, bone) is { } point ? world.GetPlace(at.Of).Position + point.Offset.Turn(DirectionOf(world.GetFacing(at.Of)))
            : AttachmentPoints.GetShoulders(world, at.Of);
    }

    /// <summary>Where a prop is, or comes to if it is on its way. What fell lies at a point. Null if it is nowhere, or if its wearer has it or gets it back.</summary>
    /// <param name="world">The world.</param>
    /// <param name="prop">The prop.</param>
    public static PlaceOnBody? FindGoal(WorldView world, EntityId prop)
    {
        ArgumentNullException.ThrowIfNull(world);
        EntityId rule = FindWayOf(world, prop);
        return rule == default || world.GetParameters(rule) is not StagedProp { GoesBack: false } way || !world.TryGetState(rule, out StagedPropState state) ? null
            : state.Tumble is { Seen.Position: var at } ? new() { Point = at }
            : state.Falls is { } falls ? new() { Point = falls.To }
            : way.To;
    }

    internal bool TryFindPosition(WorldView world, PlaceOnBody place, out Vector3 position) => place.TryFind(anchor => FindPosition(world, anchor), out position);

    /// <summary>The way that a prop takes, whose ends go along with whoever they are on. False if it is nowhere.</summary>
    internal bool TryFindWay(WorldView world, StagedProp prop, in StagedPropState state, out StagedFall way)
    {
        way = state.Falls ?? default;
        if (state.Tumble is { Seen.Position: var at })
        {
            way = new(at, at, 0, 0);
            return true;
        }
        if (state.Falls is not null)
        {
            return true;
        }
        if (prop.To is not { } to || !TryFindPosition(world, to, out Vector3 end))
        {
            return false;
        }
        Vector3 start = end;
        float seconds = prop.From is { } from && TryFindPosition(world, from, out start) ? prop.Seconds : 0;
        if (prop.Blow is { } blow && to.First.Bone is null && StagedAim.TryFind(world, blow, start, 0, out Vector3 struck))
        {
            end = struck;
        }
        way = new(seconds > 0 ? start : end, end, seconds, prop.Gravity);
        return true;
    }

    /// <summary>Where a prop is now, from where it can go on: with whom it goes along, or the point at which it is on its way or lies. Null if it is nowhere.</summary>
    internal PlaceOnBody? FindPlace(WorldView world, EntityId prop)
    {
        EntityId rule = FindWayOf(world, prop);
        if (rule == default && world.FindParameters<StandsFor>(prop) is { } stands && FindApart(world, stands, prop) == default)
        {
            return PlaceOf(stands);
        }
        if (rule == default || !world.TryGetState(rule, out StagedPropState state) || !TryFindWay(world, (StagedProp)world.GetParameters(rule), state, out StagedFall way))
        {
            return null;
        }
        float seconds = (world.Tick - state.Since) / (float)world.TicksPerSecond;
        return state.Falls is null && state.Tumble is null && seconds >= way.Seconds ? ((StagedProp)world.GetParameters(rule)).To
            : new() { Point = StagedFlight.GetPoint(way.From, way.To, way.Seconds, way.Gravity, seconds) };
    }

    /// <summary>From what a prop is made, or what it stands for. Null if that is gone.</summary>
    /// <param name="world">The world.</param>
    /// <param name="prop">The prop.</param>
    /// <param name="alsoInHand">Whether what its wearer still has counts too, such as in the moment in which they let it go.</param>
    internal EntityDefinition? FindWhat(WorldView world, EntityId prop, bool alsoInHand = false)
    {
        EntityId look = world.FindParameters<StandsFor>(prop) is not { } stands ? prop : alsoInHand ? FindWorn(world, stands) : FindApart(world, stands, prop);
        return look != default && _entities.TryGet(world, look, out EntityDefinition? what) ? what : null;
    }

    /// <summary>How a prop is turned now, as the simulation has it: a bone is turned as its body faces, and what lies after a fall that is none of a body as before that. Null if it is nowhere.</summary>
    internal Quaternion? FindTurn(WorldView world, EntityId prop)
    {
        EntityId rule = FindWayOf(world, prop);
        if (rule == default && world.FindParameters<StandsFor>(prop) is { } stands && FindApart(world, stands, prop) == default)
        {
            return FindHeld(world, PlaceOf(stands));
        }
        if (rule == default || !world.TryGetState(rule, out StagedPropState state) || world.GetParameters(rule) is not StagedProp asked || !TryFindWay(world, asked, state, out StagedFall way))
        {
            return null;
        }
        return state.Tumble is { } tumble ? tumble.Seen.Orientation
            : StagedFlight.GetTurn(
                way, !way.IsToGround && PointsAhead(world, prop), state.Turn, state.Falls is null ? FindHeld(world, asked.To) : null, state.Arrived, (world.Tick - state.Since) / (float)world.TicksPerSecond);
    }

    /// <summary>What <see cref="StagedFlight.GetArrived"/> gives for a prop that is at the end of its way.</summary>
    internal Quaternion? FindArrived(WorldView world, StagedProp prop, in StagedFall way) => StagedFlight.GetArrived(way, PointsAhead(world, prop.Prop), FindHeld(world, prop.To));

    private bool PointsAhead(WorldView world, EntityId prop) => FindWhat(world, prop)?.Projectile is not null;

    // Null at a point, where nobody has it.
    private static Quaternion? FindHeld(WorldView world, PlaceOnBody? place) => place is not { Point: null, First.Of: var who } ? null
        : world.Exists(who) && world.TryGetPlace(who, out _) ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, world.GetFacing(who)) : Quaternion.Identity;

    /// <summary>Where somebody has what a prop stands for: at the attachment point with the name of the slot, or at the bone in which their model holds it.</summary>
    internal static PlaceOnBody PlaceOf(StandsFor stands) => new() { First = new(stands.Wearer, stands.Slot) };

    /// <summary>What somebody has in use in the slot for which a prop stands, or the default if that is empty.</summary>
    internal static EntityId FindWorn(WorldView world, StandsFor stands) =>
        world.Exists(stands.Wearer) && world.TryFindSlots(stands.Wearer, [stands.Slot], out SlotSet slot)
            ? FindWorn(world, stands.Wearer, item => world.GetSlots(item).Overlaps(slot) && world.TryGetWearer(item, out EntityId wearer) && wearer == stands.Wearer) : default;

    /// <summary>What a prop is shown for in place of its wearer, or the default if they have it.</summary>
    internal static EntityId FindApart(WorldView world, StandsFor stands, EntityId prop) =>
        world.Exists(stands.Wearer) ? FindWorn(world, stands.Wearer, item => world.FindParameters<ShownApart>(item)?.Prop == prop) : default;

    private static EntityId FindWorn(WorldView world, EntityId wearer, Predicate<EntityId> isIt)
    {
        using RentedList<EntityId> worn = new();
        world.FindWorn(wearer, worn.List);
        return worn.List.Find(isIt);
    }

    /// <summary>How large a prop is now, as a share of its size.</summary>
    /// <param name="world">The world.</param>
    /// <param name="prop">The prop.</param>
    public static float GetScale(WorldView world, EntityId prop)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> rules = new();
        world.FindRules(world.Entity, rules.List);
        (float before, float after, long since, float seconds) = FindScale(world, prop, rules.List);
        float there = (world.Tick - since) / (float)world.TicksPerSecond;
        return there < seconds ? float.Lerp(before, after, there / seconds) : after;
    }

    /// <summary>The rule that says where a prop is, or the default if it is nowhere yet.</summary>
    internal static EntityId FindWayOf(WorldView world, EntityId prop) => FindRule<StagedProp>(world, one => one.Prop == prop);

    internal static EntityId FindScaleOf(WorldView world, EntityId prop) => FindRule<StagedPropScale>(world, one => one.Prop == prop);

    /// <summary>Whether something is a prop: it is there for a scene, and has no body.</summary>
    internal static bool IsProp(WorldView world, EntityId who) =>
        world.IsTransient(who) && !world.TryGetBody(who, out _) && !world.IsVolume(who) && !world.IsItem(who) && !world.TryGetProjectile(who, out _);

    private static Vector3 DirectionOf(float facing) => new(MathF.Sin(facing), 0, MathF.Cos(facing));

    private static EntityId FindRule<T>(WorldView world, Func<T, bool> isIt)
        where T : RuleParameters
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(world.Entity, rules.List);
        // The last, since the one before it ends only behind it.
        return rules.List.FindLast(rule => world.GetParameters(rule) is T one && isIt(one));
    }

    private static (float Before, float After, long Since, float Seconds) FindScale(WorldView world, EntityId prop, List<EntityId> rules)
    {
        foreach (EntityId rule in rules)
        {
            if (world.GetParameters(rule) is StagedPropScale scale && scale.Prop == prop && world.TryGetState(rule, out StagedPropScaleState state))
            {
                return (scale.From, scale.To, state.Since, scale.Seconds);
            }
        }
        return (1, 1, 0, 0);
    }
}
