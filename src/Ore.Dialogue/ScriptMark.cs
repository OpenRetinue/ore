// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>A part of a text that the writer has marked, such as a word in another colour. What it means is up to the game.</summary>
/// <param name="Name">The name of the mark.</param>
/// <param name="Start">Where it begins in the text.</param>
/// <param name="Length">How many characters of the text it covers. With 0 it is a point.</param>
/// <param name="Properties">What the writer has given with it, by name. A value that follows the name of the mark itself, such as
/// <c>[color="red"]</c>, has that name.</param>
public sealed record ScriptMark(string Name, int Start, int Length, IReadOnlyDictionary<string, string> Properties);
