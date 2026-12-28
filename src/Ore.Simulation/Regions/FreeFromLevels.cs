// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Asks for somebody to belong to no level any more, such as whoever joins the party. No level makes them again from then on, and they are kept wherever they are left.</summary>
/// <param name="World">The world itself, see <see cref="World.Entity"/>.</param>
/// <param name="Names">Their names. One that no level places counts too.</param>
public readonly record struct FreeFromLevels(EntityId World, IReadOnlyList<DefinitionId> Names)
{
    /// <summary>Whether they are not in the world but kept elsewhere, such as in the reserve of a party. What the regions have of them, such as where they were left, is dropped then.</summary>
    public bool AreElsewhere { get; init; }

    /// <summary>The names of the items that they hold elsewhere. No level makes them again until they are laid down in this world.</summary>
    public IReadOnlyList<DefinitionId> Things { get; init; } = [];
}

/// <summary>Somebody belongs to no level any more. The world is told.</summary>
/// <param name="World">The world itself.</param>
/// <param name="Names">Their names, also of those who were freed before.</param>
public readonly record struct FreedFromLevels(EntityId World, IReadOnlyList<DefinitionId> Names);

internal sealed class FreeFromLevelsOperation(ListKind<DefinitionId> freed) : Operation<FreeFromLevels, FreedFromLevels>
{
    public const string Name = "regions:free-from-levels";

    private readonly ListKind<DefinitionId> _freed = freed;

    protected internal override void Describe(in FreeFromLevels request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _freed);
    }

    protected internal override Refusal? Check(in FreeFromLevels request, WorldView world) =>
        request.World != world.Entity ? Refusal.Mistake("it is not the world") : null;

    protected internal override FreedFromLevels Resolve(in FreeFromLevels request, OperationRolls rolls) => new(request.World, request.Names);

    protected internal override bool CanBeReplaced(in FreedFromLevels outcome) => false;

    protected internal override void Apply(in FreeFromLevels request, in FreedFromLevels outcome, OperationChanges changes)
    {
        List<DefinitionId> all = [];
        changes.World.GetList(request.World, _freed, all);
        DefinitionId[] freed = [.. all.Union(request.Names).OrderBy(static name => name.Value, StringComparer.Ordinal)];
        if (freed.Length > all.Count)
        {
            changes.SetList(request.World, _freed, freed);
            WorldRegions.NoteFreed(changes.World, freed);
        }
        if (request.AreElsewhere)
        {
            WorldRegions.NoteElsewhere(changes.World, request.Names, request.Things);
        }
    }

    protected internal override void Tell(in FreeFromLevels request, in FreedFromLevels outcome, OperationEvents events) => events.Tell(outcome);
}
