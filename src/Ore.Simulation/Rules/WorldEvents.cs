// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>
/// Passes on what happened in a world to the game around it, for sounds, texts and whatever else shows it. It keeps all that a
/// rule can react to with <see cref="IReactTo{TEvent}"/>, the events of the game among it, as long as somebody listens to that
/// kind, until <see cref="Deliver"/> is called.
/// </summary>
/// <remarks>
/// Besides what rules are told, the game hears that a rule ends without ever having been awake, is renewed while it sleeps, or ends
/// after the one that attached it. Of one that sleeps from the start it hears <see cref="Attached"/> and <see cref="FellAsleep"/> at
/// once, and <see cref="Awoke"/> when the rule itself is told <see cref="Attached"/>. What waits is not in a save, and loading a world
/// tells nothing.
/// </remarks>
public sealed class WorldEvents
{
    private readonly RuleRunner _runner;
    private readonly Dictionary<Type, Kind> _kinds = [];

    // The kind of each event that waits, in the order in which they were told. Each kind has its own events in that order.
    private readonly Queue<Kind> _waiting = new();
    private bool _isDelivering;

    internal WorldEvents(RuleRunner runner) => _runner = runner;

    /// <summary>Whether something waits for <see cref="Deliver"/>.</summary>
    internal bool HasWaiting => _waiting.Count > 0;

    /// <summary>Has a handler called with each event of a kind that is told from now on. Handlers of the same kind are called in the
    /// order in which they were given.</summary>
    /// <param name="handler">Gets the event. The world is as it is now, and not as it was at that moment. It may ask the world for
    /// something, and what follows from that comes after what waits already.</param>
    /// <returns>Stops listening when it is disposed, also for what waits already.</returns>
    public IDisposable Listen<TEvent>(Action<WorldEvent<TEvent>> handler)
        where TEvent : struct
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!_kinds.TryGetValue(typeof(TEvent), out Kind? kind))
        {
            kind = new Kind<TEvent>();
            _kinds.Add(typeof(TEvent), kind);
        }
        return ((Kind<TEvent>)kind).Add(handler);
    }

    /// <summary>Calls the handlers with all that waits, in the order in which it was told. Call it after each step, since what ended
    /// can be read until the next one begins.</summary>
    /// <remarks>
    /// Called by a handler it does nothing, since the delivery under way goes on with what was added. What waits at the call is the
    /// first round, and what its handlers cause the next one. After <see cref="World.LongestChain"/> rounds an error is reported,
    /// and the rest waits for the next call. If a handler throws, the rest waits too, and that handler does not get the event again.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The world is in the middle of a step.</exception>
    public void Deliver()
    {
        _runner.ThrowIfRunning();
        if (_isDelivering)
        {
            return;
        }
        _isDelivering = true;
        try
        {
            for (int round = 0; _waiting.Count > 0; round++)
            {
                if (round == _runner.LongestChain)
                {
                    _runner.ReportError(
                        default, $"Events led to each other for {round} rounds, the last to '{_waiting.Peek().Name}'. The rest waits.");
                    return;
                }
                for (int left = _waiting.Count; left > 0; left--)
                {
                    _waiting.Peek().Deliver(_waiting);
                }
            }
        }
        finally
        {
            _isDelivering = false;
        }
    }

    internal void Note<TEvent>(EntityId target, EntityId rule, in TEvent happened)
        where TEvent : struct
    {
        if (_kinds.Count > 0
            && _kinds.TryGetValue(typeof(TEvent), out Kind? kind)
            && ((Kind<TEvent>)kind).TryAdd(new(_runner.Tick, target, rule, happened)))
        {
            _waiting.Enqueue(kind);
        }
    }

    private abstract class Kind
    {
        public abstract string Name { get; }

        /// <summary>Calls the handlers with the first event, which waits until all of them have been called.</summary>
        public abstract void Deliver(Queue<Kind> waiting);
    }

    private sealed class Kind<TEvent> : Kind
        where TEvent : struct
    {
        private readonly List<Listener> _listeners = [];
        private readonly Queue<WorldEvent<TEvent>> _events = new();

        // How many there were, with those that were delivered.
        private long _count;

        // The next listener for the first event, also after one that has thrown.
        private int _next;

        public override string Name => typeof(TEvent).Name;

        public Listener Add(Action<WorldEvent<TEvent>> handler)
        {
            Listener listener = new(this, handler, _count);
            _listeners.Add(listener);
            return listener;
        }

        public bool TryAdd(in WorldEvent<TEvent> happened)
        {
            if (_listeners.Count == 0)
            {
                return false;
            }
            _events.Enqueue(happened);
            _count++;
            return true;
        }

        public override void Deliver(Queue<Kind> waiting)
        {
            WorldEvent<TEvent> happened = _events.Peek();
            long number = _count - _events.Count;
            while (_next < _listeners.Count && _listeners[_next].First <= number)
            {
                _listeners[_next++].Handler(happened);
            }
            _next = 0;
            _events.Dequeue();
            waiting.Dequeue();
        }

        private void Remove(Listener listener)
        {
            int index = _listeners.IndexOf(listener);
            if (index < 0)
            {
                return;
            }
            _listeners.RemoveAt(index);
            if (index < _next)
            {
                _next--;
            }
        }

        /// <param name="kind">What it listens to.</param>
        /// <param name="handler">Gets the events.</param>
        /// <param name="first">The number of the first event that it gets.</param>
        public sealed class Listener(Kind<TEvent> kind, Action<WorldEvent<TEvent>> handler, long first) : IDisposable
        {
            private readonly Kind<TEvent> _kind = kind;

            public Action<WorldEvent<TEvent>> Handler { get; } = handler;

            public long First { get; } = first;

            public void Dispose() => _kind.Remove(this);
        }
    }
}
