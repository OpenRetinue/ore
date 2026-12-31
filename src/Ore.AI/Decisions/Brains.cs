// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Ore.AI.Decisions.Incoming;
using Ore.AI.Routines;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>The kinds of choices of a game, from <see cref="BrainRules.AddBrain"/>.</summary>
public sealed class Brains
{
    internal static readonly StackId Stack = new("ai:brain");

    // The member that names a choice in content.
    private const string Member = "choice";

    private readonly BrainOptions _options;
    private readonly ContentCatalog _content;
    private readonly Dictionary<Type, (string Name, IChoice Choice, int Index)> _choices = [];
    private readonly ConditionalWeakTable<StepProfiler, ProfilerMarker[]> _markers = new();

    // The abilities whose use depends on a name, for each name that wakes a brain.
    private readonly Dictionary<string, HashSet<DefinitionId>> _reading = [];

    internal Brains(
        BrainOptions options, Operation<Rethink, Rethink> rethink, Operation<BeginBeats, BeginBeats> beginBeats, Operation<TargetChanged, TargetChanged> targetChanged,
        ContentCatalog content, FactNames names, Autocast autocast)
    {
        Autocast = autocast;
        TargetChanged = targetChanged;
        Names = names;
        Rethink = rethink;
        BeginBeats = beginBeats;
        _options = options;
        _content = content;
    }

    /// <summary>Lets somebody decide again soon after an event of the game, and not only at the next period. It is for events: requested in each step for a whole
    /// crowd, it takes the time that all others need to decide. Whoever has no brain is left as they are.</summary>
    public Operation<Rethink, Rethink> Rethink { get; }

    /// <summary>Brings the next beat of <see cref="UseAbilities.Every"/> forward: it is there with the next decision, which comes after the time to react, and the one after it
    /// comes a whole <see cref="UseAbilities.Every"/> later. It does nothing for whoever has no beats, whose beats rest (see <see cref="AbilityBeats.InFight"/>), who has one
    /// that waits, or whose brain sleeps.</summary>
    public Operation<BeginBeats, BeginBeats> BeginBeats { get; }

    /// <summary>Which abilities somebody uses by themselves since a player has switched them on.</summary>
    public Autocast Autocast { get; }

    internal Operation<TargetChanged, TargetChanged> TargetChanged { get; }

    internal BrainOptions Options => _options;

    internal FactNames Names { get; }

    /// <summary>The routines of the game, or null if it has none.</summary>
    internal GameRoutines? Routines { get; set; }

    /// <summary>Adds a kind of choice, before the game is built.</summary>
    /// <param name="name">What content calls it.</param>
    /// <param name="choice">Answers for it.</param>
    /// <exception cref="ArgumentException">The name or the settings are in use.</exception>
    public void AddChoice<TSettings>(string name, Choice<TSettings> choice)
        where TSettings : ChoiceSettings
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(choice);
        if (_choices.Values.Any(other => other.Name == name) || !_choices.TryAdd(typeof(TSettings), (name, choice, _choices.Count)))
        {
            throw new ArgumentException($"'{name}' or its settings are already a choice.", nameof(name));
        }
        _content.AddVariant<ChoiceSettings, TSettings>(name, Member);
    }

    /// <summary>Asks the choices of somebody again, to tell why they do what they do. Nothing changes.</summary>
    /// <returns>Null if they have no brain.</returns>
    public BrainReport? Explain(WorldView world, EntityId actor)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!TryFind(world, actor, out EntityId its, out Brain? brain, out BrainState state) || !world.TryGetPlace(actor, out _))
        {
            return null;
        }
        EntityId present = FindPresent(world, actor);
        bool isOwn = present != default && world.TryResolve(state.Order, out EntityId order) && order == present;
        List<ChoiceAnswer> answers = [];
        using RentedList<EntityId> rules = new();
        world.FindRules(actor, rules.List);
        DecisionContext context = WithPresent(new(this, world, actor, its, brain, rules.List), brain, isOwn ? present : default, ref state);
        bool isSteered = IsSteered(world, rules.List);
        bool isLeft = isSteered || (present != default && !isOwn && !MayReplace(world, present));
        // With nothing switched on, the report says what they would do without that order.
        bool isBetween = isSteered || (isLeft && !IsLetGo(world, present) && ComesBetweenOrders(world, actor, brain));
        context = isBetween ? WithOrderOfOthers(context, present, isSteered) : context with { Below = present };
        if (!isBetween && Interrupts(context, brain, state, out _, out _))
        {
            context = context with { Present = null, Target = default };
        }
        Ask(context, brain, state, brain.Choices.Count - 1, answers, out _, onlyBetweenOrders: isBetween);
        return new BrainReport(brain, present == default ? null : world.GetParameters(present), isOwn, answers);
    }

    /// <summary>Whether a choice of the brain can come between the orders of a player now.</summary>
    [NoAllocation]
    internal bool ComesBetweenOrders(WorldView world, EntityId actor, Brain brain)
    {
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if (ComesBetweenOrders(world, actor, brain.Choices[index]))
            {
                return true;
            }
        }
        return false;
    }

    [NoAllocation]
    private bool ComesBetweenOrders(WorldView world, EntityId actor, ChoiceSettings settings) => _choices[settings.GetType()].Choice.ComesBetweenOrders(world, actor, settings);

    /// <summary>Whether a decision may take the place of an order that the brain did not give. What it has put between the orders of a player is its own, and goes on.</summary>
    internal bool MayReplace(WorldView world, EntityId order) =>
        _options.MayReplace is { } may && !IsLetGo(world, order) && world.GetParameters(order) is not UseAbility { IsAutocast: true } && may(world, order);

    /// <summary>Whether an order is a use that another brain has begun, which goes on to its end.</summary>
    internal bool IsLetGo(WorldView world, EntityId order) => order != default && _options.Abilities?.IsLetGo(world, order) == true;

    /// <summary>The context for a decision during an order that the brain did not give.</summary>
    internal static DecisionContext WithOrderOfOthers(scoped in DecisionContext context, EntityId present, bool isSteered)
    {
        if (present == default)
        {
            return context with { IsSteered = isSteered };
        }
        EntityId target = context.World.GetParameters(present) is UseAbility use && context.IsEnemy(use.Target.Who) ? use.Target.Who : default;
        return context with { Below = present, Ordered = target, Target = target, IsSteered = isSteered };
    }

    /// <summary>Whether a choice of the brain wants to be asked again after one of the events.</summary>
    internal bool WakesOn(Brain brain, ChoiceEvents events)
    {
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if ((_choices[brain.Choices[index].GetType()].Choice.WakesOn & events) != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether the brain has something to decide when a shot of an enemy is aimed at the actor: a choice asks for that, or what it weighs reads how soon a shot comes.</summary>
    [NoAllocation]
    internal bool AnswersShots(WorldView world, EntityId actor, Brain brain) => Answers(world, actor, brain, ChoiceEvents.ShotAimed, IncomingShots.Name);

    /// <summary>The same for a sign of an enemy that appears near the actor.</summary>
    [NoAllocation]
    internal bool AnswersTelegraphs(WorldView world, EntityId actor, Brain brain) => Answers(world, actor, brain, ChoiceEvents.TelegraphAppeared, IncomingImpacts.Name);

    /// <summary>The same for a blow of an enemy who winds up for it.</summary>
    [NoAllocation]
    internal bool AnswersBlows(WorldView world, EntityId actor, Brain brain) => Answers(world, actor, brain, ChoiceEvents.BlowAimed, IncomingBlows.Name);

    [NoAllocation]
    private bool Answers(WorldView world, EntityId actor, Brain brain, ChoiceEvents events, string name)
    {
        if (WakesOn(brain, events))
        {
            return true;
        }
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if (brain.Choices[index] is AgainstEnemies against && !(against is UseAbilities switched && !Autocast.HasAny(world, actor, switched.Autocast))
                && (Reads(against, name) || (against is UseAbilities uses && KnowsAnswer(world, actor, uses, name))))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether any ability of the game answers a shot that is aimed at somebody else than its user.</summary>
    internal bool HasAnswerToShotsAtOthers => _reading.TryGetValue(IncomingShots.NameOfTarget, out HashSet<DefinitionId>? reading) && reading.Count > 0;

    /// <summary>Whether the brain has something to decide when a shot of an enemy is aimed at somebody whom the actor could help: an ability of theirs reads how soon a shot
    /// comes to its target.</summary>
    [NoAllocation]
    internal bool AnswersShotsAtOthers(WorldView world, EntityId actor, Brain brain)
    {
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if (brain.Choices[index] is UseAbilities uses && KnowsAnswer(world, actor, uses, IncomingShots.NameOfTarget))
            {
                return true;
            }
        }
        return false;
    }

    private bool Reads(AgainstEnemies against, string name)
    {
        if (against.Only is { } only && Names.ReadsOfActor(only, name))
        {
            return true;
        }
        foreach ((_, Formula formula) in against.Considerations)
        {
            if (Names.ReadsOfActor(formula, name))
            {
                return true;
            }
        }
        return false;
    }

    private bool KnowsAnswer(WorldView world, EntityId actor, UseAbilities uses, string name)
    {
        if (!_reading.TryGetValue(name, out HashSet<DefinitionId>? reading) || reading.Count == 0)
        {
            return false;
        }
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(world, actor, known.List);
        foreach (AbilityDefinition ability in known.List)
        {
            if (reading.Contains(ability.Id) && Autocast.Counts(world, actor, ability, uses))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Notes which abilities read what comes at somebody, once the content is loaded, so that no brain looks into formulas when it does.</summary>
    internal void NoteAbilities(IReadOnlyCollection<AbilityDefinition> abilities)
    {
        foreach (string name in (string[])[IncomingShots.Name, IncomingShots.NameOfTarget, IncomingImpacts.Name, IncomingBlows.Name])
        {
            _reading[name] = [.. abilities.Where(ability => (ability.Ai.If is { } when && Names.ReadsOfActor(when, name)) || (ability.Ai.Weight is { } weight && Names.ReadsOfActor(weight, name)))
                .Select(static ability => ability.Id)];
        }
    }

    /// <summary>Works out what the present order of a brain still counts for. Nothing changes but the copy of the state, which keeps nobody who is let go.</summary>
    /// <param name="context">The actor.</param>
    /// <param name="brain">Their brain.</param>
    /// <param name="present">Their present order if the brain gave it, or the default.</param>
    /// <param name="state">The state of the brain.</param>
    /// <returns>The context for the choices. It has a <see cref="DecisionContext.Present"/> only if that order goes on.</returns>
    internal static DecisionContext WithPresent(scoped in DecisionContext context, Brain brain, EntityId present, scoped ref BrainState state)
    {
        WorldView world = context.World;
        EntityId owner = context.Actor;
        EntityId target = present != default && world.TryResolve(state.Target, out EntityId whom) ? whom : default;
        EntityId letGo = target != default && !MayGoOn(context, target) ? target : default;
        // They are not ignored, and count again as soon as they attack again.
        bool gaveUp = target != default && letGo == default && !Abilities.IsUnderWay(world, owner)
            && (brain.Choices[state.Choice] as AgainstEnemies)?.HasGivenUp(context, target) == true;
        if (gaveUp || (letGo != default && world.CanTarget(owner, letGo)))
        {
            state = state.WithoutKeeping(target);
        }
        bool forgetsBlow = false;
        if (context.Blow is { } blow)
        {
            bool isOnTheWay = present != default && brain.Choices[state.Choice] is Investigate { Status: null };
            forgetsBlow = !MayInvestigate(context, blow, isOnTheWay);
            gaveUp |= forgetsBlow && isOnTheWay;
        }
        bool goesOn = present != default && letGo == default && !gaveUp;
        return context with
        {
            WaitsToSetOut = state.SetsOutAt is not null,
            BeatDraw = state.BeatDraw,
            Kept = world.TryResolve(state.Kept, out EntityId kept) ? kept : default,
            Target = goesOn ? target : default,
            Present = goesOn ? world.GetParameters(present) : null,
            LetGo = letGo,
            ForgetsBlow = forgetsBlow,
        };
    }

    private static bool MayGoOn(in DecisionContext context, EntityId target)
    {
        WorldView world = context.World;
        EntityId owner = context.Actor;
        if (!world.CanTarget(owner, target))
        {
            return false;
        }
        if (!world.TryGetPlace(target, out NavigationPlace place) || !context.Options.IsHostile(world, owner, target))
        {
            return true;
        }
        double threat = context.Options.Awareness.TryGetKnown(world, owner, target, out KnownOther known) ? known.Threat : 0;
        return context.IsOnLeash(target, place, threat, isBeginning: false);
    }

    private static bool MayInvestigate(in DecisionContext context, in InvestigatesState blow, bool isOnTheWay) =>
        context.World.TryResolve(blow.Other, out EntityId other)
        && context.Options.Awareness.TryGetKnown(context.World, context.Actor, other, out KnownOther known)
        && !known.IsSeen
        && context.IsEnemy(other)
        && !context.Ignores(other)
        && context.IsOnLeash(other, blow.Place, known.Threat, isBeginning: !isOnTheWay);

    /// <summary>Asks as if no ability were under way, and says so only if that leads to their forced target. An immediate ability breaks off nothing.</summary>
    internal bool Interrupts(in DecisionContext context, Brain brain, in BrainState state, out int index, out Chosen chosen)
    {
        (index, chosen) = (-1, default);
        if (context.Present is not UseAbility || !Abilities.IsUnderWay(context.World, context.Actor)
            || context.FindWhomToInterruptFor() is var other && (other == default || other == context.Target))
        {
            return false;
        }
        index = Ask(context with { Present = null, Target = default }, brain, state, brain.Choices.Count - 1, answers: null, out chosen);
        return chosen.Target == other && chosen.Order is not (null or UseAbility { Ability.Definition.IsImmediate: true });
    }

    /// <summary>Asks the choices one after the other, up to one that has an order or wants rest.</summary>
    /// <returns>Its place in the list, or -1.</returns>
    internal int Ask(
        in DecisionContext context, Brain brain, in BrainState state, int last, List<ChoiceAnswer>? answers, out Chosen chosen, bool onlyBetweenOrders = false)
    {
        ulong asked = 0;
        bool takesBeat = false;
        for (int i = 0; i <= last; i++)
        {
            ChoiceSettings settings = brain.Choices[i];
            if (onlyBetweenOrders && !ComesBetweenOrders(context.World, context.Actor, settings))
            {
                answers?.Add(new ChoiceAnswer(settings, null, context.IsSteered ? "they are steered" : "an order that the brain did not give goes first", []) { Enemies = [] });
                continue;
            }
            List<AbilityAnswer>? notes = answers is null ? null : [];
            List<EnemyAnswer>? enemies = answers is null ? null : [];
            if (context.World.Tick < state.FailedUntil && (state.FailedChoices >> i & 1) != 0)
            {
                chosen = DecisionContext.No("its order failed a moment ago");
            }
            else
            {
                (_, IChoice choice, int index) = _choices[settings.GetType()];
                using ProfilerScope scope = MarkerOf(context.World, index).Begin();
                chosen = choice.Choose(
                    context with { Present = i == state.Choice ? context.Present : null, Draw = state.Draw, Notes = notes, Enemies = enemies }, settings);
            }
            takesBeat |= chosen.TakesBeat;
            answers?.Add(new ChoiceAnswer(settings, chosen.Order, chosen.Why, notes!) { Enemies = enemies! });
            if (chosen.Order is { } order && FindObjection(context with { Draw = state.Draw, Notes = notes }, brain, state.Choice, asked, order, out int objecting) is { } objection)
            {
                chosen = DecisionContext.Rest(objection);
                if (answers is not null)
                {
                    answers[objecting] = answers[objecting] with { Why = objection };
                }
                return objecting;
            }
            if (chosen.Order is not null || chosen.IsRest)
            {
                chosen = chosen with { TakesBeat = takesBeat };
                return i;
            }
            asked |= 1ul << i;
        }
        chosen = new Chosen { TakesBeat = takesBeat };
        return -1;
    }

    // The nearest before it that objects. Only those are asked that had their say in this decision.
    private string? FindObjection(in DecisionContext context, Brain brain, int present, ulong asked, RuleParameters order, out int objecting)
    {
        for (objecting = 63 - BitOperations.LeadingZeroCount(asked); objecting >= 0; objecting--)
        {
            ChoiceSettings settings = brain.Choices[objecting];
            if ((asked >> objecting & 1) != 0
                && _choices[settings.GetType()].Choice.FindObjection(context with { Present = objecting == present ? context.Present : null }, settings, order) is { } why)
            {
                return why;
            }
        }
        return null;
    }

    // Each world has its own profiler, which gets a part for each kind of choice when the first of its brains decides.
    private ProfilerMarker MarkerOf(WorldView world, int index)
    {
        if (!_markers.TryGetValue(world.Profiler, out ProfilerMarker[]? markers))
        {
            markers = new ProfilerMarker[_choices.Count];
            foreach ((string name, _, int place) in _choices.Values)
            {
                markers[place] = world.Profiler.Register(PartGroup.Brain, name);
            }
            _markers.AddOrUpdate(world.Profiler, markers);
        }
        return markers[index];
    }

    internal bool IsKnown(ChoiceSettings settings) => _choices.ContainsKey(settings.GetType());

    /// <summary>Finds the order that somebody carries out, or the default.</summary>
    internal EntityId FindPresent(WorldView world, EntityId actor)
    {
        using RentedList<EntityId> line = new();
        world.FindStack(actor, _options.Orders.Line, line.List);
        return line.List.Count > 0 ? line.List[0] : default;
    }

    // An order of a brain can steer too, such as a charge.
    private static bool IsOfBrain(WorldView world, EntityId rule)
    {
        for (EntityId by = world.GetAttachedBy(rule); world.Exists(by); by = world.GetAttachedBy(by))
        {
            if (world.GetParameters(by) is Brain)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether somebody is steered, such as by a player with a stick, and not by a brain.</summary>
    /// <param name="world">The world.</param>
    /// <param name="rules">All rules of the actor.</param>
    internal static bool IsSteered(WorldView world, IReadOnlyList<EntityId> rules)
    {
        for (int index = 0; index < rules.Count; index++)
        {
            if (world.GetParameters(rules[index]) is Steer
                && !IsOfBrain(world, rules[index]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether the present order of somebody is one that their brain has not given, such as one of a player.</summary>
    internal bool HasOrderOfOthers(WorldView world, EntityId actor)
    {
        EntityId present = FindPresent(world, actor);
        return present != default && !(TryFind(world, actor, out _, out _, out BrainState state) && state.Order == new WeakId(present));
    }

    /// <summary>Finds whom somebody attacks, by their own choice or by order, or the default. An order of the game counts as
    /// <see cref="BrainOptions.GetTarget"/> says.</summary>
    /// <param name="world">The world.</param>
    /// <param name="actor">Who attacks. They need no brain.</param>
    public EntityId FindTarget(WorldView world, EntityId actor)
    {
        ArgumentNullException.ThrowIfNull(world);
        EntityId present = FindPresent(world, actor);
        return present == default ? default
            : TryFind(world, actor, out _, out _, out BrainState state) && world.TryResolve(state.Order, out EntityId order) && order == present
                && world.TryResolve(state.Target, out EntityId target) ? target
            : world.GetParameters(present) is UseAbility use ? use.Target.Who
            : _options.GetTarget?.Invoke(world.GetParameters(present)) ?? default;
    }

    /// <summary>Whether somebody attacks another now, or their brain has not let go of whom it went for last, such as between two orders or while an ability cools down.</summary>
    internal bool IsInFight(WorldView world, EntityId actor) =>
        FindTarget(world, actor) != default || (TryFind(world, actor, out _, out _, out BrainState state) && state.Told != default);

    /// <summary>Whether somebody is in a fight as <see cref="IsInFight"/> says it, but not whoever does something for a friend.</summary>
    internal bool IsAgainstEnemies(WorldView world, EntityId actor) =>
        (TryFind(world, actor, out _, out _, out BrainState state) && state.Told != default)
        || (FindTarget(world, actor) is var target && target != default && _options.IsHostile(world, actor, target));

    /// <summary>Whether somebody goes where they belong by the last <see cref="KeepNear"/> of their brain, and is not led back from a fight by another one.</summary>
    internal bool GoesWhereTheyBelong(WorldView world, EntityId actor) =>
        TryFind(world, actor, out _, out Brain? brain, out BrainState state) && brain.LastKeepNear is { } last && ReferenceEquals(brain.Choices[state.Choice], last)
        && world.TryResolve(state.Order, out EntityId order) && order == FindPresent(world, actor);

    /// <summary>Whether somebody attacks another, or their brain has a choice that goes for enemies who have done nothing yet. Whoever has no brain is moved by the game, which
    /// says nothing about it, so for them it holds.</summary>
    internal bool WouldAttack(WorldView world, EntityId actor, EntityId other)
    {
        if (!TryFind(world, actor, out _, out Brain? brain, out _) || FindTarget(world, actor) == other)
        {
            return true;
        }
        for (int index = 0; index < brain.Choices.Count; index++)
        {
            if (brain.Choices[index] is AgainstEnemies { OnlyAttackers: false })
            {
                return DecisionContext.IsEnemy(_options, world, actor, other);
            }
        }
        return false;
    }

    /// <summary>Whether somebody reacts later to news of a friend who is farther away.</summary>
    internal static bool HasNewsDelay(WorldView world, EntityId actor) => TryFind(world, actor, out _, out Brain? brain, out _) && brain.NewsDelay is not null;

    /// <summary>Finds the brain that is awake, or else the one of the highest priority.</summary>
    internal static bool TryFind(WorldView world, EntityId actor, out EntityId rule, [NotNullWhen(true)] out Brain? brain, out BrainState state)
    {
        using RentedList<EntityId> rules = new();
        world.FindStack(actor, Stack, rules.List);
        brain = null;
        rule = default;
        foreach (EntityId one in rules.List)
        {
            Brain other = (Brain)world.GetParameters(one);
            bool isAwake = world.IsAwake(one);
            if (isAwake || brain is null || other.Priority > brain.Priority)
            {
                (rule, brain) = (one, other);
            }
            if (isAwake)
            {
                break;
            }
        }
        state = default;
        return brain is not null && world.TryGetState(rule, out state);
    }
}
