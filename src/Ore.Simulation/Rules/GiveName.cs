// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks for a name for an entity that was made without one, such as somebody of a nest who joins the party. It is as if <see cref="NewEntity.Name"/> had given it, and lasts
/// as long.</summary>
/// <remarks>A name stands for one entity for good, so it is refused for one that has a name, and so is a name that somebody has or that was given like this before, also to one
/// that is gone. The name of a thing of a level belongs to that thing.</remarks>
/// <param name="Who">Who gets it.</param>
/// <param name="Name">The name.</param>
public readonly record struct GiveName(EntityId Who, DefinitionId Name);

/// <summary>An entity has got a name through <see cref="GiveName"/>.</summary>
/// <param name="Who">Who got it.</param>
/// <param name="Name">The name.</param>
public readonly record struct Named(EntityId Who, DefinitionId Name);

internal sealed class GiveNameOperation(StateKind<DefinitionId> name) : Operation<GiveName, Named>
{
    private readonly StateKind<DefinitionId> _name = name;

    protected internal override void Describe(in GiveName request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.AllowChange(request.Who, _name);
    }

    protected internal override Refusal? Check(in GiveName request, WorldView world) =>
        world.IsWorld(request.Who) || world.IsRule(request.Who) ? Refusal.Mistake("only what is in the world gets a name")
            : world.TryGetName(request.Who, out DefinitionId present) ? Refusal.Mistake("it has the name '{Of}' already", of: present)
            : world.TryFind(request.Name, out _) || world.WasNameGiven(request.Name) ? Refusal.Mistake("somebody has or had the name '{Of}'", of: request.Name)
            : null;

    protected internal override Named Resolve(in GiveName request, OperationRolls rolls) => new(request.Who, request.Name);

    protected internal override bool CanBeReplaced(in Named outcome) => false;

    protected internal override void Apply(in GiveName request, in Named outcome, OperationChanges changes)
    {
        changes.Set(request.Who, _name, request.Name);
        changes.NoteNamed(request.Who, request.Name);
    }

    protected internal override void Tell(in GiveName request, in Named outcome, OperationEvents events) => events.Tell(outcome);
}
