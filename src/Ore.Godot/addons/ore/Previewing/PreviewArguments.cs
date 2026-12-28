// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Ore.Content;
using Ore.Simulation.Commands;

namespace Ore.Godot;

internal enum PreviewMode
{
    /// <summary>In a window, and again with each change of the content.</summary>
    Preview,

    /// <summary>Chosen seconds in one picture.</summary>
    Look,

    /// <summary>By the movie maker of Godot.</summary>
    Record,

    /// <summary>What happens, without pictures.</summary>
    List,

    /// <summary>One second in full size, only as an order.</summary>
    Picture,

    /// <summary>Loaded, and still before the first second, for the orders that come.</summary>
    Stand,
}

/// <summary>What stands on the command line after <c>--</c> for a <see cref="ScenePreview"/>. The arguments of the game itself are left alone.</summary>
internal sealed record PreviewArguments
{
    public const string Play = "--play";

    private const string OrdersName = "--orders";
    private const string IdleTimeoutName = "--idle-timeout";
    private const float DefaultLead = 2;
    private const int DefaultColumns = 4;

    public required DefinitionId Scene { get; init; }

    public required PreviewMode Mode { get; init; }

    /// <summary>Whether it reads what to do from the standard input.</summary>
    public bool TakesOrders { get; init; }

    /// <summary>Whether it stays open after its last second.</summary>
    public bool StaysOpen => TakesOrders || Mode == PreviewMode.Preview;

    /// <summary>After how many seconds without use a preview that stays open ends, or null for never.</summary>
    public double? IdleTimeout { get; init; }

    public double From { get; init; }

    /// <summary>The end, or null for that of the scene.</summary>
    public double? To { get; init; }

    public float Lead { get; init; } = DefaultLead;

    /// <summary>Where the scene is played, or null for where it was written or for <see cref="OriginOf"/>.</summary>
    public PlaceOrigin? Origin { get; init; }

    /// <summary>The thing at which it is played, or null.</summary>
    public DefinitionId? OriginOf { get; init; }

    /// <summary>Where the movie maker writes, or empty.</summary>
    public string MoviePath { get; init; } = "";

    public string? LookPath { get; init; }

    public string? ListPath { get; init; }

    public int Columns { get; init; } = DefaultColumns;

    public double Every { get; init; } = 1;

    /// <summary>The seconds that are asked for one by one, rising, or null for <see cref="Every"/>.</summary>
    public IReadOnlyList<double>? Seconds { get; init; }

    /// <summary>The seconds that a look shows. Without an end they go on until the scene is over.</summary>
    public IEnumerable<double> FindSeconds()
    {
        if (Seconds is not null)
        {
            return Seconds;
        }
        // Not by adding up, which would miss the last one.
        IEnumerable<double> all = Enumerable.Range(0, int.MaxValue).Select(number => From + (number * Every));
        return To is { } end ? all.TakeWhile(second => second <= end + 1e-6) : all;
    }

    /// <summary>The file for what happens, or null for none. A film always has one beside it.</summary>
    public string? FindListPath() => ListPath ?? (MoviePath.Length > 0 ? Path.ChangeExtension(MoviePath, ".jsonl") : null);

    /// <summary>The file that it makes, or null for none.</summary>
    public string? FindResultPath() => Mode switch
    {
        PreviewMode.Look or PreviewMode.Picture => LookPath!,
        PreviewMode.Record => MoviePath,
        _ => ListPath,
    };

    /// <summary>Reads the arguments.</summary>
    /// <param name="arguments">Those after <c>--</c>.</param>
    /// <param name="moviePath">Where the movie maker writes, or empty.</param>
    /// <param name="read">What they say.</param>
    /// <param name="fault">What is wrong with them.</param>
    public static bool TryRead(IReadOnlyList<string> arguments, string moviePath, [NotNullWhen(true)] out PreviewArguments? read, [NotNullWhen(false)] out string? fault)
    {
        (read, fault) = (null, null);
        string? wrong = null;
        bool takesOrders = arguments.Contains(OrdersName);
        string? scene = Text(Play), look = Text("--look"), list = Text("--list"), chosen = Text("--seconds"), origin = Text("--origin");
        double from = Number("--from", 0) ?? 0;
        double? to = Number("--to", 0), every = Number("--every", 0.001), lead = Number("--lead", 0), columns = Number("--columns", 1), idle = Number(IdleTimeoutName, 1);
        List<double> seconds = [];
        foreach (string one in chosen?.Split(',') ?? [])
        {
            if (Parse(one, 0) is { } second)
            {
                seconds.Add(second);
            }
            else
            {
                wrong ??= $"--seconds has '{one}', which is no second from 0 on";
            }
        }
        seconds.Sort();
        double?[] place = [.. (origin?.Split(',') ?? []).Select(static one => Parse(one, double.NegativeInfinity))];
        bool isPoint = place.Length == 4 && place.All(static one => one is not null);
        DefinitionId thing = default;
        if (origin is not null && !isPoint && (place.Length > 1 || !DefinitionId.TryCreate(origin, out thing)))
        {
            wrong ??= $"--origin is x,y,z,facing or the name of a thing, and not '{origin}'";
        }
        if (scene is not null && !DefinitionId.TryCreate(scene, out _))
        {
            wrong ??= $"'{scene}' is no name of a scene";
        }
        wrong ??= scene is null ? $"{Play} needs the name of a scene"
            : to <= from ? "--to is later than --from"
            : columns % 1 > 0 ? "--columns is a whole number"
            : look is not null && moviePath.Length > 0 ? "--look and --write-movie do not go together"
            : takesOrders && (look is not null || list is not null || moviePath.Length > 0) ? $"{OrdersName} goes without --look, --list and --write-movie"
            : idle is not null && !takesOrders && (look is not null || list is not null || moviePath.Length > 0) ? $"{IdleTimeoutName} goes without --look, --list and --write-movie"
            : look is not null && !look.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "--look names a .png file"
            : look is null && (chosen is not null || every is not null || columns is not null) ? "--seconds, --every and --columns go with --look"
            : chosen is not null && (every is not null || to is not null || from != 0) ? "--seconds goes without --from, --to and --every"
            : null;
        if (wrong is not null)
        {
            fault = wrong;
            return false;
        }
        read = new PreviewArguments
        {
            Scene = new DefinitionId(scene!),
            Mode = moviePath.Length > 0 ? PreviewMode.Record : look is not null ? PreviewMode.Look : list is not null ? PreviewMode.List
                : takesOrders && to is null && Text("--from") is null ? PreviewMode.Stand : PreviewMode.Preview,
            TakesOrders = takesOrders,
            IdleTimeout = idle,
            From = from,
            To = to,
            Lead = (float)(lead ?? DefaultLead),
            Origin = isPoint ? new(new Vector3((float)place[0]!, (float)place[1]!, (float)place[2]!), (float)place[3]!) : null,
            OriginOf = origin is null || isPoint ? null : thing,
            MoviePath = moviePath,
            LookPath = look,
            ListPath = list,
            Columns = (int)(columns ?? DefaultColumns),
            Every = every ?? 1,
            Seconds = chosen is null ? null : seconds,
        };
        return true;

        string? Text(string name)
        {
            int at = arguments.ToList().IndexOf(name);
            if (at < 0)
            {
                return null;
            }
            if (at + 1 < arguments.Count && !arguments[at + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return arguments[at + 1];
            }
            wrong ??= $"{name} needs a value";
            return null;
        }

        double? Number(string name, double least)
        {
            if (Text(name) is not { } text)
            {
                return null;
            }
            if (Parse(text, least) is { } number)
            {
                return number;
            }
            wrong ??= string.Create(CultureInfo.InvariantCulture, $"{name} is a number from {least} on, and not '{text}'");
            return null;
        }
    }

    internal static double? Parse(string text, double least) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) && number >= least ? number : null;
}
