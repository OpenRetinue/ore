// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Trade;

/// <summary>Who sells in a trade.</summary>
public enum TradeSide
{
    /// <summary>The store sells, and the visitor pays its <see cref="Store.Price"/>.</summary>
    StoreSells,

    /// <summary>The visitor sells, and gets what the store <see cref="Store.Pays"/>.</summary>
    VisitorSells,
}
