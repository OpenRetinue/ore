// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Courage = """
        "id": "courage", "targets": "self", "windUp": 0.2, "costs": { "mana": 30 }, "cooldown": { "seconds": 5 }, "leaves": { "create": "aura", "carriedBy": "user", "isToggle": true }
        """;

    [TestMethod]
    [DataRow("effect")]
    [DataRow("start")]
    public void SecondUseOfAToggleEndsItWithoutACost(string paysAt)
    {
        Start(enemyAt: 5, $"{Courage}, \"paysAt\": \"{paysAt}\"");
        AbilityDefinition courage = Find("courage");
        for (int turn = 0; turn < 2; turn++)
        {
            Assert.IsNull(_abilities.Use(_world, _user, courage, new(_user)));
            Run(5);
            Assert.AreEqual(20, Mana);
            Assert.AreEqual(1 - turn, Simulation.Abilities.Abilities.CountLeft(View, _user, courage));
            Assert.HasCount(1 - turn, FindMade());
            Assert.IsFalse(Has(_user, typeof(UseAbility)));
        }
        // The one from the first use.
        Assert.IsTrue(Simulation.Abilities.Abilities.TryGetCooldown(View, _user, courage, out CooldownLeft left));
        Assert.IsLessThan(4.4, left.Seconds);
    }

    [TestMethod]
    public void ToggleThatWasToEndWhatIsGoneByThenDoesNothing()
    {
        Start(enemyAt: 5, $"{Courage}, \"paysAt\": \"start\"");
        AbilityDefinition courage = Find("courage");
        Assert.IsNull(_abilities.Use(_world, _user, courage, new(_user)));
        Run(5);
        Assert.IsNull(_abilities.Use(_world, _user, courage, new(_user)));
        Run(1);
        _world.Remove(Assert.ContainsSingle(FindMade()));
        Run(5);
        Assert.IsEmpty(FindMade());
        Assert.AreEqual(20, Mana);
    }

    [TestMethod]
    [DataRow(false, 30)]
    [DataRow(true, 10)]
    public void NobodyPaysTwiceForOneUse(bool repeats, int left)
    {
        Start(enemyAt: 5, Bolt.Replace("\"marks\"", $"\"paysAt\": \"start\", \"repeats\": {(repeats ? "true" : "false")}, \"marks\"", StringComparison.Ordinal));
        Use("bolt");
        Run(2);
        EntityId stun = _world.Attach(_user, new Holds("stunned"));
        Run(2);
        _world.End(stun);
        Run(25);
        Assert.AreEqual(left, Mana);
        Assert.AreEqual(repeats ? 80 : 100, EnemyLife);
        Assert.AreEqual(!repeats, _told.Contains("refused bolt: abilities:interrupted"));
    }
}
