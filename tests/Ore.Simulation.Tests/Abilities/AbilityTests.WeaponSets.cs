// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Bash = """
        "id": "bash", "targets": "enemy", "range": { "most": 3 }, "needs": [{ "if": "user.has_stance(guard)", "reason": "guard" }], "windUp": 0.2, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
        """;

    private void StartWithSets(float switchSeconds)
    {
        _switchSeconds = switchSeconds;
        Start(enemyAt: 8, Bash, Blow);
        _user = MakeFighter();
        Run(1);
    }

    private Refusal? UseWithSet(string name, int set)
    {
        Refusal? why = _abilities.Use(_world, _user, Find(name), new(_enemy), set: set);
        _world.Land();
        return why;
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(0.5f)]
    public void AnOrderChangesToItsSetBeforeItGoesThere(float seconds)
    {
        StartWithSets(seconds);
        Assert.IsNotNull(Use("bash"));
        Assert.IsTrue(UseWithSet("bash", 3)!.IsMistake);
        Assert.IsNull(UseWithSet("bash", 1));
        Vector3 start = View.GetPlace(_user).Position;
        while (View.GetChosenSet(_user) == 0)
        {
            Assert.AreEqual(start, View.GetPlace(_user).Position);
            Run(1);
        }
        _world.ChooseSet(new(_user, 2));
        RunUntil("refused bash: guard");
        Assert.AreSequenceEqual(["set 1", "set 2", "refused bash: guard"], _told, "It changes once.");

        _told.Clear();
        Assert.IsNull(UseWithSet("bash", 1));
        RunUntil("used bash");
        Assert.AreSequenceEqual(["set 1", "started bash", "used bash"], _told);
        Run(40);
        Assert.AreEqual(1, View.GetChosenSet(_user), "It stays in hand afterwards.");
    }

    [TestMethod]
    public void AnotherOrderEndsTheChangeAndTheSetStays()
    {
        StartWithSets(1);
        Assert.IsNull(UseWithSet("bash", 1));
        Run(3);
        Assert.IsTrue(View.TryGetSetSwitch(_user, out _));
        Assert.IsNull(UseWithSet("blow", 0));
        RunUntil("used blow");
        Assert.AreEqual(0, View.GetChosenSet(_user));
        Assert.DoesNotContain("set 1", _told);
    }

    [TestMethod]
    public void AnOrderBeginsItsChangeAnewAfterAStun()
    {
        StartWithSets(1);
        Assert.IsNull(UseWithSet("bash", 1));
        Run(5);
        _world.Attach(_user, new Hold { Condition = "stunned", Seconds = 0.5f });
        Run(8);
        Assert.AreEqual(0, View.GetChosenSet(_user));
        RunUntil("used bash");
        Assert.AreSequenceEqual(["set 1", "started bash", "used bash"], _told);
    }
}
