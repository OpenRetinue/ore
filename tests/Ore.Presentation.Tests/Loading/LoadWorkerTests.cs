// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Presentation.Loading;

namespace Ore.Presentation.Tests.Loading;

[TestClass]
public sealed class LoadWorkerTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly ManualResetEventSlim _gate = new(initialState: true);
    private readonly ManualResetEventSlim _started = new();
    private readonly List<string> _freed = [];
    private int _making;
    private int _made;
    private bool _heedsCancel = true;
    private bool _overlapped;

    public void Dispose()
    {
        _gate.Set();
        _gate.Dispose();
        _started.Dispose();
    }

    [TestMethod]
    public void TheMainThreadTakesWhatTheWorkerMade()
    {
        using LoadWorker<string, string, string> worker = Make();
        worker.Load("cellar", "cellar");

        Assert.AreEqual("cellar made", TakeWithin(worker, _ => true));
        Assert.AreEqual(0, worker.Pending);
    }

    [TestMethod]
    public void WhatNobodyWantsAnyMoreIsFreed()
    {
        using LoadWorker<string, string, string> worker = Make();
        worker.Load("cellar", "cellar");
        WaitUntil(() => Volatile.Read(ref _made) == 1);
        WaitUntil(() => !worker.TryTake(_ => false, out _, out _) && worker.Pending == 0);
        CollectionAssert.AreEqual(new List<string> { "cellar made" }, _freed);
    }

    [TestMethod]
    public void ACallerThatMakesItAloneWaitsForTheWorkerAndGetsNothingTwice()
    {
        _gate.Reset();
        using LoadWorker<string, string, string> worker = Make();
        worker.Load("cellar", "cellar");
        Assert.IsTrue(_started.Wait(Patience));

        worker.Supersede("cellar");

        Assert.AreEqual(0, Volatile.Read(ref _making));
        Assert.IsFalse(worker.IsOnItsWay("cellar"));
        Assert.IsFalse(worker.TryTake(_ => true, out _, out _));
        Assert.IsEmpty(_freed);
        Assert.IsFalse(_overlapped);
    }

    [TestMethod]
    public void ALoadAskedAgainAfterItWasSupersededIsTaken()
    {
        using LoadWorker<string, string, string> worker = Make();
        worker.Load("cellar", "old");
        worker.Supersede("cellar");
        worker.Load("cellar", "new");

        Assert.AreEqual("new made", TakeWithin(worker, _ => true));
    }

    [TestMethod]
    public void AFailureIsThrownOnTheMainThread()
    {
        using LoadWorker<string, string, string> worker = Make();
        worker.Load("cellar", "broken");

        Assert.ThrowsExactly<InvalidDataException>(() => TakeWithin(worker, _ => true));
        Assert.AreEqual(0, worker.Pending);
    }

    [TestMethod]
    public void DisposingFreesWhatWasNotTaken()
    {
        LoadWorker<string, string, string> worker = Make();
        worker.Load("cellar", "cellar");
        worker.Load("tower", "tower");
        WaitUntil(() => Volatile.Read(ref _made) == 2);

        worker.Dispose();

        CollectionAssert.AreEquivalent(new List<string> { "cellar made", "tower made" }, _freed);
        Assert.IsFalse(worker.TryTake(_ => true, out _, out _, waits: true));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AWorkerThatNeedsTheMainThreadGetsItWhileThatWaits(bool supersedes)
    {
        _gate.Reset();
        _heedsCancel = false;
        using LoadWorker<string, string, string> worker = Make(whileWaiting: _gate.Set);
        worker.Load("cellar", "cellar");
        Assert.IsTrue(_started.Wait(Patience));

        if (supersedes)
        {
            worker.Supersede("cellar");
        }

        Assert.AreEqual(!supersedes, worker.TryTake(_ => true, out _, out _, waits: true));
        Assert.AreEqual(1, _made);
    }

    [TestMethod]
    [DoNotParallelize]
    public void AWorkerThatDoesNotStopKeepsAnyOtherFromStarting()
    {
        _gate.Reset();
        _heedsCancel = false;
        LoadWorker<string, string, string> worker = Make(TimeSpan.FromMilliseconds(50));
        worker.Load("cellar", "cellar");
        Assert.IsTrue(_started.Wait(Patience));

        Assert.ThrowsExactly<AggregateException>(worker.Dispose);
        Assert.ThrowsExactly<InvalidOperationException>(() => Make());

        _gate.Set();
        WaitUntil(() =>
        {
            try
            {
                Make().Dispose();
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        });
    }

    private LoadWorker<string, string, string> Make(TimeSpan? stopWithin = null, Action? whileWaiting = null) =>
        new(MakeOne, made =>
        {
            lock (_freed)
            {
                _freed.Add(made);
            }
        }, stopWithin ?? Patience, whileWaiting: whileWaiting);

    private string MakeOne(string request, CancellationToken cancel)
    {
        if (Interlocked.Increment(ref _making) > 1)
        {
            _overlapped = true;
        }
        try
        {
            _started.Set();
            if (_heedsCancel)
            {
                _gate.Wait(cancel);
            }
            else
            {
                _gate.Wait(Patience, CancellationToken.None);
            }
            if (request == "broken")
            {
                throw new InvalidDataException(request);
            }
            Interlocked.Increment(ref _made);
            return request + " made";
        }
        finally
        {
            Interlocked.Decrement(ref _making);
        }
    }

    private static string TakeWithin(LoadWorker<string, string, string> worker, Predicate<string> isWanted)
    {
        string taken = "";
        WaitUntil(() => worker.TryTake(isWanted, out _, out taken));
        return taken;
    }

    private static void WaitUntil(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow + Patience;
        while (!condition())
        {
            Assert.IsLessThan(end, DateTime.UtcNow, "It did not happen in time.");
            Thread.Sleep(1);
        }
    }
}
