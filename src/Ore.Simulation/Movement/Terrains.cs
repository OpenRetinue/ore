// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>The terrains of a game, from <see cref="TerrainRules.AddTerrains"/>, for <see cref="MovementOptions.Terrains"/>.</summary>
public sealed class Terrains
{
    private readonly DefinitionCatalog<TerrainDefinition> _catalog;

    internal Terrains(DefinitionCatalog<TerrainDefinition> catalog)
    {
        _catalog = catalog;
        Speed = new SpeedOnTerrain(catalog);
    }

    /// <summary>The factor of a terrain on the speed of somebody. <see cref="WorldView.GetMoveSpeed"/> counts it already.</summary>
    public Value<TerrainSpeed> Speed { get; }

    internal bool Has(DefinitionId terrain) => _catalog.TryGet(terrain, out _);

    internal float GetPathCost(DefinitionId terrain) => _catalog[terrain] is var found && found.PathCost is { } cost ? cost : Math.Max(1, 1 / found.Speed);

    private sealed class SpeedOnTerrain(DefinitionCatalog<TerrainDefinition> catalog) : Value<TerrainSpeed>
    {
        private readonly DefinitionCatalog<TerrainDefinition> _catalog = catalog;

        protected internal override void Describe(in TerrainSpeed question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in TerrainSpeed question, WorldView world) => _catalog[question.Terrain].Speed;
    }
}
