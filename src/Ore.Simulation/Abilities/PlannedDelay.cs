// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What an effect does later, once or several times: when each time comes, its sign, and what happens then.</summary>
/// <param name="abilities">The abilities.</param>
/// <param name="ability">The one that it belongs to.</param>
/// <param name="delay">What content says of it.</param>
/// <param name="index">The place of the effect among those of its list, by which a shot keeps its numbers.</param>
/// <param name="effect">The effect, whose inner ones are done each time.</param>
internal sealed class PlannedDelay(Abilities abilities, AbilityDefinition ability, AbilityDelay delay, int index, PlannedEffect effect)
{
    private readonly Abilities _abilities = abilities;
    private readonly AbilityDefinition _ability = ability;
    private readonly AbilityDelay _delay = delay;
    private readonly int _index = index;
    private readonly PlannedEffect _effect = effect;

    public AbilityDelay Definition => _delay;

    /// <summary>Whether it does nothing but shoot, so that nothing comes without somebody who shoots.</summary>
    public bool NeedsShooter { get; } = effect.Inner.All(static one => one.Shooting is not null);

    /// <summary>Whether nothing of it is of use without its target.</summary>
    public bool IsOnlyForTarget { get; } = effect.Inner.All(static one => one.NeedsTarget && one.Shooting is null);

    /// <summary>The formulas that say when and where, by their names in content.</summary>
    public IEnumerable<(string Name, Formula? Formula)> Numbers => [("after", _delay.After), ("every", _delay.Every), ("times", _delay.Times), ("scatter", _delay.Scatter)];

    private int MostTimes => _effect.InnerReadTurn ? AbilityDelay.MostTimesByTurn : AbilityDelay.MostTimes;

    /// <param name="around">The chain or the delay that it is in, or null.</param>
    public string? FindFault(PlannedEffect? around) =>
        around is not null ? $"A 'delayed' is not in {(around.Chain is not null ? "a 'chain'" : "another 'delayed'")}, also not in an 'area' there."
            : _delay.Do.Count == 0 ? "The 'delayed' does nothing."
            : _delay.After is null && _delay.Every is null && _delay.Telegraph is null ? "'delayed' needs 'after', or 'every' and 'times', or a 'telegraph'."
            : _delay.Every is null != _delay.Times is null ? "'every' and 'times' of a 'delayed' go together."
            : _effect.HasNumberOfItem || _effect.HasNumberOfHarm ? $"'after', 'every', 'times' and 'scatter' can read only the '{AbilityPlan.User}' and the '{AbilityPlan.Target}'."
            : _delay.After is { } after && Abilities.TryGetConstant(after, out float first) && !(first >= 0 && float.IsFinite(first)) ? "'after' is not below 0."
            : _delay.Every is { } every && Abilities.TryGetConstant(every, out float between) && !PlannedEffect.IsTime(between) ? "'every' of a 'delayed' is above 0."
            : _delay.Times is { } times && Abilities.TryGetConstant(times, out float count) && !(count >= 1 && count <= MostTimes)
                ? $"'times' is from 1 to {MostTimes}{(_effect.InnerReadTurn ? $" where something in 'do' reads '{ChainTurn.Name}', since its numbers are kept for each time" : "")}."
            : _delay.Scatter is { } scatter && Abilities.TryGetConstant(scatter, out float far) && !(far > 0 && float.IsFinite(far)) ? "'scatter' is above 0 metres."
            : _delay.Telegraph is { Seconds: var stands } && !PlannedEffect.IsTime(stands) ? "The 'seconds' of a 'telegraph' are above 0."
            : _delay.Telegraph is { Create: var sign } && sign.Definition is not { Volume: not null, Body: null, Projectile: null, IsItem: false } ? $"'{sign.Id}' is no sign, since that has a 'volume' and neither a body nor a projectile, and is no item."
            : _delay.IsAtPlaces && _effect.Inner.Any(static one => one.NeedsTarget) ? "With 'scatter' or a 'telegraph' it happens at a place and has no target, so nothing in 'do' can need one."
            : _delay.IsAtPlaces && _effect.Inner.Any(static one => one.Effect.Area?.Around == AreaMiddle.User) ? "With 'scatter' or a 'telegraph' it happens at a place, so an 'area' in it goes without 'around' of 'user'."
            : _delay.Until?.FirstOrDefault(static end => end is not (AbilityPlan.User or AbilityPlan.Target or AbilityPlan.Action)) is { } unknown
                ? $"There is no end '{unknown}'. There are {AbilityPlan.User}, {AbilityPlan.Target} and {AbilityPlan.Action}."
            : null;

    /// <summary>The numbers that it has now, with those of its effects each time.</summary>
    public KeptDelay Keep(AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, BlowStart from)
    {
        DelayTimes? times = _effect.HasNumberOfTarget || _effect.HasNumberOfPoint ? null : TimesOf(scope);
        int most = times?.Count ?? (_delay.Times is null ? 1 : MostTimes);
        return new(times, _effect.KeepTurns(most, plan, effects, scope, user, isReaction, from));
    }

    /// <summary>How many times it comes, if whoever that reads is there.</summary>
    public int CountTimes(FactScope scope) => (int)Math.Clamp(MathF.Round(PlannedEffect.NotBelowZero(_delay.Times?.Evaluate(scope) ?? 1)), 1, MostTimes);

    /// <summary>When it comes, if whoever that reads is there.</summary>
    public DelayTimes TimesOf(FactScope scope)
    {
        float every = _delay.Every is { } between ? MathF.Max(PlannedEffect.NotBelowZero(between.Evaluate(scope)), 1f / scope.World.TicksPerSecond) : 0;
        float after = _delay.After is { } first ? PlannedEffect.NotBelowZero(first.Evaluate(scope)) : every;
        float scatter = _delay.Scatter is { } far ? PlannedEffect.NotBelowZero(far.Evaluate(scope)) : 0;
        return new(MathF.Max(after, _delay.Telegraph?.Seconds ?? 0), every, CountTimes(scope), scatter);
    }

    /// <summary>Creates the entity that is there until all is done.</summary>
    public void Begin(RuleContext rule, in EffectAim aim, FactScope scope, FactScope read)
    {
        if ((_effect.HasNumberOfTarget || _effect.HasNumberOfPoint) && !_effect.HasRoles(read))
        {
            return;
        }
        aim.Item?.UseAll();
        BlowStart from = aim.Shot?.From ?? PlannedEffect.StartOf(rule.World, aim.User);
        AbilityShot kept = _effect.KeepFor(aim, scope, from, out bool isOfHit);
        DelayTimes times = kept.Delays![_index]!.Times ?? TimesOf(read);
        bool endsWithAction = _delay.Until?.Contains(AbilityPlan.Action) == true;
        if (endsWithAction)
        {
            // What came before it in the list can have ended the action.
            if (!rule.World.Exists(rule.Id) || rule.World.GetParameters(rule.Id) is not AbilityAction action)
            {
                return;
            }
            times = times.Within(action.Lasts, rule.World.TicksPerSecond);
            if (times.Count == 0)
            {
                return;
            }
        }
        (Vector3 at, Vector3 aimed) = aim.Middle is not null && rule.World.TryGetAim(aim.Target, out TargetShape shape) ? (shape.Middle, shape.OnGround) : (aim.Point, aim.Aimed);
        DelayedEffects delayed = new(
            kept, _index, isOfHit, times, aim.Target, at, aimed, aim.From, aim.Source, aim.ShootsWith, aim.IsOfDeath, IsOnGround: aim.Target == default && aim.Shot is null,
            IsForTheDead: aim.Middle is null ? _abilities.PlanOf(_ability).IsForTheDead : aim.IsOfDead, aim.Share);
        rule.Create(new NewEntity { Rules = [delayed, .. PlannedEffect.Carry(rule, aim, from)] }, endsWithAction ? Lasts.WithRule : Lasts.ByItself);
    }

    /// <summary>Does what a delay does at one time.</summary>
    /// <param name="rule">The rule of the delay.</param>
    /// <param name="delayed">The delay.</param>
    /// <param name="state">Which time it is, and where.</param>
    /// <param name="target">To whom, or the default if they are gone or there never was one.</param>
    public void TakeTurn(RuleContext rule, DelayedEffects delayed, in DelayState state, EntityId target)
    {
        EffectAim aim = EffectAim.Of(delayed.Kept, target, state.At) with
        {
            From = delayed.From,
            Aimed = state.Aimed,
            Shot = delayed.Kept.Delays![_index]![state.Done].For(delayed.Kept.User),
            Source = delayed.Source,
            ShootsWith = delayed.ShootsWith,
            Turn = state.Done,
            IsOfDeath = delayed.IsOfDeath,
            IsOnGround = delayed.IsOnGround || _delay.IsAtPlaces,
            Share = delayed.Share,
            Struck = target == default && delayed.Target != default && !_delay.IsAtPlaces ? new(delayed.Target, state.At, state.Aimed) : null,
        };
        for (int index = 0; index < _effect.Inner.Count; index++)
        {
            _effect.Inner[index].DoInTurn(rule, aim);
        }
    }

    /// <summary>Creates the sign for one time of a delay, which has its effect as it ends.</summary>
    /// <param name="rule">The rule of the delay, with which the sign goes.</param>
    /// <param name="delayed">The delay.</param>
    /// <param name="turn">Which time it is.</param>
    /// <param name="place">Where it is going to happen, on the ground.</param>
    /// <returns>In how many steps the sign ends.</returns>
    public long Announce(RuleContext rule, DelayedEffects delayed, int turn, Vector3 place)
    {
        WorldView world = rule.World;
        AbilityTelegraph telegraph = _delay.Telegraph!;
        EntityId user = delayed.Kept.User;
        // A shot flies in the step in which it leaves already.
        int flight = 0;
        foreach (PlannedEffect one in _effect.Inner)
        {
            flight = Math.Max(flight, (one.Shooting?.CountStepsFromAbove(world, user, place) ?? 0) - 1);
        }
        int steps = Math.Max((int)Math.Max(1, MathF.Round(telegraph.Seconds * world.TicksPerSecond)), flight);
        Vector3 way = place - delayed.From;
        NewEntity made = _abilities.Options.Entities.Make(telegraph.Create.Definition, new NavigationPlace(place), way.X == 0 && way.Z == 0 ? 0 : MathF.Atan2(way.X, way.Z));
        made = world.Exists(user) ? _abilities.Change(world, user, made) : made;
        Telegraphed sign = new(delayed, turn, place, (float)steps / world.TicksPerSecond, (float)(steps - flight) / world.TicksPerSecond);
        rule.Create(made with { Rules = [.. made.Rules, sign, .. PlannedEffect.FindCarried(world, rule.Owner, user)] }, Lasts.WithRule);
        return steps;
    }
}
