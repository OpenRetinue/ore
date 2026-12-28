// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What is taken as given while something is asked through <see cref="WorldView.AsIf{T}(AsIf, Func{WorldView, T})"/>.</summary>
public sealed record AsIf
{
    /// <summary>Items that have moved, such as from <see cref="WorldView.PlanWear"/>. Their rules are asked as if they were worn there. What a rule does
    /// only when it wakes, such as attaching something to the wearer, is not seen. Of piles only who has which counts, and not how many are in one: a part
    /// that is carried changes nothing, one that is worn counts as its whole pile, and a pile that goes into another is gone. A part of a pile that is worn
    /// already cannot be worn a second time here.</summary>
    public IReadOnlyList<ItemMove> Moves { get; init; } = [];

    /// <summary>Sets of weapons that somebody has chosen, as if the change was over. Of two for the same one, the last counts.</summary>
    public IReadOnlyList<GivenSet> Sets { get; init; } = [];

    /// <summary>Values that somebody has. Of two for the same one, the last counts.</summary>
    public IReadOnlyList<GivenValue> Values { get; init; } = [];

    /// <summary>Ranks that somebody has bought, such as those that a screen plans. Of two for the same one, the last counts.</summary>
    public IReadOnlyList<GivenRanks> Ranks { get; init; } = [];

    /// <summary>Where somebody stands, such as at the end of a walk that a screen plans. It is what <see cref="WorldView.GetPlace"/> and all that asks it say, but what looks around
    /// a point, such as an area, finds them where they are. Of two for the same one, the last counts.</summary>
    public IReadOnlyList<GivenPlace> Places { get; init; } = [];

    /// <summary>Amounts that somebody has left, such as after what they are to pay. The maximum still holds. Of two for the same one, the last counts.</summary>
    public IReadOnlyList<GivenAmount> Amounts { get; init; } = [];

    /// <summary>The rule that says what an item is made with, for <see cref="WorldView.FindMadeAsIf"/>. What the item is given by it stays as it is.</summary>
    internal (EntityId Item, RuleParameters Made)? Made { get; init; }
}

/// <summary>A place where somebody is taken to stand.</summary>
/// <param name="Who">Who stands there. They have a place in the world.</param>
/// <param name="Place">Where.</param>
public readonly record struct GivenPlace(EntityId Who, NavigationPlace Place);

/// <summary>An amount that somebody is taken to have.</summary>
/// <param name="Who">Whose it is. They have the amount.</param>
/// <param name="Amount">Which one.</param>
/// <param name="Value">How much.</param>
public readonly record struct GivenAmount(EntityId Who, Amount Amount, double Value);

/// <summary>A set of weapons that is taken as chosen, such as to find the abilities that somebody would have with it.</summary>
/// <param name="Who">Who wears the sets.</param>
/// <param name="Number">The index of the set, as in <see cref="ChooseSet"/>.</param>
public readonly record struct GivenSet(EntityId Who, int Number);

/// <summary>Ranks that are taken as given. The attribute is worked out with them.</summary>
/// <param name="Who">Whose they are.</param>
/// <param name="Name">The id of the attribute.</param>
/// <param name="Bought">How many were bought.</param>
public readonly record struct GivenRanks(EntityId Who, DefinitionId Name, int Bought);

/// <summary>A base value that is taken as given, such as of an attribute that a screen lets somebody raise. What rules contribute comes on top, and all that
/// is worked out from it follows.</summary>
/// <param name="Who">Whose it is.</param>
/// <param name="Name">The id of the attribute.</param>
/// <param name="Value">The number.</param>
public readonly record struct GivenValue(EntityId Who, DefinitionId Name, double Value);
