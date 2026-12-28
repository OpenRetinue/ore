// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>
/// The entities of one simulation and all their state. Changes apply at once, also while entities are listed; see
/// <see cref="EntitySet"/>, <see cref="ListStore{T}"/> and <see cref="LinkStore"/> for what a listing then visits.
/// </summary>
internal sealed class EntityStore
{
    private readonly StateSchema _schema;
    private readonly IStateStore[] _stores;
    private readonly EntityTable _entities;
    private readonly EntityKinds _kinds;
    private readonly List<EntitySet> _sets;
    private readonly SetGrowth _growth = new();

    // Those whose state is still to go, the last first: by slot, who comes after.
    private readonly PagedArray<EntityId> _nextToGo = new();
    private EntityId _firstToGo;

    public EntityStore(StateSchema schema)
        : this(schema, new EntityTable())
    {
    }

    private EntityStore(StateSchema schema, EntityTable entities)
    {
        _schema = schema;
        _entities = entities;
        _kinds = new EntityKinds(schema.Kinds.Length);
        _stores = new IStateStore[schema.Kinds.Length];
        _sets = new(2 * schema.Kinds.Length);
        foreach (StateKind kind in schema.Kinds)
        {
            IStateStore store = kind.CreateStore();
            _stores[kind.Index] = store;
            _sets.Add(store.Entities);
            if (store is LinkStore links)
            {
                _sets.Add(links.Targets);
            }
        }
        foreach (EntitySet set in _sets)
        {
            set.Growth = _growth;
        }
    }

    public int Count => _entities.Count;

    /// <inheritdoc cref="SavedState.Gone"/>
    public IReadOnlyList<string> Gone { get; private init; } = [];

    /// <summary>Reads what <see cref="StateSnapshot.Write"/> wrote for a whole simulation. Kinds that were declared
    /// since are empty.</summary>
    /// <exception cref="InvalidDataException">The save contradicts itself, or has a kind or a version that the schema
    /// cannot read.</exception>
    public static EntityStore Load(StateSchema schema, ReadOnlySpan<byte> json)
    {
        SavedState saved = SavedState.Parse(schema, json);
        EntityStore store = new(schema, new EntityTable(saved.LastSerial, saved.Entities)) { Gone = saved.Gone };
        store.Read(saved);
        return store;
    }

    /// <summary>Lets the first set or table of due times that is soon full make one of its arrays larger, so that no step has to copy all of them. Call it once a step, between passes.</summary>
    /// <returns>Whether one was made larger.</returns>
    public bool GrowAhead()
    {
        if (_growth.IsDue)
        {
            foreach (EntitySet set in _sets)
            {
                if (set.GrowAhead())
                {
                    return true;
                }
            }
            _growth.IsDue = false;
        }
        foreach (IStateStore store in _stores)
        {
            if (store.GrowAhead())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Copies the whole simulation, so that another thread can write it. Call it between passes.</summary>
    public void CopyTo(StateSnapshot snapshot)
    {
        _entities.CopyTo(snapshot.Begin(_schema, _entities.LastSerial));
        foreach (StateKind kind in _schema.Kinds)
        {
            IStateStore store = _stores[kind.Index];
            store.CopyTo(snapshot.CopyOf(kind), store.Entities.Places);
        }
    }

    public EntityId Create()
    {
        EntityId created = _entities.Add();
        // Its page is there by now, so that a removal that takes many others along makes none.
        _nextToGo.At(created.Slot) = default;
        return created;
    }

    /// <summary>
    /// Removes an entity with all its state and the links to it, and returns false when it does not exist. Entities that
    /// go with it by <see cref="TargetRemoval.RemoveSource"/> are removed too.
    /// </summary>
    public bool Remove(EntityId entity)
    {
        if (!_entities.Remove(entity))
        {
            return false;
        }
        LetGo(entity);
        while (_firstToGo != default)
        {
            EntityId removed = _firstToGo;
            _firstToGo = _nextToGo.Get(removed.Slot);
            while (_kinds.TryTake(removed, out int kind))
            {
                if (_stores[kind] is LinkStore links)
                {
                    ReleaseSources(links, removed);
                }
                _stores[kind].Remove(removed);
            }
        }
        return true;
    }

    private void LetGo(EntityId entity)
    {
        _nextToGo.At(entity.Slot) = _firstToGo;
        _firstToGo = entity;
    }

    /// <summary>Keeps the identifiers of what is removed from now on from being reused until <see cref="ReleaseSlots"/>.</summary>
    internal void HoldSlots() => _entities.HoldSlots();

    internal void ReleaseSlots() => _entities.ReleaseSlots();

    public bool Exists(EntityId entity) => _entities.Contains(entity);

    /// <summary>Finds a remembered entity, and returns false when it is gone.</summary>
    public bool TryResolve(WeakId remembered, out EntityId entity)
    {
        bool exists = Exists(remembered.Target);
        entity = exists ? remembered.Target : default;
        return exists;
    }

    /// <summary>Whether an entity has a state. One that does not exist has none.</summary>
    public bool Has(EntityId entity, StateKind kind) => StoreOf(kind).Entities.Contains(entity);

    /// <exception cref="InvalidOperationException">The entity does not have the state.</exception>
    public T Get<T>(EntityId entity, StateKind<T> kind)
        where T : struct =>
        TryGet(entity, kind, out T value)
            ? value
            : throw new InvalidOperationException($"The entity {entity} does not have '{kind}'.");

    public bool TryGet<T>(EntityId entity, StateKind<T> kind, out T value)
        where T : struct => StoreOf(kind).TryGet(entity, out value);

    /// <summary>Sets the value of a state, which the entity is given when it does not have it.</summary>
    /// <exception cref="InvalidOperationException">The entity does not exist.</exception>
    public void Set<T>(EntityId entity, StateKind<T> kind, in T value)
        where T : struct
    {
        StateStore<T> store = StoreOf(kind);
        Record(entity, kind);
        store.Set(entity, value);
    }

    /// <exception cref="InvalidOperationException">The entity does not exist.</exception>
    public void Set(EntityId entity, FlagKind kind)
    {
        EntitySet store = StoreOf(kind).Entities;
        Record(entity, kind);
        store.Add(entity);
    }

    /// <summary>Takes a state from an entity, and returns false when it had none.</summary>
    public bool Clear(EntityId entity, StateKind kind) => StoreOf(kind).Remove(entity);

    /// <summary>Adds an entry at the end of a list, and returns its key.</summary>
    /// <exception cref="InvalidOperationException">The entity does not exist.</exception>
    public ulong Add<T>(EntityId entity, ListKind<T> kind, in T value)
        where T : struct
    {
        ListStore<T> store = StoreOf(kind);
        Record(entity, kind);
        return store.Add(entity, value);
    }

    /// <summary>Replaces a whole list. The keys of the old entries then find nothing.</summary>
    /// <exception cref="InvalidOperationException">The entity does not exist.</exception>
    public void ReplaceAll<T>(EntityId entity, ListKind<T> kind, ReadOnlySpan<T> values)
        where T : struct
    {
        ListStore<T> store = StoreOf(kind);
        Record(entity, kind);
        store.ReplaceAll(entity, values);
    }

    /// <summary>Changes the value of an entry, and returns false when it is gone.</summary>
    public bool Replace<T>(EntityId entity, ListKind<T> kind, ulong key, in T value)
        where T : struct => StoreOf(kind).Replace(entity, key, value);

    /// <summary>Removes an entry, and returns false when it is gone already.</summary>
    public bool Remove<T>(EntityId entity, ListKind<T> kind, ulong key)
        where T : struct => StoreOf(kind).Remove(entity, key);

    /// <inheritdoc cref="ListStore{T}.ReplaceFirst"/>
    public bool ReplaceFirst<T, TWanted>(EntityId entity, ListKind<T> kind, in TWanted wanted, ListMatch<T, TWanted> matches, in T value)
        where T : struct => StoreOf(kind).ReplaceFirst(entity, wanted, matches, value);

    /// <inheritdoc cref="ListStore{T}.RemoveFirst"/>
    public bool RemoveFirst<T, TWanted>(EntityId entity, ListKind<T> kind, in TWanted wanted, ListMatch<T, TWanted> matches)
        where T : struct => StoreOf(kind).RemoveFirst(entity, wanted, matches);

    public bool TryGet<T>(EntityId entity, ListKind<T> kind, ulong key, out T value)
        where T : struct => StoreOf(kind).TryGet(entity, key, out value);

    /// <inheritdoc cref="ListStore{T}.TryFind"/>
    public bool TryFind<T, TWanted>(EntityId entity, ListKind<T> kind, in TWanted wanted, ListMatch<T, TWanted> matches, out T value)
        where T : struct => StoreOf(kind).TryFind(entity, wanted, matches, out value);

    /// <inheritdoc cref="ListStore{T}.AddTo"/>
    public void AddTo<T>(EntityId entity, ListKind<T> kind, List<T> values)
        where T : struct => StoreOf(kind).AddTo(entity, values);

    /// <summary>The entries of a list in their order; none when the entity does not have it.</summary>
    public EntriesOf<T> Entries<T>(EntityId entity, ListKind<T> kind)
        where T : struct => new(StoreOf(kind), entity);

    /// <summary>Links an entity to a target, in place of the target it had.</summary>
    /// <exception cref="InvalidOperationException">One of them does not exist, or the link would lead back to
    /// <paramref name="source"/> and the kind refuses that.</exception>
    public void Link(EntityId source, LinkKind kind, EntityId target)
    {
        LinkStore store = StoreOf(kind);
        ThrowIfMissing(source);
        ThrowIfMissing(target);
        if (store.WouldLoop(source, target))
        {
            throw new InvalidOperationException($"'{kind}' from {source} to {target} would lead back to {source}.");
        }
        _kinds.Add(source, kind.Index);
        _kinds.Add(target, kind.Index);
        store.Set(source, target);
    }

    internal bool TryGetKind(string name, [NotNullWhen(true)] out StateKind? kind) => _schema.TryGetKind(name, out kind);

    public bool TryGetTarget(EntityId source, LinkKind kind, out EntityId target) =>
        StoreOf(kind).TryGetTarget(source, out target);

    /// <summary>The entities with a link to a target, in no particular order.</summary>
    public SourcesOf Sources(EntityId target, LinkKind kind) => new(StoreOf(kind), target);

    /// <summary>
    /// Takes the next entity whose state is due at a tick or before it, and returns false when there is none. Each value
    /// that was set is taken once. One that is set while this is called in a loop, and is due already, is taken too.
    /// </summary>
    /// <exception cref="ArgumentException">The kind was declared without due times.</exception>
    public bool TryTakeDue<T>(StateKind<T> kind, long tick, out EntityId entity)
        where T : struct => StoreOf(kind).TryTakeDue(tick, out entity);

    /// <summary>Takes the next entry of a list that is due, as for a state.</summary>
    /// <exception cref="ArgumentException">The kind was declared without due times.</exception>
    public bool TryTakeDue<T>(ListKind<T> kind, long tick, out EntityId entity, out ulong key)
        where T : struct => StoreOf(kind).TryTakeDue(tick, out entity, out key);

    /// <summary>Whether two entities have the same of one kind, or both have none.</summary>
    public bool AreAlike(EntityId one, EntityId other, StateKind kind) => _stores[kind.Index].AreAlike(one, other);

    /// <summary>Whether two entities have the same state, apart from some kinds.</summary>
    public bool AreAlike(EntityId one, EntityId other, IReadOnlyCollection<StateKind> apartFrom)
    {
        foreach (StateKind kind in _schema.Kinds)
        {
            if (!apartFrom.Contains(kind) && !_stores[kind.Index].AreAlike(one, other))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Gives an entity the state of another one, apart from some kinds.</summary>
    public void Repeat(EntityId from, EntityId to, IReadOnlyCollection<StateKind> apartFrom)
    {
        foreach (StateKind kind in _schema.Kinds)
        {
            IStateStore store = _stores[kind.Index];
            if (apartFrom.Contains(kind) || !store.Entities.Contains(from))
            {
                continue;
            }
            Record(to, kind);
            if (kind is LinkKind link && TryGetTarget(from, link, out EntityId target))
            {
                _kinds.Add(target, kind.Index);
            }
            store.Repeat(from, to);
        }
    }

    /// <summary>A number that rises whenever any entity is given a state or a flag, also with the value that it has, or loses it.</summary>
    public long CountChanges(StateKind kind) => StoreOf(kind).Entities.Changes;

    /// <summary>The entities that have a state, in no particular order.</summary>
    public EntitiesWith With(StateKind kind) => new(StoreOf(kind).Entities);

    private void Read(SavedState saved)
    {
        foreach ((StateKind kind, JsonElement state) in saved.States)
        {
            try
            {
                _stores[kind.Index].Read(new StateReader(kind, state, _entities, _kinds));
            }
            catch (Exception error)
            {
                throw new InvalidDataException($"The saved '{kind}' cannot be read: {error.Message}", error);
            }
        }
    }

    private void Record(EntityId entity, StateKind kind)
    {
        ThrowIfMissing(entity);
        _kinds.Add(entity, kind.Index);
    }

    private void ThrowIfMissing(EntityId entity)
    {
        if (!Exists(entity))
        {
            throw new InvalidOperationException($"The entity {entity} does not exist.");
        }
    }

    private void ReleaseSources(LinkStore links, EntityId target)
    {
        while (links.TryGetSource(target, out EntityId source))
        {
            links.Remove(source);
            if (links.Kind.OnTargetRemoved == TargetRemoval.RemoveSource && _entities.Remove(source))
            {
                LetGo(source);
            }
        }
    }

    private LinkStore StoreOf(LinkKind kind) => (LinkStore)StoreOf((StateKind)kind);

    private StateStore<T> StoreOf<T>(StateKind<T> kind)
        where T : struct => (StateStore<T>)StoreOf((StateKind)kind);

    private ListStore<T> StoreOf<T>(ListKind<T> kind)
        where T : struct => (ListStore<T>)StoreOf((StateKind)kind);

    // A kind of another schema could have the place and the type of one in this schema.
    private IStateStore StoreOf(StateKind kind) =>
        (uint)kind.Index < (uint)_stores.Length && ReferenceEquals(_schema.Kinds[kind.Index], kind)
            ? _stores[kind.Index]
            : throw new ArgumentException($"'{kind}' is not declared in the schema of this simulation.", nameof(kind));

    /// <summary>Entities to list with <c>foreach</c>.</summary>
    public readonly struct EntitiesWith(EntitySet entities)
    {
        public int Count => entities.Count;

        public EntitySet.Pass GetEnumerator() => entities.GetEnumerator();
    }

    /// <summary>The sources of a target, to list with <c>foreach</c>.</summary>
    public readonly struct SourcesOf(LinkStore links, EntityId target)
    {
        public int Count => links.CountSources(target);

        public LinkStore.Pass GetEnumerator() => links.BeginPass(target);
    }

    /// <summary>Entries to list with <c>foreach</c>.</summary>
    public readonly struct EntriesOf<T>(ListStore<T> lists, EntityId entity)
        where T : struct
    {
        public int Count => lists.CountOf(entity);

        public ListStore<T>.Pass GetEnumerator() => lists.BeginPass(entity);
    }
}
