// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>
/// The life of actors, and whether they are up, down or dead. That is state of its own, since one who wakes at 40% is still
/// down at 30%. Only the operations here change it, and those of a game that use <see cref="WorkOutHarm"/> and the methods
/// beside it, then <see cref="Apply"/> and <see cref="Tell"/>.
/// </summary>
public sealed class Life : Amount
{
    private static readonly Refusal Away = new("it is away") { Kind = new("ore:away") };
    private static readonly Refusal UserNotUp = new("whoever does it is not up") { Kind = new("ore:not-up") };
    private static readonly Refusal UserAway = new("whoever does it is away") { Kind = new("ore:away") };
    private static readonly Refusal NotDead = new("it is not dead") { Kind = new("ore:not-dead") };
    private static readonly Refusal CouldNotStand = new("it could not stand with that life") { Kind = new("ore:could-not-stand") };

    private readonly StateKind<LifeCondition> _condition;
    private readonly StateKind<long> _fell;
    private readonly Func<WorldView, EntityId, LifeSettings>? _settings;
    private readonly HarmValues _values;

    // Asked for whatever is shown in each step, also of the dead.
    private static readonly Refusal NoLife = new("it has no life") { IsMistake = true };
    private static readonly Refusal Dead = new("it is dead") { Kind = new("ore:dead") };

    internal Life(
        StateKind<double> state,
        StateKind<LifeCondition> condition,
        StateKind<long> fell,
        Value<FullLife> full,
        Func<WorldView, EntityId, LifeSettings>? settings,
        Value<Resistance>? resistance,
        BlowSteps? steps,
        Value<Mass>? mass,
        HarmKinds? kinds)
        : base(state, (world, actor) => world.Get(full, new FullLife(actor)), actor => full.IsSteadyFor(actor, new FullLife(actor)))
    {
        _condition = condition;
        _fell = fell;
        _settings = settings;
        steps ??= new BlowSteps();
        _values = new HarmValues(resistance, kinds, steps);
        _ = kinds?.Steps = steps;
        Harm = new HarmOperation(this, _values);
        Strike = new StrikeOperation(this, _values, steps, mass);
        Heal = new HealOperation(this);
        Kill = new KillOperation(this);
        Revive = new ReviveOperation(this);
        SetLife = new SetLifeOperation(this);
    }

    /// <summary>Harm by a rule, such as a poison. It is refused for whoever has no life, is dead or is away.</summary>
    public Operation<Harm, HarmOutcome> Harm { get; }

    /// <summary>A blow. It is refused for a target who is dead, away or not to be targeted, and, unless the blow has left its source, if the source cannot act or no longer wears the weapon.</summary>
    public Operation<Strike, HarmOutcome> Strike { get; }

    /// <summary>Healing, which can wake whoever is down. It is refused for whoever has no life, is dead or is away.</summary>
    public Operation<Heal, HealOutcome> Heal { get; }

    /// <summary>A death without harm, also of somebody who is away. It is refused for whoever has no life or is dead.</summary>
    public Operation<Kill, LifeChange> Kill { get; }

    /// <summary>Brings back the dead. It is refused for anybody else.</summary>
    public Operation<Revive, LifeChange> Revive { get; }

    /// <summary>Another amount of life. It is refused for whoever has no life or is dead, and for whoever is up and could not stand with it.</summary>
    public Operation<SetLife, LifeChange> SetLife { get; }

    internal HarmKinds? Kinds => _values.Kinds;

    internal override bool CanBeNegative => true;

    // Whoever is up would otherwise have no life once rules lower it far enough.
    internal override double LeastMaximum => 1;

    internal StateKind ConditionKind => _condition;

    /// <summary>The condition of a new actor, which is up without this.</summary>
    public StateValue WithCondition(LifeCondition condition) => _condition.WithValue(condition);

    /// <summary>Whether an actor is up, down or dead. For what may have no life ask <see cref="WorldView.IsDead"/> or <see cref="WorldView.IsUp"/>, which do not throw for it.</summary>
    /// <exception cref="InvalidOperationException">It has no life, or the rule has asked to change it in this call.</exception>
    public LifeCondition GetCondition(WorldView world, EntityId actor)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Has(actor, State))
        {
            throw new InvalidOperationException($"{actor} has no life.");
        }
        return world.TryGet(actor, _condition, out LifeCondition condition) ? condition : LifeCondition.Up;
    }

    /// <summary>How long ago an actor went down for the last time, also if it is up again or dead, or infinity if it never did. It is forgotten when its region is left and when a game goes on from a waypoint.</summary>
    public double GetSecondsSinceDown(WorldView world, EntityId actor)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGet(actor, _fell, out long tick) ? (world.Tick - tick) / (double)world.TicksPerSecond : double.PositiveInfinity;
    }

    internal bool IsDead(WorldView world, EntityId actor) =>
        world.Has(actor, State) && GetCondition(world, actor) == LifeCondition.Dead;

    /// <summary>Whether somebody who is not in the world was dead when their states were kept.</summary>
    internal bool IsDead(EntityRecord kept) =>
        kept.States.TryGetValue(_condition.Name, out RecordedValue? saved) && saved.Value.ValueKind != JsonValueKind.Null
        && StateKind<LifeCondition>.TryRead(_condition.Read(saved.Value, saved.Version), out LifeCondition condition) && condition == LifeCondition.Dead;

    /// <summary>The condition without the check for what a rule has asked to change. What has no life is up.</summary>
    internal LifeCondition GetCondition(EntityStore store, EntityId actor) =>
        store.TryGet(actor, _condition, out LifeCondition condition) ? condition : LifeCondition.Up;

    internal long CountChangesOfCondition(EntityStore store) => store.CountChanges(_condition);

    /// <summary>Why nothing can harm or heal it, or null.</summary>
    internal Refusal? CheckThatItCanBeReached(WorldView world, EntityId actor) =>
        CheckThatItLives(world, actor) ?? CheckThatItIsThere(world, actor);

    internal static Refusal? CheckThatItIsThere(WorldView world, EntityId actor) =>
        world.IsAway(actor) ? Away : null;

    /// <summary>Why nothing can kill it, or null.</summary>
    public Refusal? CheckThatItLives(WorldView world, EntityId actor)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Has(actor, State))
        {
            return NoLife;
        }
        return GetCondition(world, actor) == LifeCondition.Dead ? Dead : null;
    }

    /// <summary>Why an actor cannot act, or null. Something without life, such as a trap, can as long as it exists.</summary>
    [NoAllocation]
    public Refusal? CheckThatItCanAct(WorldView world, EntityId actor)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Exists(actor))
        {
            return Refusal.Gone;
        }
        return world.Has(actor, State) && GetCondition(world, actor) != LifeCondition.Up
            ? UserNotUp
            : world.IsAway(actor) ? UserAway : null;
    }

    /// <summary>Works out what a source and its weapon deal, for what leaves the source, such as an arrow or a poison: the round
    /// <see cref="AtRelease"/>. Nothing is changed. What such a blow launches in turn takes over the same numbers.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="source">Who does it.</param>
    /// <param name="weapon">What it is done with, or the default for nothing.</param>
    /// <param name="blow">The numbers without any contribution.</param>
    /// <returns>The numbers for a <see cref="Strike"/> that <see cref="Combat.Strike.HasLeft"/>, or the parts of some
    /// <see cref="Harm"/>.</returns>
    public BlowNumbers Release(WorldView world, EntityId source, EntityId weapon, in BlowNumbers blow) =>
        Release(world, source, weapon, blow, ability: default, isReaction: false);

    /// <inheritdoc cref="Release(WorldView, EntityId, EntityId, in BlowNumbers)"/>
    /// <param name="world"></param>
    /// <param name="source"></param>
    /// <param name="weapon"></param>
    /// <param name="blow"></param>
    /// <param name="ability">The ability that it belongs to.</param>
    /// <param name="isReaction">Whether it belongs to a reaction.</param>
    public BlowNumbers Release(WorldView world, EntityId source, EntityId weapon, in BlowNumbers blow, DefinitionId ability, bool isReaction)
    {
        ArgumentNullException.ThrowIfNull(world);
        CheckedAmount.Check(blow);
        HarmContext context = new() { Source = source, Means = weapon, IsStrike = true, Ability = ability, IsReaction = isReaction };
        return _values.Release(world, context, blow);
    }

    /// <summary>What a source makes of an amount of harm without a blow, such as a poison, by what it deals more of the kind. That is what the rule <c>ore:harm-over-time</c> begins with.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="source">Who does it, or the default for nobody.</param>
    /// <param name="kind">The kind of harm, or the default for none.</param>
    /// <param name="amount">How much it is without that.</param>
    public double GetDealt(WorldView world, EntityId source, DefinitionId kind, double amount) => HarmKinds.GetDealtAmount(Kinds, world, source, kind, amount);

    /// <summary>What harm does to an actor that is not dead, after everything that resists and absorbs.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="actor">Who is harmed.</param>
    /// <param name="harm">How much of it is left. With 0 nothing happens.</param>
    /// <param name="leastLife">The life below which it does not go, or null. If that is above where it dies, this harm does not
    /// kill it, though it can still fall if it can go down.</param>
    public LifeChange WorkOutHarm(WorldView world, EntityId actor, double harm, double? leastLife = null)
    {
        LifeChange change = Begin(world, actor, harm, LifeChangeReason.Harm);
        if (harm == 0)
        {
            return change;
        }
        LifeSettings settings = SettingsOf(world, actor);
        double? line = LineOf(settings, world.GetMaximum(actor, this));
        double limit = Math.Max(line ?? 0, leastLife ?? double.NegativeInfinity);
        double after = Math.Max(change.Before - harm, Math.Min(change.Before, limit));

        LifeCondition condition = change.ConditionBefore;
        bool falls = condition == LifeCondition.Up && !CanStand(after, settings);
        bool dies = settings.CanGoDown ? after <= line : falls || after <= 0;
        if (dies && !(leastLife > (line ?? 0)))
        {
            condition = LifeCondition.Dead;
        }
        else if (falls && settings.CanGoDown)
        {
            condition = LifeCondition.Down;
        }
        return change with { After = after, ConditionAfter = condition };
    }

    /// <summary>What healing does to an actor that is not dead. With 0 nothing happens.</summary>
    public LifeChange WorkOutHealing(WorldView world, EntityId actor, double healing)
    {
        LifeChange change = Begin(world, actor, healing, LifeChangeReason.Healing);
        if (healing == 0)
        {
            return change;
        }
        LifeSettings settings = SettingsOf(world, actor);
        double full = world.GetMaximum(actor, this);
        double after = Math.Min(change.Before + healing, full);
        bool isUp = change.ConditionBefore == LifeCondition.Up
            || (CanStand(after, settings) && after >= settings.WakesAt * full);
        return change with { After = after, ConditionAfter = isUp ? LifeCondition.Up : LifeCondition.Down };
    }

    /// <summary>What killing does to an actor that is not dead.</summary>
    public LifeChange WorkOutKilling(WorldView world, EntityId actor)
    {
        LifeChange change = Begin(world, actor, 0, LifeChangeReason.Killing);
        return change with { After = Math.Min(change.Before, 0), ConditionAfter = LifeCondition.Dead };
    }

    /// <summary>Changes the life as it was worked out. The operation has to allow the change of this amount, and to tell of it
    /// with <see cref="Tell"/>.</summary>
    /// <param name="change">What was worked out.</param>
    /// <param name="source">Who did it, or the default for nobody.</param>
    /// <param name="changes">Gets the change.</param>
    public void Apply(in LifeChange change, EntityId source, OperationChanges changes)
    {
        if (change.After != change.Before)
        {
            changes.Set(change.Actor, State, change.After);
            if (change.After < change.Before)
            {
                changes.NoteFall(change.Actor, this);
            }
            else
            {
                changes.NoteRise(change.Actor, this, change.After);
            }
        }
        if (change.ConditionAfter != change.ConditionBefore)
        {
            changes.Set(change.Actor, _condition, change.ConditionAfter);
            if (change.Falls)
            {
                changes.Set(change.Actor, _fell, changes.World.Tick);
            }
            changes.NoteCondition(change.Actor, source, change.ComesBack, wasDown: change.ConditionBefore == LifeCondition.Down);
        }
    }

    /// <summary>Tells the target and whoever else takes part that life has changed, and then that the actor went down, woke,
    /// died or came back.</summary>
    public static void Tell(in LifeChange change, EntityId source, OperationEvents events)
    {
        if (change.After != change.Before)
        {
            events.Tell(change.Actor, new LifeChanged(change.Before, change.After, source, change.Reason));
        }
        if (change.Falls)
        {
            events.Tell(change.Actor, new WentDown(source));
        }
        else if (change.Wakes)
        {
            events.Tell(change.Actor, new Woke(source));
        }
        else if (change.Dies)
        {
            events.Tell(change.Actor, new Died(change.Actor, source));
        }
        else if (change.ComesBack)
        {
            events.Tell(change.Actor, new Revived(source));
        }
    }

    /// <summary>What bringing back does to a dead actor.</summary>
    internal LifeChange WorkOutReviving(WorldView world, EntityId actor, double life) => new()
    {
        Actor = actor,
        Before = world.Get(actor, this),
        After = Math.Min(Math.Max(life, SettingsOf(world, actor).LeastLife), world.GetMaximum(actor, this)),
        ConditionBefore = LifeCondition.Dead,
        ConditionAfter = LifeCondition.Up,
        Reason = LifeChangeReason.Reviving,
    };

    /// <summary>Why nothing can bring it back, or null.</summary>
    internal Refusal? CheckThatItCanComeBack(WorldView world, EntityId actor) =>
        !IsDead(world, actor) ? NotDead
            : CanStand(world.GetMaximum(actor, this), SettingsOf(world, actor)) ? null
            : CouldNotStand;

    internal Refusal? CheckThatItStands(WorldView world, EntityId actor, double life) =>
        GetCondition(world, actor) == LifeCondition.Up
            && !CanStand(Math.Min(life, world.GetMaximum(actor, this)), SettingsOf(world, actor))
                ? CouldNotStand
                : null;

    internal LifeChange WorkOutSetting(WorldView world, in SetLife request)
    {
        LifeSettings settings = SettingsOf(world, request.Target);
        double full = world.GetMaximum(request.Target, this);
        double life = request.GetsUp ? Math.Max(request.Amount, settings.LeastLife) : request.Amount;
        double after = Math.Clamp(life, LineOf(settings, full) ?? 0, full);
        LifeChange change = Begin(world, request.Target, 0, LifeChangeReason.Setting) with { After = after };
        return change.ConditionBefore == LifeCondition.Down && CanStand(after, settings) && (request.GetsUp || (request.Wakes && after >= settings.WakesAt * full))
            ? change with { ConditionAfter = LifeCondition.Up }
            : change;
    }

    internal override void AllowChange(Participants participants, EntityId entity)
    {
        base.AllowChange(participants, entity);
        participants.AllowChange(entity, _condition);
        participants.AllowChange(entity, _fell);
    }

    internal override void TellChange(RuleRunner runner, EntityId entity, double before, double after) =>
        runner.TellWhoeverTakesPart(entity, new LifeChanged(before, after, default, LifeChangeReason.LowerMaximum));

    private static double? LineOf(in LifeSettings settings, double full) =>
        settings is { CanGoDown: true, DeathLine: { } share } ? 0 - (share * full) : null;

    private static bool CanStand(double life, in LifeSettings settings) => life > 0 && life >= settings.LeastLife;

    private LifeChange Begin(WorldView world, EntityId actor, double amount, LifeChangeReason reason)
    {
        ArgumentNullException.ThrowIfNull(world);
        CheckedAmount.ThrowIfNegative(amount);
        LifeCondition condition = GetCondition(world, actor);
        if (condition == LifeCondition.Dead)
        {
            throw new InvalidOperationException($"{actor} is dead.");
        }
        double life = world.Get(actor, this);
        return new LifeChange
        {
            Actor = actor,
            Before = life,
            After = life,
            ConditionBefore = condition,
            ConditionAfter = condition,
            Reason = reason,
        };
    }

    private LifeSettings SettingsOf(WorldView world, EntityId actor)
    {
        LifeSettings settings = _settings?.Invoke(world, actor) ?? default;
        return settings.AreValid
            ? settings
            : throw new InvalidOperationException($"The settings of the life of {actor} are not valid: {settings}");
    }
}
