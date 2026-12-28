// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

/// <summary>A rule that hears an event for others, and passes it on to those whom it concerns.</summary>
[TestClass]
public sealed class PassOnTests
{
    private readonly record struct Bell(EntityId World);

    private readonly record struct Rang(EntityId World, string By);

    private enum Later
    {
        PassOn,
    }

    private sealed record Hears(string Name) : RuleParameters;

    private sealed class HearsRule(PassOnTests test) : Rule<Hears>, IReactTo<Attached>, IReactInRole<Bell, AsPlace>, IReactTo<Rang>, IReactToTimer<Later>
    {
        private readonly PassOnTests _test = test;

        public void React(RuleContext rule, in Attached happened)
        {
            if (Parameters(rule).Name == "late")
            {
                rule.StartTimer(Later.PassOn, 0.1f);
            }
        }

        public void React(RuleContext rule, in Rang happened) => _test._heard.Add($"{Parameters(rule).Name} hears {happened.By}");

        public void ReactToTimer(RuleContext rule, Later timer, int times) => rule.PassOn(rule.Id);

        public void ReactInRole(RuleContext rule, in Bell happened, AsPlace role)
        {
            string name = Parameters(rule).Name;
            _test._heard.Add(name);
            rule.Request(_test._rang, new Rang(rule.World.Entity, name));
            if (_test._passes.TryGetValue(name, out EntityId[]? others))
            {
                foreach (EntityId other in others)
                {
                    rule.PassOn(other);
                }
            }
            if (name == _test._fails)
            {
                throw new NotSupportedException("a fault of the game");
            }
        }
    }

    private readonly List<string> _heard = [];
    private readonly Dictionary<string, EntityId[]> _passes = [];
    private readonly TellOperation<Bell> _bell = new(static bell => bell.World);
    private readonly TellOperation<Rang> _rang = new(static rang => rang.World);
    private readonly World _world;
    private readonly EntityId _first;
    private readonly EntityId _second;
    private string? _fails;

    public PassOnTests()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("hears", 1, new HearsRule(this));
        rules.AddOperation("bell", _bell);
        rules.AddOperation("rang", _rang);
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        _world.Attach(_world.Entity, new Hears("porter"));
        (_first, _second) = (_world.Attach(_world.Create(new NewEntity()), new Hears("first")), _world.Attach(_world.Create(new NewEntity()), new Hears("second")));
        _passes["porter"] = [_second, _first];
        _world.Land();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("second")]
    [DataRow("porter")]
    public void ThoseWhomAnEventIsPassedOnToHearItBeforeAnythingLandsAlsoIfOneFails(string? fails)
    {
        _fails = fails;
        Ring();

        // What the porter asks for is dropped when it fails, and whom it has passed it on to do not hear it then.
        string[] expected = fails switch
        {
            null => ["porter", "second", "first", "porter hears porter", "porter hears second", "porter hears first"],
            "second" => ["porter", "second", "first", "porter hears porter", "porter hears first"],
            _ => ["porter"],
        };
        Assert.AreSequenceEqual(expected, _heard);
        Assert.HasCount(fails is null ? 0 : 1, _world.Errors);
        if (fails == "second")
        {
            Assert.AreEqual((_second, new Hears("second")), (_world.Errors[0].Use, _world.Errors[0].Parameters));
        }
    }

    [TestMethod]
    public void WhatWasPassedOnIsNotPassedOnAgainAndATimerHasNothingToPassOn()
    {
        _passes["porter"] = [_first];
        _passes["first"] = [_second];
        Ring();
        Assert.AreSequenceEqual(["porter", "first", "porter hears porter"], _heard);
        Assert.IsInstanceOfType<InvalidOperationException>(Assert.ContainsSingle(_world.Errors).Exception);

        _world.Attach(_world.Entity, new Hears("late"));
        _world.Step();
        _world.Step();
        Assert.IsInstanceOfType<InvalidOperationException>(Assert.ContainsSingle(_world.Errors).Exception);
    }

    [TestMethod]
    public void WhoeverIsAwayOrGoneHearsNothing()
    {
        _world.Leave(_world.View.GetOwner(_first));
        _world.End(_second);
        _world.Land();
        Ring();

        Assert.AreSequenceEqual(["porter", "porter hears porter"], _heard);
        Assert.IsEmpty(_world.Errors);
    }

    private void Ring()
    {
        _world.Request(_bell, new Bell(_world.Entity));
        _world.Step();
    }
}
