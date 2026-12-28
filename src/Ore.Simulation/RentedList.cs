// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>A list that is given back when it is disposed, so that asking about a few things in step code leaves no garbage. Use it
/// in a <c>using</c> and keep nothing of it after the scope; each thread has its own.</summary>
public readonly ref struct RentedList<T>
{
    [ThreadStatic]
    private static Stack<List<T>>? _free;

    /// <summary>Takes an empty list, or makes one when none is free.</summary>
    public RentedList() => List = (_free ??= []).TryPop(out List<T>? free) ? free : [];

    /// <summary>The list, empty when rented.</summary>
    public List<T> List { get; }

    /// <summary>Clears the list and gives it back.</summary>
    public void Dispose()
    {
        // One made with default has no list, and one disposed twice must not be handed out twice.
        if (List is null || _free!.Contains(List))
        {
            return;
        }
        List.Clear();
        _free.Push(List);
    }
}
