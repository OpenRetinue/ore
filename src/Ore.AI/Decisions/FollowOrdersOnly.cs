// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>Does nothing, and no further choice is asked. Content calls it <c>ai:follow-orders-only</c>.</summary>
public sealed record FollowOrdersOnly : ChoiceSettings;
