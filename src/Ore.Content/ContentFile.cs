// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>A content file: its path, for messages, and its text.</summary>
public readonly record struct ContentFile(string Path, string Text);
