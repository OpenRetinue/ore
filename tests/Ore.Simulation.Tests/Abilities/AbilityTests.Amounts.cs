// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private static string MakeAnswer(string name, string on) => $$"""
        "id": "{{name}}", "on": "{{on}}", "of": "mana", "targets": ["enemy", "self"], "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "least": 1 }] } }]
        """;

    private void ChangeMana(double by, EntityId source = default) => _world.ChangeAmount(new(_user, _mana, by) { Source = source });

    // The mana is 50 of 50. The world is saved and loaded after each step.
    [TestMethod]
    public void AnAbilityAnswersOnceThatItsAmountHasBecomeEmptyOrFullAndKnowsWhoDidIt()
    {
        Start(enemyAt: 2, MakeAnswer("breaks", "emptied"), MakeAnswer("bursts", "filled"));
        _world.Attach(_user, new KnownAbilities([new(Find("breaks")), new(Find("bursts"))]));
        Run(3);
        AssertTold();

        ChangeMana(-50, _enemy);
        Run(1);
        AssertTold("used breaks", "harmed by breaks");
        Assert.AreEqual((99, 100), (EnemyLife, View.Get(_user, _life)));
        ChangeMana(-5, _enemy);
        ChangeMana(20, _enemy);
        Run(2);
        AssertTold();

        ChangeMana(30);
        ChangeMana(5);
        Run(2);
        AssertTold("used bursts", "harmed by bursts");
        Assert.AreEqual((99, 99), (EnemyLife, View.Get(_user, _life)));

        ChangeMana(-50, _enemy);
        ChangeMana(50, _enemy);
        Run(1);
        AssertTold("used breaks", "harmed by breaks", "used bursts", "harmed by bursts");
    }

    [TestMethod]
    public void AnAmountThatAReactionHasTakenIsAnsweredToo()
    {
        _steps = AlwaysBlocks();
        Start(
            enemyAt: 2, MakeAnswer("breaks", "emptied"),
            """ "id": "wears", "on": "struck", "hits": { "ends": ["blocked"] }, "targets": "self", "do": [{ "gives": { "mana": "0 - harm.kept_off" }, "to": "user" }] """);
        _world.Attach(_user, new KnownAbilities([new(Find("breaks")), new(Find("wears"))]));
        Strike(_user, _enemy, 30);
        Run(1);
        AssertTold("used wears");
        Assert.AreEqual(20, Mana);
        Strike(_user, _enemy, 30);
        Run(1);
        Assert.AreSequenceEqual(["used wears", "used breaks"], _told.Take(2));
    }

    [TestMethod]
    public void WhoeverHasDiedInTheSameStepAnswersNoAmountAndNotLaterEither()
    {
        Start(enemyAt: 2, MakeAnswer("breaks", "emptied"));
        _world.Attach(_user, new KnownAbilities([new(Find("breaks"))]));
        Run(1);
        _world.Request(_life.Kill, new Kill(_user));
        ChangeMana(-50, _enemy);
        Run(1);
        _world.Request(_life.Revive, new Revive(_user, 50));
        Run(2);
        Assert.AreEqual((LifeCondition.Up, 0), (_life.GetCondition(View, _user), Mana));
        AssertTold();
    }
}
