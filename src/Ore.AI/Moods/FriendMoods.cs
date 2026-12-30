// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Moods;

/// <summary>Something happened to one of the group, see <see cref="MoodEvent.FriendDied"/> and <see cref="MoodEvent.FriendMood"/>.</summary>
/// <param name="Who">Who hears of it.</param>
/// <param name="Friend">To whom it happened.</param>
/// <param name="On">What.</param>
/// <param name="Mood">The mood that the friend is in now, if it is that.</param>
/// <param name="Source">Who caused it, or the default.</param>
/// <param name="IsLeader">Whether the friend leads the group.</param>
/// <param name="Place">Where the friend was, or null if they had no place.</param>
internal readonly record struct FriendEvent(EntityId Who, EntityId Friend, MoodEvent On, DefinitionId Mood, EntityId Source, bool IsLeader, Vector3? Place);

/// <summary>A mood of a kind has begun to hold a stage, or no longer holds one, so the others of that kind look again.</summary>
/// <param name="Who">Whose mood.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Mood">The mood.</param>
internal readonly record struct MoodOfKindChanged(EntityId Who, DefinitionId Kind, DefinitionId Mood);

/// <summary>Hears for the whole world who dies, for moods that a death in the group raises.</summary>
internal sealed record MoodsOfAll : RuleParameters
{
    public static MoodsOfAll Instance { get; } = new();
}

internal sealed class MoodsOfAllRule(GameMoods moods) : Rule<MoodsOfAll>, IReactInRole<Died, AsPlace>
{
    private static readonly Refusal HearsAlready = new("the world hears it already") { Kind = new("ore:same-as-present") };

    private readonly GameMoods _moods = moods;

    protected override StackId? GetStack(MoodsOfAll parameters) => new("ai:moods");

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<MoodsOfAll> arriving) => StackAnswer.KeepPresent(HearsAlready);

    public void ReactInRole(RuleContext rule, in Died happened, AsPlace role) => _moods.TellFriends(rule, happened.Who, MoodEvent.FriendDied, default, happened.Source);
}
