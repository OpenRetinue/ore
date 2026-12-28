// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue.YarnSpinner;

/// <param name="Text">The words as written, with their markup and with <c>{0}</c> where a value goes.</param>
/// <param name="Tags">What stands behind <c>#</c>, without the id.</param>
public sealed record YarnLine(string Text, IReadOnlyList<string> Tags);
