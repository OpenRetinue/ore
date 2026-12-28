// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Movement;

/// <summary>The setup call for terrains.</summary>
public static class TerrainRules
{
    /// <summary>Adds the terrains of the content, for <see cref="MovementOptions.Terrains"/>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder of the terrains, which may be empty.</param>
    public static Terrains AddTerrains(this GameSetup setup, string folder = "terrains")
    {
        ArgumentNullException.ThrowIfNull(setup);
        return new(setup.Content.AddDefinitions<TerrainDefinition>(folder, optional: true, check: FindFaults));
    }

    private static IEnumerable<DefinitionFault> FindFaults(TerrainDefinition terrain)
    {
        if (!(terrain.Speed > 0 && float.IsFinite(terrain.Speed)))
        {
            yield return new("$.speed", $"The factor {terrain.Speed} is not above 0.");
        }
        if (terrain.PathCost is { } cost && !(cost >= 1 && float.IsFinite(cost)))
        {
            yield return new("$.pathCost", $"The cost {cost} is below 1.");
        }
    }
}
