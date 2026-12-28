// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes;

/// <summary>How the camera goes somewhere over time, in place of a cut.</summary>
public sealed record SceneFlight
{
    /// <summary>How long it takes, above 0.</summary>
    public required float Seconds { get; init; }

    /// <summary>Where it is slow. With a <see cref="FlightPoint.At"/> it says only where the camera begins or ends at rest.</summary>
    public Easing Easing { get; init; }

    /// <summary>What it passes on the way, one after the other, on one smooth curve. The time is shared out by the length of the way, between those
    /// that have a <see cref="FlightPoint.At"/>.</summary>
    public IReadOnlyList<FlightPoint> Through { get; init; } = [];

    /// <summary>Where it begins, after a cut to there, or null for where the camera is.</summary>
    public FlightPoint? Start { get; init; }

    /// <summary>When the field of view changes, or null for along with the movement. With it those of <see cref="Through"/> do not count.</summary>
    public SceneZoom? Zoom { get; init; }

    /// <summary>What is written in it: <see cref="Start"/> and <see cref="Through"/>.</summary>
    [JsonIgnore]
    internal IEnumerable<FlightPoint> Points => Start is null ? Through : Through.Prepend(Start);
}

/// <summary>Something that a flight passes: the name of a <see cref="Scenes.Shot"/>, or the same written in place.</summary>
[JsonConverter(typeof(FlightPointJsonConverter))]
public sealed record FlightPoint
{
    /// <summary>The name of a shot. With it there is nothing else but <see cref="At"/>.</summary>
    public string? Shot { get; init; }

    /// <summary>As <see cref="SceneStep.From"/>.</summary>
    public string? From { get; init; }

    /// <summary>As <see cref="SceneStep.Look"/>.</summary>
    public string? Look { get; init; }

    /// <summary>As <see cref="SceneStep.FieldOfView"/>.</summary>
    public float? FieldOfView { get; init; }

    /// <summary>As <see cref="SceneStep.Roll"/>.</summary>
    public float? Roll { get; init; }

    /// <summary>As <see cref="SceneStep.Focus"/>, for <see cref="SceneFlight.Start"/> alone.</summary>
    public SceneFocus? Focus { get; init; }

    /// <summary>After which share of the time of the flight the camera is there, above 0, below 1 and later than at the points before, or null for when
    /// the length of the way says.</summary>
    public float? At { get; init; }
}

/// <summary>Reads the name of a shot, or a shot written in place.</summary>
public sealed class FlightPointJsonConverter : JsonConverter<FlightPoint>
{
    private const string Expected = "It is the name of a shot, or an object with either 'shot' or 'from' and 'look'.";

    private sealed record Form
    {
        public string? Shot { get; init; }

        [JsonConverter(typeof(NameOrPointJsonConverter))]
        public string? From { get; init; }

        [JsonConverter(typeof(NameOrPointJsonConverter))]
        public string? Look { get; init; }

        public float? FieldOfView { get; init; }

        public float? Roll { get; init; }

        public SceneFocus? Focus { get; init; }

        public float? At { get; init; }
    }

    /// <inheritdoc/>
    public override FlightPoint? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return new FlightPoint { Shot = reader.GetString() };
        }
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException(Expected);
        }
        Form form = NestedJson.Read<Form>(ref reader, options);
        bool isWhole = form.Shot is null ? form is { From: not null, Look: not null } : form is { From: null, Look: null, FieldOfView: null, Roll: null, Focus: null };
        return isWhole
            ? new FlightPoint { Shot = form.Shot, From = form.From, Look = form.Look, FieldOfView = form.FieldOfView, Roll = form.Roll, Focus = form.Focus, At = form.At }
            : throw new JsonException(Expected);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, FlightPoint value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        if (value is { Shot: { } shot, At: null })
        {
            writer.WriteStringValue(shot);
            return;
        }
        JsonSerializer.Serialize(writer, new Form { Shot = value.Shot, From = value.From, Look = value.Look, FieldOfView = value.FieldOfView, Roll = value.Roll, Focus = value.Focus, At = value.At }, options);
    }
}
