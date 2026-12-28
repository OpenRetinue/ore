// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Something that was asked for and waits until it can land.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Entity">What it is done to. For something new, the identifier it will have.</param>
/// <param name="Asker">The use of the rule that asked, or the default when the game did.</param>
internal readonly record struct RuleRequest(RuleRequestKind Kind, EntityId Entity, EntityId Asker)
{
    /// <summary>How long what is new lasts.</summary>
    public Lasts Lasts { get; init; }

    /// <summary>The rules of a new entity.</summary>
    public RuleParameters[]? Rules { get; init; }

    public StateValue[]? States { get; init; }

    /// <summary>More identifiers that an operation may need for something new, such as parts of piles.</summary>
    public IReadOnlyList<EntityId>? Parts { get; init; }

    /// <summary>The name of a new entity.</summary>
    public DefinitionId? Name { get; init; }

    /// <summary>What a new entity is as an item.</summary>
    public NewItem? Item { get; init; }

    /// <summary>What the rules of a new entity claim, for each of them.</summary>
    internal ClaimSet[]? RuleClaims { get; init; }

    /// <summary>Whether it is from <see cref="RuleRunner.AskToCreateShot"/>, whose arrays are used again.</summary>
    public bool IsShot { get; init; }

    /// <summary>What gives each of the rules of a new entity, as <see cref="Attach.GivenBy"/>, or null if nothing does.</summary>
    public DefinitionId[]? RuleGivers { get; init; }

    /// <summary>What a new entity goes on with, or null for one that begins.</summary>
    public EntityRecord? Record { get; init; }

    /// <inheritdoc cref="NewEntity.SecondsSinceRecord"/>
    public double SecondsSinceRecord { get; init; }

    /// <summary>What each of the rules of a new entity goes on with, or null for one that begins.</summary>
    public RecordedRule?[]? RecordedRules { get; init; }

    /// <summary>The kind of a claim to give back.</summary>
    public ClaimKind? Claim { get; init; }

    public EndReason Reason { get; init; }

    /// <summary>The walk that replaced the one that is over.</summary>
    public EntityId NewWalk { get; init; }

    /// <summary>Why a rule failed.</summary>
    public Refusal? Why { get; init; }

    /// <summary>The rules that wake.</summary>
    public List<EntityId>? Woken { get; init; }

    /// <summary>The timer that fell due while its rule slept.</summary>
    public ulong Timer { get; init; }

    public OperationRequests? Operation { get; init; }

    /// <summary>Where <see cref="Operation"/> or the runner of the platforms keeps what is asked for.</summary>
    public int Slot { get; init; }

    /// <summary>How many requests in turn led to this one.</summary>
    public int Depth { get; init; }
}
