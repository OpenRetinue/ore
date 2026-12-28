// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>Where something that goes from one place to another is slow.</summary>
public enum Easing
{
    /// <summary>Nowhere.</summary>
    Linear,

    /// <summary>At its start.</summary>
    In,

    /// <summary>At its end.</summary>
    Out,

    /// <summary>At both.</summary>
    InOut,
}

/// <summary>Works out the way from an <see cref="Easing"/>.</summary>
public static class EasingExtensions
{
    /// <summary>The share of the way after a share of the time.</summary>
    [NoAllocation]
    public static float Ease(this Easing easing, float share)
    {
        float time = Math.Clamp(share, 0, 1);
        return easing switch
        {
            Easing.In => time * time,
            Easing.Out => 1 - ((1 - time) * (1 - time)),
            Easing.InOut => (1 - MathF.Cos(MathF.PI * time)) / 2,
            _ => time,
        };
    }
}
