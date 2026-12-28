// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>Where a talk is.</summary>
/// <param name="Node">Where the log begins. An <see cref="IScript"/> begins a new one at each node from which nothing leads back.</param>
/// <param name="Log">What the script has noted, in a form of its own. After each pause comes what was answered: the number of the answer
/// from 0, or <see cref="WentOn"/> after a line or a command. No entry has a line break.</param>
public sealed record ScriptPlace(string Node, IReadOnlyList<string> Log)
{
    /// <summary>The entry of the log after a line or a command, that is, an answer that is not the number of a choice.</summary>
    public const string WentOn = "next";

    internal ScriptPlace With(string answer) => this with { Log = [.. Log, answer] };
}
