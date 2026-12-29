// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.AI.Moods;

/// <param name="Level">The level at <paramref name="SinceTick"/>.</param>
/// <param name="SinceTick">When it was worked out last. While the rule sleeps, when that began.</param>
/// <param name="Rate">By how much it changes in a second since then.</param>
/// <param name="Stage">Which stage holds, counted from 1, or 0 for none.</param>
/// <param name="Status">The status that the stage gives, or the default for none.</param>
/// <param name="Source">Who began the stage that holds, or else who last raised the level.</param>
/// <param name="HeldFactor">What <paramref name="Share"/> is multiplied by when the stage ends.</param>
/// <param name="Share">How much rises count.</param>
/// <param name="CalmSince">When the last stage ended.</param>
/// <param name="Feeler">Who feels the stage that holds, also once they no longer wear the item with the rule.</param>
internal readonly record struct MoodState(double Level, long SinceTick, double Rate, int Stage, WeakId Status, WeakId Source, double HeldFactor, double Share, long CalmSince, WeakId Feeler)
{
    public double LevelAt(long tick, float ticksPerSecond, double most) => Rate == 0 ? Level : Math.Clamp(Level + (Rate * (tick - SinceTick) / ticksPerSecond), 0, most);

    /// <summary>After a stage, or after one that begins anew.</summary>
    public double ShareAfterStage => Stage > 0 ? Share * HeldFactor : Share;
}

[JsonSerializable(typeof(MoodState))]
internal sealed partial class MoodForms : JsonSerializerContext;
