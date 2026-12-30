// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Profiling;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <summary>Reads the state of a world, and cannot change it. What ended can be read until the next step begins.</summary>
/// <remarks>A rule that has asked for a change gets an error when it reads the same state in the same call, since the change
/// has not landed. <see cref="Request{TOutcome}.Then"/> has the outcome.</remarks>
public sealed partial class WorldView
{
    private readonly RuleRunner _runner;

    internal WorldView(RuleRunner runner) => _runner = runner;

    /// <inheritdoc cref="World.BeforeViewRead"/>
    internal Action? BeforeRead { get; set; }

    /// <summary>The one object of a type that this world keeps for whoever is shared by worlds, such as a rule: lists to fill again, or what was worked out from the state. It is made when first
    /// asked for, so take a type of your own. It is never for state: no save has it, and a world that was loaded begins without it.</summary>
    public T PerWorld<T>()
        where T : class, new() => _runner.FindPerWorld<T>() ?? _runner.AddPerWorld(new T());

    /// <inheritdoc cref="PerWorld{T}()"/>
    /// <param name="create">Makes it from the world. A static function costs nothing at each call.</param>
    public T PerWorld<T>(Func<WorldView, T> create)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(create);
        return _runner.FindPerWorld<T>() ?? _runner.AddPerWorld(create(this));
    }

    internal KeptValues Kept => _runner.Kept;

    /// <inheritdoc cref="World.Profiler"/>
    public StepProfiler Profiler => _runner.Profiler;

    /// <inheritdoc cref="World.Entity"/>
    public EntityId Entity => _runner.World;

    /// <inheritdoc cref="World.Tick"/>
    public long Tick => _runner.Tick;

    /// <summary>How many steps a second has, such as for the share of one step in an amount for each second.</summary>
    public int TicksPerSecond => _runner.TicksPerSecond;

    /// <inheritdoc cref="World.Exists"/>
    public bool Exists(EntityId entity)
    {
        AnnounceRead();
        return _runner.Exists(entity);
    }

    /// <summary>Finds a remembered entity, and returns false when it does not exist.</summary>
    public bool TryResolve(WeakId remembered, out EntityId entity)
    {
        bool exists = Exists(remembered.Target);
        entity = exists ? remembered.Target : default;
        return exists;
    }

    /// <summary>Finds who has a name of <see cref="NewEntity.Name"/> now, and returns false if nobody has it.</summary>
    public bool TryFind(DefinitionId name, out EntityId entity) => _runner.TryFind(name, out entity);

    /// <summary>Finds the name that an entity was given, and returns false if it has none.</summary>
    public bool TryGetName(EntityId entity, out DefinitionId name) => _runner.TryGetName(entity, out name);

    /// <summary>Whether <see cref="GiveName"/> has given a name in this world, also to somebody who is gone. It is not given again.</summary>
    public bool WasNameGiven(DefinitionId name) => _runner.WasNameGiven(name);

    /// <summary>Whether an entity has a state or a link.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool Has(EntityId entity, StateKind kind) => Readable(entity, kind).Has(entity, kind);

    /// <summary>The value of a state.</summary>
    /// <exception cref="InvalidOperationException">The entity does not have the state, or the rule has asked to change it in
    /// this call.</exception>
    public T Get<T>(EntityId entity, StateKind<T> kind)
        where T : struct => Readable(entity, kind).Get(entity, kind);

    internal bool TryGetKind(string name, [NotNullWhen(true)] out StateKind? kind) => _runner.Store.TryGetKind(name, out kind);

    /// <summary>The list as it is, also if the rule that is being called has asked to change it.</summary>
    internal EntityStore.EntriesOf<T> ListOf<T>(EntityId entity, ListKind<T> kind)
        where T : struct => _runner.Store.Entries(entity, kind);

    /// <summary>Notes that a value or a condition that is being worked out reads one part of a state, such as the experience in one attribute, so that it is worked out anew
    /// when that part or the state as a whole changes. Call it for each part that is read, also for one that is not there yet.</summary>
    /// <remarks>A link that ends since its target is removed is not noticed.</remarks>
    /// <param name="entity">Whose state it is.</param>
    /// <param name="kind">The state.</param>
    /// <param name="part">What the part is called.</param>
    public void NoteRead(EntityId entity, StateKind kind, DefinitionId part) => _runner.Kept.NotePartRead(kind, part, entity);

    /// <summary>A number that rises when something changes that the values of an entity usually depend on, so that a game need not
    /// work them out anew each time: a rule of the entity that contributes to values, a claim on it or a state of it. It is not
    /// saved, and begins anew with each <see cref="World"/>.</summary>
    /// <remarks>
    /// It does not rise with amounts such as life, places, facings and walks, so work out a value that depends on one of these each
    /// time. Values can also depend on others. Rules of the world contribute to everybody, so compare the number of
    /// <see cref="World.Entity"/> too. Those of a volume count for everybody inside, whose number also rises when they enter or leave
    /// it, and those of a group for all its members. A bonus that is a rule of something worn raises the number of what is worn.
    /// The maxima of somebody dead or away change without it when the time of a rule runs out meanwhile.
    /// </remarks>
    public long GetRevision(EntityId entity) => _runner.RevisionOf(entity);

    /// <summary>
    /// A number that changes whenever an aspect of an entity changes, so that a screen redraws only what changed: keep the
    /// number that was drawn and compare it for inequality. It is 0 for what has not changed, and allocates nothing.
    /// </summary>
    /// <remarks>
    /// It is raised where the state is written, and only for the entity itself: what is inside a container that it holds has
    /// the number of that container. It does not change with places and facings, nor with time passing, such as a cooldown or
    /// an effect running down, which a screen that shows it reads each frame. Nor does it change with values that depend on
    /// others, such as the rules of the world, a volume or a group, whose own numbers are compared too. It is not saved, so
    /// compare <see cref="Generation"/> as well.
    /// </remarks>
    /// <param name="entity">The entity.</param>
    /// <param name="aspect">One of <see cref="RuleSchema.ChangeAspects"/>.</param>
    public uint GetRevision(EntityId entity, ChangeAspect aspect)
    {
        ArgumentNullException.ThrowIfNull(aspect);
        return _runner.RevisionOf(entity, aspect);
    }

    /// <summary>What <see cref="GetRevision(EntityId, ChangeAspect)"/> can be asked for in this world.</summary>
    public ChangeAspects ChangeAspects => _runner.Schema.ChangeAspects;

    /// <summary>A number that differs for each world, a loaded one too, so that a screen draws everything anew after a load.
    /// </summary>
    public long Generation => _runner.Generation;

    /// <summary>The value of a state, if the entity has it.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool TryGet<T>(EntityId entity, StateKind<T> kind, out T value)
        where T : struct => Readable(entity, kind).TryGet(entity, kind, out value);

    /// <summary>Reads the values in a list of an entity, in their order.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="found">Gets the values in place of what it has.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public void GetList<T>(EntityId entity, ListKind<T> kind, List<T> found)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        Readable(entity, kind).AddTo(entity, kind, found);
    }

    /// <summary>Finds the first value in a list of an entity that matches, without a copy of the list, for a question about one that is asked often.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="wanted">What is looked for. It is handed to <paramref name="matches"/>, which can then be static.</param>
    /// <param name="matches">Whether a value is the wanted one.</param>
    /// <param name="found">The value, or the default if none matches.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool TryFindInList<T, TWanted>(EntityId entity, ListKind<T> kind, in TWanted wanted, ListMatch<T, TWanted> matches, out T found)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(matches);
        return Readable(entity, kind).TryFind(entity, kind, wanted, matches, out found);
    }

    /// <summary>What an entity is linked to, if it is.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool TryGetTarget(EntityId source, LinkKind kind, out EntityId target) =>
        Readable(source, kind).TryGetTarget(source, kind, out target);

    /// <summary>A number that rises with each change of the world but for places and facings.</summary>
    internal long CountChanges() => _runner.LastRevision;

    internal bool SaysWhy => _runner.SaysWhy;

    /// <summary>The value of a fact, as <see cref="FactDefinition"/> says. It is the default for somebody who is gone.</summary>
    /// <param name="fact">The fact.</param>
    /// <param name="of">Who has it. For a fact of the world it can be left out.</param>
    /// <exception cref="ArgumentException">It was not declared with <see cref="RuleSchemaBuilder.AddFacts"/>, or it is a fact of an actor
    /// and asked of nobody, or the reverse.</exception>
    /// <exception cref="InvalidOperationException">The rule has asked to set it in this call.</exception>
    public float GetFact(FactDefinition fact, EntityId of = default)
    {
        EntityId holder = _runner.HolderOf(fact, of);
        _runner.ThrowIfAskedToSet(fact, holder);
        return _runner.GetFact(fact, holder);
    }

    internal bool IsWorld(EntityId entity) => entity == _runner.World;

    private EntityStore Readable(EntityId entity, StateKind kind)
    {
        AnnounceRead();
        ArgumentNullException.ThrowIfNull(kind);
        _runner.ThrowIfAskedToChange(entity, kind);
        return _runner.Store;
    }

    [Conditional("DEBUG")]
    private void AnnounceRead() => BeforeRead?.Invoke();
}
