// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    [DataRow("dies", 70)]
    [DataRow("dies of nobody", 70)]
    [DataRow("dies and is removed", 70)]
    [DataRow("dies and is removed, around the user", 70)]
    [DataRow("dies as the killer is removed", 70)]
    [DataRow("dies of a reaction", 70)]
    [DataRow("is removed", 100)]
    public void WhatADeathDoesNeedsNobodyWhoTookPartInIt(string what, double life)
    {
        Start(enemyAt: 3, what.EndsWith("around the user", StringComparison.Ordinal) ? Burst.Replace("\"sphere\"", "\"around\": \"user\", \"sphere\"", StringComparison.Ordinal) : Burst);
        EntityId keg = MakeKeg(1.5f);
        EntityId killer = Create(9);
        Run(1);
        if (what != "is removed")
        {
            _world.Request(_life.Harm, new Harm(keg, 100) { Source = what == "dies of nobody" ? default : killer, IsReaction = what == "dies of a reaction" });
        }
        if (what == "is removed" || what.StartsWith("dies and is removed", StringComparison.Ordinal))
        {
            _world.Remove(keg);
        }
        else if (what == "dies as the killer is removed")
        {
            _world.Remove(killer);
        }
        Run(3);
        Assert.AreEqual(life, View.Get(_enemy, _life));
    }

    [TestMethod]
    public void WhatEndsWithADeathStillCountsForWhatTheDeathDoes()
    {
        Start(enemyAt: 3, Burst);
        EntityId keg = MakeKeg(1.5f);
        _world.Attach(keg, new HarmBonus { Share = 1 });
        Run(1);
        Strike(keg, _user, 100);
        Run(2);
        Assert.AreEqual(40, View.Get(_enemy, _life));
    }

    [TestMethod]
    public void NoReactionAnswersWhatADeathDoesAndItComesAgainWithTheNextDeath()
    {
        Start(enemyAt: 3, Burst.Replace("\"source\": \"killer\", ", "", StringComparison.Ordinal), Thorns);
        EntityId keg = MakeKeg(1.5f);
        _world.Attach(_enemy, new KnownAbilities([new(Find("thorns"))]));
        Run(1);
        foreach (double life in (double[])[70, 40])
        {
            _told.Clear();
            Strike(keg, _user, 100);
            Run(1);
            _world.Request(_life.Revive, new Revive(keg, 10));
            Run(2);
            AssertTold("harmed by ", "used burst", "harmed by burst", "harmed by burst");
            Assert.AreEqual(life, View.Get(_enemy, _life));
        }
    }

    [TestMethod]
    [DataRow(3f, 70)]
    [DataRow(9f, 100)]
    public void ADeathCanStrikeWhoeverCausedItWithinItsRange(float at, double life)
    {
        Start(enemyAt: at, """ "id": "burst", "on": "dies", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "least": 30 }] } }] """);
        EntityId keg = MakeKeg(1.5f);
        Run(1);
        Strike(keg, _enemy, 100);
        Run(2);
        Assert.AreEqual((life, 100), (View.Get(_enemy, _life), View.Get(_user, _life)));
    }

    [TestMethod]
    [DataRow("\"on\": [\"dies\", \"kills\"], \"targets\": \"self\"", "alone in its list")]
    [DataRow("\"on\": \"dies\", \"targets\": \"point\", \"range\": { \"most\": 3 }", "not to 'point'")]
    [DataRow("\"on\": \"dies\", \"targets\": \"self\", \"windUp\": 1", "without 'windUp'")]
    [DataRow("\"on\": \"kills\", \"source\": \"killer\", \"targets\": \"self\"", "'on' of 'dies'")]
    public void WrongAnswerToADeathIsAProblem(string members, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build($$""" "id": "a", {{members}}, "do": [{ "gives": { "mana": 1 }, "to": "user" }] """)).Message);

    [TestMethod]
    public void ADeathStrikesNobodyWithoutATarget() =>
        Assert.Contains("needs a target", Assert.ContainsSingle(Build(""" "id": "a", "on": "dies", "targets": "self", "do": [{ "strike": { "harm": [{ "least": 1 }] } }] """)).Message);
}
