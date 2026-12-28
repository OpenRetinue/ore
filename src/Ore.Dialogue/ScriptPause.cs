// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Commands;

namespace Ore.Dialogue;

/// <summary>What a talk waits for.</summary>
public abstract record ScriptPause
{
    private protected ScriptPause()
    {
    }
}

/// <summary>Somebody says something.</summary>
public sealed record LinePause(ScriptLine Line) : ScriptPause;

/// <summary>An answer has to be chosen.</summary>
/// <param name="Line">The line before it, or null for none.</param>
/// <param name="Answers">All answers, also the closed ones.</param>
public sealed record ChoicePause(ScriptLine? Line, IReadOnlyList<ScriptAnswer> Answers) : ScriptPause;

/// <summary>Something has to happen first, see <see cref="GameCommands"/>.</summary>
public sealed record CommandPause(string Name, IReadOnlyList<string> Arguments) : ScriptPause;

/// <summary>The talk is over.</summary>
public sealed record EndPause : ScriptPause;
