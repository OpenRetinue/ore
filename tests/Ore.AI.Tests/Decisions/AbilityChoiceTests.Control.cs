// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Tests.Decisions;

/// <summary>Fights with somebody who is controlled for a time.</summary>
public sealed partial class AbilityChoiceTests
{
    private readonly List<string> _fight = [];

    private void Control(EntityId who, EntityId by) =>
        _world.Attach(new Attach(who, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new("controlled")]))) { Source = by });

    private void StartControl(params string[] abilities)
    {
        _moreFiles.AddRange(HowToPageTests.Answers["Mind control"].Where(static file => file.Path.EndsWith("control.json", StringComparison.Ordinal)));
        Start(abilities);
    }

    private void NoteFight(params (EntityId Who, string Name)[] all)
    {
        string Name(EntityId who) => all.FirstOrDefault(one => one.Who == who).Name ?? "nobody";
        _world.Events.Listen<Struck>(told => _fight.Add($"{Name(told.Event.Outcome.Context.Source)} > {Name(told.Event.Outcome.Context.Target)}"));
        _world.Events.Listen<AbilityEnded>(told => _fight.Add($"{Name(told.Event.User)} {told.Event.Reason}"));
        _world.Events.Listen<AbilityStarted>(told => _fight.Add($"{Name(told.Event.User)} starts"));
    }

    [TestMethod]
    public void WhoeverIsControlledFightsTheirPackForATimeAndNobodyEndsASwingAtAFriend()
    {
        StartControl(Jab);
        EntityId hero = Create(0, 0, MakeRules(new UseAbilities(), "jab"));
        EntityId ogre = Create(0.9f, 0, MakeRules(new UseAbilities(), "jab"));
        EntityId mate = Create(1.8f, 0, MakeRules(new UseAbilities(), "jab"));
        _enemies.UnionWith([ogre, mate]);
        NoteFight((hero, "hero"), (ogre, "ogre"), (mate, "mate"));
        while (!(_fight.Contains("ogre starts") && _fight.Contains("hero starts")))
        {
            Run(0.05f);
        }
        _fight.Clear();

        Control(ogre, hero);
        Run(0.1f);

        Assert.Contains("ogre Failed", _fight);
        Assert.Contains("hero Failed", _fight);
        _fight.Clear();
        Run(3);
        SaveAndLoad();
        NoteFight((hero, "hero"), (ogre, "ogre"), (mate, "mate"));
        Run(3);
        Assert.Contains("ogre > mate", _fight);
        Assert.IsFalse(_fight.Contains("ogre > hero") || _fight.Contains("hero > ogre"), string.Join('\n', _fight));

        Run(6.5f);
        _fight.Clear();
        Run(4);
        Assert.Contains("ogre > hero", _fight);
        Assert.IsFalse(_fight.Contains("ogre > mate") || _fight.Contains("mate > ogre"), string.Join('\n', _fight));
    }

    [TestMethod]
    public void WhoeverIsControlledAndHasNobodyToFightStandsStill()
    {
        StartControl(Jab);
        EntityId hero = Create(0, 0, MakeRules(new UseAbilities(), "jab"));
        EntityId ogre = Create(4, 0, MakeRules(new UseAbilities(), "jab"));
        _enemies.Add(ogre);
        NoteFight((hero, "hero"), (ogre, "ogre"));
        Run(0.5f);
        Control(ogre, hero);
        Run(1);
        _fight.Clear();
        Vector3 place = _world.View.GetPlace(ogre).Position;

        Run(5);

        Assert.IsEmpty(_fight, string.Join(",", _fight));
        Assert.AreEqual(place, _world.View.GetPlace(ogre).Position);
    }

    [TestMethod]
    public void AControlledHeroFightsWithoutTheirPlayerAndLeadsAgainAfterwards()
    {
        _moreFiles.AddRange(HowToPageTests.Answers["Mind control"].Where(static file => file.Path.EndsWith("control.json", StringComparison.Ordinal)));
        (EntityId party, EntityId hero, EntityId companion) = StartParty();
        EntityId other = Create(9, -1, [.. MakeRules(new UseAbilities(), "jab")[..2]]);
        _world.Attach(other, new Member(party));
        _world.Attach(party, new Formation([new FormationPlace(-1, 3), new FormationPlace(1, 3)]));
        foreach (RuleParameters rule in MakeRules(new UseAbilities(), "jab")[..2])
        {
            _world.Attach(hero, rule);
        }
        EntityId mage = Create(-19, 0, []);
        _enemies.Add(mage);
        _world.SetLeader(new(party, hero));
        Run(2);
        using PlayerOrders orders = new();
        orders.Begin(_world);
        WalkOrder walk = new(new(new Vector3(0, 0, 0)), 3);
        orders.Give(_orders.Walk, hero, walk);
        Run(0.2f);
        NoteFight((hero, "hero"), (companion, "companion"), (other, "other"));

        Control(hero, mage);
        Run(0.1f);

        Assert.AreEqual(companion, _world.View.GetLeader(party));
        Refusal? refusal = orders.Check(_orders.Walk, hero, walk);
        Assert.AreEqual((new DefinitionId("ore:controlled"), mage), (refusal?.Kind ?? default, refusal?.About ?? default));
        OrderReply shared = orders.Give(FormationOrders.Walk, [hero], new FormationWalkOrder(walk.To, walk.Speed, []));
        Assert.AreEqual(new DefinitionId("ore:controlled"), shared.Refusal?.Kind);
        Run(6);
        string fight = string.Join(",", _fight);
        Assert.IsTrue(_fight.Contains("hero > companion") || _fight.Contains("hero > other"), fight);
        Assert.Contains("other > hero", _fight, fight);

        Run(6.5f);
        _fight.Clear();
        Vector3 place = _world.View.GetPlace(hero).Position;
        Run(3);
        Assert.AreEqual(hero, _world.View.GetLeader(party));
        Assert.IsEmpty(_fight, string.Join(",", _fight));
        Assert.AreEqual(place, _world.View.GetPlace(hero).Position);

        Assert.IsNull(orders.Give(_orders.Walk, hero, walk with { To = new(place - new Vector3(8, 0, 0)) }).Refusal);
        Run(6);
        Assert.IsLessThan(5, MetersBetween(_world.View, hero, companion));
        Assert.IsLessThan(5, MetersBetween(_world.View, hero, other));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatCameBetweenTheOrdersOfAPlayerEndsAsTheControlBegins(bool hasBrain)
    {
        if (hasBrain)
        {
            StartControl(Hack, Mend);
        }
        else
        {
            _moreFiles.Add(("statuses/control.json", """[{ "id": "controlled", "seconds": 12, "gives": { "side": { "rule": "ore:controlled" } } }]"""));
            Start(Hack, Mend);
        }
        (EntityId hero, _) = BeginAttack("jab", "mend");
        EntityId mage = CreateEnemy(-9);
        Switch(hero, "mend", isOn: true);
        RunUntilUsing(hero, "mend");
        _ended.Clear();

        Control(hero, mage);
        Run(0.1f);

        Assert.Contains(EndReason.Cancelled, _ended);
    }

    [TestMethod]
    public void AControlThatIsRenewedWhileTheControllerIsSureToComeBackGoesOn()
    {
        StartControl(Jab);
        EntityId hero = Create(0);
        EntityId ogre = CreateEnemy(3);
        Control(ogre, hero);
        Run(0.1f);
        _world.Leave(hero, keepsBonds: true);
        Run(0.1f);

        Control(ogre, hero);
        Run(0.1f);

        Assert.AreEqual(hero, _world.View.GetSideOf(ogre));
    }

    [TestMethod]
    public void ControlEndsWithTheController()
    {
        StartControl(Jab);
        EntityId hero = Create(0);
        EntityId ogre = CreateEnemy(3);
        Control(ogre, hero);
        Run(0.1f);
        Assert.AreEqual(hero, _world.View.GetSideOf(ogre));

        _world.Request(_life.Kill, new Kill(hero));
        Run(0.1f);

        Assert.AreEqual(ogre, _world.View.GetSideOf(ogre));
        Assert.IsFalse(GameStatuses.Has(_world.View, ogre, new("controlled")));
    }
}
