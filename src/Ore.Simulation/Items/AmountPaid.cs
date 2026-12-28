// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An amount has changed hands together with items, by a <see cref="Payment"/>. Each of the two is told.</summary>
/// <param name="From">Who has paid, or the default for nobody.</param>
/// <param name="To">Who has got it, or the default for nobody.</param>
/// <param name="Amount">Which amount.</param>
/// <param name="By">How much, which is 0 if nothing fitted.</param>
/// <param name="Left">How much did not fit, for a payment with <see cref="Payment.PaysWhatFits"/>. Nobody has it.</param>
/// <param name="Doer">Who moved the items, or the default for nobody.</param>
/// <param name="Cause">The <see cref="MoveItems.Cause"/>.</param>
public readonly record struct AmountPaid(EntityId From, EntityId To, Amount Amount, double By, double Left, EntityId Doer, DefinitionId Cause);
