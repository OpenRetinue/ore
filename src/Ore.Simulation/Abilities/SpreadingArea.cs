// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>On an entity that is there while an area with a speed spreads, and is the means of its blows.</summary>
/// <param name="Kept">The ability with its numbers from when the area began, or from when the shot left that ended there.</param>
/// <param name="Effect">Which of the kept effects it is.</param>
/// <param name="IsOfHit">Whether it is among those of <see cref="AbilityDefinition.OnHit"/>.</param>
/// <param name="Middle">Its middle, which stays where it is.</param>
/// <param name="Aimed">As in <see cref="EffectAim.Aimed"/>.</param>
/// <param name="Share">The share that is left of its blows, if it is in another area.</param>
/// <param name="Source">Who strikes, if it is not the user.</param>
/// <param name="BeganAt">The tick in which it began.</param>
/// <param name="Turn">The turn of the chain that it is in, or 0.</param>
/// <param name="Way">Where it opens to, along the ground, if it has an <see cref="AbilityArea.Angle"/>, or where a lane goes.</param>
/// <param name="ShootsWith">As in <see cref="EffectAim.ShootsWith"/>.</param>
/// <param name="IsOfDeath">As in <see cref="EffectAim.IsOfDeath"/>.</param>
internal sealed record SpreadingArea(
    AbilityShot Kept, int Effect, bool IsOfHit, Vector3 Middle, Vector3 Aimed, float Share, EntityId? Source, long BeganAt, int Turn = 0, Vector3 Way = default,
    EntityId ShootsWith = default, bool IsOfDeath = false) : RuleParameters, IContinuesUse
{
    Vector3? IContinuesUse.Origin => Middle;
}

internal enum SpreadingAreaTimer
{
    Spread,
}

internal sealed class SpreadingAreaRule(Abilities abilities, PassEdgeOperation passEdge) : Rule<SpreadingArea>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<SpreadingAreaTimer>
{
    private readonly Abilities _abilities = abilities;
    private readonly PassEdgeOperation _passEdge = passEdge;

    // Whom the edge has passed before.
    [ThreadStatic]
    private static HashSet<WeakId>? _before;

    protected internal override bool EndsWhenItThrows => true;

    public void React(RuleContext rule, in Ended happened) => OwnEntity.EndWith(rule, happened);

    public void React(RuleContext rule, in Attached happened) => Spread(rule);

    public void ReactToTimer(RuleContext rule, SpreadingAreaTimer timer, int times) => Spread(rule);

    private void Spread(RuleContext rule)
    {
        WorldView world = rule.World;
        SpreadingArea area = Parameters(rule);
        PlannedArea planned = _abilities.PlanOf(area.Kept.Ability.Definition).GetEffect(area.Effect, area.IsOfHit).Area!;
        AreaSize size = area.Kept.Areas[area.Effect];
        float edge = planned.Definition.Speed!.Value * (world.Tick - area.BeganAt) / world.TicksPerSecond;
        using RentedList<EntityId> reached = new();
        size.FindTargets(world, area.Middle, area.Way, edge, reached.List);
        planned.LeaveOutThoseBesideCone(world, area.Middle, area.Way, reached.List);
        LeaveOutThosePassed(world, rule.Owner, reached.List);
        if (reached.List.Count > 0)
        {
            rule.Request(_passEdge, new EdgePasses(rule.Owner, [.. reached.List])).MayBeRefused();
            planned.SpreadTo(rule, area, size.Reach, reached.List);
        }
        if (edge >= size.Reach)
        {
            rule.Remove(rule.Owner);
        }
        else
        {
            rule.StartTimer(SpreadingAreaTimer.Spread, seconds: 0);
        }
    }

    private void LeaveOutThosePassed(WorldView world, EntityId area, List<EntityId> within)
    {
        if (within.Count == 0)
        {
            return;
        }
        using RentedList<WeakId> passed = new();
        world.GetList(area, _passEdge.Passed, passed.List);
        HashSet<WeakId> before = _before ??= [];
        before.Clear();
        before.UnionWith(passed.List);
        int kept = 0;
        for (int index = 0; index < within.Count; index++)
        {
            if (!before.Contains(new(within[index])))
            {
                within[kept++] = within[index];
            }
        }
        within.RemoveRange(kept, within.Count - kept);
    }
}

/// <param name="Area">The entity of the area.</param>
/// <param name="Reached">Whom its edge passes now, also those whom it does not count.</param>
internal readonly record struct EdgePasses(EntityId Area, IReadOnlyList<EntityId> Reached);

internal sealed class PassEdgeOperation(ListKind<WeakId> passed) : Operation<EdgePasses, EdgePasses>
{
    public ListKind<WeakId> Passed { get; } = passed;

    protected internal override void Describe(in EdgePasses request, OperationScope scope)
    {
        scope.AddTarget(request.Area);
        scope.AllowChange(request.Area, Passed);
    }

    protected internal override EdgePasses Resolve(in EdgePasses request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in EdgePasses outcome) => false;

    protected internal override void Apply(in EdgePasses request, in EdgePasses outcome, OperationChanges changes)
    {
        for (int index = 0; index < outcome.Reached.Count; index++)
        {
            changes.AddToList(outcome.Area, Passed, new WeakId(outcome.Reached[index]));
        }
    }

    protected internal override void Tell(in EdgePasses request, in EdgePasses outcome, OperationEvents events) => events.Tell(outcome);
}
