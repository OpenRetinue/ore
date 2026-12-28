// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>
/// When the values of one kind fall due. Each time that is set is taken once, and what is due on the same tick comes in
/// the order in which its entities were created.
/// </summary>
/// <remarks>The queue keeps times that were changed or cleared since. They are skipped when their turn comes, and dropped
/// when they outnumber the others.</remarks>
internal sealed class DueTimes<T>(Func<T, long?> dueTick)
    where T : struct
{
    private const int SparePlaces = 64;

    private readonly Dictionary<DueEntry, long> _ticks = [];
    private readonly PriorityQueue<DueEntry, (long Tick, ulong Entity, ulong Key)> _queue = new();

    /// <summary>Sets the time of an entry from its value, in place of the one it had.</summary>
    public void Set(DueEntry entry, in T value)
    {
        if (dueTick(value) is not { } tick)
        {
            Clear(entry);
            return;
        }
        if (_ticks.TryGetValue(entry, out long old) && old == tick)
        {
            return;
        }
        _ticks[entry] = tick;
        Enqueue(entry, tick);
        DropOldTimes();
    }

    public void Clear(DueEntry entry) => _ticks.Remove(entry);

    /// <inheritdoc cref="DictionaryGrowth.GrowAhead"/>
    public bool GrowAhead() => _ticks.GrowAhead();

    /// <summary>Whether an entry has a time that was not taken yet.</summary>
    public bool Contains(DueEntry entry) => _ticks.ContainsKey(entry);

    /// <summary>Sets the time of a value that was read from a save, unless it was taken before.</summary>
    /// <param name="entry">Whose value it is.</param>
    /// <param name="value">The value, which gives the time.</param>
    /// <param name="row">What <see cref="ValueForm{T}.WriteRow"/> wrote. A kind that had no due times then did not write
    /// whether the time was taken, and it is set.</param>
    public void Restore(DueEntry entry, in T value, JsonElement row)
    {
        if (row.GetArrayLength() < 3 || row[2].GetBoolean())
        {
            Set(entry, value);
        }
    }

    /// <summary>Takes the next entry that is due at a tick or before it, and returns false when there is none.</summary>
    public bool TryTake(long tick, out DueEntry entry)
    {
        while (_queue.TryPeek(out entry, out (long Tick, ulong Entity, ulong Key) due) && due.Tick <= tick)
        {
            _queue.Dequeue();
            if (_ticks.TryGetValue(entry, out long current) && current == due.Tick)
            {
                _ticks.Remove(entry);
                return true;
            }
        }
        entry = default;
        return false;
    }

    private void Enqueue(DueEntry entry, long tick) => _queue.Enqueue(entry, (tick, entry.Entity.Value, entry.Key));

    private void DropOldTimes()
    {
        if (_queue.Count <= (2 * _ticks.Count) + SparePlaces)
        {
            return;
        }
        _queue.Clear();
        foreach ((DueEntry entry, long tick) in _ticks)
        {
            Enqueue(entry, tick);
        }
    }
}
