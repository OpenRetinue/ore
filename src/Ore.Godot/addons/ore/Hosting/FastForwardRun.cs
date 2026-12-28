// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;

namespace Ore.Godot;

/// <summary>One fast-forward of a <see cref="WorldHost"/>: after each step it says whether another one is taken in this frame.</summary>
internal sealed class FastForwardRun(Func<World, FastForwardPace> follow, TimeSpan budget, int? stepsPerFrame)
{
    // The slowest of the last steps is taken for the length of the next one.
    private readonly TimeSpan[] _lastSteps = new TimeSpan[4];
    private int _steps;
    private int _stepsOfFrame;
    private ulong? _frame;
    private long _frameBegan;
    private long _stepBegan;

    public void BeginStep()
    {
        _stepBegan = Stopwatch.GetTimestamp();
        // A frame that took long has several ticks, which share its budget.
        if (_frame != Engine.GetProcessFrames())
        {
            (_frame, _frameBegan, _stepsOfFrame) = (Engine.GetProcessFrames(), _stepBegan, 0);
        }
    }

    public void EndStep()
    {
        _lastSteps[_steps++ % _lastSteps.Length] = Stopwatch.GetElapsedTime(_stepBegan);
        _stepsOfFrame++;
    }

    public FastForwardPace Follow(World world)
    {
        try
        {
            return follow(world);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            return FastForwardPace.Stop;
        }
    }

    public bool HasTimeForAnother() => stepsPerFrame is { } most ? _stepsOfFrame < most : Stopwatch.GetElapsedTime(_frameBegan) + _lastSteps.Max() <= budget;
}
