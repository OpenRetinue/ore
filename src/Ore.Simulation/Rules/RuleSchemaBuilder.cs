// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text.Json.Serialization.Metadata;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Declares the rules of a game, each with a name that content and saves use.</summary>
public sealed class RuleSchemaBuilder
{
    private readonly Dictionary<string, RuleDeclaration> _rules = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, RuleDeclaration> _byParameters = [];
    private readonly Dictionary<string, Operation> _operations = new(StringComparer.Ordinal)
    {
        [RuleSchema.AttachName] = new AttachOperation(),
        [RuleSchema.ClaimName] = new ClaimOperation(),
        [RuleSchema.LeaveName] = new LeaveOperation(),
        [RuleSchema.ReturnName] = new ReturnOperation(),
    };

    // To look at a long path again takes about 0.1 ms.
    private const int PathChecksPerStep = 25;

    internal const string FellAtPrefix = "ore:fell-at:";
    internal const string BeatsFromPrefix = "ore:beats-from:";

    /// <summary>The life of actors, once it is declared.</summary>
    internal Life? Life => _amounts.OfType<Life>().SingleOrDefault();

    private readonly List<Amount> _amounts = [];

    internal Amount? FindAmount(string state) => _amounts.Find(amount => amount.State.Name == state);
    private readonly List<ClaimKind> _claims = [];

    /// <summary>The conditions, also those that are still to be declared.</summary>
    internal ConditionsByName Conditions => field ??= new ConditionsByName(_claims);

    /// <summary>What a fall does to whoever fell, if the game has added it.</summary>
    internal FallHarms? FallHarms { get; set; }

    private readonly List<Func<LoadedState, IEnumerable<ContentProblem>>> _loadChecks = [];
    private readonly List<SavePart> _saveParts = [];
    private readonly List<Func<SaveScope, Refusal?>> _saveChecks = [];
    private BodyMovement? _movement;

    internal BodyMovement? Movement => _movement;
    private ClaimKind? _overlapsAround;
    private VolumeOptions? _volumes;
    private GroupOptions? _groups;
    private ProjectileOptions? _projectiles;
    private ItemOptions? _items;
    private FactNames? _facts;
    private StackId? _orderLine;
    private int _mostSteps = OrderOptions.UsualMostSteps;
    private FailedStep _whenAStepFails;
    private int _turnKinds;
    private bool _hasFormations;
    private ContentReader? _reader;

    /// <summary>Declares the game's own states and links. They share their names with the rules that have state.</summary>
    public StateSchemaBuilder States { get; } = new();

    internal bool HasRule(string name) => _rules.ContainsKey(name);

    /// <summary>The aspects whose changes are counted for screens, to which a game adds its own before the schema is built.
    /// </summary>
    public ChangeAspects ChangeAspects { get; } = new();

    /// <summary>Raises an aspect of an entity whenever one of its states of this kind changes.</summary>
    /// <param name="kind">A state that the game declared.</param>
    /// <param name="aspect">The aspect.</param>
    /// <exception cref="InvalidOperationException">The schema is already built.</exception>
    public void CountChanges(StateKind kind, ChangeAspect aspect)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(aspect);
        CheckThatOpen();
        kind.Aspect = aspect;
    }

    /// <summary>Raises an aspect of the owner whenever one of its rules of this name is attached, ends, sleeps, wakes or
    /// changes its state.</summary>
    /// <param name="rule">The name of a rule declared already.</param>
    /// <param name="aspect">The aspect.</param>
    /// <exception cref="ArgumentException">No rule has the name.</exception>
    /// <exception cref="InvalidOperationException">The schema is already built.</exception>
    public void CountChanges(string rule, ChangeAspect aspect)
    {
        ArgumentNullException.ThrowIfNull(aspect);
        CheckThatOpen();
        if (!_rules.TryGetValue(rule, out RuleDeclaration? declaration))
        {
            throw new ArgumentException($"There is no rule '{rule}'.", nameof(rule));
        }
        declaration.Aspect = aspect;
    }

    internal bool HasVolumes => _volumes is not null;

    internal bool HasProjectiles => _projectiles is not null;

    internal bool HasItems => _items is not null;

    internal SlotNames SlotNames { get; } = new();

    internal Equipment? Equipment { get; private set; }

    internal void SetEquipment(Equipment equipment) => Equipment = Equipment is null && _items?.LayoutOf is null ? equipment
        : throw new ArgumentException("The game says already where somebody wears things.", nameof(equipment));

    /// <summary>Whether <see cref="AddGroups"/> was called, which some parts need before them.</summary>
    public bool HasGroups => _groups is not null;

    /// <summary>Declares a state that holds slots in which something is worn, as <see cref="SlotSet.Bits"/>. A save has their names, since the numbers of slots can
    /// change with the content. The version in a save is 2, also for a new state.</summary>
    /// <param name="name">The name in a save, unique among the states.</param>
    /// <exception cref="ArgumentException">The name is taken.</exception>
    public StateKind<ulong> AddSlotState(string name) => States.AddState(name, 2, SlotNames.SavedForm);

    /// <summary>How work goes in turns that many want to do in the same step, for all worlds of the game.</summary>
    /// <exception cref="ArgumentException">Nobody would have a turn, or the longest wait is below 0 or not finite.</exception>
    public TurnOptions Turns
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            CheckThatOpen();
            field = value.FindFault() is { } fault ? throw new ArgumentException($"Nothing goes in turns like that: {fault}.", nameof(value)) : value;
        }
    } = new();

    /// <summary>Declares a kind of work that can wait for its turn, see <see cref="RuleContext.TryTakeTurn"/>.</summary>
    /// <param name="name">The name in a save of whoever waits for it, unique among the states.</param>
    /// <param name="least">How many have their turn in a step at the least, such as fewer where each takes long, or null for <see cref="TurnOptions.Least"/>.</param>
    /// <exception cref="ArgumentException">The name is taken, or nobody would have a turn.</exception>
    public TurnKind AddTurns(string name, int? least = null)
    {
        if (least < 1)
        {
            throw new ArgumentException("At least one has to have a turn in a step.", nameof(least));
        }
        return new(States.AddState(name, 1, RuleForms.Default.TurnWait), _turnKinds++, least);
    }

    /// <summary>Declares a rule without state.</summary>
    /// <param name="name">The name in content and in a save, unique among the rules.</param>
    /// <param name="version">The version of its parameters and state, 1 or more. Raise it when one of them or the names of
    /// its timers change. A save with another version is refused.</param>
    /// <param name="rule">The rule.</param>
    /// <exception cref="ArgumentException">The name or the type of the parameters is taken, the rule has state, or it has a
    /// field that can change.</exception>
    public void AddRule<TParameters>(string name, int version, Rule<TParameters> rule)
        where TParameters : RuleParameters
    {
        Check(name, version, rule);
        if (StateTypeOf(rule.GetType()) is { } state)
        {
            throw new ArgumentException($"'{name}' has the state {state.Name}. Give its saved form too.", nameof(rule));
        }
        Add(new RuleDeclaration<TParameters>(name, version, rule, null, Reader));
    }

    internal void AddEngineRule<TParameters>(string name, int version, Rule<TParameters> rule)
        where TParameters : RuleParameters
    {
        Check(name, version, rule, isEngine: true);
        Add(new RuleDeclaration<TParameters>(name, version, rule, null, Reader));
    }

    internal void AddEngineRule<TParameters, TState>(string name, int version, Rule<TParameters, TState> rule, JsonTypeInfo<TState> state)
        where TParameters : RuleParameters
        where TState : struct
    {
        AddRule(name, version, rule, state, isEngine: true);
    }

    /// <summary>Declares a rule with state.</summary>
    /// <param name="name"><inheritdoc cref="AddRule{TParameters}" path="/param[@name='name']/node()"/></param>
    /// <param name="version"><inheritdoc cref="AddRule{TParameters}" path="/param[@name='version']/node()"/></param>
    /// <param name="rule"><inheritdoc cref="AddRule{TParameters}" path="/param[@name='rule']/node()"/></param>
    /// <param name="state">How its state is written and read.</param>
    /// <exception cref="ArgumentException">The name or the type of the parameters is taken, the rule has a field that can
    /// change, or its state could not be saved without loss.</exception>
    public void AddRule<TParameters, TState>(
        string name,
        int version,
        Rule<TParameters, TState> rule,
        JsonTypeInfo<TState> state)
        where TParameters : RuleParameters
        where TState : struct =>
        AddRule(name, version, rule, state, isEngine: false);

    private void AddRule<TParameters, TState>(string name, int version, Rule<TParameters, TState> rule, JsonTypeInfo<TState> state, bool isEngine)
        where TParameters : RuleParameters
        where TState : struct
    {
        Check(name, version, rule, isEngine);
        CheckFirst(name, state);
        Add(new RuleDeclaration<TParameters, TState>(name, version, rule, States.AddState(name, version, state), Reader));
    }

    // A rule begins with the default, and somebody can save before it sets another.
    private static void CheckFirst<TState>(string name, JsonTypeInfo<TState> state)
        where TState : struct
    {
        if (SavedFormCheck.FindEmptyId(typeof(TState), typeof(TState).Name) is { } empty)
        {
            throw new ArgumentException($"The state with which '{name}' begins cannot be saved: {empty} is a {nameof(DefinitionId)} that names nothing yet. Make it a '{nameof(DefinitionId)}?'.", nameof(state));
        }
    }

    /// <summary>Declares an operation.</summary>
    /// <param name="name">The name for messages, unique among the operations.</param>
    /// <param name="operation">The operation.</param>
    /// <exception cref="ArgumentException">The name is taken, or the operation is there already or has a field that can
    /// change.</exception>
    public void AddOperation(string name, Operation operation)
    {
        Check(name, operation);
        if (_operations.ContainsValue(operation) || !_operations.TryAdd(name, operation))
        {
            throw new ArgumentException($"'{name}' is already declared.", nameof(name));
        }
    }

    /// <summary>Declares an amount with a maximum, such as mana.</summary>
    /// <param name="name">The name in a save. It is one of <see cref="States"/>.</param>
    /// <param name="maximum">The maximum.</param>
    /// <param name="ask">The question for the maximum of one entity.</param>
    /// <exception cref="ArgumentException">The name is taken, or the value has a field that can change.</exception>
    public Amount AddAmount<TQuestion>(string name, Value<TQuestion> maximum, Func<EntityId, TQuestion> ask)
        where TQuestion : struct
    {
        Check(name, maximum);
        ArgumentNullException.ThrowIfNull(ask);
        var amount = Amount.Create(
            States.AddState(name, 1, RuleForms.Default.Double, isLasting: true), (world, entity) => world.Get(maximum, ask(entity)));
        _amounts.Add(amount);
        return amount;
    }

    /// <summary>Lets an amount come back by itself, such as mana or life. Everybody who is not full gets what has come back in a beat at its end, counted from when it fell from full, except the dead and
    /// the away, who do not get it later either. Life is not taken by a rate below 0.</summary>
    /// <param name="amount">An amount of this builder.</param>
    /// <param name="rate">How much per second. Below 0 it is taken.</param>
    /// <param name="pauseSeconds">How long nothing comes back after the amount has fallen, such as by a spell or a blow.</param>
    /// <param name="beatSeconds">The time from one beat to the next, rounded to the nearest step and one step at least. The rate stays per second.</param>
    /// <exception cref="ArgumentException">It comes back already, it is of another builder, or the value has a field that can change.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pause is below 0 or not finite, or the beat is not above 0 or not finite.</exception>
    public void AddRegaining(Amount amount, Value<Regain> rate, float pauseSeconds = 0, float beatSeconds = 1)
    {
        if (!(pauseSeconds >= 0 && float.IsFinite(pauseSeconds)))
        {
            throw new ArgumentOutOfRangeException(nameof(pauseSeconds), pauseSeconds, "A pause is not below 0.");
        }
        if (!(beatSeconds > 0 && float.IsFinite(beatSeconds)))
        {
            throw new ArgumentOutOfRangeException(nameof(beatSeconds), beatSeconds, "A beat is above 0.");
        }
        AddRegaining(amount, rate, (_, _) => pauseSeconds, () => pauseSeconds > 0, () => beatSeconds);
    }

    internal void AddRegaining(Amount amount, Value<Regain> rate, Func<WorldView, EntityId, float> pauseSeconds, Func<bool> mayPause, Func<float> beatSeconds)
    {
        ArgumentNullException.ThrowIfNull(amount);
        Check("regaining", rate);
        if (!_amounts.Contains(amount) || amount.Regaining is not null)
        {
            throw new ArgumentException($"'{amount}' comes back already, or is not declared here.", nameof(amount));
        }
        amount.Regaining = new(
            rate,
            pauseSeconds,
            mayPause,
            beatSeconds,
            States.AddState($"{FellAtPrefix}{amount}", 1, RuleForms.Default.Int64),
            States.AddState($"{BeatsFromPrefix}{amount}", 1, RuleForms.Default.Int64));
    }

    /// <summary>Declares a kind of claim without a value, such as being stunned.</summary>
    /// <param name="name">The name in messages and in a save, unique among the claims.</param>
    /// <param name="options">How its claims behave. Without it any number of them can be held on an entity.</param>
    /// <exception cref="ArgumentException">The name is taken.</exception>
    public ConditionKind AddClaim(string name, ClaimOptions? options = null)
    {
        Check(name, new object());
        return AddOwnCondition(name, options);
    }

    /// <summary>Declares a kind of claim with a value, such as a place around a target.</summary>
    /// <param name="name"><inheritdoc cref="AddClaim(string, ClaimOptions)" path="/param[@name='name']/node()"/></param>
    /// <param name="version">The version of the value, 1 or more.</param>
    /// <param name="value">How the value is written and read.</param>
    /// <param name="options"><inheritdoc cref="AddClaim(string, ClaimOptions)" path="/param[@name='options']/node()"/></param>
    /// <param name="fit">The game's own check beside the claims that are there, for a kind that is not exclusive.</param>
    /// <exception cref="ArgumentException">The name is taken, the value could not be saved without loss, the fit has a field that can
    /// change, or it is for an exclusive kind.</exception>
    public ClaimKind<T> AddClaim<T>(
        string name, int version, JsonTypeInfo<T> value, ClaimOptions? options = null, ClaimFit<T>? fit = null)
        where T : unmanaged
    {
        Check(name, fit ?? new object());
        options ??= new ClaimOptions();
        if (fit is not null && options.IsExclusive)
        {
            throw new ArgumentException($"'{name}' is exclusive, so nothing is there to fit beside.", nameof(fit));
        }
        return AddOwnClaim(name, value, options, fit, version);
    }

    private LinkKind AddClaimTarget(string name) => States.AddLink($"ore:claim:{name}", TargetRemoval.RemoveSource);

    private FlagKind AddToldFlag(string name) => States.AddFlag($"ore:condition:{name}");

    /// <summary>Declares that actors have life, with the operations that change it. There is one such declaration.</summary>
    /// <param name="full">The most life that an actor can have. Life is counted in points, and this is 1 at least, however much rules take
    /// from it.</param>
    /// <param name="settings">When an actor falls, wakes and dies. Without it, everyone dies without life.</param>
    /// <param name="resistance">The share of harm that its target resists. Without it, that is what <paramref name="kinds"/> say, or else only what
    /// rules contribute.</param>
    /// <param name="steps">How a blow ends and how much it does. Without it, it hits or misses.</param>
    /// <param name="mass">The mass of a body, for the push of a blow. Without it, no push moves anybody.</param>
    /// <param name="kinds">The kinds of harm of the content, from <see cref="HarmKindRules.AddHarmKinds"/>, if the game has them.</param>
    /// <exception cref="ArgumentException">Life is declared already, or a value or the steps have a field that can change.</exception>
    public Life AddLife(
        Value<FullLife> full,
        Func<WorldView, EntityId, LifeSettings>? settings = null,
        Value<Resistance>? resistance = null,
        BlowSteps? steps = null,
        Value<Mass>? mass = null,
        HarmKinds? kinds = null)
    {
        Check("full life", full);
        if (resistance is not null)
        {
            Check("resistance", resistance);
        }
        if (steps is not null)
        {
            Check("blow steps", steps);
        }
        if (mass is not null)
        {
            Check("mass", mass);
        }
        Life life = new(
            States.AddState("ore:life", 1, RuleForms.Default.Double, isLasting: true),
            States.AddState("ore:life-condition", 1, RuleForms.Default.LifeCondition, isLasting: true),
            States.AddState("ore:went-down", 1, RuleForms.Default.Int64),
            full,
            settings,
            resistance,
            steps,
            mass,
            kinds);
        _amounts.Add(life);
        _operations.Add("ore:harm", life.Harm);
        _operations.Add("ore:strike", life.Strike);
        _operations.Add("ore:heal", life.Heal);
        _operations.Add("ore:kill", life.Kill);
        _operations.Add("ore:revive", life.Revive);
        _operations.Add("ore:set-life", life.SetLife);
        Add(new RuleDeclaration<Invulnerable>(InvulnerableRule.Name, 1, new InvulnerableRule(), null, Reader));
        return life;
    }

    /// <summary>Declares that bodies can walk and turn, with the rules <see cref="Walk"/>, <see cref="Steer"/>,
    /// <see cref="Fling"/>, <see cref="Push"/>, <see cref="Jump"/>, <see cref="Lift"/>, <see cref="LetFall"/> and <see cref="Face"/>, which content calls <c>ore:walk</c>, <c>ore:steer</c>,
    /// <c>ore:fling</c>, <c>ore:push</c>, <c>ore:jump</c>, <c>ore:lift</c>, <c>ore:let-fall</c> and <c>ore:face</c>. There is one such declaration. A world in which they walk needs an <see cref="INavigator"/>.</summary>
    /// <exception cref="ArgumentException">Movement is declared already, or a time in the settings is not a number.</exception>
    public BodyMovement AddMovement(MovementOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (float.IsNaN(options.Walks.BlockedSeconds))
        {
            throw new ArgumentException("The seconds after which a walk is blocked are not a number.", nameof(options));
        }
        if (options.PathNodesPerStep <= 0)
        {
            throw new ArgumentException("The path searches of a step look at one node at least.", nameof(options));
        }
        if (!(options.MostMetersToFall >= 0 && float.IsFinite(options.MostMetersToFall)))
        {
            throw new ArgumentException("The metres that somebody falls at most are 0 or more, and finite.", nameof(options));
        }
        const string ClaimName = "ore:moves";
        StateKind<WalkState> walk = States.AddState(WalkRule.Name, 3, RuleForms.Default.WalkState);
        ListKind<NavigationPlace> corners = States.AddList("ore:walk-corners", 1, RuleForms.Default.NavigationPlace);
        StateKind<SteerState> steer = States.AddState(SteerRule.Name, 1, RuleForms.Default.SteerState);
        if (options.Speed is { } speed)
        {
            Check("speed", speed);
        }
        StateKind<FlingState> fling = States.AddState(FlingRule.Name, 1, RuleForms.Default.FlingState);
        StateKind<JumpState> jump = States.AddState(JumpRule.Name, 1, RuleForms.Default.JumpState);
        StateKind<AloftState> aloft = States.AddState(AloftRule.Name, 1, RuleForms.Default.AloftState);
        StateKind<NavigationPlace> carriedTo = States.AddState("ore:carried-to", 1, RuleForms.Default.NavigationPlace);
        StateKind<FaceState> face = States.AddState(FaceRule.Name, 1, RuleForms.Default.FaceState);
        ConditionKind moves = AddOwnCondition(ClaimName, new ClaimOptions { IsExclusive = true });
        ClaimKind<BodyBlocking> blocking = AddOwnClaim("ore:blocking", RuleForms.Default.BodyBlocking, new ClaimOptions { StaysWhileHeld = true });
        ClaimKind<float> hovering = AddOwnClaim("ore:hovers", RuleForms.Default.Single, new ClaimOptions());
        _movement = new BodyMovement(
            moves,
            blocking,
            hovering,
            walk,
            corners,
            States.AddState("ore:walk-ground", 1, RuleForms.Default.GroundSeen),
            States.AddState("ore:ground-changes", 1, RuleForms.Default.GroundSeen),
            AddTurns("ore:walk-checks", PathChecksPerStep),
            States.AddState("ore:walk-waits", 1, RuleForms.Default.Int64),
            States.AddState("ore:walk-shared-search", 1, RuleForms.Default.SharedSearchSeen),
            States.AddState("ore:walk-around-movable", 1, RuleForms.Default.LocalPathProgress),
            steer,
            fling,
            jump,
            aloft,
            carriedTo,
            face,
            options);
        Add(new RuleDeclaration<Walk, WalkState>(WalkRule.Name, 1, new WalkRule(moves), walk, Reader));
        _operations.Add(RedirectWalkOperation.Name, _movement.Redirect);
        Add(new RuleDeclaration<Steer, SteerState>(SteerRule.Name, 1, new SteerRule(moves), steer, Reader));
        Add(new RuleDeclaration<Fling, FlingState>(FlingRule.Name, 1, new FlingRule(moves, Conditions), fling, Reader));
        AddEngineRule(PushRule.Name, 1, new PushRule(Conditions));
        Add(new RuleDeclaration<Jump, JumpState>(JumpRule.Name, 1, new JumpRule(moves, () => FallHarms), jump, Reader));
        AddEngineRule(LiftRule.Name, 1, new LiftRule());
        Add(new RuleDeclaration<Aloft, AloftState>(AloftRule.Name, 1, new AloftRule(moves), aloft, Reader));
        _operations.Add(MoveLiftedOperation.Name, _movement.MoveLifted);
        AddEngineRule(LetFallRule.Name, 1, new LetFallRule());
        Add(new RuleDeclaration<Face, FaceState>(FaceRule.Name, 1, new FaceRule(), face, Reader));
        AddEngineRule(HoverRule.Name, 1, new HoverRule(hovering));
        return _movement;
    }

    /// <summary>Declares the orders that most games need, <see cref="MoveTo"/>, <see cref="Approach"/> and <see cref="Gather"/>, which content calls <c>ore:move-to</c>,
    /// <c>ore:approach</c> and <c>ore:gather</c>, and with a <see cref="Setup.GameSetup"/> the <see cref="ApproachStyle"/>, <c>ore:approach-style</c>. There is one such declaration, after <see cref="AddMovement"/>.</summary>
    /// <exception cref="ArgumentException">The orders are in no line, or <see cref="OrderOptions.ClaimDistance"/> is below 0 or not finite.</exception>
    /// <exception cref="InvalidOperationException">Movement is not declared yet, or orders are already.</exception>
    public ActorOrders AddOrders(OrderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Line.IsLine)
        {
            throw new ArgumentException($"'{options.Line.Name}' is no line.", nameof(options));
        }
        if (options.ClaimDistance is { } beyond && !(beyond >= 0 && float.IsFinite(beyond)))
        {
            throw new ArgumentException("The distance at which a turn is claimed is 0 or more, and finite.", nameof(options));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MostSteps, 1);
        if (_movement is not { } movement || _orderLine is not null)
        {
            throw new InvalidOperationException("Orders are declared once, and after movement.");
        }
        _orderLine = options.Line;
        (_mostSteps, _whenAStepFails) = (options.MostSteps, options.WhenAStepFails);
        ClaimOptions claims = new() { StaysWhileHeld = true };
        ClaimKind<PlaceAround> places = AddOwnClaim("ore:place-around", RuleForms.Default.PlaceAround, claims, new PlacesAround());
        ClaimKind<double> attackers = AddOwnClaim("ore:attackers", RuleForms.Default.Double, claims, new AttackerLimit(options.AttackLimit));
        ClaimOptions keepsNobodyOut = claims with { TellsRelease = false };
        ClaimKind<double> coming = AddOwnClaim("ore:comes-to-attack", RuleForms.Default.Double, keepsNobodyOut);
        ClaimKind<PlaceAround> overlaps = AddOwnClaim("ore:overlap-around", RuleForms.Default.PlaceAround, keepsNobodyOut);
        _overlapsAround = overlaps;
        ClaimOptions marks = new() { TellsRelease = false };
        ConditionKind waiting = AddOwnCondition("ore:waits-for-place", marks);
        ConditionKind waitingForTurn = AddOwnCondition("ore:waits-for-turn", marks);
        ReachOperation reach = new();
        _operations.Add(ReachOperation.Name, reach);
        StateKind<OrderedWalk> going = States.AddState(MoveToRule.Name, 1, RuleForms.Default.OrderedWalk);
        StateKind<GatherState> gathering = States.AddState(GatherRule.Name, 1, RuleForms.Default.GatherState);
        StateKind<ApproachState> approaching = States.AddState(ApproachRule.Name, 5, RuleForms.Default.ApproachState);
        Add(new RuleDeclaration<MoveTo, OrderedWalk>(MoveToRule.Name, 1, new MoveToRule(options.Line, movement.Moves), going, Reader));
        Add(new RuleDeclaration<Gather, GatherState>(GatherRule.Name, 1, new GatherRule(options.Line, movement.Moves), gathering, Reader));
        ApproachStyleRule styles = new(() => _facts);
        // It holds a formula, which only a reader that knows the facts can read and write.
        if (_facts is not null)
        {
            AddEngineRule(ApproachStyleRule.Name, 1, styles);
        }
        Add(new RuleDeclaration<Approach, ApproachState>(
            ApproachRule.Name,
            1,
            new ApproachRule(movement.Moves, movement.Blocking, places, overlaps, attackers, coming, waiting, waitingForTurn, reach, movement.Redirect, styles, options.ClaimDistance, options.AttackLimit is not null),
            approaching,
            Reader));
        return new ActorOrders(options.Line, places, attackers, coming, movement.Blocking, movement.Moves, options);
    }

    /// <summary>Declares that groups can have a <see cref="Formation"/> and followers <see cref="KeepPlace"/>, which content calls
    /// <c>ore:formation</c> and <c>ore:keep-place</c>. There is one such declaration, after <see cref="AddGroups"/> and
    /// <see cref="AddOrders"/>.</summary>
    /// <returns>What turns the formation of a group to a direction.</returns>
    /// <exception cref="InvalidOperationException">Groups or orders are not declared yet, or formations are already.</exception>
    public Operation<FaceFormation, FormationFaced> AddFormations(FormationOptions options)
    {
        Check("formations", options);
        if (_movement is not { } movement || _orderLine is not { } line || _groups is null || _hasFormations)
        {
            throw new InvalidOperationException("Formations are declared once, and after groups and orders.");
        }
        _hasFormations = true;
        StateKind<float> facing = States.AddState("ore:formation-facing", 1, RuleForms.Default.Single);
        FaceFormationOperation face = new(facing);
        _operations.Add(FaceFormationOperation.Name, face);
        StateKind<FormationState> laid = States.AddStateUnchecked(FormationRule.Name, 1, RuleForms.Default.FormationState);
        StateKind<OrderedWalk> keeping = States.AddState(KeepPlaceRule.Name, 1, RuleForms.Default.OrderedWalk);
        Add(new RuleDeclaration<Formation, FormationState>(FormationRule.Name, 1, new FormationRule(facing), laid, Reader));
        Add(new RuleDeclaration<KeepPlace, OrderedWalk>(
            KeepPlaceRule.Name, 1, new KeepPlaceRule(line, movement.Moves, options), keeping, Reader));
        return face;
    }

    /// <summary>Declares <see cref="Animate"/>, with a claim by which <see cref="WorldView.TryGetClip"/> passes over everybody who plays nothing.</summary>
    internal void AddAnimate(StackId line)
    {
        _animated = AddOwnCondition("ore:animated");
        AddEngineRule("ore:animate", 1, new AnimateRule(line, _animated));
    }

    /// <summary>The claim <c>ore:untargetable</c>, for a rule whose owner nobody outside of their group notices, strikes or chooses, as
    /// <see cref="WorldView.CanTarget"/> tells. It is declared the first time, and is the same each time after.</summary>
    /// <exception cref="InvalidOperationException">The schema is built already.</exception>
    public ConditionKind AddUntargetable()
    {
        CheckThatOpen();
        return _untargetable ??= AddOwnCondition("ore:untargetable", new ClaimOptions { StaysWhileHeld = true });
    }

    /// <summary>The claim <c>ore:time-scale</c>, which a rule holds on the world (<see cref="WorldView.Entity"/>) to slow time, with the share of its speed that is left, above 0 and at
    /// most 1. <see cref="WorldView.GetTimeScale"/> tells the slowest. It is declared the first time, and is the same each time after.</summary>
    /// <exception cref="InvalidOperationException">The schema is built already.</exception>
    public ClaimKind<float> AddTimeScale()
    {
        CheckThatOpen();
        return _timeScale ??= AddOwnClaim("ore:time-scale", RuleForms.Default.Single, new ClaimOptions());
    }

    /// <summary>Declares <see cref="Controlled"/>, by which somebody counts for the side of somebody else for a time, and which content calls <c>ore:controlled</c>. There is one
    /// such declaration, after <see cref="AddOrders"/> if the game has orders. <see cref="WorldView.GetSideOf"/> tells the side, and the functions of the game that
    /// compare sides have to ask it.</summary>
    /// <exception cref="InvalidOperationException">It is declared already.</exception>
    public void AddControl()
    {
        CheckThatOpen();
        if (_controlled is not null)
        {
            throw new InvalidOperationException("Control is declared once.");
        }
        _controlled = AddOwnCondition(ControlledRule.Name, new ClaimOptions { StaysWhileHeld = true });
        AddEngineRule(ControlledRule.Name, 1, new ControlledRule(_controlled, _orderLine));
    }

    private ConditionKind AddOwnCondition(string name, ClaimOptions? options = null)
    {
        ConditionKind kind = new(name, _claims.Count, options ?? new ClaimOptions(), AddClaimTarget(name), AddToldFlag(name));
        _claims.Add(kind);
        return kind;
    }

    private ClaimKind<T> AddOwnClaim<T>(string name, JsonTypeInfo<T> value, ClaimOptions options, ClaimFit<T>? fit = null, int version = 1)
        where T : unmanaged
    {
        ClaimKind<T> kind = new(
            name, _claims.Count, options, AddClaimTarget(name), AddToldFlag(name), States.AddState($"ore:claim-value:{name}", version, value), fit);
        _claims.Add(kind);
        return kind;
    }

    /// <summary>Declares that entities can be volumes. There is one such declaration.</summary>
    /// <exception cref="ArgumentException">Volumes are declared already.</exception>
    public void AddVolumes(VolumeOptions options)
    {
        Check("volumes", options);
        _volumes = _volumes is null ? options : throw new ArgumentException("Volumes are already declared.", nameof(options));
    }

    /// <summary>Declares that entities can be projectiles. There is one such declaration.</summary>
    /// <exception cref="ArgumentException">Projectiles are declared already.</exception>
    public void AddProjectiles(ProjectileOptions options)
    {
        Check("projectiles", options);
        _projectiles = _projectiles is null ? options : throw new ArgumentException("Projectiles are already declared.", nameof(options));
    }

    /// <summary>Declares that entities can be items. There is one such declaration.</summary>
    /// <exception cref="ArgumentException">Items are declared already.</exception>
    public void AddItems(ItemOptions options)
    {
        Check("items", options);
        _items = _items is null ? options : throw new ArgumentException("Items are already declared.", nameof(options));
        if (options.LayoutOf is not null && Equipment is not null)
        {
            throw new ArgumentException("The equipment of the content says already where somebody wears things.", nameof(options));
        }
        if (options.SwitchSeconds is not null)
        {
            Add(new RuleDeclaration<SwitchingSet>(SwitchingSetRule.Name, 1, new SwitchingSetRule(), null, Reader));
        }
    }

    /// <summary>Declares that there are groups, such as a party or a pack, with the rule <see cref="Member"/>, which content calls
    /// <c>ore:member</c>. There is one such declaration.</summary>
    /// <exception cref="ArgumentException">Groups are declared already.</exception>
    public void AddGroups(GroupOptions options)
    {
        Check("groups", options);
        _groups = _groups is null ? options : throw new ArgumentException("Groups are already declared.", nameof(options));
        Add(new RuleDeclaration<Member>(MemberRule.Name, 1, new MemberRule(), null, Reader));
    }

    /// <summary>Declares the facts that the world and actors can have. There is one such declaration.</summary>
    /// <exception cref="ArgumentException">Facts are declared already.</exception>
    public void AddFacts(FactNames facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        CheckThatOpen();
        _facts = _facts is null ? facts : throw new ArgumentException("Facts are already declared.", nameof(facts));
    }

    /// <summary>Declares what to do when a world is loaded, for state that content names: take away what the content no longer has, and list
    /// it for <see cref="World.LoadProblems"/>, or refuse the save by <see cref="LoadedState.Refuse"/>. The checks are called in the order in which they
    /// were added, before any rule.</summary>
    public void AddLoadCheck(Func<LoadedState, IEnumerable<ContentProblem>> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        CheckThatOpen();
        _loadChecks.Add(check);
    }

    /// <summary>Declares what a mechanism keeps in a save of a world, see <see cref="Saves.WorldRecord"/>, for what is not a state that lasts on the entity of the world.</summary>
    /// <param name="name">Its name in the save.</param>
    /// <param name="savedForm">How it is written. That may happen on another thread, after the world has gone on.</param>
    /// <param name="take">Takes it from a world, or null for nothing. It gives an object that nothing changes afterwards, with names and no entities.</param>
    /// <param name="give">Gives it to a new world, before its first step.</param>
    /// <exception cref="ArgumentException">Something else has this name.</exception>
    /// <exception cref="InvalidOperationException">The schema is already built.</exception>
    public void AddToSave<T>(string name, JsonTypeInfo<T> savedForm, Func<SaveScope, T?> take, Action<World, T> give)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(savedForm);
        ArgumentNullException.ThrowIfNull(take);
        ArgumentNullException.ThrowIfNull(give);
        CheckThatOpen();
        if (_saveParts.Exists(part => part.Name == name))
        {
            throw new ArgumentException($"'{name}' is in the save already.", nameof(name));
        }
        _saveParts.Add(new SavePart<T>(name, savedForm, take, give));
    }

    /// <summary>Declares a reason why a save cannot be taken, such as a fight, for <see cref="Saves.WorldRecord.Check"/>. The first that is given counts.</summary>
    /// <exception cref="InvalidOperationException">The schema is already built.</exception>
    public void AddSaveCheck(Func<SaveScope, Refusal?> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        CheckThatOpen();
        _saveChecks.Add(check);
    }

    /// <summary>The parameters of every rule added so far, as variants of <see cref="RuleParameters"/> for the
    /// <see cref="ContentReader"/> of the game. The member <c>rule</c> names the rule.</summary>
    public JsonPolymorphismOptions CreateVariants()
    {
        JsonPolymorphismOptions variants = new() { TypeDiscriminatorPropertyName = "rule" };
        foreach (RuleDeclaration rule in _rules.Values)
        {
            variants.DerivedTypes.Add(new JsonDerivedType(rule.ParametersType, rule.Name));
        }
        return variants;
    }

    /// <summary>Finishes the schema. Nothing can be declared after it.</summary>
    /// <param name="reader">The reader of the game's content, which also reads and writes parameters in a save.</param>
    /// <exception cref="ArgumentException">The parameters of a rule could not be saved without loss, or a rule that lasts keeps a <see cref="WeakId"/>.</exception>
    public RuleSchema Build(ContentReader reader) => Build(reader, null);

    internal RuleSchema Build(ContentReader reader, ContentCatalog? content)
    {
        ArgumentNullException.ThrowIfNull(reader);
        foreach (RuleDeclaration rule in _rules.Values)
        {
            if (reader.FindLoss(rule.ParametersType) is { } loss)
            {
                throw new ArgumentException($"The parameters of '{rule.Name}' cannot be saved: {loss}", nameof(reader));
            }
            string? passing = rule.FindOnlyInPlay(reader);
            rule.IsOnlyInPlay = passing is not null;
            if (rule.CanLast && passing is not null)
            {
                throw new ArgumentException($"'{rule.Name}' cannot last: {passing}", nameof(reader));
            }
        }
        _reader = reader;
        ChangeAspects.Close();
        return new RuleSchema(States, _rules, _operations, [.. _amounts], [.. _claims], _movement, _volumes, _groups, _projectiles, _items, SlotNames, Equipment, _facts, [.. _loadChecks])
        {
            Content = content,
            SaveParts = [.. _saveParts],
            SaveChecks = [.. _saveChecks],
            Animated = _animated,
            MostSteps = _mostSteps,
            WhenAStepFails = _whenAStepFails,
            Turns = Turns,
            OverlapsAround = _overlapsAround,
            Untargetable = _untargetable,
            Controlled = _controlled,
            TimeScale = _timeScale,
            ItemNeeds = ItemNeeds,
            FindMostInPile = FindMostInPile,
            FindAmountOfItem = FindAmountOfItem,
            IsInHand = IsInHand,
            FindCapacity = FindCapacity,
            FindUse = FindUse,
            GoesBy = GoesBy,
            AbilityHasAnyMark = AbilityHasAnyMark,
            Falls = Falls,
            MovingHitboxes = MovingHitboxes,
            FindRulesOfDeath = FindRulesOfDeath,
            RuleGivers = RuleGivers,
            ChangeAspects = ChangeAspects,
        };
    }

    internal IItemNeeds? ItemNeeds { get; set; }

    /// <summary>Which amount each of an item becomes for whoever gets it, who has the amount or whose group has it, or null for an item that stays one. It may only read, and
    /// the item need not exist yet. The entities of the content set it, from <see cref="Definitions.EntityDefinition.Becomes"/>.</summary>
    public Func<WorldView, EntityId, Amount?>? FindAmountOfItem { get; set; }

    internal Func<WorldView, EntityId, EntityId, bool>? IsInHand { get; set; }

    /// <summary>How many like an item can be one pile, or null for no piles. <c>AddEntities</c> sets it to read the <c>stack</c> of the definition.</summary>
    public Func<WorldView, EntityId, int>? FindMostInPile { get; set; }

    /// <summary>How many uses are in an item when it is full, and null for an item without a use, which counts as one. <c>AddEntities</c> sets it to read the <c>use</c> of the definition.</summary>
    public Func<WorldView, EntityId, double?>? FindCapacity { get; set; }

    /// <summary>What an item does when it is used, and null for an item without a use. <c>AddEntities</c> sets it to read the <c>use</c> of the definition.</summary>
    public Func<WorldView, EntityId, ItemUse?>? FindUse { get; set; }

    /// <summary>Whether an item goes by a name in <see cref="ItemTake.What"/>, or null for never. <c>AddEntities</c> sets it to read the id and the marks of the
    /// definition.</summary>
    public Func<WorldView, EntityId, DefinitionId, bool>? GoesBy { get; set; }

    /// <summary>Whether the ability of a blow has one of some marks, for <see cref="Combat.AvoidanceStep.Marks"/>, or null for never. <c>AddAbilities</c> sets it to read the
    /// marks of the definition.</summary>
    public Func<DefinitionId, IReadOnlyList<DefinitionId>, bool>? AbilityHasAnyMark { get; set; }

    internal RagdollFalls? Falls { get; set; }

    internal IMovingHitboxes? MovingHitboxes { get; set; }

    internal Func<WorldView, EntityId, EntityId, IReadOnlyList<RuleParameters>>? FindRulesOfDeath { get; set; }

    internal IRuleGivers? RuleGivers { get; set; }

    private ConditionKind? _animated;
    private ConditionKind? _untargetable;
    private ConditionKind? _controlled;
    private ClaimKind<float>? _timeScale;

    private ContentReader Reader() => _reader!;

    private void CheckThatOpen()
    {
        if (_reader is not null)
        {
            throw new InvalidOperationException("The schema is already built.");
        }
    }

    private void Check(string name, int version, Rule rule, bool isEngine = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        Check(name, rule, isEngine);
    }

    private void Check(string name, object shared, bool isEngine = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(shared);
        CheckThatOpen();
        if (!isEngine && name.StartsWith("ore:", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{name}' starts with 'ore:', which is kept for the engine.", nameof(name));
        }
        if (FindChangingField(shared.GetType()) is { } field)
        {
            // The compiler keeps a constructor parameter that is used later in a field called <name>P.
            string what = field.Name[0] == '<' ? $"keeps '{field.Name[1..field.Name.IndexOf('>')]}'" : $"has {field.Name}";
            throw new ArgumentException(
                $"'{name}' {what}, which can change. One object serves every use, so what one use remembers has to be "
                    + "state. Anything else goes into a readonly field.",
                nameof(shared));
        }
    }

    internal string? FindFault(RuleParameters parameters, LoadReport? report)
    {
        if (!_byParameters.TryGetValue(parameters.GetType(), out RuleDeclaration? rule))
        {
            return null;
        }
        using LoadReport.Scope? scope = report?.Enter(rule.Code);
        return rule.FindFault(parameters);
    }

    private void Add<TParameters>(RuleDeclaration<TParameters> rule)
        where TParameters : RuleParameters
    {
        if (_byParameters.TryGetValue(typeof(TParameters), out RuleDeclaration? other))
        {
            throw new ArgumentException($"'{rule.Name}' has the same type of parameters as '{other.Name}'.");
        }
        if (!_rules.TryAdd(rule.Name, rule))
        {
            throw new ArgumentException($"'{rule.Name}' is already declared.");
        }
        _byParameters.Add(typeof(TParameters), rule);
    }

    private static FieldInfo? FindChangingField(Type? type)
    {
        for (; type is not null; type = type.BaseType)
        {
            FieldInfo? field = type
                .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .FirstOrDefault(field => !field.IsInitOnly);
            if (field is not null)
            {
                return field;
            }
        }
        return null;
    }

    private static Type? StateTypeOf(Type? type)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Rule<,>))
            {
                return type.GetGenericArguments()[1];
            }
        }
        return null;
    }
}
