// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

/// <summary>
/// Makes random changes to an <see cref="EntityStore"/> and to a plain model of it, some of them while entities are
/// listed, and compares the two.
/// </summary>
internal sealed class StateModelCheck
{
    // More kinds than fit in one word of the record of kinds.
    private const int NumberKindCount = 70;
    private const int DeepestPass = 3;
    private const int LargestPopulation = 150;
    private const int LongestList = 20;

    private readonly Random _random;
    private readonly StateKind<int>[] _numbers = new StateKind<int>[NumberKindCount];
    private readonly StateKind<int> _timer;
    private readonly FlagKind _flag;
    private readonly ListKind<int> _list;
    private readonly LinkKind _holder;
    private readonly LinkKind _target;
    private readonly StateKind[] _kinds;
    private readonly StateSchema _schema;
    private readonly StateSnapshot _save;
    private EntityStore _store;
    private readonly Dictionary<EntityId, ModelEntity> _model = [];
    private readonly List<EntityId> _living = [];
    private readonly HashSet<EntityId> _issued = [];
    private readonly List<EntityId> _gone = [];
    private readonly List<ulong> _oldKeys = [];
    private readonly Dictionary<(StateKind Kind, EntityId Entity, ulong Key), long> _due = [];
    private long _clock;
    private int _tick;

    public StateModelCheck(int seed)
    {
        _random = new Random(seed);
        StateSchemaBuilder schema = new();
        for (int i = 0; i < NumberKindCount; i++)
        {
            _numbers[i] = schema.AddState($"test:number{i}", 1, NumberForms.Default.Int32);
        }
        _flag = schema.AddFlag("test:flag");
        _timer = schema.AddState("test:timer", 1, NumberForms.Default.Int32, dueTick: DueTick);
        _list = schema.AddList("test:list", 1, NumberForms.Default.Int32, dueTick: DueTick);
        _holder = schema.AddLink("test:holder", TargetRemoval.RemoveSource, refuseLoops: true);
        _target = schema.AddLink("test:target", TargetRemoval.ClearLink);
        _kinds = [.. _numbers, _timer, _flag, _list, _holder, _target];
        _schema = schema.Build();
        _save = new StateSnapshot(_schema);
        _store = new EntityStore(_schema);
    }

    public void Run(int rounds)
    {
        for (int round = 0; round < rounds; round++)
        {
            if (_random.Next(4) == 0)
            {
                List(depth: 1);
            }
            else
            {
                Change();
            }
            if (round % 50 == 0)
            {
                CompareAll();
            }
            if (_random.Next(100) == 0)
            {
                SaveAndLoad();
            }
        }
        CompareAll();
    }

    private void SaveAndLoad()
    {
        _store.CopyTo(_save);
        byte[] json = Write(_save);
        if (_random.Next(2) == 0)
        {
            Task<byte[]> write = Task.Run(() => Write(_save));
            for (int changes = _random.Next(50); changes > 0; changes--)
            {
                Change();
            }
            Assert.AreSequenceEqual(json, write.GetAwaiter().GetResult(), "A change reached the copy.");
            _store.CopyTo(_save);
            json = Write(_save);
        }
        List<(EntityId, EntityId)> sources = ListAllSources();
        _store = EntityStore.Load(_schema, json);
        Assert.AreSequenceEqual(sources, ListAllSources(), "The sources of a target have another order.");
        _store.CopyTo(_save);
        Assert.AreSequenceEqual(json, Write(_save));
        CompareAll();
    }

    private List<(EntityId Target, EntityId Source)> ListAllSources()
    {
        List<(EntityId, EntityId)> found = [];
        foreach (EntityId target in _living)
        {
            foreach (EntityId source in _store.Sources(target, _target))
            {
                found.Add((target, source));
            }
            foreach (EntityId source in _store.Sources(target, _holder))
            {
                found.Add((target, source));
            }
        }
        return found;
    }

    private static byte[] Write(StateSnapshot snapshot)
    {
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }

    private void Change()
    {
        int choice = _random.Next(21);
        if (_living.Count == 0 || (choice < 4 && _living.Count < _random.Next(LargestPopulation)))
        {
            Create();
        }
        else if (choice < 6)
        {
            Remove(AnyLiving());
        }
        else if (choice < 8)
        {
            UseMissing(_gone.Count == 0 || _random.Next(2) == 0 ? default : _gone[_random.Next(_gone.Count)]);
        }
        else if (choice == 20)
        {
            TakeDue();
        }
        else if (choice < 15)
        {
            Set(AnyLiving(), AnyKind());
        }
        else
        {
            Clear(AnyLiving(), AnyKind());
        }
    }

    private void Create()
    {
        EntityId entity = _store.Create();
        Assert.IsTrue(_issued.Add(entity), "An identifier was issued twice.");
        _model.Add(entity, new ModelEntity());
        _living.Add(entity);
    }

    private void Remove(EntityId entity)
    {
        Assert.IsTrue(_store.Remove(entity));
        Forget(entity);
    }

    private void Forget(EntityId entity)
    {
        _oldKeys.AddRange(_model[entity].List.Select(entry => entry.Key));
        _model[entity].List.Clear();
        ForgetDue(entity, _timer);
        ForgetDue(entity, _list);
        _model.Remove(entity);
        _living.Remove(entity);
        _gone.Add(entity);
        foreach (EntityId source in SourcesInModel(entity, _target))
        {
            _model[source].Links.Remove(_target);
            _model[source].States.Remove(_target);
        }
        foreach (EntityId source in SourcesInModel(entity, _holder))
        {
            // It may have gone already, with something else that this entity held.
            if (_model.ContainsKey(source))
            {
                Forget(source);
            }
        }
    }

    private void Set(EntityId entity, StateKind kind)
    {
        int value = 0;
        if (kind is StateKind<int> number)
        {
            value = AnyValue();
            _store.Set(entity, number, value);
            if (number == _timer)
            {
                SetDue(entity, _timer, key: 0, value);
            }
        }
        else if (kind == _list)
        {
            ChangeList(entity, _model[entity].List);
            if (_model[entity].List.Count == 0)
            {
                _model[entity].States.Remove(_list);
                return;
            }
        }
        else if (kind is LinkKind link)
        {
            if (!TryLink(entity, link, AnyTarget()))
            {
                return;
            }
        }
        else
        {
            _store.Set(entity, _flag);
        }
        Dictionary<StateKind, (int Value, long Since)> states = _model[entity].States;
        long since = states.TryGetValue(kind, out (int Value, long Since) old) ? old.Since : ++_clock;
        states[kind] = (value, since);
    }

    private bool TryLink(EntityId source, LinkKind kind, EntityId target)
    {
        bool allowed = !kind.RefusesLoops || !LeadsTo(target, source, kind);
        if (!allowed)
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => _store.Link(source, kind, target));
            return false;
        }
        _store.Link(source, kind, target);
        Dictionary<LinkKind, (EntityId Target, long Since)> links = _model[source].Links;
        if (!links.TryGetValue(kind, out (EntityId Target, long Since) old) || old.Target != target)
        {
            links[kind] = (target, ++_clock);
        }
        return true;
    }

    private bool LeadsTo(EntityId from, EntityId to, LinkKind kind) =>
        from == to || (_model[from].Links.TryGetValue(kind, out (EntityId Target, long Since) link)
            && LeadsTo(link.Target, to, kind));

    private List<EntityId> SourcesInModel(EntityId target, LinkKind kind) =>
        [.. _living.Where(source => IsLinked(source, kind, target, long.MaxValue))];

    private bool IsLinked(EntityId source, LinkKind kind, EntityId target, long start) =>
        _model.TryGetValue(source, out ModelEntity? model)
            && model.Links.TryGetValue(kind, out (EntityId Target, long Since) link)
            && link.Target == target && link.Since <= start;

    // Some values are never due.
    private static long? DueTick(int value) => value % 4 == 0 ? null : value;

    // Near the current tick, so that values fall due, some of them at once and many on the same tick.
    private int AnyValue() => _tick + _random.Next(-3, 60);

    private void SetDue(EntityId entity, StateKind kind, ulong key, int value)
    {
        _due.Remove((kind, entity, key));
        if (DueTick(value) is { } tick)
        {
            _due.Add((kind, entity, key), tick);
        }
    }

    private void ForgetDue(EntityId entity, StateKind kind)
    {
        foreach ((StateKind Kind, EntityId Entity, ulong Key) due in _due.Keys.ToList())
        {
            if (due.Kind == kind && due.Entity == entity)
            {
                _due.Remove(due);
            }
        }
    }

    private void TakeDue()
    {
        _tick += _random.Next(8);
        StateKind kind = _random.Next(2) == 0 ? _timer : _list;
        while (true)
        {
            var expected = _due.Where(due => due.Key.Kind == kind && due.Value <= _tick)
                .OrderBy(due => due.Value).ThenBy(due => due.Key.Entity.Serial).ThenBy(due => due.Key.Key)
                .Select(due => (Found: true, due.Key.Entity, due.Key.Key)).FirstOrDefault();
            ulong key = 0;
            bool found = kind == _timer
                ? _store.TryTakeDue(_timer, _tick, out EntityId entity)
                : _store.TryTakeDue(_list, _tick, out entity, out key);
            Assert.AreEqual(expected, (found, entity, key));
            if (!found)
            {
                return;
            }
            _due.Remove((kind, entity, key));
            if (_random.Next(4) == 0)
            {
                Change();
            }
        }
    }

    private void ChangeList(EntityId entity, List<ListEntry<int>> list)
    {
        int value = AnyValue();
        int index = _random.Next(list.Count + 1);
        ulong key = index < list.Count ? list[index].Key : AnyOldKey();
        switch (_random.Next(1, 6))
        {
            case 1:
                list.Add(new ListEntry<int>(_store.Add(entity, _list, value), value));
                SetDue(entity, _list, list[^1].Key, value);
                break;
            case 2:
                ReplaceList(entity, list);
                break;
            case 3:
                Assert.AreEqual(index < list.Count, _store.Remove(entity, _list, key));
                if (index < list.Count)
                {
                    list.RemoveAt(index);
                    _due.Remove((_list, entity, key));
                    _oldKeys.Add(key);
                }
                break;
            default:
                Assert.AreEqual(index < list.Count, _store.Replace(entity, _list, key, value));
                if (index < list.Count)
                {
                    list[index] = new ListEntry<int>(key, value);
                    SetDue(entity, _list, key, value);
                }
                break;
        }
        foreach (ListEntry<int> entry in list)
        {
            Assert.IsFalse(_oldKeys.Contains(entry.Key), "A key was issued twice.");
        }
    }

    private void ReplaceList(EntityId entity, List<ListEntry<int>> list)
    {
        int[] values = [.. Enumerable.Range(0, _random.Next(LongestList)).Select(_ => AnyValue())];
        _oldKeys.AddRange(list.Select(entry => entry.Key));
        _store.ReplaceAll(entity, _list, values);
        ForgetDue(entity, _list);
        list.Clear();
        foreach (ListEntry<int> entry in _store.Entries(entity, _list))
        {
            list.Add(entry);
            SetDue(entity, _list, entry.Key, entry.Value);
        }
        Assert.AreSequenceEqual(values, list.Select(entry => entry.Value));
    }

    private void Clear(EntityId entity, StateKind kind)
    {
        Assert.AreEqual(_model[entity].States.Remove(kind), _store.Clear(entity, kind));
        if (kind is LinkKind link)
        {
            _model[entity].Links.Remove(link);
        }
        ForgetDue(entity, kind);
        if (kind == _list)
        {
            _oldKeys.AddRange(_model[entity].List.Select(entry => entry.Key));
            _model[entity].List.Clear();
        }
    }

    // The default identifier names no entity, and the others are gone.
    private void UseMissing(EntityId entity)
    {
        StateKind<int> number = _numbers[0];
        StateKind kind = AnyKind();
        Assert.IsFalse(_store.Exists(entity));
        Assert.IsFalse(_store.Remove(entity));
        Assert.IsFalse(_store.TryResolve(new WeakId(entity), out _));
        Assert.IsFalse(_store.Has(entity, kind));
        Assert.IsFalse(_store.TryGet(entity, number, out _));
        Assert.IsFalse(_store.Clear(entity, kind));
        Assert.ThrowsExactly<InvalidOperationException>(() => _store.Set(entity, number, 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => _store.Set(entity, _flag));
        Assert.ThrowsExactly<InvalidOperationException>(() => _store.Add(entity, _list, 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => _store.ReplaceAll(entity, _list, [1]));
        Assert.AreEqual(0, _store.Entries(entity, _list).Count);
        Assert.AreEqual(0, _store.Sources(entity, _holder).Count);
        Assert.IsFalse(_store.TryGetTarget(entity, _holder, out _));
        if (_living.Count > 0)
        {
            EntityId living = AnyLiving();
            Assert.ThrowsExactly<InvalidOperationException>(() => _store.Link(entity, _target, living));
            Assert.ThrowsExactly<InvalidOperationException>(() => _store.Link(living, _target, entity));
        }
    }

    private void List(int depth)
    {
        StateKind kind = AnyKind();
        long start = _clock;
        HashSet<EntityId> expected = [.. _living.Where(entity => _model[entity].States.ContainsKey(kind))];
        foreach (EntityId entity in _store.With(kind))
        {
            Assert.IsTrue(expected.Remove(entity), "An entity was visited twice, or was not there at the start.");
            Assert.IsTrue(HasSince(entity, kind, start), "An entity was visited after it lost the state.");
            for (int changes = _random.Next(3); changes > 0; changes--)
            {
                Change();
            }
            if (depth < DeepestPass && _random.Next(40) == 0)
            {
                List(depth + 1);
            }
            if (kind is LinkKind link && _living.Count > 0 && _random.Next(4) == 0)
            {
                ListSources(AnyTarget(), link, depth);
            }
            if (kind == _list && _store.Exists(entity) && _random.Next(4) == 0)
            {
                ListEntries(entity, depth);
            }
            if (_random.Next(50) == 0)
            {
                return;
            }
        }
        Assert.IsFalse(expected.Any(entity => HasSince(entity, kind, start)), "An entity was not visited.");
    }

    private void ListSources(EntityId target, LinkKind kind, int depth)
    {
        long start = _clock;
        HashSet<EntityId> expected = [.. SourcesInModel(target, kind)];
        foreach (EntityId source in _store.Sources(target, kind))
        {
            Assert.IsTrue(expected.Remove(source), "A source was visited twice, or was not there at the start.");
            Assert.IsTrue(IsLinked(source, kind, target, start), "A source was visited after its link was cleared.");
            if (_random.Next(3) == 0)
            {
                Change();
            }
            if (expected.Count > 0 && _store.Exists(target) && _random.Next(6) == 0)
            {
                ClearAndLinkAgain(expected.First(), kind, target);
            }
            if (expected.Count > 0 && IsLinked(expected.Last(), kind, target, start) && _random.Next(6) == 0)
            {
                // It has this target already, so nothing changes and the pass still visits it.
                _store.Link(expected.Last(), kind, target);
            }
            if (depth < DeepestPass && _store.Exists(target) && _random.Next(10) == 0)
            {
                ListSources(target, kind, depth + 1);
            }
        }
        Assert.IsFalse(expected.Any(source => IsLinked(source, kind, target, start)), "A source was not visited.");
    }

    private void ClearAndLinkAgain(EntityId source, LinkKind kind, EntityId target)
    {
        if (_model.ContainsKey(source))
        {
            Clear(source, kind);
            if (TryLink(source, kind, target))
            {
                _model[source].States[kind] = (0, ++_clock);
            }
        }
    }

    private void ListEntries(EntityId entity, int depth)
    {
        List<ListEntry<int>> list = _model[entity].List;
        Queue<ulong> expected = new(list.Select(entry => entry.Key));
        foreach (ListEntry<int> entry in _store.Entries(entity, _list))
        {
            Assert.IsTrue(expected.Contains(entry.Key), "An entry was visited twice, or was not there at the start.");
            for (ulong skipped = expected.Dequeue(); skipped != entry.Key; skipped = expected.Dequeue())
            {
                Assert.IsFalse(list.Exists(other => other.Key == skipped), "An entry was not visited in its turn.");
            }
            Assert.Contains(entry, list, "An entry was visited after it was removed, or with an old value.");
            if (_store.Exists(entity) && _random.Next(3) == 0)
            {
                Set(entity, _list);
            }
            if (_random.Next(5) == 0)
            {
                Change();
            }
            if (depth < DeepestPass && _store.Exists(entity) && _random.Next(10) == 0)
            {
                ListEntries(entity, depth + 1);
            }
        }
        Assert.IsFalse(expected.Any(key => list.Exists(entry => entry.Key == key)), "An entry was not visited.");
    }

    private bool HasSince(EntityId entity, StateKind kind, long start) =>
        _model.TryGetValue(entity, out ModelEntity? model)
            && model.States.TryGetValue(kind, out (int Value, long Since) state) && state.Since <= start;

    private void CompareAll()
    {
        Assert.AreEqual(_model.Count, _store.Count);
        foreach (StateKind kind in _kinds)
        {
            int count = 0;
            foreach ((EntityId entity, ModelEntity model) in _model)
            {
                bool expected = model.States.TryGetValue(kind, out (int Value, long Since) state);
                Assert.AreEqual(expected, _store.Has(entity, kind));
                if (expected)
                {
                    count++;
                    Assert.AreEqual(state.Value, kind is StateKind<int> number ? _store.Get(entity, number) : 0);
                }
            }
            Assert.AreEqual(count, _store.With(kind).Count);
        }
        foreach ((EntityId entity, ModelEntity model) in _model)
        {
            CompareList(entity, model.List);
            CompareLinks(entity, _holder);
            CompareLinks(entity, _target);
        }
        foreach (EntityId entity in _living)
        {
            Assert.IsTrue(_store.TryResolve(new WeakId(entity), out EntityId found));
            Assert.AreEqual(entity, found);
        }
    }

    private void CompareList(EntityId entity, List<ListEntry<int>> expected)
    {
        List<ListEntry<int>> actual = [];
        foreach (ListEntry<int> entry in _store.Entries(entity, _list))
        {
            actual.Add(entry);
        }
        Assert.AreSequenceEqual(expected, actual);
        Assert.AreEqual(expected.Count, _store.Entries(entity, _list).Count);
        Assert.IsFalse(_store.TryGet(entity, _list, AnyOldKey(), out _), "An old key found an entry.");
    }

    private void CompareLinks(EntityId entity, LinkKind kind)
    {
        bool linked = _model[entity].Links.TryGetValue(kind, out (EntityId Target, long Since) link);
        Assert.AreEqual(linked, _store.TryGetTarget(entity, kind, out EntityId target));
        Assert.AreEqual(link.Target, target);
        HashSet<EntityId> expected = [.. SourcesInModel(entity, kind)];
        Assert.AreEqual(expected.Count, _store.Sources(entity, kind).Count);
        foreach (EntityId source in _store.Sources(entity, kind))
        {
            Assert.IsTrue(expected.Remove(source));
        }
        Assert.IsEmpty(expected);
    }

    // 0 is never a key.
    private ulong AnyOldKey() => _oldKeys.Count == 0 ? 0 : _oldKeys[^_random.Next(1, Math.Min(_oldKeys.Count, 50) + 1)];

    // Often one of a few, so that they have many sources.
    private EntityId AnyTarget() =>
        _random.Next(2) == 0 ? AnyLiving() : _living[_random.Next(Math.Min(_living.Count, 5))];

    private EntityId AnyLiving() => _living[_random.Next(_living.Count)];

    // Mostly the same few kinds, so that their sets are full and change during passes.
    private StateKind AnyKind() => _random.Next(15) switch
    {
        0 => _flag,
        1 or 2 => _numbers[0],
        3 or 4 => _numbers[^1],
        5 or 6 or 7 => _list,
        8 or 9 => _holder,
        10 or 11 => _target,
        12 or 13 => _timer,
        _ => _numbers[_random.Next(NumberKindCount)],
    };

    private sealed class ModelEntity
    {
        /// <summary>The value of each state, and when the entity was given it.</summary>
        public Dictionary<StateKind, (int Value, long Since)> States { get; } = [];

        public List<ListEntry<int>> List { get; } = [];

        /// <summary>The target of each link, and when the entity was linked to it.</summary>
        public Dictionary<LinkKind, (EntityId Target, long Since)> Links { get; } = [];
    }
}
