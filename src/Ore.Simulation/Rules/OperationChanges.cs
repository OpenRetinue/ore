// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Changes what an operation has declared. Anything else is an error.</summary>
public readonly ref struct OperationChanges
{
    private readonly RuleRunner _runner;
    private readonly EntityStore _store;
    private readonly Participants _participants;

    internal OperationChanges(RuleRunner runner, Participants participants)
    {
        _runner = runner;
        _store = runner.Store;
        _participants = participants;
        World = runner.View;
    }

    /// <summary>Reads the state, with what the operation has changed so far.</summary>
    public WorldView World { get; }

    /// <inheritdoc cref="RuleContext.ReportFailure"/>
    /// <param name="rule">The use of the rule for which it was asked.</param>
    /// <param name="what">What was asked, as the beginning of a sentence.</param>
    /// <param name="about">Whom it was about.</param>
    /// <param name="error">What it has thrown.</param>
    [IgnoreAllocation]
    public void ReportFailure(EntityId rule, string what, EntityId about, Exception error) => _runner.ReportFailure(rule, what, about, error);

    /// <summary>Gives an entity a state, or another value of it.</summary>
    public void Set<T>(EntityId entity, StateKind<T> kind, in T value)
        where T : struct
    {
        _participants.NoteChange(entity, kind);
        _store.Set(entity, kind, value);
        _runner.NoteChange(entity, kind);
    }

    /// <summary>Adds to an amount, or takes from it, between 0 and its maximum. <see cref="AmountChanged"/> is told by
    /// itself.</summary>
    /// <returns>The new amount.</returns>
    /// <exception cref="ArgumentException">It is life, which <see cref="Life.Apply"/> changes, or the number is not finite.
    /// </exception>
    public double Change(EntityId entity, Amount amount, double by)
    {
        ArgumentNullException.ThrowIfNull(amount);
        if (amount is Life || !double.IsFinite(by))
        {
            throw new ArgumentException($"'{amount}' cannot be changed by {by} here.", nameof(amount));
        }
        // Not noted, since a change is told by itself, and an amount that is full or empty may stay as it is.
        _participants.ThrowIfNotDeclared(entity, amount.State);
        return _runner.ChangeAmount(entity, amount, by);
    }

    /// <summary>Notes that an amount has fallen, so that it may pause before it comes back.</summary>
    internal void NoteFall(EntityId entity, Amount amount) => _runner.NoteFall(entity, amount);

    /// <inheritdoc cref="RuleRunner.NoteRise"/>
    internal void NoteRise(EntityId entity, Amount amount, double after) => _runner.NoteRise(entity, amount, after);

    /// <summary>Gives an entity a state without a value.</summary>
    public void Set(EntityId entity, FlagKind kind)
    {
        _participants.NoteChange(entity, kind);
        _store.Set(entity, kind);
        _runner.NoteChange(entity, kind);
    }

    /// <summary>Takes a state without a value from an entity.</summary>
    public void Clear(EntityId entity, FlagKind kind)
    {
        _participants.NoteChange(entity, kind);
        _store.Clear(entity, kind);
        _runner.NoteChange(entity, kind);
    }

    /// <summary>Gives a list of an entity these values in place of those that it has.</summary>
    public void SetList<T>(EntityId entity, ListKind<T> kind, ReadOnlySpan<T> values)
        where T : struct
    {
        _participants.NoteChange(entity, kind);
        _store.ReplaceAll(entity, kind, values);
        _runner.NoteChange(entity, kind);
    }

    /// <summary>Gives a list of an entity these values in place of those that it has, which differ from them in one part alone. Only values and conditions for which
    /// <see cref="WorldView.NoteRead"/> has noted that part are worked out anew, so that a change of another part goes unnoticed.</summary>
    public void SetList<T>(EntityId entity, ListKind<T> kind, ReadOnlySpan<T> values, DefinitionId part)
        where T : struct
    {
        _participants.NoteChange(entity, kind);
        _store.ReplaceAll(entity, kind, values);
        _runner.NoteChange(entity, kind, part);
    }

    /// <summary>Adds a value at the end of a list of an entity.</summary>
    public void AddToList<T>(EntityId entity, ListKind<T> kind, in T value)
        where T : struct
    {
        _participants.NoteChange(entity, kind);
        _store.Add(entity, kind, value);
        _runner.NoteChange(entity, kind);
    }

    /// <summary>Puts a value in the place of the first one in a list of an entity that matches, and leaves the others as they are. For a list that is long, or that changes often.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="wanted">What is looked for. It is handed to <paramref name="matches"/>, which can then be static.</param>
    /// <param name="matches">Whether a value is the wanted one.</param>
    /// <param name="value">The new value.</param>
    /// <returns>Whether there was one that matches. Without one nothing changes.</returns>
    public bool ReplaceInList<T, TWanted>(EntityId entity, ListKind<T> kind, in TWanted wanted, ListMatch<T, TWanted> matches, in T value)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(matches);
        _participants.ThrowIfNotDeclared(entity, kind);
        return _store.ReplaceFirst(entity, kind, wanted, matches, value) && NoteChange(entity, kind);
    }

    /// <summary>Removes the first value in a list of an entity that matches. The others keep their order.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="wanted">What is looked for. It is handed to <paramref name="matches"/>, which can then be static.</param>
    /// <param name="matches">Whether a value is the wanted one.</param>
    /// <returns>Whether there was one that matches. Without one nothing changes.</returns>
    public bool RemoveFromList<T, TWanted>(EntityId entity, ListKind<T> kind, in TWanted wanted, ListMatch<T, TWanted> matches)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(matches);
        _participants.ThrowIfNotDeclared(entity, kind);
        return _store.RemoveFirst(entity, kind, wanted, matches) && NoteChange(entity, kind);
    }

    private bool NoteChange(EntityId entity, StateKind kind)
    {
        _participants.NoteChange(entity, kind);
        _runner.NoteChange(entity, kind);
        return true;
    }

    /// <summary>Gives a fact the value after. The operation tells of it with <see cref="FactChanged"/>.</summary>
    /// <exception cref="ArgumentException">It is not a fact of that one, or cannot have the value.</exception>
    public void SetFact(in FactSet set)
    {
        EntityId of = _runner.HolderOf(set.Fact, set.Of);
        if (!set.Fact.Fits(set.After))
        {
            throw new ArgumentException($"{set.After} is no value for '{set.Fact.Id}'.", nameof(set));
        }
        StateKind facts = _runner.Schema.Facts;
        _participants.NoteChange(of, facts);
        _runner.SetFact(set with { Of = of });
        _runner.NoteChange(of, set.Fact);
    }

    /// <summary>Links an entity to another, in place of the one before.</summary>
    /// <exception cref="InvalidOperationException">The target does not exist, the link would close a loop that its kind
    /// refuses, or the world would be removed with the target.</exception>
    public void Link(EntityId source, LinkKind kind, EntityId target)
    {
        _participants.NoteChange(source, kind);
        if (!World.Exists(target))
        {
            throw new InvalidOperationException($"The entity {target} does not exist.");
        }
        if (World.IsWorld(source) && kind.OnTargetRemoved == TargetRemoval.RemoveSource)
        {
            throw new InvalidOperationException($"The world would be removed with what '{kind}' links it to.");
        }
        _store.Link(source, kind, target);
        _runner.NoteChange(source, kind);
        _runner.FollowHolder(source, kind, target);
    }

    internal void Attach(in Attach attach, StackPlan? plan)
    {
        _runner.Attach(attach, plan);
        _runner.ReleasePlan(plan);
    }

    internal void Claim(in ClaimRequest request) => _runner.TakeClaims(request.Rule, request.Claims);

    internal void PutBodies(IReadOnlyList<BodyPlacement> placements)
    {
        foreach (BodyPlacement placement in placements)
        {
            _participants.NoteChange(placement.Body, _runner.OnGround.PlaceKind);
            _participants.NoteChange(placement.Body, _runner.OnGround.FacingKind);
        }
        _runner.OnGround.PutBodies(placements);
    }

    // Who rides is not known before, so they are not declared.
    internal void MovePlatform(in PlatformMoved moved)
    {
        _participants.NoteChange(moved.Platform, _runner.Volumes.VolumeKind);
        _runner.Platforms.Move(moved);
    }

    internal void SetDown(EntityId body, in NavigationPlace place) => _runner.OnGround.SetDown(body, place, facing: null);

    internal void NoteNamed(EntityId entity, DefinitionId name) => _runner.NoteNamed(entity, name);

    internal void SetAway(EntityId entity, bool isAway, bool staysInVolumes = false, bool keepsBonds = false) => _runner.SetAway(entity, isAway, staysInVolumes, keepsBonds);

    /// <summary>Notes that an actor went down, died or came back, so that its rules sleep, end or wake after the operation.</summary>
    /// <param name="actor">The actor.</param>
    /// <param name="source">Who did it, or the default for nobody.</param>
    /// <param name="comesBack">Whether it came back from the dead, whose maxima may have fallen meanwhile.</param>
    /// <param name="wasDown">Whether it was down before.</param>
    internal void NoteCondition(EntityId actor, EntityId source, bool comesBack, bool wasDown)
    {
        if (comesBack)
        {
            _runner.NoteCameBack(actor);
        }
        _runner.Falls.NoteCondition(actor, comesBack, wasDown);
        if (_runner.ConditionOf(actor) == LifeCondition.Dead)
        {
            _runner.OnGround.OpenAt(actor);
        }
        _runner.NoteDeath(actor, source);
        _runner.Volumes.LeaveWhereNotCounted(actor);
        _runner.SettleGroupOf(actor);
        _runner.SettleLater(actor);
    }

    /// <summary>Notes the push of the blow that killed, which throws the body if it falls as a ragdoll.</summary>
    internal void NoteDeathPush(EntityId actor, System.Numerics.Vector3 push) => _runner.Falls.NoteDeathPush(actor, push);

    /// <summary>Notes what somebody does who is about to be thrown, and where to if they die in this step and fall as a ragdoll.</summary>
    internal void NoteThrow(EntityId actor, Ragdolls.LimpThrow away) => _runner.Falls.NoteThrow(actor, away);

    internal void FindLeader(EntityId group) => _runner.SettleGroupLater(group);

    internal void NoteTurnedOn(EntityId volume) => _runner.Volumes.NoteTurnedOn(volume);

    internal void NoteReshaped(EntityId volume) => _runner.Volumes.NoteReshaped(volume);

    internal void NoteTurned(EntityId projectile) => _runner.Projectiles.NoteTurned(projectile);

    internal void NoteDeflected(in ProjectileDeflected told) => _runner.Projectiles.NoteDeflected(told);

    internal void NoteIntercepted(in Intercepted told) => _runner.Projectiles.NoteIntercepted(told);

    internal void UpdateIndex(EntityId item) => _runner.OnGround.UpdateIndex(item);

    /// <summary>Notes who had an item that comes to the ground, or who has one that leaves it.</summary>
    internal void NoteGround(EntityId item, EntityId who) => _runner.NoteGround(item, who);

    // Of any item of a holder that takes part, not only of those that move.
    internal void SetCell(EntityId item, GridCell? cell) => _runner.SetCell(item, cell);

    internal void TakeFromPile(in ItemMove move, EntityId paymentBy) => _runner.TakeFromPile(move, paymentBy);

    internal void EndWithHolder(in ItemMove move, EntityId paymentBy) => _runner.EndWithHolder(move, paymentBy);

    internal void JoinMemories(IReadOnlyList<ItemMoved> moves, PlannedMoves plan, EntityId paymentBy) => _runner.JoinMemories(moves, plan, paymentBy);

    internal void SetCounts(PlannedMoves plan) => _runner.SetCounts(plan);

    internal void EmptyLater(EntityId holder) => _runner.EmptyLater(holder);

    internal void HoldCutsOf(EntityId holder) => _runner.HoldCutsOf(holder);

    internal void HoldCutsOf(IReadOnlyList<ItemTaken> taken)
    {
        for (int index = 0; index < taken.Count; index++)
        {
            _runner.HoldCutsOf(taken[index].From);
        }
    }

    /// <summary>Uses items up that <see cref="WorldView.PlanTake"/> has found in the same operation. Who holds them is not known before, so it
    /// need not be declared. <see cref="OperationEvents.TellTaken(IReadOnlyList{ItemTaken}, EntityId, Content.DefinitionId, EntityId)"/> has to tell it.</summary>
    public void Take(IReadOnlyList<ItemTaken> taken)
    {
        ArgumentNullException.ThrowIfNull(taken);
        for (int index = 0; index < taken.Count; index++)
        {
            _participants.NoteTaken(taken[index].From);
        }
        if (taken.Count > 0)
        {
            HoldCutsOf(taken);
            SetCounts(PlannedMoves.Of(taken, World));
        }
    }

    /// <summary>Takes from what is left in an item, held or not, as <see cref="WorldView.GetLeft"/> says it, or gives back with an amount below 0.
    /// As with <see cref="Take"/>, the holder need not be declared, and has to be told.</summary>
    /// <param name="item">The item.</param>
    /// <param name="amount">How much.</param>
    /// <param name="removesWhenEmpty">Whether the item is gone if nothing is left.</param>
    public void TakeFromItem(EntityId item, double amount, bool removesWhenEmpty)
    {
        // Something that the same operation took may have used it up.
        if (World.Exists(item))
        {
            if (World.TryGetHolder(item, out EntityId holder))
            {
                _participants.NoteTaken(holder);
                _runner.HoldCutsOf(holder);
            }
            _runner.TakeFromItem(item, amount, removesWhenEmpty);
        }
    }

    /// <inheritdoc cref="RuleRunner.Remake"/>
    internal void Remake(
        EntityId item, RuleParameters made, IReadOnlyList<DefinitionId> kept, IReadOnlyList<(DefinitionId Giver, RuleParameters Rule)> gifts,
        IReadOnlyList<(EntityId Item, EntityId Holder, GridCell? Cell)> cells, List<EntityId> attached) => _runner.Remake(item, made, kept, gifts, cells, attached);

    internal void UpdateUse(EntityId item) => _runner.UpdateUse(item);

    internal void EndSetSwitch(EntityId wearer) => _runner.EndSetSwitch(wearer);

    internal void NoteHolder(EntityId holder) => _runner.NoteChangeOfHolder(holder);

    internal void EmptyVolume(EntityId volume) => _runner.Volumes.LeaveAll(volume, LeftVolumeReason.TurnedOff);

    /// <summary>Takes a state or a link away, and returns false when there was none.</summary>
    public bool Clear(EntityId entity, StateKind kind)
    {
        _participants.NoteChange(entity, kind);
        _runner.NoteChange(entity, kind);
        return _store.Clear(entity, kind);
    }
}
