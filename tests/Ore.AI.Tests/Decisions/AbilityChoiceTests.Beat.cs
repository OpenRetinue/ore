// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

/// <content>Abilities that are used only at a beat, each with its own chance.</content>
public sealed partial class AbilityChoiceTests
{
    private static string Spell(string id, string ai = "{}") =>
        $$""" "id": "{{id}}", "targets": "enemy", "range": { "most": 9 }, "ai": {{ai}}, "do": [{ "attach": { "rule": "note" }, "to": "target" }] """;

    private Func<WorldView, EntityId, AbilityDefinition, double>? _getPriority;

    private EntityId CreateWithBeat(float every, params string[] abilities)
    {
        RuleParameters[] rules = MakeRules(ByThemselves, abilities);
        return Create(0, 0, [.. rules[..^1], new Brain([new UseAbilities { Every = every }]) { Period = 0.2f }]);
    }

    [TestMethod]
    public void AtEachBeatOneAbilityIsUsedFromARandomOneOn()
    {
        Start(Spell("fire"), Spell("ice"), Spell("never", """{ "chance": 0 }"""));
        CreateWithBeat(1, "fire", "ice", "never");
        CreateEnemy(5);
        Run(40);
        Assert.IsInRange(38, 41, _used.Count);
        Assert.IsGreaterThan(8, Used.Count(static id => id == "fire"));
        Assert.IsGreaterThan(8, Used.Count(static id => id == "ice"));
        Assert.DoesNotContain("never", Used);
    }

    [TestMethod]
    public void AGameSaysWhatIsTriedFirstAtABeat()
    {
        _getPriority = static (_, _, ability) => ability.Id.Value switch { "ready" => 2, "first" => 1, _ => 0 };
        Start(Spell("other"), Spell("first"), Spell("ready", """{ "chance": 0.5 }"""));
        CreateWithBeat(1, "other", "first", "ready");
        CreateEnemy(5);
        Run(40);
        Assert.IsGreaterThan(8, Used.Count(static id => id == "ready"));
        Assert.IsGreaterThan(8, Used.Count(static id => id == "first"));
        Assert.DoesNotContain("other", Used);
    }

    [TestMethod]
    [DataRow("", true)]
    [DataRow(", \"moveEnds\": false", false)]
    [DataRow(", \"moveEnds\": false, \"endedBy\": [\"spell\"]", true)]
    public void ASpellAtABeatBreaksOffTheWindUpOfABlowOfALowerChoice(string with, bool isBrokenOff)
    {
        string blow = Jab.Replace("\"windUp\": 0.4", "\"windUp\": 3", StringComparison.Ordinal) + """, "marks": ["blow"] """ + with;
        Start(blow, Spell("fire") + """, "marks": ["spell"] """);
        RuleParameters[] rules = MakeRules(new UseAbilities(), "jab", "fire");
        EntityId user = Create(0, 0, [.. rules[..^1], new Brain([new UseAbilities { Every = 1.5f, Marks = [new("spell")] }, new UseAbilities { Marks = [new("blow")] }]) { Period = 0.2f }]);
        CreateEnemy(1.4f);
        RunUntilUsing(user, "jab");
        _used.Clear();
        Run(1.7f);
        Assert.AreSequenceEqual(isBrokenOff ? ["fire"] : [], Used.Take(1));
        Run(2);
        Assert.AreEqual(isBrokenOff ? "fire" : "jab", Used[0]);
        Assert.Contains("fire", Used);
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow(", \"endedBy\": [\"spell\"]", true)]
    public void ASpellAtABeatWaitsForTheRecoveryOfABlowOfALowerChoice(string with, bool isBrokenOff)
    {
        string blow = Jab.Replace("\"windUp\": 0.4, \"recovery\": 0.4", "\"windUp\": 0.1, \"recovery\": 3", StringComparison.Ordinal) + """, "marks": ["blow"] """ + with;
        Start(blow, Spell("fire") + """, "marks": ["spell"] """);
        RuleParameters[] rules = MakeRules(new UseAbilities(), "jab", "fire");
        Create(0, 0, [.. rules[..^1], new Brain([new UseAbilities { Every = 1.5f, Marks = [new("spell")] }, new UseAbilities { Marks = [new("blow")] }]) { Period = 0.2f }]);
        CreateEnemy(1.4f);
        for (int step = 0; step < 100 && !Used.Contains("jab"); step++)
        {
            Run(0.05f);
        }
        Assert.Contains("jab", Used);
        _used.Clear();
        Run(1.7f);
        Assert.AreEqual(isBrokenOff, Used.Contains("fire"));
        Run(2);
        Assert.Contains("fire", Used);
    }

    [TestMethod]
    public void BeatsInAFightBeginWithItAndRestAfterIt()
    {
        Start(Spell("fire"));
        RuleParameters[] rules = MakeRules(new UseAbilities(), "fire");
        Create(0, 0, [.. rules[..^1], new Brain([new UseAbilities { Every = 5, Beats = AbilityBeats.InFight }]) { Period = 0.2f }]);
        Run(7);
        CreateEnemy(5);
        CreateEnemy(6);
        Run(1);
        Assert.HasCount(1, _used);
        SaveAndLoad();
        _world.Request(_life.Kill, new Kill(_used[0].Target.Who));
        Run(3);
        Assert.HasCount(1, _used, "Another target is the same fight.");
        Run(2);
        Assert.HasCount(2, _used);
        _world.Request(_life.Kill, new Kill(_used[1].Target.Who));
        Run(1);
        CreateEnemy(5);
        Run(1);
        Assert.HasCount(3, _used, "The next fight has its first beat at once.");
    }

    [TestMethod]
    [DataRow(AbilityBeats.Always)]
    [DataRow(AbilityBeats.InFight)]
    public void ABeatOnRequestComesAfterTheReactionAndTheNextOneCountsFromIt(AbilityBeats beats)
    {
        Start(Spell("fire"), Goad);
        (EntityId hero, EntityId enemy) = CreateGoaded(new UseAbilities { Every = 10, Beats = beats });
        RunUntilFires(1);
        Run(3);
        BeginBeats(hero, enemy);
        Run(0.35f);
        SaveAndLoad();
        Assert.AreEqual(1, Fires, "They still have to react.");
        Run(0.5f);
        Assert.AreEqual(2, Fires);
        Run(9);
        Assert.AreEqual(2, Fires, "Two requests are one beat.");
        Run(1.5f);
        Assert.AreEqual(3, Fires);
    }

    [TestMethod]
    public void ABeatOnRequestWaitsForTheAbilityUnderWay()
    {
        Start(Spell("fire") + """, "windUp": 2 """, Goad);
        (EntityId hero, EntityId enemy) = CreateGoaded(new UseAbilities { Every = 10, Beats = AbilityBeats.InFight });
        RunUntilUsing(hero, "fire");
        Run(0.5f);
        BeginBeats(hero, enemy);
        Run(1);
        BeginBeats(hero, enemy);
        Run(1);
        Assert.AreEqual(1, Fires, "Nothing is broken off.");
        Run(2);
        Assert.AreEqual(2, Fires);
        Run(7);
        Assert.AreEqual(2, Fires);
    }

    private const string Goad = """ "id": "goad", "targets": "enemy", "range": { "most": 9 }, "do": [{ "command": "begin_beats", "who": "target" }] """;

    private int Fires => Used.Count(static id => id == "fire");

    private (EntityId Hero, EntityId Enemy) CreateGoaded(UseAbilities choice)
    {
        EntityId hero = Create(0, 0, [.. MakeRules(choice, "fire")[..^1], new Brain([choice]) { Period = 0.2f, ReactionSeconds = 0.5f }]);
        EntityId enemy = Create(5, 0, MakeRules(choice, "goad")[..^1]);
        _enemies.Add(enemy);
        return (hero, enemy);
    }

    // Once by the command and once by the operation.
    private void BeginBeats(EntityId hero, EntityId enemy)
    {
        Assert.IsNull(_abilities.Use(_world, enemy, _abilities.Find(new("goad"))!, new(hero)));
        Run(0.05f);
        _world.Request(_brains.BeginBeats, new BeginBeats(hero));
    }

    private void RunUntilFires(int times)
    {
        for (int step = 0; step < 400 && Fires < times; step++)
        {
            Run(0.05f);
        }
        Assert.AreEqual(times, Fires);
    }

    [TestMethod]
    public void AChanceThatFailsUsesUpTheBeat()
    {
        Start(Spell("fire", """{ "chance": "user.life_share * 0.25" }"""));
        CreateWithBeat(0.5f, "fire");
        CreateEnemy(5);
        Run(100);
        Assert.IsInRange(30, 70, _used.Count);
    }

    [TestMethod]
    [DataRow(AttackGap.Recovery, 1, AbilityBeats.Always)]
    [DataRow(AttackGap.AtOnce, 1, AbilityBeats.Always)]
    [DataRow(AttackGap.AtOnce, 1000, AbilityBeats.InFight)]
    public void ABeatWaitsForTheGapOfAnAttack(AttackGap gap, float every, AbilityBeats beats)
    {
        Start(Hack.Replace("\"windUp\": 0.4", "\"windUp\": 3", StringComparison.Ordinal), Mend);
        UseAbilities atBeat = ByThemselves with { Every = every, Beats = beats, BetweenOrders = new() { Attack = gap } };
        EntityId hero = Create(0, 0, MakeRules(atBeat, "jab", "mend"));
        EntityId enemy = CreateEnemy(1.4f);
        Switch(hero, "mend", isOn: true);
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("jab"))!, new(enemy)));
        RunUntilUsing(hero, "mend");
        Assert.AreEqual(gap == AttackGap.Recovery, Used.Contains("jab"));
        Run(1);
        Assert.Contains("mend", Used);
        Assert.IsTrue(IsUsing(hero, "jab"), "The attack goes on.");
    }
}
