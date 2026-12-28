// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation;

/// <summary>
/// A running simulation: its entities, and the rules attached to them. Nothing in it reads a clock, so the caller decides
/// when a tick passes. It is not for use by several threads at once.
/// </summary>
public sealed class World
{
    private readonly RuleSchema _schema;
    private readonly RuleRunner _runner;

    /// <param name="schema">The rules it can have.</param>
    /// <param name="ticksPerSecond">How many ticks make a second.</param>
    /// <param name="seed">What its random numbers start from.</param>
    /// <param name="logger">Gets what goes wrong in the rules.</param>
    /// <param name="navigator">Knows the ground. Without it nobody walks, and all else works. What volumes of another world have closed on it
    /// is opened.</param>
    /// <param name="avoidance">Proposes how walkers pass each other, for steps of this length. Without it they go through each other,
    /// and only around those who keep their place.</param>
    /// <param name="physics">What is solid and how bodies are found by their place. Without it everybody sees through walls.</param>
    public World(
        RuleSchema schema,
        int ticksPerSecond,
        ulong seed,
        ILogger<World>? logger = null,
        INavigator? navigator = null,
        IAvoidance? avoidance = null,
        WorldPhysics? physics = null)
        : this(schema, new WorldState(Tick: 0, ticksPerSecond, new RandomNumbers(seed).State, NextOrder: 0), logger, navigator, avoidance, physics)
    {
    }

    /// <summary>Makes a new world that begins at a time.</summary>
    internal World(RuleSchema schema, in WorldState state, ILogger<World>? logger, INavigator? navigator, IAvoidance? avoidance, WorldPhysics? physics)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(state.TicksPerSecond, "ticksPerSecond");
        EntityStore store = new(schema.States);
        _schema = schema;
        Entity = store.Create();
        store.Set(Entity, schema.World, state);
        _runner = new RuleRunner(schema, store, Entity, logger ?? NullLogger<World>.Instance, navigator, avoidance, physics);
    }

    private World(
        RuleSchema schema,
        EntityStore store,
        EntityId entity,
        ILogger<World>? logger,
        INavigator? navigator,
        IAvoidance? avoidance,
        WorldPhysics? physics)
    {
        _schema = schema;
        _runner = new RuleRunner(schema, store, entity, logger ?? NullLogger<World>.Instance, navigator, avoidance, physics);
        Entity = entity;
    }

    /// <summary>Counts and times the parts of a step, once <see cref="StepProfiler.Enabled"/>. It is off at first.</summary>
    public StepProfiler Profiler => Runner.Profiler;

    /// <summary>The entity that stands for the world itself, for rules that belong to nothing smaller.</summary>
    public EntityId Entity { get; }

    /// <summary>How many ticks have passed.</summary>
    public long Tick => Runner.Tick;

    /// <summary>A number that rises with each step, also a paused one, and with each <see cref="Land"/> and
    /// <see cref="TryRequest"/>, so that there may be something new to show. It begins anew with each object.</summary>
    public long Revision => Runner.Revision;

    /// <summary>How many ticks make a second of the world. It never changes for a world.</summary>
    public int TicksPerSecond => _runner.TicksPerSecond;

    /// <summary>Whether a step or a landing has thrown. The world takes no more after that: its state may contradict itself, so each request and each step throws
    /// <see cref="InvalidOperationException"/>. It can still be read, and whoever listens to it can stop.</summary>
    public bool HasFaulted
    {
        get
        {
            BeforeUse?.Invoke();
            return field;
        }
        private set;
    }

    /// <summary>Called each time that somebody reads the world, asks it for something or steps it, before that happens. A host that lets a step run beside its frames waits here until the
    /// step has ended. It is called within a step too, for whoever has the world and not only its view, and has to let that pass at once. It is null at first.</summary>
    public Action? BeforeUse { get; set; }

    /// <summary>In a debug build of ORE, called when somebody reads from a <see cref="WorldView"/>, by whichever way they came to it. A host that lets a step run beside its frames finds here who
    /// has kept a view and reads it meanwhile. Only the reads that nearly every question begins with are told. It is null at first, and a release build never calls it.</summary>
    public Action? BeforeViewRead
    {
        get => _runner.View.BeforeRead;
        set => _runner.View.BeforeRead = value;
    }

    // For what only reads. Whatever asks for something is announced by ThrowIfRunning.
    private RuleRunner Runner
    {
        get
        {
            BeforeUse?.Invoke();
            return _runner;
        }
    }

    internal EntityStore Store => Runner.Store;

    internal RuleSchema Schema => _schema;

    internal WorldState State => Runner.State;

    /// <summary>Lays what lasted of another world over this new one, before anything else is asked for.</summary>
    internal void GoOnFrom(EntityRecord record) => Runner.GoOnFrom(record);

    /// <summary>Writes a warning to the log of the world, with the tick, for a mechanism that is no rule. A rule has <see cref="RuleContext.Warn"/>.</summary>
    public void Warn(string message) => Runner.Warn(Entity, message);

    /// <summary>Reports that a function of the game has failed whose answer a mechanism that is no rule can do without. A rule has
    /// <see cref="RuleContext.ReportFailure"/>. With <see cref="ThrowsOnRuleError"/> it throws the exception on.</summary>
    /// <param name="what">What was asked, as the beginning of a sentence that goes on with "failed for".</param>
    /// <param name="about">Whom it was about.</param>
    /// <param name="error">What the function threw.</param>
    public void ReportFailure(string what, EntityId about, Exception error) => Runner.ReportFailure(Entity, what, about, error);

    internal bool IsGone(EntityId entity) => Runner.IsGone(entity);

    /// <summary>Changes the state of a rule without a request. Only <see cref="Regions.WorldRegions"/> may do that, to give a spawner back what it has made as
    /// the removal lands: no rule runs then that could have read the state before, and the spawner cannot be asked, since it may sleep. Everything else changes the
    /// world with a request that is checked.</summary>
    internal void SetRuleState(EntityId rule, object state) => Runner.SetRuleState(rule, state);

    /// <summary>Whether a rule that fails stops the step with its exception, for tests. The world cannot be used after
    /// that. Otherwise the step goes on, and the failure is in <see cref="Errors"/> and in the log.</summary>
    public bool ThrowsOnRuleError
    {
        get => Runner.ThrowsOnError;
        set => Runner.ThrowsOnError = value;
    }

    /// <summary>Whether every refusal gets all its values, also one that nobody reads, for tests that compare both ways.</summary>
    public bool AlwaysSaysWhy
    {
        get => Runner.AlwaysSaysWhy;
        set => Runner.AlwaysSaysWhy = value;
    }

    /// <summary>Whether values that are kept are also worked out anew at each question, and which parts of everybody count after each landing, which throws if one differs. For tests.</summary>
    internal bool ChecksKeptValues
    {
        get => Runner.Kept.ChecksAll;
        set => Runner.Kept.ChecksAll = value;
    }

    /// <summary>How many requests may lead to each other, such as a blow to a blow in return. Past it, the rest
    /// of what the first of them led to is dropped, except what ends or is removed, and an error is reported.</summary>
    public int LongestChain
    {
        get => Runner.LongestChain;
        set => Runner.LongestChain = value;
    }

    /// <summary>How many requests may land in one step. Past it, all that waits or is asked for until the step ends is dropped,
    /// except what ends or is removed, and an error is reported.</summary>
    public int MostRequestsPerStep
    {
        get => Runner.MostRequestsPerStep;
        set => Runner.MostRequestsPerStep = value;
    }

    /// <summary>Reads the state.</summary>
    public WorldView View => Runner.View;

    internal ISpatialIndexProvider? SpatialIndexes => Runner.SpatialIndexes;

    /// <summary>Tells the game what happened, when the game asks for it.</summary>
    public WorldEvents Events => Runner.Events;

    /// <summary>What <see cref="Load"/> has left out of a save because the content no longer has it: facts that are gone, or whose type
    /// has changed, which have their defaults now, and what <see cref="RuleSchemaBuilder.AddLoadCheck"/> adds, such as quests that are gone.
    /// </summary>
    public IReadOnlyList<ContentProblem> LoadProblems { get; private init; } = [];

    /// <summary>The rules that failed since the last step began.</summary>
    public IReadOnlyList<RuleError> Errors => Runner.Errors;

    /// <summary>The bodies that the last step has changed, in no particular order, for the host to draw. A body is here once more when it
    /// has come to rest. After <see cref="Load"/> all are here. A host that takes several steps before it draws has to read this
    /// after each, or it misses that a body was put somewhere.</summary>
    public IReadOnlyList<BodyChange> BodyChanges => Runner.BodyChanges;

    /// <summary>The items that have come to the ground, lie elsewhere on it or have left it in the last step, however that came about, in no
    /// particular order. One that goes away with its region, sleeps or comes back lies where it lay, and is not here. After
    /// <see cref="Load"/> it is empty, and <see cref="WorldView.FindItemsNear"/> finds what lies there. It has to be read as
    /// <see cref="BodyChanges"/> is.</summary>
    public IReadOnlyList<GroundChange> GroundChanges => Runner.GroundChanges;

    /// <summary>The projectiles that have flown in the last step, are new or are gone, in no particular order, for the host to draw. After
    /// a paused step only those are here that are new, were put somewhere or are gone, and after <see cref="Load"/> all. It has to be read
    /// as <see cref="BodyChanges"/> is.</summary>
    public IReadOnlyList<ProjectileChange> ProjectileChanges => Runner.Projectiles.ProjectileChanges;

    /// <summary>Reads a world that <see cref="StateSnapshot.Write"/> wrote.</summary>
    /// <param name="schema">The rules it can have.</param>
    /// <param name="json">The save.</param>
    /// <param name="content">The definitions that the parameters of rules refer to. It can be left out when none does, and with a schema
    /// from <see cref="Setup.GameSetup"/>, which knows them.</param>
    /// <param name="logger">Gets what goes wrong in the rules.</param>
    /// <param name="navigator">Knows the ground, as it was when the world was saved. Without it every walk ends.</param>
    /// <param name="avoidance">As for a new world.</param>
    /// <param name="physics">As for a new world. The places of bodies are indexed again.</param>
    /// <remarks>What the world does without is in <see cref="LoadProblems"/>.</remarks>
    /// <exception cref="InvalidDataException">The save contradicts itself, or has a rule, a version or a reference that
    /// the game does not have, or a reference while there is no content. Or somebody lacks an amount of their definition, or has a rule that
    /// their skill or modifier no longer gives in that form.</exception>
    public static World Load(
        RuleSchema schema,
        ReadOnlySpan<byte> json,
        ContentCatalog? content = null,
        ILogger<World>? logger = null,
        INavigator? navigator = null,
        IAvoidance? avoidance = null,
        WorldPhysics? physics = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        EntityStore store = EntityStore.Load(schema.States, json);
        // What ended before the save was only there to be read. The saved world frees its slots as its next step begins.
        store.HoldSlots();
        foreach (EntityId ended in store.With(schema.Ended))
        {
            store.Remove(ended);
        }
        EntityId entity = SavedWorld.Check(schema, store, content ?? schema.Content);
        LoadedState loaded = new(schema, store, entity);
        List<ContentProblem> problems = [.. SavedWorld.TakeLostFacts(schema, store), .. schema.LoadChecks.SelectMany(check => check(loaded))];
        loaded.ThrowIfRefused();
        World world = new(schema, store, entity, logger, navigator, avoidance, physics) { LoadProblems = problems };
        List<EntityId> takenOff = [];
        problems.AddRange(world._runner.TakeOffWhatHasNoSlot(takenOff).Select(static name => new ContentProblem
        {
            Path = "save",
            Code = ContentErrors.UnknownDefinition,
            Message = $"The slot '{name}' is gone for somebody, so what they wore there is carried, or lies beside them.",
        }));
        world._runner.RegisterNames();
        foreach (EntityId use in store.With(schema.Rule))
        {
            world._runner.Register(use, isLoaded: true);
        }
        foreach (EntityId claim in store.With(schema.ClaimOf))
        {
            world._runner.RegisterClaim(claim);
        }
        foreach (EntityId body in store.With(schema.Place))
        {
            world._runner.OnGround.RegisterBody(body);
        }
        foreach (EntityId volume in store.With(schema.Volume))
        {
            world._runner.OnGround.UpdateIndex(volume);
        }
        foreach (EntityId item in store.With(schema.Slots))
        {
            world._runner.RegisterItem(item);
        }
        world._runner.LoadMechanisms();
        world._runner.MakeRoomFor(takenOff);
        world._runner.JudgeEverybodyLater();
        world._runner.OnGround.CompareBlocking();
        world._runner.OnGround.MakeDecks();
        world._runner.OnGround.TakeGroundAsSeen();
        world._runner.ListBodyChanges(timePassed: false);
        world._runner.LookAtGround();
        world._runner.Projectiles.ListProjectileChanges();
        return world;
    }

    /// <summary>Whether an entity is there: it was created, and has not been removed or ended. One that was asked for does
    /// not exist until it has landed, and one that was refused never does. One whose removal was asked for exists until that
    /// has landed.</summary>
    public bool Exists(EntityId entity) => Runner.Exists(entity);

    /// <summary>Lets one tick pass. First goes what ended before, which can no longer be read. Then what was asked for lands,
    /// in that order, and then the rules have their turns.</summary>
    public void Step() => Run(static runner => runner.Step());

    /// <summary>Takes a step in which no time passes, for a game that is paused or sets up a level. What was asked for lands
    /// with all that it causes, but the tick stays the same, no timer falls due and no rule has its turn.</summary>
    public void StepPaused() => Run(static runner => runner.StepPaused());

    /// <summary>Lands at once what was asked for, with all that follows from it. This is no step: no time passes, no rule has its
    /// turn, what has ended can still be read and <see cref="Errors"/> stay. The limits count for each call by itself. Bodies that
    /// were put somewhere are in <see cref="BodyChanges"/> after the next step.</summary>
    public void Land() => Run(static runner => runner.Land());

    /// <summary>Lands what was asked for and calls the handlers of <see cref="Events"/>, again and again until nothing waits, since a handler may ask for more. No time passes, as
    /// with <see cref="Land"/>. Call it before a save.</summary>
    /// <returns>Whether nothing waits any more. It gives up after <see cref="LongestChain"/> rounds, and in a handler, whose own event waits.</returns>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step.</exception>
    public bool TrySettle()
    {
        for (int round = 0; round < LongestChain && !IsSettled; round++)
        {
            Land();
            Events.Deliver();
        }
        return IsSettled;
    }

    /// <summary>Whether everything that was asked for has landed and everything that happened was told.</summary>
    internal bool IsSettled => !Runner.HasWaiting && !Events.HasWaiting;

    /// <summary>Asks for a new entity with its rules, which lands in the next step. The identifier can be used in what is
    /// asked for next.</summary>
    /// <exception cref="ArgumentException">No rule has one of the parameters, or its place is not finite or without a body.</exception>
    public EntityId Create(NewEntity entity)
    {
        ThrowIfRunning();
        return _runner.AskToCreate(entity, default, Lasts.ByItself);
    }

    /// <summary>Asks for a rule to be attached in the next step. It is refused, which the log tells, if the owner is gone by
    /// then.</summary>
    /// <exception cref="ArgumentException">No rule has such parameters, or the owner is a rule or the default.</exception>
    public EntityId Attach(EntityId owner, RuleParameters parameters) => Attach(new Attach(owner, parameters));

    /// <inheritdoc cref="Attach(EntityId, RuleParameters)" path="/summary"/>
    /// <exception cref="ArgumentException">No rule has such parameters, the owner is a rule or the default, the duration is not a
    /// number, or it is to end with a rule, although none asks.</exception>
    public EntityId Attach(in Attach attach)
    {
        ThrowIfRunning();
        _runner.AskToAttach(attach, default, out EntityId use);
        return use;
    }

    /// <summary>Attaches a rule and lands it at once, as <see cref="Land"/> does, after what waits already.</summary>
    /// <param name="attach">What is asked for.</param>
    /// <param name="rule">The rule, which is the present one if that was renewed, or the default.</param>
    /// <param name="refusal">Why it was refused, or null.</param>
    /// <returns>Whether it was attached.</returns>
    /// <exception cref="ArgumentException">As for <see cref="Attach(in Attach)"/>.</exception>
    public bool TryAttach(in Attach attach, out EntityId rule, [NotNullWhen(false)] out Refusal? refusal)
    {
        ThrowIfRunning();
        RequestAnswer<AttachOutcome> answer = new();
        _runner.AskToAttach(attach, default, out _).AnswerTo(answer);
        Land();
        (rule, refusal) = (answer.Outcome.Use, answer.Refusal);
        return refusal is null;
    }

    /// <summary>Adds or takes away ground between steps, such as a region's ground on the navigator. Walks see it in the next step, and those
    /// that got only as near as the ground allowed try again.</summary>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step, or the new ground has a terrain that <see cref="MovementOptions.Terrains"/> lacks.</exception>
    public void ChangeGround(Action change)
    {
        ArgumentNullException.ThrowIfNull(change);
        ThrowIfRunning();
        change();
        _runner.OnGround.NoteGroundChanges();
        _runner.OnGround.MakeDecks();
    }

    /// <summary>Asks for something to leave the active world in the next step, as <see cref="LeaveWorld"/> says.</summary>
    /// <param name="entity">Who leaves.</param>
    /// <param name="staysInVolumes">As <see cref="LeaveWorld.StaysInVolumes"/>.</param>
    /// <param name="keepsBonds">As <see cref="LeaveWorld.KeepsBonds"/>.</param>
    public void Leave(EntityId entity, bool staysInVolumes = false, bool keepsBonds = false)
    {
        ThrowIfRunning();
        _runner.AskToLeave(new LeaveWorld(entity) { StaysInVolumes = staysInVolumes, KeepsBonds = keepsBonds }, default);
        if (!staysInVolumes)
        {
            _runner.AskedToLeaveOrReturn.Add(entity);
        }
    }

    /// <summary>Asks for something to return to the active world in the next step, as <see cref="ReturnToWorld"/> says.</summary>
    /// <param name="entity">Who returns.</param>
    /// <param name="within">As <see cref="ReturnToWorld.Within"/>.</param>
    public void Return(EntityId entity, float? within = null)
    {
        ThrowIfRunning();
        _runner.AskToReturn(entity, within, default);
        _runner.AskedToLeaveOrReturn.Add(entity);
    }

    /// <summary>Whether something was asked since the last step to leave, to return, to be somewhere else, or to give or take an item, for whoever would otherwise
    /// remove it in the same step. To sleep where it is does not count.</summary>
    public bool IsAskedToMove(EntityId entity) => Runner.AskedToMove.Contains(entity) || IsAskedToLeaveOrReturn(entity);

    /// <summary>Whether something was asked since the last step to leave or to return, for whoever would otherwise wake it against that. To sleep where it is does
    /// not count.</summary>
    public bool IsAskedToLeaveOrReturn(EntityId entity) => Runner.AskedToLeaveOrReturn.Contains(entity);

    /// <summary>Asks for bodies to stand somewhere else in the next step, as <see cref="Movement.PutBodies"/> says.</summary>
    /// <exception cref="ArgumentException">There is none.</exception>
    /// <param name="placements">The bodies, each once.</param>
    /// <param name="within">As <see cref="PutBodies.Within"/>.</param>
    public void PutBodies(IReadOnlyList<BodyPlacement> placements, float? within = null)
    {
        ThrowIfRunning();
        _runner.OnGround.AskToPut(placements, within, default);
        for (int index = 0; index < placements.Count; index++)
        {
            _runner.AskedToMove.Add(placements[index].Body);
        }
    }

    /// <summary>Asks for a volume to change in the next step, as <see cref="Volumes.ChangeVolume"/> says.</summary>
    public void ChangeVolume(in ChangeVolume request)
    {
        ThrowIfRunning();
        _runner.Volumes.AskToChangeVolume(request, default);
    }

    /// <summary>Asks for a platform to move in the next step with all that rides on it, as <see cref="Movement.MovePlatform"/> says.</summary>
    public void MovePlatform(in MovePlatform request)
    {
        ThrowIfRunning();
        _runner.AskFor(_schema.MovePlatform, request, default);
    }

    /// <summary>Asks for a projectile to fly another way from the next step on, as <see cref="Projectiles.ChangeProjectile"/> says.
    /// </summary>
    public void ChangeProjectile(in ChangeProjectile request)
    {
        ThrowIfRunning();
        _runner.Projectiles.AskToChangeProjectile(request, default);
    }

    /// <summary>Asks for items to move in the next step, as <see cref="Items.MoveItems"/> says.</summary>
    public void MoveItems(in MoveItems request)
    {
        ThrowIfRunning();
        _runner.AskToMoveItems(request, default);
        for (int index = 0; index < request.Moves.Count; index++)
        {
            ItemMove move = request.Moves[index];
            _runner.AskedToMove.Add(move.Item);
            _runner.AskedToMove.Add(move.From);
            _runner.AskedToMove.Add(move.To);
        }
    }

    /// <summary>Moves items at once, after what waits already.</summary>
    /// <returns>Why they did not move, or null.</returns>
    internal Refusal? MoveItemsNow(in MoveItems request)
    {
        ThrowIfRunning();
        RequestAnswer<ItemsMoved> answer = new();
        _runner.AskToMoveItems(request, default).AnswerTo(answer);
        Land();
        return answer.Refusal;
    }

    /// <summary>Asks for an item to be filled again in the next step, as <see cref="Items.ChargeItem"/> says.</summary>
    public void ChargeItem(in ChargeItem request)
    {
        ThrowIfRunning();
        _runner.AskToChargeItem(request, default);
    }

    /// <summary>Asks for one item to be poured into another in the next step, as <see cref="Items.PourItem"/> says.</summary>
    public void PourItem(in PourItem request)
    {
        ThrowIfRunning();
        _runner.AskToPourItem(request, default);
    }

    /// <summary>Asks for somebody to use another set of weapons in the next step. With <see cref="ItemOptions.SwitchSeconds"/> it takes that
    /// long, as the action <see cref="SwitchingSet"/>.</summary>
    public void ChooseSet(ChooseSet request)
    {
        ThrowIfRunning();
        float seconds = _runner.GetSwitchSeconds(request.Wearer);
        if (seconds > 0)
        {
            _runner.AskToAttach(new Attach(request.Wearer, new SwitchingSet(request.Number, seconds)), default, out _);
        }
        else
        {
            _runner.AskToChooseSet(request, default);
        }
    }

    /// <summary>Asks for a member to lead a group in the next step, as <see cref="Groups.SetLeader"/> says.</summary>
    public void SetLeader(in SetLeader request)
    {
        ThrowIfRunning();
        _runner.AskToSetLeader(request, default);
    }

    /// <summary>Asks for an amount of somebody to rise or fall in the next step, as <see cref="Rules.ChangeAmount"/> says.</summary>
    public void ChangeAmount(in ChangeAmount request)
    {
        ThrowIfRunning();
        _runner.AskToChangeAmount(request, default);
    }

    /// <summary>Asks for another value of a fact in the next step.</summary>
    /// <exception cref="ArgumentException">It was not declared with <see cref="RuleSchemaBuilder.AddFacts"/>, or it is a fact of an actor
    /// and asked of nobody, or the reverse.</exception>
    public void SetFact(in SetFact request)
    {
        ThrowIfRunning();
        _runner.AskToSetFact(request, default);
    }

    /// <summary>Asks for a name for an entity without one in the next step, as <see cref="Rules.GiveName"/> says.</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    public void GiveName(in GiveName request)
    {
        ThrowIfRunning();
        _runner.AskToGiveName(request, default);
    }

    /// <summary>Asks for an entity to be removed with its rules in the next step. One that is gone counts as removed.
    /// </summary>
    /// <exception cref="ArgumentException">It is the world.</exception>
    public void Remove(EntityId entity)
    {
        ThrowIfRunning();
        _runner.AskToRemove(entity, default);
    }

    /// <summary>Asks for a use of a rule to end in the next step. One that has ended counts as ended.</summary>
    /// <param name="rule">The use of the rule.</param>
    /// <param name="reason">Cancelled, or finished or failed for a rule whose course the game decides itself.</param>
    /// <param name="why">Why it failed, for one that did.</param>
    /// <exception cref="ArgumentException">It is not a rule, the reason is another one, or only one of failed and why is given.
    /// </exception>
    public void End(EntityId rule, EndReason reason = EndReason.Cancelled, Refusal? why = null)
    {
        ThrowIfRunning();
        if (reason is not (EndReason.Cancelled or EndReason.Finished or EndReason.Failed) || reason == EndReason.Failed != why is not null)
        {
            throw new ArgumentException($"The game cannot end a rule as {reason} since '{why?.Reason}'.", nameof(reason));
        }
        _runner.AskToEnd(rule, default, reason, why);
    }

    /// <summary>Asks for an operation in the next step. The log tells when it is refused.</summary>
    /// <exception cref="ArgumentException">The operation is not declared, or the request names nothing that it could happen
    /// to.</exception>
    public void Request<TRequest, TOutcome>(Operation<TRequest, TOutcome> operation, in TRequest request)
        where TRequest : struct
        where TOutcome : struct
    {
        ThrowIfRunning();
        _runner.AskFor(operation, request, default);
    }

    /// <summary>Asks for an operation and lands it at once, as <see cref="Land"/> does, after what waits already.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="request">What is asked for.</param>
    /// <param name="outcome">What came of it, or the default.</param>
    /// <param name="refusal">Why it did not happen, or null.</param>
    /// <returns>Whether it happened.</returns>
    /// <exception cref="ArgumentException">As for <see cref="Request"/>.</exception>
    public bool TryRequest<TRequest, TOutcome>(
        Operation<TRequest, TOutcome> operation, in TRequest request, out TOutcome outcome, [NotNullWhen(false)] out Refusal? refusal)
        where TRequest : struct
        where TOutcome : struct
    {
        ThrowIfRunning();
        RequestAnswer<TOutcome> answer = new();
        _runner.AskFor(operation, request, default).AnswerTo(answer);
        Land();
        (outcome, refusal) = (answer.Outcome, answer.Refusal);
        return refusal is null;
    }

    /// <summary>Why an operation would be refused now, or null, such as to show a button as disabled.</summary>
    /// <exception cref="ArgumentException">As for <see cref="Request"/>.</exception>
    public Refusal? Check<TRequest, TOutcome>(Operation<TRequest, TOutcome> operation, in TRequest request)
        where TRequest : struct
        where TOutcome : struct
    {
        ThrowIfRunning();
        return _runner.Check(operation, request);
    }

    /// <inheritdoc cref="WorldView.Check(in Attach)"/>
    public Refusal? Check(in Attach attach)
    {
        ThrowIfRunning();
        return _runner.CheckOnly(attach);
    }

    /// <inheritdoc cref="WorldView.Check(Items.ChooseSet)"/>
    public Refusal? Check(ChooseSet request)
    {
        ThrowIfRunning();
        return _runner.CheckChoosingSet(request);
    }

    /// <inheritdoc cref="WorldView.Check(in Items.MoveItems)"/>
    public Refusal? Check(in MoveItems request)
    {
        ThrowIfRunning();
        return _runner.CheckMoveItems(request);
    }

    /// <inheritdoc cref="WorldView.Check(in Items.PourItem)"/>
    public Refusal? Check(in PourItem request)
    {
        ThrowIfRunning();
        return _runner.CheckPourItem(request);
    }

    /// <inheritdoc cref="WorldView.Check(in Items.ChargeItem)"/>
    public Refusal? Check(in ChargeItem request)
    {
        ThrowIfRunning();
        return _runner.CheckChargeItem(request);
    }

    /// <summary>A snapshot for <see cref="CopyTo"/>, which can be used for many saves.</summary>
    public StateSnapshot CreateSnapshot() => new(_schema.States);

    /// <summary>Copies the world between two steps, so that another thread can write the save.</summary>
    /// <exception cref="InvalidOperationException">Something that was asked for waits for the next step.</exception>
    public void CopyTo(StateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ThrowIfAnythingWaits();
        _runner.CutMechanisms();
        Store.Set(Entity, _schema.World, _runner.State);
        _runner.OnGround.NoteGroundChanges();
        Store.CopyTo(snapshot);
    }

    /// <exception cref="InvalidOperationException">The world is in the middle of a step, or something that was asked for waits for the next one.</exception>
    internal void ThrowIfAnythingWaits()
    {
        ThrowIfRunning();
        if (_runner.HasWaiting)
        {
            throw new InvalidOperationException(
                "Something that was asked for has not landed, and the save would lack it. Take a step first, paused or not.");
        }
    }

    private void Run(Action<RuleRunner> work)
    {
        ThrowIfRunning();
        _runner.IsRunning = true;
        try
        {
            work(_runner);
            _runner.OnGround.NoteGroundChanges();
        }
        catch
        {
            HasFaulted = true;
            throw;
        }
        _runner.IsRunning = false;
    }

    private void ThrowIfRunning()
    {
        BeforeUse?.Invoke();
        _runner.ThrowIfRunning();
    }
}
