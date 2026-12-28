// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Exploration;

/// <summary>What an explorer has seen of one block.</summary>
internal readonly record struct Explore(EntityId World, int Layer, ExploredBlock Seen, SquareArea Squares);

[NoAllocation]
internal sealed class ExploreOperation(ExploredRegions exploration) : Operation<Explore, AreaExplored>
{
    private readonly ExploredRegions _exploration = exploration;

    protected internal override void Describe(in Explore request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _exploration.Blocks);
    }

    protected internal override AreaExplored Resolve(in Explore request, OperationRolls rolls) => new(request.World, _exploration.Ground.Layers[request.Layer], request.Squares);

    protected internal override bool CanBeReplaced(in AreaExplored outcome) => false;

    protected internal override void Apply(in Explore request, in AreaExplored outcome, OperationChanges changes)
    {
        Dictionary<(int Layer, int X, int Z), ExploredBlock> blocks = WorldSquares.Of(changes.World, _exploration).Blocks;
        ref ExploredBlock kept = ref CollectionsMarshal.GetValueRefOrAddDefault(blocks, (request.Layer, request.Seen.X, request.Seen.Z), out bool isThere);
        if (isThere)
        {
            ExploredBlock block = kept;
            for (int square = 0; square < ExploredBlock.Side * ExploredBlock.Side; square++)
            {
                block = block.Raise(square & 7, square >> 3, request.Seen.GetLevel(square & 7, square >> 3));
            }
            kept = block;
            changes.ReplaceInList(request.World, _exploration.Blocks, block, static (in ExploredBlock one, in ExploredBlock wanted) => one.IsAt(wanted), block);
        }
        else
        {
            kept = request.Seen;
            changes.AddToList(request.World, _exploration.Blocks, request.Seen);
        }
    }

    protected internal override void Tell(in Explore request, in AreaExplored outcome, OperationEvents events) => events.Tell(outcome);
}
