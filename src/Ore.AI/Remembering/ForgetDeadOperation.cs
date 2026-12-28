// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>Several who know somebody who has died forget them. A death that many know of would otherwise be a change for each of them.</summary>
/// <param name="Dead">Who has died.</param>
internal record struct ForgetDead(EntityId Dead)
{
    /// <summary>How many can forget in one change. Whoever takes part is searched for in a list, so more of them would make each dearer.</summary>
    public const int MostObservers = 16;

    private Observers _observers;

    public int Count { get; private set; }

    public readonly (EntityId Who, EntityId Table) this[int index] => _observers[index];

    public void Add(EntityId observer, EntityId table) => _observers[Count++] = (observer, table);

    [InlineArray(MostObservers)]
    private struct Observers
    {
        private (EntityId Who, EntityId Table) _first;
    }
}

/// <summary>Where each of the observers of a <see cref="ForgetDead"/> last knew the dead to be, or null for one who has forgotten them already.</summary>
[InlineArray(ForgetDead.MostObservers)]
internal struct LastKnownPlaces
{
    private NavigationPlace? _first;
}

internal sealed class ForgetDeadOperation(ListKind<KnownRow> rows) : Operation<ForgetDead, LastKnownPlaces>
{
    private readonly ListKind<KnownRow> _rows = rows;

    protected override void Describe(in ForgetDead request, OperationScope scope)
    {
        for (int index = 0; index < request.Count; index++)
        {
            (EntityId observer, EntityId table) = request[index];
            scope.AddTarget(observer);
            scope.AddTarget(table);
            scope.AllowChange(table, _rows);
        }
    }

    protected override Refusal? Check(in ForgetDead request, WorldView world) => null;

    protected override LastKnownPlaces Resolve(in ForgetDead request, OperationRolls rolls)
    {
        LastKnownPlaces places = default;
        WeakId dead = new(request.Dead);
        for (int index = 0; index < request.Count; index++)
        {
            places[index] = rolls.World.TryFindInList(request[index].Table, _rows, dead, RememberOperation.IsAbout, out KnownRow row) ? row.Place : null;
        }
        return places;
    }

    protected override bool CanBeReplaced(in LastKnownPlaces outcome) => false;

    protected override void Apply(in ForgetDead request, in LastKnownPlaces outcome, OperationChanges changes)
    {
        WeakId dead = new(request.Dead);
        for (int index = 0; index < request.Count; index++)
        {
            if (outcome[index] is not null)
            {
                changes.RemoveFromList(request[index].Table, _rows, dead, RememberOperation.IsAbout);
            }
        }
    }

    protected override void Tell(in ForgetDead request, in LastKnownPlaces outcome, OperationEvents events)
    {
        for (int index = 0; index < request.Count; index++)
        {
            if (outcome[index] is { } place)
            {
                (EntityId observer, EntityId table) = request[index];
                events.Tell(observer, new Forgotten(observer, request.Dead, place));
                events.Tell(table, new KnownChanged(observer, null));
            }
        }
    }
}
