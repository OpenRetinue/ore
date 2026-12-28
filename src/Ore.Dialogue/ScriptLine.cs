// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>Something that is said.</summary>
/// <param name="Id">Its name, such as for a voice.</param>
/// <param name="Speaker">Who says it, as the text names them, or null for nobody. This can be a role.</param>
/// <param name="Text">The words, with all values filled in.</param>
/// <param name="Tags">What else the writer has noted.</param>
public sealed record ScriptLine(string Id, string? Speaker, string Text, IReadOnlyList<string> Tags)
{
    /// <summary>The parts of <see cref="Text"/> that the writer has marked, in the order in which they begin.</summary>
    public IReadOnlyList<ScriptMark> Marks { get; init; } = [];
}
