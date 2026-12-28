// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Exploration;

/// <summary>Uncovers a region whole, such as for a map that somebody has bought. The region need not be there.</summary>
/// <param name="World">The <see cref="Simulation.World.Entity"/>.</param>
/// <param name="Region">The name of the region.</param>
public readonly record struct Uncover(EntityId World, string Region)
{
    /// <summary>The only floor that is uncovered, see <see cref="Regions.Piece.Floor"/>, or null for all.</summary>
    public string? Floor { get; init; }
}

internal sealed class UncoverOperation(ExploredRegions exploration) : Operation<Uncover, Uncover>
{
    private readonly ExploredRegions _exploration = exploration;

    protected internal override void Describe(in Uncover request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _exploration.Blocks);
    }

    protected internal override Refusal? Check(in Uncover request, WorldView world) =>
        request.World != world.Entity ? Refusal.Mistake("only the world has regions") : _exploration.FindFault(request.Region, request.Floor) is { } fault ? Refusal.Mistake(fault) : null;

    protected internal override Uncover Resolve(in Uncover request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in Uncover outcome) => false;

    protected internal override void Apply(in Uncover request, in Uncover outcome, OperationChanges changes) => Write(outcome, changes);

    // Once in a long while, when a map is bought.
    [IgnoreAllocation]
    private void Write(in Uncover outcome, OperationChanges changes)
    {
        WorldSquares squares = WorldSquares.Of(changes.World, _exploration);
        List<ExploredBlock> all = [];
        changes.World.GetList(outcome.World, _exploration.Blocks, all);
        // What the content does not have today stays as it is.
        all.RemoveAll(block => _exploration.Ground.Find(new(block.Region, block.Floor)) >= 0);
        for (int layer = 0; layer < _exploration.Ground.Layers.Length; layer++)
        {
            if (IsMeant(outcome, layer))
            {
                _exploration.Ground.AddAll(layer, squares.Blocks);
            }
        }
        all.AddRange(squares.Blocks.OrderBy(static one => one.Key).Select(static one => one.Value));
        changes.SetList<ExploredBlock>(outcome.World, _exploration.Blocks, CollectionsMarshal.AsSpan(all));
    }

    protected internal override void Tell(in Uncover request, in Uncover outcome, OperationEvents events)
    {
        for (int layer = 0; layer < _exploration.Ground.Layers.Length; layer++)
        {
            if (IsMeant(outcome, layer))
            {
                events.Tell(new AreaExplored(outcome.World, _exploration.Ground.Layers[layer], _exploration.Ground.Bounds[layer]));
            }
        }
    }

    private bool IsMeant(in Uncover what, int layer) =>
        _exploration.Ground.Layers[layer] is var one && one.Region == what.Region && (what.Floor is null || one.Floor == what.Floor);
}
