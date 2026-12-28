// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>A set of entities with a value for each.</summary>
internal sealed class StateSet<T> : EntitySet
    where T : struct
{
    private T[] _values = [];

    public bool TryGet(EntityId entity, out T value)
    {
        int index = IndexOf(entity);
        value = index < 0 ? default : _values[index];
        return index >= 0;
    }

    /// <summary>Sets the value of an entity, which is added when it is not in the set.</summary>
    public void Set(EntityId entity, in T value)
    {
        Add(entity);
        _values[IndexOf(entity)] = value;
        Changes++;
    }

    protected override bool TryResizeValues(int capacity)
    {
        if (_values.Length >= capacity)
        {
            return false;
        }
        Array.Resize(ref _values, capacity);
        return true;
    }

    protected override void MoveValue(int from, int to) => _values[to] = _values[from];

    protected override void ClearValue(int index) => _values[index] = default;
}
