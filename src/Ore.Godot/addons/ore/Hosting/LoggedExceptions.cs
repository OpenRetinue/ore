// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Collections.Generic;
using System.Text.RegularExpressions;
using Godot;

namespace Ore.Godot;

/// <summary>Finds the .NET exceptions that Godot logs as errors while it is in the tree, such as one thrown in a callback from the
/// engine, which no caller sees. A check that runs unwatched can quit with a failure on the first.</summary>
[GlobalClass]
public sealed partial class LoggedExceptions : Node
{
    /// <summary>The exit code with which it quits.</summary>
    public const int ExitCode = 1;

    private readonly Watch _watch = new();
    private bool _isQuitting;

    public LoggedExceptions()
    {
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Whether it quits the game with <see cref="ExitCode"/> in the frame after an exception is logged.</summary>
    [Export]
    public bool QuitsOnException { get; set; }

    /// <summary>What was logged of each, oldest first.</summary>
    public IReadOnlyList<string> Found => _watch.Found;

    /// <summary>Gives what was found and forgets it.</summary>
    public IReadOnlyList<string> TakeAll() => _watch.TakeAll();

    public override void _EnterTree() => OS.AddLogger(_watch);

    public override void _ExitTree() => OS.RemoveLogger(_watch);

    public override void _Process(double delta)
    {
        if (QuitsOnException && !_isQuitting && Found is [string first, ..])
        {
            _isQuitting = true;
            GD.PrintErr($"Quitting, since Godot logged an exception: {first}");
            GetTree().Quit(ExitCode);
        }
    }

    private sealed partial class Watch : Logger
    {
        private readonly List<string> _found = [];

        public IReadOnlyList<string> Found
        {
            get
            {
                lock (_found)
                {
                    return [.. _found];
                }
            }
        }

        public string[] TakeAll()
        {
            lock (_found)
            {
                string[] taken = [.. _found];
                _found.Clear();
                return taken;
            }
        }

        // Godot calls it from any thread.
        public override void _LogError(
            string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
            global::Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            string text = code + " " + rationale;
            if (IsException().IsMatch(text))
            {
                lock (_found)
                {
                    _found.Add(text);
                }
            }
        }

        [GeneratedRegex(@"\bSystem\.[\w.]*Exception\b")]
        private static partial Regex IsException();
    }
}
