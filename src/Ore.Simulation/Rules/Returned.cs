// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Something has returned to the active world. Its own rules that slept are told <see cref="Awoke"/> in place of
/// this.</summary>
public readonly record struct Returned(EntityId Entity)
{
    /// <summary>Where its body stands now, if somebody was in the way of the place that it had.</summary>
    public NavigationPlace? NewPlace { get; init; }
}
