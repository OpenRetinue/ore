// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Items;

/// <summary>The names of the item actions. A game binds input to them and may add its own, composed of these.</summary>
public static class ItemActionNames
{
    /// <summary>Uses an item, such as drinks it.</summary>
    public const string Use = "use";

    /// <summary>Sets an item into another that is worn, such as a rune into a book.</summary>
    public const string SetInto = "set_into";

    /// <summary>Puts an item on.</summary>
    public const string Equip = "equip";

    /// <summary>Takes a worn item off, and carries it.</summary>
    public const string TakeOff = "take_off";

    /// <summary>Gives it to a holder, or moves it in their grid.</summary>
    public const string SendTo = "send_to";

    /// <summary>Pours it into another that holds the same.</summary>
    public const string Pour = "pour";

    /// <summary>Takes it from a store and pays for it.</summary>
    public const string Buy = "buy";

    /// <summary>Gives it to a store that pays for it.</summary>
    public const string Sell = "sell";

    /// <summary>Walks up to somebody and gives it to them.</summary>
    public const string HandOver = "hand_over";

    /// <summary>Gives an item that has waited for a cell a place, in the grid or else on the ground.</summary>
    public const string Settle = "settle";

    /// <summary>Lays it on the ground.</summary>
    public const string Drop = "drop";
}
