// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>
/// When things are removed that went to sleep or died: whatever leaves the awake world sleeps first, and is removed only after
/// the delay of its kind, so whoever comes back soon finds it as it was. A body that died goes after the delay of its own
/// kind, awake or not. All times are world time, which goes on while the thing sleeps.
/// </summary>
/// <remarks>What is placed by the content should be made again from the content when its ground wakes, unless it died.</remarks>
internal sealed class Departures
{
    private readonly Dictionary<EntityId, Departure> _scheduled = [];
    private readonly HashSet<EntityId> _changed = [];

    // Two of the same time go in the order in which they were made, whichever was scheduled first.
    private readonly PriorityQueue<Departure, (double At, ulong Who)> _queue = new();

    /// <summary>What is waiting to be removed, for a save.</summary>
    public IReadOnlyCollection<Departure> Scheduled => _scheduled.Values;

    internal bool IsScheduled(EntityId who) => _scheduled.ContainsKey(who);

    internal bool TryGet(EntityId who, out Departure departure) => _scheduled.TryGetValue(who, out departure);

    /// <summary>Finds those whose departure may be another since this was last asked, in the order in which they were made.</summary>
    internal void TakeChanged(List<EntityId> changed)
    {
        changed.Clear();
        changed.AddRange(_changed);
        changed.Sort(static (one, other) => one.Value.CompareTo(other.Value));
        _changed.Clear();
    }

    /// <summary>Lets the next <see cref="TakeChanged"/> find somebody again.</summary>
    internal void MarkChanged(EntityId who) => _changed.Add(who);

    /// <summary>Something went to sleep. It goes after <paramref name="delay"/>, unless it has died already.</summary>
    /// <param name="who">What sleeps.</param>
    /// <param name="delay">How long it sleeps before it is removed.</param>
    /// <param name="now">The time of the world, in seconds.</param>
    /// <param name="roll">From 0 to 1, from the world's random numbers.</param>
    public void Left(EntityId who, DepartureDelay delay, double now, double roll)
    {
        if (!IsWaiting(who, DepartureReason.Died))
        {
            Schedule(who, delay, now, roll, DepartureReason.Away);
        }
    }

    /// <summary>Something woke again before it went.</summary>
    public void Returned(EntityId who)
    {
        if (IsWaiting(who, DepartureReason.Away))
        {
            Forget(who);
        }
    }

    /// <summary>Something died. Whatever was waiting for it before is replaced.</summary>
    public void Died(EntityId who, DepartureDelay delay, double now, double roll)
    {
        Schedule(who, delay, now, roll, DepartureReason.Died);
    }

    /// <summary>Something that died was brought back. Whether it sleeps is to be told again with <see cref="Left"/>.</summary>
    public void Revived(EntityId who)
    {
        if (IsWaiting(who, DepartureReason.Died))
        {
            Forget(who);
        }
    }

    /// <summary>Something was removed another way.</summary>
    public void Forget(EntityId who)
    {
        if (_scheduled.Remove(who))
        {
            _changed.Add(who);
        }
    }

    /// <summary>Puts back what a save holds.</summary>
    /// <exception cref="ArgumentException">The same thing comes twice, or its time is no number.</exception>
    public void Restore(Departure departure)
    {
        if (!double.IsFinite(departure.At) || !_scheduled.TryAdd(departure.Who, departure))
        {
            throw new ArgumentException($"{departure} cannot be restored.", nameof(departure));
        }
        _changed.Add(departure.Who);
        _queue.Enqueue(departure, (departure.At, departure.Who.Value));
    }

    /// <summary>Finds the next that is due. Remove it with all that it carries, and call this again until it says no.</summary>
    public bool TryTakeDue(double now, out Departure due)
    {
        while (_queue.TryPeek(out Departure next, out (double At, ulong Who) order) && order.At <= now)
        {
            _queue.Dequeue();
            // What was cancelled or scheduled again stays in the queue until its time and is passed over then.
            if (_scheduled.TryGetValue(next.Who, out Departure current) && current == next)
            {
                Forget(next.Who);
                due = next;
                return true;
            }
        }
        due = default;
        return false;
    }

    private bool IsWaiting(EntityId who, DepartureReason reason) =>
        _scheduled.TryGetValue(who, out Departure waiting) && waiting.Reason == reason;

    private void Schedule(EntityId who, DepartureDelay delay, double now, double roll, DepartureReason reason)
    {
        if (delay.IsNever)
        {
            Forget(who);
            return;
        }
        Departure departure = new(who, now + delay.GetSeconds(roll), reason);
        _scheduled[who] = departure;
        _changed.Add(who);
        _queue.Enqueue(departure, (departure.At, who.Value));
    }
}
