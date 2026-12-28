// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Items have moved for a payment that somebody asked for. It is told to whoever <see cref="MoveItems.PaymentBy"/> names, such as a store.</summary>
/// <param name="With">Who asked for the payment.</param>
/// <param name="By">Who moved the items, or the default for nobody.</param>
/// <param name="Moved">What moved.</param>
/// <param name="Paid">What was paid for it by <see cref="IAskPayment"/>.</param>
public readonly record struct ItemsTraded(EntityId With, EntityId By, IReadOnlyList<ItemMoved> Moved, IReadOnlyList<AmountPaid> Paid);
