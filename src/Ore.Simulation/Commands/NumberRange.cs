// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.Commands;

/// <summary>From which number to which one is drawn. Content writes it as <c>[least, most]</c>, or as one number for no variation.</summary>
/// <param name="Least">The least.</param>
/// <param name="Most">The most, which is not below the least.</param>
public readonly record struct NumberRange(float Least, float Most)
{
    /// <summary>Always 1.</summary>
    public static NumberRange One { get; } = new(1, 1);

    /// <summary>The number at a share of the way from the least to the most.</summary>
    /// <param name="share">From 0 to 1.</param>
    public float At(float share) => float.Lerp(Least, Most, share);

    internal static NumberRange? Read(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text);
            return read.RootElement switch
            {
                { ValueKind: JsonValueKind.Number } one => new(one.GetSingle(), one.GetSingle()),
                { ValueKind: JsonValueKind.Array } two when two.GetArrayLength() == 2 && two.EnumerateArray().All(static one => one.ValueKind == JsonValueKind.Number) => new(two[0].GetSingle(), two[1].GetSingle()),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
