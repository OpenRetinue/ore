// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Work that many want to do at once goes in turns, the longest waiting first.</summary>
internal sealed partial class RuleRunner
{
    private readonly List<TurnQueue> _turnQueues = [];

    public bool TryTakeTurn(EntityId use, TurnKind kind)
    {
        while (_turnQueues.Count <= kind.Index)
        {
            _turnQueues.Add(new TurnQueue());
        }
        TurnQueue queue = _turnQueues[kind.Index];
        if (queue.Tick != Tick)
        {
            BeginTurns(queue, kind);
        }
        if (Store.TryGet(use, kind.Waits, out TurnWait wait))
        {
            if (queue.Chosen?.Remove(use) == true)
            {
                Store.Clear(use, kind.Waits);
                return true;
            }
            Store.Set(use, kind.Waits, wait with { AskedAt = Tick });
            return false;
        }
        if (queue.Left > 0)
        {
            queue.Left--;
            return true;
        }
        Store.Set(use, kind.Waits, new TurnWait(Tick, Tick));
        return false;
    }

    // Those who wait have their places before anybody else asks in this step.
    private void BeginTurns(TurnQueue queue, TurnKind kind)
    {
        (queue.Tick, queue.Left) = (Tick, kind.Least ?? _schema.Turns.Least);
        queue.Chosen?.Clear();
        if (Store.With(kind.Waits).Count == 0)
        {
            return;
        }
        using RentedList<(long Since, uint Owner, EntityId Use)> waiting = new();
        using RentedList<EntityId> gone = new();
        foreach (EntityId use in Store.With(kind.Waits))
        {
            TurnWait wait = Store.Get(use, kind.Waits);
            if (wait.AskedAt < Tick - 1)
            {
                gone.List.Add(use);
            }
            else
            {
                waiting.List.Add((wait.Since, OwnerOf(use).Serial, use));
            }
        }
        foreach (EntityId use in gone.List)
        {
            Store.Clear(use, kind.Waits);
        }
        waiting.List.Sort(static (one, other) =>
            one.Since != other.Since ? one.Since.CompareTo(other.Since)
            : one.Owner != other.Owner ? one.Owner.CompareTo(other.Owner)
            : one.Use.Serial.CompareTo(other.Use.Serial));
        long most = queue.Left;
        long longest = (long)Math.Round((double)_schema.Turns.MostSeconds * TicksPerSecond);
        for (int index = 0; index < waiting.List.Count; index++)
        {
            long left = Math.Max(1, waiting.List[index].Since + longest - Tick + 1);
            most = Math.Max(most, (index + left) / left);
        }
        int chosen = (int)Math.Min(most, waiting.List.Count);
        queue.Chosen ??= [];
        for (int index = 0; index < chosen; index++)
        {
            queue.Chosen.Add(waiting.List[index].Use);
        }
        queue.Left = (int)(most - chosen);
    }

    private sealed class TurnQueue
    {
        public long Tick { get; set; } = -1;

        /// <summary>How many more have their turn in this step.</summary>
        public int Left { get; set; }

        /// <summary>Those who have waited and have their turn in this step, once anybody has had to wait.</summary>
        public HashSet<EntityId>? Chosen { get; set; }
    }
}
