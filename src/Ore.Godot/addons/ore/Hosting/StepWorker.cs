// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>Takes one step at a time on a thread of its own, while the thread that began it does something else.</summary>
internal sealed class StepWorker : IDisposable
{
    // As much as the main thread has, on which steps run otherwise.
    private const int StackBytes = 8 << 20;

    private readonly SemaphoreSlim _begun = new(0);
    private readonly ManualResetEventSlim _ended = new(initialState: true);
    private Thread? _thread;
    private World? _world;
    private Exception? _error;
    private TimeSpan _taken;
    private TimeSpan _waited;

    /// <summary>Begins a step of a world. The one before has ended.</summary>
    public void Begin(World world)
    {
        if (_thread is null)
        {
            _thread = new Thread(Run, StackBytes) { IsBackground = true, Name = "ORE step" };
            _thread.Start();
        }
        (_world, _error, _waited) = (world, null, default);
        _ended.Reset();
        _begun.Release();
    }

    /// <summary>Waits until the step has ended. Within the step it returns at once.</summary>
    public void Wait()
    {
        if (_ended.IsSet || Thread.CurrentThread == _thread)
        {
            return;
        }
        long began = Stopwatch.GetTimestamp();
        _ended.Wait();
        _waited += Stopwatch.GetElapsedTime(began);
    }

    /// <summary>Refuses a read of the world by another thread than that of the step while it runs.</summary>
    /// <exception cref="InvalidOperationException">The step runs, and it is not its thread that reads.</exception>
    public void ThrowIfReadBesideStep()
    {
        if (_ended.IsSet || Thread.CurrentThread == _thread)
        {
            return;
        }
        throw new InvalidOperationException(
            $"A {nameof(WorldView)} was read while a step runs on another thread, see {nameof(WorldHost)}.{nameof(WorldHost.StepsWhileDrawing)}. Somebody has kept it. Keep the {nameof(World)} "
            + $"instead, and take {nameof(World)}.{nameof(World.View)} each time that you read, which waits for the step.");
    }

    /// <summary>Waits until the step has ended, and throws what it threw.</summary>
    public DrawnStep Finish()
    {
        Wait();
        if (_error is { } error)
        {
            ExceptionDispatchInfo.Throw(error);
        }
        return new(_taken, _waited);
    }

    /// <summary>Ends the thread after its step. Another step begins another thread.</summary>
    public void Dispose()
    {
        if (_thread is not { } thread)
        {
            return;
        }
        Wait();
        _world = null;
        _begun.Release();
        thread.Join();
        _thread = null;
    }

    private void Run()
    {
        while (true)
        {
            _begun.Wait();
            if (_world is not { } world)
            {
                return;
            }
            long began = Stopwatch.GetTimestamp();
            try
            {
                world.Step();
            }
            catch (Exception error)
            {
                _error = error;
            }
            _taken = Stopwatch.GetElapsedTime(began);
            _ended.Set();
        }
    }
}
