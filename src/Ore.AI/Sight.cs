// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.AI;

/// <summary>Lets an actor look around, and remember everybody whom they notice. It also makes them notice whoever strikes
/// at them, hit or not, or harms them. Content calls it <c>ai:sight</c>. An actor has one, and another one takes its place.</summary>
/// <param name="Range">How far they see, in metres. Whoever is known already is seen up to 1.1 times as far.</param>
/// <param name="Angle">The whole angle of view in radians. It counts only for noticing: whoever is known is followed with the eyes.</param>
/// <param name="Period">The seconds between two looks. Not everybody looks in the same step.</param>
/// <param name="Most">How many they can have in sight at once, the nearest first. Those whom they are told about come on top.</param>
public sealed record Sight(float Range, float Angle = MathF.Tau, float Period = 0.5f, int Most = 10) : RuleParameters
{
    /// <summary>The seconds until the first look after the rule was attached, or null for a random time within <see cref="Period"/>. With 0 it comes in the next step,
    /// or soon after if many look then. The look after it falls at random within a period, so that those who were made together do not go on in one step.</summary>
    public float? FirstAfter { get; init; }

    /// <summary>A distance in metres that matters, such as the one at which an animal flees, or 0 for none. <see cref="NearnessChanged"/>
    /// tells when somebody in sight comes within it, and when they are 1.1 times as far away.</summary>
    public float Near { get; init; }

    /// <summary>How near to them a projectile that was aimed at them has to fly past, strike or end for them to notice the shooter, in metres, or null for
    /// <see cref="AwarenessOptions.NearMissMeters"/>. With 0 they notice shots only by the harm.</summary>
    public float? NearMiss { get; init; }
}
