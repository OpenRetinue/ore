// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <param name="Line">What the answer says.</param>
/// <param name="IsOpen">Whether it can be chosen.</param>
/// <param name="WhyClosed">The name of the reason that the writer gives for a closed one, or null.</param>
public sealed record ScriptAnswer(ScriptLine Line, bool IsOpen, string? WhyClosed = null);
