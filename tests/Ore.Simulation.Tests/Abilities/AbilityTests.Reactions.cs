// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Thorns = """
        "id": "thorns", "on": "struck", "targets": "enemy", "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
        """;

    [TestMethod]
    public void ReactionAnswersABlowOnceAndNoReactionAnswersIt()
    {
        Start(enemyAt: 2, Thorns, Thorns.Replace("\"id\": \"thorns\"", "\"id\": \"never\", \"chance\": 0", StringComparison.Ordinal));
        // Whoever has it twice, such as from an item too, does it once.
        foreach (EntityId who in (EntityId[])[_user, _enemy, _enemy])
        {
            _world.Attach(who, new KnownAbilities([new(Find("thorns")), new(Find("never"))]));
        }
        Run(1);
        Strike(_enemy, _user);
        Run(2);
        AssertTold("harmed by ", "used thorns", "harmed by thorns");
        Assert.AreEqual(99, View.Get(_user, _life));

        Strike(_enemy, Create(10));
        Run(2);
        AssertTold("harmed by ");
        Assert.AreEqual(AbilityReasons.OnlyReacts, Use("thorns")!.Kind);
    }

    [TestMethod]
    public void NobodyAnswersHarmThatTheyTakeForAnother()
    {
        Start(enemyAt: 2, Thorns.Replace("\"struck\"", "\"harmed\"", StringComparison.Ordinal));
        EntityId friend = Create(1);
        _world.Attach(_user, new KnownAbilities([new(Find("thorns"))]));
        _world.Attach(new Attach(friend, new SharesHarm(Formula.FromNumber(0.5f))) { Source = _user });
        Run(1);
        Strike(friend, _enemy);
        Run(2);
        Assert.IsLessThan(100, View.Get(_user, _life));
        Assert.AreEqual(100, View.Get(_enemy, _life));

        Strike(_user, _enemy);
        Run(2);
        Assert.AreEqual(99, View.Get(_enemy, _life));
    }

    [TestMethod]
    public void AnAttackerAnswersTheKillOfWhoeverTookTheHarm()
    {
        Start(enemyAt: 2, """ "id": "feast", "on": "kills", "targets": "self", "do": [{ "gives": { "mana": 1 }, "to": "user" }] """);
        EntityId friend = Create(1);
        _world.Attach(_enemy, new KnownAbilities([new(Find("feast"))]));
        _world.Attach(new Attach(friend, new SharesHarm(Formula.FromNumber(1))) { Source = _user });
        Run(1);
        Strike(friend, _enemy, 150);
        Run(2);
        Assert.AreEqual((LifeCondition.Dead, 100d), (_life.GetCondition(View, _user), View.Get(friend, _life)));
        Assert.Contains("used feast", _told);
    }

    [TestMethod]
    public void ReactionThatTakesTimeLeavesASwingAloneAndTheNextOrderWaitsForIt()
    {
        Start(enemyAt: 2, Blow.Replace(", \"repeats\": true", "", StringComparison.Ordinal), Thorns.Replace("\"thorns\"", "\"riposte\", \"windUp\": 0.3, \"recovery\": 0.3", StringComparison.Ordinal));
        _world.Attach(_user, new KnownAbilities([new(Find("riposte"))]));
        Use("blow");
        RunUntil("started blow");
        Strike(_user, _enemy);
        RunUntil("ended blow: Finished");
        AssertTold("started blow", "harmed by ", "used blow", "harmed by blow", "ended blow: Finished");

        Strike(_user, _enemy);
        RunUntil("started riposte");
        Use("blow");
        RunUntil("used blow");
        AssertTold(
            "harmed by ", "started riposte", "used riposte", "harmed by riposte", "ended riposte: Finished", "started blow", "used blow", "harmed by blow");
    }

    [TestMethod]
    public void EachReactionToOneBlowSeesWhatTheOneBeforeHasPaid()
    {
        Start(enemyAt: 2, Thorns, MakeThorns("first", "\"costs\": { \"mana\": 30 }"), MakeThorns("second", "\"costs\": { \"mana\": 30 }"), MakeThorns("third", "\"costs\": { \"mana\": 10 }"));
        _world.Attach(_user, new KnownAbilities([new(Find("thorns")), new(Find("first")), new(Find("second")), new(Find("third"))]));
        Strike(_user, _enemy);
        Run(1);
        AssertTold("harmed by ", "used thorns", "harmed by thorns", "used first", "harmed by first", "used third", "harmed by third");
        Assert.AreEqual(10, Mana);
    }

    [TestMethod]
    public void OneBlowStartsOneReactionThatTakesTime()
    {
        Start(enemyAt: 2, MakeThorns("first", "\"windUp\": 0.3"), MakeThorns("second", "\"windUp\": 0.3"));
        _world.Attach(_user, new KnownAbilities([new(Find("first")), new(Find("second"))]));
        Strike(_user, _enemy);
        Run(20);
        AssertTold("harmed by ", "started first", "used first", "harmed by first", "ended first: Finished");
    }

    private sealed record Absorbs(double Most) : RuleParameters;

    private sealed class AbsorbsRule : Rule<Absorbs>, IReplace<HarmOutcome>
    {
        public ReplaceStage Stage => ReplaceStage.Absorb;

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role) => role.IsTarget ? outcome.Absorb(Parameters(rule).Most) : outcome;
    }

    // Their life is 100. What takes time is saved and loaded in between.
    [TestMethod]
    [DataRow("struck", "", 30, 0, 3.03)]
    [DataRow("struck", "", 30, 10, 3.02)]
    [DataRow("struck", "\"windUp\": 0.3,", 30, 10, 3.02)]
    [DataRow("harmed", "", 30, 0, 3.03)]
    [DataRow("strikes", "", 150, 0, 15.1)]
    [DataRow("kills", "\"windUp\": 0.3,", 150, 0, 15.1)]
    public void AReactionReadsTheHarmOfTheBlowThatItAnswers(string on, string members, double harm, double absorbed, double given)
    {
        Start(enemyAt: 2, $$""" "id": "leech", "on": "{{on}}", {{members}} "targets": "self", "do": [{ "gives": { "mana": "harm.done / 10 + harm.life_lost / 1000" }, "to": "user" }] """);
        (EntityId target, EntityId source) = on is "struck" or "harmed" ? (_user, _enemy) : (_enemy, _user);
        _world.Attach(_user, new KnownAbilities([new(Find("leech"))]));
        _world.Attach(target, new Absorbs(absorbed));
        _world.ChangeAmount(new(_user, _mana, -50));
        Run(1);
        Strike(target, source, harm);
        Run(8);
        Assert.AreEqual(given, Mana, 1e-4);
    }

    [TestMethod]
    [DataRow("\"ends\": [\"blocked\"]", 0, 95)]
    [DataRow("\"ends\": [\"hit\", \"blocked\"], \"onlyCritical\": true", 1, 95)]
    [DataRow("\"ends\": [\"blocked\"], \"onlyCritical\": true", 0, 100)]
    [DataRow("\"ends\": [\"dodged\", \"missed\"]", 0, 100)]
    [DataRow("\"reach\": \"melee\"", 0, 100)]
    public void AReactionThatNamesTheEndAnswersABlowOfWhichNothingLands(string hits, double critical, double left)
    {
        _steps = AlwaysBlocks();
        Start(enemyAt: 2, Thorns.Replace("\"on\"", $"\"marks\": [\"answer\"], \"hits\": {{ {hits} }}, \"on\"", StringComparison.Ordinal).Replace("\"least\": 1", "\"least\": 5", StringComparison.Ordinal));
        _world.Attach(_user, new KnownAbilities([new(Find("thorns"))]));
        Run(1);
        _world.Request(_life.Strike, new Strike(_user, _enemy, new BlowNumbers([new HarmRange(default, 20, 20)], CriticalChance: critical)));
        Run(2);
        Assert.AreEqual((100d, left), (View.Get(_user, _life), EnemyLife));
    }

    // The armour takes 10 of the 30, or of the 60 of a critical one.
    [TestMethod]
    [DataRow("", 0, 90)]
    [DataRow("", 1, 75)]
    [DataRow(", \"onlyCritical\": true", 1, 75)]
    [DataRow(", \"onlyCritical\": true", 0, 100)]
    public void AShotThatIsBlockedStillDoesWhatItCarriesWithWhatWasKeptOff(string onlyCritical, int critical, double left)
    {
        _steps = AlwaysBlocks(new ArmourStep { Mode = ArmourMode.Subtract, Base = Formula.FromNumber(10), Kinds = [new("steel")] });
        Start(
            enemyAt: 8,
            Bow.Replace("\"HARM\" }]", $"30 }}], \"criticalChance\": {critical}", StringComparison.Ordinal),
            $$"""
            "id": "burst", "on": "strikes", "marks": ["answer"], "hits": { "ends": ["hit", "blocked"]{{onlyCritical}} }, "targets": "enemy", "range": { "most": 15 },
            "do": [{ "area": { "sphere": 2, "counts": "breakable", "do": [{ "strike": { "harm": [{ "least": "(harm.done + harm.kept_off) / 2" }] } }] } }]
            """);
        _user = MakeArcher();
        EntityId beside = CreateAt(8, 10);
        _crates.Add(beside);
        _world.Attach(_user, new KnownAbilities([new(Find("burst"))]));
        Run(1);
        Assert.IsNull(Use("bow"));
        Run(10);
        Assert.AreEqual((100d, left), (EnemyLife, View.Get(beside, _life)));
    }

    // A blow of 30. It gives the factor, and a tenth of the blow without it.
    [TestMethod]
    [DataRow(0, null, null, 4)]
    [DataRow(1, null, null, 6)]
    [DataRow(1, 0d, null, 6)]
    [DataRow(1, 0.5, null, 4.5)]
    [DataRow(1, null, 2.5, 5.5)]
    public void AReactionReadsByWhatACriticalBlowWasMultiplied(int critical, double? blocked, double? ownFactor, double given)
    {
        _steps = new FactorSteps(blocked, ownFactor);
        Start(enemyAt: 2, """
            "id": "leech", "on": "struck", "hits": { "ends": ["hit", "blocked"] }, "targets": "self",
            "do": [{ "gives": { "mana": "harm.critical + (harm.done + harm.kept_off) / harm.critical / 10" }, "to": "user" }]
            """);
        _world.Attach(_user, new KnownAbilities([new(Find("leech"))]));
        _world.ChangeAmount(new(_user, _mana, -50));
        Run(1);
        _world.Request(_life.Strike, new Strike(_user, _enemy, new BlowNumbers([new HarmRange(default, 30, 30)], CriticalChance: critical, CriticalFactor: 3)));
        Run(2);
        Assert.AreEqual(given, Mana, 1e-4);
    }

    // Blocks all but a share of each blow, if it is given one, and can have a factor of its own.
    private sealed class FactorSteps(double? kept, double? factor)
        : BlowSteps(kept is { } share ? [new AvoidanceStep { Kind = new("block"), End = BlowEnd.Blocked, Chance = Formula.FromNumber(1), Kept = share }] : null)
    {
        private readonly double? _factor = factor;

        protected internal override BlowResult DrawResult(in Strike strike, in BlowNumbers numbers, OperationRolls rolls) =>
            base.DrawResult(strike, numbers, rolls) with { CriticalFactor = _factor };
    }

    // All but what answers a block.
    private static BlowSteps AlwaysBlocks(params MitigationStep[] mitigation) =>
        new([new AvoidanceStep { Kind = new("block"), End = BlowEnd.Blocked, Chance = Formula.FromNumber(1), ExceptMarks = [new("answer")] }], mitigation);

    [TestMethod]
    public void ABlowMakesBleedForAShareOfItsHarmAndNoReactionToABlowAnswersThat()
    {
        const string Bleeding = """
            "id": "cut", "on": "strikes", "targets": "enemy", "range": { "most": 3 }, "do": [{ "harms": { "kind": "blood", "amount": "harm.done / 2" }, "to": "target", "over": 3 }]
            """;
        Start(enemyAt: 2, Bleeding, Thorns);
        _world.Attach(_user, new KnownAbilities([new(Find("cut"))]));
        _world.Attach(_enemy, new KnownAbilities([new(Find("thorns"))]));
        Run(1);
        Strike(_enemy, _user, 30);
        Run(2);
        Assert.AreEqual((70d, 99d), (EnemyLife, View.Get(_user, _life)));

        Run(12);
        Assert.AreEqual(65, EnemyLife);
        Run(30);
        Assert.AreEqual((55d, 99d), (EnemyLife, View.Get(_user, _life)));
        Assert.IsFalse(Has(_enemy, typeof(HarmOverTime)));
    }

    [TestMethod]
    [DataRow("\"chance\": \"harm.done - 5\"")]
    [DataRow("\"needs\": [{ \"if\": \"harm.done > 5\", \"reason\": \"weak\" }]")]
    public void AReactionCanAskHowMuchHarmTheBlowDid(string members)
    {
        Start(enemyAt: 2, MakeThorns("riposte", members));
        _world.Attach(_user, new KnownAbilities([new(Find("riposte"))]));
        Strike(_user, _enemy, 5);
        Run(1);
        Assert.AreEqual(100, EnemyLife);
        Strike(_user, _enemy, 6);
        Run(1);
        Assert.AreEqual(99, EnemyLife);
    }

    [TestMethod]
    [DataRow("\"do\": [{ \"shoot\": { \"what\": \"ball\", \"count\": 2, \"every\": 0.3 } }], \"onHit\": [{ \"when\": \"harm.done > 5\", \"strike\": { \"harm\": [{ \"least\": \"harm.done * user.level\" }] } }]", 60, 100)]
    [DataRow("\"do\": [{ \"area\": { \"sphere\": 4, \"speed\": 10, \"counts\": \"enemy\", \"do\": [{ \"strike\": { \"harm\": [{ \"least\": \"harm.done\" }] } }] } }]", 90, 90)]
    [DataRow("\"do\": [{ \"chain\": { \"most\": 4, \"within\": 3.2, \"counts\": \"enemy\", \"when\": \"harm.done * turn < 30\", \"do\": [{ \"strike\": { \"harm\": [{ \"least\": \"harm.done * turn\" }] } }] } }]", 90, 80)]
    public void WhatAReactionShootsSpreadsOrPassesOnReadsTheHarmToo(string effects, double first, double second)
    {
        EntityId[] row = StartRow($$""" "id": "answer", "on": "struck", "targets": "enemy", "range": { "most": 15 }, {{effects}} """);
        _world.Attach(_user, new KnownAbilities([new(Find("answer"))]));
        Strike(_user, row[0], 10);
        Run(20);
        Assert.AreSequenceEqual((double[])[first, second, 100], row.Select(who => View.Get(who, _life)));
    }

    // 0 / 0, for a blow that did nothing.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AReactionWhoseChanceIsNoNumberNeverComes(bool isShot)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "0", StringComparison.Ordinal), """
            "id": "echo", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, "chance": "harm.life_lost / harm.done", "do": [{ "attach": { "rule": "note" }, "to": "target" }]
            """);
        _user = MakeArcher();
        _world.Attach(_user, new KnownAbilities([new(Find("echo"))]));
        Run(1);
        if (isShot)
        {
            Assert.IsNull(Use("bow"));
            RunUntil("harmed by bow");
        }
        else
        {
            Strike(_enemy, _user, 0);
        }
        Run(2);
        Assert.IsFalse(Has(_enemy, typeof(Note)));
    }

    private static string MakeThorns(string name, string members) =>
        Thorns.Replace("\"thorns\"", $"\"{name}\", {members}", StringComparison.Ordinal);

    [TestMethod]
    [DataRow("strikes", 1)]
    [DataRow("kills", 200)]
    [DataRow("harmed", 1)]
    public void ReactionForOneselfNeedsNobodyElse(string on, double harm)
    {
        Start(enemyAt: 2, $$"""
            "id": "zeal", "on": "{{on}}", "targets": "self", "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        _world.Attach(_user, new KnownAbilities([new(Find("zeal"))]));
        if (on == "harmed")
        {
            _world.Request(_life.Harm, new Harm(_user, harm));
        }
        else
        {
            Strike(_enemy, _user, harm);
        }
        Run(1);
        Assert.IsTrue(Has(_user, typeof(Note)));
    }

    // What does not fit is the blow, and its end counts all the same.
    [TestMethod]
    [DataRow("strikes", "kills", "\"reach\": \"ranged\"", 200)]
    [DataRow("struck", "harmed", "\"onlyCritical\": true", 1)]
    public void HitsNarrowsTheBlowAndNotWhatComesOfIt(string blow, string end, string hits, double harm)
    {
        Start(enemyAt: 2, $$"""
            "id": "zeal", "on": ["{{blow}}", "{{end}}"], "hits": { {{hits}} }, "targets": "self", "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        _world.Attach(_user, new KnownAbilities([new(Find("zeal"))]));
        (EntityId target, EntityId source) = blow == "struck" ? (_user, _enemy) : (_enemy, _user);
        Strike(target, source, harm);
        Run(1);
        Assert.IsTrue(Has(_user, typeof(Note)));
    }

    [TestMethod]
    [DataRow("strikes", "exceptMarks", true, false)]
    [DataRow("strikes", "marks", true, true)]
    [DataRow("struck", "exceptMarks", true, false)]
    [DataRow("struck", "exceptMarks", false, true)]
    [DataRow("struck", "marks", false, false)]
    public void AReactionAnswersByTheMarksOfTheAbilityAlsoForAShotAndABlowWithoutOneHasNone(string on, string member, bool isSpell, bool reacts)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal) + """, "marks": ["spell"]""", $$"""
            "id": "thorns", "on": "{{on}}", "hits": { "{{member}}": ["spell"] }, "targets": "enemy", "range": { "most": 15 }, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
            """);
        _user = MakeArcher();
        (EntityId reacting, EntityId other) = on == "struck" ? (_enemy, _user) : (_user, _enemy);
        _world.Attach(reacting, new KnownAbilities([new(Find("thorns"))]));
        Run(1);
        if (isSpell)
        {
            Assert.IsNull(Use("bow"));
            RunUntil("harmed by bow");
        }
        else
        {
            Strike(_enemy, _user);
        }
        Run(2);
        Assert.AreEqual(reacts, Has(other, typeof(Note)));
    }

    private const string StunOnHit = """
        "id": "stun", "on": "strikes", "targets": "enemy", "range": { "most": 15 }, "hits": { "reach": "REACH" },
        "do": [{ "attach": { "rule": "ore:hold", "condition": "stunned", "seconds": 1 }, "to": "target" }]
        """;

    [TestMethod]
    [DataRow(10.0, false, true)]
    [DataRow(200.0, false, false)]
    [DataRow(10.0, true, false)]
    public void AHoldOnHitStopsTheTargetForAWhileUnlessTheBlowKillsOrItIsResisted(double harm, bool resists, bool held)
    {
        Start(enemyAt: 2, StunOnHit.Replace("REACH", "both", StringComparison.Ordinal), """
            "id": "zeal", "on": "strikes", "targets": "self", "hits": {}, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """);
        _world.Attach(_user, new KnownAbilities([new(Find("stun")), new(Find("zeal"))]));
        if (resists)
        {
            _world.Attach(_enemy, new Resists());
        }
        Run(1);
        Strike(_enemy, _user, harm);
        Run(1);
        Assert.AreEqual(held, View.Has(_enemy, _stunned));
        Assert.AreEqual(harm < 100, Has(_user, typeof(Note)));
        Run(10);
        Assert.IsFalse(View.Has(_enemy, _stunned));
    }

    [TestMethod]
    public void ABlowOfTheGameThatHasLeftItsSourceStillStartsReactions()
    {
        Start(enemyAt: 8, StunOnHit.Replace("REACH", "both", StringComparison.Ordinal));
        _world.Attach(_user, new KnownAbilities([new(Find("stun"))]));
        Run(1);
        _world.Request(_life.Strike, new Strike(_enemy, _user, new BlowNumbers([new HarmRange(default, 10, 10)])) { HasLeft = true });
        Run(1);
        Assert.IsTrue(View.Has(_enemy, _stunned));
    }
}
