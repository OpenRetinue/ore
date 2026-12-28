// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    // The wind-up takes 0.8 s, and nobody decides by the period within the test.
    [TestMethod]
    [DataRow("user.seconds_to_blow < 1", BrainWarnings.Blows, 0.3f, 1f, false, 1, DisplayName = "in time")]
    [DataRow("user.seconds_to_blow < 1", BrainWarnings.Blows, 1f, 1f, false, 0, DisplayName = "the blow lands before they react")]
    [DataRow("user.seconds_to_blow < 1", BrainWarnings.Blows, 0.3f, 0f, false, 0, DisplayName = "not noticed")]
    [DataRow("user.seconds_to_blow < 1", BrainWarnings.Blows, 0.3f, 1f, true, 0, DisplayName = "broken off before they react")]
    [DataRow("user.seconds_to_blow < 1", BrainWarnings.Shots | BrainWarnings.Telegraphs, 0.3f, 1f, false, 0, DisplayName = "not warned of blows")]
    [DataRow("1 > 0", BrainWarnings.Blows, 0.3f, 1f, false, 0, DisplayName = "no answer to a blow")]
    public void ARaisedWeaponLetsThemDecideBeforeItLands(string when, BrainWarnings warnings, float reaction, float chance, bool isBrokenOff, int times)
    {
        _warnings = warnings;
        Start(Blow, $$""" "id": "ward", "targets": "self", "cooldown": { "seconds": 60 }, "ai": { "if": "{{when}}" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        EntityId user = Create(0, 0, [new KnownAbilities([new(_abilities.Find(new("ward"))!)]), new Brain([new UseAbilities()]) { Period = 1000, ReactionSeconds = reaction, BlowNoticeChance = chance }]);
        EntityId enemy = CreateEnemy(1.5f);
        Run(0.1f);
        Assert.IsNull(_abilities.Use(_world, enemy, _abilities.Find(new("blow"))!, new(user), isOnce: true));
        Run(0.2f);
        Assert.IsEmpty(_used);
        if (isBrokenOff)
        {
            _world.Attach(enemy, new Hold { Condition = "stunned", Seconds = 30 });
        }
        Run(0.5f);
        Assert.HasCount(times, _used);

        Run(1);
        Assert.HasCount(times, _used.Where(static use => use.Ability == "ward"));
        Assert.HasCount(isBrokenOff ? 0 : 1, _used.Where(static use => use.Ability == "blow"));
    }
}
