// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>How a game uses items.</summary>
public sealed record ItemOptions
{
    /// <summary>Why somebody, who comes first, cannot wear an item in these slots, or null. It may only read, such as a
    /// condition in the definition of the item about the attributes of the wearer. It is asked when an item that they did not wear is put on, and never again. Without it, every holder
    /// can wear everything.</summary>
    public Func<WorldView, EntityId, EntityId, SlotSet, Refusal?>? CanWear { get; init; }

    /// <summary>The slots of somebody, or null if they wear nothing, for a game that has no <see cref="EquipmentRules.AddEquipment"/>. An item fits every slot
    /// of the layout then. Without either, everybody can wear anything in any slot from 0 to 63.</summary>
    public Func<WorldView, EntityId, EquipmentLayout?>? LayoutOf { get; init; }

    /// <summary>How long somebody takes to change their set of weapons, in seconds, or null for at once. Meanwhile neither set is in use,
    /// and the change is an action: an order or going down ends it, and the set stays as it was.</summary>
    public Func<WorldView, EntityId, float>? SwitchSeconds { get; init; }

    /// <summary>The room that a holder has for items, or null for no limit. It may only read. Each holder can have another kind, such as a
    /// chest with a small grid. Without it, nobody has a limit.</summary>
    public Func<WorldView, EntityId, ItemRoom?>? RoomOf { get; init; }

    /// <summary>Whether an item can be used up by somebody, who comes last and can be nobody, see <see cref="MoveItems.Takes"/>. It may only read, such as a lock that
    /// the player has put on it. Without it, everything can be. It also says whether somebody can use what another of their group holds, see
    /// <see cref="Abilities.Abilities.UseItem"/>, which without it nobody can.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? CanTake { get; init; }
}
