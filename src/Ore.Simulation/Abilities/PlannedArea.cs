// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Formulas;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The area of an effect: how large it is, whom it reaches, and what it does for each.</summary>
/// <param name="abilities">The abilities.</param>
/// <param name="ability">The one that it belongs to.</param>
/// <param name="area">What content says of it.</param>
/// <param name="index">The place of the effect among those of its list, by which a shot keeps its numbers.</param>
/// <param name="effect">The effect, whose inner ones are done for each.</param>
internal sealed class PlannedArea(Abilities abilities, AbilityDefinition ability, AbilityArea area, int index, PlannedEffect effect)
{
    // So that the ground does not hide anybody from an area.
    private const float AboveGround = 0.2f;

    private readonly Abilities _abilities = abilities;
    private readonly AbilityDefinition _ability = ability;
    private readonly AbilityArea _area = area;
    private readonly int _index = index;
    private readonly PlannedEffect _effect = effect;

    // Also in an area within it.
    private readonly bool _hasDelayed = effect.Inner.Any(static one => one.Delay is not null || one.Area?._hasDelayed == true);

    public AbilityArea Definition => _area;

    /// <summary>The formulas of its size, by their names in content.</summary>
    public IEnumerable<(string Name, Formula? Formula)> Numbers => [("sphere", _area.Sphere), ("length", _area.Length), ("width", _area.Width), ("height", _area.Height)];

    private bool HasWay => _area.Length is not null || _area.Angle < PlannedEffect.FullCircle;

    public string? FindFault() =>
        _area.Counts.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
            : _area.Do.Count == 0 ? "The area does nothing."
            : (_area.Sphere is null) == (_area.Length is null) || (_area.Length is null) != (_area.Width is null) || (_area.Height is not null && _area.Length is null)
                ? "An 'area' has either 'sphere', or 'length' and 'width', to which 'height' can be added."
            : _area.Length is not null && _area.Angle != PlannedEffect.FullCircle ? "'angle' goes with 'sphere'."
            : _area.AtEdge is not (>= 0 and <= 1) ? "'atEdge' is a share from 0 to 1."
            : _area.Angle is not (> 0 and <= 360) ? "'angle' is above 0 and up to 360 degrees."
            : _area.Speed is null || (_area.Speed > 0 && float.IsFinite(_area.Speed.Value)) ? null : "'speed' is above 0.";

    /// <summary>How far its area reaches for somebody.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Whose numbers count.</param>
    /// <param name="scope">What the formulas read, or null for the user alone.</param>
    public AreaSize GetSize(WorldView world, EntityId user, FactScope? scope = null)
    {
        float reach = (float)_abilities.GetNumber(world, user, _ability, AbilityNumbers.Area, Evaluate(_area.Length ?? _area.Sphere!));
        if (_area.Width is not { } across)
        {
            return new(reach, null, 0);
        }
        float width = PlannedEffect.NotBelowZero(Evaluate(across));
        return new(PlannedEffect.NotBelowZero(reach), width, _area.Height is { } up ? PlannedEffect.NotBelowZero(Evaluate(up)) : width);

        float Evaluate(Formula formula) => scope is null ? _abilities.Evaluate(formula, world, user, _ability) : formula.Evaluate(scope);
    }

    /// <summary>Finds whom its area would reach from a target.</summary>
    public void FindReached(WorldView world, EntityId user, AbilityTarget target, in AreaSize size, List<EntityId> found)
    {
        Vector3 middle = target.Point is { } point ? point.Position + new Vector3(0, AboveGround, 0) : PlannedEffect.AimOf(world, user, target.Who);
        Vector3 way = default;
        if (_area.Around == AreaMiddle.User || HasWay)
        {
            Vector3 own = _abilities.FindMiddleAtEffect(world, user, _ability, target, middle);
            way = FindWay(world, user, own, middle);
            middle = _area.Around == AreaMiddle.User ? own : middle;
        }
        FindReached(world, user, AbilityOrigins.SeenBy(world, user, _ability), size, middle, way, found);
    }

    private void FindReached(WorldView world, EntityId user, EntityId? maker, in AreaSize size, Vector3 middle, Vector3 way, List<EntityId> found)
    {
        size.FindTargets(world, middle, way, size.Reach, found);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            EntityId who = found[index];
            if (Counts(world, user, maker, middle, way, who))
            {
                found[kept++] = who;
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    /// <summary>Does it for each whom it reaches, or creates the entity that spreads if it has a speed.</summary>
    public void Begin(RuleContext rule, in EffectAim aim, FactScope scope)
    {
        WorldView world = rule.World;
        Vector3 middle = aim.Point + (aim.IsOnGround || (aim.Target == default && aim.Shot is null) ? new Vector3(0, AboveGround, 0) : Vector3.Zero);
        (Vector3 from, Vector3 to) = (aim.From, middle);
        if (_area.Around == AreaMiddle.User)
        {
            if (FindMiddleOfUser(world, aim) is not { } own)
            {
                return;
            }
            middle = from = own;
        }
        if ((aim.IsOnGround || (aim.Target == default && aim.Shot is null)) && _abilities.PlanOf(_ability).IsForDirection)
        {
            // As high above the point as the user, since it says only which way. Where the user stood some time ago is not known, so it is level from there.
            to = !aim.IsOnGround || _area.Around == AreaMiddle.User ? aim.Aimed + from - world.GetPlace(aim.User).Position with { X = from.X, Z = from.Z }
                : aim.Aimed with { Y = from.Y };
        }
        Vector3 way = HasWay ? FindWay(world, aim.User, from, to) : default;
        if (_area.Speed is not null)
        {
            aim.Item?.UseAll();
            LeaveSpreading(rule, aim, scope, middle, way);
            return;
        }
        AreaSize size = aim.Shot?.Areas[_index] ?? GetSize(world, aim.User);
        using RentedList<EntityId> reached = new();
        FindReached(world, aim.User, aim.MadeBy, size, middle, way, reached.List);
        EffectAim each = aim is { Kept: null, IsLaterBlow: false } && reached.List.Count > 0 && _hasDelayed ? aim with { Kept = _effect.KeepFor(aim, scope, aim.Shot?.From ?? PlannedEffect.StartOf(world, aim.User), out _) } : aim;
        foreach (EntityId who in reached.List)
        {
            Reach(rule, who, each, middle, size.Reach);
        }
    }

    // It has left its user, as a shot has. What a shot carries goes on with it.
    private void LeaveSpreading(RuleContext rule, in EffectAim aim, FactScope scope, Vector3 middle, Vector3 way)
    {
        BlowStart from = BlowStart.Of(rule.World, aim.User, middle);
        AbilityShot kept = _effect.KeepFor(aim, scope, from, out bool isOfHit);
        SpreadingArea spreading = new(kept, _index, isOfHit, middle, aim.Aimed, aim.Share, aim.Source, rule.World.Tick, aim.Turn, way, aim.ShootsWith, aim.IsOfDeath);
        rule.Create(new NewEntity { Rules = [spreading, .. PlannedEffect.Carry(rule, aim, from)] }, Lasts.ByItself);
    }

    /// <summary>Does it for those whom the edge of an area with a speed has come to.</summary>
    public void SpreadTo(RuleContext rule, SpreadingArea spreading, float radius, List<EntityId> passed)
    {
        AbilityShot kept = spreading.Kept;
        EffectAim aim = EffectAim.Of(kept, default, spreading.Middle) with
        {
            Aimed = spreading.Aimed,
            Share = spreading.Share,
            Source = spreading.Source,
            Turn = spreading.Turn,
            ShootsWith = spreading.ShootsWith,
            IsOfDeath = spreading.IsOfDeath,
        };
        foreach (EntityId who in passed)
        {
            if (Counts(rule.World, kept.User, kept.MadeBy, spreading.Middle, spreading.Way, who))
            {
                Reach(rule, who, aim, spreading.Middle, radius);
            }
        }
    }

    /// <summary>Leaves out whoever is within its radius and not within its <see cref="AbilityArea.Angle"/>, whom its edge does not pass.</summary>
    public void LeaveOutThoseBesideCone(WorldView world, Vector3 middle, Vector3 way, List<EntityId> found)
    {
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            if (IsWithinAngle(world, _area.Angle, middle, way, found[index]))
            {
                found[kept++] = found[index];
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    private void Reach(RuleContext rule, EntityId who, in EffectAim aim, Vector3 middle, float radius)
    {
        rule.World.TryGetAim(who, out TargetShape shape);
        Vector3 body = shape.GetStruckPoint(middle);
        float share = radius > 0 ? 1 - ((1 - _area.AtEdge) * Math.Min(1, Vector3.Distance(middle, body) / radius)) : 1;
        EffectAim one = aim with { Target = who, Point = body, From = middle, Middle = middle, Share = aim.Share * share, IsOfDead = _abilities.IsDead(rule.World, who) };
        for (int index = 0; index < _effect.Inner.Count; index++)
        {
            if (!aim.IsLaterBlow || _effect.Inner[index].StrikesInHand)
            {
                _effect.Inner[index].DoInTurn(rule, one);
            }
        }
    }

    private bool Counts(WorldView world, EntityId user, EntityId? maker, Vector3 middle, Vector3 way, EntityId who) =>
        _abilities.Fits(world, user, who, _area.Counts, maker) && IsWithinAngle(world, _area.Angle, middle, way, who) && (!_area.NeedsSight || world.IsClear(middle, who, SolidFor.Shots));

    private static bool IsWithinAngle(WorldView world, float angle, Vector3 middle, Vector3 way, EntityId who)
    {
        if (angle >= PlannedEffect.FullCircle)
        {
            return true;
        }
        return PlannedEffect.IsWithin(angle, (world.TryGetAim(who, out TargetShape shape) ? shape.Middle : world.GetPlace(who).Position) - middle, way);
    }

    // A cone opens on the level, and a lane tilts.
    private Vector3 FindWay(WorldView world, EntityId user, Vector3 from, Vector3 to) =>
        _area.Length is not null && (to - from).LengthSquared() > PlannedEffect.LeastWay ? Vector3.Normalize(to - from) : WayBetween(world, user, from, to);

    // Of a shot that fell straight down, whose user is gone, nothing says which way.
    private static Vector3 WayBetween(WorldView world, EntityId user, Vector3 from, Vector3 to) => PlannedEffect.TryFindWay(world, user, from, to) ?? Vector3.UnitZ;

    private static Vector3? FindMiddleOfUser(WorldView world, in EffectAim aim) =>
        aim.IsOfDeath ? aim.Shot!.From?.Point
            : world.Exists(aim.User) && world.TryGetTarget(aim.User, out TargetShape shape) ? shape.Middle : null;
}
