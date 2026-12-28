// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>What a part of a load has taken.</summary>
/// <param name="Time">The time that has passed on the thread that loads, also while it waits for others or for the garbage collector.</param>
/// <param name="Bytes">How much memory was allocated, whether or not it is free again.</param>
public readonly record struct LoadCost(TimeSpan Time, long Bytes);
