// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Tests.Statuses;

[TestClass]
public sealed class StatusTests
{
    private const string Might = """
        { "id": "might", "kind": "blessing", "seconds": "1 + source.power / 6", "values": { "might": "source.power" },
          "gives": { "strong": { "rule": "attributes:change", "of": "strength", "add": "value(might)" }, "tough": { "rule": "attributes:change", "of": "strength", "share": 0.5 } } }
        """;

    private const string Venom = """
        { "id": "venom", "kind": "poison", "seconds": 3, "values": { "harm": "1 + source.power" }, "strength": "value(harm)", "again": "AGAIN",
          "gives": { "harm": { "rule": "ore:harm-over-time", "amount": "value(harm)" } } }
        """;

    private sealed record Resists : RuleParameters;

    private sealed class ResistsRule : Rule<Resists>, IContribute<HoldResistance>
    {
        public void Contribute(RuleAnswer rule, in HoldResistance question, Role role, Contributions to) => to.Add(1);
    }

    private sealed class Warnings(List<string> found) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                found.Add(formatter(state, exception));
            }
        }
    }

    private readonly List<string> _told = [];
    private readonly List<string> _warnings = [];
    private EntityDefinitions _entities = null!;
    private GameAttributes _attributes = null!;
    private GameStatuses _statuses = null!;
    private Life _life = null!;
    private ConditionKind _stunned = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(params string[] statuses)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "power", "is": 0 }, { "id": "strength", "is": 10 }]""",
            ["entities/all.json"] = """
                [{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "witch", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "power": 6 } }]
                """,
            ["statuses/all.json"] = $"[{string.Join(',', statuses)}]",
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        _attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>("max_life", static question => question.Of));
        setup.AddLifeEffects(_life);
        _stunned = setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        setup.AddHolds(_stunned);
        setup.Rules.AddRule("resists", 1, new ResistsRule());
        _statuses = setup.AddStatuses();
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        Take(new World(schema, ticksPerSecond: 10, seed: 1, logger: new Warnings(_warnings)));
        return [];
    }

    [TestMethod]
    public void AStatusKeepsTheNumbersOfItsBeginningUntilItIsRenewedAlsoAfterALoad()
    {
        Assert.IsEmpty(Load(Might, """{ "id": "speed", "kind": "blessing" }"""));
        (EntityId wolf, EntityId witch) = (Create("wolf"), Create("witch"));
        Give("might", wolf, witch);
        Run(1);
        Assert.AreEqual(24, StrengthOf(wolf));
        _world.Remove(witch);
        SaveAndLoad();
        Run(10);
        Assert.AreEqual(24, StrengthOf(wolf));

        List<PresentStatus> present = [];
        GameStatuses.Find(_world.View, wolf, present);
        PresentStatus might = Assert.ContainsSingle(present);
        Assert.AreEqual(("might", 2f, might.TimeLeft / 2), (might.Definition.Id.Value, might.Seconds, might.ShareLeft));
        Assert.IsTrue(might.TimeLeft is > 0 and < 1);
        List<StatusChange> changes = [];
        _statuses.FindChanges(_world.View, might.Use, changes);
        Assert.AreEqual("strength Add 6, strength Scale 0.5", string.Join(", ", changes.Select(static change => $"{change.Attribute.Id} {change.Stage} {change.Amount}")));

        // The time and the numbers are those of nobody now, who has no power.
        Give("might", wolf);
        Run(1);
        Assert.AreEqual(15, StrengthOf(wolf));
        Give("speed", wolf);
        Run(1);
        Assert.AreEqual(10, StrengthOf(wolf));
        Assert.IsTrue(GameStatuses.Has(_world.View, wolf, new("blessing")));
        _world.Request(_statuses.End, new EndStatus(wolf, new("blessing")));
        Run(1);
        Assert.IsFalse(GameStatuses.Has(_world.View, wolf, new("speed")));
        Assert.AreEqual("might began, might renewed, might Replaced, speed began, speed Finished", string.Join(", ", _told));
    }

    [TestMethod]
    [DataRow("renews", 1)]
    [DataRow("keepsStronger", 7)]
    public void APoisonThatIsRenewedMoreOftenThanItsBeatStillHarms(string again, double each)
    {
        Assert.IsEmpty(Load(Venom.Replace("AGAIN", again, StringComparison.Ordinal)));
        (EntityId wolf, EntityId witch) = (Create("wolf"), Create("witch"));
        for (int round = 0; round < 8; round++)
        {
            Give("venom", wolf, witch);
            Give("venom", wolf);
            Run(4);
        }
        List<PresentStatus> present = [];
        GameStatuses.Find(_world.View, wolf, present);
        List<StatusDose> doses = [];
        GameStatuses.FindDoses(_world.View, Assert.ContainsSingle(present).Use, doses);
        Assert.AreEqual(each, Assert.ContainsSingle(doses).Amount);
        double before = LifeOf(wolf);
        Run(10);
        Assert.AreEqual(each, before - LifeOf(wolf));
    }

    [TestMethod]
    [DataRow("adds", 2, 76)]
    [DataRow("refuses", 1, 79)]
    [DataRow("restartsTime", 1, 65)]
    public void ASecondOneDoesWhatItSays(string again, int count, double left)
    {
        Assert.IsEmpty(Load(Venom.Replace("AGAIN", again, StringComparison.Ordinal)));
        (EntityId wolf, EntityId witch) = (Create("wolf"), Create("witch"));
        Give("venom", wolf, witch);
        Run(25);
        Give("venom", wolf);
        Run(1);
        List<PresentStatus> present = [];
        GameStatuses.Find(_world.View, wolf, present);
        Assert.HasCount(count, present);
        Run(60);
        Assert.AreEqual(left, LifeOf(wolf));
        Assert.DoesNotContain("venom renewed", _told);
    }

    [TestMethod]
    [DoNotParallelize]
    public void OnlyTheTimeBeginsAnewWithoutNewNumbers()
    {
        Assert.IsEmpty(Load(Venom.Replace("AGAIN", "restartsTime", StringComparison.Ordinal)));
        EntityId wolf = Create("wolf");
        ActiveStatus again = new(new DefinitionReference<StatusDefinition>(_statuses[new("venom")]));
        _world.Attach(wolf, new Invulnerable());
        _world.ChecksKeptValues = false;
        Assert.IsLessThanOrEqualTo(32, Allocations.WhenWarm(() =>
        {
            _world.Attach(new Attach(wolf, again));
            Run(1);
        }));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHoldLastsAsLongAsItsStatusWhichEndsWithTheLastOfWhatItGave(bool resists)
    {
        Assert.IsEmpty(Load(
            """{ "id": "stun", "seconds": 2, "gives": { "hold": { "rule": "ore:hold", "condition": "stunned" } } }""",
            """{ "id": "sting", "seconds": 1, "gives": { "hold": { "rule": "ore:hold", "condition": "stunned" }, "weak": { "rule": "attributes:change", "of": "strength", "add": -1 } } }""",
            """{ "id": "courage" }"""));
        EntityId wolf = Create("wolf");
        if (resists)
        {
            _world.Attach(wolf, new Resists());
            Run(1);
        }
        Give("stun", wolf);
        Give("sting", wolf);
        Give("courage", wolf);
        Run(15);
        Assert.AreEqual((!resists, !resists), (_world.View.Has(wolf, _stunned), GameStatuses.Has(_world.View, wolf, new("stun"))));
        Run(10);
        Assert.IsFalse(_world.View.Has(wolf, _stunned));
        Assert.IsTrue(GameStatuses.Has(_world.View, wolf, new("courage")));
        Assert.AreEqual(resists ? "stun began, stun Finished, sting began, courage began, sting Finished" : "stun began, sting began, courage began, sting Finished, stun Finished", string.Join(", ", _told));
    }

    [TestMethod]
    public void AStatusOnWhateverItDoesNotFitEndsWithoutAWarning()
    {
        Assert.IsEmpty(Load(Venom.Replace("AGAIN", "renews", StringComparison.Ordinal)));
        EntityId chest = _world.Create(new NewEntity());
        Run(1);
        Give("venom", chest);
        Run(2);
        Assert.IsFalse(GameStatuses.Has(_world.View, chest, new("venom")));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void ADoseWithItsBeatsAtTheStartHasNoneAsItsStatusEnds()
    {
        Assert.IsEmpty(Load("""{ "id": "burn", "seconds": 3, "gives": { "harm": { "rule": "ore:harm-over-time", "amount": 10, "beatsAtStart": true } } }"""));
        EntityId wolf = Create("wolf");
        Give("burn", wolf);
        Run(5);
        Assert.AreEqual(90, LifeOf(wolf));
        Run(40);
        Assert.AreEqual(70, LifeOf(wolf));
    }

    [TestMethod]
    [DataRow("""{ "id": "a", "again": "keepsStronger" }""", "$[0].strength 'keepsStronger' compares")]
    [DataRow("""{ "id": "a", "seconds": 0 }""", "$[0].seconds A status lasts more than 0 seconds")]
    [DataRow("""{ "id": "a", "values": { "x": 1, "y": "value(x)" } }""", "$[0].values.y The values of a status do not read each other")]
    [DataRow("""{ "id": "a", "gives": { "g": { "rule": "ore:harm-over-time", "amount": 1, "seconds": 2 } } }""", "$[0].gives.g A dose in a status lasts as long as that")]
    [DataRow("""{ "id": "a", "gives": { "g": { "rule": "ore:hold", "condition": "stunned", "seconds": 2 } } }""", "$[0].gives.g A hold in a status lasts as long as that")]
    [DataRow("""{ "id": "a", "gives": { "g": { "rule": "ore:harm-over-time", "amount": "value(x)" } } }, { "id": "b", "values": { "x": 1 } }""", "$[0].gives.g The status has no value 'x'")]
    [DataRow("""{ "id": "a", "gives": { "g": { "rule": "ore:absorbs", "amount": "value(x)" } } }, { "id": "b", "values": { "x": 1 } }""", "$[0].gives.g The status has no value 'x'")]
    [DataRow("""{ "id": "a", "gives": { "g": { "rule": "ore:shares-harm", "share": "value(x)" } } }, { "id": "b", "values": { "x": 1 } }""", "$[0].gives.g The status has no value 'x'")]
    [DataRow("""{ "id": "a", "gives": { "g": { "rule": "attributes:change", "of": "strength", "add": 1, "while": "has_status(a)" } } }""", "$[0].gives.g.while The 'while' of a rule cannot read 'has_status(a)'")]
    public void WhatCannotWorkIsAProblemOfTheContent(string statuses, string problem) => Assert.StartsWith(problem, Assert.ContainsSingle(Load(statuses)));

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private void Give(string status, EntityId to, EntityId by = default) =>
        _world.Attach(new Attach(to, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new(status)]))) { Source = by });

    private double LifeOf(EntityId who) => _world.View.Get(who, _life);

    private double StrengthOf(EntityId who) => _attributes.Get(_world.View, who, _attributes[new("strength")]);

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.ChecksKeptValues = true;
        _world.Events.Listen<StatusBegan>(told => _told.Add($"{told.Event.Status} began"));
        _world.Events.Listen<StatusRenewed>(told => _told.Add($"{told.Event.Status} renewed"));
        _world.Events.Listen<StatusEnded>(told => _told.Add($"{told.Event.Status} {told.Event.Reason}"));
    }

    private void SaveAndLoad()
    {
        _world.Step();
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        Take(World.Load(_schema, json.ToArray()));
    }
}
