// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Presentation.Debugging;

/// <summary>Writes what the functions of a game throw when the presentation asks them, once for whom and for what was asked, so that a fault that comes back in each step does not
/// bury its cause.</summary>
/// <param name="write">Writes to the log.</param>
public sealed class FaultLog(Action<string> write)
{
    private readonly HashSet<(EntityId Who, object Asked)> _written = [];

    /// <summary>Writes an exception, unless one was written for the same two before.</summary>
    /// <param name="who">For whom it was asked, or the default.</param>
    /// <param name="asked">What was asked, such as a source of cues.</param>
    /// <param name="error">What it threw.</param>
    public void Write(EntityId who, object asked, Exception error)
    {
        ArgumentNullException.ThrowIfNull(asked);
        ArgumentNullException.ThrowIfNull(error);
        if (_written.Add((who, asked)))
        {
            write(error.ToString());
        }
    }

    /// <summary>Forgets what was written, such as when another world is shown.</summary>
    public void Clear() => _written.Clear();
}
