// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;

namespace Ore.Godot;

/// <summary>Keeps the errors and warnings that Godot logs until they are taken.</summary>
internal sealed partial class LogWatch : Logger
{
    private readonly List<(bool IsWarning, string Text)> _found = [];

    /// <summary>Gives what was logged since the last call, oldest first.</summary>
    public IReadOnlyList<(bool IsWarning, string Text)> TakeAll()
    {
        lock (_found)
        {
            (bool, string)[] taken = [.. _found];
            _found.Clear();
            return taken;
        }
    }

    // Godot calls it from any thread.
    public override void _LogError(
        string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
        global::Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        lock (_found)
        {
            _found.Add((errorType == (int)ErrorType.Warning, rationale.Length > 0 ? rationale : code));
        }
    }
}
