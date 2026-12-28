// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What one operation declared, and what it then did.</summary>
internal sealed class Participants(RuleRunner runner)
{
    private readonly RuleRunner _runner = runner;
    private readonly List<EntityId> _targets = new(4);
    private readonly List<(EntityId Entity, StateKind Kind)> _changes = [];
    private readonly List<EntityId> _changed = [];
    private readonly List<EntityId> _told = [];
    private bool _findsOthers;

    public string Operation { get; private set; } = "";

    public List<EntityId> Targets => _targets;

    public List<(EntityId Entity, StateKind Kind)> Changes => _changes;

    public EntityId Source { get; set; }

    public EntityId Means { get; set; }

    /// <summary>The volumes that the targets are in, the one that was created first before the others. Whoever leaves one through the
    /// operation is still told as there. The world comes after them and is not listed.</summary>
    public List<EntityId> Places { get; } = new(4);

    /// <summary>The targets that are members of a group, each with it, as it was when the operation began.</summary>
    public List<(EntityId Who, EntityId Group)> Members { get; } = new(4);

    /// <summary>The groups of <see cref="Members"/>, each once.</summary>
    public List<EntityId> Groups { get; } = new(4);

    /// <param name="operation">What it is called in errors.</param>
    /// <param name="findsOthers">Whether the volumes and groups of the targets are needed.</param>
    public void Begin(string operation, bool findsOthers = true)
    {
        Operation = operation;
        _findsOthers = findsOthers;
        _targets.Clear();
        _changes.Clear();
        _changed.Clear();
        _told.Clear();
        Source = default;
        Means = default;
        Places.Clear();
        Members.Clear();
        Groups.Clear();
    }

    public void AddTarget(EntityId entity)
    {
        ThrowIfDefault(entity);
        if (!_targets.Contains(entity))
        {
            _targets.Add(entity);
            if (!_findsOthers)
            {
                return;
            }
            _runner.Volumes.AddVolumesOf(entity, Places);
            if (_runner.TryGetGroup(entity, out EntityId group))
            {
                Members.Add((entity, group));
                if (!Groups.Contains(group))
                {
                    Groups.Add(group);
                }
            }
        }
    }

    public void AllowPurse(EntityId item, EntityId holder)
    {
        if (_runner.FindPurse(item, holder) is { } purse)
        {
            AddTarget(purse.Of);
            AllowChange(purse.Of, purse.Amount.State);
        }
    }

    public void AddHolders(EntityId item)
    {
        for (EntityId at = item; _runner.View.IsItem(at) && _runner.WhereIs(at).Holder is var holder && holder != default; at = holder)
        {
            AddTarget(holder);
        }
    }

    public void AllowAskedPayments(in MoveItems request)
    {
        if (request.PaymentBy == default)
        {
            return;
        }
        if (_runner.Exists(request.PaymentBy))
        {
            AddTarget(request.PaymentBy);
        }
        using RentedList<Payment> payments = new();
        _runner.AskPayment(request, payments.List);
        foreach (Payment payment in payments.List)
        {
            AllowPayment(payment.From, payment.Amount);
            AllowPayment(payment.To, payment.Amount);
        }
    }

    private void AllowPayment(EntityId who, Amount? amount)
    {
        if (who != default && amount is not null)
        {
            AddTarget(who);
            AllowChange(who, amount.State);
        }
    }

    public void AllowFacts(EntityId of) => AllowChange(of, _runner.Schema.Facts);

    public void AllowChange(EntityId entity, StateKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ThrowIfDefault(entity);
        _changes.Add((entity, kind));
    }

    /// <exception cref="InvalidOperationException">The change was not declared.</exception>
    public void NoteChange(EntityId entity, StateKind kind)
    {
        ThrowIfNotDeclared(entity, kind);
        _changed.Add(entity);
    }

    /// <summary>Notes that somebody lost items, which nobody can declare before.</summary>
    public void NoteTaken(EntityId from) => _changed.Add(from);

    /// <exception cref="InvalidOperationException">The change was not declared.</exception>
    public void ThrowIfNotDeclared(EntityId entity, StateKind kind)
    {
        if (!_changes.Contains((entity, kind)))
        {
            throw new InvalidOperationException(
                $"The operation '{Operation}' changes '{kind}' of {entity}, and has not declared it.");
        }
    }

    public void NoteTold(EntityId entity) => _told.Add(entity);

    public bool TakesPart(EntityId entity) =>
        _targets.Contains(entity)
            || (entity != default && (entity == Source || entity == Means || Places.Contains(entity) || Groups.Contains(entity)));

    /// <exception cref="InvalidOperationException">Something was changed, and no event was about it.</exception>
    public void CheckThatChangesWereTold()
    {
        foreach (EntityId entity in _changed)
        {
            if (!_told.Contains(entity))
            {
                throw new InvalidOperationException(
                    $"The operation '{Operation}' changed {entity}, and no event that it told has it taking part.");
            }
        }
    }

    private static void ThrowIfDefault(EntityId entity)
    {
        if (entity == default)
        {
            throw new ArgumentException("The default identifier is no entity.", nameof(entity));
        }
    }
}
