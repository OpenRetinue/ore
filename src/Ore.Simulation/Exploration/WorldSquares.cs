// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Exploration;

/// <summary>The squares of one world by their place, read from its state once, and lists that its rules use again.</summary>
internal sealed class WorldSquares
{
    public Dictionary<(int Layer, int X, int Z), ExploredBlock> Blocks { get; } = [];

    /// <summary>What a look has found in this step.</summary>
    public List<(int Layer, ExploredBlock Block, SquareArea Squares)> Found { get; } = [];

    public List<EntityId> Explorers { get; } = [];

    public List<EntityId> Uses { get; } = [];

    /// <summary>The tick at which this world was made or loaded. What closed sight before that is not known.</summary>
    public long Since { get; private set; } = -1;

    public static WorldSquares Of(WorldView world, ExploredRegions exploration)
    {
        WorldSquares squares = world.PerWorld<WorldSquares>();
        if (squares.Since < 0)
        {
            squares.Read(world, exploration);
        }
        return squares;
    }

    public int GetLevel(int layer, int x, int z) => Blocks.TryGetValue((layer, x >> 3, z >> 3), out ExploredBlock block) ? block.GetLevel(x & 7, z & 7) : 0;

    [IgnoreAllocation]
    private void Read(WorldView world, ExploredRegions exploration)
    {
        Since = world.Tick;
        List<ExploredBlock> all = [];
        world.GetList(world.Entity, exploration.Blocks, all);
        foreach (ExploredBlock block in all)
        {
            if (exploration.Ground.Find(new(block.Region, block.Floor)) is >= 0 and int layer)
            {
                Blocks[(layer, block.X, block.Z)] = block;
            }
        }
    }
}
