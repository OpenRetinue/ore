// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Presentation.Items;

/// <summary>The reasons that the actions find before the world is asked.</summary>
public static class ItemActionRefusals
{
    /// <summary>The item would stick out of the grid.</summary>
    public static DefinitionId Outside { get; } = new("items:outside");

    /// <summary>Several items lie there, and it can swap with only one.</summary>
    public static DefinitionId CoversSeveral { get; } = new("items:covers-several");

    /// <summary>It is worn like that already.</summary>
    public static DefinitionId AlreadyWorn { get; } = new("items:already-worn");

    /// <summary>Something lies there, and a trade, a part of a pile and what lies on the ground do not swap with it.</summary>
    public static DefinitionId NoSwap { get; } = new("items:no-swap");

    /// <summary>The holder has no grid, so there is no cell.</summary>
    public static DefinitionId NoGrid { get; } = new("items:no-grid");

    /// <summary>Nobody can use, set in or put on the item.</summary>
    public static DefinitionId NoUse { get; } = new("items:no-use");

    /// <summary>The use has to be aimed at something, and nothing was named.</summary>
    public static DefinitionId NeedsTarget { get; } = new("items:needs-target");

    /// <summary>More would come off for it than <see cref="ItemActions.MostComingOff"/> allows.</summary>
    public static DefinitionId SeveralComeOff { get; } = new("items:several-come-off");

    /// <summary>A refusal of such a kind.</summary>
    public static Refusal Make(DefinitionId kind, string reason) => new(reason) { Kind = kind };
}
