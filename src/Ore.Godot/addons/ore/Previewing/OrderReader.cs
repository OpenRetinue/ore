// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable
using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;

namespace Ore.Godot;

/// <summary>Reads the orders for a <see cref="ScenePreview"/>, a line for each, on a thread of its own that holds up neither a picture nor the end of the process.</summary>
internal sealed class OrderReader
{
    private static readonly TimeSpan WhileIdle = TimeSpan.FromMilliseconds(50);

    private readonly BlockingCollection<string> _lines = [];

    public OrderReader(TextReader from) => new Thread(() => Read(from)) { IsBackground = true, Name = "Orders of the preview" }.Start();

    /// <summary>Opens the standard input. The reader of <see cref="Console"/> would change how the terminal behaves.</summary>
    public static TextReader OpenStandardInput() => new StreamReader(Console.OpenStandardInput());

    /// <summary>Takes the next order.</summary>
    /// <param name="line">The order.</param>
    /// <param name="isIdle">Whether nothing else is done. It then waits a moment for one, since with <c>--fixed-fps</c> Godot would draw a scene that stands still over and over at full load.</param>
    public bool TryTake([NotNullWhen(true)] out string? line, bool isIdle) => _lines.TryTake(out line, isIdle ? WhileIdle : TimeSpan.Zero);

    private void Read(TextReader from)
    {
        try
        {
            while (from.ReadLine() is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    _lines.Add(line.Trim());
                }
            }
        }
        catch (IOException)
        {
            // As at its end: the preview stays open without orders.
        }
    }
}
