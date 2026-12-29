// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;

namespace Ore.Content;

/// <summary>Tells how far a load is and what it has taken, and keeps the functions of the game apart. It is for the thread that loads, except <see cref="Enter"/>.</summary>
/// <param name="progress">Is told.</param>
public sealed class LoadReport(IProgress<LoadProgress> progress)
{
    // Every project below src has it, see Directory.Build.props.
    private const string Mark = "OreModule";

    // For which report this thread is in a function of the game, so that one inside another is not counted twice.
    [ThreadStatic]
    private static LoadReport? _entered;

    private readonly ConcurrentDictionary<Assembly, bool> _areOfGame = [];
    private LoadStage _stage;
    private int _of;
    private (long Ticks, long Bytes) _began;
    private long _told;
    private long _timeInGame;
    private long _bytesInGame;

    /// <summary>Begins a stage and tells that nothing of it is done.</summary>
    /// <param name="stage">The stage.</param>
    /// <param name="of">How many parts it has.</param>
    public void Begin(LoadStage stage, int of)
    {
        (_stage, _of, _timeInGame, _bytesInGame) = (stage, of, 0, 0);
        _began = (_told = Now(), GC.GetTotalAllocatedBytes());
        Tell(0, null, TimeSpan.Zero);
    }

    /// <summary>Tells how many parts of the stage are done.</summary>
    /// <param name="done">How many.</param>
    /// <param name="part">What the last of them is called, see <see cref="LoadProgress.Part"/>.</param>
    /// <param name="took">How long it took, or null for the time since the last call.</param>
    public void Tell(int done, string? part, TimeSpan? took = null)
    {
        TimeSpan sinceLast = TimeSince(_told);
        _told = Now();
        progress.Report(new(_stage, done, _of)
        {
            Part = part,
            PartTook = took ?? sinceLast,
            Took = new(TimeSince(_began.Ticks), GC.GetTotalAllocatedBytes() - _began.Bytes),
            InGame = new(new TimeSpan(_timeInGame), _bytesInGame),
        });
    }

    /// <summary>Counts what follows on this thread, until the answer is disposed, for the game if the code is the game's. Several threads can do so at once.</summary>
    /// <param name="code">Where the function comes from that is about to be called.</param>
    public Scope Enter(Assembly code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (_entered == this || !_areOfGame.GetOrAdd(code, static one => !one.GetCustomAttributes<AssemblyMetadataAttribute>().Any(static mark => mark.Key == Mark)))
        {
            return default;
        }
        _entered = this;
        return new Scope(this, Now(), GC.GetAllocatedBytesForCurrentThread());
    }

    private void Leave(long began, long bytes)
    {
        _entered = null;
        Interlocked.Add(ref _timeInGame, TimeSince(began).Ticks);
        Interlocked.Add(ref _bytesInGame, GC.GetAllocatedBytesForCurrentThread() - bytes);
    }

#pragma warning disable RS0030 // Content loads before any step, and nothing that is measured changes what is loaded.
    internal static long Now() => Stopwatch.GetTimestamp();

    internal static TimeSpan TimeSince(long began) => Stopwatch.GetElapsedTime(began);
#pragma warning restore RS0030

    /// <summary>A call of a function, which ends when this is disposed.</summary>
    public readonly record struct Scope : IDisposable
    {
        private readonly LoadReport? _report;
        private readonly long _began;
        private readonly long _bytes;

        internal Scope(LoadReport report, long began, long bytes) => (_report, _began, _bytes) = (report, began, bytes);

        /// <inheritdoc/>
        public void Dispose() => _report?.Leave(_began, _bytes);
    }
}
