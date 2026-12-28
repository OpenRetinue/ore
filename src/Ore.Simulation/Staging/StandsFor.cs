// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>That its owner, a prop of a scene, stands for what somebody wears. The item never leaves them: while the prop is away from them they are only shown without it, as <see cref="StagedProps.IsShownApart"/> tells.</summary>
/// <param name="Wearer">Who wears it.</param>
/// <param name="Slot">The name of the slot.</param>
public sealed record StandsFor(EntityId Wearer, string Slot) : RuleParameters, IOnlyInPlay;

internal sealed class StandsForRule : Rule<StandsFor>, IReactTo<Attached>
{
    public const string Name = "abilities:stands-for";

    protected internal override Lifetime? GetLifetime(StandsFor parameters) => Lifetime.UntilRemoved;

    // Once for each scene with such a prop.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        StandsFor stands = Parameters(rule);
        if (StagedProps.FindWorn(rule.World, stands) == default)
        {
            rule.Inform($"The prop '{NameOf(rule.World, rule.Owner)}' of a scene is not seen, since '{NameOf(rule.World, stands.Wearer)}' has nothing in the slot '{stands.Slot}'.");
        }

        static string NameOf(WorldView world, EntityId who) => world.TryGetName(who, out DefinitionId name) ? name.Value : who.ToString();
    }
}

/// <summary>That its owner, an item, is shown as a prop of a scene, and not on whoever wears it. It is bound to the prop, so it is over with the scene.</summary>
/// <param name="Prop">The prop.</param>
internal sealed record ShownApart(EntityId Prop) : RuleParameters, IOnlyInPlay;

internal sealed class ShownApartRule : Rule<ShownApart>
{
    public const string Name = "abilities:shown-apart";

    protected internal override Lifetime? GetLifetime(ShownApart parameters) => Lifetime.UntilRemoved;
}
