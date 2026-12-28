// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>What the talks of a game share.</summary>
public sealed record ConversationOptions
{
    /// <summary>The name of the role of whoever begins a talk, which texts and conditions read as <c>speaker</c>.</summary>
    public const string Speaker = "speaker";
    /// <summary>The name of the role of whoever is talked to, which texts and conditions read as <c>listener</c>.</summary>
    public const string Listener = "listener";

    /// <summary>Plays the written talks, such as a <c>YarnScript</c>.</summary>
    public required IScript Script { get; init; }

    /// <summary>The orders of actors, with which the speaker walks up and turns.</summary>
    public required ActorOrders Orders { get; init; }

    /// <summary>Where a talk of a speaker, the first, with a listener, the second, begins, or null if the listener has nothing to say.
    /// </summary>
    public required Func<WorldView, EntityId, EntityId, string?> FindNode { get; init; }

    /// <summary>Why a listener, the second, does not talk to a speaker, the first, such as since they fight. It is asked when the order is
    /// given and when the speaker is there.</summary>
    public Func<WorldView, EntityId, EntityId, Refusal?>? Refuse { get; init; }

    /// <summary>Who else takes part. Texts can read their facts, as those of <see cref="Speaker"/> and <see cref="Listener"/>.</summary>
    public IReadOnlyList<ConversationRole> Roles { get; init; } = [];

    /// <summary>Whether harm by a rule is an attack, such as that of a spell and not that of a poison. Every <see cref="Strike"/> is one.
    /// Without this nothing else is.</summary>
    public Func<WorldView, HarmOutcome, bool>? IsAttack { get; init; }

    /// <summary>How far the speaker stands from the listener after walking up, in metres.</summary>
    public float Distance { get; init; } = 2;

    /// <summary>After how many seconds a talk begins even if somebody has not finished turning.</summary>
    public float MostSecondsToTurn { get; init; } = 1;

    /// <summary>After how many seconds a command that a talk still waits for is reported, once, or infinity for never. The talk goes on waiting.</summary>
    public float ReportsWaitAfter { get; init; } = 120;
}
