// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>What <see cref="IScript.Run"/> gives.</summary>
/// <param name="Place">Where the talk is now.</param>
/// <param name="Pause">What it waits for there.</param>
public readonly record struct ScriptStep(ScriptPlace Place, ScriptPause Pause);
