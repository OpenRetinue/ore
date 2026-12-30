// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Keeps values that were worked out until something that they read changes. A value that read something that nobody tells of is worked out each time.</summary>
/// <remarks>Each value, fact and part of a state that is read has one of 63 bits, given in the order in which they are first read. Two that share a bit only make more be worked out again.</remarks>
internal sealed class KeptValues(RuleRunner runner)
{
    /// <summary>The bit of all that nobody tells of.</summary>
    public const ulong Other = 1UL << Bits;

    /// <summary>All bits, for a change that may concern any value.</summary>
    public const ulong Anything = ulong.MaxValue;

    private const int Bits = 63;

    private readonly Dictionary<EntityId, OfOwner> _owners = [];
    private readonly Stack<OfOwner> _free = new();
    private readonly Dictionary<KeptName, ulong> _bitsOfValues = new(Bits);
    private readonly Dictionary<FactDefinition, ulong> _bitsOfFacts = new(Bits, ReferenceEqualityComparer.Instance);
    private readonly Dictionary<StatePart, ulong> _bitsOfParts = new(Bits);
    private int _nextBit;

    // By the place of the kind in the schema, the bits of all of its parts that were read. An array, since it is asked at each change of a state.
    private readonly ulong[] _readOfKinds = new ulong[runner.Schema.States.Kinds.Length];

    // When each bit last changed for everybody, and the last of them.
    private readonly long[] _changedForAll = new long[Bits];
    private long _lastChangeForAll;

    // Of what is being worked out, and for whom.
    private ulong _read;
    private EntityId _reader;

    /// <summary>Whether each kept value is also worked out anew, which throws if it has become another one. For tests.</summary>
    public bool ChecksAll { get; set; }

    /// <inheritdoc cref="DictionaryGrowth.GrowAhead"/>
    public bool GrowAhead() => _owners.GrowAhead();

    /// <summary>Notes that what is being worked out depends on something that nobody tells of.</summary>
    public void NoteOtherRead() => _read |= Other;

    /// <summary>Notes that what is being worked out depends on a fact.</summary>
    public void NoteFactRead(FactDefinition fact, EntityId of)
    {
        if (_reader != default)
        {
            _read |= IsFollowed(of) ? BitOf(_bitsOfFacts, fact) : Other;
        }
    }

    /// <summary>Notes that what is being worked out depends on a part of a state.</summary>
    public void NotePartRead(StateKind kind, DefinitionId part, EntityId of)
    {
        if (_reader == default)
        {
            return;
        }
        if (!IsFollowed(of))
        {
            _read |= Other;
            return;
        }
        ulong bit = BitOf(_bitsOfParts, new StatePart(kind, part));
        _readOfKinds[kind.Index] |= bit;
        _read |= bit;
    }

    // Nobody tells the reader of a change of others.
    private bool IsFollowed(EntityId of) => of == _reader || of == runner.World;

    /// <summary>Begins to note what is read for somebody, until <see cref="EndReading"/>.</summary>
    public (EntityId Reader, ulong Read) BeginReading(EntityId reader)
    {
        (EntityId, ulong) outer = (_reader, _read);
        (_reader, _read) = (reader, 0);
        return outer;
    }

    /// <summary>What was read since <see cref="BeginReading"/>, which also counts for what is being worked out around it.</summary>
    public ulong EndReading((EntityId Reader, ulong Read) outer)
    {
        ulong read = _read;
        // Nobody tells one of a change of the other.
        _read = outer.Read | (outer.Reader == _reader ? read : Other);
        _reader = outer.Reader;
        return read;
    }

    /// <summary>The bit of a fact, or 0 if nothing that is kept has read it.</summary>
    public ulong BitOf(FactDefinition fact) => _bitsOfFacts.GetValueOrDefault(fact);

    /// <summary>The bit of a part of a state, or 0 if nothing that is kept has read it.</summary>
    public ulong BitOf(StateKind kind, DefinitionId part) => _bitsOfParts.GetValueOrDefault(new StatePart(kind, part));

    /// <summary>The bits of all parts of a state, or 0 if nothing that is kept has read one.</summary>
    public ulong BitsOf(StateKind kind) => _readOfKinds[kind.Index];

    /// <summary>The bit of a value, or 0 if it was never worked out.</summary>
    public ulong BitOf(DefinitionId name) => _bitsOfValues.GetValueOrDefault(new KeptName(name, null));

    /// <summary>Forgets the values of somebody that read what has changed. A change of the world is one for everybody.</summary>
    public void Forget(EntityId owner, ulong changed)
    {
        if (owner == runner.World)
        {
            _lastChangeForAll++;
            for (int bit = 0; bit < Bits; bit++)
            {
                if ((changed & (1UL << bit)) != 0)
                {
                    _changedForAll[bit] = _lastChangeForAll;
                }
            }
        }
        if (_owners.TryGetValue(owner, out OfOwner? kept))
        {
            kept.Changed |= changed;
        }
    }

    public void Forget(EntityId owner)
    {
        if (_owners.Remove(owner, out OfOwner? kept))
        {
            kept.Values.Clear();
            _free.Push(kept);
        }
    }

    /// <summary>A value of somebody by its name.</summary>
    public double Get<TState>(EntityId owner, DefinitionId name, TState state, Func<TState, double> workOut) => Get(owner, new KeptName(name, null), state, workOut);

    /// <summary>The maximum of an amount of somebody.</summary>
    public double GetMaximum<TState>(EntityId owner, Amount amount, TState state, Func<TState, double> workOut) => Get(owner, new KeptName(default, amount), state, workOut);

    private double Get<TState>(EntityId owner, KeptName name, TState state, Func<TState, double> workOut)
    {
        // Nothing would forget what was kept for somebody who is gone.
        if (!runner.HasSettledValues || !runner.Store.Exists(owner))
        {
            return workOut(state);
        }
        OfOwner kept = Of(owner);
        bool isKept = kept.Values.TryGetValue(name, out Kept before);
        if (isKept && !ChecksAll)
        {
            _read |= _reader == owner ? before.Read : Other;
            return before.Value;
        }
        (EntityId, ulong) outer = BeginReading(owner);
        double value;
        try
        {
            value = workOut(state);
            if ((_read & Other) == 0)
            {
                _read |= BitOf(_bitsOfValues, name);
                kept.Values[name] = new(value, _read);
            }
        }
        finally
        {
            EndReading(outer);
        }
        return !isKept || before.Value.Equals(value) ? value
            : throw new QuestionException($"The value '{name.Maximum?.ToString() ?? name.Value.Value}' of {owner} was kept as {before.Value} and is {value}.");
    }

    private ulong BitOf<T>(Dictionary<T, ulong> bits, T read)
        where T : notnull
    {
        if (!bits.TryGetValue(read, out ulong bit))
        {
            bits.Add(read, bit = 1UL << _nextBit);
            _nextBit = (_nextBit + 1) % Bits;
        }
        return bit;
    }

    private OfOwner Of(EntityId owner)
    {
        if (!_owners.TryGetValue(owner, out OfOwner? kept))
        {
            if (_free.Count == 0)
            {
                AddFree();
            }
            kept = _free.Pop();
            (kept.Changed, kept.SeenForAll) = (0, _lastChangeForAll);
            _owners.Add(owner, kept);
        }
        if (kept.SeenForAll != _lastChangeForAll)
        {
            for (int bit = 0; bit < Bits; bit++)
            {
                kept.Changed |= _changedForAll[bit] > kept.SeenForAll ? 1UL << bit : 0;
            }
            kept.SeenForAll = _lastChangeForAll;
        }
        if (kept.Changed == Anything)
        {
            kept.Values.Clear();
            kept.Changed = 0;
        }
        else if (kept.Changed != 0)
        {
            foreach ((KeptName name, Kept value) in kept.Values)
            {
                if ((value.Read & kept.Changed) != 0)
                {
                    kept.Values.Remove(name);
                }
            }
            kept.Changed = 0;
        }
        return kept;
    }

    // Several at once, since there can be one owner more than ever before at any time.
    private void AddFree()
    {
        int count = Math.Clamp(_owners.Count, 1, 64);
        // Room to take back every one, so that a return never grows the stack.
        _free.EnsureCapacity(_owners.Count + count);
        for (int index = 0; index < count; index++)
        {
            _free.Push(new OfOwner());
        }
    }

    // Either a value or the maximum of an amount, which may be called the same.
    private readonly record struct KeptName(DefinitionId Value, Amount? Maximum);

    private readonly record struct StatePart(StateKind Kind, DefinitionId Part);

    private readonly record struct Kept(double Value, ulong Read);

    private sealed class OfOwner
    {
        /// <summary>What has changed since the values were last asked for.</summary>
        public ulong Changed { get; set; }

        public long SeenForAll { get; set; }

        public Dictionary<KeptName, Kept> Values { get; } = new(4);
    }
}
