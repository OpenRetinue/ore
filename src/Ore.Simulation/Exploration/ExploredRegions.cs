// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Exploration;

/// <summary>
/// Which ground was seen, in squares that each keep the highest degree to which they were uncovered, from 0 to 1. They are kept by the name of the region, also while it is away, and
/// last in a save. Make it with <see cref="ExplorationRules.AddExploration"/>, and call <see cref="Begin"/> for each world.
/// </summary>
public sealed class ExploredRegions
{
    private readonly RegionMap _map;
    private ExploredGround? _ground;

    internal ExploredRegions(RegionMap map, ExplorationOptions options, ListKind<ExploredBlock> blocks)
    {
        (_map, Options, Blocks) = (map, options, blocks);
        NearToFar = FindNearToFar(options);
        Uncover = new UncoverOperation(this);
        Explore = new(this);
    }

    /// <summary>Uncovers a region or one floor of it. It is told by <see cref="AreaExplored"/>, once for each floor.</summary>
    public Operation<Uncover, Uncover> Uncover { get; }

    /// <summary>The floors of all regions, in no order that means something.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public IReadOnlyList<ExploredLayer> Layers => Ground.Layers;

    /// <summary>How long the side of a square is, in metres.</summary>
    public float SquareMeters => Options.SquareMeters;

    internal ExplorationOptions Options { get; }

    internal ListKind<ExploredBlock> Blocks { get; }

    internal ExploreOperation Explore { get; }

    /// <summary>The squares around that of an explorer, which is the first.</summary>
    internal (int X, int Z)[] NearToFar { get; }

    internal ExploredGround Ground => _ground ??= MakeGround();

    /// <summary>Lets a world be explored from the next step on. Call it for a new world and after each load.</summary>
    public void Begin(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        // Here rather than in a step.
        _ground ??= MakeGround();
        List<EntityId> rules = [];
        world.View.FindRules<KeepExploring>(rules);
        if (rules.Count == 0)
        {
            world.Attach(world.Entity, new KeepExploring());
        }
    }

    /// <summary>Finds the floor that a point is on, which is that of the piece that holds it, by the highest floor below it.</summary>
    public bool TryFindLayer(Vector3 point, out ExploredLayer layer)
    {
        int number = Ground.FindLayerAt(point);
        layer = number < 0 ? default : Ground.Layers[number];
        return number >= 0;
    }

    /// <summary>To which degree the square of a point on its floor was uncovered, from 0 to 1. It is 0 where no piece is.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="point">A place on the ground, such as of somebody's feet.</param>
    public float GetDegree(WorldView world, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(world);
        int layer = Ground.FindLayerAt(point);
        return layer < 0 ? 0 : WorldSquares.Of(world, this).GetLevel(layer, Ground.SquareOf(point.X), Ground.SquareOf(point.Z)) / (float)ExploredBlock.Whole;
    }

    /// <summary>The squares around all pieces of a floor.</summary>
    /// <exception cref="ArgumentException">There is no such floor.</exception>
    public SquareArea GetBounds(in ExploredLayer layer) => Ground.Bounds[NumberOf(layer)];

    /// <summary>Reads the degrees of a rectangle of squares, such as for the pixels of an image: from 0 for unseen to 255 for whole, row by row along X, the row with the least Z first.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="layer">The floor.</param>
    /// <param name="squares">Which squares, such as those of <see cref="GetBounds"/> or of <see cref="AreaExplored"/>.</param>
    /// <param name="degrees">Gets one for each square.</param>
    /// <exception cref="ArgumentException">There is no such floor, or there is not room for all.</exception>
    public void CopyDegrees(WorldView world, in ExploredLayer layer, in SquareArea squares, Span<byte> degrees)
    {
        ArgumentNullException.ThrowIfNull(world);
        int number = NumberOf(layer);
        if (degrees.Length < (long)squares.Width * squares.Depth)
        {
            throw new ArgumentException("There is not room for all squares.", nameof(degrees));
        }
        WorldSquares all = WorldSquares.Of(world, this);
        int next = 0;
        for (int z = squares.MinZ; z <= squares.MaxZ; z++)
        {
            for (int x = squares.MinX; x <= squares.MaxX; x++)
            {
                degrees[next++] = (byte)(all.GetLevel(number, x, z) * (byte.MaxValue / ExploredBlock.Whole));
            }
        }
    }

    internal string? FindFault(string region, string? floor) =>
        _map.FindRegion(region) < 0 ? $"There is no region '{region}'."
            : floor is not null && Ground.Find(new(region, floor)) < 0 ? $"No piece of the region '{region}' has the floor '{floor}'."
            : null;

    internal int LevelAt(float meters) =>
        meters >= Options.NoneBeyondMeters ? 0
            : meters <= Options.WholeWithinMeters ? ExploredBlock.Whole
            : (int)MathF.Ceiling(ExploredBlock.Whole * (Options.NoneBeyondMeters - meters) / (Options.NoneBeyondMeters - Options.WholeWithinMeters));

    /// <summary>How many share the checks of a step.</summary>
    internal int CountExplorers(RuleContext explorer)
    {
        List<EntityId> uses = WorldSquares.Of(explorer.World, this).Uses;
        explorer.World.FindRulesAttachedBy(explorer.World.GetAttachedBy(explorer.Id), uses);
        return uses.Count;
    }

    // The pieces are there once the game is built.
    [IgnoreAllocation]
    private ExploredGround MakeGround() => new(_map, Options.SquareMeters);

    private int NumberOf(in ExploredLayer layer) => Ground.Find(layer) is >= 0 and int number ? number : throw new ArgumentException($"There is no floor {layer}.", nameof(layer));

    private static (int X, int Z)[] FindNearToFar(ExplorationOptions options)
    {
        // Somebody at the edge of their square sees half a square farther to that side.
        int most = (int)MathF.Ceiling(options.NoneBeyondMeters / options.SquareMeters);
        float beyond = most + 1;
        return [.. Enumerable.Range(-most, (2 * most) + 1).SelectMany(z => Enumerable.Range(-most, (2 * most) + 1).Select(x => (X: x, Z: z)))
            .Where(square => (square.X * square.X) + (square.Z * square.Z) < beyond * beyond)
            .OrderBy(static square => (square.X * square.X) + (square.Z * square.Z)).ThenBy(static square => square.Z).ThenBy(static square => square.X)];
    }
}
