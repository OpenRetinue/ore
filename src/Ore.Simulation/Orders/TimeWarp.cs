// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Orders;

/// <summary>Which second of a clip is shown how many seconds after it has begun. Content writes pairs of the two, such as <c>[[0, 0], [0.7, 0.12], [1.2, 0.6]]</c>. Between two pairs the clip
/// goes on a smooth curve, and never back.</summary>
[JsonConverter(typeof(TimeWarpJsonConverter))]
public sealed class TimeWarp : IEquatable<TimeWarp>
{
    internal const string Form = "pairs [second since the beginning, second of the clip] of which the first begins with 0, the first number rises and the second never falls";

    private readonly float[] _times;
    private readonly float[] _clipSeconds;
    private readonly float[] _paces;

    /// <param name="points">Seconds since the beginning, each with a second of the clip.</param>
    /// <exception cref="ArgumentException">There are fewer than two, the first does not begin with 0, a first number does not rise or a second one falls.</exception>
    public TimeWarp(IReadOnlyList<(float Time, float ClipSeconds)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        (_times, _clipSeconds, _paces) = ([.. points.Select(static one => one.Time)], [.. points.Select(static one => one.ClipSeconds)], new float[points.Count]);
        if (points.Count < 2 || points[0] is not { Time: 0, ClipSeconds: >= 0 } || !(float.IsFinite(_times[^1]) && float.IsFinite(_clipSeconds[^1]))
            || points.Zip(points.Skip(1)).Any(static two => !(two.Second.Time > two.First.Time && two.Second.ClipSeconds >= two.First.ClipSeconds)))
        {
            throw new ArgumentException($"It has {Form}.", nameof(points));
        }
        for (int index = 0; index < _paces.Length; index++)
        {
            _paces[index] = PaceAt(index);
        }
    }

    /// <summary>How long it takes.</summary>
    public float Seconds => _times[^1];

    /// <summary>The second of the clip at which it begins.</summary>
    public float First => _clipSeconds[0];

    /// <summary>The second of the clip at which it ends.</summary>
    public float Last => _clipSeconds[^1];

    /// <summary>The second of the clip that is shown so many seconds after the beginning.</summary>
    public float GetClipSeconds(float time)
    {
        if (time >= Seconds)
        {
            return Last;
        }
        int index = 0;
        while (time >= _times[index + 1])
        {
            index++;
        }
        float seconds = _times[index + 1] - _times[index];
        float part = Math.Max(0, time - _times[index]) / seconds;
        float way = _clipSeconds[index + 1] - _clipSeconds[index];
        (float leaves, float arrives) = (_paces[index] * seconds, _paces[index + 1] * seconds);
        return Math.Clamp(
            _clipSeconds[index] + (part * (leaves + (part * ((3 * way) - (2 * leaves) - arrives + (part * (leaves + arrives - (2 * way))))))), _clipSeconds[index], _clipSeconds[index + 1]);
    }

    /// <summary>How many seconds after the beginning a second of the clip is first shown.</summary>
    /// <param name="clipSeconds">From <see cref="First"/> to <see cref="Last"/>.</param>
    public float FindTime(float clipSeconds)
    {
        (float before, float after) = (0, Seconds);
        while ((before + after) / 2 is var middle && middle > before && middle < after)
        {
            if (GetClipSeconds(middle) < clipSeconds)
            {
                before = middle;
            }
            else
            {
                after = middle;
            }
        }
        return clipSeconds <= First ? 0 : after;
    }

    /// <inheritdoc/>
    public bool Equals(TimeWarp? other) => other is not null && _times.AsSpan().SequenceEqual(other._times) && _clipSeconds.AsSpan().SequenceEqual(other._clipSeconds);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as TimeWarp);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_times.Length, Seconds, First, Last);

    internal static TimeWarp? Read(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text);
            return Read(read.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static TimeWarp? Read(JsonElement written)
    {
        if (written.ValueKind != JsonValueKind.Array
            || !written.EnumerateArray().All(static pair => pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() == 2 && pair.EnumerateArray().All(static one => one.ValueKind == JsonValueKind.Number)))
        {
            return null;
        }
        try
        {
            return new([.. written.EnumerateArray().Select(static pair => (pair[0].GetSingle(), pair[1].GetSingle()))]);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartArray();
        for (int index = 0; index < _times.Length; index++)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(_times[index]);
            writer.WriteNumberValue(_clipSeconds[index]);
            writer.WriteEndArray();
        }
        writer.WriteEndArray();
    }

    // That of a cubic which never turns back and has no kink, after Fritsch and Butland (1984).
    private float PaceAt(int at)
    {
        if (at == 0 || at == _times.Length - 1)
        {
            return PaceBefore(Math.Max(at, 1));
        }
        (float one, float two) = (PaceBefore(at), PaceBefore(at + 1));
        if (one <= 0 || two <= 0)
        {
            return 0;
        }
        (float before, float after) = (_times[at] - _times[at - 1], _times[at + 1] - _times[at]);
        return 3 * (before + after) / ((((2 * after) + before) / one) + ((after + (2 * before)) / two));
    }

    private float PaceBefore(int at) => (_clipSeconds[at] - _clipSeconds[at - 1]) / (_times[at] - _times[at - 1]);
}

/// <summary>Reads and writes a <see cref="TimeWarp"/> as a list of pairs.</summary>
public sealed class TimeWarpJsonConverter : JsonConverter<TimeWarp>
{
    /// <inheritdoc/>
    public override TimeWarp Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using JsonDocument read = JsonDocument.ParseValue(ref reader);
        return TimeWarp.Read(read.RootElement) ?? throw new JsonException($"It has {TimeWarp.Form}.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, TimeWarp value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(value);
        value.Write(writer);
    }
}
