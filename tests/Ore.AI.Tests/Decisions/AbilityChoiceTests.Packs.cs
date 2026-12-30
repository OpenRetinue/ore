// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text;
using Ore.AI.Decisions;
using Ore.AI.Fleeing;
using Ore.AI.Packs;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

/// <summary>Wolves without a home who find each other.</summary>
public sealed partial class AbilityChoiceTests
{
    [TestMethod]
    public void WhoeverIsAloneFindsAPackWithRoomAndTheAlphaLeadsIt()
    {
        StartStrays();
        EntityId bear = CreateStray("bear", 1);
        EntityId hostile = CreateStray("stray", -1);
        _enemies.Add(hostile);
        EntityId one = CreateStray("stray", 0);
        Run(3);
        Assert.IsFalse(_world.View.TryGetGroup(one, out _));

        EntityId other = CreateStray("stray", 3);
        Run(3);
        Assert.IsTrue(_world.View.TryGetGroup(one, out EntityId pack) && _world.View.TryGetGroup(other, out EntityId same) && same == pack);
        SaveAndLoad();
        EntityId alpha = CreateStray("alpha_stray", 5);
        Run(3);
        Assert.AreEqual(alpha, _world.View.GetLeader(pack));
        EntityId late = CreateStray("stray", 2);
        EntityId far = CreateStray("stray", 19);
        Run(3);
        List<EntityId> members = [];
        _world.View.FindMembers(pack, members);
        Assert.IsTrue(members.ToHashSet().SetEquals([one, other, alpha]));

        // The dead make room.
        _world.Request(_life.Kill, new Kill(other));
        Run(3);
        Assert.IsTrue(_world.View.TryGetGroup(late, out EntityId joined) && joined == pack);
        Assert.IsFalse(_world.View.TryGetGroup(bear, out _) || _world.View.TryGetGroup(hostile, out _) || _world.View.TryGetGroup(far, out _));
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(2, false)]
    [DataRow(7, false)]
    [DataRow(13, false)]
    [DataRow(1, true)]
    [DataRow(7, true)]
    public void AFightComesOutTheSameWhateverElseWasMadeBefore(int others, bool haveLife)
    {
        string alone = Fight(0, haveLife);
        Assert.IsGreaterThan(20, alone.Count(static letter => letter == ','));

        Assert.AreEqual(alone, Fight(others, haveLife));

        string Fight(int others, bool haveLife)
        {
            _moreFiles.Clear();
            _moreFiles.Add(("combat/life.json", """{ "regains": 0.5 }"""));
            _enemies.Clear();
            StartStrays(Blow, Bolt);
            for (int index = 0; index < others; index++)
            {
                _world.Create(new NewEntity { States = haveLife ? [_life.WithValue(50)] : [] });
            }
            List<EntityId> people = [];
            Flee flee = new(new FleeSettings { Distance = 6, LeastDistance = 1, SafeDistance = 5 }, 5, 8) { BelowLife = 0.98 };
            for (int index = 0; index < 4; index++)
            {
                people.Add(Create(-3, index * 2, MakeRules(new UseAbilities(), "blow", "bolt")));
                RuleParameters[] rules = MakeRules(new UseAbilities(), "blow", "bolt");
                people.Add(Create(3, index * 2, [.. rules[..^1], new Brain([flee, new UseAbilities()])]));
                _enemies.Add(people[^1]);
            }
            for (int index = 0; index < 4; index++)
            {
                people.Add(CreateStray("stray", (index * 2) - 10));
            }
            StringBuilder log = new();
            _world.Events.Listen<LifeChanged>(told =>
            {
                if (people.Contains(told.Target))
                {
                    log.Append(CultureInfo.InvariantCulture, $"{told.Tick} {people.IndexOf(told.Target)} {told.Event.After} by {people.IndexOf(told.Event.Source)}, ");
                }
            });
            _world.Events.Listen<MemberJoined>(told => log.Append(CultureInfo.InvariantCulture, $"{told.Tick} {people.IndexOf(told.Event.Who)} joins, "));
            Run(20);
            return log.ToString();
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "also if they were away meanwhile")]
    public void WhoeverLeavesTheirPackStaysAloneForAWhile(bool isAway)
    {
        StartStrays();
        EntityId[] wolves = [CreateStray("stray", 0), CreateStray("stray", 2), CreateStray("stray", 4)];
        Run(3);
        Assert.IsTrue(_world.View.TryGetGroup(wolves[2], out EntityId pack));
        _world.End(_world.View.GetMembership(wolves[2]));
        Run(0.1f);
        if (isAway)
        {
            _world.Leave(wolves[2]);
            Run(0.1f);
            _world.Return(wolves[2]);
        }
        Run(3);
        Assert.IsFalse(_world.View.TryGetGroup(wolves[2], out _));
        Run(3);
        Assert.IsTrue(_world.View.TryGetGroup(wolves[2], out EntityId again) && again == pack);
    }

    [TestMethod]
    public void NobodyTakesWhoeverHasJustLeftTheirPackIntoAnother()
    {
        StartStrays();
        EntityId[] leavers = [CreateStray("stray", 0), CreateStray("stray", 2)];
        Run(3);
        EntityId pack = _world.View.TryGetGroup(leavers[0], out EntityId found) ? found : default;
        Assert.AreNotEqual(default, pack);
        _world.Remove(pack);
        EntityId other = CreateStray("stray", 4);
        Run(3);
        Assert.IsFalse(_world.View.TryGetGroup(other, out _));
        Run(3);
        Assert.IsTrue(_world.View.TryGetGroup(other, out _));
    }

    [TestMethod]
    public void ThoseWhoWakeInOneStepFormNoPackThatIsTooLarge()
    {
        StartStrays();
        EntityId[] strays = [.. Enumerable.Range(0, 8).Select(index => CreateStray("stray", index * 0.9f))];
        _world.Land();
        foreach (EntityId stray in strays)
        {
            _world.Leave(stray);
        }
        Run(3);
        Assert.IsFalse(strays.Any(stray => _world.View.TryGetGroup(stray, out _)));
        foreach (EntityId stray in strays)
        {
            _world.Return(stray);
        }
        // Once for those who come back, and once for their timers.
        Run(0.1f);

        List<int> sizes = [.. strays.Select(stray => _world.View.TryGetGroup(stray, out EntityId pack) ? pack : default).GroupBy(static pack => pack).Select(static one => one.Count()).Order()];
        Assert.AreSequenceEqual([2, 3, 3], sizes);
    }

    [TestMethod]
    public void ThoseWhoAreMadeTogetherAndLookAtOnceFormOnePackInTurns()
    {
        StartStrays();
        EntityId[] strays = [.. Enumerable.Range(0, 80).Select(index => CreateStray("hasty_stray", index * 0.09f))];
        _world.Step();
        _world.Step();
        // The first look takes in two, and each of the other turns one.
        Assert.AreEqual(new TurnOptions().Least + 1, strays.Count(stray => _world.View.TryGetGroup(stray, out _)));
        _world.Step();
        Assert.HasCount(1, strays.Select(stray => _world.View.TryGetGroup(stray, out EntityId pack) ? pack : default).Where(static pack => pack != default).Distinct());
        Assert.IsTrue(strays.All(stray => _world.View.TryGetGroup(stray, out _)));
    }

    [TestMethod]
    [DataRow("as they are made")]
    [DataRow("as they come back")]
    public void ThoseWhoLookedAtOnceAndFoundNobodyGoOnLookingOneAfterTheOther(string when)
    {
        StartStrays();
        EntityId[] strays = [.. Enumerable.Range(0, 10).Select(index => CreateStray("hasty_stray", index * 20))];
        Run(0.1f);
        if (when == "as they come back")
        {
            Array.ForEach(strays, stray => _world.Leave(stray));
            Run(0.1f);
            Array.ForEach(strays, stray => _world.Return(stray));
            Run(0.1f);
        }
        for (int index = 0; index < strays.Length; index++)
        {
            CreateStray("late_stray", (index * 20) + 2);
        }
        HashSet<int> counts = [];
        for (int step = 0; step < 10 * _world.TicksPerSecond; step++)
        {
            _world.Step();
            counts.Add(strays.Count(stray => _world.View.TryGetGroup(stray, out _)));
        }
        Assert.Contains(10, counts);
        Assert.IsGreaterThan(4, counts.Count);
    }

    private void StartStrays(params string[] abilities)
    {
        _moreFiles.Add(("entities/strays.json", """
            [{ "id": "pack", "isGroup": true },
             { "id": "stray", "body": { "radius": 0.4, "height": 1 }, "marks": ["wolf"], "rules": { "pack": {
                 "rule": "ai:finds-pack", "what": "pack", "within": 8, "most": 3, "with": "has_mark(wolf)", "leads": "has_mark(alpha)", "rejoinsAfter": 4 } } },
             { "id": "hasty_stray", "inherits": "stray", "rules": { "pack": { "rule": "ai:finds-pack", "what": "pack", "within": 8, "most": 100, "every": 10, "firstAfter": 0 } } },
             { "id": "late_stray", "inherits": "stray", "rules": { "pack": { "rule": "ai:finds-pack", "what": "pack", "within": 8, "most": 100, "firstAfter": 60 } } },
             { "id": "alpha_stray", "inherits": "stray", "marks": ["wolf", "alpha"] },
             { "id": "bear", "inherits": "stray", "marks": ["bear"] }]
            """));
        Start(abilities);
    }

    private EntityId CreateStray(string id, float x)
    {
        NewEntity stray = _entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, 0)));
        return _world.Create(stray with { States = [.. stray.States, _life.WithFull(), _mana.WithFull()] });
    }
}
