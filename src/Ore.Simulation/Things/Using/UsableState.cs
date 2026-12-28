// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things.Using;

/// <summary>What a thing remembers of its use. One that was never used or locked has none.</summary>
internal readonly record struct UsableState(bool IsLocked, int TimesUsed);
