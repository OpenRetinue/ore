// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Somebody in the reserve of a group. They are not in the world, and time stands still for them.</summary>
/// <param name="Name">Their name, which they have again when they come back.</param>
/// <param name="Record">What they are and all that they hold, for a screen.</param>
/// <param name="Sheet">The numbers that they had as they went there, for a screen.</param>
public sealed record ReserveEntry(DefinitionId Name, ThingRecord Record, ReserveSheet Sheet);

/// <summary>Somebody has gone into the reserve of a group, and is removed from the world next. The group and they are told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who it is.</param>
/// <param name="Name">The name under which the reserve has them.</param>
public readonly record struct EnteredReserve(EntityId Group, EntityId Who, DefinitionId Name);

internal readonly record struct SavedReserveEntry(DefinitionId Name, RecordText Record);

[JsonSerializable(typeof(SavedReserveEntry))]
[JsonSerializable(typeof(SavedReserveEntry[]))]
[JsonSerializable(typeof(SavedNumber))]
internal sealed partial class RosterForms : JsonSerializerContext;

internal readonly record struct EnterReserve(EntityId Group, EntityId Who);

internal sealed class EnterReserveOperation(Roster roster, ListKind<SavedReserveEntry> reserve, ListKind<SavedNumber> numbers) : Operation<EnterReserve, EnteredReserve>
{
    private readonly Roster _roster = roster;
    private readonly ListKind<SavedReserveEntry> _reserve = reserve;
    private readonly ListKind<SavedNumber> _numbers = numbers;

    protected internal override void Describe(in EnterReserve request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AddTarget(request.Who);
        scope.AllowChange(request.Group, _reserve);
        scope.AllowChange(request.Group, _numbers);
    }

    protected internal override Refusal? Check(in EnterReserve request, WorldView world) =>
        world.TryGetName(request.Who, out _) ? null : Refusal.Mistake("only somebody with a name can be in the reserve");

    protected internal override EnteredReserve Resolve(in EnterReserve request, OperationRolls rolls)
    {
        rolls.World.TryGetName(request.Who, out DefinitionId name);
        return new(request.Group, request.Who, name);
    }

    protected internal override bool CanBeReplaced(in EnteredReserve outcome) => false;

    protected internal override void Apply(in EnterReserve request, in EnteredReserve outcome, OperationChanges changes)
    {
        List<SavedReserveEntry> all = [];
        changes.World.GetList(request.Group, _reserve, all);
        changes.SetList(request.Group, _reserve, [.. all, new(outcome.Name, RecordText.Of(_roster.TakeRecord(changes.World, request.Group, request.Who)))]);
        List<SavedNumber> numbers = [];
        changes.World.GetList(request.Group, _numbers, numbers);
        List<Exception> faults = [];
        changes.SetList(request.Group, _numbers, [.. numbers, .. _roster.TakeNumbers(changes.World, request.Who, outcome.Name, faults)]);
        foreach (Exception fault in faults)
        {
            changes.ReportFailure(request.Group, "A number for the reserve", request.Who, fault);
        }
    }

    protected internal override void Tell(in EnterReserve request, in EnteredReserve outcome, OperationEvents events) => events.Tell(outcome);
}
