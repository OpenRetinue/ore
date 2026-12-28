// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>Adds to what a rule has yet to tell others.</summary>
/// <param name="Use">The use of the rule that tells it.</param>
/// <param name="Added">What is added, or null.</param>
/// <param name="Told">How many of the first are told, and so go.</param>
internal readonly record struct Gather(EntityId Use, Gathered? Added, int Told = 0);

/// <summary>What a rule has yet to tell has changed. It is told to that use.</summary>
internal readonly record struct GatheredChanged(EntityId Use);

internal sealed class GatherOperation(ListKind<Gathered> rows) : Operation<Gather, bool>
{
    private readonly ListKind<Gathered> _rows = rows;

    protected override void Describe(in Gather request, OperationScope scope)
    {
        scope.AddTarget(request.Use);
        scope.AllowChange(request.Use, _rows);
    }

    protected override bool Resolve(in Gather request, OperationRolls rolls) => true;

    protected override bool CanBeReplaced(in bool outcome) => false;

    protected override void Apply(in Gather request, in bool outcome, OperationChanges changes)
    {
        if (request.Added is { } added)
        {
            changes.AddToList(request.Use, _rows, added);
        }
        else if (request.Told > 0)
        {
            using RentedList<Gathered> rows = new();
            changes.World.GetList(request.Use, _rows, rows.List);
            changes.SetList(request.Use, _rows, CollectionsMarshal.AsSpan(rows.List)[Math.Min(request.Told, rows.List.Count)..]);
        }
    }

    protected override void Tell(in Gather request, in bool outcome, OperationEvents events) => events.Tell(request.Use, new GatheredChanged(request.Use));
}
