// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace Ore.Presentation.Loading;

/// <summary>
/// One thread that makes what is to be loaded, such as a region with what its parts need, while the main thread goes on. The
/// main thread owns all that is known about loads: what is on its way, what is still wanted and which load is the latest. The
/// worker only turns a request into a result. The only thing both threads touch is the claim of a request, which one of them
/// wins: the worker to make it, or the main thread to skip it.
/// </summary>
/// <typeparam name="TKey">What is loaded, such as the name of a region.</typeparam>
/// <typeparam name="TRequest">What the worker needs to make it.</typeparam>
/// <typeparam name="TResult">What it makes.</typeparam>
public sealed class LoadWorker<TKey, TRequest, TResult> : IDisposable
    where TKey : notnull
{
    private const int Waiting = 0;
    private const int Making = 1;
    private const int Skipped = 2;
    private static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(10);

    private sealed class Ticket(TKey key, TRequest request, long generation) : IDisposable
    {
        public readonly TKey Key = key;
        public readonly TRequest Request = request;
        public readonly long Generation = generation;
        public readonly CancellationTokenSource Cancel = new();
        public readonly ManualResetEventSlim Finished = new(initialState: false, spinCount: 0);
        public int Claim;

        public void Dispose()
        {
            Cancel.Dispose();
            Finished.Dispose();
        }
    }

    private sealed record Result(Ticket Ticket, bool IsMade, TResult? Made, ExceptionDispatchInfo? Failed);

    private readonly Func<TRequest, CancellationToken, TResult> _make;
    private readonly Action<TResult> _discard;
    private readonly TimeSpan _stopWithin;
    private readonly Action? _whileWaiting;
    private readonly BlockingCollection<Ticket> _requests = [];
    private readonly ConcurrentQueue<Result> _results = [];

    // No wait here spins first, as that of a BlockingCollection does: a thread that spins gives up its turn again and again, and on a busy machine it came back after 300 ms in place of 10.
    private readonly AutoResetEvent _hasResult = new(false);
    private readonly Thread _worker;
    private readonly Dictionary<TKey, long> _generations = [];
    private readonly Dictionary<TKey, List<Ticket>> _onTheirWay = [];
    private bool _disposed;

    /// <param name="make">Makes a result on the worker. It only reads what does not change meanwhile, and stops with an
    /// <see cref="OperationCanceledException"/> when its token says so. If it fails halfway, it frees what it made.</param>
    /// <param name="discard">Frees a result that nobody took, on the main thread.</param>
    /// <param name="stopWithin">How long the main thread waits for the worker to finish a result it is making, or to stop.</param>
    /// <param name="name">The name of the thread, for debuggers and profilers.</param>
    /// <param name="whileWaiting">Called on the main thread again and again while it waits for the worker, to do what the worker may be waiting
    /// for. It asks nothing of this object.</param>
    /// <exception cref="InvalidOperationException">A worker that was disposed before did not stop.</exception>
    public LoadWorker(
        Func<TRequest, CancellationToken, TResult> make, Action<TResult> discard, TimeSpan stopWithin, string name = "Loading", Action? whileWaiting = null)
    {
        ArgumentNullException.ThrowIfNull(make);
        ArgumentNullException.ThrowIfNull(discard);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(stopWithin, TimeSpan.Zero);
        AbandonedWorkers.ThrowIfAnyRuns();
        _make = make;
        _discard = discard;
        _stopWithin = stopWithin;
        _whileWaiting = whileWaiting;
        _worker = new Thread(Work) { Name = name, IsBackground = true };
        _worker.Start();
    }

    /// <summary>How many requests are on their way, or finished and not yet taken.</summary>
    public int Pending { get; private set; }

    /// <summary>How often loads of <paramref name="key"/> were superseded. A result asked for under an older one is dropped.</summary>
    public long GetGeneration(TKey key) => _generations.GetValueOrDefault(key);

    /// <summary>Whether a load of <paramref name="key"/> of its latest generation is on its way and not cancelled.</summary>
    public bool IsOnItsWay(TKey key)
    {
        if (_onTheirWay.TryGetValue(key, out List<Ticket>? tickets))
        {
            long generation = GetGeneration(key);
            foreach (Ticket ticket in tickets)
            {
                if (ticket.Generation == generation && !ticket.Cancel.IsCancellationRequested)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Asks the worker to make <paramref name="key"/>.</summary>
    /// <exception cref="InvalidOperationException">It is on its way already.</exception>
    public void Load(TKey key, TRequest request)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsOnItsWay(key))
        {
            throw new InvalidOperationException($"'{key}' is on its way already.");
        }
        Ticket ticket = new(key, request, GetGeneration(key));
        if (!_onTheirWay.TryGetValue(key, out List<Ticket>? tickets))
        {
            tickets = [];
            _onTheirWay.Add(key, tickets);
        }
        tickets.Add(ticket);
        Pending++;
        _requests.Add(ticket);
    }

    /// <summary>
    /// Drops every load of <paramref name="key"/> on its way, so that the caller can make it at once, such as under a loading
    /// screen. Waits only for one that the worker is making, so two never make the same thing at the same time.
    /// </summary>
    /// <exception cref="TimeoutException">Making it did not stop in time, since it does not heed its token.</exception>
    public void Supersede(TKey key)
    {
        _generations[key] = GetGeneration(key) + 1;
        if (!_onTheirWay.TryGetValue(key, out List<Ticket>? tickets))
        {
            return;
        }
        foreach (Ticket ticket in tickets)
        {
            if (Cancel(ticket) && !IsDoneInTime(ticket.Finished.Wait))
            {
                throw new TimeoutException($"Making '{key}' did not stop within {_stopWithin}.");
            }
        }
    }

    /// <summary>Cancels every load on its way that is not wanted any more.</summary>
    public void CancelUnwanted(Predicate<TKey> isWanted)
    {
        ArgumentNullException.ThrowIfNull(isWanted);
        foreach ((TKey key, List<Ticket> tickets) in _onTheirWay)
        {
            if (!isWanted(key))
            {
                foreach (Ticket ticket in tickets)
                {
                    Cancel(ticket);
                }
            }
        }
    }

    /// <summary>
    /// Takes one finished result that is still wanted, and frees those passed over. Take at most one a frame if adding it is
    /// what costs time.
    /// </summary>
    /// <param name="isWanted">Whether a load is still wanted.</param>
    /// <param name="key">What was loaded.</param>
    /// <param name="result">What was made of it.</param>
    /// <param name="waits">Whether to wait for the worker until there is such a result, or nothing is on its way any more.</param>
    /// <returns>Whether there was one. There is none after <see cref="Dispose"/>.</returns>
    /// <exception cref="Exception">Whatever making a result threw is thrown again here, on the main thread.</exception>
    public bool TryTake(Predicate<TKey> isWanted, out TKey key, out TResult result, bool waits = false)
    {
        ArgumentNullException.ThrowIfNull(isWanted);
        while (!_disposed && TryReceive(waits, out Result? finished))
        {
            Ticket ticket = finished.Ticket;
            Received(ticket);
            if (finished.Failed is { } failed)
            {
                ticket.Dispose();
                failed.Throw();
            }
            bool wanted = finished.IsMade
                && !ticket.Cancel.IsCancellationRequested
                && ticket.Generation == GetGeneration(ticket.Key)
                && isWanted(ticket.Key);
            ticket.Dispose();
            if (wanted)
            {
                key = ticket.Key;
                result = finished.Made!;
                return true;
            }
            if (finished.IsMade)
            {
                _discard(finished.Made!);
            }
        }
        key = default!;
        result = default!;
        return false;
    }

    /// <summary>Cancels all, waits for the worker to stop, and frees every result it left.</summary>
    /// <exception cref="AggregateException">Results failed or could not be freed, or the worker did not stop in time. Then no
    /// other worker can be made while it runs.</exception>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        foreach (List<Ticket> tickets in _onTheirWay.Values)
        {
            foreach (Ticket ticket in tickets)
            {
                Cancel(ticket);
            }
        }
        _requests.CompleteAdding();
        bool stopped = IsDoneInTime(_worker.Join);
        List<Exception> errors = [];
        while (_results.TryDequeue(out Result? finished))
        {
            Received(finished.Ticket);
            finished.Ticket.Dispose();
            try
            {
                finished.Failed?.Throw();
                if (finished.IsMade)
                {
                    _discard(finished.Made!);
                }
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }
        if (stopped)
        {
            _requests.Dispose();
            _hasResult.Dispose();
        }
        else
        {
            AbandonedWorkers.Add(_worker);
            errors.Add(new TimeoutException($"The worker did not stop within {_stopWithin}, with {Pending} loads left to it."));
        }
        if (errors.Count > 0)
        {
            throw new AggregateException("Loads failed or could not be freed when the worker was disposed.", errors);
        }
    }

    private bool TryReceive(bool waits, [NotNullWhen(true)] out Result? finished)
    {
        while (!_results.TryDequeue(out finished))
        {
            if (!waits || Pending == 0)
            {
                return false;
            }
            if (!_hasResult.WaitOne(Slice))
            {
                _whileWaiting?.Invoke();
            }
        }
        return true;
    }

    private bool IsDoneInTime(Func<TimeSpan, bool> wait)
    {
        for (TimeSpan waited = TimeSpan.Zero; waited < _stopWithin; waited += Slice)
        {
            if (wait(Slice))
            {
                return true;
            }
            _whileWaiting?.Invoke();
        }
        return false;
    }

    // Whether the worker is making it, so that the caller may wait for it.
    private static bool Cancel(Ticket ticket)
    {
        ticket.Cancel.Cancel();
        return Interlocked.CompareExchange(ref ticket.Claim, Skipped, Waiting) == Making;
    }

    private void Received(Ticket ticket)
    {
        List<Ticket> tickets = _onTheirWay[ticket.Key];
        tickets.Remove(ticket);
        if (tickets.Count == 0)
        {
            _onTheirWay.Remove(ticket.Key);
        }
        Pending--;
    }

    private void Work()
    {
        foreach (Ticket ticket in _requests.GetConsumingEnumerable())
        {
            bool isMade = false;
            TResult? made = default;
            ExceptionDispatchInfo? failed = null;
            if (Interlocked.CompareExchange(ref ticket.Claim, Making, Waiting) == Waiting)
            {
                try
                {
                    made = _make(ticket.Request, ticket.Cancel.Token);
                    isMade = true;
                }
                catch (OperationCanceledException) when (ticket.Cancel.IsCancellationRequested)
                {
                }
#pragma warning disable CA1031 // Whatever it was, the main thread throws it again.
                catch (Exception error)
#pragma warning restore CA1031
                {
                    failed = ExceptionDispatchInfo.Capture(error);
                }
            }
            // In this order: once the result is queued, the main thread may take it and dispose of the ticket.
            ticket.Finished.Set();
            _results.Enqueue(new Result(ticket, isMade, made, failed));
            _hasResult.Set();
        }
    }
}
