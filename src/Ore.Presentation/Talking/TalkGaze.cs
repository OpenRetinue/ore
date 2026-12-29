// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Dialogue;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.State;

namespace Ore.Presentation.Talking;

/// <summary>Lets all in a talk look at whoever says the line, and that one at the one whom they talk to. Give it to the <see cref="WorldBodyReader"/>.</summary>
/// <param name="conversations">The talks of the game.</param>
/// <param name="isBusy">Whether somebody has other things to look at although they are in a talk, such as a fight, or null. Whoever uses an ability is busy without it.</param>
/// <param name="reach">How many metres away from the others somebody can be. Whoever has walked further off looks where they go.</param>
/// <param name="chest">How much of the turn their chests take, as <see cref="GazeTarget.Chest"/>.</param>
public sealed class TalkGaze(Conversations conversations, Func<WorldView, EntityId, bool>? isBusy = null, float reach = 8, float? chest = null) : IGazeSource
{
    private const int LeastToSweep = 16;

    private readonly Dictionary<EntityId, Talk> _talks = [];
    private long _generation;
    private int _sweepAt = LeastToSweep;

    /// <inheritdoc />
    public GazeTarget? Find(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!conversations.TryFind(world, who, out EntityId id) || Abilities.TryGetProgress(world, who, out _) || isBusy?.Invoke(world, who) == true || Read(world, id) is not { } talk)
        {
            return null;
        }
        // Without a line, or with one of somebody without a role, the two look at each other.
        EntityId says = talk.Says != default ? talk.Says : who == talk.Speaker ? talk.Listener : talk.Speaker;
        EntityId target = says != who ? says : who == talk.Speaker ? talk.Listener : talk.Speaker;
        return target != default && target != who && world.TryGetPosition(who, out Vector3 here) && world.TryGetPosition(target, out Vector3 there) && Vector3.Distance(here, there) <= reach
            ? new GazeTarget(new BodyTarget(target)) { Chest = chest } : null;
    }

    // The text is gone through once for each pause.
    private Talk? Read(WorldView world, EntityId id)
    {
        if (_generation != world.Generation)
        {
            _talks.Clear();
            _generation = world.Generation;
        }
        if (Conversations.FindPause(world, id) is not { } pause)
        {
            return null;
        }
        if (_talks.TryGetValue(id, out Talk known) && known.Pause == pause)
        {
            return known;
        }
        if (!conversations.TryGetView(world, id, out ConversationView? view))
        {
            return null;
        }
        if (_talks.Count >= _sweepAt)
        {
            foreach (EntityId old in _talks.Keys)
            {
                if (!world.Exists(old))
                {
                    _talks.Remove(old);
                }
            }
            _sweepAt = Math.Max(LeastToSweep, 2 * _talks.Count);
        }
        ScriptLine? line = view!.Waits switch
        {
            LinePause said => said.Line,
            ChoicePause asked => asked.Line,
            _ => null,
        };
        return _talks[id] = new Talk(pause, line is null ? default : view.GetSpeaker(line), view.Roles.GetValueOrDefault(ConversationOptions.Speaker), view.Roles.GetValueOrDefault(ConversationOptions.Listener));
    }

    private readonly record struct Talk(int Pause, EntityId Says, EntityId Speaker, EntityId Listener);
}
