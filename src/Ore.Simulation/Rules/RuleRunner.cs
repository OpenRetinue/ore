// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>
/// Calls the rules of a world and lands what they ask for, one thing at a time: what is asked for during a call waits
/// until everyone was told, and then comes before what was waiting already.
/// </summary>
internal sealed partial class RuleRunner
{
    // About how many parts of a step the profiler has besides the rules and the operations.
    private const int OtherParts = 100;

    private readonly RuleSchema _schema;
    private readonly ILogger _logger;
    private readonly IBodyMechanism[] _mechanisms;
    private readonly EntityId _world;

    // What was asked for and waits, the next on top.
    private readonly Stack<RuleRequest> _waiting = new();

    // What was asked for since the last request landed, in order.
    private readonly List<RuleRequest> _asked = [];

    // Rules that go on from a record and have not been told yet that they are awake.
    private readonly List<EntityId> _goesOn = [];

    // New entities that have an identifier but did not land yet.
    private readonly HashSet<EntityId> _pending = [];

    // Those of which whoever asked waits for an answer, with why they were refused.
    private readonly Dictionary<EntityId, Refusal?> _refusalsOfNew = [];

    // Rules that asked to end. They still exist, but hear only the answers to what they asked for.
    private readonly HashSet<EntityId> _ending = [];

    internal OwnerRules OwnerRules { get; }

    internal RuleKinds Kinds { get; }
    private static int _profilers;
    private Comparison<EntityId>? _byStrength;
    private Func<EntityId, EntityId, bool>? _givesWay;
    private Comparison<EntityId>? _byClaimOrder;
    private Comparison<EntityId>? _ordersFirst;
    private readonly ClaimList _declaredClaims = new();
    private readonly Stack<Participants> _freeParticipants = [];
    private readonly ProfilerMarker[] _ruleMarkers;
    private readonly ProfilerMarker[] _phaseMarkers;
    private readonly ProfilerMarker _markBegin;
    private readonly ProfilerMarker[] _markLandings;
    private readonly ProfilerMarker _markLanding;
    private readonly ProfilerMarker _markTimers;
    private readonly ProfilerMarker _markRegaining;
    private readonly ProfilerMarker _markBlocking;
    private readonly ProfilerMarker _markBodies;
    private readonly ProfilerMarker _markProjectiles;
    private readonly ProfilerMarker _markVolumes;
    private readonly ProfilerMarker _markGroups;
    private readonly ProfilerMarker _markBodyChanges;
    private readonly ProfilerMarker _markGrowth;
    private readonly ProfilerMarker _markProjectileChanges;
    private readonly StepRules _attachedBy = new();
    private readonly StepRules[] _stepRules = [.. Enum.GetValues<StepPhase>().Select(_ => new StepRules())];
    private readonly List<RuleError> _errors = [];

    // Large enough from the start, since the most of a phase can have their turn in the same step long after the first.
    private readonly List<EntityId> _turns = new(64);
    private readonly Stack<List<EntityId>> _freeLists = new();

    private readonly Dictionary<Operation, OperationRequests> _operations;
    private readonly Dictionary<Type, object> _perWorld = [];
    private readonly StateKind[] _amountStates;
    private readonly int _aspectCount;
    private readonly Participants _asking;

    // The call that is being made, and what it asked to change.
    internal List<(EntityId Entity, StateKind Kind)> AskedChanges { get; } = [];
    private bool _isLastCall;

    // The rule that is called, or that asked for what is landing.
    internal EntityId OnBehalfOf { get; set; }
    private bool _endsAfterCall;
    private Refusal? _failure;

    // Who asked for what is landing, before it who asked for what led to that, and so on.
    private readonly List<EntityId> _chain = [];
    private int _depth = -1;
    private int _landed;
    private bool _chainIsStopped;
    private bool _stepIsFull;

    public RuleRunner(
        RuleSchema schema,
        EntityStore store,
        EntityId world,
        ILogger logger,
        INavigator? navigator,
        IAvoidance? avoidance,
        WorldPhysics? physics)
    {
        _schema = schema;
        _logger = logger;
        Profiler = new StepProfiler(Interlocked.Increment(ref _profilers), (schema.Declarations.Count * RuleCallSlots) + schema.Operations.Count + OtherParts);
        Store = store;
        _world = world;
        WorldState state = store.Get(world, schema.World);
        Tick = state.Tick;
        TicksPerSecond = state.TicksPerSecond;
        _nextOrder = state.NextOrder;
        Random = new RandomNumbers(state.Random);
        View = new WorldView(this);
        Kinds = new RuleKinds(schema.Declarations.Select(static declaration => declaration.Rule), schema.AnsweredKinds);
        OwnerRules = new OwnerRules(use => Store.Get(use, _schema.Rule).Declaration.Rule, Kinds);
        Questions = new RuleQuestions(this, schema, OwnerRules);
        Kept = new KeptValues(this);
        _pieces = schema.ItemSets is { HasAny: true } sets ? new WornPieces(sets) : null;
        Events = new WorldEvents(this);
        Landing = new Participants(this);
        _asking = new Participants(this);
        _claiming = new Participants(this);
        _atTurn = new Participants(this);
        _claims = [.. schema.Claims.Select(kind => kind.CreateIndex())];
        _amountStates = [.. schema.Amounts.Select(amount => amount.State)];
        _aspectCount = schema.ChangeAspects.All.Count;
        _regained = [.. schema.Amounts.Where(static amount => amount.Regaining is not null)];
        _operations = schema.Operations.ToDictionary(entry => entry.Value, entry => entry.Value.CreateRequests(entry.Key));
        foreach (OperationRequests requests in _operations.Values)
        {
            requests.Marker = Profiler.Register(PartGroup.Operation, requests.Name);
        }
        OnGround = new GroundRunner(this, schema, navigator, avoidance, physics);
        Hitboxes = new HitboxRunner(this, schema, _logger);
        SpatialIndexes = physics?.SpatialIndexes;
        Volumes = new VolumeRunner(this, schema);
        Platforms = new PlatformRunner(this, schema);
        Falls = new FallRunner(this, schema, _logger, physics);
        Projectiles = new ProjectileRunner(this, schema);
        _mechanisms = [Volumes, Falls, Projectiles];
        _markBegin = Profiler.Register(PartGroup.Phase, "Begin");
        _markLandings = [.. Enum.GetValues<RuleRequestKind>().Select(kind => Profiler.Register(PartGroup.Landing, kind.ToString()))];
        _markLanding = Profiler.Register(PartGroup.Phase, "Land");
        _markTimers = Profiler.Register(PartGroup.Phase, "Timers");
        _markRegaining = Profiler.Register(PartGroup.Phase, "Regain");
        _markBlocking = Profiler.Register(PartGroup.Phase, "Blocking");
        _markBodies = Profiler.Register(PartGroup.Phase, "Bodies");
        _markProjectiles = Profiler.Register(PartGroup.Phase, "Projectiles");
        _markVolumes = Profiler.Register(PartGroup.Phase, "Volumes");
        _markGroups = Profiler.Register(PartGroup.Phase, "Groups");
        _markBodyChanges = Profiler.Register(PartGroup.Phase, "BodyChanges");
        _markGrowth = Profiler.Register(PartGroup.Phase, "Growth");
        _markProjectileChanges = Profiler.Register(PartGroup.Phase, "ProjectileChanges");
        _phaseMarkers = [.. Enum.GetValues<StepPhase>().Select(phase => Profiler.Register(PartGroup.Phase, "Rules " + phase))];
        _ruleMarkers = new ProfilerMarker[schema.Declarations.Count * RuleCallSlots];
        foreach (RuleDeclaration declaration in schema.Declarations)
        {
            for (int slot = 0; slot < RuleCallSlots; slot++)
            {
                _ruleMarkers[(declaration.Index * RuleCallSlots) + slot] = Profiler.Register(PartGroupOf(slot), declaration.Name);
            }
        }
    }

    /// <summary>Counts and times the parts of a step, once it is enabled.</summary>
    public StepProfiler Profiler { get; }

    /// <summary>The bodies on the ground, and how they move.</summary>
    public GroundRunner OnGround { get; }

    internal HitboxRunner Hitboxes { get; }

    public ISpatialIndexProvider? SpatialIndexes { get; }

    internal VolumeRunner Volumes { get; }

    internal PlatformRunner Platforms { get; }

    internal long NextOrder => _nextOrder;

    internal FallRunner Falls { get; }

    internal ProjectileRunner Projectiles { get; }

    public ISolidGround? Ground => OnGround.Ground;

    public EntityStore Store { get; }

    public long Tick { get; private set; }

    public long Revision { get; private set; }

    public int TicksPerSecond { get; }

    public RandomNumbers Random { get; }

    public WorldView View { get; }

    internal T? FindPerWorld<T>()
        where T : class => _perWorld.TryGetValue(typeof(T), out object? kept) ? (T)kept : null;

    internal T AddPerWorld<T>(T made)
        where T : class
    {
        _perWorld.Add(typeof(T), made);
        return made;
    }

    public RuleQuestions Questions { get; }

    public WorldEvents Events { get; }

    /// <summary>Whether something lands now. It stays so when an exception got out, since the state may then contradict itself.
    /// </summary>
    public bool IsRunning { get; set; }

    public EntityId World => _world;

    /// <summary>Who takes part in the operation that is landing.</summary>
    public Participants Landing { get; }

    public RuleSchema Schema => _schema;

    public int LongestChain { get; set; } = 32;

    public int RequestsLeft => LongestChain - _depth;

    public int MostRequestsPerStep { get; set; } = 100_000;

    public bool ThrowsOnError { get; set; }

    /// <summary>Whether a refusal gets the values that only a reader needs, also when nobody reads it.</summary>
    public bool AlwaysSaysWhy { get; set; }

    /// <summary>Whether whoever asked for what is checked now reads why it is refused. When nobody does, a refusal leaves out
    /// what only a reader needs, but keeps its kind, so that nothing else depends on it.</summary>
    public bool SaysWhy { get; set; } = true;

    public IReadOnlyList<RuleError> Errors => _errors;

    public WorldState State => new(Tick, TicksPerSecond, Random.State, _nextOrder);

    [NoAllocation]
    public bool Exists(EntityId entity) =>
        Store.Exists(entity) && !Store.Has(entity, _schema.Ended) && !_pending.Contains(entity);

    /// <summary>Whether an entity was removed or has ended, or was refused. One that waits to land is not gone.</summary>
    public bool IsGone(EntityId entity) => !Store.Exists(entity) || Store.Has(entity, _schema.Ended);

    /// <summary>Whether something was asked for from outside and waits for the next step.</summary>
    public bool HasWaiting => _asked.Count > 0;

    /// <exception cref="InvalidOperationException">Something lands now.</exception>
    public void ThrowIfRunning()
    {
        if (IsRunning)
        {
            throw new InvalidOperationException(
                "The world is in the middle of a step, or an exception has stopped one. A rule asks through its context.");
        }
    }

    [NoAllocation]
    public void Step()
    {
        Profiler.CountStep();
        _cameInStep.Clear();
        using (_markBegin.Begin())
        {
            Begin();
        }
        Tick++;
        Platforms.BeginStep();
        Hitboxes.IsInStep = true;
        using (_markLanding.Begin())
        {
            LandAll();
        }
        for (StepPhase phase = 0; (int)phase < _stepRules.Length; phase++)
        {
            if (phase == StepPhase.Timers)
            {
                using (_markTimers.Begin())
                {
                    RunTimers();
                }
                using (_markRegaining.Begin())
                {
                    RegainAmounts();
                }
                using (_markBlocking.Begin())
                {
                    OnGround.CompareBlocking();
                }
            }
            if (phase == StepPhase.Movement)
            {
                // Riders go by the ground of the stop from the arrival on, and by that of the deck from the departure on.
                if (Platforms.HasLeftOrArrived)
                {
                    using (_markBlocking.Begin())
                    {
                        OnGround.CompareBlocking();
                    }
                }
                using (_markBodies.Begin())
                {
                    OnGround.MoveBodies();
                    AdvanceMechanisms(phase);
                }
            }
            if (phase == StepPhase.Hits)
            {
                using (_markProjectiles.Begin())
                {
                    AdvanceMechanisms(phase);
                }
            }
            if (phase == StepPhase.Volumes)
            {
                using (_markVolumes.Begin())
                {
                    AdvanceMechanisms(phase);
                }
            }
            if (phase == StepPhase.Decisions)
            {
                using (_markGroups.Begin())
                {
                    for (int round = 0; SettleGroups(round); round++)
                    {
                    }
                }
            }
            using (_phaseMarkers[(int)phase].Begin())
            {
                RunStepRules(_stepRules[(int)phase]);
            }
        }
        SettleTheRest();
        using (_markBodyChanges.Begin())
        {
            ListBodyChanges(timePassed: true);
            ListGroundChanges();
        }
        using (_markProjectileChanges.Begin())
        {
            Projectiles.ListProjectileChanges();
        }
        using (_markGrowth.Begin())
        {
            if (!Store.GrowAhead())
            {
                GrowTablesAhead();
            }
        }
        Hitboxes.IsInStep = false;
    }

    // One a step, as in the store.
    private void GrowTablesAhead()
    {
        if (_seenBodies.GrowAhead() || OwnerRules.GrowAhead() || Kept.GrowAhead())
        {
            return;
        }
        foreach (ClaimIndex claims in _claims)
        {
            if (claims.GrowAhead())
            {
                return;
            }
        }
    }

    public void StepPaused()
    {
        _cameInStep.Clear();
        Begin();
        LandAll();
        SettleTheRest();
        ListBodyChanges(timePassed: false);
        ListGroundChanges();
        Projectiles.ListProjectileChanges();
    }

    /// <summary>Lands what waits outside of any step.</summary>
    public void Land()
    {
        _cameInStep.Clear();
        AskedToLeaveOrReturn.Clear();
        AskedToMove.Clear();
        Revision++;
        _landed = 0;
        _stepIsFull = false;
        LandAll();
        SettleTheRest();
    }

    // A save does not have what waits here, so nothing may be left. The groups come last, for all that the others lead to. Only they, and somebody who has left a
    // volume since they were set down elsewhere, lead to another round, since the comparison of what blocks costs the same each time.
    [NoAllocation]
    private void SettleTheRest()
    {
        bool goesOn = true;
        for (int round = 0; goesOn; round++)
        {
            using (_markBodies.Begin())
            {
                AfterLanding();
            }
            using (_markBlocking.Begin())
            {
                OnGround.CompareBlocking();
            }
            // Whoever was set down can have left a platform too.
            bool haveLeft = Volumes.HasLeft || HasWaiting;
            if (haveLeft)
            {
                SettleAll();
                LandAll();
            }
            using (_markGroups.Begin())
            {
                goesOn = SettleGroups(round) || (haveLeft && round < LongestChain);
            }
        }
    }

    internal Vector3 MiddleOf(EntityId body, in NavigationPlace place) =>
        place.Position + new Vector3(0, Store.Get(body, _schema.Body).Height / 2, 0);

    // Where the bodies that have moved by themselves in this step stood before. Whoever was put somewhere has not come from anywhere.
    internal Dictionary<EntityId, Vector3> MovedFrom { get; } = [];

    internal bool BodiesHaveMoved { get; set; }

    internal static void SortBySerial(List<EntityId> entities) =>
        entities.Sort(static (left, right) => left.Serial.CompareTo(right.Serial));

    internal float GetFarthestMove()
    {
        float farthest = 0;
        foreach ((EntityId body, Vector3 from) in MovedFrom)
        {
            farthest = Math.Max(farthest, Vector3.Distance(from, Store.Get(body, _schema.Place).Position));
        }
        return farthest;
    }

    [NoAllocation]
    private void AdvanceMechanisms(StepPhase phase)
    {
        foreach (IBodyMechanism mechanism in _mechanisms)
        {
            mechanism.Advance(phase);
        }
    }

    [NoAllocation]
    private void AfterLanding()
    {
        foreach (IBodyMechanism mechanism in _mechanisms)
        {
            mechanism.AfterLanding();
        }
    }

    internal void NoteAway(EntityId entity, bool isAway)
    {
        foreach (IBodyMechanism mechanism in _mechanisms)
        {
            mechanism.NoteAway(entity, isAway);
        }
    }

    /// <summary>Lets each mechanism write what a save needs, before the world is copied.</summary>
    internal void CutMechanisms()
    {
        foreach (IBodyMechanism mechanism in _mechanisms)
        {
            mechanism.Cut();
        }
    }

    /// <summary>Lets each mechanism take up the state of a loaded world.</summary>
    internal void LoadMechanisms()
    {
        foreach (IBodyMechanism mechanism in _mechanisms)
        {
            mechanism.Load();
        }
    }

    private void Begin()
    {
        Store.ReleaseSlots();
        AskedToLeaveOrReturn.Clear();
        AskedToMove.Clear();
        _errors.Clear();
        Revision++;
        _landed = 0;
        _stepIsFull = false;
        foreach (EntityId entity in Store.With(_schema.Ended))
        {
            if (Store.Has(entity, _schema.Rule))
            {
                Unregister(entity);
            }
        }
        foreach (EntityId entity in Store.With(_schema.Ended))
        {
            ForgetRevisions(entity);
            Kept.Forget(entity);
            _readWhenJudged.Remove(entity);
            _givenUp.Remove(entity);
            Store.Remove(entity);
        }
    }

    /// <summary>Takes up a rule that is in the storage already, such as one that was just attached.</summary>
    /// <param name="use">The rule.</param>
    /// <param name="isLoaded">Whether it comes from a save, whose items are registered after all rules.</param>
    public void Register(EntityId use, bool isLoaded = false)
    {
        EntityId owner = OwnerOf(use);
        OwnerRules.Add(owner, use);
        if (isLoaded)
        {
            AttachedRule saved = Store.Get(use, _schema.Rule);
            SetRule(use, saved.Declaration, saved.Parameters);
        }
        if (ParametersOf(use).While is not null)
        {
            _underCondition.Add(use);
        }
        SetListed(use, isListed: true);
        if (!isLoaded && Store.Get(use, _schema.Rule).Declaration.Rule is RagdollRule)
        {
            Falls.NoteMoment(owner);
        }
        if (Store.Get(use, _schema.Rule).Declaration.Rule is SwitchingSetRule)
        {
            NoteSetSwitch(use, null, isLoaded);
        }
        ListMembership(use);
    }

    private void Unregister(EntityId use)
    {
        EntityId owner = OwnerOf(use);
        OwnerRules.Remove(owner, use);
        _underCondition.Remove(use);
        SetListed(use, isListed: false);
    }

    // In the lists of all rules of a kind, which are gone through without looking at anybody else.
    private void SetListed(EntityId use, bool isListed)
    {
        EntityId owner = OwnerOf(use);
        Rule rule = Store.Get(use, _schema.Rule).Declaration.Rule;
        Set(rule is IRunEachStep stepping ? _stepRules[(int)stepping.Phase] : null, owner);
        Set(rule is IBlock ? OnGround.Blocks : null, owner);
        Set(rule is IOpenGround ? OnGround.Opens : null, owner);
        Set(rule is IMoveSolidGround ? OnGround.SolidMoves : null, owner);
        Set(rule is IDeflectProjectiles ? Projectiles.Deflectors : null, owner);
        Set(rule is IIntercept ? Questions.Interceptors : null, owner);
        Set(rule is IAddHarm ? Questions.HarmAdders : null, owner);
        Set(rule is IContribute<AddedToWeapon> ? Questions.WeaponNumberAdders : null, owner);
        Set(OnGround.MoversLike(use), owner);
        if (rule is LimpRule)
        {
            Falls.NoteLimp(owner, use, isListed);
        }
        EntityId by = AttachedBy(use);
        Set(by != default ? _attachedBy : null, by);

        void Set(StepRules? list, EntityId of)
        {
            if (isListed)
            {
                list?.Add(of, use);
            }
            else
            {
                list?.Remove(of, use);
            }
        }
    }

    public EntityId AskToCreate(NewEntity entity, EntityId asker, Lasts lasts)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (IsPlainShot(entity))
        {
            return AskToCreateShot(entity, asker, lasts);
        }
        // Copies, since the caller may change its lists before this lands.
        int ruleCount = entity.Rules.Count + entity.Given.Count;
        RuleParameters[] rules = ruleCount == 0 ? [] : new RuleParameters[ruleCount];
        DefinitionId[] givers = ruleCount == 0 ? [] : new DefinitionId[ruleCount];
        for (int index = 0; index < entity.Rules.Count; index++)
        {
            rules[index] = entity.Rules[index];
        }
        for (int index = 0; index < entity.Given.Count; index++)
        {
            (givers[entity.Rules.Count + index], rules[entity.Rules.Count + index]) = entity.Given[index];
        }
        StateValue[] states = entity.Name is { } name ? [.. OnGround.StatesOf(entity), _schema.Name.WithValue(name)] : OnGround.StatesOf(entity);
        states = entity.Facts.Count > 0 ? [.. states, StateOf(entity.Facts)] : states;
        RecordedRule?[]? recorded = null;
        if (entity.Record is { } record)
        {
            states = [.. states, .. ReadLastingStates(record)];
            recorded = MatchRules(record, ref rules, ref givers);
        }
        EntityId id = Reserve(asker, lasts);
        ClaimSet[] claims = rules.Length == 0 ? [] : new ClaimSet[rules.Length];
        int kept = 0;
        try
        {
            for (int index = 0; index < rules.Length; index++)
            {
                RuleDeclaration declaration = _schema.RuleOf(rules[index]);
                try
                {
                    declaration.GetDuration(rules[index]);
                    claims[kept] = DeclaredClaims(rules[index], id, isOfStep: false);
                }
                catch (Exception error) when (recorded is not null)
                {
                    // The content may have changed since the record was taken, and the rest of it goes on.
                    Report(declaration.Name, default, error);
                    continue;
                }
                (rules[kept], givers[kept]) = (rules[index], givers[index]);
                if (recorded is not null)
                {
                    recorded[kept] = recorded[index];
                }
                kept++;
            }
        }
        catch
        {
            DropNew(id);
            throw;
        }
        if (kept < rules.Length)
        {
            Array.Resize(ref rules, kept);
            Array.Resize(ref givers, kept);
            Array.Resize(ref claims, kept);
            Array.Resize(ref recorded, kept);
        }
        Ask(new RuleRequest(RuleRequestKind.Create, id, asker)
        {
            Rules = rules,
            RuleClaims = claims,
            RuleGivers = givers,
            Record = entity.Record,
            SecondsSinceRecord = entity.SecondsSinceRecord,
            RecordedRules = recorded,
            States = states,
            Name = entity.Name,
            Item = entity.Item,
            Lasts = lasts,
        });
        return id;
    }

    /// <summary>Asks for a new entity and for an answer, which lands behind it.</summary>
    public Request<Created> AskToCreate(NewEntity entity, EntityId asker, Lasts lasts, out EntityId created)
    {
        created = AskToCreate(entity, asker, lasts);
        _refusalsOfNew.Add(created, null);
        return AskFor(_schema.Created, new Created(created), asker);
    }

    /// <summary>Why a new entity was refused whose asker waits for an answer, or null if it has landed.</summary>
    public Refusal? TakeRefusalOfNew(EntityId entity)
    {
        _refusalsOfNew.Remove(entity, out Refusal? refusal);
        return refusal;
    }

    public Request<AttachOutcome> AskToAttach(scoped in Attach attach, EntityId asker, out EntityId use)
    {
        Attach complete = Complete(attach, asker);
        use = Reserve(asker, attach.Lasts);
        complete = complete with { Use = use, Asker = asker };
        try
        {
            return AskFor(_schema.Attach, complete, asker, use);
        }
        catch
        {
            DropNew(use);
            throw;
        }
    }

    // Checks what is asked for, and fills in what follows from who asks.
    private Attach Complete(scoped in Attach attach, EntityId asker)
    {
        EntityId owner = attach.Owner;
        // What is wrong with the request is an error of whoever asks, and not of the step in which it lands.
        _schema.RuleOf(attach.Parameters).GetDuration(attach.Parameters);
        if (owner == default)
        {
            throw new ArgumentException("A rule needs an owner.", nameof(attach));
        }
        if (attach.Parameters.While is not null && _schema.FactNames is null)
        {
            throw new ArgumentException("The game has no facts, so nothing can be asked for the 'while' of a rule.", nameof(attach));
        }
        if (attach.Parameters.While is { } condition && owner == World && _schema.FactNames!.RolesIn(condition).Count > 0)
        {
            throw new ArgumentException($"The 'while' of a rule of the world reads only facts of the world, and not '{condition}'.", nameof(attach));
        }
        if (IsRule(owner))
        {
            throw new ArgumentException($"{owner} is a rule, and a rule has no rules of its own.", nameof(attach));
        }
        if (asker == default && attach.Lasts != Lasts.ByItself)
        {
            throw new ArgumentException("No rule asks for it, so it cannot end with one.", nameof(attach));
        }
        if (attach.Placing != Placing.Replace && !IsLine(attach.Parameters))
        {
            throw new ArgumentException("Its stack is no line, so it has no place in one.", nameof(attach));
        }
        return attach with
        {
            Placing = IsAction(attach.Parameters) ? Placing.AtEnd : attach.Placing,
            Source = attach.Source ?? FindSource(asker, owner),
            // A copy, since the caller may change its list before this lands.
            BoundTo = attach.BoundTo is { Count: > 0 } bound ? [.. bound] : null,
            Claims = DeclaredClaims(attach.Parameters, owner, IsOfStep(attach)),
        };
    }

    private ClaimSet DeclaredClaims(RuleParameters parameters, EntityId owner, bool isOfStep)
    {
        // One that failed on the way has left some.
        _declaredClaims.Clear();
        _schema.RuleOf(parameters).AddClaims(parameters, ActsFor(owner, isOfStep), _declaredClaims);
        ClaimSet claims = _declaredClaims.Take();
        CheckAskedClaims(claims);
        return claims;
    }

    // For whom a rule attaches something. What has life acts for itself, and an arrow or a fire for whoever made it.
    private EntityId FindSource(EntityId asker, EntityId owner)
    {
        if (asker == default)
        {
            return default;
        }
        (EntityId own, EntityId source) = (OwnerOf(asker), SourceOf(asker));
        if (own == owner || own == _world)
        {
            return source;
        }
        own = ActsForOf(asker);
        bool isActor = _schema.Life is { } life && Store.Has(own, life.State);
        return isActor || source == default ? own : source;
    }

    public void AskToRemove(EntityId entity, EntityId asker)
    {
        if (Store.Has(entity, _schema.World))
        {
            throw new ArgumentException("The world cannot be removed.", nameof(entity));
        }
        Ask(new RuleRequest(RuleRequestKind.Remove, entity, asker) { Reason = EndReason.Cancelled });
    }

    public void AskToEnd(EntityId use, EntityId asker, EndReason reason = EndReason.Cancelled, Refusal? why = null)
    {
        ThrowIfNoRule(use);
        Ask(new RuleRequest(RuleRequestKind.End, use, asker) { Reason = reason, Why = why });
    }

    // One that waits to be attached is not in the storage as a rule yet.
    private void ThrowIfNoRule(EntityId use)
    {
        if (Store.Exists(use) && !_pending.Contains(use) && !Store.Has(use, _schema.Rule))
        {
            throw new ArgumentException($"{use} is not a rule.", nameof(use));
        }
    }

    public Request<TOutcome> AskFor<TRequest, TOutcome>(
        Operation<TRequest, TOutcome> operation, scoped in TRequest request, EntityId asker, EntityId created = default, IReadOnlyList<EntityId>? parts = null)
        where TRequest : struct
        where TOutcome : struct
    {
        OperationRequests<TRequest, TOutcome> requests = RequestsOf(operation);
        requests.Describe(_asking, request);
        if (asker != default)
        {
            AskedChanges.AddRange(_asking.Changes);
            foreach ((EntityId of, StateKind kind) in _asking.Changes)
            {
                if (kind == _schema.Facts && !ReferenceEquals(operation, _schema.SetFact))
                {
                    _askedFacts.Add((of, null));
                }
            }
        }
        int slot = requests.Add(request);
        Ask(new RuleRequest(RuleRequestKind.Operation, created, asker) { Operation = requests, Slot = slot, Parts = parts });
        return new Request<TOutcome>(requests, slot);
    }

    /// <summary>Why an operation would be refused now, or null.</summary>
    public Refusal? Check<TRequest, TOutcome>(Operation<TRequest, TOutcome> operation, in TRequest request)
        where TRequest : struct
        where TOutcome : struct
    {
        BeginCheck();
        bool isWithinAnother = Questions.AreUnderWay;
        RuleQuestions.Mark before = Questions.MarkNow();
        if (!isWithinAnother)
        {
            Questions.Begin();
        }
        Participants participants = _freeParticipants.TryPop(out Participants? free) ? free : new Participants(this);
        try
        {
            return RequestsOf(operation).Check(this, participants, request);
        }
        finally
        {
            _freeParticipants.Push(participants);
            if (isWithinAnother)
            {
                Questions.Forget(before);
            }
            else
            {
                Questions.Drop();
            }
            _checks--;
        }
    }

    private OperationRequests<TRequest, TOutcome> RequestsOf<TRequest, TOutcome>(Operation<TRequest, TOutcome> operation)
        where TRequest : struct
        where TOutcome : struct
    {
        ArgumentNullException.ThrowIfNull(operation);
        return _operations.TryGetValue(operation, out OperationRequests? requests)
            ? (OperationRequests<TRequest, TOutcome>)requests
            : throw new ArgumentException($"{operation.GetType().Name} is not declared.", nameof(operation));
    }

    internal void Ask(in RuleRequest request) => _asked.Add(request with { Depth = _depth + 1 });

    // Only for a game that is asked which clip somebody plays. The checks keep a rule from taking an old value for the new one, and here no rule gets to see a value: the answer goes into the
    // hitbox alone, which is how the body stands until the changes land.
    internal bool ReadsWhatStillIs { get; set; }

    /// <exception cref="InvalidOperationException">The call that is being made has asked to change it.</exception>
    public void ThrowIfAskedToChange(EntityId entity, StateKind kind)
    {
        if (AskedChanges.Count > 0 && !ReadsWhatStillIs && AskedChanges.Contains((entity, kind)))
        {
            throw new QuestionException(
                $"The rule has asked to change '{kind}' of {entity}, which lands after this call. Read it before, or use Then.");
        }
    }

    public void EndAfterCall(Refusal? failure = null)
    {
        _endsAfterCall = true;
        _failure ??= failure;
    }

    public EntityId SourceOf(EntityId use) => Store.TryGet(use, _schema.Source, out WeakId source) ? source.Target : default;

    /// <summary>The ability that has attached a rule, or that the rule comes from which has attached it.</summary>
    [NoAllocation]
    public DefinitionId AbilityOf(EntityId use)
    {
        for (; use != default; use = AttachedBy(use))
        {
            if (Store.TryGet(use, _schema.Ability, out DefinitionId ability))
            {
                return ability;
            }
        }
        return default;
    }

    public bool IsRule(EntityId entity) => Store.Has(entity, _schema.Rule);

    private EntityId Reserve(EntityId asker, Lasts lasts)
    {
        if (lasts != Lasts.ByItself)
        {
            ThrowIfLastCall("something that ends with it");
            SleepReasons endingIt = lasts == Lasts.WhileAwake ? ~SleepReasons.None : SleepReasons.OwnerDead;
            ThrowIfTooLate(asker, "something that ends with it", endingIt);
        }
        EntityId id = Store.Create();
        _pending.Add(id);
        return id;
    }

    private void ThrowIfLastCall(string what)
    {
        if (_isLastCall)
        {
            throw new InvalidOperationException($"The rule has ended and cannot start {what}.");
        }
    }

    private void RunStepRules(StepRules rules)
    {
        foreach ((_, EntityId use) in rules.Uses)
        {
            _turns.Add(use);
        }
        foreach (EntityId use in _turns)
        {
            Call(use, default(StepCall));
            LandAll();
        }
        _turns.Clear();
    }

    // Lands what was asked for, and what is asked for in turn.
    internal void LandAll()
    {
        // A crossing, or a rule that changed its own state, may let a need hold or fail although nobody asked for anything.
        if (HasToJudge)
        {
            SettleAll();
        }
        MoveAskedToWaiting();
        while (true)
        {
            while (_waiting.TryPop(out RuleRequest request))
            {
                if (!MayLand(request))
                {
                    Drop(request);
                    continue;
                }
                _depth = request.Depth;
                _chain.RemoveRange(_depth, _chain.Count - _depth);
                _chain.Add(request.Asker);
                OnBehalfOf = request.Asker;
                using (_markLandings[(int)request.Kind].Begin())
                {
                    Land(request);
                }
                MoveAskedToWaiting();
            }
            if (!EndUnchosenSetSwitches() && !JudgeWhoGotPieces() && !AskToTellWhatGoesOn())
            {
                break;
            }
            SettleAll();
            MoveAskedToWaiting();
        }
        CutThoseWithRecords();
        // Of those whose answer was dropped.
        _refusalsOfNew.Clear();
        _chain.Clear();
        OnBehalfOf = default;
        _depth = -1;
        _chainIsStopped = false;
        if (Kept.ChecksAll && !HasToJudge)
        {
            CheckJudged();
        }
    }

    // Once a limit is passed, only what ends something or belongs to waking still lands. That cannot go on for ever.
    private bool MayLand(in RuleRequest request)
    {
        // Everything that a request led to lies above the next one that nothing led to.
        _chainIsStopped &= request.Depth > 0;
        if (request.Kind is not (RuleRequestKind.Create or RuleRequestKind.Operation))
        {
            return true;
        }
        if (_stepIsFull || _chainIsStopped)
        {
            return false;
        }
        if (request.Depth > LongestChain)
        {
            _chainIsStopped = true;
            ReportError(request.Asker, $"More than {LongestChain} requests led to each other, by {NamesInChain(request)}.");
        }
        else if (++_landed > MostRequestsPerStep)
        {
            _stepIsFull = true;
            ReportError(request.Asker, $"More than {MostRequestsPerStep} requests landed in one step, the last by {NamesInChain(request)}.");
        }
        return !_stepIsFull && !_chainIsStopped;
    }

    private string NamesInChain(in RuleRequest request) =>
        string.Join(", ", _chain.Append(request.Asker).Select(NameOf).Distinct());

    public void ReportError(EntityId asker, string message)
    {
        InvalidOperationException error = new(message);
        string name = NameOf(asker);
        RuleLog.Reported(_logger, Tick, name, message, error);
        _errors.Add(new RuleError(name, asker, error) { Parameters = GivenTo(asker) });
        if (ThrowsOnError)
        {
            throw error;
        }
    }

    /// <inheritdoc cref="RuleContext.ReportFailure"/>
    public void ReportFailure(EntityId asker, string what, EntityId about, Exception error)
    {
        string name = NameOf(asker);
        InvalidOperationException failure = new($"{what} failed for {(TryGetName(about, out DefinitionId id) ? $"'{id}'" : about)}: {error.Message}", error);
        RuleLog.Reported(_logger, Tick, name, failure.Message, failure);
        _errors.Add(new RuleError(name, asker, failure) { Parameters = GivenTo(asker) });
        if (ThrowsOnError)
        {
            ExceptionDispatchInfo.Throw(error);
        }
    }

    public void Warn(EntityId asker, string message) => RuleLog.Warned(_logger, Tick, NameOf(asker), message);

    public void Inform(EntityId asker, string message)
    {
        if (_logger.IsEnabled(LogLevel.Information))
        {
            string name = NameOf(asker);
            RuleLog.Informed(_logger, Tick, name, message);
        }
    }

    private RuleParameters? GivenTo(EntityId use) => Store.TryGet(use, _schema.Rule, out AttachedRule attached) ? attached.Parameters : null;

    private string? DeclarationNameOf(EntityId use) =>
        Store.TryGet(use, _schema.Rule, out AttachedRule attached) ? attached.Declaration.Name : null;

    private string NameOf(EntityId use) =>
        Store.TryGet(use, _schema.Rule, out AttachedRule attached) ? $"'{attached.Declaration.Name}'" : "the game";

    private void MoveAskedToWaiting()
    {
        for (int index = _asked.Count - 1; index >= 0; index--)
        {
            _waiting.Push(_asked[index]);
        }
        _asked.Clear();
    }

    private void Land(in RuleRequest request)
    {
        switch (request.Kind)
        {
            case RuleRequestKind.Create:
                LandCreate(request);
                if (request.IsShot)
                {
                    ReuseShot(request);
                }
                break;
            case RuleRequestKind.Operation:
                request.Operation!.Land(this, request);
                break;
            case RuleRequestKind.Remove when Exists(request.Entity):
                RemoveWhatever(request.Entity, request.Reason);
                break;
            case RuleRequestKind.End when Exists(request.Entity) && !Store.Has(request.Entity, _schema.Rule):
                Refuse(request, new Refusal("it is not a rule"));
                break;
            case RuleRequestKind.End when Exists(request.Entity):
                EndRule(request.Entity, request.Reason, request.Why);
                break;
            case RuleRequestKind.RemoveStarted when Exists(request.Entity) && IsStillOf(request.Entity, request.Asker):
                RemoveWhatever(request.Entity, request.Reason);
                break;
            case RuleRequestKind.LetGo when Exists(request.Entity):
                LandLetGo(request.Entity, request.Asker);
                break;
            case RuleRequestKind.TellDone when Exists(request.Entity):
                LandDone(request.Entity);
                break;
            case RuleRequestKind.Wake:
                LandWake(request);
                break;
            case RuleRequestKind.TellThatItGoesOn when IsAwake(request.Entity) && !_waking.ContainsKey(request.Entity):
                TellAwake(request.Entity, SleepReasons.OwnerAway);
                break;
            case RuleRequestKind.OverdueTimer:
                LandOverdueTimer(request);
                break;
            case RuleRequestKind.RunOut when _runningOut.Contains(request.Entity) && Exists(request.Entity):
                EndRule(request.Entity, EndReason.Finished);
                break;
            case RuleRequestKind.Release:
                LandRelease(request);
                break;
            case RuleRequestKind.CompareConditions:
                LandConditions(request.Entity);
                break;
            case RuleRequestKind.TellWalkBegan when Exists(request.Entity) && Exists(request.Asker):
                OnGround.LandWalkBegan(request);
                break;
            case RuleRequestKind.TellWalkEnded when Exists(request.Entity):
                OnGround.LandWalkEnded(request);
                break;
            case RuleRequestKind.TellFaced when Exists(request.Entity) && Exists(request.Asker):
                OnGround.LandFaced(request);
                break;
            case RuleRequestKind.TellRide:
                Platforms.LandRide(request);
                break;
        }
        SettleAll();
    }

    // Ends and tells what follows from a change, before anything else lands.
    internal void SettleAll()
    {
        do
        {
            Volumes.TellWhoLeft();
            TellGroupNews();
            EmptyThoseWhoJoined();
            TellClaimChanges();
            Settle();
            TellCutsOfItems();
        }
        while (Volumes.HasLeft || _groupNews.Count > 0);
    }

    private void LandCreate(in RuleRequest request)
    {
        foreach (StateValue state in request.States!)
        {
            if (state.Needs is { } needed && !Exists(needed))
            {
                Refuse(request, new Refusal($"{needed}, which it was to be linked to, is gone"));
                return;
            }
            if (state.Link == _schema.CarriedBy && !Store.Has(state.Needs!.Value, _schema.Place))
            {
                Refuse(request, new Refusal($"{state.Needs} has no place, so it cannot carry a volume"));
                return;
            }
        }
        if (request.Name is { } name && TryFind(name, out EntityId other))
        {
            Refuse(request, new Refusal($"{other} has the name '{name}' already"));
            return;
        }
        foreach (StateValue state in request.States!)
        {
            state.GiveTo(Store, request.Entity);
        }
        if (request.Item is { } gotten && LandAsAmount(request, gotten))
        {
            return;
        }
        ItemPlacing? placing = null;
        if (request.Item is { } item && CheckNewItemOrReport(request, item, out placing) is { } refusal)
        {
            Refuse(request, refusal);
            return;
        }
        if (request.Item is { Holder: var itsHolder } && itsHolder != default)
        {
            HoldCutsOf(itsHolder);
        }
        if (!TryAccept(request))
        {
            return;
        }
        for (int index = 0; index < placing?.Cells.Count; index++)
        {
            SetCell(placing.Cells[index].Item, placing.Cells[index].Cell);
        }
        if (request.Item is { Holder: var filled } && PourNewItem(filled, placing))
        {
            return;
        }
        _cameInStep.Add(request.Entity);
        if (request.Item is not null && _schema.ItemNeeds?.HasNeeds(View, request.Entity) == true)
        {
            Store.Set(request.Entity, _schema.Idle);
        }
        if (request.Name is { } itsName)
        {
            _named[itsName] = request.Entity;
        }
        if (IsHeldAway(request.Entity))
        {
            Store.Set(request.Entity, _schema.Away);
        }
        OnGround.UpdateIndex(request.Entity);
        NoteChangeOfHolder(request.Entity, cameOrWent: true);
        if (request.Item is not null)
        {
            _groundNews[request.Entity] = (default, IsNew: true);
            UpdateUse(request.Entity);
            if (request.Record is not null)
            {
                NoteNewPiece(request.Entity);
            }
        }
        OnGround.NoteArrival(request.Entity);
        Volumes.NoteCreated(request.Entity);
        List<EntityId> uses = RentList();
        using RentedList<(EntityId Use, Renewed Renewed)> renewed = new();
        using RentedList<(EntityId Use, RecordedRule Rule)> goOn = new();
        EntityId source = FindSource(request.Asker, request.Entity);
        bool held = _holdsCuts;
        _holdsCuts = true;
        if (!held)
        {
            _maxima.Clear();
        }
        try
        {
            for (int index = 0; index < request.Rules!.Length; index++)
            {
                RecordedRule? recorded = request.RecordedRules?[index];
                EntityId starter = recorded?.EndsWith is { } place ? FindStarter(request.Record!, place, goOn.List) : default;
                if (recorded?.EndsWith is not null && starter == default)
                {
                    continue;
                }
                Attach attach = new(request.Entity, request.Rules[index])
                {
                    Source = source,
                    Claims = request.RuleClaims![index],
                    GivenBy = request.RuleGivers?[index] ?? default,
                    Asker = starter == default ? request.Asker : starter,
                    Lasts = starter == default ? Lasts.ByItself : Lasts.WithRule,
                    Placing = Placing.AtEnd,
                    Use = Store.Create(),
                    IsOfNewEntity = true,
                };
                _pending.Add(attach.Use);
                if (!TryCheck(request, attach, out StackPlan? plan))
                {
                    ReleasePlan(plan);
                    DropNew(attach.Use);
                    continue;
                }
                Attach(attach, plan);
                EntityId renewedUse = plan?.Renewed ?? default;
                ReleasePlan(plan);
                if (renewedUse != default)
                {
                    renewed.List.Add((renewedUse, new Renewed(source)));
                }
                else
                {
                    Events.Note(request.Entity, attach.Use, default(Attached));
                    if (recorded is not null)
                    {
                        goOn.List.Add((attach.Use, recorded));
                    }
                    else
                    {
                        uses.Add(attach.Use);
                    }
                }
            }
        }
        finally
        {
            _holdsCuts = held;
            if (!held)
            {
                _maxima.Clear();
            }
        }
        foreach (EntityId use in uses)
        {
            // A stronger one of the same entity came after it.
            if (Exists(use) && Store.Has(use, _schema.Asleep))
            {
                Store.Set(use, _schema.NeverAwake);
                _switchedOff.Remove(use);
            }
            NoteSleepFromTheStart(use);
        }
        foreach ((EntityId use, RecordedRule rule) in goOn.List)
        {
            if (Exists(use))
            {
                _switchedOff.Remove(use);
                GoOn(use, rule, request.SecondsSinceRecord);
            }
        }
        // What its skills give counts, though they begin only after this.
        Judgement? outer = _judged;
        Judgement? judgement = null;
        try
        {
            if (request.RuleGivers?.Any(static giver => giver != default) == true)
            {
                judgement = BeginJudgement();
                using RentedList<Part> parts = new();
                if (!TryJudge(request.Entity, parts.List))
                {
                    _judged = outer;
                }
            }
            if (request.Record is not null)
            {
                _toCut.Add(request.Entity);
            }
            for (int index = 0; index < _schema.Amounts.Count && request.Record is null; index++)
            {
                Amount amount = _schema.Amounts[index];
                if (!Store.TryGet(request.Entity, amount.State, out double stored))
                {
                    continue;
                }
                Store.Set(request.Entity, amount.State, Math.Min(stored, MaximumOf(request.Entity, amount) ?? stored));
            }
        }
        finally
        {
            _judged = outer;
            if (judgement is not null)
            {
                _freeJudgements.Push(judgement);
            }
        }
        foreach (EntityId use in uses)
        {
            // One that slept and took over is told when it wakes.
            if (!_waking.ContainsKey(use))
            {
                Call(use, new EventCall<Attached>(default));
            }
        }
        ReturnList(uses);
        foreach ((EntityId use, _) in goOn.List)
        {
            // A rule of an item set begins asleep, and hears that it is awake once its set counts.
            if (!IsOfStep(use))
            {
                _goesOn.Add(use);
            }
        }
        foreach ((EntityId use, Renewed happened) in renewed.List)
        {
            TellRule(use, happened);
        }
        if (request.Item is { Holder: var gets } && gets != default)
        {
            TellNewItem(gets, placing);
        }
        if (Exists(request.Entity) && Store.Has(request.Entity, _schema.Volume))
        {
            Volumes.TellWorld(new VolumeCreated(request.Entity));
        }
        if (Exists(request.Entity) && Store.TryGet(request.Entity, _schema.Projectile, out ProjectileState flying) && Exists(flying.Target.Target))
        {
            TellAimed(flying.Target.Target, new ProjectileAimed(request.Entity, flying.Shooter.Target));
        }
    }

    /// <summary>Tells somebody of a projectile that is aimed at them, and those who could help them: the others of their group, and whoever has given them a rule by which
    /// another steps in.</summary>
    public void TellAimed(EntityId target, in ProjectileAimed happened)
    {
        TellWhoeverTakesPart(target, happened);
        if (!Kinds.HasAny(typeof(IReactTo<ProjectileAimedAtOther>)))
        {
            return;
        }
        List<EntityId> helpers = RentList();
        if (TryGetGroup(target, out EntityId group))
        {
            FindMembers(group, helpers);
        }
        List<(EntityId Owner, EntityId Use)> uses = Questions.Interceptors.Uses;
        for (int index = Questions.Interceptors.FindFirst(target); index < uses.Count && uses[index].Owner == target; index++)
        {
            if (View.GetSource(uses[index].Use) is var guard && !helpers.Contains(guard))
            {
                helpers.Add(guard);
            }
        }
        foreach (EntityId helper in helpers)
        {
            if (helper != target && Exists(helper))
            {
                TellOwner(helper, new EventCall<ProjectileAimedAtOther>(new(happened.Projectile, happened.Shooter, target)));
            }
        }
        ReturnList(helpers);
    }

    /// <summary>Tells a new rule that it was attached. One that has taken over already is told when it wakes.</summary>
    public void TellNewRule(EntityId use)
    {
        Events.Note(OwnerOf(use), use, default(Attached));
        if (!_waking.ContainsKey(use))
        {
            Call(use, new EventCall<Attached>(default));
        }
    }

    /// <summary>Lets the game hear that a new rule sleeps, which the rule itself is not told.</summary>
    public void NoteSleepFromTheStart(EntityId use)
    {
        if (Exists(use) && Store.Has(use, _schema.NeverAwake))
        {
            // One that has taken over already wakes once this has been told.
            Events.Note(OwnerOf(use), use, new FellAsleep(_waking.TryGetValue(use, out SleepReasons before) ? before : SleepReasonsOf(use)));
        }
    }

    // A rule of something new that cannot be attached does not keep the others from it.
    private bool TryCheck(in RuleRequest request, in Attach attach, out StackPlan? plan)
    {
        string name = _schema.RuleOf(attach.Parameters).Name;
        plan = null;
        try
        {
            if (CheckAttach(attach, out plan) is not { } refusal)
            {
                return true;
            }
            LogRefusal(request, $"the rule '{name}' of something new cannot be attached: {refusal.Reason}", isUsual: true);
        }
        catch (Exception error)
        {
            ReportFailure(name, default, error);
            if (ThrowsOnError)
            {
                throw;
            }
        }
        return false;
    }

    // Lets something new exist, unless it was to end with a rule that has ended.
    private bool TryAccept(in RuleRequest request)
    {
        if (CheckThatItCanStart(request.Asker, request.Lasts) is { } refusal)
        {
            Refuse(request, refusal);
            return false;
        }
        _pending.Remove(request.Entity);
        LinkToAsker(request.Entity, request.Asker, request.Lasts);
        return true;
    }

    private void LinkToAsker(EntityId started, EntityId asker, Lasts lasts)
    {
        if (lasts == Lasts.ByItself)
        {
            return;
        }
        Store.Link(started, _schema.EndsWith, asker);
        if (lasts == Lasts.WhileAwake)
        {
            Store.Set(started, _schema.WhileAwake);
        }
    }

    private void Refuse(in RuleRequest request, Refusal refusal)
    {
        Drop(request);
        if (request.Kind == RuleRequestKind.Create && _refusalsOfNew.ContainsKey(request.Entity))
        {
            // Whoever waits for the answer hears of it, or the log does then.
            _refusalsOfNew[request.Entity] = refusal;
            return;
        }
        LogRefusal(request, refusal.Reason);
    }

    public void ReportFailure(string rule, EntityId use, Exception error)
    {
        RuleParameters? parameters = GivenTo(use);
        RuleLog.Failed(_logger, rule, use, parameters, error);
        _errors.Add(new RuleError(rule, use, error) { Parameters = parameters });
    }

    /// <summary>Reports that a function of the game has failed whose answer the step can do without, or throws its exception on.</summary>
    internal void Report(string what, EntityId use, Exception error)
    {
        ReportFailure(what, use, error);
        if (ThrowsOnError)
        {
            ExceptionDispatchInfo.Throw(error);
        }
    }

    /// <summary>Reports an operation that failed before it changed anything.</summary>
    public void ReportFailure(in RuleRequest request, Exception error)
    {
        RuleLog.OperationFailed(_logger, request.Operation!.Name, NameOf(request.Asker), error);
        _errors.Add(new RuleError(request.Operation.Name, request.Asker, error) { Parameters = GivenTo(request.Asker) });
    }

    public void LogRefusal(in RuleRequest request, string reason, bool isUsual = false)
    {
        LogLevel level = isUsual ? LogLevel.Debug : LogLevel.Warning;
        if (_logger.IsEnabled(level))
        {
            string what = request.Operation is null ? $"{request.Kind} {request.Entity}" : $"'{request.Operation.Name}'";
            string asker = NameOf(request.Asker);
            RuleLog.Refused(_logger, level, what, asker, reason);
        }
    }

    private void AttachAlone(in Attach attach, double? strength, EntityId shares)
    {
        (EntityId use, RuleParameters parameters) = (attach.Use, attach.Parameters);
        RuleDeclaration declaration = _schema.RuleOf(parameters);
        SleepReasons reasons = ReasonsInStack(attach, strength, shares);
        if (attach.GivenBy != default)
        {
            Store.Set(use, _schema.GivenBy, attach.GivenBy);
        }
        bool isJudged = attach.GivenBy != default || parameters.While is not null;
        if (isJudged)
        {
            Store.Set(use, _schema.Idle);
        }
        SetRule(use, declaration, parameters);
        Store.Link(use, _schema.Owner, attach.Owner);
        declaration.AddState(Store, use);
        if (attach.Source is { } source && source != default)
        {
            Store.Set(use, _schema.Source, new WeakId(source));
        }
        if (attach.Ability != default)
        {
            Store.Set(use, _schema.Ability, attach.Ability);
        }
        if (attach.Asker != default)
        {
            Store.Set(use, _schema.AttachedBy, new WeakId(attach.Asker));
        }
        if (strength is { } number)
        {
            Store.Set(use, _schema.Strength, number);
        }
        LinkToStarter(attach);
        if (IsOrder(parameters) || IsAction(parameters))
        {
            Store.Set(use, _schema.Order, _nextOrder++);
        }
        Store.Set(use, _schema.Lifetime, LifetimeOf(attach));
        if (attach.IsLasting)
        {
            Store.Set(use, _schema.Lasting);
        }
        if (reasons != SleepReasons.None)
        {
            Store.Set(use, _schema.Asleep, reasons);
            Store.Set(use, _schema.NeverAwake);
        }
        // It begins when the rule is awake for the first time, unless it counts on beside a stronger one.
        bool countsOn = reasons == SleepReasons.NotStrongest && declaration.DurationCountsWhileAsleep(parameters);
        SetTimeLeft(use, declaration.GetDuration(parameters), countsOn);
        Register(use);
        if (parameters is IPlatform { Carries: true })
        {
            Store.Set(attach.Owner, _schema.Platform);
        }
        OnGround.KeepGoals(use, parameters, attach.Asker);
        if (parameters is Jump jump)
        {
            KeepWay(use, attach.Owner, jump);
        }
        if (Platforms.Rides(attach.Owner))
        {
            OnGround.TakeGoalsAlong(attach.Owner, use);
        }
        if (isJudged)
        {
            JudgeLater(attach.Owner);
        }
        NoteJoining(use);
        NoteChangeOfRule(use);
    }

    /// <summary>Attaches to somebody who has just died the rules that they have only then, such as what they drop. They land before anything that
    /// hears of the death can ask for something.</summary>
    internal void NoteDeath(EntityId actor, EntityId source)
    {
        if (_schema.FindRulesOfDeath is not { } find || ConditionOf(actor) != LifeCondition.Dead)
        {
            return;
        }
        foreach (RuleParameters rule in find(View, actor, source))
        {
            AskToAttach(new Attach(actor, rule), default, out _);
        }
    }

    public void SetRuleState(EntityId use, object state)
    {
        Store.Get(use, _schema.Rule).Declaration.SetState(Store, use, state);
        NoteChangeOfRule(use);
    }

    private void RemoveWhatever(EntityId entity, EndReason reason, EntityId with = default)
    {
        if (Store.Has(entity, _schema.Rule))
        {
            EndRule(entity, reason);
        }
        else
        {
            RemoveOwner(entity, with);
        }
    }

    // What it holds goes with it, and the rules of all of them get their last calls.
    private void RemoveOwner(EntityId owner, EntityId with)
    {
        bool isItem = IsItem(owner);
        if (isItem)
        {
            HoldCutsOf(owner);
        }
        Store.Set(owner, _schema.Ended);
        OnGround.OpenAt(owner);
        Removed removed = new(owner, TryGetName(owner, out DefinitionId name) ? name : default, with);
        long until = NextOrder;
        Events.Note(owner, rule: default, removed);
        NoteChangeOfHolder(owner, cameOrWent: true);
        OnGround.UpdateIndex(owner);
        foreach (IBodyMechanism mechanism in _mechanisms)
        {
            mechanism.NoteRemoved(owner);
        }
        if (OwnerRules.Of(owner) is { } uses)
        {
            foreach (EntityId use in uses)
            {
                if (Exists(use))
                {
                    EndRule(use, EndReason.OwnerRemoved);
                }
            }
        }
        // After its rules, which can still ask who rides.
        Platforms.NoteRemoved(owner);
        if (isItem)
        {
            UpdateUse(owner);
        }
        foreach (LinkKind kind in _schema.HoldingLinks)
        {
            List<EntityId> held = ListSources(owner, kind);
            foreach (EntityId entity in held)
            {
                if (Exists(entity))
                {
                    RemoveWhatever(entity, EndReason.OwnerRemoved, with == default ? owner : with);
                }
            }
            ReturnList(held);
        }
        LoseClaimsOn(owner);
        EndMembershipsIn(owner);
        EndBound(owner);
        // Last, so that those who watched find it as it stays.
        TellWatchers(owner, new WatchedCall<Removed>(owner, removed), until);
    }

    internal void EndRule(EntityId use, EndReason reason, Refusal? why = null)
    {
        if (Store.Get(use, _schema.Rule).Declaration.Rule is SwitchingSetRule)
        {
            NoteSetSwitch(use, reason);
        }
        long until = NextOrder;
        bool competes = Store.Has(use, _schema.Strength);
        NoteMaxima(OwnerOf(use), Store.Get(use, _schema.Rule).Declaration.Contributes || competes);
        MarkFree(use);
        Store.Set(use, _schema.Ended);
        EndMembership(use, reason);
        NoteChangeOfRule(use);
        _ending.Remove(use);
        _runningOut.Remove(use);
        _waking.Remove(use);
        _switchedOff.Remove(use);
        _switchedOn.Remove(use);
        if (competes)
        {
            // Before it lets go of its claims, so that a condition which the next one has too does not stop in between.
            SettleStrongest(OwnerOf(use));
        }
        CutToMaxima();
        PutJumperDown(use);
        ReleaseClaims(use);
        LetGoInTheAir(use);
        PassOnStarted(use);
        Ended happened = new(reason) { Why = why };
        Events.Note(OwnerOf(use), use, happened);
        // Something that never knew that it was attached has nothing to clean up.
        if (!Store.Has(use, _schema.NeverAwake))
        {
            Make(use, new EventCall<Ended>(happened), isLast: true);
        }
        // Before whoever attached it is told, so that whatever they ask for finds free what this one had started.
        List<EntityId> started = ListSources(use, _schema.EndsWith);
        foreach (EntityId entity in started)
        {
            Ask(new RuleRequest(RuleRequestKind.RemoveStarted, entity, use) { Reason = EndReason.Cancelled });
        }
        ReturnList(started);
        if (reason == EndReason.Cancelled)
        {
            AskToEndActionsOf(use);
        }
        if (Store.TryGet(use, _schema.AttachedBy, out WeakId asker))
        {
            TellAsker(asker.Target, new StartedRuleEnded(use, reason, why, HadBegun: !Store.Has(use, _schema.NeverAwake)));
        }
        OnGround.ForgetWalk(use, reason);
        Falls.NoteEnd(use);
        TellCuts();
        EndBound(use);
        if (competes)
        {
            EndStepsAfter(use, reason, why);
        }
        TellWatchers(use, new WatchedCall<Ended>(use, happened), until);
    }

    // Ends the rules that were bound to something that has ended or died, before anything else lands.
    private void EndBound(EntityId entity)
    {
        List<EntityId> bonds = ListSources(entity, _schema.BoundTo);
        foreach (EntityId bond in bonds)
        {
            Store.TryGetTarget(bond, _schema.BondOf, out EntityId use);
            if (Exists(use))
            {
                EndRule(use, EndReason.BondEnded);
            }
        }
        ReturnList(bonds);
    }

    /// <summary>Whether something that the operation happens to, or changes, does not exist.</summary>
    public bool SomethingIsGone(Participants participants)
    {
        foreach (EntityId target in participants.Targets)
        {
            if (!Exists(target))
            {
                return true;
            }
        }
        foreach ((EntityId entity, _) in participants.Changes)
        {
            if (!Exists(entity))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Ends a rule that its answer has used up, after everyone was told and before anything else lands.</summary>
    public void EndUsedUp(EntityId use) =>
        Ask(new RuleRequest(RuleRequestKind.End, use, use) { Reason = EndReason.Finished });

    private void DropAskedSince(int start)
    {
        for (int index = start; index < _asked.Count; index++)
        {
            Drop(_asked[index]);
        }
        _asked.RemoveRange(start, _asked.Count - start);
    }

    private void Drop(in RuleRequest request)
    {
        request.Operation?.Drop(request.Slot);
        // The others name something that somebody else may have asked for.
        if (request.Kind is RuleRequestKind.Create or RuleRequestKind.Operation)
        {
            DropNew(request.Entity);
            DropParts(request);
        }
    }

    /// <summary>Gives up the identifiers for parts of piles that were not needed.</summary>
    public void DropParts(in RuleRequest request)
    {
        for (int index = 0; index < request.Parts?.Count; index++)
        {
            DropNew(request.Parts[index]);
        }
    }

    /// <summary>Gives up the identifier of something new that will not exist. It is never issued again.</summary>
    public void DropNew(EntityId entity)
    {
        if (_pending.Remove(entity))
        {
            Store.Remove(entity);
        }
    }

    [NoAllocation]
    public EntityId OwnerOf(EntityId use)
    {
        Store.TryGetTarget(use, _schema.Owner, out EntityId owner);
        return owner;
    }

    // The order of identifiers is the order of attachment. The storage lists sources in no particular order.
    internal List<EntityId> ListSources(EntityId target, LinkKind kind)
    {
        List<EntityId> sources = RentList();
        foreach (EntityId source in Store.Sources(target, kind))
        {
            if (Exists(source))
            {
                sources.Add(source);
            }
        }
        sources.Sort(static (left, right) => left.Serial.CompareTo(right.Serial));
        return sources;
    }

    internal List<EntityId> RentList() => _freeLists.TryPop(out List<EntityId>? list) ? list : [];

    internal void ReturnList(List<EntityId> list)
    {
        list.Clear();
        _freeLists.Push(list);
    }
}
