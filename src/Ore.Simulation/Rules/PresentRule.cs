// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A use of a rule that is there when another one arrives, in the same stack or as an action that an order may interrupt.
/// </summary>
public readonly ref struct PresentRule
{
    private readonly RuleRunner _runner;

    internal PresentRule(RuleRunner runner, EntityId id, RuleParameters parameters)
    {
        _runner = runner;
        Id = id;
        Parameters = parameters;
    }

    /// <summary>The use, which is an entity of its own.</summary>
    public EntityId Id { get; }

    /// <summary>Reads the state of the world.</summary>
    public WorldView World => _runner.View;

    internal EntityId Owner => _runner.OwnerOf(Id);

    /// <summary>Its parameters, which are those of another rule if rules share the stack.</summary>
    public RuleParameters Parameters { get; }

    /// <summary>The seconds until it ends by itself, or infinity.</summary>
    public float TimeLeft => _runner.GetTimeLeft(Id);

    /// <inheritdoc cref="RuleContext.Source"/>
    public EntityId Source => _runner.SourceOf(Id);

    /// <summary>The rule that attached it, or the default for the game.</summary>
    public EntityId AttachedBy => _runner.AttachedBy(Id);

    /// <summary>Its state, if it has one of this type.</summary>
    public bool TryGetState<TState>(out TState state)
        where TState : struct => _runner.TryGetState(Id, out state);
}
