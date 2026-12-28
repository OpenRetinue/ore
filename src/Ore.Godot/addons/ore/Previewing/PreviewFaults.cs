// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ore.Godot;

/// <summary>What is wrong with the scene of a <see cref="ScenePreview"/>, from the log of Godot too. Each line is told once until <see cref="Clear"/>.</summary>
/// <param name="findPlace">Gives the scene and its second for the beginning of a line, or an empty text.</param>
internal sealed class PreviewFaults(Func<string> findPlace) : IDisposable
{
    private const int MostLinesOfFault = 20;

    private readonly LogWatch _log = new();
    private readonly List<string> _lines = [];
    private readonly HashSet<string> _told = new(StringComparer.Ordinal);

    /// <summary>Told after a fault, with all that there are.</summary>
    public event Action<IReadOnlyList<string>>? Added;

    /// <summary>The lines of the faults, oldest first.</summary>
    public IReadOnlyList<string> Lines => _lines;

    public void BeginLog() => OS.AddLogger(_log);

    public void Dispose()
    {
        OS.RemoveLogger(_log);
        _log.Dispose();
    }

    /// <summary>Takes what Godot has logged since the last call.</summary>
    public void TellLog()
    {
        foreach ((bool isWarning, string text) in _log.TakeAll())
        {
            if (isWarning)
            {
                Warn(text);
            }
            else
            {
                Fail(text);
            }
        }
    }

    public void ForgetLog() => _log.TakeAll();

    public void Clear()
    {
        _lines.Clear();
        _told.Clear();
    }

    public void Fail(string text)
    {
        foreach (string line in LinesOf(text))
        {
            if (_told.Add(line))
            {
                _lines.Add(line);
                GD.PrintErr($"SCENE FAULT {findPlace()}{line}");
            }
        }
        Added?.Invoke(_lines);
    }

    public void Warn(string text)
    {
        foreach (string line in LinesOf(text))
        {
            if (_told.Add(line))
            {
                GD.PrintErr($"SCENE WARNING {line}");
            }
        }
    }

    // An exception has its stack below it, which the log shows anyway.
    private static IEnumerable<string> LinesOf(string text) => text.Split('\n')
        .Select(static line => line.Trim())
        .Where(static line => line.Length > 0 && !line.StartsWith("at ", StringComparison.Ordinal) && !line.StartsWith("---", StringComparison.Ordinal))
        .Take(MostLinesOfFault);
}
