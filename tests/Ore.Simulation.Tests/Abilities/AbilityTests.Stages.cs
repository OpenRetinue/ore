// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    public void EndOfOneIsToldBeforeTheStartOfTheNext()
    {
        Start(enemyAt: 5, """ "id": "shout", "targets": "self", "recovery": 1, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("shout"), new(_user)));
        Run(2);
        Walk();
        Run(2);
        Assert.IsNull(_abilities.Use(_world, _user, Find("shout"), new(_user)));
        Run(10);
        AssertTold("started shout", "used shout", "ended shout: Finished", "started shout", "used shout");
    }

    [TestMethod]
    [DataRow("stunned")]
    [DataRow("killed")]
    public void NobodyPaysForWhatEndsAsItBegins(string what)
    {
        Start(enemyAt: 5, $"{Bolt}, \"paysAt\": \"start\"");
        _world.Attach(_user, new Curse(what, AtStart: true));
        Use("bolt");
        Run(3);
        Assert.AreEqual(50, Mana);
        Assert.IsNull(_abilities.GetStatus(View, _user, Find("bolt")).Cooldown);
    }

    [TestMethod]
    [DataRow("nothing")]
    [DataRow("walk")]
    [DataRow("stun")]
    public void ChannelEndsWithItsActionAndDoesNotBeginAgain(string what)
    {
        Start(enemyAt: 5, """
            "id": "drain", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.2, "lasts": 2, "recovery": 0.3, "costs": { "mana": 10 },
            "leaves": { "attach": { "rule": "note" }, "to": "target", "until": ["action", "target"] }
            """);
        Use("drain");
        Run(6);
        Assert.IsTrue(Has(_enemy, typeof(Note)));
        EntityId stun = default;
        if (what == "walk")
        {
            Walk();
        }
        else if (what == "stun")
        {
            stun = _world.Attach(_user, new Holds("stunned"));
        }
        Run(1);
        Assert.AreEqual(what == "nothing", Has(_enemy, typeof(Note)));
        if (stun != default)
        {
            _world.End(stun);
        }
        Run(30);
        Assert.IsFalse(Has(_enemy, typeof(Note)));
        Assert.AreEqual(40, Mana);
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
    }

    [TestMethod]
    [DataRow("removed")]
    [DataRow("away")]
    public void ChannelEndsWithAUserWhoIsGone(string how)
    {
        Start(enemyAt: 5, """
            "id": "drain", "targets": "enemy", "range": { "most": 8 }, "lasts": 2, "leaves": { "attach": { "rule": "note" }, "to": "target", "until": ["action", "target"] }
            """);
        Use("drain");
        Run(3);
        Assert.IsTrue(Has(_enemy, typeof(Note)));
        if (how == "removed")
        {
            _world.Remove(_user);
        }
        else
        {
            _world.Leave(_user);
        }
        Run(2);
        Assert.IsFalse(Has(_enemy, typeof(Note)));
    }

    [TestMethod]
    [DataRow("target", false)]
    [DataRow("bystander", true)]
    [DataRow("nobody", true, DisplayName = "A rule of the game refuses what it leaves")]
    public void AChannelEndsAtOnceOnlyIfItsEffectKillsTheTarget(string killed, bool goesOn)
    {
        Start(enemyAt: 5, """
            "id": "drain", "targets": "enemy", "range": { "most": 8 }, "costs": { "mana": 10 }, "cooldown": { "seconds": 9 }, "lasts": 2, "recovery": 0.5,
            "do": [{ "area": { "around": "target", "sphere": 3, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": 60 }] } }] } }],
            "leaves": { "attach": { "rule": "note" }, "to": "target", "until": ["action", "target"] }
            """);
        EntityId bystander = Create(6);
        Run(1);
        if (killed == "nobody")
        {
            _world.Attach(_user, new LeavesNothing());
        }
        else
        {
            _world.Request(_life.Harm, new Harm(killed == "target" ? _enemy : bystander, 50));
        }
        Use("drain");
        Run(3);

        Assert.AreEqual((killed == "target", killed == "bystander"), (_life.IsDead(View, _enemy), _life.IsDead(View, bystander)));
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out AbilityProgress progress));
        Assert.AreEqual(goesOn ? AbilityStage.Lasts : AbilityStage.Recovery, progress.Stage);
        Assert.AreEqual(40, Mana);
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetCooldown(View, _user, _abilities.Find(new("drain"))!, out _));
    }

    [TestMethod]
    public void AWindUpEndsAtOnceWhenItsTargetIsRemoved()
    {
        Start(enemyAt: 2, """ "id": "slow", "targets": "enemy", "range": { "most": 5 }, "windUp": 2, "do": [{ "strike": { "harm": [{ "least": 1 }] } }] """);
        Assert.IsNull(Use("slow"));
        Run(2);
        _world.Remove(_enemy);
        Run(1);
        Assert.IsFalse(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out _));
    }

    [TestMethod]
    public void ProgressSaysTheStageAndItsSeconds()
    {
        Start(enemyAt: 5, """
            "id": "drain", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.2, "lasts": 2, "recovery": 0.3,
            "leaves": { "attach": { "rule": "note" }, "to": "target", "until": ["action", "target"] }
            """);
        Use("drain");
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out AbilityProgress progress));
        Assert.AreEqual((new DefinitionId("drain"), AbilityStage.WindUp, 0f, 0.2f), (progress.Ability, progress.Stage, progress.Seconds, progress.StageSeconds));
        Run(7);
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out progress));
        Assert.AreEqual((AbilityStage.Lasts, 0.5f, 2f), (progress.Stage, progress.Seconds, progress.StageSeconds), $"{progress}");
        Run(16);
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out progress));
        Assert.AreEqual((AbilityStage.Recovery, 0.3f), (progress.Stage, progress.StageSeconds));
        Run(10);
        Assert.IsFalse(Simulation.Abilities.Abilities.TryGetProgress(View, _user, out _));
    }

    [TestMethod]
    [DataRow("killed", false)]
    [DataRow("killed", true)]
    [DataRow("stunned", false)]
    [DataRow("stunned", true)]
    [DataRow("removed", false)]
    [DataRow("removed", true)]
    public void ThereIsNeverACostWithoutTheEffect(string what, bool afterThePayment)
    {
        Start(enemyAt: 5, Bolt);
        bool hasPaid = false;
        Use("bolt");
        Run(4);
        AssertTold("started bolt");
        _world.Events.Listen<AbilityPaid>(_ => hasPaid = true);
        if (afterThePayment)
        {
            _world.Attach(_user, new Curse(what));
        }
        else if (what == "killed")
        {
            _world.Request(_life.Kill, new Kill(_user));
        }
        else if (what == "removed")
        {
            _world.Remove(_user);
        }
        else
        {
            _world.Attach(_user, new Holds("stunned"));
        }
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual(afterThePayment ? 80 : 100, EnemyLife);
        Assert.AreEqual(afterThePayment, Has(_enemy, typeof(Note)));
        Assert.AreEqual(afterThePayment, hasPaid);
        if (_world.Exists(_user))
        {
            Assert.AreEqual(afterThePayment ? 30 : 50, Mana);
        }
    }

    [TestMethod]
    [DataRow("stunned")]
    [DataRow("silenced")]
    public void StunLetsTheOrderGoOnAfterwardsAndSilenceEndsIt(string what)
    {
        Start(enemyAt: 5, Bolt);
        Use("bolt");
        Run(3);
        EntityId hold = _world.Attach(_user, new Holds(what));
        Run(10);
        Assert.AreEqual(50, Mana);
        _world.End(hold);
        Run(8);
        Assert.AreEqual(what == "stunned" ? 30 : 50, Mana);
        Assert.AreEqual(what == "silenced", _told.Contains("refused bolt: abilities:cannot_act"));
    }
}
