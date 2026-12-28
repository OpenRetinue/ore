// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>Arrays in which passes note what they will visit. A pass inside another one gets its own.</summary>
internal sealed class PassBuffers<T>
{
    private readonly Stack<T[]> _free = new();

    public T[] Rent(int count) =>
        _free.TryPop(out T[]? buffer) && buffer.Length >= count ? buffer : new T[Math.Max(16, count * 2)];

    public void Return(T[] buffer) => _free.Push(buffer);
}
