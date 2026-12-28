// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>For a rule that an order attaches to its own owner with <see cref="Lasts.WhileAwake"/>. While something holds the owner, both
/// sleep, and it does not end, so it keeps its claims. It also goes on behind an <see cref="IComesBetween"/>.</summary>
internal interface IPartOfOrder;
