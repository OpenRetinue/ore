// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Hitboxes;

/// <summary>Adds hitboxes that follow the clips of their owners to a game.</summary>
public static class ClipHitboxRules
{
    /// <summary>Lets the hitbox of a kind with <see cref="Definitions.EntityDefinition.ClipHitboxes"/> be that of the clip that it plays, for projectiles, areas, aim and whoever asks for it. The
    /// hitbox of the kind holds while no box of a clip does, and for whoever is down, dead or limp.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="clipOf">Finds which clip a body plays and how many seconds of it have passed, or null if that is not known. It decides who is struck, so it reads the state alone and a loaded
    /// world answers alike. It is asked in the steps, at most once in each for a body, so it makes no garbage. What a rule has asked to change is read as it still is.</param>
    /// <param name="folder">The folder of the <see cref="ClipHitboxes"/>, which may be empty.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static DefinitionCatalog<ClipHitboxes> AddClipHitboxes(this GameSetup setup, Func<WorldView, EntityId, IClipLengths, ClipMoment?> clipOf, string folder = "hitboxes")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(clipOf);
        if (setup.Rules.MovingHitboxes is not null)
        {
            throw new ArgumentException("The hitboxes of clips are added already.", nameof(setup));
        }
        DefinitionCatalog<ClipHitboxes> hitboxes = setup.Content.AddDefinitions<ClipHitboxes>(folder, optional: true, check: ClipHitboxes.FindFaults);
        ClipHitboxKinds kinds = new(clipOf, () => setup.Entities);
        setup.Rules.MovingHitboxes = kinds;
        setup.AddLastStep(() =>
        {
            kinds.Prepare(hitboxes.All);
            return [];
        });
        return hitboxes;
    }
}
