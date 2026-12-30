// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Staging;

/// <summary>The setup call for scenes that decide beforehand how a blow ends.</summary>
public static class StagingRules
{
    /// <summary>Gives the command <c>use</c> an <c>outcome</c> in the steps of a scene: the user does all that belongs to the ability, and the blow or the shot lands, misses or is stopped as the scene says.
    /// Nobody is harmed unless it has <c>harm</c>. A scene can also have props: things without a body that <c>bring</c> takes from one to another.</summary>
    /// <param name="setup">The game, after <see cref="AbilityRules.AddAbilities(GameSetup, AbilityOptions)"/>.</param>
    /// <returns>The props, for a host that shows them.</returns>
    /// <exception cref="InvalidOperationException">The game has no abilities yet.</exception>
    /// <exception cref="ArgumentException">It is added already.</exception>
    public static StagedProps AddStaging(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        Abilities.Abilities abilities = setup.Abilities ?? throw new InvalidOperationException("The abilities are added before the staging.");
        TellOperation<StagedEnd> ended = new(static told => told.Target, getSource: static told => told.User);
        setup.Rules.AddOperation("abilities:tell-staged-end", ended);
        TellOperation<StagedShotLeft> shotLeft = new(static told => told.User);
        setup.Rules.AddOperation("abilities:tell-staged-shot-left", shotLeft);
        StagedProps props = new(abilities.Options.Entities, abilities.AttachmentPoints);
        StagedBlows blows = new(abilities, ended);
        setup.Rules.AddRule(StagedUseRule.Name, 1, new StagedUseRule(abilities, blows, props, shotLeft), AbilityForms.Default.AbilityActionState);
        setup.Rules.AddRule(StagedShotRule.Name, 1, new StagedShotRule(blows), StagingForms.Default.StagedShotState);
        TellOperation<PropBounced> bounced = new(static told => told.Prop);
        TellOperation<PropSettled> settled = new(static told => told.Prop);
        setup.Rules.AddOperation("abilities:tell-prop-bounced", bounced);
        setup.Rules.AddOperation("abilities:tell-prop-settled", settled);
        setup.Rules.AddRule(StagedPropRule.Name, 1, new StagedPropRule(props, blows, new StagedTumbles(props, bounced, settled)), StagingForms.Default.StagedPropState);
        setup.Rules.AddRule(StagedPropScaleRule.Name, 1, new StagedPropScaleRule(), StagingForms.Default.StagedPropScaleState);
        setup.Rules.AddRule(StandsForRule.Name, 1, new StandsForRule());
        setup.Rules.AddRule(ShownApartRule.Name, 1, new ShownApartRule());
        new StagedUseCommand(abilities).AddTo(setup.Commands);
        new PropCommands(props).AddTo(setup.Commands);
        return props;
    }
}
