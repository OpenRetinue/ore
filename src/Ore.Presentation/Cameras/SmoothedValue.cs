// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Cameras;

/// <summary>
/// A number that follows another like a weight on a spring that does not swing. Its speed never jumps, and how it moves does not
/// depend on the length of the frames, also while the other one moves.
/// </summary>
internal struct SmoothedValue
{
    public float Value { get; private set; }

    /// <summary>Where the other number was at the last call.</summary>
    public float Goal { get; private set; }

    /// <summary>How much it changes in a second.</summary>
    public float Speed { get; private set; }

    public void Cut(float goal)
    {
        Value = goal;
        Goal = goal;
        Speed = 0;
    }

    /// <param name="goal">Where the other number is now. It counts as having gone there evenly since the last call.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="lag">How many seconds this one is behind a goal that moves evenly.</param>
    public void Follow(float goal, float seconds, float lag)
    {
        if (lag <= 0)
        {
            Cut(goal);
            return;
        }
        if (seconds <= 0)
        {
            return;
        }

        // The exact solution of x'' = -2 k x' - k^2 (x - goal), which needs no small steps.
        float k = 2 / lag;
        float goalSpeed = (goal - Goal) / seconds;
        float behind = goalSpeed * lag;
        float offset = Value - Goal + behind;
        float rate = Speed - goalSpeed + (k * offset);
        float decay = MathF.Exp(-k * seconds);
        float left = (offset + (rate * seconds)) * decay;
        Value = goal - behind + left;
        Speed = goalSpeed + (rate * decay) - (k * left);
        Goal = goal;
    }

    /// <summary>Moves everything by the same amount, such as by a full turn.</summary>
    public void Shift(float amount)
    {
        Value += amount;
        Goal += amount;
    }
}
