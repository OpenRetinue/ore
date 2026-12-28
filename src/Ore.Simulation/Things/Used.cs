// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Asks for a thing to be used at once by somebody, wherever they stand. The order <see cref="Use"/> asks for it on arrival.
/// </summary>
/// <param name="User">Who uses it.</param>
/// <param name="Thing">What has the rule <see cref="Usable"/>.</param>
/// <param name="Position">Where its <see cref="Mechanism"/> is to go, or null if it has none.</param>
public readonly record struct UseThing(EntityId User, EntityId Thing, string? Position);

/// <summary>Somebody has used a thing. If that has a <see cref="Mechanism"/>, it begins to move.</summary>
/// <param name="User">Who used it.</param>
/// <param name="Thing">The thing.</param>
/// <param name="Position">Where its mechanism is to go, or null if it has none.</param>
/// <param name="Times">How often it was used by now.</param>
public readonly record struct Used(EntityId User, EntityId Thing, string? Position, int Times)
{
    /// <summary>The items that it took.</summary>
    public IReadOnlyList<ItemTaken> Taken { get => field ?? []; init => field = value is { Count: > 0 } ? value : null; }
}
