// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Reflection;

namespace Ore.Content;

/// <summary>Tells how far a load is and what it has taken, and keeps the functions of the game apart. It is for the thread that loads.</summary>
/// <param name="progress">Is told.</param>
public sealed class LoadReport(IProgress<LoadProgress> progress)
{
    // Every project below src has it, see Directory.Build.props.
    private const string Mark = "OreModule";

    private readonly Dictionary<Assembly, bool> _areOfGame = [];
    private LoadStage _stage;
    private int _of;
    private (long Ticks, long Bytes) _began;
    private (long Ticks, long Bytes) _entered;
    private (long Ticks, long Bytes) _inGame;
    private int _depth;

    /// <summary>Begins a stage and tells that nothing of it is done.</summary>
    /// <param name="stage">The stage.</param>
    /// <param name="of">How many parts it has.</param>
    public void Begin(LoadStage stage, int of)
    {
        (_stage, _of, _inGame) = (stage, of, default);
        _began = (Now(), GC.GetTotalAllocatedBytes());
        Tell(0);
    }

    /// <summary>Tells how many parts of the stage are done.</summary>
    public void Tell(int done) => progress.Report(new(_stage, done, _of)
    {
        Took = Cost(Now() - _began.Ticks, GC.GetTotalAllocatedBytes() - _began.Bytes),
        InGame = Cost(_inGame.Ticks, _inGame.Bytes),
    });

    /// <summary>Counts what follows, until the answer is disposed, for the game if the code is the game's.</summary>
    /// <param name="code">Where the function comes from that is about to be called.</param>
    public Scope Enter(Assembly code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (!_areOfGame.TryGetValue(code, out bool isOfGame))
        {
            _areOfGame.Add(code, isOfGame = !code.GetCustomAttributes<AssemblyMetadataAttribute>().Any(static one => one.Key == Mark));
        }
        if (!isOfGame)
        {
            return default;
        }
        if (_depth++ == 0)
        {
            _entered = (Now(), GC.GetAllocatedBytesForCurrentThread());
        }
        return new Scope(this);
    }

    private void Leave()
    {
        if (--_depth == 0)
        {
            _inGame.Ticks += Now() - _entered.Ticks;
            _inGame.Bytes += GC.GetAllocatedBytesForCurrentThread() - _entered.Bytes;
        }
    }

#pragma warning disable RS0030 // Content loads before any step, and nothing that is measured changes what is loaded.
    private static long Now() => Stopwatch.GetTimestamp();

    private static LoadCost Cost(long ticks, long bytes) => new(Stopwatch.GetElapsedTime(0, ticks), bytes);
#pragma warning restore RS0030

    /// <summary>A call of a function, which ends when this is disposed.</summary>
    public readonly record struct Scope : IDisposable
    {
        private readonly LoadReport? _report;

        internal Scope(LoadReport report) => _report = report;

        /// <inheritdoc/>
        public void Dispose() => _report?.Leave();
    }
}
