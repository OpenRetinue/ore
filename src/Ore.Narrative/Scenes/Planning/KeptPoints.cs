// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Points with their numbers as a text, since the state of a rule has no lists.</summary>
internal static class KeptPoints
{
    /// <summary>Gives the text with a point in place of the one that had its number.</summary>
    public static string Set(string? points, int number, Vector3 point)
    {
        string one = $"{number.ToString(CultureInfo.InvariantCulture)}={Write(point)}";
        return string.Join(';', (points?.Split(';') ?? []).Where(kept => !kept.StartsWith(one[..(one.IndexOf('=') + 1)], StringComparison.Ordinal)).Append(one));
    }

    public static bool TryGet(string? points, int number, out Vector3 point)
    {
        point = default;
        foreach (string kept in points?.Split(';') ?? [])
        {
            int at = kept.IndexOf('=');
            if (int.Parse(kept.AsSpan(0, at), CultureInfo.InvariantCulture) == number)
            {
                point = Read(kept.AsSpan(at + 1)).GetValueOrDefault();
                return true;
            }
        }
        return false;
    }

    /// <summary>Writes a point without a comma, or nothing for null.</summary>
    [return: NotNullIfNotNull(nameof(point))]
    public static string? Write(Vector3? point) => point is { } one ? string.Create(CultureInfo.InvariantCulture, $"{one.X:R} {one.Y:R} {one.Z:R}") : null;

    /// <summary>Reads what <see cref="Write"/> gives.</summary>
    public static Vector3? Read(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return null;
        }
        Vector3 point = default;
        int index = 0;
        foreach (Range part in text.Split(' '))
        {
            point[index++] = float.Parse(text[part], CultureInfo.InvariantCulture);
        }
        return point;
    }
}

/// <summary>A place that a scene keeps when a moment comes.</summary>
/// <param name="Step">The place of the step that needs it.</param>
/// <param name="Of">Whose.</param>
/// <param name="Moment">The number of the moment, or <see cref="AsTheyGo"/>.</param>
internal readonly record struct KeptPlace(string Step, string Of, int Moment)
{
    /// <summary>In <see cref="Moment"/>: the place is kept as several set out together.</summary>
    public const int AsTheyGo = -1;
}
