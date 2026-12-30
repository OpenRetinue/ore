// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Moods;

/// <summary>Lets its owner feel a mood. Content calls it <c>ai:mood</c>.</summary>
/// <param name="Mood">Which.</param>
public sealed record FeelsMood(DefinitionReference<MoodDefinition> Mood) : RuleParameters;

internal enum MoodTimer
{
    /// <summary>The level comes to the next limit.</summary>
    Limit,

    /// <summary>Friends hear of a stage that has begun.</summary>
    Tell,
}

internal sealed class FeelsMoodRule(GameMoods moods)
    : Rule<FeelsMood, MoodState>, IReactTo<Attached>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<Struck>, IReactTo<Harmed>, IReactInRole<Struck, AsSource>, IReactInRole<Harmed, AsSource>,
        IReactTo<ThreatRose>, IReactTo<Noticed>, IReactTo<LostSightOf>, IReactTo<Forgotten>, IReactTo<ChangeMood>, IReactTo<ControlChanged>, IReactTo<FriendEvent>, IReactTo<MoodOfKindChanged>, IReactTo<Ended>, IReactToWatched<Ended>, IReactToTimer<MoodTimer>
{
    // A level that is worked out from the time can miss a limit by less than anybody means.
    private const double Rounding = 1e-6;

    private static readonly Refusal FeelsAlready = new("they feel that already") { Kind = new("ore:same-as-present") };

    private readonly GameMoods _moods = moods;

    /// <summary>What begins a stage.</summary>
    /// <param name="Source">Towards whom.</param>
    /// <param name="Status">What it gives, or null for the status of the stage.</param>
    /// <param name="Factor">How much later rises count, or null for as the mood says.</param>
    /// <param name="IsAnew">Whether it begins the stage also while that holds.</param>
    /// <param name="HeardFrom">Where the friend was of whom it is news, or null if it is none.</param>
    private readonly record struct Cause(EntityId Source, ActiveStatus? Status = null, double? Factor = null, bool IsAnew = false, Vector3? HeardFrom = null);

    /// <summary>What was asked for as a stage began.</summary>
    /// <param name="Rule">The rule of the mood.</param>
    /// <param name="Status">The status that was asked for.</param>
    /// <param name="Before">The state before.</param>
    /// <param name="Acts">Whether the stage does something as it begins.</param>
    /// <param name="HeardFrom">As <see cref="Cause.HeardFrom"/>.</param>
    private readonly record struct Asked(FeelsMoodRule Rule, WeakId Status, MoodState Before, bool Acts, Vector3? HeardFrom);

    /// <summary>What has happened.</summary>
    /// <param name="On">The event.</param>
    /// <param name="Source">Who caused it.</param>
    /// <param name="Kind">By what a threat rose, or the mood of a friend.</param>
    /// <param name="Harm">The harm, for a mood that reads it.</param>
    /// <param name="Friend">To whom it happened, if not to the owner.</param>
    /// <param name="IsLeader">Whether that one leads the group.</param>
    /// <param name="HeardFrom">As <see cref="Cause.HeardFrom"/>.</param>
    private readonly record struct Happened(
        MoodEvent On, EntityId Source, DefinitionId Kind = default, AnsweredHarm? Harm = null, EntityId Friend = default, bool IsLeader = false, Vector3? HeardFrom = null);

    protected override StackId? GetStack(FeelsMood parameters) => _moods.PlanOf(parameters.Mood.Definition).Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<FeelsMood> arriving) => StackAnswer.KeepPresent(FeelsAlready);

    protected override bool Hears(Type happened) =>
        happened == typeof(Struck) || happened == typeof(Harmed) ? _moods.Follow(MoodEvent.Harmed) || _moods.Follow(MoodEvent.Kills)
            : happened == typeof(ThreatRose) ? _moods.Follow(MoodEvent.Threat)
            : happened == typeof(Noticed) ? _moods.Follow(MoodEvent.Noticed)
            : happened == typeof(LostSightOf) ? _moods.Follow(MoodEvent.LostSight)
            : happened == typeof(Ended) ? _moods.HasKinds
            : happened != typeof(Forgotten) || _moods.Follow(null);

    public void React(RuleContext rule, in Attached happened)
    {
        SetState(rule, new MoodState { Share = 1, SinceTick = rule.Tick });
        WorldView world = rule.World;
        if (PlanOf(rule).FollowsDeaths && world.FindParameters<MoodsOfAll>(world.Entity) is null)
        {
            rule.Attach(new Attach(world.Entity, MoodsOfAll.Instance), out _).MayBeRefused();
        }
        LookAhead(rule, PlanOf(rule));
    }

    public void React(RuleContext rule, in FellAsleep happened)
    {
        SetState(rule, Now(rule) with { Rate = 0 });
        if (State(rule).Stage > 0 && rule.World.TryResolve(State(rule).Feeler, out EntityId feeler))
        {
            TellKind(rule, feeler);
        }
    }

    public void React(RuleContext rule, in Ended happened) => TellKindIfHeld(rule);

    // Whoever died is calm, and a status that ended meanwhile was missed.
    public void React(RuleContext rule, in Awoke happened)
    {
        MoodState state = State(rule);
        SetState(rule, state with { SinceTick = rule.Tick, CalmSince = state.CalmSince + (rule.Tick - state.SinceTick), Feeler = new WeakId(rule.Wearer) });
        if ((happened.Reasons & SleepReasons.OwnerDead) != SleepReasons.None || (state.Status != default && !rule.World.TryResolve(state.Status, out _)))
        {
            CalmDown(rule);
        }
        // Another of its kind may hold a stage since then.
        else if (state.Stage > 0 && GameMoods.IsHeldBack(rule.World, rule.Wearer, Parameters(rule).Mood.Definition, holds: false))
        {
            EndStage(rule, Now(rule));
        }
        else
        {
            TellKindIfHeld(rule);
        }
        LookAhead(rule, PlanOf(rule));
    }

    public void React(RuleContext rule, in Struck happened) => Suffer(rule, happened.Outcome);

    public void React(RuleContext rule, in Harmed happened) => Suffer(rule, happened.Outcome);

    public void ReactInRole(RuleContext rule, in Struck happened, AsSource role) => Kill(rule, happened.Outcome);

    public void ReactInRole(RuleContext rule, in Harmed happened, AsSource role) => Kill(rule, happened.Outcome);

    public void React(RuleContext rule, in ThreatRose happened) => Hear(rule, new(MoodEvent.Threat, happened.Other, happened.Kind, HeardFrom: happened.HeardFrom));

    public void React(RuleContext rule, in Noticed happened) => Hear(rule, new(MoodEvent.Noticed, happened.Other, HeardFrom: happened.HeardFrom));

    public void React(RuleContext rule, in LostSightOf happened) => Hear(rule, new(MoodEvent.LostSight, happened.Other));

    // It raises nothing, but whether somebody is in sight can be read.
    public void React(RuleContext rule, in Forgotten happened) => LookAgain(rule);

    public void React(RuleContext rule, in ControlChanged happened) => LookAgain(rule);

    // Whoever died can be gone already, and who did it too.
    public void React(RuleContext rule, in FriendEvent happened) =>
        Hear(rule, new(
            happened.On, rule.World.Exists(happened.Source) ? happened.Source : default, happened.Mood, Friend: rule.World.Exists(happened.Friend) ? happened.Friend : default,
            IsLeader: happened.IsLeader, HeardFrom: happened.Place));

    public void React(RuleContext rule, in MoodOfKindChanged happened)
    {
        MoodDefinition mood = Parameters(rule).Mood.Definition;
        if (happened.Kind == mood.Kind && happened.Mood != mood.Id)
        {
            LookAgain(rule);
        }
    }

    public void ReactToTimer(RuleContext rule, MoodTimer timer, int times)
    {
        if (timer == MoodTimer.Limit)
        {
            LookAgain(rule);
        }
        else if (State(rule).Stage > 0)
        {
            _moods.TellFriends(rule, rule.Wearer, MoodEvent.FriendMood, PlanOf(rule).Definition.Id, SourceOf(rule, State(rule)));
        }
    }

    public void React(RuleContext rule, in ChangeMood happened)
    {
        if (happened.Mood != Parameters(rule).Mood.Id || !Feels(rule))
        {
            return;
        }
        MoodPlan plan = PlanOf(rule);
        MoodState state = WithRecovery(rule, plan, Now(rule));
        double level = Math.Clamp(Math.Max(state.Level + Finite(happened.Add), Finite(happened.To)), 0, plan.Definition.Most);
        GoOn(
            rule, plan, state with { Level = level, Source = level > state.Level && state.Stage == 0 ? WeakOf(happened.By) : state.Source },
            Raises(state, Finite(happened.Add), Finite(happened.To)) || happened.Status is not null ? new Cause(happened.By, happened.Status, happened.DiminishesBy, IsAnew: happened.Status is not null) : null);
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Ended happened)
    {
        if (State(rule).Status == new WeakId(watched))
        {
            CalmDown(rule);
            LookAhead(rule, PlanOf(rule));
        }
    }

    private void Suffer(RuleContext rule, in HarmOutcome harm)
    {
        if (harm.LifeLost > 0)
        {
            Hear(rule, new(MoodEvent.Harmed, harm.Context.Source, Harm: PlanOf(rule).ReadsHarm ? HarmOf(harm) : null));
        }
    }

    // Only for a mood that reads it.
    [IgnoreAllocation]
    private static AnsweredHarm HarmOf(in HarmOutcome harm) => new(harm.AfterResistance, harm.LifeLost, 0, harm.Result.CriticalFactor ?? 1);

    private void Kill(RuleContext rule, in HarmOutcome harm)
    {
        if (harm.Change.Dies && harm.Context.Target != rule.Wearer)
        {
            Hear(rule, new(MoodEvent.Kills, harm.Context.Target));
        }
    }

    private void Hear(RuleContext rule, in Happened happened)
    {
        if (!Feels(rule))
        {
            return;
        }
        MoodPlan plan = PlanOf(rule);
        MoodState state = WithRecovery(rule, plan, Now(rule));
        Cause? cause = null;
        for (int index = 0; index < plan.Rises.Length; index++)
        {
            MoodPlan.Rise rise = plan.Rises[index];
            if (!IsAbout(rise, happened))
            {
                continue;
            }
            double level = LevelAfter(rule, plan, state, rise.Of, happened, out bool raises);
            state = state with { Level = level, Source = level > state.Level && state.Stage == 0 ? WeakOf(happened.Source) : state.Source };
            if (raises && cause is null && FindStage(rule, plan, state) > state.Stage)
            {
                cause = new Cause(happened.Source, rise.Status, rise.Of.DiminishesBy, HeardFrom: happened.HeardFrom);
            }
        }
        GoOn(rule, plan, state, cause);
    }

    private static bool IsAbout(in MoodPlan.Rise rise, in Happened happened) =>
        rise.Of.On == happened.On
        && (rise.Of.Kinds is not { } kinds || IsAmong(kinds, happened.Kind))
        && (rise.Of.Mood is not { } mood || mood.Definition.Id == happened.Kind)
        && (rise.Of.Who != MoodFriend.Leader || happened.IsLeader)
        && !(rise.ReadsFriend && happened.Friend == default);

    private void LookAgain(RuleContext rule)
    {
        if (Feels(rule))
        {
            GoOn(rule, PlanOf(rule), Now(rule), cause: null);
        }
    }

    // It ends as soon as they do not feel it any more.
    private bool Feels(RuleContext rule)
    {
        if (_moods.IsFeltBy(rule.World, rule.Wearer, Parameters(rule).Mood.Definition))
        {
            return true;
        }
        rule.StopTimer(MoodTimer.Limit);
        if (State(rule) is { Level: > 0 } or { Rate: not 0 } or { Stage: > 0 })
        {
            EndStatus(rule, State(rule).Status);
            CalmDown(rule);
            SetState(rule, State(rule) with { Rate = 0 });
        }
        return false;
    }

    private void GoOn(RuleContext rule, MoodPlan plan, MoodState state, Cause? cause)
    {
        int stage = FindStage(rule, plan, state);
        if (stage > 0 && GameMoods.IsHeldBack(rule.World, rule.Wearer, plan.Definition, holds: state.Stage > 0))
        {
            stage = 0;
        }
        if (stage > state.Stage || (stage > 0 && cause is { IsAnew: true }))
        {
            Begin(rule, plan, state, stage, cause ?? new Cause(SourceOf(rule, state)), acts: true);
        }
        else if (stage == 0 && state.Stage > 0)
        {
            EndStage(rule, state);
        }
        else if (stage < state.Stage)
        {
            Begin(rule, plan, state, stage, new Cause(SourceOf(rule, state)), acts: false);
        }
        else
        {
            SetState(rule, state);
        }
        LookAhead(rule, plan);
    }

    // The level goes on.
    private void EndStage(RuleContext rule, in MoodState state)
    {
        SetState(rule, state with { Stage = 0, Status = default, Share = state.ShareAfterStage, CalmSince = rule.Tick });
        EndStatus(rule, state.Status);
        TellKind(rule, rule.Wearer);
    }

    private void TellKindIfHeld(RuleContext rule)
    {
        if (State(rule).Stage > 0)
        {
            TellKind(rule, rule.Wearer);
        }
    }

    private void TellKind(RuleContext rule, EntityId who)
    {
        MoodDefinition mood = Parameters(rule).Mood.Definition;
        if (mood.Kind is { } kind)
        {
            rule.Request(_moods.KindChanged, new MoodOfKindChanged(who, kind, mood.Id)).MayBeRefused();
        }
    }

    // A stage that is reached from below has begun.
    private void HasBegun(RuleContext rule, MoodPlan plan, int stage, int before)
    {
        if (before == 0)
        {
            TellKind(rule, rule.Wearer);
        }
        if (plan.IsToldToFriends)
        {
            // In the next step, or a panic would go through a whole group in this one.
            rule.StartTimer(MoodTimer.Tell, 1f / rule.World.TicksPerSecond);
        }
        Act(rule, plan, stage);
    }

    private void Begin(RuleContext rule, MoodPlan plan, in MoodState state, int stage, in Cause cause, bool acts)
    {
        MoodState next = state with
        {
            Stage = stage,
            Status = default,
            Source = WeakOf(cause.Source),
            Feeler = new WeakId(rule.Wearer),
            Share = cause.IsAnew ? state.ShareAfterStage : state.Share,
            HeldFactor = cause.Factor ?? (state.Stage > 0 && !cause.IsAnew ? state.HeldFactor : plan.Definition.Diminishes?.Factor ?? 1),
        };
        if ((cause.Status ?? plan.Stages[stage - 1].Status) is not { } status)
        {
            SetState(rule, next);
            EndStatus(rule, state.Status);
            if (acts)
            {
                HasBegun(rule, plan, stage, state.Stage);
            }
            return;
        }
        Attach attach = new(rule.Wearer, status) { Source = rule.World.Exists(cause.Source) ? cause.Source : default(EntityId), Lasts = Lasts.WithRule };
        Request<AttachOutcome> request = rule.Attach(attach, out EntityId use);
        SetState(rule, next with { Status = new WeakId(use) });
        Asked asked = new(this, new WeakId(use), state, acts, cause.HeardFrom);
        request.Then(asked, static (rule, outcome, asked) => asked.Rule.Arrive(rule, outcome.Use, asked))
            .IfRefused(asked, static (rule, _, asked) => asked.Rule.GoBack(rule, asked));
    }

    private void Arrive(RuleContext rule, EntityId use, in Asked asked)
    {
        MoodState state = State(rule);
        // Something else may have begun another in the same step.
        if (state.Status != asked.Status)
        {
            return;
        }
        // One of theirs may have been renewed in its place.
        SetState(rule, state with { Status = new WeakId(use) });
        if (!rule.Watch(use))
        {
            CalmDown(rule);
            LookAhead(rule, PlanOf(rule));
            return;
        }
        if (asked.Before.Status != new WeakId(use))
        {
            EndStatus(rule, asked.Before.Status);
        }
        if (GivesTarget(rule.World, use) && Brains.HasNewsDelay(rule.World, rule.Wearer))
        {
            rule.Request(_moods.Brains.Rethink, new Rethink(rule.Wearer, asked.HeardFrom)).MayBeRefused();
        }
        if (asked.Acts)
        {
            HasBegun(rule, PlanOf(rule), state.Stage, asked.Before.Stage);
        }
    }

    private static bool GivesTarget(WorldView world, EntityId status)
    {
        if (world.GetSource(status) is var source && source != default && source != world.GetOwner(status)
            && world.GetParameters(status) is ActiveStatus { Status.Definition.Gives: { } gives })
        {
            for (int index = 0; index < gives.Count; index++)
            {
                if (gives.GetAt(index).Value is ForcedTarget)
                {
                    return true;
                }
            }
        }
        return false;
    }

    // The next event tries again.
    private void GoBack(RuleContext rule, in Asked asked)
    {
        MoodState state = State(rule);
        if (state.Status != asked.Status)
        {
            return;
        }
        MoodState before = asked.Before;
        SetState(rule, state with { Stage = before.Stage, Status = before.Status, Source = before.Source, HeldFactor = before.HeldFactor, Share = before.Share });
        if (before.Stage == 0)
        {
            TellKind(rule, rule.Wearer);
        }
        if (before.Status != default && !rule.World.TryResolve(before.Status, out _))
        {
            CalmDown(rule);
        }
        LookAhead(rule, PlanOf(rule));
    }

    private static void EndStatus(RuleContext rule, WeakId status)
    {
        if (rule.World.TryResolve(status, out EntityId use))
        {
            rule.End(use);
        }
    }

    private void CalmDown(RuleContext rule)
    {
        MoodState state = State(rule);
        TellKindIfHeld(rule);
        SetState(rule, state with
        {
            Level = 0,
            SinceTick = rule.Tick,
            Stage = 0,
            Status = default,
            Source = default,
            Share = state.ShareAfterStage,
            CalmSince = state.Stage > 0 ? rule.Tick : state.CalmSince,
        });
    }

    // Made as a stage begins. A command may keep the scope for its callbacks, so it is not given back to the pool.
    [IgnoreAllocation]
    private void Act(RuleContext rule, MoodPlan plan, int stage)
    {
        PlannedAction[] actions = plan.Stages[stage - 1].Do;
        if (actions.Length == 0)
        {
            return;
        }
        EntityId source = SourceOf(rule, State(rule));
        FactScope scope = source == default ? new(_moods.Names, rule.World, (MoodPlan.User, rule.Wearer))
            : new(_moods.Names, rule.World, (MoodPlan.User, rule.Wearer), (CombatRules.Source, source));
        foreach (PlannedAction action in actions)
        {
            action.Start(rule, scope, rule.Wearer, plan);
        }
    }

    // Works out how fast the level changes from now on, and waits for the next limit.
    private void LookAhead(RuleContext rule, MoodPlan plan)
    {
        MoodState state = State(rule);
        double rate = 0;
        if (plan.Definition.PerSecond is { } perSecond && Feels(rule))
        {
            FactScope scope = RentScope(rule, SourceOf(rule, state));
            rate = Finite(perSecond.Evaluate(scope));
            scope.Return();
        }
        if (rate != state.Rate)
        {
            state = Now(rule) with { Rate = rate };
            SetState(rule, state);
        }
        double? next = null;
        if (rate < 0 && state.Stage > 0)
        {
            // Without a lower limit that can be reached the stage holds down to its upper one.
            next = UntilOf(rule, plan, state.Stage) is var until && until < double.PositiveInfinity ? until : AtOf(rule, plan, state.Stage);
        }
        for (int stage = state.Stage + 1; rate > 0 && stage <= plan.Stages.Length; stage++)
        {
            if (AtOf(rule, plan, stage) is var at && at > state.Level && at <= plan.Definition.Most)
            {
                next = Math.Min(next ?? at, at);
            }
        }
        // A limit that is not finite is never reached.
        if (next is { } limit && (float)Math.Max(0, (limit - state.LevelAt(rule.Tick, rule.World.TicksPerSecond, plan.Definition.Most)) / rate) is var seconds && float.IsFinite(seconds))
        {
            rule.StartTimer(MoodTimer.Limit, seconds);
        }
        else
        {
            rule.StopTimer(MoodTimer.Limit);
        }
    }

    // The highest that is reached, or that holds until its lower limit.
    private int FindStage(RuleContext rule, MoodPlan plan, in MoodState state)
    {
        for (int stage = plan.Stages.Length; stage > 0; stage--)
        {
            if (state.Level >= AtOf(rule, plan, stage) - Rounding || (stage <= state.Stage && state.Level > UntilOf(rule, plan, stage) + Rounding))
            {
                return stage;
            }
        }
        return 0;
    }

    private double AtOf(RuleContext rule, MoodPlan plan, int stage) => LimitOf(rule, plan.Stages[stage - 1].At);

    private double UntilOf(RuleContext rule, MoodPlan plan, int stage) => plan.Stages[stage - 1].Until is { } until ? LimitOf(rule, until) : 0;

    private double LimitOf(RuleContext rule, Formula formula)
    {
        if (formula.IsConstant)
        {
            return formula.Evaluate(null);
        }
        FactScope scope = FactScope.Rent(_moods.Names, rule.World, (FactNames.Owner, rule.Wearer));
        float limit = formula.Evaluate(scope);
        scope.Return();
        return limit;
    }

    private double LevelAfter(RuleContext rule, MoodPlan plan, in MoodState state, MoodRise rise, in Happened happened, out bool raises)
    {
        FactScope scope = RentScope(rule, happened.Source, happened.Friend);
        scope.AlsoLent = happened.Harm;
        double level = state.Level;
        raises = false;
        if (rise.If?.Holds(scope) != false)
        {
            double number = Finite((rise.Add ?? rise.To!).Evaluate(scope));
            double counted = number > 0 ? number * state.Share : number;
            (double add, double to) = rise.Add is not null ? (counted, 0d) : (0d, counted);
            raises = Raises(state, add, to);
            level = Math.Max(level + add, to);
        }
        scope.Return();
        return Math.Clamp(level, 0, plan.Definition.Most);
    }

    // Also at the highest level, where nothing rises.
    private static bool Raises(in MoodState state, double add, double to) => add > 0 || (to > 0 && to >= state.Level);

    private FactScope RentScope(RuleContext rule, EntityId other, EntityId friend = default)
    {
        // Names of two, such as the distance, read a target.
        FactScope scope = FactScope.Rent(
            _moods.Names, rule.World, (FactNames.Owner, rule.Wearer), (CombatRules.Source, other), (CombatRules.Target, rule.Wearer), (MoodPlan.Friend, friend), (MoodPlan.User, rule.Wearer));
        scope.MayLack = CombatRules.Source;
        KnownEnemy about = other != default && _moods.Brains.Options.Awareness.TryGetKnown(rule.World, rule.Wearer, other, out KnownOther known)
            ? new(other, known.Threat, known.SecondsSinceThreat, 0, IsAttackedByLeader: false, known.IsSeen, default)
            : new(other, 0, double.PositiveInfinity, 0, IsAttackedByLeader: false, IsSeen: false, default);
        scope.About = EnemyNames.Of(rule.Wearer, about, reach: 0, greatestThreat: 0, _moods.Brains.Options);
        return scope;
    }

    private static MoodState WithRecovery(RuleContext rule, MoodPlan plan, in MoodState state) =>
        state is { Stage: 0, Share: < 1 } && plan.Definition.Diminishes?.Seconds is { } seconds && rule.Tick - state.CalmSince >= seconds * rule.World.TicksPerSecond ? state with { Share = 1 } : state;

    private static MoodState Now(RuleContext rule)
    {
        MoodState state = State(rule);
        return state with { Level = state.LevelAt(rule.Tick, rule.World.TicksPerSecond, Parameters(rule).Mood.Definition.Most), SinceTick = rule.Tick };
    }

    private MoodPlan PlanOf(RuleContext rule) => _moods.PlanOf(Parameters(rule).Mood.Definition);

    private static EntityId SourceOf(RuleContext rule, in MoodState state) => rule.World.TryResolve(state.Source, out EntityId source) ? source : default;

    private static WeakId WeakOf(EntityId who) => who == default ? default : new WeakId(who);

    private static bool IsAmong(IReadOnlyList<DefinitionId> kinds, DefinitionId kind)
    {
        for (int index = 0; index < kinds.Count; index++)
        {
            if (kinds[index] == kind)
            {
                return true;
            }
        }
        return false;
    }

    // What is no number changes nothing, and what is without end goes to the limit.
    private static double Finite(double number) => double.IsNaN(number) ? 0 : Math.Clamp(number, -1e9, 1e9);
}
