// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Defeats;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Defeats;

/// <summary>A party of a hero, a friend and a mule, of whom the mule does not count.</summary>
[TestClass]
public sealed class DefeatTests
{
    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Watches(bool IsGoneForGood) : RuleParameters;

    private sealed class WatchesRule(DefeatTests test) : Rule<Watches>, IReactTo<ReturnsFromDefeat>, IRefuse<Revive>
    {
        private readonly DefeatTests _test = test;

        protected internal override Lifetime? GetLifetime(Watches parameters) => Lifetime.UntilRemoved;

        protected internal override SleepReasons GetStaysAwakeWhile(Watches parameters) => SleepReasons.OwnerDead;

        public void React(RuleContext rule, in ReturnsFromDefeat happened) => _test._told.Add(_test._life.GetCondition(rule.World, rule.Owner));

        public Refusal? Refuse(RuleAnswer rule, in Revive request, Role role) => Parameters(rule).IsGoneForGood ? new Refusal("they are gone for good") : null;
    }

    private readonly List<LifeCondition> _told = [];
    private LifeSettings _settings = new() { CanGoDown = true };
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private GroupDefeats _defeats = null!;
    private World _world = null!;
    private EntityId _party, _hero, _friend, _mule;

    [TestMethod]
    public void AFallIsOverWhenSomebodyGetsUpInTimeAndElseIsADefeat()
    {
        Start("party");
        Fell(_hero);
        Assert.AreEqual(DefeatStage.Standing, Stage);
        // The mule is up, and the hero can still wake.
        Fell(_friend);
        Assert.AreEqual(DefeatStage.Standing, Stage);

        Kill(_hero);
        Kill(_friend);
        Assert.AreEqual(DefeatStage.Falling, Stage);
        Run(20);
        _world.Request(_life.Revive, new Revive(_hero, 10));
        Run(2);
        Assert.AreEqual(DefeatStage.Standing, Stage);

        Kill(_hero);
        Run(27);
        SaveAndLoad();
        Assert.AreEqual(DefeatStage.Falling, Stage);
        Run(5);
        Assert.AreEqual(DefeatStage.Defeated, Stage);
        // Nothing but the game takes it further.
        _world.Request(_life.Revive, new Revive(_hero, 10));
        Run(2);
        Assert.AreEqual(DefeatStage.Defeated, Stage);
    }

    [TestMethod]
    public void AFinalFallGoesOnThoughSomebodyGetsUp()
    {
        Start("doomed");
        Kill(_hero);
        Kill(_friend);
        _world.Request(_life.Revive, new Revive(_hero, 10));
        Run(35);

        Assert.AreEqual(DefeatStage.Defeated, Stage);
    }

    [TestMethod]
    public void EachIsToldWhereTheyLieAndGetsUpUnlessARuleRefuses()
    {
        Start("party");
        Fell(_mule);
        _world.Attach(_hero, new Watches(IsGoneForGood: false));
        _world.Attach(_friend, new Watches(IsGoneForGood: true));
        Kill(_hero);
        Kill(_friend);
        Run(35);
        Assert.AreEqual(new DefinitionId("groups:other-stage"), _world.Check(_defeats.Change, new ChangeDefeat(_party, DefeatStage.Standing))?.Kind);

        _world.Request(_defeats.Change, new ChangeDefeat(_party, DefeatStage.Returning) { Life = 0.5 });
        Run(3);
        Assert.AreSequenceEqual([LifeCondition.Dead, LifeCondition.Dead], _told);
        Assert.AreEqual((LifeCondition.Up, LifeCondition.Dead, LifeCondition.Up), (Of(_hero), Of(_friend), Of(_mule)));
        Assert.AreEqual(50, _world.View.Get(_hero, _life));

        // Nobody looks on the way, and everybody does at its end.
        Kill(_hero);
        Assert.AreEqual(DefeatStage.Returning, Stage);
        _world.Request(_defeats.Change, new ChangeDefeat(_party, DefeatStage.Standing));
        Run(3);
        Assert.AreEqual(DefeatStage.Falling, Stage);
    }

    [TestMethod]
    [DataRow(0.25, 25)]
    [DataRow(0.05, 10)]
    public void WhoeverIsDownGetsUpWithTheShareAsTheDeadDoThoughHealingWouldNotWakeThemYet(double share, double life)
    {
        _settings = new() { CanGoDown = true, WakesAt = 0.4, LeastLife = 10 };
        Start("party");
        Fell(_mule);
        Fell(_hero);
        Kill(_friend);
        Run(35);
        Assert.AreEqual(DefeatStage.Defeated, Stage);

        _world.Request(_defeats.Change, new ChangeDefeat(_party, DefeatStage.Returning) { Life = share });
        Run(3);

        Assert.AreEqual((LifeCondition.Up, LifeCondition.Up), (Of(_hero), Of(_friend)));
        Assert.AreEqual((life, life), (_world.View.Get(_hero, _life), _world.View.Get(_friend, _life)));
    }

    [TestMethod]
    public void ARuleThatReplacesTheOneOfAFallGivesItItsOwnTime()
    {
        Start("party");
        Kill(_hero);
        Kill(_friend);
        Kill(_mule);
        Run(10);
        _world.Attach(_party, new CanBeDefeated { Seconds = 1 });
        Run(5);
        Assert.AreEqual(DefeatStage.Falling, Stage);
        Run(10);
        Assert.AreEqual(DefeatStage.Defeated, Stage);
    }

    [TestMethod]
    public void WithoutAShareOfLifeNobodyGetsUp()
    {
        Start("party");
        Kill(_hero);
        Kill(_friend);
        Run(35);
        _world.Request(_defeats.Change, new ChangeDefeat(_party, DefeatStage.Returning));
        Run(3);

        Assert.AreEqual((DefeatStage.Returning, LifeCondition.Dead), (Stage, Of(_hero)));
    }

    [TestMethod]
    [DataRow("""{ "id": "x", "rules": { "defeat": { "rule": "groups:defeat" } } }""", "Only a group is defeated, and this is no group.")]
    [DataRow("""{ "id": "x", "isGroup": true, "rules": { "defeat": { "rule": "groups:defeat", "seconds": -1 } } }""", "'seconds' is not below 0")]
    public void AFaultInTheContentIsFound(string entity, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build(", " + entity)).Message);

    private DefeatStage Stage => _defeats.GetStage(_world.View, _party);

    private LifeCondition Of(EntityId who) => _life.GetCondition(_world.View, who);

    private void Start(string party)
    {
        Assert.IsEmpty(Build());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _party = _world.Create(_entities.Make(new DefinitionId(party)));
        _mule = Create("mule");
        Run(2);
        Assert.AreEqual(DefeatStage.Standing, Stage, "Nobody who counts has come yet.");
        (_hero, _friend) = (Create("hero"), Create("hero"));
        Run(1);
    }

    private EntityId Create(string kind)
    {
        EntityId who = _world.Create(_entities.Make(new DefinitionId(kind)));
        _world.Attach(who, new Member(_party));
        return who;
    }

    private IReadOnlyList<ContentProblem> Build(string more = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = $$"""
                [{ "id": "party", "isGroup": true, "rules": { "defeat": { "rule": "groups:defeat", "seconds": 3, "counts": "has_mark(person)" } } },
                 { "id": "doomed", "inherits": "party", "rules": { "defeat": { "isFinal": true } } },
                 { "id": "hero", "marks": ["person"] },
                 { "id": "mule" }{{more}}]
                """,
        });
        _life = setup.Rules.AddLife(new Hundred(), (_, _) => _settings);
        setup.Rules.AddGroups(new GroupOptions());
        setup.Rules.AddRule("watches", 1, new WatchesRule(this));
        _defeats = setup.AddDefeats(_life);
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.IsGroup ? [] : [_life.WithFull()] });
        setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems);
        _schema = schema!;
        return problems;
    }

    private void Fell(EntityId who)
    {
        _world.Request(_life.Harm, new Harm(who, 100));
        Run(2);
        Assert.AreEqual(LifeCondition.Down, Of(who));
    }

    private void Kill(EntityId who)
    {
        _world.Request(_life.Kill, new Kill(who));
        Run(2);
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
        }
    }

    private void SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
        _world.ThrowsOnRuleError = true;
    }
}
