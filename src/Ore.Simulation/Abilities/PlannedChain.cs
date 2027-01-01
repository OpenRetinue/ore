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

/// <summary>The chain of an effect: who has the next turn, and what a turn does.</summary>
/// <param name="abilities">The abilities.</param>
/// <param name="ability">The one that it belongs to.</param>
/// <param name="chain">What content says of it.</param>
/// <param name="index">The place of the effect among those of its list, by which a shot keeps its numbers.</param>
/// <param name="effect">The effect, whose inner ones are done at each turn.</param>
internal sealed class PlannedChain(Abilities abilities, AbilityDefinition ability, AbilityChain chain, int index, PlannedEffect effect)
{
    private readonly Abilities _abilities = abilities;
    private readonly AbilityDefinition _ability = ability;
    private readonly AbilityChain _chain = chain;
    private readonly int _index = index;
    private readonly PlannedEffect _effect = effect;
    private readonly Formula[] _prefers = [.. chain.Prefers?.Values ?? []];
    private readonly bool _draws = chain.Prefers?.Values.Any(formula => abilities.RolesIn(formula).Contains(DrawnNumber.RoleName)) == true;

    public AbilityChain Definition => _chain;

    /// <summary>The formulas by which the best is next.</summary>
    public IReadOnlyList<Formula> Prefers => _prefers;

    /// <summary>The formulas of the user, by their names in content.</summary>
    public IEnumerable<(string Name, Formula? Formula)> Numbers => [("most", _chain.Most), ("within", _chain.Within), ("seconds", _chain.Seconds)];

    /// <param name="isNested">Whether it is in an area or in another chain.</param>
    public string? FindFault(bool isNested) =>
        isNested ? "A 'chain' is neither in an 'area' nor in another 'chain'."
            : _chain.Counts.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
            : _chain.Do.Count == 0 ? "The chain does nothing."
            : _chain.Prefers is { Count: 0 } ? "'prefers' has no formula."
            : Abilities.TryGetConstant(_chain.Most, out float most) && !(most is >= 1 and <= AbilityChain.MostTurns) ? $"'most' is from 1 to {AbilityChain.MostTurns} turns."
            : Abilities.TryGetConstant(_chain.Within, out float within) && !(within >= 0 && float.IsFinite(within)) ? "'within' is not below 0."
            : _chain.Seconds is not null && _chain.Speed is not null ? "A chain has 'seconds' or 'speed'."
            : _chain.Seconds is { } time && Abilities.TryGetConstant(time, out float seconds) && !(seconds >= 0 && float.IsFinite(seconds)) ? "'seconds' is not below 0."
            : _chain.Speed is null || (_chain.Speed > 0 && float.IsFinite(_chain.Speed.Value)) ? null : "'speed' is above 0.";

    /// <summary>How many turns it has at most.</summary>
    public int CountTurns(FactScope scope, EntityId user) =>
        Math.Clamp((int)MathF.Round((float)_abilities.GetNumber(scope.World, user, _ability, AbilityNumbers.Turns, _chain.Most.Evaluate(scope))), 1, AbilityChain.MostTurns);

    /// <summary>The numbers that it has now, with those of its effects at each turn.</summary>
    public KeptChain Keep(AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, BlowStart from)
    {
        int most = CountTurns(scope, user);
        float seconds = _chain.Seconds is { } time ? PlannedEffect.NotBelowZero(time.Evaluate(scope)) : AbilityChain.UsualSeconds;
        AbilityShot[] turns = _effect.KeepTurns(most, plan, effects, scope, user, isReaction, from);
        return new(most, PlannedEffect.NotBelowZero(_chain.Within.Evaluate(scope)), seconds, turns);
    }

    /// <summary>Creates the entity that goes from one to the next, if there is a target to begin with.</summary>
    public void Begin(RuleContext rule, in EffectAim aim, FactScope scope)
    {
        if (!scope.Has(AbilityPlan.Target))
        {
            return;
        }
        aim.Item?.UseAll();
        BlowStart from = aim.Shot?.From ?? PlannedEffect.StartOf(rule.World, aim.User);
        AbilityShot kept = _effect.KeepFor(aim, scope, from, out bool isOfHit);
        ChainUnderWay chain = new(kept, _index, isOfHit, aim.Target, PlannedEffect.AimOf(rule.World, aim.User, aim.Target), aim.Source);
        rule.Create(new NewEntity { Rules = [chain, .. PlannedEffect.Carry(rule, aim, from)] }, Lasts.ByItself);
    }

    /// <summary>Does what a chain does at one turn.</summary>
    /// <param name="rule">The rule of the chain.</param>
    /// <param name="chain">The chain.</param>
    /// <param name="turn">Which turn it is.</param>
    /// <param name="who">Whose turn it is, who has a place.</param>
    /// <param name="from">Where it came from.</param>
    public void TakeTurn(RuleContext rule, ChainUnderWay chain, int turn, EntityId who, Vector3 from)
    {
        rule.World.TryGetAim(who, out TargetShape shape);
        EffectAim aim = EffectAim.Of(chain.Kept, who, shape.GetStruckPoint(from)) with
        {
            From = from,
            Aimed = shape.OnGround,
            Shot = chain.Kept.Chains![_index]![turn].For(chain.Kept.User),
            Source = chain.Source,
            Turn = turn,
        };
        for (int index = 0; index < _effect.Inner.Count; index++)
        {
            _effect.Inner[index].DoInTurn(rule, aim);
        }
    }

    /// <summary>Finds who has the next turn of a chain.</summary>
    /// <param name="rule">The rule of the chain.</param>
    /// <param name="chain">The chain, whose user is there.</param>
    /// <param name="turn">Which turn that is.</param>
    /// <param name="last">Where the last one is.</param>
    /// <param name="had">Those who cannot have it.</param>
    /// <param name="next">Who has it.</param>
    /// <param name="at">Where it goes to.</param>
    public bool TryFindNext(RuleContext rule, ChainUnderWay chain, int turn, Vector3 last, List<WeakId> had, out EntityId next, out Vector3 at)
    {
        WorldView world = rule.World;
        EntityId user = chain.Kept.User;
        Vector3 first = PointOf(world, new WeakId(chain.First), chain.At);
        Vector3 near = _chain.NearestTo == ChainLink.First ? first : last;
        using RentedList<EntityId> found = new();
        world.FindTargets(_chain.From == ChainLink.First ? first : last, chain.Kept.Chains![_index]!.Within, found.List);
        at = default;
        BestTarget best = new();
        foreach (EntityId who in found.List)
        {
            if (had.Contains(new WeakId(who)) || !world.TryGetAim(who, out TargetShape shape))
            {
                continue;
            }
            double score = 0;
            if (_prefers.Length > 0)
            {
                if (!_abilities.Fits(world, user, who, _chain.Counts, chain.Kept.MadeBy))
                {
                    continue;
                }
                score = ScoreNext(world, chain, user, who, turn, _draws ? rule.Random : null);
            }
            float distance = Vector3.DistanceSquared(near, shape.GetStruckPoint(near));
            if (best.IsBeatenBy(who, distance, score) && (_prefers.Length > 0 || _abilities.Fits(world, user, who, _chain.Counts, chain.Kept.MadeBy)) && (!_chain.NeedsSight || world.IsClear(last, who, SolidFor.Shots)) && CanBeNext(world, chain, user, who, turn))
            {
                best.Set(who, distance, score);
                at = shape.GetStruckPoint(last);
            }
        }
        next = best.Who;
        return next != default;
    }

    private bool CanBeNext(WorldView world, ChainUnderWay chain, EntityId user, EntityId who, int turn)
    {
        if (_chain.When is not { } when)
        {
            return true;
        }
        using FactScope scope = RentScopeOfNext(world, chain, user, who, turn);
        return when.Holds(scope);
    }

    private double ScoreNext(WorldView world, ChainUnderWay chain, EntityId user, EntityId who, int turn, RandomNumbers? random)
    {
        using FactScope scope = RentScopeOfNext(world, chain, user, who, turn);
        return PlannedEffect.Score(_prefers, scope, random);
    }

    private FactScope RentScopeOfNext(WorldView world, ChainUnderWay chain, EntityId user, EntityId who, int turn)
    {
        EntityId formulaUser = chain.Kept.FormulaUser;
        FactScope scope = _abilities.RentScopeOf(world, world.Exists(formulaUser) ? formulaUser : user, who, _ability, chain.Kept.Maker);
        (scope.Lent, scope.AlsoLent) = (ChainTurn.Of(turn), chain.Kept.Harm);
        return scope;
    }

    /// <summary>Where the middle of somebody is, or where they were if they are gone.</summary>
    public static Vector3 PointOf(WorldView world, WeakId who, Vector3 before) =>
        world.TryResolve(who, out EntityId there) && world.TryGetAim(there, out TargetShape shape) ? shape.Middle : before;
}
