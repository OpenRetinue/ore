// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>The setup call for the bodies that fall as ragdolls.</summary>
public static class RagdollRules
{
    /// <summary>Lets the dead fall as ragdolls where <see cref="DeathBody.Kind"/> is <see cref="DeathBodyKind.Ragdoll"/>, in a world with
    /// <see cref="WorldPhysics.Ragdolls"/>. The fall moves the place of the body, and ends where it comes to rest. The place stays on the ground
    /// that the body can walk, also when the bones slide close to a wall, through a door or over an edge, and whoever comes back is set down there, or at
    /// the nearest place with room. A save made during a fall
    /// starts every fall again from what it saved, in the live world too, so that both go on alike. It also adds the <see cref="Ragdoll"/> of the living.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder of the skeletons, which may be empty.</param>
    /// <param name="mostFalling">The most bodies that fall at once. For another, the one nearest to its end is held where it is, if it is
    /// down already and dead. If none is, the other lies as in a world without ragdolls, or is moved stiff if it lives.</param>
    /// <param name="posesFolder">The folder of the <see cref="ClipPoses"/>, which may be empty. Whoever has none falls from the rest pose of the skeleton.</param>
    /// <param name="clipOf">Finds which clip of its poses a body plays, or null if it stands. It is asked at the moment of a death, a <see cref="Ragdoll"/> or a <see cref="KnockDown"/>, before anything that the body did ends, and
    /// the body falls on in that pose with the speed of each limb. It reads the state alone, so that a loaded world answers alike.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static DefinitionCatalog<SkeletonDefinition> AddRagdolls(
        this GameSetup setup, string folder = "skeletons", int mostFalling = 32, string posesFolder = "poses", Func<WorldView, EntityId, IClipLengths, ClipMoment?>? clipOf = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mostFalling);
        if (setup.Skeletons is not null)
        {
            throw new ArgumentException("The ragdolls are added already.", nameof(setup));
        }
        DefinitionCatalog<SkeletonDefinition> skeletons =
            setup.Content.AddDefinitions<SkeletonDefinition>(folder, optional: true, check: SkeletonDefinition.FindFaults);
        DefinitionCatalog<ClipPoses> poses = null!;
        poses = setup.Content.AddDefinitions<ClipPoses>(posesFolder, optional: true, check: one => ClipPoses.FindFaults(one, poses.All));
        setup.Skeletons = skeletons;
        StateSchemaBuilder states = setup.Rules.States;
        RagdollFalls falls = new(
            states.AddState("ragdolls:falling", 1, RagdollForms.Default.Falling),
            states.AddState("ragdolls:fallen", 1, RagdollForms.Default.FallenPose, isLasting: true),
            () => setup.Entities,
            mostFalling,
            clipOf,
            setup.Facts);
        setup.Rules.Falls = falls;
        setup.Facts.AddRole(CombatRules.Source);
        TellOperation<RagdollBegan> began = new(static told => told.Body);
        TellOperation<RagdollEnded> ended = new(static told => told.Body);
        setup.Rules.AddOperation("ragdolls:began", began);
        setup.Rules.AddOperation("ragdolls:ended", ended);
        setup.Rules.AddEngineRule(RagdollRule.Name, 1, new RagdollRule(setup.Rules.Conditions, setup.Facts));
        setup.Rules.AddEngineRule(LimpRule.Name, 1, new LimpRule(setup.Rules.Conditions, began, ended));
        setup.AddLastStep(() =>
        {
            falls.Prepare(skeletons.All, poses.All, setup.Entities?.All ?? []);
            return [];
        });
        return skeletons;
    }
}
