// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Says what is likely to come of the orders in the line of somebody, such as for a plan that is made in a pause: where they stand, what is left, how long it takes and what would
/// be refused. It is a question: nothing changes, no random number is drawn, and no time passes.</summary>
/// <remarks>Harm, healing and items that are used up on the way do not count, and neither do others who are in the way. Two who pay from one purse of the group each count alone. For a
/// step that waits for an order of somebody else it works out their line too, up to that order. It belongs to a screen, and no save has it.</remarks>
/// <param name="world">The world, which is only read. Make another one for each world.</param>
/// <param name="orders">The orders of the game.</param>
public sealed class LinePreview(World world, ActorOrders orders)
{
    private const int MostWays = 64;
    private const Unforeseen Doubts = Unforeseen.AmountReturns | Unforeseen.CoolsDown | Unforeseen.WayMayOpen | Unforeseen.WaitsForOther;

    private readonly World _world = world ?? throw new ArgumentNullException(nameof(world));
    private readonly ActorOrders _orders = orders ?? throw new ArgumentNullException(nameof(orders));
    private readonly List<StepPreview> _steps = [];
    private readonly List<EntityId> _line = [];
    private readonly List<NavigationPlace> _corners = [];
    private readonly Dictionary<(EntityId Who, NavigationPlace From, Walk Walk), Way> _ways = [];
    private readonly List<EntityId> _awaited = [];
    private (EntityId Who, long Changes, long Tick, NavigationPlace Place, (long, long) Ground) _asked;
    private (long, long) _waysFor;
    private long _visited;

    private WorldView View => _world.View;

    /// <summary>How much ground the path searches of a call may look at, in the measure of <see cref="MovementOptions.PathNodesPerStep"/>. A search that has begun is finished, and the others
    /// wait for the next call.</summary>
    public int PathNodesPerCall { get; init; } = 3_500;

    /// <summary>Whether all ways are found. If not, call <see cref="Update"/> again, such as in the next frame.</summary>
    public bool IsComplete { get; private set; } = true;

    /// <summary>The orders of a player or the game in their sequence, those under way first. The list is the same one after each call.</summary>
    public IReadOnlyList<StepPreview> Steps => _steps;

    /// <summary>Works the preview out if something has changed since the last call or a way was still searched, so it can be called in each frame of a pause. While time passes something changes in
    /// each step, so a few times a second are enough then.</summary>
    /// <param name="who">Whose line.</param>
    /// <returns>Whether <see cref="Steps"/> were worked out anew.</returns>
    public bool Update(EntityId who)
    {
        NavigationPlace place = default;
        bool isThere = View.Exists(who) && !View.IsAway(who) && View.TryGetPlace(who, out place);
        (EntityId, long, long, NavigationPlace, (long, long)) asked = (who, View.CountChanges(), View.Tick, place, View.GetRevisionOfGround());
        if (asked == _asked && IsComplete)
        {
            return false;
        }
        _asked = asked;
        _steps.Clear();
        _visited = 0;
        IsComplete = true;
        if (isThere)
        {
            FindLine(View, who, _orders.Line, _line);
            Preview(who, View.GetPlaceOnGround(who));
        }
        return true;
    }

    /// <summary>Finds the orders of a player or the game, without those that a rule has given.</summary>
    internal static void FindLine(WorldView world, EntityId who, StackId stack, List<EntityId> line)
    {
        world.FindStack(who, stack, line);
        line.RemoveAll(order => world.GetAttachedBy(order) != default && world.GetParameters(order) is not IComesBetween { ComesBetween: true });
    }

    private void Preview(EntityId who, NavigationPlace start)
    {
        (long, long) waysFor = View.GetRevisionOfGround();
        if (waysFor != _waysFor || _ways.Count > MostWays)
        {
            _ways.Clear();
            _waysFor = waysFor;
        }
        Course course = new() { Place = start, Seconds = 0 };
        foreach (EntityId order in _line)
        {
            _steps.Add(PreviewStep(who, order, course));
        }
    }

    // How long a step waits for an order of somebody else, or null if that cannot be known.
    private double? FindWait(in AwaitedStep awaited, Course course, ref Unforeseen unforeseen, ref Refusal? refusal)
    {
        EntityId other = View.Exists(awaited.Order) ? View.GetOwner(awaited.Order) : default;
        if (other == default || _awaited.Contains(awaited.Order) || View.IsAway(other) || !View.TryGetPlace(other, out _))
        {
            return null;
        }
        _awaited.Add(awaited.Order);
        double? effectIn = null;
        List<EntityId> line = [];
        FindLine(View, other, _orders.Line, line);
        Course theirs = new() { Place = View.GetPlaceOnGround(other), Seconds = 0 };
        foreach (EntityId order in line)
        {
            StepPreview step = PreviewStep(other, order, theirs);
            unforeseen |= step.Unforeseen & Unforeseen.PathPending;
            if (step.Refusal is not null && (step.Unforeseen & Doubts) == 0)
            {
                refusal ??= awaited.Failed;
            }
            if (order == awaited.Order)
            {
                effectIn = step.EffectIn;
                break;
            }
        }
        _awaited.RemoveAt(_awaited.Count - 1);
        double? seconds = effectIn - course.Seconds;
        if (seconds > awaited.MostSeconds)
        {
            refusal ??= awaited.TooLong;
        }
        return seconds < 0 ? 0 : seconds;
    }

    private StepPreview PreviewStep(EntityId who, EntityId order, Course course)
    {
        bool isUnderWay = !View.IsWaitingStep(order);
        (StepOutline? told, Refusal? refusal) = View.AsIf(course.Given(who), (Order: order, IsUnderWay: isUnderWay), static (view, asked) =>
            (view.PreviewStep(asked.Order), asked.IsUnderWay ? null : view.CheckTurn(asked.Order)));
        StepOutline outline = told ?? new StepOutline { Unforeseen = Unforeseen.NotSaid };
        Unforeseen unforeseen = outline.Unforeseen | (course.Place is null ? course.WhyNowhere : Unforeseen.None);
        if (refusal is not null && LacksOnlyWhatReturns(who, order, outline, course))
        {
            unforeseen |= Unforeseen.AmountReturns;
        }
        if (outline.Walk is not null && outline.Target != default && outline.Target != who && View.Exists(outline.Target) && View.TryGetWalk(outline.Target, out _))
        {
            unforeseen |= Unforeseen.MovingTarget;
        }
        if (outline.Awaits is { } awaited)
        {
            outline = outline with { Seconds = FindWait(awaited, course, ref unforeseen, ref refusal) };
        }
        (NavigationPlace? to, double? walks, NavigationPlace[]? path) = FindEnd(who, order, isUnderWay, outline, course, ref unforeseen, ref refusal);
        double? begins = course.Seconds + walks;
        double ready = Math.Max(outline.ReadyIn, course.ReadyAt.GetValueOrDefault(outline.What));
        // A refusal for a cooldown that is over by then is a doubt, and so is a use that comes too early after the one of a step before it.
        if (!isUnderWay && ready > 0 && (refusal is null ? !(begins >= ready) : refusal.Kind == outline.RefusedUntilReady && !(begins < ready)))
        {
            unforeseen |= Unforeseen.CoolsDown;
        }
        double? seconds = (unforeseen & Unforeseen.Repeats) != 0 ? null : walks + outline.Seconds;
        StepPreview step = new(order, outline.What, outline.Target)
        {
            IsUnderWay = isUnderWay,
            From = course.Place,
            To = refusal is null ? to : course.Place,
            Path = path,
            BeginsIn = course.Seconds,
            Seconds = seconds,
            EffectIn = refusal is null ? begins + (outline.EffectAfter ?? outline.Seconds) : null,
            Costs = TakeCosts(outline, course, isPaid: refusal is null),
            Refusal = refusal,
            Unforeseen = unforeseen,
        };
        if (refusal is null)
        {
            course.MayHaveOpened |= outline.MayOpenAWay;
            if (outline.What != default && outline.Cooldown > 0 && begins is { } used)
            {
                course.ReadyAt[outline.What] = used + outline.Cooldown;
            }
            course.WhyNowhere = unforeseen & (Unforeseen.PathPending | Unforeseen.NotSaid);
            course.Place = to;
            course.Seconds += seconds;
        }
        return step;
    }

    // Asks once more with all that comes back by itself at its most. How much of it is back by then is not said. The rate counts without the pause after a fall, which ends.
    private bool LacksOnlyWhatReturns(EntityId who, EntityId order, in StepOutline outline, Course course)
    {
        AsIf given = course.Given(who);
        GivenAmount[] full = [.. outline.Costs.Where(cost => cost.Of != default && cost.Amount.Regaining is { } regaining && View.Get(regaining.Rate, new Regain(cost.Of, cost.Amount)) > 0)
            .Select(cost => new GivenAmount(cost.Of, cost.Amount, View.GetMaximum(cost.Of, cost.Amount)))];
        return full.Length > 0 && View.AsIf(given with { Amounts = [.. given.Amounts, .. full] }, order, static (view, order) => view.CheckTurn(order)) is null;
    }

    private (NavigationPlace? To, double? Seconds, NavigationPlace[]? Path) FindEnd(
        EntityId who, EntityId order, bool isUnderWay, in StepOutline outline, Course course, ref Unforeseen unforeseen, ref Refusal? refusal)
    {
        if ((outline.Unforeseen & Unforeseen.NotSaid) != 0)
        {
            return (null, null, null);
        }
        if (outline.Walk is not { } walk)
        {
            return (course.Place, 0, null);
        }
        if (course.Place is not { } from)
        {
            // Wherever they come from, a walk to one point ends there.
            return (walk is { Goals.Count: 1, Range: 0 } ? walk.Goals[0] : null, null, null);
        }
        if (walk.Goals.Any(goal => Vector3.Distance(goal.Position, from.Position) <= walk.Range))
        {
            return (from, 0, null);
        }
        Way way;
        if (isUnderWay && View.TryGetWalk(who, out CurrentWalk current) && FindRest(current.Walk, from) is { } rest)
        {
            way = rest;
        }
        else if (!TryFindWay(who, from, walk, out way))
        {
            IsComplete = false;
            unforeseen |= Unforeseen.PathPending;
            return (null, null, null);
        }
        if (way.Status is null or PathStatus.NotYet)
        {
            unforeseen |= Unforeseen.NotSaid;
            return (null, null, null);
        }
        if (way.Status != PathStatus.Found && outline.NearEnough > walk.Range)
        {
            StepOutline nearby = outline with { Walk = walk with { Range = outline.NearEnough } };
            return FindEnd(who, order, isUnderWay, nearby, course, ref unforeseen, ref refusal);
        }
        if (way.Status != PathStatus.Found)
        {
            refusal ??= isUnderWay ? null : WalkFailure.NoWay;
            unforeseen |= course.MayHaveOpened ? Unforeseen.WayMayOpen : isUnderWay ? Unforeseen.NotSaid : Unforeseen.None;
            return (null, null, null);
        }
        float speed = View.GetMoveSpeed(new MoveSpeed(who, order, walk.Speed));
        return (way.Path[^1], speed > 0 ? way.Length / speed : null, way.Path);
    }

    // The path that they are on, which needs no search.
    private Way? FindRest(EntityId walk, NavigationPlace from)
    {
        View.GetPathAhead(walk, _corners);
        if (_corners.Count == 0)
        {
            return null;
        }
        _corners.Insert(0, from);
        return Measure(PathStatus.Found);
    }

    private bool TryFindWay(EntityId who, NavigationPlace from, Walk walk, out Way way)
    {
        if (_ways.TryGetValue((who, from, walk), out way))
        {
            return true;
        }
        if (_visited >= PathNodesPerCall)
        {
            return false;
        }
        PathStatus? status = View.FindWay(who, from, walk, _corners, out long visited);
        _visited += Math.Max(1, visited);
        way = Measure(status);
        _ways.Add((who, from, walk), way);
        return true;
    }

    private Way Measure(PathStatus? status)
    {
        float length = 0;
        for (int index = 1; index < _corners.Count; index++)
        {
            length += Vector3.Distance(_corners[index - 1].Position, _corners[index].Position);
        }
        return new Way(status, length, [.. _corners]);
    }

    private StepCost[] TakeCosts(in StepOutline outline, Course course, bool isPaid)
    {
        var costs = new StepCost[outline.Costs.Count];
        for (int index = 0; index < costs.Length; index++)
        {
            StepCost cost = outline.Costs[index];
            double has = cost.Of == default ? 0
                : course.Left.TryGetValue((cost.Of, cost.Amount), out double left) ? left
                : View.Get(cost.Of, cost.Amount);
            costs[index] = cost with { Left = isPaid ? Math.Max(0, has - cost.Cost) : has };
            if (isPaid && cost.Of != default)
            {
                course.Left[(cost.Of, cost.Amount)] = costs[index].Left;
            }
        }
        return costs;
    }

    /// <param name="Status">Null if they cannot walk at all.</param>
    /// <param name="Length">In metres.</param>
    /// <param name="Path">From where it begins to where it ends.</param>
    private readonly record struct Way(PathStatus? Status, float Length, NavigationPlace[] Path);

    // What the steps until now leave.
    private sealed class Course
    {
        public NavigationPlace? Place { get; set; }

        public Unforeseen WhyNowhere { get; set; }

        public double? Seconds { get; set; }

        public bool MayHaveOpened { get; set; }

        public Dictionary<DefinitionId, double> ReadyAt { get; } = [];

        public Dictionary<(EntityId Of, Amount Amount), double> Left { get; } = [];

        public AsIf Given(EntityId who) => new()
        {
            Places = Place is { } place ? [new(who, place)] : [],
            Amounts = [.. Left.Select(static left => new GivenAmount(left.Key.Of, left.Key.Amount, left.Value))],
        };
    }
}
