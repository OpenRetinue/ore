// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>The claims of one kind that count, by what they are held on and in their order. The storage has them in no particular
/// order.</summary>
internal class ClaimIndex
{
    private readonly Dictionary<EntityId, List<HeldClaim>> _held = [];
    private readonly Stack<List<HeldClaim>> _free = [];

    public ReadOnlySpan<HeldClaim> Of(EntityId target) => CollectionsMarshal.AsSpan(_held.GetValueOrDefault(target));

    /// <inheritdoc cref="DictionaryGrowth.GrowAhead"/>
    public virtual bool GrowAhead() => _held.GrowAhead();

    /// <returns>Where it is among those of its target.</returns>
    public virtual int Add(EntityStore store, EntityId claim, EntityId target, in HeldClaim held)
    {
        if (!_held.TryGetValue(target, out List<HeldClaim>? claims))
        {
            _held.Add(target, claims = _free.TryPop(out List<HeldClaim>? free) ? free : []);
        }
        int place = claims.Count;
        while (place > 0 && claims[place - 1].Order > held.Order)
        {
            place--;
        }
        claims.Insert(place, held);
        return place;
    }

    /// <returns>Where it was, or -1 if it did not count.</returns>
    public virtual int Remove(EntityId target, EntityId rule)
    {
        if (!_held.TryGetValue(target, out List<HeldClaim>? claims))
        {
            return -1;
        }
        for (int place = 0; place < claims.Count; place++)
        {
            if (claims[place].Rule == rule)
            {
                claims.RemoveAt(place);
                if (claims.Count == 0)
                {
                    _held.Remove(target);
                    _free.Push(claims);
                }
                return place;
            }
        }
        return -1;
    }
}

/// <inheritdoc/>
internal sealed class ClaimIndex<T>(StateKind<T> kind) : ClaimIndex
    where T : struct
{
    private readonly Dictionary<EntityId, List<T>> _values = [];
    private readonly Stack<List<T>> _freeValues = [];

    public ReadOnlySpan<T> ValuesOf(EntityId target) => CollectionsMarshal.AsSpan(_values.GetValueOrDefault(target));

    /// <summary>Gives a claim another value, at its place among those of its target.</summary>
    public void Change(EntityId target, int place, in T value) => _values[target][place] = value;

    public override bool GrowAhead() => base.GrowAhead() || _values.GrowAhead();

    public override int Add(EntityStore store, EntityId claim, EntityId target, in HeldClaim held)
    {
        int place = base.Add(store, claim, target, held);
        if (!_values.TryGetValue(target, out List<T>? values))
        {
            _values.Add(target, values = _freeValues.TryPop(out List<T>? free) ? free : []);
        }
        values.Insert(place, store.Get(claim, kind));
        return place;
    }

    public override int Remove(EntityId target, EntityId rule)
    {
        int place = base.Remove(target, rule);
        if (place >= 0)
        {
            List<T> values = _values[target];
            values.RemoveAt(place);
            if (values.Count == 0)
            {
                _values.Remove(target);
                _freeValues.Push(values);
            }
        }
        return place;
    }
}
