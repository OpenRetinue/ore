// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Items;

/// <summary>How a place is shown while an item is held over it.</summary>
public enum ItemLook
{
    /// <summary>The item goes there, and nothing else moves.</summary>
    Free,

    /// <summary>Something else moves for it, see <see cref="ItemAction.Others"/>.</summary>
    Swap,

    /// <summary>It goes into a pile that lies there, or is poured into an item, or as much of it as finds room.</summary>
    Join,

    /// <summary>It cannot go there.</summary>
    Refused,
}

/// <summary>What one action would do: the request that carries it out, and why it cannot be done, if it cannot. Nothing has moved.</summary>
/// <param name="Name">One of <see cref="ItemActionNames"/>, or a name of the game.</param>
/// <param name="Item">The item chosen.</param>
/// <param name="Request">What to ask the world for. It has no moves if the reason was found before the world was asked, or if <see cref="Order"/> does it.</param>
/// <param name="Why">Why it cannot be done, or null.</param>
public sealed record ItemAction(string Name, EntityId Item, MoveItems Request, Refusal? Why)
{
    /// <summary>What does it in place of the request, such as an order to use the item, or null. It gets what the player aims at, if anything, and returns why it was
    /// refused, or null.</summary>
    public Func<World, AbilityTarget?, Refusal?>? Order { get; init; }

    /// <summary>Whether the player has to aim it first, such as a bomb.</summary>
    public bool NeedsTarget { get; init; }

    internal bool IsPouring { get; init; }

    /// <summary>The order of a player that does it, for the use of an item, or null.</summary>
    internal AbilityOrder? Uses { get; init; }

    /// <summary>Whether the world would do it now.</summary>
    public bool IsPossible => Why is null;

    /// <summary>How to show it.</summary>
    public ItemLook Look => Why is not null ? ItemLook.Refused : Others.Any() ? ItemLook.Swap
        : IsPouring || Request.Moves?.Any(static move => move.Into != default) == true ? ItemLook.Join : ItemLook.Free;

    /// <summary>The items besides the one chosen that move with it, such as what comes off or what takes its place.</summary>
    public IEnumerable<ItemMove> Others => Request.Moves is null ? [] : Request.Moves.Where(move => move.Item != Item);

    /// <summary>Does it, between two steps. The world is asked again first, since something may have changed.</summary>
    /// <param name="world">The world.</param>
    /// <param name="target">What it is aimed at, for one that <see cref="NeedsTarget"/>.</param>
    /// <returns>Why it was refused, or null.</returns>
    public Refusal? Do(World world, AbilityTarget? target = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (Check(world.View, target) is { } why)
        {
            return why;
        }
        if (Order is { } order)
        {
            return order(world, target);
        }
        world.MoveItems(Request);
        return null;
    }

    internal Refusal? Check(WorldView world, AbilityTarget? target) =>
        Why ?? (NeedsTarget && target is null ? ItemActionRefusals.Make(ItemActionRefusals.NeedsTarget, "it has to be aimed at something")
            : Order is null ? world.Check(Request) : null);

    /// <summary>An action that is refused before the world is asked.</summary>
    public static ItemAction Refused(string name, EntityId item, Refusal why) => new(name, item, default, why);
}
