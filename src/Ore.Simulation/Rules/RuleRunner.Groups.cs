// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.ExceptionServices;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Groups;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Keeps who is a member of which group. The rules of the members say so, and everything here follows from them.</content>
internal sealed partial class RuleRunner
{
    // By group, with the membership that began first before the others. A group without members is not here.
    private readonly Dictionary<EntityId, List<EntityId>> _memberships = [];
    private readonly Dictionary<EntityId, EntityId> _membershipOf = [];

    // What nobody was told yet. Without a reason somebody has joined.
    private readonly List<(EntityId Group, EntityId Who, EndReason? Left)> _groupNews = [];

    // The groups whose leader, absence or end is to be looked at.
    private readonly List<EntityId> _unsettledGroups = [];

    private readonly HashSet<EntityId> _leftBySomebody = [];

    public Request<LeaderSet> AskToSetLeader(in SetLeader request, EntityId asker) => AskFor(_schema.SetLeader, request, asker);

    public bool IsGroup(EntityId entity) => Store.Has(entity, _schema.Group);

    public bool TryGetGroup(EntityId who, out EntityId group)
    {
        bool isMember = _membershipOf.TryGetValue(who, out EntityId use);
        group = isMember ? GroupOf(use) : default;
        return isMember;
    }

    public EntityId LeaderOf(EntityId group) =>
        Store.TryGetTarget(group, _schema.Leader, out EntityId leader) && Exists(leader) ? leader : default;

    public EntityId MembershipOf(EntityId who) => _membershipOf.GetValueOrDefault(who);

    [NoAllocation]
    public void FindMembers(EntityId group, List<EntityId> found)
    {
        found.Clear();
        foreach (EntityId use in _memberships.GetValueOrDefault(group) ?? _none)
        {
            found.Add(OwnerOf(use));
        }
    }

    private EntityId GroupOf(EntityId use) => ((Member)ParametersOf(use)).Group;

    private void ListMembership(EntityId use)
    {
        if (ParametersOf(use) is not Member { Group: var group })
        {
            return;
        }
        if (!_memberships.TryGetValue(group, out List<EntityId>? uses))
        {
            uses = RentList();
            _memberships.Add(group, uses);
        }
        uses.Add(use);
        SortBySerial(uses);
        _membershipOf[OwnerOf(use)] = use;
    }

    private void NoteJoining(EntityId use)
    {
        if (ParametersOf(use) is Member { Group: var group })
        {
            EntityId who = OwnerOf(use);
            _groupNews.Add((group, who, null));
            NoteChange(who);
            SettleGroupLater(group);
            EmptyLater(who);
        }
    }

    private void EndMembership(EntityId use, EndReason reason)
    {
        if (ParametersOf(use) is not Member { Group: var group })
        {
            return;
        }
        EntityId who = OwnerOf(use);
        List<EntityId> uses = _memberships[group];
        uses.Remove(use);
        if (uses.Count == 0)
        {
            _memberships.Remove(group);
            ReturnList(uses);
        }
        // Whoever joins another group is in that one already.
        int before = _groupNews.Count;
        if (_membershipOf[who] == use)
        {
            _membershipOf.Remove(who);
        }
        else
        {
            before = FindLastNewsOf(who);
        }
        _groupNews.Insert(before < 0 ? _groupNews.Count : before, (group, who, reason));
        if (Store.TryGetTarget(group, _schema.SetLeaderLink, out EntityId leader) && leader == who)
        {
            Store.Clear(group, _schema.SetLeaderLink);
        }
        NoteChange(who);
        _leftBySomebody.Add(group);
        SettleGroupLater(group);
    }

    private int FindLastNewsOf(EntityId who)
    {
        for (int index = _groupNews.Count - 1; index >= 0; index--)
        {
            if (_groupNews[index].Who == who && _groupNews[index].Left is null)
            {
                return index;
            }
        }
        return -1;
    }

    private void EndMembershipsIn(EntityId group)
    {
        if (_memberships.TryGetValue(group, out List<EntityId>? uses))
        {
            foreach (EntityId use in uses.ToArray())
            {
                if (Exists(use))
                {
                    EndRule(use, EndReason.BondEnded);
                }
            }
        }
    }

    private void TellGroupNews()
    {
        for (int index = 0; index < _groupNews.Count; index++)
        {
            (EntityId group, EntityId who, EndReason? left) = _groupNews[index];
            if (left is { } reason)
            {
                TellGroup(group, who, new MemberLeft(group, who, reason));
            }
            else
            {
                TellGroup(group, who, new MemberJoined(group, who));
            }
        }
        _groupNews.Clear();
    }

    private void TellGroup<TEvent>(EntityId group, EntityId alsoTo, in TEvent happened)
        where TEvent : struct
    {
        long until = _nextOrder;
        List<EntityId> told = RentList();
        FindMembers(group, told);
        if (alsoTo != default && !told.Contains(alsoTo))
        {
            told.Add(alsoTo);
        }
        Landing.Begin("ore:group");
        Landing.AddTarget(group);
        Events.Note(group, rule: default, happened);
        TellOwner(group, new EventCall<TEvent>(happened));
        foreach (EntityId who in told)
        {
            TellOwner(who, new EventCall<TEvent>(happened));
        }
        TellOthers(group, happened);
        TellWatchers(group, new WatchedCall<TEvent>(group, happened), until);
        foreach (EntityId who in told)
        {
            TellWatchers(who, new WatchedCall<TEvent>(who, happened), until);
        }
        TellWatchersInRoles(group, happened, until);
        ReturnList(told);
    }

    public void SettleGroupLater(EntityId group)
    {
        if (!_unsettledGroups.Contains(group))
        {
            _unsettledGroups.Add(group);
        }
    }

    public void SettleGroupOf(EntityId who)
    {
        if (TryGetGroup(who, out EntityId group))
        {
            SettleGroupLater(group);
        }
    }

    // Once for all that has happened to the members of a group, so that two who die together do not lead one after the other. What it leads to for groups
    // waits for the next round. Without a limit two who both want to lead would go on for ever.
    private bool SettleGroups(int round)
    {
        if (_unsettledGroups.Count == 0)
        {
            return false;
        }
        SortBySerial(_unsettledGroups);
        if (round == LongestChain)
        {
            EntityId first = _unsettledGroups[0];
            // Nothing of it is in a save, and the next step would only go round again.
            _unsettledGroups.Clear();
            _leftBySomebody.Clear();
            ReportError(default, $"What changed in groups led to more changes for {round} rounds, the last in {(TryGetName(first, out DefinitionId name) ? $"'{name}'" : first)}. They stay as they are.");
            return false;
        }
        // What is added meanwhile comes behind those of this round.
        for (int left = _unsettledGroups.Count; left > 0; left--)
        {
            EntityId group = _unsettledGroups[0];
            _unsettledGroups.RemoveAt(0);
            bool wasLeft = _leftBySomebody.Remove(group);
            if (!Exists(group))
            {
                continue;
            }
            List<EntityId> members = RentList();
            FindMembers(group, members);
            if (members.Count == 0)
            {
                if (wasLeft)
                {
                    AskToRemove(group, default);
                }
            }
            else
            {
                bool isAway = AreAllAway(members);
                if (isAway != IsAway(group))
                {
                    SetAway(group, isAway);
                    SettleAll();
                }
                // Whoever led it before it left leads it until somebody is back.
                if (!isAway || !members.Contains(LeaderOf(group)))
                {
                    ChangeLeader(group, members);
                }
            }
            ReturnList(members);
            LandAll();
        }
        return true;
    }

    private void ChangeLeader(EntityId group, List<EntityId> members)
    {
        EntityId before = Store.TryGetTarget(group, _schema.Leader, out EntityId leader) ? leader : default;
        EntityId now = Store.TryGetTarget(group, _schema.SetLeaderLink, out EntityId set) && CanLead(group, set) ? set : FindStandIn(group, members);
        if (now == before)
        {
            return;
        }
        if (now == default)
        {
            Store.Clear(group, _schema.Leader);
        }
        else
        {
            Store.Link(group, _schema.Leader, now);
        }
        NoteChange(group);
        TellGroup(group, default, new LeaderChanged(group, before, now));
        SettleAll();
    }

    private bool AreAllAway(List<EntityId> members)
    {
        foreach (EntityId member in members)
        {
            if (!IsAway(member))
            {
                return false;
            }
        }
        return true;
    }

    private bool CanLead(EntityId group, EntityId who)
    {
        if (!Exists(who) || IsAway(who) || ConditionOf(who) != LifeCondition.Up || GetSideOf(who) != who)
        {
            return false;
        }
        try
        {
            return _schema.GroupOptions?.CanLead?.Invoke(View, group, who) != false;
        }
        catch (Exception error)
        {
            Report(MemberRule.Name, default, error);
            return true;
        }
    }

    private EntityId FindStandIn(EntityId group, List<EntityId> members)
    {
        if (_schema.GroupOptions?.FindStandIn is { } find)
        {
            try
            {
                EntityId found = find(View, group);
                return found == default || members.Contains(found)
                    ? found
                    : throw new InvalidOperationException($"{found} was to lead {group} and is not a member.");
            }
            catch (Exception error)
            {
                ReportFailure(MemberRule.Name, default, error);
                if (ThrowsOnError)
                {
                    ExceptionDispatchInfo.Throw(error);
                }
            }
        }
        foreach (EntityId member in members)
        {
            if (CanLead(group, member))
            {
                return member;
            }
        }
        return default;
    }
}
