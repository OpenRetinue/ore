// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class LastingTests
{
    private enum PulseTimer
    {
        Pulse,
    }

    private sealed record PulseParameters(float Every, float For) : RuleParameters;

    private sealed class Pulse(List<string> told) : Rule<PulseParameters>, IReactTo<Attached>, IReactTo<Ended>,
        IReactToTimer<PulseTimer>
    {
        private readonly List<string> _told = told;

        protected internal override float GetDuration(PulseParameters parameters) => parameters.For;

        public void React(RuleContext rule, in Attached happened) =>
            rule.StartTimer(PulseTimer.Pulse, Parameters(rule).Every, repeat: true);

        public void React(RuleContext rule, in Ended happened) => _told.Add($"{rule.Tick} {happened.Reason}");

        public void ReactToTimer(RuleContext rule, PulseTimer timer, int times) =>
            _told.Add($"{rule.Tick} {rule.World.GetTimeLeft(rule.Id)} s left");
    }

    private sealed record ScriptParameters([property: JsonIgnore] Action<RuleContext>? Attached = null) : RuleParameters
    {
        [JsonIgnore]
        public Action<EndReason>? Ended { get; init; }

        [JsonIgnore]
        public Action<RuleContext>? EachStep { get; init; }
    }

    private sealed class Script : Rule<ScriptParameters>, IReactTo<Attached>, IReactTo<Ended>, IRunEachStep
    {
        public StepPhase Phase => StepPhase.Orders;

        public void React(RuleContext rule, in Attached happened) => Parameters(rule).Attached?.Invoke(rule);

        public void React(RuleContext rule, in Ended happened) => Parameters(rule).Ended?.Invoke(happened.Reason);

        public void Run(RuleContext rule) => Parameters(rule).EachStep?.Invoke(rule);
    }

    private sealed record ImmuneParameters : RuleParameters;

    private sealed class Immune : Rule<ImmuneParameters>, IRefuse<Attach>
    {
        public Refusal? Refuse(RuleAnswer rule, in Attach request, Role role) =>
            role.IsTarget && request.Parameters is PulseParameters ? new Refusal("immune") : null;
    }

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly Life _life;
    private readonly World _world;

    public LastingTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new LifeValue());
        rules.AddRule("pulse", 1, new Pulse(_told));
        rules.AddRule("script", 1, new Script());
        rules.AddRule("immune", 1, new Immune());
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
    }

    private EntityId Create(params RuleParameters[] rules)
    {
        EntityId entity = _world.Create(new NewEntity { Rules = rules });
        _world.StepPaused();
        return entity;
    }

    private void Step(int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            _world.Step();
            Assert.IsEmpty(_world.Errors);
        }
    }

    [TestMethod]
    public void LastPulseComesBeforeTheEnd()
    {
        EntityId poison = _world.Attach(_world.Entity, new PulseParameters(0.5f, 1.5f));
        _world.StepPaused();
        Assert.AreEqual(1.5f, _world.View.GetTimeLeft(poison));

        Step(20);
        Assert.AreSequenceEqual(["5 1 s left", "10 0.5 s left", "15 0 s left", "15 Finished"], _told);
    }

    [TestMethod]
    [DataRow(0f, 1)]
    [DataRow(-3f, 1)]
    [DataRow(float.NegativeInfinity, 1)]
    [DataRow(0.3f, 3)]
    [DataRow(float.PositiveInfinity, 0, DisplayName = "Endless")]
    public void RuleSetsItsTimeLeft(float seconds, int ticks)
    {
        long ended = 0;
        _world.Attach(_world.Entity, new ScriptParameters(rule => rule.SetTimeLeft(1))
        {
            EachStep = rule =>
            {
                if (rule.Tick == 2)
                {
                    rule.SetTimeLeft(seconds);
                }
            },
            Ended = _ => ended = _world.Tick,
        });
        Step(30);
        Assert.AreEqual(ticks == 0 ? 0 : 2 + ticks, ended);
    }

    [TestMethod]
    public void DurationThatIsNoNumberIsAnErrorOfWhoeverAttaches() =>
        Assert.Throws<ArgumentException>(() => _world.Attach(_world.Entity, new PulseParameters(1, float.NaN)));

    [TestMethod]
    public void WhoeverAttachesGetsTheAnswer()
    {
        EntityId immune = Create(new ImmuneParameters());
        EntityId other = Create();
        List<string> answers = [];
        EntityId refused = default;
        EntityId attached = default;
        _world.Attach(_world.Entity, new ScriptParameters(rule =>
        {
            rule.Attach(new Attach(immune, new PulseParameters(1, 9)), out refused)
                .Then((_, _) => answers.Add("attached"))
                .IfRefused((r, refusal) => answers.Add($"{refusal.Reason} {r.Exists(refused)}"));
            rule.Attach(new Attach(other, new PulseParameters(1, 9)), out attached)
                .Then((r, outcome) => answers.Add($"{outcome.Use == attached} {r.Exists(attached)}"));
        }));

        Step(1);
        Assert.AreSequenceEqual(["immune False", "True True"], answers);
        Assert.IsFalse(_world.Exists(refused));
    }

    [TestMethod]
    public void WhoeverCreatesGetsTheAnswer()
    {
        List<string> answers = [];
        EntityId gate = default;
        EntityId refused = default;
        NewEntity named = new() { Name = new DefinitionId("gate") };
        _world.Attach(_world.Entity, new ScriptParameters(rule =>
        {
            rule.Create(named, Lasts.ByItself, out gate).Then((r, created) => answers.Add($"{created.Entity == gate} {r.Exists(gate)}"));
            rule.Create(named, Lasts.ByItself, out refused)
                .Then((_, _) => answers.Add("created"))
                .IfRefused((r, refusal) => answers.Add($"{refusal.Reason} {r.Exists(refused)}"));
        }));

        Step(1);
        Assert.AreSequenceEqual(["True True", $"{gate} has the name 'gate' already False"], answers);
    }

    [TestMethod]
    public void RuleKnowsWhoAttachedIt()
    {
        EntityId archer = _world.Create(new NewEntity { States = [_life.WithFull()] });
        EntityId victim = Create();
        EntityId fire = default;
        Dictionary<string, EntityId> sources = [];
        ScriptParameters Note(string name) => new(rule => sources.Add(name, rule.Source));

        _world.Attach(archer, new ScriptParameters(rule =>
        {
            rule.Attach(rule.Owner, Note("what an actor does to itself"), Lasts.ByItself);
            rule.Attach(victim, Note("what an actor does to another"), Lasts.ByItself);
            rule.Attach(new Attach(victim, Note("named")) { Source = fire }, out _);
            fire = rule.Create(
                new NewEntity
                {
                    Rules =
                    [
                        new ScriptParameters(r =>
                        {
                            r.Attach(victim, Note("what a fire does to another"), Lasts.ByItself);
                            r.Attach(r.Owner, Note("what a fire does to itself"), Lasts.ByItself);
                        }),
                    ],
                },
                Lasts.ByItself);
        }));
        EntityId trap = Create(new ScriptParameters(rule => rule.Attach(victim, Note("trap"), Lasts.ByItself)));
        _world.Attach(_world.Entity, new ScriptParameters(rule => rule.Attach(victim, Note("world"), Lasts.ByItself)));
        _world.Remove(archer);
        Step(2);

        Assert.AreEqual(default, sources["what an actor does to itself"]);
        Assert.AreEqual(archer, sources["what an actor does to another"]);
        Assert.AreEqual(default, sources["named"]);
        Assert.AreEqual(archer, sources["what a fire does to another"]);
        Assert.AreEqual(archer, sources["what a fire does to itself"]);
        Assert.AreEqual(trap, sources["trap"]);
        Assert.AreEqual(default, sources["world"]);
    }

    [TestMethod]
    public void BoundRuleEndsWithWhatItIsBoundTo()
    {
        EntityId caster = Create();
        EntityId ring = _world.Attach(caster, new ScriptParameters());
        EntityId victim = Create();
        EntityId both = Bind("both", caster, ring);
        EntityId one = Bind("one", caster);
        EntityId free = Bind("free");
        _world.StepPaused();

        _world.End(ring);
        Step(1);
        Assert.AreSequenceEqual(["both BondEnded"], _told);
        Assert.IsFalse(_world.Exists(both));

        _world.Remove(caster);
        EntityId late = Bind("late", caster);
        Step(1);
        Assert.AreSequenceEqual(["both BondEnded", "one BondEnded"], _told);
        Assert.IsFalse(_world.Exists(one) || _world.Exists(late));
        Assert.IsTrue(_world.Exists(free));

        EntityId Bind(string name, params EntityId[] to) => _world.Attach(
            new Attach(victim, new ScriptParameters { Ended = reason => _told.Add($"{name} {reason}") }) { BoundTo = to });
    }
}
