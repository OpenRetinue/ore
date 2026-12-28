// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>An order to go to a place and to stay there until all who were sent are there, see <see cref="Gathering"/>. It ends with the rule that has given it. Content calls it
/// <c>ore:gather</c>.</summary>
/// <param name="Place">Where to stand.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
/// <param name="Deck">The volume of the platform on which they have to stand, or the default if whoever ends beside the place is there too.</param>
public sealed record Gather(NavigationPlace Place, float Speed, EntityId Deck = default) : RuleParameters;
