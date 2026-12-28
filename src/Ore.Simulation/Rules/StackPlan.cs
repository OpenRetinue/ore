// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What will happen to a rule that arrives in a stack.</summary>
internal sealed class StackPlan(Attach attach)
{
    // Most plans replace and interrupt nothing, so the lists are made when they are needed. Without the casts below, [] would be a new list.
    private List<EntityId>? _replaced;
    private List<EntityId>? _interrupted;

    /// <summary>What to attach, with the parameters that the answers left.</summary>
    public Attach Attach { get; set; } = attach;

    public Refusal? Refusal { get; set; }

    /// <summary>The present use to renew in place of attaching, or the default.</summary>
    public EntityId Renewed { get; set; }

    public StackAnswer Renewal { get; set; }

    public IReadOnlyList<EntityId> Replaced => (IReadOnlyList<EntityId>?)_replaced ?? [];

    /// <summary>The actions that end since an order arrives.</summary>
    public IReadOnlyList<EntityId> Interrupted => (IReadOnlyList<EntityId>?)_interrupted ?? [];

    /// <summary>Adds those that make room for it to a list.</summary>
    public void ListGivingWay(List<EntityId> into)
    {
        if (_replaced is not null)
        {
            into.AddRange(_replaced);
        }
        if (_interrupted is not null)
        {
            into.AddRange(_interrupted);
        }
    }

    /// <summary>Makes it a plan for another attach, as one that was never used.</summary>
    public StackPlan Reset(in Attach attach)
    {
        (Attach, Refusal, Renewed, Renewal, Strength, Shares, IsBeside, IsAhead) = (attach, null, default, default, null, default, false, false);
        _replaced?.Clear();
        _interrupted?.Clear();
        return this;
    }

    public void Replace(EntityId use)
    {
        (_replaced ??= []).Add(use);
    }

    public void ClearReplaced()
    {
        _replaced?.Clear();
    }

    public void Interrupt(EntityId use)
    {
        (_interrupted ??= []).Add(use);
    }

    /// <summary>The strength of what is attached or renewed, or null if it does not compete.</summary>
    public double? Strength { get; set; }

    /// <summary>The present order that stays awake together with the arriving one, or the default.</summary>
    public EntityId Shares { get; set; }

    /// <summary>Whether the arriving one goes on beside that one, and not the other way round.</summary>
    public bool IsBeside { get; set; }

    /// <summary>Whether it waits as a step behind others.</summary>
    public bool IsAhead { get; set; }
}
