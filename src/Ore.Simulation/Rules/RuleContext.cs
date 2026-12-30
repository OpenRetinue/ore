// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>
/// One use of a rule, during one call. What it asks for lands after the call, one thing at a time. Its own state and
/// timers change at once.
/// </summary>
public readonly ref struct RuleContext
{
    private readonly RuleRunner _runner;
    private readonly AttachedRule _attached;

    internal RuleContext(RuleRunner runner, EntityId id, EntityId owner, AttachedRule attached)
    {
        _runner = runner;
        _attached = attached;
        Id = id;
        Owner = owner;
    }

    /// <summary>This use of the rule.</summary>
    public EntityId Id { get; }

    /// <summary>What the rule is attached to.</summary>
    public EntityId Owner { get; }

    /// <summary>Whom the rule acts for. This is whoever wears the owner, if that is an item in use or the rule is of its item set, and otherwise the owner itself.
    /// </summary>
    public EntityId Wearer => _runner.ActsForOf(Id);

    /// <summary>Who attached this use of the rule. They may be gone, and it is the default for nobody.</summary>
    public EntityId Source => _runner.SourceOf(Id);

    /// <summary>The number of the step. To keep a time, use a timer or a duration and not a tick in state, since those stand still
    /// while the rule sleeps.</summary>
    public long Tick => _runner.Tick;

    /// <summary>The random numbers of the simulation, which a save keeps.</summary>
    public RandomNumbers Random => _runner.Random;

    /// <summary>Reads the state of the world.</summary>
    public WorldView World => _runner.View;

    /// <summary>How many requests may still lead to each other from this call on, before <see cref="Simulation.World.LongestChain"/> stops them. A rule
    /// that goes on by itself through many steps can wait for the next tick when this gets low.</summary>
    public int RequestsLeft => _runner.RequestsLeft;

    internal RuleParameters Parameters => _attached.Parameters;

    /// <inheritdoc cref="World.Exists"/>
    public bool Exists(EntityId entity) => _runner.Exists(entity);

    /// <summary>Starts a timer, or starts it again if it is running. It is due on the next tick at the earliest.</summary>
    /// <param name="timer">One of the timers of this rule.</param>
    /// <param name="seconds">The time until it is due, and between two times when it repeats.</param>
    /// <param name="repeat">Whether it goes on until it is stopped. It then counts from now, so that rounding to ticks
    /// does not add up.</param>
    /// <param name="countsWhileAsleep">Whether it counts on while the rule sleeps. If it falls due then, it is told once when the
    /// rule wakes, with how often. Otherwise it stands still.</param>
    /// <exception cref="ArgumentOutOfRangeException">The time is negative, or shorter than a tick when it repeats.
    /// </exception>
    /// <exception cref="InvalidOperationException">The rule does not react to such a timer, this is its last call, or it sleeps or
    /// will do so after this event, and the timer would stand still.</exception>
    public void StartTimer<TTimer>(TTimer timer, float seconds, bool repeat = false, bool countsWhileAsleep = false)
        where TTimer : struct, Enum =>
        _runner.StartTimer(Id, _attached.Declaration.NameOf(timer), seconds, repeat, countsWhileAsleep);

    /// <summary>Stops a timer, and returns false when it was not running.</summary>
    /// <exception cref="InvalidOperationException">The rule does not react to such a timer.</exception>
    public bool StopTimer<TTimer>(TTimer timer)
        where TTimer : struct, Enum =>
        _runner.StopTimer(Id, _attached.Declaration.NameOf(timer));

    /// <summary>Whether this use may do work of a kind now, or has to wait since many others want to do the same in this step. Then it asks again in the next step, from
    /// <see cref="IRunEachStep"/> or a timer, and keeps its place: whoever has waited longest goes first, then whoever was created first. <see cref="TurnOptions"/> says how
    /// many go and how long anybody waits. Whoever does not ask in a step loses their place.</summary>
    /// <param name="kind">What <see cref="RuleSchemaBuilder.AddTurns"/> has given.</param>
    public bool TryTakeTurn(TurnKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return _runner.TryTakeTurn(Id, kind);
    }

    /// <summary>Sets the seconds after which this use ends as finished, in place of what is left of its duration. With 0 or less it
    /// ends on the next tick, and with infinity it is endless.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not a number.</exception>
    /// <exception cref="InvalidOperationException">This is the last call of the rule.</exception>
    public void SetTimeLeft(float seconds) => _runner.SetTimeLeft(Id, seconds);

    /// <summary>Asks for a new entity. Its identifier can be used in what is asked for next, but the entity does not exist
    /// until it has landed. If that is refused, nothing else ever gets the identifier.</summary>
    /// <param name="entity">What to create.</param>
    /// <param name="lasts">Whether it is removed when this use of the rule ends.</param>
    /// <exception cref="ArgumentException">No rule has one of the parameters, or its place is not finite or without a body.</exception>
    /// <exception cref="InvalidOperationException">It is to end with the rule, and this is the last call.</exception>
    public EntityId Create(NewEntity entity, Lasts lasts) => _runner.AskToCreate(entity, Id, lasts);

    /// <summary>Asks for a new entity as <see cref="Create(NewEntity, Lasts)"/> does, and answers whether it has landed or why it was refused, such as an item for which there is no
    /// room. The answer comes after all that the new entity led to.</summary>
    /// <param name="entity">What to create.</param>
    /// <param name="lasts">Whether it is removed when this use of the rule ends.</param>
    /// <param name="created">The identifier that it will have.</param>
    /// <inheritdoc cref="Create(NewEntity, Lasts)" path="/exception"/>
    public Request<Created> Create(NewEntity entity, Lasts lasts, out EntityId created) => _runner.AskToCreate(entity, Id, lasts, out created);

    /// <summary>Asks for nothing but the answer of <see cref="Create(NewEntity, Lasts, out EntityId)"/> once more. It is for a command that tries something else after a refusal: its
    /// giver goes on only with a request that they follow, and which one that is shows with the first answer.</summary>
    /// <param name="created">The answer.</param>
    public Request<Created> AnswerAgain(in Created created) => _runner.AskFor(_runner.Schema.Created, created, Id);

    /// <summary>Asks for a rule to be attached, and gives its identifier as <see cref="Create(NewEntity, Lasts)"/> does.</summary>
    /// <param name="owner">What to attach it to.</param>
    /// <param name="parameters">The parameters, whose type names the rule.</param>
    /// <param name="lasts">Whether it ends when this use of the rule ends.</param>
    /// <inheritdoc cref="Attach(in Rules.Attach, out EntityId)" path="/exception"/>
    public EntityId Attach(EntityId owner, RuleParameters parameters, Lasts lasts)
    {
        Attach(new Attach(owner, parameters) { Lasts = lasts }, out EntityId use);
        return use;
    }

    /// <summary>Asks for a rule to be attached.</summary>
    /// <param name="attach">What to attach, and how.</param>
    /// <param name="use">The identifier that it will have, as <see cref="Create(NewEntity, Lasts)"/> gives one.</param>
    /// <exception cref="ArgumentException">No rule has such parameters, the owner is a rule, or the duration is not a number.
    /// </exception>
    /// <exception cref="InvalidOperationException">It is to end with the rule, and this is the last call.</exception>
    public Request<AttachOutcome> Attach(scoped in Attach attach, out EntityId use) => _runner.AskToAttach(attach, Id, out use);

    /// <summary>Asks for something to leave the active world, as <see cref="LeaveWorld"/> says.</summary>
    /// <param name="entity">Who leaves.</param>
    /// <param name="staysInVolumes">As <see cref="LeaveWorld.StaysInVolumes"/>.</param>
    /// <param name="keepsBonds">As <see cref="LeaveWorld.KeepsBonds"/>.</param>
    public Request<Left> Leave(EntityId entity, bool staysInVolumes = false, bool keepsBonds = false) =>
        _runner.AskToLeave(new LeaveWorld(entity) { StaysInVolumes = staysInVolumes, KeepsBonds = keepsBonds }, Id);

    /// <summary>Asks for something to return to the active world, as <see cref="ReturnToWorld"/> says.</summary>
    /// <param name="entity">Who returns.</param>
    /// <param name="within">As <see cref="ReturnToWorld.Within"/>.</param>
    public Request<Returned> Return(EntityId entity, float? within = null) => _runner.AskToReturn(entity, within, Id);

    /// <summary>Asks for a volume to change, as <see cref="Volumes.ChangeVolume"/> says.</summary>
    public Request<VolumeChanged> ChangeVolume(in ChangeVolume request) => _runner.Volumes.AskToChangeVolume(request, Id);

    /// <summary>Asks for a platform to move with all that rides on it, as <see cref="Movement.MovePlatform"/> says.</summary>
    public Request<PlatformMoved> MovePlatform(in MovePlatform request) => _runner.AskFor(_runner.Schema.MovePlatform, request, Id);

    /// <summary>Asks for a projectile to fly another way, as <see cref="Projectiles.ChangeProjectile"/> says.</summary>
    public Request<ProjectileChanged> ChangeProjectile(in ChangeProjectile request) => _runner.Projectiles.AskToChangeProjectile(request, Id);

    /// <summary>Asks for items to move, as <see cref="Items.MoveItems"/> says.</summary>
    public Request<ItemsMoved> MoveItems(in MoveItems request) => _runner.AskToMoveItems(request, Id);

    /// <summary>Asks for an item to be filled again, as <see cref="Items.ChargeItem"/> says.</summary>
    public Request<ItemCharged> ChargeItem(in ChargeItem request) => _runner.AskToChargeItem(request, Id);

    /// <summary>Asks for one item to be poured into another, as <see cref="Items.PourItem"/> says.</summary>
    public Request<ItemPoured> PourItem(in PourItem request) => _runner.AskToPourItem(request, Id);

    /// <summary>Asks for somebody to use another set of weapons.</summary>
    public Request<SetChosen> ChooseSet(ChooseSet request) => _runner.AskToChooseSet(request, Id);

    /// <summary>Asks for a member to lead a group, as <see cref="Groups.SetLeader"/> says.</summary>
    public Request<LeaderSet> SetLeader(in SetLeader request) => _runner.AskToSetLeader(request, Id);

    /// <summary>Asks for an amount of somebody to rise or fall, as <see cref="Rules.ChangeAmount"/> says.</summary>
    public Request<double> ChangeAmount(in ChangeAmount request) => _runner.AskToChangeAmount(request, Id);

    /// <summary>Asks for another value of a fact.</summary>
    /// <exception cref="ArgumentException">It was not declared with <see cref="RuleSchemaBuilder.AddFacts"/>, or it is a fact of an actor
    /// and asked of nobody, or the reverse.</exception>
    public Request<FactSet> SetFact(in SetFact request) => _runner.AskToSetFact(request, Id);

    /// <summary>Asks for a name for an entity without one, as <see cref="Rules.GiveName"/> says.</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    public Request<Named> GiveName(in GiveName request) => _runner.AskToGiveName(request, Id);

    /// <summary>A request that is refused and changes nothing, for whoever has to answer with a request and finds that there is nothing to ask for, such as a
    /// <see cref="Commands.StartCommand"/>. It is refused when it would land, as any other.</summary>
    /// <param name="why">Why it is refused.</param>
    public Request<Refused> Refused(Refusal why)
    {
        ArgumentNullException.ThrowIfNull(why);
        return _runner.AskFor(_runner.Schema.Refused, new Refused(why), Id);
    }

    /// <summary>Asks for bodies to stand somewhere else, as <see cref="Movement.PutBodies"/> says.</summary>
    /// <exception cref="ArgumentException">There is none.</exception>
    /// <param name="placements">The bodies, each once.</param>
    /// <param name="within">As <see cref="Movement.PutBodies.Within"/>.</param>
    public Request<BodiesPut> PutBodies(IReadOnlyList<BodyPlacement> placements, float? within = null) =>
        _runner.OnGround.AskToPut(placements, within, Id);

    /// <summary>Asks for bodies to stand somewhere else, as <see cref="Movement.PutBodies"/> says, such as with
    /// <c>[new BodyPlacement(body, place, facing)]</c>, for which the caller makes no list.</summary>
    /// <exception cref="ArgumentException">There is none.</exception>
    /// <param name="placements">The bodies, each once.</param>
    /// <param name="within">As <see cref="Movement.PutBodies.Within"/>.</param>
    public Request<BodiesPut> PutBodies(ReadOnlySpan<BodyPlacement> placements, float? within = null) =>
        _runner.OnGround.AskToPut(placements, within, Id);

    /// <summary>Asks for claims, all or none. A refusal names the one that could not be had. Claiming again what the rule has already
    /// changes the value and the priority, with the same check.</summary>
    /// <param name="claims">What to claim, of each kind at most one on one entity.</param>
    /// <exception cref="ArgumentException">There is none, one is there twice, or its kind is not declared.</exception>
    /// <exception cref="InvalidOperationException">This is the last call of the rule, or it sleeps or will do so after this event.
    /// </exception>
    public Request<Claimed> Claim(params ReadOnlySpan<Claim> claims) => _runner.AskToClaim(claims, Id);

    /// <summary>Asks to give a claim back. One that the rule does not have counts as given back.</summary>
    /// <exception cref="ArgumentException">The kind is not declared.</exception>
    public void Release(ClaimKind kind, EntityId target) => _runner.AskToRelease(kind, target, Id);

    /// <summary>Watches an entity from now on, so that the rule hears through <see cref="IReactToWatched{TEvent}"/> what happens to
    /// it. Watchers are told last, in the order in which they began. A rule that sleeps misses what happens meanwhile, so one
    /// that has to end with the entity is bound to it. The entity can be a rule, such as an order of somebody, of which the watcher hears <see cref="FellAsleep"/> and <see cref="Ended"/>.</summary>
    /// <returns>Whether the entity exists. Watching it again keeps the place in the order.</returns>
    /// <exception cref="InvalidOperationException">This is the last call of the rule, or it sleeps or will do so after this event.
    /// </exception>
    public bool Watch(EntityId entity) => _runner.Watch(Id, entity);

    /// <summary>Watches the <see cref="Source"/>, and ends this rule if that is gone, for a rule by which its source does something for its owner, such as to guard them. Ask for
    /// it in the reactions to <see cref="Attached"/>, <see cref="Awoke"/>, since whoever sleeps misses what they watch, and <see cref="Renewed"/>, which can bring another source, and end
    /// in that to <see cref="Removed"/> if the one who is gone is still the source. Without this
    /// such rules gather on whoever is helped by one after the other. One without a source goes on.</summary>
    public void WatchSource()
    {
        if (Source != default && !Watch(Source))
        {
            End();
        }
    }

    /// <summary>Stops watching an entity, and returns false when the rule did not watch it.</summary>
    public bool StopWatching(EntityId entity) => _runner.StopWatching(Id, entity);

    /// <summary>Asks for an operation.</summary>
    /// <exception cref="ArgumentException">The operation is not declared, or the request names nothing that it could happen
    /// to.</exception>
    public Request<TOutcome> Request<TRequest, TOutcome>(Operation<TRequest, TOutcome> operation, scoped in TRequest request)
        where TRequest : struct
        where TOutcome : struct => _runner.AskFor(operation, request, Id);

    /// <summary>Asks for an entity to be removed, with its rules. One that is gone already counts as removed.</summary>
    /// <exception cref="ArgumentException">It is the world.</exception>
    public void Remove(EntityId entity) => _runner.AskToRemove(entity, Id);

    /// <summary>Ends this use of the rule, once everything that it asks for in this call has landed. It reacts to nothing
    /// until then.</summary>
    public void End() => _runner.EndAfterCall();

    /// <summary>Ends this use of the rule as <see cref="End()"/> does, but as <see cref="EndReason.Failed"/>, also if both are
    /// called.</summary>
    /// <param name="why">Why it could not do what it was for, which it and the rule that attached it are told.</param>
    public void Fail(Refusal why)
    {
        ArgumentNullException.ThrowIfNull(why);
        _runner.EndAfterCall(why);
    }

    /// <summary>Says that this use of the rule has done what it was for and goes on, such as a clip that is over and keeps its last pose. Whoever attached it hears
    /// <see cref="StartedRuleDone"/> once this call is over, and lets go of it. If that one does not react to it, or is gone, nothing changes, and it hears of the end as ever.</summary>
    public void TellDone() => _runner.AskToTellDone(Id);

    /// <summary>Lets go of another use of a rule that this one has attached, whatever <see cref="Lasts"/> it was attached with. From then on the two have nothing to do with each
    /// other: it does not end with this one, which hears neither <see cref="StartedRuleEnded"/> nor <see cref="StartedRuleDone"/> of it. It can still be asked for in the
    /// reaction to <see cref="Ended"/>, so that something goes on that was to end with this one. If this one did not attach it, has let go of it already, or it has ended, nothing changes.</summary>
    /// <param name="rule">The use to let go of.</param>
    /// <exception cref="ArgumentException">It is not a rule.</exception>
    public void LetGo(EntityId rule) => _runner.AskToLetGo(rule, Id);

    /// <summary>Asks for another use of a rule to end. One that has ended already counts as ended.</summary>
    /// <exception cref="ArgumentException">It is not a rule.</exception>
    public void End(EntityId rule) => _runner.AskToEnd(rule, Id);

    /// <summary>Asks for all rules with such parameters to end that this rule has attached, also those that sleep, such as the orders that it has given.</summary>
    /// <typeparam name="TParameters">The parameters, or what they inherit from.</typeparam>
    public void EndAttached<TParameters>()
        where TParameters : RuleParameters
    {
        using RentedList<EntityId> attached = new();
        World.FindRulesAttachedBy(Id, attached.List);
        foreach (EntityId rule in attached.List)
        {
            if (World.GetParameters(rule) is TParameters)
            {
                End(rule);
            }
        }
    }

    /// <summary>Lets another rule hear the event that this one is told now, once this call is over and before anything that it asks for lands. So one rule
    /// can hear what happens for many others, such as one of the world, and pass it on to those whom it concerns. A rule that sleeps, has ended or does not
    /// react to the event hears nothing, and one that hears the event by itself too, or that it is passed on to twice, hears it twice. If this call fails, nothing is
    /// passed on.</summary>
    /// <param name="rule">The use of the rule, which hears it as this one does, with the same role.</param>
    /// <exception cref="InvalidOperationException">This call tells no event, or the event was passed on to this rule itself.</exception>
    public void PassOn(EntityId rule) => _runner.PassOn(rule);

    /// <summary>Reports a fault in content that the rule has met, like an exception of a rule. The rule goes on, unless
    /// <see cref="World.ThrowsOnRuleError"/> is set.</summary>
    public void ReportError(string message) => _runner.ReportError(Id, message);

    /// <summary>Reports that a question about somebody has failed whose answer the rule can do without, so that it goes on for the others. With
    /// <see cref="World.ThrowsOnRuleError"/> it throws the exception on.</summary>
    /// <param name="what">What was asked, as the beginning of a sentence.</param>
    /// <param name="about">Whom it was about.</param>
    /// <param name="error">What it has thrown.</param>
    [IgnoreAllocation]
    public void ReportFailure(string what, EntityId about, Exception error) => _runner.ReportFailure(Id, what, about, error);

    /// <summary>Writes something to the log that may be meant so, but is often a mistake in content.</summary>
    public void Warn(string message) => _runner.Warn(Id, message);

    /// <summary>Writes something to the log that happens in the course of a game, such as that somebody who was needed is dead.</summary>
    public void Inform(string message) => _runner.Inform(Id, message);

    internal TState GetState<TState>()
        where TState : struct => _runner.Store.Get(Id, (StateKind<TState>)_attached.Declaration.State!);

    internal void SetState<TState>(in TState state)
        where TState : struct
    {
        _runner.Store.Set(Id, (StateKind<TState>)_attached.Declaration.State!, state);
        _runner.NoteChangeOfRule(Id);
    }
}
