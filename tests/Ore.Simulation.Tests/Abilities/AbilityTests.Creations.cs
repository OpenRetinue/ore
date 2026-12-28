// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    public void WhoeverIsCalledNeedsFreeGroundBeforeAnythingIsPaid()
    {
        const string Call = """
            "id": "call", "targets": "point", "range": { "most": 8 }, "windUp": 0.2, "costs": { "mana": 5 }, "leaves": { "create": "wolf", "until": "user", "within": 0 }
            """;
        Start(enemyAt: 5, Call, Call.Replace("\"within\": 0", "\"within\": 3", StringComparison.Ordinal).Replace("\"call\"", "\"call_beside\"", StringComparison.Ordinal));
        NavigationPlace taken = View.GetPlace(_enemy);
        double mana = View.Get(_user, _mana);
        Assert.AreEqual(AbilityReasons.NoRoom, _abilities.Use(_world, _user, Find("call"), new(taken))?.Kind);
        Run(5);
        Assert.AreEqual(mana, View.Get(_user, _mana));

        Assert.IsNull(_abilities.Use(_world, _user, Find("call_beside"), new(taken)));
        Run(5);
        float apart = Vector3.Distance(taken.Position, View.GetPlace(Assert.ContainsSingle(FindMade())).Position);
        Assert.IsInRange(0.7f, 3, apart);
    }

    // The ground ends at 20 m on each side, and the user looks toward +X.
    [TestMethod]
    [DataRow(10, "[90, -90]", "world", 3, new float[] { 4, 16 }, DisplayName = "Two directions of the world")]
    [DataRow(10, "[0]", "user", 3, new float[] { 16 }, DisplayName = "Ahead of the user")]
    [DataRow(16.5f, "[90, -90]", "world", 3, new float[] { 10.5f, 20 }, DisplayName = "As far as the ground goes")]
    [DataRow(18, "[90, -90]", "world", 3, new float[] { 12 }, DisplayName = "One direction is too short")]
    [DataRow(18, "[90]", "world", 3, new float[0], DisplayName = "None is far enough")]
    [DataRow(10, "8", "user", 7, new float[0], DisplayName = "The least is above the most")]
    public void WhatIsCreatedComesSomeWayOffInADirectionThatLeadsFarEnough(float x, string directions, string relativeTo, float least, float[] expected)
    {
        Start(enemyAt: -15, $$"""
            "id": "call", "targets": "self", "costs": { "mana": 1 }, "leaves": { "create": "wolf", "after": 0.5, "until": "user", "within": 0.5,
            "placement": { "least": "{{least}} * user.level / 2", "most": "6 * user.level / 2", "directions": {{directions}}, "relativeTo": "{{relativeTo}}" } }
            """);
        EntityId caller = Create(x, facing: MathF.PI / 2);
        Run(1);
        HashSet<int> seen = [];
        for (int turn = 0; turn < (expected.Length == 0 ? 1 : seen.Count < expected.Length ? 12 : 4); turn++)
        {
            HashSet<EntityId> before = [.. FindMade()];
            Refusal? why = _abilities.Use(_world, caller, Find("call"), new(caller));
            Run(10);
            EntityId[] made = [.. FindMade().Except(before)];
            Assert.AreEqual(expected.Length == 0 ? AbilityReasons.NoRoom : null, why?.Kind);
            Assert.AreEqual(50 - (expected.Length == 0 ? 0 : turn + 1), View.Get(caller, _mana));
            Assert.HasCount(expected.Length == 0 ? 0 : 1, made);
            foreach (EntityId wolf in made)
            {
                Vector3 place = View.GetPlace(wolf).Position;
                int index = Array.FindIndex(expected, one => MathF.Abs(one - place.X) < 1);
                Assert.AreNotEqual(-1, index, $"It came to {place}.");
                Assert.AreEqual(0, place.Z, 0.6f);
                seen.Add(index);
                _world.Remove(wolf);
            }
            Run(1);
        }
        Assert.HasCount(expected.Length, seen);
    }

    // Somebody stands at the end of each way. The search for a free place goes round in a fixed order, so it finds a nearer one for some of them.
    [TestMethod]
    public void ADirectionDoesNotCountIfTheFreePlaceAtItsEndIsTooNear()
    {
        int[] angles = [0, 90, 180, 270];
        Start(enemyAt: 15, [.. angles.Select(angle => $$"""
            "id": "call_{{angle}}", "targets": "self", "leaves": { "create": "wolf", "until": "user", "within": 3, "placement": { "least": 4, "most": 4, "directions": [{{angle}}], "relativeTo": "world" } }
            """)]);
        (Vector3 End, string Call)[] ways = [.. angles.Select(angle => (new Vector3(MathF.Sin(angle * MathF.PI / 180), 0, MathF.Cos(angle * MathF.PI / 180)) * 4, $"call_{angle}"))];
        foreach ((Vector3 end, _) in ways)
        {
            Create(end.X, z: end.Z);
        }
        Run(1);
        CylinderShape body = _entities.Find(new DefinitionId("wolf"))!.Body!.Value;
        int tooNear = 0;
        foreach ((Vector3 end, string call) in ways)
        {
            Assert.IsTrue(View.TryFindRoom(body, new(end), 3, out NavigationPlace free));
            bool isTooNear = free.Position.Length() < 3.99f;
            Assert.AreEqual(isTooNear ? AbilityReasons.NoRoom : null, _abilities.Check(View, _user, Find(call), new(_user))?.Kind, call);
            tooNear += isTooNear ? 1 : 0;
        }
        Assert.IsGreaterThan(0, tooNear);
    }

    [TestMethod]
    public void LimitRefusesOrReplacesTheOldestAndAllEndWithTheUser()
    {
        const string Call = """
            "id": "call", "targets": "point", "range": { "most": 8 }, "costs": { "mana": 5 }, "leaves": { "create": "wolf", "until": "user", "limit": 2, "atLimit": "AT" }
            """;
        Start(enemyAt: 15, Call.Replace("AT", "refuses", StringComparison.Ordinal), Call.Replace("AT", "replacesOldest", StringComparison.Ordinal).Replace("\"call\"", "\"swap\"", StringComparison.Ordinal));
        foreach (string name in (string[])["call", "swap"])
        {
            List<EntityId> wolves = [];
            for (int turn = 0; turn < 2; turn++)
            {
                Assert.IsNull(_abilities.Use(_world, _user, Find(name), new(new NavigationPlace(new Vector3(2, 0, turn * 3)))));
                Run(2);
                wolves.AddRange(Wolves(name).Except(wolves));
            }
            Refusal? third = _abilities.Use(_world, _user, Find(name), new(new NavigationPlace(new Vector3(2, 0, -3))));
            Run(2);
            Assert.HasCount(2, Wolves(name));
            Assert.AreEqual(name == "call" ? AbilityReasons.Limit : null, third?.Kind);
            Assert.AreEqual(name == "call", _world.Exists(wolves[0]));
            Assert.IsTrue(_world.Exists(wolves[1]));
        }
        // One that dies makes room, and stays to be seen.
        EntityId dead = Wolves("call")[0];
        _world.Request(_life.Kill, new Kill(dead));
        Run(2);
        Assert.IsTrue(_world.Exists(dead));
        Assert.IsNull(_abilities.Check(View, _user, Find("call")));
        _world.Request(_life.Kill, new Kill(_user));
        Run(2);
        // The dead one is still known as called.
        Assert.AreSequenceEqual([dead], Wolves("call"));
        Assert.IsEmpty(Wolves("swap"));

        EntityId[] Wolves(string name) =>
            [.. FindMade().Where(one => Simulation.Abilities.Abilities.TryGetOrigin(View, one, out AbilityOrigin origin) && origin.Ability == new DefinitionId(name))];
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("\"after\": 0.3, ")]
    public void WhatIsLeftAtSomebodyInTheAirIsOnTheGround(string after)
    {
        Start(enemyAt: 5, $$""" "id": "call", "targets": "enemy", "range": { "most": 8 }, "leaves": { {{after}}"create": "aura", "until": "user" } """);
        _world.Attach(_enemy, new Lift { Height = 5 });
        Run(5);

        Use("call");
        Run(6);

        Assert.AreEqual(0, _world.View.GetVolume(Assert.ContainsSingle(FindMade())).Position.Y, 0.2f);
    }

    [TestMethod]
    [DataRow("""{ "create": "wolf", "until": "target" }""", false)]
    [DataRow("""{ "create": "wolf", "until": "target" }""", true)]
    [DataRow("""{ "attach": { "rule": "scar" }, "to": "target", "until": "target" }""", false)]
    public void WhatLastsUntilTheTargetDiesEndsAlsoWithoutTheUser(string leaves, bool isRemoved)
    {
        Start(enemyAt: 5, $$""" "id": "call", "targets": "enemy", "range": { "most": 8 }, "leaves": {{leaves}} """);
        Use("call");
        Run(3);
        _world.Remove(_user);
        Run(1);
        Assert.IsTrue(FindMade().Length == 1 || Has(_enemy, typeof(Scar)));
        if (isRemoved)
        {
            _world.Remove(_enemy);
        }
        else
        {
            _world.Request(_life.Kill, new Kill(_enemy));
        }
        Run(1);
        Assert.IsEmpty(FindMade());
        Assert.IsFalse(!isRemoved && Has(_enemy, typeof(Scar)));
    }

    // It comes a second after the effect, and what happens does so half a second after it.
    [TestMethod]
    [DataRow("\"until\": \"user\"", "nothing", 1)]
    [DataRow("\"until\": \"user\"", "user dies", 0)]
    [DataRow("\"until\": \"user\"", "user is removed", 0)]
    [DataRow("\"until\": []", "user dies", 1)]
    [DataRow("\"until\": []", "user is removed", 1)]
    [DataRow("\"until\": \"target\"", "target is removed", 0)]
    [DataRow("\"until\": []", "target is removed", 1)]
    public void WhatComesLaterComesUnlessItHasEndedBefore(string until, string what, int count)
    {
        Start(enemyAt: 5, $$""" "id": "call", "targets": "enemy", "range": { "most": 8 }, "leaves": { "create": "wolf", "after": 1, "seconds": 1, "limit": 1, {{until}} } """);
        Assert.IsNull(Use("call", isOnce: true));
        RunUntil("used call");
        Assert.AreEqual(1, Simulation.Abilities.Abilities.CountLeft(View, _user, Find("call")));
        Assert.AreEqual(AbilityReasons.Limit, _abilities.Check(View, _user, Find("call"))?.Kind);
        Run(5);
        EntityId who = what.StartsWith("user", StringComparison.Ordinal) ? _user : _enemy;
        if (what.EndsWith("dies", StringComparison.Ordinal))
        {
            _world.Request(_life.Kill, new Kill(who));
        }
        else if (what.EndsWith("removed", StringComparison.Ordinal))
        {
            _world.Remove(who);
        }
        Run(3);
        Assert.IsEmpty(Come());
        Run(4);
        EntityId[] made = Come();
        Assert.HasCount(count, made);
        Assert.IsTrue(made.All(one => View.GetPlace(one).Position.X > 3));
        Run(5);
        Assert.HasCount(count, Come());
        Run(5);

        Assert.IsEmpty(Come());
        List<EntityId> waiting = [];
        View.FindRules<ComesLater>(waiting);
        Assert.IsEmpty(waiting);
        Assert.IsTrue(!View.Exists(_user) || _life.IsDead(View, _user) || _abilities.Check(View, _user, Find("call")) is null);

        EntityId[] Come()
        {
            List<EntityId> rules = [];
            View.FindRules<AbilityMade>(rules);
            return [.. rules.Select(View.GetOwner)];
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARuleThatComesLaterEndsWithTheNextUseOfAToggle(bool hasCome)
    {
        Start(enemyAt: 5, """ "id": "mark", "targets": "enemy", "range": { "most": 8 }, "leaves": { "attach": { "rule": "scar" }, "to": "target", "after": 1, "isToggle": true } """);
        Assert.IsNull(Use("mark", isOnce: true));
        Run(hasCome ? 14 : 5);
        Assert.AreEqual(hasCome, Has(_enemy, typeof(Scar)));
        Assert.IsNull(Use("mark", isOnce: true));
        Run(15);

        Assert.IsFalse(Has(_enemy, typeof(Scar)));
    }

    private sealed record Slays(bool Removes, bool IsUser) : RuleParameters;

    private sealed class SlaysRule(Life life) : Rule<Slays>, IReactTo<Attached>
    {
        private readonly Life _life = life;

        public void React(RuleContext rule, in Attached happened)
        {
            List<EntityId> near = [];
            rule.World.FindNear(default, 50, near);
            foreach (EntityId one in near)
            {
                if (one == rule.Owner || rule.World.GetPlace(one).Position.X < 1 != Parameters(rule).IsUser)
                {
                    continue;
                }
                if (Parameters(rule).Removes)
                {
                    rule.Remove(one);
                }
                else
                {
                    rule.Request(_life.Kill, new Kill(one));
                }
            }
        }
    }

    [TestMethod]
    [DataRow("user", true, true, 0)]
    [DataRow("user", false, true, 0)]
    [DataRow("target", true, false, 0)]
    [DataRow("target", false, false, 0)]
    [DataRow("target", true, true, 1)]
    public void WhatEndsTheUseAsItArrivesIsGone(string until, bool removes, bool isUser, int left)
    {
        _moreEntities = $$"""{ "id": "imp", "body": { "radius": 0.4, "height": 1 }, "rules": { "slays": { "rule": "slays", "removes": {{(removes ? "true" : "false")}}, "isUser": {{(isUser ? "true" : "false")}} } } },""";
        Start(enemyAt: 5, $$""" "id": "call", "targets": "enemy", "range": { "most": 8 }, "leaves": { "create": "imp", "until": "{{until}}" } """);
        Use("call");
        Run(5);
        Assert.HasCount(left, FindMade());
    }

    [TestMethod]
    public void WhatLastsUntilTheTargetDiesEndsAlsoIfThatIsTheUser()
    {
        Start(enemyAt: 5, """ "id": "call", "targets": "self", "leaves": { "create": "wolf", "until": "target" } """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("call"), new(_user)));
        Run(2);
        Assert.HasCount(1, FindMade());
        _world.Request(_life.Kill, new Kill(_user));
        Run(2);
        Assert.IsEmpty(FindMade());
    }

    [TestMethod]
    public void ATimeBelowNothingEndsAtOnce()
    {
        Start(enemyAt: 5, """ "id": "call", "targets": "self", "leaves": { "create": "wolf", "seconds": "user.level - 10" } """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("call"), new(_user)));
        RunUntil("used call");
        Run(3);
        Assert.IsEmpty(FindMade());
    }

    [TestMethod]
    public void WhatHasATimeEndsWithItAlsoIfTheUserIsDead()
    {
        Start(enemyAt: 5, """ "id": "call", "targets": "point", "range": { "most": 8 }, "leaves": { "create": "wolf", "until": [], "seconds": "user.level / 2" } """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("call"), new(new NavigationPlace(new Vector3(2, 0, 0)))));
        Run(2);
        _world.Request(_life.Kill, new Kill(_user));
        Run(6);
        Assert.HasCount(1, FindMade());
        Run(5);
        Assert.IsEmpty(FindMade());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsLeftOnTheTargetHasItsTimeAlsoWithoutTheUser(bool isRemoved)
    {
        Start(enemyAt: 5, """ "id": "mark", "targets": "enemy", "range": { "most": 8 }, "leaves": { "attach": { "rule": "note" }, "to": "target", "until": [], "seconds": 1 } """);
        Use("mark");
        Run(2);
        if (isRemoved)
        {
            _world.Remove(_user);
        }
        else
        {
            _world.Request(_life.Kill, new Kill(_user));
        }
        Run(6);
        Assert.IsTrue(Has(_enemy, typeof(Note)));
        Run(5);
        Assert.IsFalse(Has(_enemy, typeof(Note)));
    }
}
