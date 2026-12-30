// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.AI.Decisions.Incoming;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <param name="Order">The last order that the brain gave.</param>
/// <param name="Target">Whom it was for.</param>
/// <param name="Choice">The place in the list of the choice that it came from.</param>
/// <param name="IsDue">Whether a decision is due at <paramref name="DueTick"/>.</param>
/// <param name="DueTick">The first tick for it.</param>
/// <param name="FailedChoices">A bit for each choice whose order without a target failed.</param>
/// <param name="FailedUntil">Until when those are left out.</param>
/// <param name="IsAbility">Whether the order is to use an ability.</param>
/// <param name="Draw">The number of <see cref="DecisionContext.Draw"/>.</param>
/// <param name="Kept">Whom a choice with <see cref="AgainstEnemies.KeepsTarget"/> attacked last, also once the order has ended.</param>
/// <param name="Told">Whom the last <see cref="TargetChanged"/> named.</param>
/// <param name="SetsOutAt">The tick from which on they may set out with whom they follow, or null if they do not wait for their turn.</param>
/// <param name="GapAt">The tick in which an ability of an order that somebody else gave comes to its recovery, or null. It puts off no reaction.</param>
/// <param name="BeatAt">The tick of the next beat of <see cref="UseAbilities.Every"/>, or null without one or while one waits to be used up. With <see cref="AbilityBeats.InFight"/> the beats rest while this and <paramref name="BeatDraw"/> are null.</param>
/// <param name="BeatDraw">What was drawn for the beat that waits, or null.</param>
/// <param name="Incoming">The blow for which an enemy winds up, or the default for none.</param>
/// <param name="AnswersBlow">Whether the decision that is due answers a shot or a sign that comes, for which nobody waits for their turn.</param>
/// <param name="Share">How much of <see cref="Brain.ReactionSpreadSeconds"/> was drawn for the wait until <paramref name="DueTick"/>, or null if nothing was.</param>
internal readonly record struct BrainState(
    WeakId Order, WeakId Target, int Choice, bool IsDue, long DueTick, ulong FailedChoices, long FailedUntil,
    bool IsAbility, double Draw, WeakId Kept, WeakId Told, long? SetsOutAt = null, long? GapAt = null, long? BeatAt = null, double? BeatDraw = null, IncomingBlow Incoming = default, bool AnswersBlow = false,
    double? Share = null)
{
    public BrainState WithoutKeeping(EntityId target) => Kept == new WeakId(target) ? this with { Kept = default } : this;
}

internal enum BrainTimer
{
    First,
    Decide,
}

[JsonSerializable(typeof(BrainState))]
[JsonSerializable(typeof(HomeState))]
[JsonSerializable(typeof(InvestigatesState))]
[JsonSerializable(typeof(DormantState))]
internal sealed partial class BrainForms : JsonSerializerContext;
