// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>How an amount comes back by itself.</summary>
/// <param name="Rate">How much per second.</param>
/// <param name="PauseSeconds">How long nothing comes back after the amount has fallen.</param>
/// <param name="MayPause">Whether there is a pause for anybody, so that a fall is noted.</param>
/// <param name="BeatSeconds">The time from one beat to the next.</param>
/// <param name="FellAt">The step in which it last fell, for whoever a pause counts for.</param>
/// <param name="BeatsFrom">The step from which their beats are counted, such as that in which it fell from full. Whoever is full has none.</param>
internal sealed record Regaining(
    Value<Regain> Rate, Func<WorldView, EntityId, float> PauseSeconds, Func<bool> MayPause, Func<float> BeatSeconds, StateKind<long> FellAt, StateKind<long> BeatsFrom)
{
    /// <summary>How many steps a beat takes, at least one.</summary>
    public long GetBeatTicks(int ticksPerSecond) => Math.Max(1, (long)Math.Round((double)BeatSeconds() * ticksPerSecond));
}
