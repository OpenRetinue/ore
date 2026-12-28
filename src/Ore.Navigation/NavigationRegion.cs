// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>
/// Names a piece of ground, such as a lift. Only the navigator knows what the value means. It can be saved, and names
/// the same ground after loading.
/// </summary>
public readonly record struct NavigationRegion(ulong Value);
