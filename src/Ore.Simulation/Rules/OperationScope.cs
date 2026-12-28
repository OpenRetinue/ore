// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Who takes part in an operation, and what it may change. The rules of all of them are told, in the order of the
/// methods here, and those of the world last.</summary>
public readonly ref struct OperationScope
{
    private readonly Participants _participants;

    internal OperationScope(Participants participants) => _participants = participants;

    /// <summary>It happens to this one. There can be several, such as both sides of a trade.</summary>
    /// <exception cref="ArgumentException">It is the default identifier.</exception>
    public void AddTarget(EntityId entity) => _participants.AddTarget(entity);

    /// <summary>This one does it. It may be gone, or be the default for nobody.</summary>
    public void SetSource(EntityId entity) => _participants.Source = entity;

    /// <summary>It is done with this, such as a projectile. It may be gone, or be the default for nothing.</summary>
    public void SetMeans(EntityId entity) => _participants.Means = entity;

    /// <summary>Lets the operation change this state. A rule that has asked for the operation cannot read it in the same call,
    /// since it would get the old value.</summary>
    /// <exception cref="ArgumentException">It is the default identifier.</exception>
    public void AllowChange(EntityId entity, StateKind kind) => _participants.AllowChange(entity, kind);

    /// <summary>Lets whoever would have more of an amount if somebody got an item take part, if it becomes one.</summary>
    internal void AllowPurse(EntityId item, EntityId holder) => _participants.AllowPurse(item, holder);

    /// <summary>Whoever holds this item takes part, and whoever holds that one, up to who carries them all.</summary>
    internal void AddHolders(EntityId item) => _participants.AddHolders(item);

    /// <summary>Lets those take part who would pay or get something by <see cref="MoveItems.PaymentBy"/>, and whoever asks for it.</summary>
    internal void AllowAskedPayments(in MoveItems request) => _participants.AllowAskedPayments(request);

    /// <summary>Lets the operation change the facts of this one, or of the world.</summary>
    /// <exception cref="ArgumentException">It is the default identifier.</exception>
    public void AllowFacts(EntityId of) => _participants.AllowFacts(of);

    /// <inheritdoc cref="AllowChange(EntityId, StateKind)"/>
    public void AllowChange(EntityId entity, Amount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        amount.AllowChange(_participants, entity);
    }
}
