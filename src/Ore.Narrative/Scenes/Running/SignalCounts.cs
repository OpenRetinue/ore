// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;

namespace Ore.Narrative.Scenes.Running;

/// <summary>Counts for the signals of a scene, as a text, since the state of a rule has no lists.</summary>
internal static class SignalCounts
{
    public static int Get(string? counts, int signal) => Read(counts) is var read && signal < read.Length ? read[signal] : 0;

    public static string Add(string? counts, int signal)
    {
        int[] read = Read(counts);
        Array.Resize(ref read, Math.Max(read.Length, signal + 1));
        read[signal]++;
        return string.Join(',', read.Select(static count => count.ToString(CultureInfo.InvariantCulture)));
    }

    private static int[] Read(string? counts) =>
        string.IsNullOrEmpty(counts) ? [] : [.. counts.Split(',').Select(static count => int.Parse(count, CultureInfo.InvariantCulture))];
}
