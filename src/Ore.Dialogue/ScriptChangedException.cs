// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>A talk cannot go on, since its text has changed after it was saved.</summary>
public sealed class ScriptChangedException(string message) : Exception(message);
