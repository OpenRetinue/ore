// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

internal sealed partial class BrainRule(BrainOptions options, Brains brains, TurnKind turns)
    : Rule<Brain, BrainState>, IRunEachStep, IReactTo<Attached>, IReactTo<Ended>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<Woke>, IReactTo<Noticed>, IReactTo<Forgotten>, IReactTo<StruckUnseen>,
        IReactTo<NearnessChanged>, IReactTo<ThreatRose>, IReactTo<ThreatFell>, IReactTo<Rethink>, IReactTo<BeginBeats>, IReactTo<ProjectileAimed>, IReactTo<ProjectileAimedAtOther>, IReactTo<TelegraphAppeared>, IReactTo<BlowAimed>, IReactTo<StartedRuleEnded>, IReactTo<SetChosen>, IReactToWatched<LeaderChanged>,
        IReactToWatched<WalkBegan>, IReactToWatched<WalkEnded>, IReactTo<AutocastChanged>, IReactInRole<AbilityUsed, AsSource>, IReactTo<AbilityMissed>, IReactToTimer<BrainTimer>
{
    private static readonly Refusal DecidesLikeThat = new("they decide like that already") { Kind = new("ore:same-as-present") };

    // Which of the numbers that follow from the draw of a brain is for the spread of news. The choices take those from 0 on.
    private const int NewsDraw = int.MaxValue;

    private readonly BrainOptions _options = options;
    private readonly Brains _brains = brains;
    private readonly TurnKind _turns = turns;

    public StepPhase Phase => StepPhase.Decisions;

    protected override StackId? GetStack(Brain parameters) => Brains.Stack;

    protected override double? GetStrength(Brain parameters) => parameters.Priority;

    protected override bool SleepsWhileHeld(Brain parameters) => true;

    protected override bool Hears(Type happened) =>
        happened != typeof(ProjectileAimedAtOther) || ((_options.Warnings & BrainWarnings.Shots) != 0 && _brains.HasAnswerToShotsAtOthers);

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Brain> arriving) =>
        present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(DecidesLikeThat)
            : present.Parameters is Brain other && other.Priority != arriving.Parameters.Priority ? StackAnswer.KeepBoth
            : StackAnswer.Replace;

    protected override string? FindFault(Brain parameters) =>
        !(parameters.Period > 0 && float.IsFinite(parameters.Period))
            || !(parameters.ReactionSeconds >= 0 && float.IsFinite(parameters.ReactionSeconds))
            || !(parameters.ReactionSpreadSeconds >= 0 && float.IsFinite(parameters.ReactionSpreadSeconds))
            ? "nobody decides in such times"
            : !(parameters.BlowNoticeChance is >= 0 and <= 1) ? "'blowNoticeChance' is a chance, from 0 to 1"
            : parameters.Choices.Count > 64 ? "nobody has more than 64 choices"
            : parameters.NewsDelay?.FindFault() ?? FindChoiceFault(parameters.Choices);

    private string? FindChoiceFault(IReadOnlyList<ChoiceSettings> choices)
    {
        for (int index = 0; index < choices.Count; index++)
        {
            if (!_brains.IsKnown(choices[index]))
            {
                return Unknown(choices[index]);
            }
        }
        for (int index = 0; index < choices.Count; index++)
        {
            if ((choices[index].FindFault() ?? choices[index].FindFormulaFault(_brains.Names)) is { } fault)
            {
                return fault;
            }
        }
        return null;
    }

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Unknown(ChoiceSettings choice) => $"{choice.GetType().Name} is no choice of this game";

    // Every brain that is attached comes by here first.
    protected override Refusal? Check(Brain parameters, EntityId owner, WorldView world)
    {
        CountingFromOrder.In(world).Note(parameters);
        return parameters.Period * world.TicksPerSecond >= 1 ? null : Mistakes.Mistake("nobody decides in such times");
    }

    private bool LetGo(RuleContext rule, EntityId order) => _options.FinishesAbilities && _options.Abilities?.LetGo(rule, order) == true;

    public void Run(RuleContext rule)
    {
        BrainState state = State(rule);
        bool isDue = state.IsDue && rule.Tick >= state.DueTick;
        bool isTheirTurn = rule.Tick >= state.SetsOutAt;
        bool isGap = rule.Tick >= state.GapAt;
        bool isBeat = rule.Tick >= state.BeatAt;
        bool seesBlow = rule.Tick == state.Incoming.NoticedAt && state.Incoming.IsComing(rule.World);
        if ((!isDue && !isTheirTurn && !isGap && !isBeat && !seesBlow)
            || !rule.World.TryGetPlace(rule.Owner, out _)
            || _options.Life.CheckThatItCanAct(rule.World, rule.Owner) is not null)
        {
            return;
        }
        // Nothing of the state has changed yet, so whoever waits finds the same reasons in the next step. A blow that comes does not wait.
        bool decides = isDue || seesBlow || !state.IsDue;
        if (decides && !seesBlow && !(isDue && state.AnswersBlow) && !rule.TryTakeTurn(_turns))
        {
            return;
        }
        state = isTheirTurn ? state with { SetsOutAt = null } : state;
        state = isGap ? state with { GapAt = null } : state;
        state = isBeat ? state with { BeatAt = null, BeatDraw = rule.Random.NextDouble() } : state;
        // Whoever still has to take something in sets out with the decision about that, or they would react to it sooner.
        if (!decides)
        {
            SetState(rule, state);
            return;
        }
        state = isDue ? state with { IsDue = false, AnswersBlow = false, Share = null } : state;
        // First, since a choice of the game may throw, and they would ask it again in each step.
        SetState(rule, state);
        Decide(rule, state);
        TellIfOver(rule);
    }

    // An order against somebody else tells it by itself, once it is not refused.
    private void TellIfOver(RuleContext rule)
    {
        bool isOver;
        try
        {
            isOver = IsOver(rule);
        }
        catch (Exception error)
        {
            // What they have just decided still counts.
            rule.ReportFailure("Whether a fight is over", rule.Owner, error);
            return;
        }
        if (isOver)
        {
            TellTarget(rule, default);
        }
    }

    private bool IsOver(RuleContext rule)
    {
        BrainState state = State(rule);
        WorldView world = rule.World;
        if (state.Told == default || (world.TryResolve(state.Target, out EntityId target) && _options.IsHostile(world, rule.Owner, target)))
        {
            return false;
        }
        using RentedList<EntityId> rules = new();
        world.FindRules(rule.Owner, rules.List);
        DecisionContext context = new(_brains, world, rule.Owner, rule.Id, Parameters(rule), rules.List) { Kept = world.TryResolve(state.Kept, out EntityId kept) ? kept : default };
        bool counts = world.TryResolve(state.Told, out EntityId told) && context.IsEnemy(told) && !context.Ignores(told)
            && _options.Awareness.TryGetKnown(world, rule.Owner, told, out _);
        return !counts && !HasEnemies(context, Parameters(rule));
    }

    // Whoever falls while an ability cools down leaves the fight to the next one.
    private static bool HasEnemies(in DecisionContext context, Brain brain)
    {
        using RentedList<EntityId> enemies = new();
        for (int index = 0; index < brain.Choices.Count && enemies.List.Count == 0; index++)
        {
            (brain.Choices[index] as AgainstEnemies)?.FindEnemies(context, enemies.List);
        }
        return enemies.List.Count > 0;
    }

    private void TellTarget(RuleContext rule, EntityId now)
    {
        BrainState state = State(rule);
        WeakId next = now == default ? default : new WeakId(now);
        if (state.Told != next)
        {
            SetState(rule, state with { Told = next });
            rule.Request(_brains.TargetChanged, new TargetChanged(rule.Owner, state.Told, now)).MayBeRefused();
        }
    }

    private static Vector3? PlaceOf(RuleContext rule, EntityId who) =>
        who != default && rule.World.Exists(who) && rule.World.TryGetPlace(who, out NavigationPlace place) ? place.Position : null;

    // It is not drawn for each piece of news, or the more often they hear of something, the sooner they would react.
    private static double NewsDelayOf(RuleContext rule, in BrainState state, Brain brain, Vector3? heardFrom) =>
        brain.NewsDelay is { } delay && heardFrom is { } there && rule.World.TryGetPlace(rule.Owner, out NavigationPlace own)
            ? delay.SecondsAt(Vector3.Distance(own.Position, there), RandomNumbers.Derive(state.Draw, NewsDraw)) : 0;

    // Of several reasons the one that asks for the earliest decision counts.
    private static void SetDue(RuleContext rule, bool atOnce, Vector3? heardFrom = null, bool isBlow = false)
    {
        BrainState state = State(rule);
        if (isBlow && !state.AnswersBlow)
        {
            state = state with { AnswersBlow = true };
            SetState(rule, state);
        }
        long tick = rule.Tick;
        double? share = null;
        if (!atOnce)
        {
            Brain brain = Parameters(rule);
            double seconds = brain.ReactionSeconds;
            if (brain.ReactionSpreadSeconds > 0)
            {
                // Whoever is about to react is not drawn for again, or the more happens, the sooner they would.
                share = state.IsDue ? state.Share : rule.Random.NextDouble();
                if (share is not { } drawn)
                {
                    return;
                }
                seconds += drawn * brain.ReactionSpreadSeconds;
            }
            tick = TickAfter(rule, seconds + NewsDelayOf(rule, state, brain, heardFrom));
        }
        if (!state.IsDue || tick < state.DueTick)
        {
            SetState(rule, state with { IsDue = true, DueTick = tick, Share = share });
        }
    }

    // An order lasts as long as the brain that gave it, which only sleeps when another one takes over, and it would be in the way. That one may hear later that it sleeps, or not
    // at all if it slept already, so a use that goes on is let go from here too.
    private void EndOrdersOfOthers(RuleContext rule)
    {
        using RentedList<EntityId> brains = new();
        rule.World.FindStack(rule.Owner, Brains.Stack, brains.List);
        foreach (EntityId brain in brains.List)
        {
            if (brain != rule.Id && rule.World.TryGetState(brain, out BrainState state) && rule.World.TryResolve(state.Order, out EntityId order)
                && !LetGo(rule, order))
            {
                rule.End(order);
            }
        }
    }

    private void Decide(RuleContext rule, BrainState state)
    {
        WorldView world = rule.World;
        EntityId owner = rule.Owner;
        if (_brains.WakesOn(Parameters(rule), ChoiceEvents.LeaderChanged) && world.TryGetGroup(owner, out EntityId group))
        {
            rule.Watch(group);
        }
        EntityId present = _brains.FindPresent(world, owner);
        if (_brains.IsLetGo(world, present))
        {
            return;
        }
        bool isOwn = present != default && state.Order == new WeakId(present);
        using RentedList<EntityId> rules = new();
        world.FindRules(owner, rules.List);
        bool isSteered = Brains.IsSteered(world, rules.List);
        if (isSteered || (present != default && !isOwn && !_brains.MayReplace(world, present)))
        {
            if (_brains.ComesBetweenOrders(world, owner, Parameters(rule)))
            {
                SetState(rule, DecideBetweenOrders(rule, state, present, rules.List, isSteered));
            }
            return;
        }
        Brain brain = Parameters(rule);
        DecisionContext context = new(_brains, world, owner, rule.Id, brain, rules.List);
        if (brain.SecondsPerRank is not null && context.TryGetAnchor(out EntityId followed, out _) && followed != default)
        {
            rule.Watch(followed);
        }
        context = Brains.WithPresent(context, brain, isOwn ? present : default, ref state) with { Below = present };
        context = WithBeatOfFight(rule, context, brain, ref state);
        bool goesOn = context.Present is not null;
        bool isLetGo = isOwn && !goesOn;
        if (context.LetGo != default && world.CanTarget(owner, context.LetGo))
        {
            Ignore(rule, context.LetGo, IgnoreSecondsOf(rule));
        }
        if (context.ForgetsBlow)
        {
            rule.End(FindBlow(rule));
        }
        bool interrupts = _brains.Interrupts(context, brain, state, out int index, out Chosen chosen);
        if (!interrupts)
        {
            index = _brains.Ask(context, brain, state, goesOn ? state.Choice : brain.Choices.Count - 1, answers: null, out chosen);
        }
        state = AfterBeat(rule, state, chosen);
        if (chosen.Order is not { } order)
        {
            if (isLetGo || (goesOn && chosen.IsRest && index < state.Choice))
            {
                rule.End(present);
            }
            SetState(rule, state);
            return;
        }
        // An ability can be for a friend.
        bool isAgainst = chosen.Target != default && _options.IsHostile(world, owner, chosen.Target);
        bool isUnderWay = (order is UseAbility || context.Present is UseAbility) && Abilities.IsUnderWay(world, owner);
        if (goesOn && ((index == state.Choice && chosen.Target == context.Target && !chosen.IsRenewed) || order.Equals(world.GetParameters(present))))
        {
            SetState(rule, state with { Choice = index });
            return;
        }
        if (isAgainst && !_options.Awareness.TryGetKnown(world, owner, chosen.Target, out _))
        {
            _options.Awareness.Notice(rule, owner, chosen.Target, NoticedBy.Friend);
        }
        if (order is UseAbility { Ability.Definition.IsImmediate: true })
        {
            // It takes the place of no order, so the present one stays that of this brain, or ends here if its target is let go.
            if (goesOn)
            {
                rule.Attach(new Attach(owner, order), out _).MayBeRefused();
                SetState(rule, state);
                return;
            }
            if (isLetGo)
            {
                rule.End(present);
                isLetGo = false;
            }
        }
        if (goesOn && index != state.Choice && order is UseAbility { IsAutocast: true })
        {
            PutInFront(rule, order);
            SetState(rule, state with { Draw = rule.Random.NextDouble() });
            return;
        }
        // An ability can be for the dead, and watches its target by itself.
        bool isBound = chosen.Target != default && order is not UseAbility;
        bool waits = goesOn && chosen.IsNext && index == state.Choice && chosen.Target == context.Target && context.Present is UseAbility && isUnderWay;
        Attach attach = new(owner, waits && order is UseAbility next ? next with { IsNext = true } : order)
        {
            Lasts = Lasts.WithRule,
            BoundTo = isBound ? [chosen.Target] : null,
            Placing = waits ? Placing.AtEndOrReplace : Placing.Replace,
        };
        EntityId use = Issue(rule, attach, isAgainst ? chosen.Target : default, goesOn ? state : state with { Order = default, Target = default }, isLetGo ? new WeakId(present) : default);
        // Until the change is over. If it is broken off, nobody tries again at once.
        if (order is UseAbility { Set: { } set } && brain.Choices[index] is UseAbilities { OtherSets: not null } && world.GetChosenSet(owner) != set)
        {
            KeepSet(rule, world.GetSwitchSeconds(owner) + IgnoreSecondsOf(rule));
        }
        bool isKept = isAgainst && brain.Choices[index] is AgainstEnemies { KeepsTarget: true };
        if (isAgainst && state.Target != new WeakId(chosen.Target))
        {
            TellTheOthers(rule, chosen.Target);
        }
        SetState(rule, state with
        {
            Kept = isKept ? new WeakId(chosen.Target) : state.Kept,
            Order = new WeakId(use),
            Target = chosen.Target == default ? default : new WeakId(chosen.Target),
            Choice = index,
            IsAbility = order is UseAbility,
        });
    }

    private static DecisionContext WithBeatOfFight(RuleContext rule, scoped in DecisionContext context, Brain brain, scoped ref BrainState state)
    {
        if (brain.BeatsInFight is not { } choice)
        {
            return context;
        }
        if (state.BeatAt is null && state.BeatDraw is null)
        {
            using RentedList<EntityId> enemies = new();
            choice.FindEnemies(context, enemies.List);
            state = enemies.List.Count > 0 ? state with { BeatDraw = rule.Random.NextDouble() } : state;
        }
        else if (!context.IsEnemy(context.Target) && !HasEnemies(context, brain))
        {
            state = state with { BeatAt = null, BeatDraw = null };
        }
        return context with { BeatDraw = state.BeatDraw };
    }

    private static BrainState AfterBeat(RuleContext rule, in BrainState state, in Chosen chosen) =>
        chosen.TakesBeat && Parameters(rule).Every is { } every ? state with { BeatDraw = null, BeatAt = TickAfter(rule, every) } : state;

    private static long TickAfter(RuleContext rule, double seconds) => rule.Tick + (long)Math.Ceiling(seconds * rule.World.TicksPerSecond);

    private static void PutInFront(RuleContext rule, RuleParameters order) =>
        rule.Attach(new Attach(rule.Owner, order) { Lasts = Lasts.WithRule, Placing = Placing.InFront }, out _).MayBeRefused();

    // The order that the brain did not give stays as it is. It waits, or an immediate ability goes beside it.
    private BrainState DecideBetweenOrders(RuleContext rule, BrainState state, EntityId present, List<EntityId> rules, bool isSteered)
    {
        WorldView world = rule.World;
        Brain brain = Parameters(rule);
        DecisionContext context = Brains.WithOrderOfOthers(new(_brains, world, rule.Owner, rule.Id, brain, rules) { BeatDraw = state.BeatDraw }, present, isSteered);
        context = WithBeatOfFight(rule, context, brain, ref state);
        _brains.Ask(context, brain, state, brain.Choices.Count - 1, answers: null, out Chosen chosen, onlyBetweenOrders: true);
        state = AfterBeat(rule, state, chosen);
        state = chosen.Order is null ? state : state with { Draw = rule.Random.NextDouble() };
        if (chosen.Order is { } order and not UseAbility { Ability.Definition.IsImmediate: true })
        {
            PutInFront(rule, order);
            return state;
        }
        if (chosen.Order is { } beside)
        {
            rule.Attach(new Attach(rule.Owner, beside), out _).MayBeRefused();
        }
        // Nothing tells when the recovery of something that goes on for a while begins.
        return Abilities.TryGetProgress(world, rule.Owner, out AbilityProgress progress) && progress.Stage == AbilityStage.Lasts
            ? state with { GapAt = TickAfter(rule, Math.Max(0, progress.StageSeconds - progress.Seconds)) + 1 } : state;
    }

    // Whoever counts enemies from their order on decides again, unless this one is a threat to them already.
    private void TellTheOthers(RuleContext rule, EntityId target)
    {
        WorldView world = rule.World;
        if (!CountingFromOrder.In(world).IsThere)
        {
            return;
        }
        using RentedList<EntityId> theirs = new();
        if (world.TryGetGroup(target, out EntityId group))
        {
            world.FindMembers(group, theirs.List);
        }
        else
        {
            theirs.List.Add(target);
        }
        foreach (EntityId one in theirs.List)
        {
            if (Brains.TryFind(world, one, out _, out Brain? brain, out _) && brain.CountsFromOrder
                && !(_options.Awareness.TryGetKnown(world, one, rule.Owner, out KnownOther known) && known.Threat > 0))
            {
                rule.Request(_brains.Rethink, new Rethink(one, one == target ? null : PlaceOf(rule, target))).MayBeRefused();
            }
        }
    }

    private EntityId Issue(RuleContext rule, Attach attach, EntityId enemy, BrainState before, WeakId toEnd)
    {
        Request<AttachOutcome> request = rule.Attach(attach, out EntityId use);
        if (enemy != default && before.Told != new WeakId(enemy))
        {
            request.Then((Brain: this, Enemy: enemy), static (rule, _, state) => state.Brain.TellTarget(rule, state.Enemy));
        }
        request.IfRefused((Brain: this, Before: before, ToEnd: toEnd), static (rule, why, state) => state.Brain.OnRefused(rule, why, state.Before, state.ToEnd));
        return use;
    }

    private static bool HidesFrom(RuleContext rule, in BrainState state) =>
        rule.World.TryResolve(state.Target, out EntityId target) && !rule.World.CanTarget(rule.Owner, target);

    // An ability that was interrupted or ran out of mana can still be used at the same target.
    private static bool BlamesTarget(in BrainState state, Refusal? why) => !state.IsAbility || why?.Kind == AbilityReasons.NoWay;

    // What a hold or somebody else's claim prevents is tried again after the period.
    private void OnRefused(RuleContext rule, Refusal refusal, BrainState before, WeakId toEnd)
    {
        BrainState state = State(rule) with { Kept = before.Kept };
        if (refusal.Claim is null && refusal.Condition is null && BlamesTarget(state, refusal))
        {
            state = AfterFailure(rule, state) with { IsDue = true, DueTick = rule.Tick + 1, Share = null };
        }
        // The order that was to be replaced goes on.
        SetState(rule, state with { Order = before.Order, Target = before.Target, Choice = before.Choice, IsAbility = before.IsAbility });
        if (rule.World.TryResolve(toEnd, out EntityId letGo))
        {
            rule.End(letGo);
        }
    }

    private BrainState AfterFailure(RuleContext rule, BrainState state)
    {
        if (rule.World.TryResolve(state.Target, out EntityId target))
        {
            float ignored = IgnoreSecondsOf(rule);
            float retry = RetrySecondsOf(rule) ?? ignored;
            Ignore(rule, target, Math.Max(ignored, retry), retry < ignored ? retry : null);
            return state.WithoutKeeping(target);
        }
        ulong failed = rule.Tick < state.FailedUntil ? state.FailedChoices : 0;
        float seconds = Math.Max(IgnoreSecondsOf(rule), Parameters(rule).Period);
        return state with { FailedChoices = failed | (1ul << state.Choice), FailedUntil = TickAfter(rule, seconds) };
    }

    private static void Ignore(RuleContext rule, EntityId target, float seconds, float? retryAfter = null) =>
        rule.Attach(new Attach(rule.Owner, IgnoredOf(target, seconds, retryAfter)), out _).MayBeRefused();

    private static void ForgetFailure(RuleContext rule, EntityId target)
    {
        using RentedList<EntityId> ignored = new();
        rule.World.FindStack(rule.Owner, IgnoredRule.Stack, ignored.List);
        foreach (EntityId one in ignored.List)
        {
            if (rule.World.GetParameters(one) is Ignored { RetryAfter: not null } failed && failed.Other == target)
            {
                rule.End(one);
            }
        }
    }

    private float? RetrySecondsOf(RuleContext rule)
    {
        float? seconds = _options.GetRetrySeconds?.Invoke(rule.World, rule.Owner) ?? _options.RetrySeconds;
        return seconds is null or > 0 ? seconds : throw NoTime(seconds.Value);
    }

    private float IgnoreSecondsOf(RuleContext rule)
    {
        float seconds = _options.GetIgnoreSeconds?.Invoke(rule.World, rule.Owner) ?? _options.IgnoreSeconds;
        return seconds > 0 ? seconds : throw NoTime(seconds);
    }

    // Text only for the exception that it throws.
    [IgnoreAllocation]
    private static InvalidOperationException NoTime(float seconds) => new($"Nobody ignores somebody for {seconds} s.");

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Ignored IgnoredOf(EntityId target, float seconds, float? retryAfter) => new(target, seconds) { RetryAfter = retryAfter };
}
