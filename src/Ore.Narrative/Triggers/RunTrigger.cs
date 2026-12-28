// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>One trigger at work. It is on an entity of its own, which is nothing else, and hears only what <see cref="KeepTriggers"/> passes on to it, so a thing can
/// come later than the trigger that names it.</summary>
internal sealed record RunTrigger(DefinitionId Trigger) : RuleParameters;

internal enum TriggerTimer
{
    Act,
    Cooldown,
}

/// <summary>Somebody whom a trigger remembers, or the default for nobody. Whoever comes back with their region or from a save is another entity with the same name.</summary>
/// <param name="Who">Who it is, or null after a save at a waypoint.</param>
/// <param name="Name">Their name, or null if they have none.</param>
internal readonly record struct Remembered(WeakId? Who, DefinitionId? Name)
{
    [NoAllocation]
    public static Remembered Of(WorldView world, EntityId who) =>
        who == default ? default : new(new WeakId(who), world.Exists(who) && world.TryGetName(who, out DefinitionId name) ? name : null);

    [NoAllocation]
    public EntityId Find(WorldView world) =>
        Who is { } last && world.TryResolve(last, out EntityId found) ? found
            : Name is { } name && world.TryFind(name, out EntityId named) ? named
            : default;
}

internal readonly record struct TriggerMemory
{
    public TriggerState State { get; init; }

    /// <summary>Who came last, and who has set it off while it waits to act.</summary>
    public Remembered Activator { get; init; }

    /// <summary>Who began the last talk that ended, if the trigger waits for one.</summary>
    public Remembered Speaker { get; init; }

    /// <summary>Who listened in that talk.</summary>
    public Remembered Listener { get; init; }

    /// <summary>Whether everybody who was there from the start is in their volumes, so that whatever happens counts from now on.</summary>
    public bool HasBegun { get; init; }

    /// <summary>Whether it has begun and has yet to look who was inside before.</summary>
    public bool HasToFind { get; init; }

    /// <summary>Whether it is doing what it does, and fires again only once all of that has landed.</summary>
    public bool IsActing { get; init; }

    /// <summary>Whether everybody has left a place, and it has to look again once nobody crosses any more in the step.</summary>
    public bool SeemsLeft { get; init; }

    /// <summary>Whether its cooldown is over when it acts.</summary>
    public bool CoolsDownUntilItActs { get; init; }

    /// <summary>What it waits for, to notice other content after a load.</summary>
    public required string On { get; init; }

    public required string When { get; init; }
}

[JsonSerializable(typeof(TriggerMemory))]
[JsonSerializable(typeof(SavedTriggers))]
[JsonSerializable(typeof(WaitingSignal))]
internal sealed partial class TriggerForms : JsonSerializerContext;
