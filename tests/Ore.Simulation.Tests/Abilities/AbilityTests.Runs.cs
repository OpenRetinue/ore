// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Charge = """
        "id": "charge", "targets": "enemy", "range": { "least": 3, "most": 10 }, "runsIn": { "speed": 10, "to": 1 }, "costs": { "mana": 20 },
        "cooldown": { "seconds": 5 }, "windUp": 0.1, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }], "push": 50 } }]
        """;

    [TestMethod]
    [DataRow("start", 30)]
    [DataRow("effect", 50)]
    public void RunIsPaidWhenItSaysSoAndEndsAtTheTarget(string paysAt, int manaInTheRun)
    {
        Start(enemyAt: 8, $"{Charge}, \"paysAt\": \"{paysAt}\"");
        Use("charge");
        Run(2);
        Assert.AreEqual(manaInTheRun, Mana);
        AssertTold();
        Run(8);
        AssertTold("started charge", "used charge", "harmed by charge", "ended charge: Finished");
        Assert.AreEqual(8 - 1 - 0.8f, View.GetPlace(_user).Position.X, 0.3f);
        Assert.AreEqual(30, Mana);
    }

    [TestMethod]
    public void UserComesUpAsTheirStyleSaysAndARunOfTheAbilityDoesNot()
    {
        _moreEntities = """
            { "id": "hound", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "way": { "rule": "ore:approach-style", "runsWithin": 6.5, "runSpeed": "4 * pace" } } },
            """;
        foreach (string ability in (ReadOnlySpan<string>)["charge", "blow"])
        {
            Start(enemyAt: 8, Charge, Blow);
            _world.Remove(_user);
            NewEntity hound = _entities.Make(new DefinitionId("hound"), new NavigationPlace(default));
            _user = _world.Create(hound with { States = [.. hound.States, _mana.WithFull()] });
            Run(1);
            Assert.IsNull(Use(ability));
            Run(ability == "charge" ? 15 : 5);
            Assert.AreEqual(ability == "charge" ? 6.2f : 1.5f, View.GetPlace(_user).Position.X, 0.35f);
        }
        // It runs from 1.5 m on, at 8 m/s, and would be at 4.2 m at its usual speed.
        Run(9);
        Assert.AreEqual(6.2f, View.GetPlace(_user).Position.X, 0.35f);
    }

    [TestMethod]
    [DataRow("\"runsWithin\": 8, \"runSpeed\": 0", "above 0")]
    [DataRow("\"runsWithin\": 8, \"runSpeed\": \"target.level\"", "without a role")]
    public void WrongStyleIsAProblem(string members, string message)
    {
        _moreEntities = $$"""{ "id": "hound", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "way": { "rule": "ore:approach-style", {{members}} } } },""";
        Assert.Contains(message, Assert.ContainsSingle(Build(Blow)).Message);
    }

    [TestMethod]
    public void AnotherAbilityWaitsForTheEndOfARunAndAWalkDoesNot()
    {
        Start(enemyAt: 8, $"{Charge}, \"paysAt\": \"start\"", Blow);
        Use("charge");
        Run(5);
        Assert.IsTrue(Simulation.Abilities.Abilities.IsUnderWay(View, _user));
        Use("blow");
        RunUntil("used blow");
        Assert.AreSequenceEqual(["started charge", "used charge", "harmed by charge", "ended charge: Finished", "started blow", "used blow"], _told.Take(6));

        Start(enemyAt: 8, $"{Charge}, \"paysAt\": \"start\"");
        _told.Clear();
        Use("charge");
        Run(3);
        Walk();
        Run(10);
        AssertTold();
    }
}
