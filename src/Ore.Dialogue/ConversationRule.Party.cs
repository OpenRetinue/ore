// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Formations;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <content>Walking up, and gathering the party.</content>
internal sealed partial class ConversationRule
{
    // Once for each talk.
    [IgnoreAllocation]
    private Approach ApproachOf(Conversation talk, bool needsSight) => new(talk.Listener, _options.Distance, talk.WalkSpeed!.Value)
    {
        TakesPlace = false,
        NeedsReach = needsSight,
        FollowsStyle = false,
    };

    private void WalkUp(RuleContext rule, bool needsSight)
    {
        EntityId walk = rule.Attach(rule.Owner, ApproachOf(Parameters(rule), needsSight), Lasts.WhileAwake);
        SetState(rule, State(rule) with { Step = ConversationStep.Walks, Approach = new WeakId(walk), NeedsSight = needsSight });
    }

    // The text is chosen again once they are there, since it can depend on who is.
    private void CallParty(RuleContext rule)
    {
        if (FindNode(Parameters(rule), rule.Owner, rule.World) is not { } node || _options.Script.Find(node)?.GathersParty != true)
        {
            return;
        }
        SetState(rule, State(rule) with { Start = node, GathersParty = true });
        rule.Watch(Parameters(rule).Listener);
        WatchAll(rule, State(rule));
        SendParty(rule, WhereToStand(rule), FindParty(rule));
    }

    // Once for each gathering.
    [IgnoreAllocation]
    private static List<EntityId> FindParty(RuleContext rule)
    {
        List<EntityId> party = [.. Gathering.FindParty(rule.World, rule.Owner)];
        party.Remove(rule.Owner);
        party.Remove(Parameters(rule).Listener);
        return party;
    }

    // As if the speaker went in a straight line.
    private NavigationPlace WhereToStand(RuleContext rule)
    {
        NavigationPlace listener = rule.World.GetPlaceOnGround(Parameters(rule).Listener);
        Vector3 way = (rule.World.GetPlace(rule.Owner).Position - listener.Position) with { Y = 0 };
        return way.Length() <= _options.Distance
            ? rule.World.GetPlaceOnGround(rule.Owner)
            : listener with { Position = listener.Position + (Vector3.Normalize(way) * _options.Distance) };
    }

    // Once for each gathering, and once more if the listener has walked off.
    [IgnoreAllocation]
    private void SendParty(RuleContext rule, NavigationPlace middle, List<EntityId> party)
    {
        WorldView world = rule.World;
        Vector3 toward = world.GetPlaceOnGround(Parameters(rule).Listener).Position;
        IReadOnlyList<(EntityId Who, NavigationPlace Place)> places = FormationPlaces.FindBehind(world, rule.Owner, middle, toward, party);
        foreach ((EntityId who, NavigationPlace place) in places)
        {
            Gathering.Send(rule, who, new Gather(place, _options.Orders.GetSpeed?.Invoke(world, who) ?? Parameters(rule).WalkSpeed!.Value));
        }
        SetState(rule, State(rule) with { Middle = places.Count > 0 ? middle : null });
    }

    // The listener waits with the speaker for the party.
    [IgnoreAllocation]
    private void HoldListener(RuleContext rule)
    {
        EntityId listener = Parameters(rule).Listener;
        if (Check(Parameters(rule), rule.Owner, rule.World) is { } why)
        {
            rule.Fail(why);
            return;
        }
        NavigationPlace own = rule.World.GetPlaceOnGround(rule.Owner);
        if (State(rule).Middle is not { } middle)
        {
            SendParty(rule, own, FindParty(rule));
        }
        else if (Vector3.Distance(middle.Position, own.Position) > FarFromExpected)
        {
            List<EntityId> sent = [];
            Gathering.FindSent(rule, _options.Orders, sent);
            Gathering.Release(rule);
            SendParty(rule, own, sent);
        }
        rule.Attach(new Attach(listener, new TakesPart(IsHeld: true)) { Lasts = Lasts.WithRule }, out EntityId held).IfRefused(static (rule, refusal) => rule.Fail(refusal));
        SetState(rule, State(rule) with { Step = ConversationStep.Waits, Held = new WeakId(held) });
        WaitForParty(rule);
    }

    private static void WaitForParty(RuleContext rule)
    {
        rule.StopTimer(ConversationTimer.Gathered);
        rule.StartTimer(ConversationTimer.Look, LookSeconds, repeat: true);
    }

    // A talk gathers its people once, with a cast, a set and the parts as parameter objects.
    [IgnoreAllocation]
    private void Gather(RuleContext rule)
    {
        (EntityId speaker, EntityId listener) = (rule.Owner, Parameters(rule).Listener);
        bool isListenerHeld = State(rule).Held is not null;
        // The game was asked whether they talk to each other before the listener was held.
        Refusal? why = !isListenerHeld ? Check(Parameters(rule), speaker, rule.World)
            : FindNode(Parameters(rule), speaker, rule.World) is null ? NothingToSay
            : null;
        if (why is not null)
        {
            rule.Fail(why);
            return;
        }
        List<CastMember> cast = [new(ConversationOptions.Speaker, speaker), new(ConversationOptions.Listener, listener)];
        HashSet<EntityId> held = [listener];
        foreach (ConversationRole role in _options.Roles)
        {
            if (role.Find(rule.World, speaker, listener) is var who && rule.World.IsUp(who))
            {
                cast.Add(new CastMember(role.Name, who));
                if (role.IsHeld && who != speaker)
                {
                    held.Add(who);
                }
            }
        }
        string node = FindNode(Parameters(rule), speaker, rule.World)!;
        EntityId[] people = [.. cast.Select(one => one.Who).Distinct().Where(who => who != listener || !isListenerHeld)];
        SetState(rule, State(rule) with
        {
            Step = ConversationStep.Gathers,
            Missing = people.Length,
            Start = node,
            Node = node,
        });
        foreach (EntityId who in people)
        {
            TakesPart part = new(held.Contains(who), who == speaker ? cast : null);
            rule.Attach(new Attach(who, part) { Lasts = Lasts.WithRule }, out EntityId use)
                .Then((rule, _) => NoteJoined(rule))
                .IfRefused((rule, refusal) => rule.Fail(refusal));
            if (who == speaker)
            {
                SetState(rule, State(rule) with { Cast = new WeakId(use) });
            }
        }
    }

    private void NoteJoined(RuleContext rule)
    {
        ConversationState state = State(rule) with { Missing = State(rule).Missing - 1 };
        SetState(rule, state);
        if (state.Missing > 0)
        {
            return;
        }
        if (_options.Script.Find(state.Node) is not { } settings)
        {
            NoText(rule, state);
            return;
        }
        WatchAll(rule, state);
        if (!settings.Turns)
        {
            Begin(rule);
            return;
        }
        (EntityId speaker, EntityId listener) = (rule.Owner, Parameters(rule).Listener);
        SetState(rule, state with
        {
            Step = ConversationStep.Turns,
            SpeakerTurns = Turn(rule, speaker, listener),
            ListenerTurns = Turn(rule, listener, speaker),
        });
        rule.StartTimer(ConversationTimer.Turned, _options.MostSecondsToTurn);
    }

    private static void WatchAll(RuleContext rule, ConversationState state)
    {
        foreach ((_, EntityId who) in Conversations.CastOf(rule.World, state))
        {
            if (who != rule.Owner)
            {
                rule.Watch(who);
            }
        }
        if (rule.World.TryGetGroup(rule.Owner, out EntityId group))
        {
            rule.Watch(group);
            List<EntityId> members = [];
            rule.World.FindMembers(group, members);
            foreach (EntityId member in members)
            {
                if (member != rule.Owner)
                {
                    rule.Watch(member);
                }
            }
        }
    }
}
