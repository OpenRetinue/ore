// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions.Choices;

internal sealed class FollowOrdersOnlyChoice : Choice<FollowOrdersOnly>
{
    protected override Chosen Choose(in DecisionContext context, FollowOrdersOnly settings) =>
        DecisionContext.Rest("they only follow orders");
}
