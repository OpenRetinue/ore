// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Arrays that are used again, each of exactly the length that was asked for.</summary>
internal sealed class ArrayStock<T>
{
    private readonly List<Stack<T[]>> _free = [];

    public T[] Rent(int length) =>
        length == 0 ? [] : length < _free.Count && _free[length].TryPop(out T[]? free) ? free : new T[length];

    /// <summary>Takes back an array of which nobody keeps anything.</summary>
    public void Return(T[] array)
    {
        if (array.Length == 0)
        {
            return;
        }
        while (_free.Count <= array.Length)
        {
            _free.Add(new());
        }
        Array.Clear(array);
        _free[array.Length].Push(array);
    }
}
