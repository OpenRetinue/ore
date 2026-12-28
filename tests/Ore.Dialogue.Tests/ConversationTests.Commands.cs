// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Tests;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Dialogue.Tests;

/// <content>Commands and facts in the text of a talk.</content>
public sealed partial class ConversationTests
{
    [TestMethod]
    public void ACommandReadsWhatTheTalkHasSetBeforeIt()
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Set("gold", 3);
            teller.Do("hurt", "listener", "gold");
            teller.Say("bye");
        };
        EntityId listener = CreateAt(0, 2);
        double before = _world.View.Get(listener, _life);
        EntityId talk = Begin(CreateAt(0, 0), listener);
        Run(0.1f);
        Assert.AreEqual(before - 3, _world.View.Get(listener, _life));
        Assert.IsTrue(_world.Exists(talk));
    }

    [TestMethod]
    public void TextReadsAndSetsFactsAndCountsOverAllTalks()
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Set("met", 1);
            teller.Set("listener.mood", teller.Read("listener.mood") + 2);
            teller.Say($"mood {teller.Read("listener.mood")} met {teller.Read("met")} first {teller.Once("a")}", "listener");
            int answer = teller.Ask(("rob", teller.Read("gold") > 5), ("leave", true));
            teller.Say($"answer {answer}");
        };
        EntityId speaker = CreateAt(0, 0);
        EntityId listener = CreateAt(0, 2);
        EntityId talk = Begin(speaker, listener);
        Assert.AreEqual(1, _world.View.GetFact(_names["met"]));
        Assert.AreEqual(2, _world.View.GetFact(_names["mood"], listener));
        ConversationView view = View(talk);
        Assert.AreEqual(listener, view.GetSpeaker(((LinePause)view.Waits).Line));

        // The second click comes too late, and a closed answer cannot be chosen.
        _world.Request(_conversations.GoOn, view.GoOn());
        _world.Request(_conversations.GoOn, view.GoOn());
        Run(0.1f);
        view = View(talk);
        Assert.AreSequenceEqual([false, true], ((ChoicePause)view.Waits).Answers.Select(answer => answer.IsOpen));
        Assert.IsNotNull(_world.Check(_conversations.GoOn, view.Answer(0)));
        Assert.IsNotNull(_world.Check(_conversations.GoOn, view.GoOn()));
        _world.Request(_conversations.GoOn, view.Answer(1));
        Run(0.05f, isPaused: true);
        GoOn(talk);

        Begin(speaker, listener);
        Assert.AreSequenceEqual(["mood 2 met 1 first True", "ask", "answer 1", "mood 4 met 1 first False"], _shown);
    }

    [TestMethod]
    public void CommandIsDoneBeforeTheTalkGoesOn()
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Do("trade", "listener");
            teller.Do("kill", "thief", "1");
            teller.Say("done");
        };
        EntityId speaker = CreateAt(0, 0);
        EntityId listener = CreateAt(0, 2);
        EntityId talk = Order(speaker, new Conversation(listener));
        Run(2);
        Assert.AreSequenceEqual(["do trade"], _shown);
        List<EntityId> found = [];
        _world.View.FindRules<Trade>(found);
        _world.End(found[0], EndReason.Finished);

        // Nobody is the thief here, which the writer has to learn.
        _world.ThrowsOnRuleError = false;
        Run(0.1f);
        Assert.IsFalse(_world.Exists(talk));
        Assert.StartsWith("Failed", Assert.ContainsSingle(_told));
        Assert.ContainsSingle(_errors);
    }

    [TestMethod]
    public void CommandThatTakesLongIsReportedOnce()
    {
        _script.Nodes["start"] = teller => teller.Do("trade", "listener");
        Order(CreateAt(0, 0), new Conversation(CreateAt(0, 2)));
        Run(12);
        AssertTold();
        Assert.Contains("The talk at 'start', 'trade' (listener): it has waited 5 s", Assert.ContainsSingle(_warnings.Found));
    }

    [TestMethod]
    public void TalkGoesOnWhenACommandIsDoneAndItsRuleStaysAfterTheTalk()
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Do("bow", "listener");
            teller.Say("done");
        };
        EntityId speaker = CreateAt(0, 0);
        EntityId talk = Order(speaker, new Conversation(CreateAt(0, 2)));
        Run(2);
        Assert.AreEqual("done", _shown[^1]);

        _world.End(talk);
        Run(0.1f);

        List<EntityId> found = [];
        _world.View.FindRules<Bow>(found);
        Assert.ContainsSingle(found);
    }

    [TestMethod]
    public void CommandForSeveralGoesOnOnceWhetherItIsRefusedForThemOrNot()
    {
        const string Both = """["thief", "listener"]""";
        _script.Nodes["start"] = teller =>
        {
            teller.Do("revive", Both);
            teller.Do("employ", Both);
            teller.Say("done");
            teller.Say("bye");
        };
        _thief = CreateAt(5, 5);
        EntityId listener = CreateAt(0, 2);
        EntityId talk = Order(CreateAt(0, 0), new Conversation(listener));
        Run(2);
        Assert.AreEqual("done", _shown[^1]);
        Assert.IsTrue(_world.Exists(talk));
        Assert.IsTrue(Works(_thief) && Works(listener));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RefusedCommandOrFactEndsTheTalkAndIsReported(bool isLast)
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Set("gold", -1);
            if (!isLast)
            {
                teller.Say("never");
            }
        };
        _world.Attach(_world.Entity, new Poor());
        _world.ThrowsOnRuleError = false;
        Order(CreateAt(0, 0), new Conversation(CreateAt(0, 2)));
        Run(2);
        AssertTold("Failed: not enough gold");
        Assert.Contains("not enough gold", Assert.ContainsSingle(_errors));
        Assert.AreEqual(0, _world.View.GetFact(_names["gold"]));
    }

    [TestMethod]
    public void ACommandThatRefusesByItselfEndsTheTalkAsAnyRefusal()
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Do("set_group_fact", "listener", "mood", "1");
            teller.Say("never");
        };
        _world.ThrowsOnRuleError = false;
        Order(CreateAt(0, 0), new Conversation(CreateAt(0, 2)));
        Run(2);
        AssertTold("Failed: they are in no group");
        Assert.Contains("they are in no group", Assert.ContainsSingle(_errors));
        Assert.DoesNotContain("never", _shown);
    }

    [TestMethod]
    [DataRow("sing", "1", "no command 'sing'")]
    [DataRow("kill", "", "needs 2 arguments and has 0")]
    [DataRow("kill", "thief two", "'two' is not a number")]
    [DataRow("kill", "cook 2", "'cook' is not a role or a thing")]
    [DataRow("kill", "thief 2", null)]
    [DataRow("kill", "captain 2", null)]
    [DataRow("talk", "captain thief nowhere", "'nowhere' is not a talk")]
    [DataRow("talk", "captain thief start", null)]
    public void CommandIsCheckedWithoutATalk(string name, string arguments, string? problem)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["levels/camp.json"] = """[{ "id": "captain", "what": "man", "at": [0, 0, 0] }]""",
            ["entities/all.json"] = """[{ "id": "man" }]""",
        });
        setup.AddLevels(setup.AddEntities());
        setup.Facts.AddRole("thief");
        GameCommands commands = setup.Commands;
        commands.Add("kill", [CommandParameter.Somebody("who"), CommandParameter.Number("times")], _life.Kill, call => new Kill(call["who"]));
        setup.AddConversations(new ConversationOptions { Script = _script, Orders = _orders, FindNode = (_, _, _) => null });

        Assert.IsTrue(setup.TryBuild(out _, out _));

        string? found = commands.Check(name, arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (problem is null)
        {
            Assert.IsNull(found);
        }
        else
        {
            Assert.Contains(problem, found!);
        }
    }
}
