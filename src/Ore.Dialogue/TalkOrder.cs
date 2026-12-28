// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Sends somebody to talk to somebody by a <see cref="Conversation"/>, see <see cref="Conversations.TalkOrder"/>.</summary>
/// <param name="Listener">Whom to talk to.</param>
/// <param name="WalkSpeed">How fast to walk up to them, in metres per second, or null to talk from where they are.</param>
public readonly record struct TalkOrder(EntityId Listener, float? WalkSpeed)
{
    /// <inheritdoc cref="Conversation.Node"/>
    public string? Node { get; init; }

    /// <inheritdoc cref="WalkOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

internal sealed class TalkOrders() : RuleOrderKind<TalkOrder>(new("dialogue:talk"))
{
    protected override Refusal? TryMake(WorldView world, EntityId who, in TalkOrder order, out Attach attach)
    {
        attach = new Attach(who, new Conversation(order.Listener) { Node = order.Node, WalkSpeed = order.WalkSpeed }) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
        return null;
    }

    protected override OrderNote Describe(WorldView world, in TalkOrder order) =>
        new(order.Listener, What: DefinitionId.TryCreate(order.Node, out DefinitionId node) ? node : default);
}
