// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>One entry of a list. The key names it and is never given to another entry of the same kind.</summary>
internal readonly record struct ListEntry<T>(ulong Key, T Value)
    where T : struct;
