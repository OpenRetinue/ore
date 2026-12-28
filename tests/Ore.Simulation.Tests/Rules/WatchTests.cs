// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class WatchTests
{
    private readonly record struct Look(EntityId Watcher, EntityId At, bool Stops = false);

    private sealed class Looking : Operation<Look, Look>
    {
        protected internal override void Describe(in Look request, OperationScope scope) => scope.AddTarget(request.Watcher);

        protected internal override Look Resolve(in Look request, OperationRolls rolls) => request;

        protected internal override void Apply(in Look request, in Look outcome, OperationChanges changes)
        {
        }

        protected internal override void Tell(in Look request, in Look outcome, OperationEvents events) => events.Tell(outcome);
    }

    private sealed record Named(string Name) : RuleParameters;

    private sealed class Watcher(List<string> told) : Rule<Named>,
        IReactTo<Look>, IReactTo<LifeChanged>, IReactToWatched<LifeChanged>, IReactToWatched<LifeChanged, AsSource>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Look happened)
        {
            bool did = happened.Stops ? rule.StopWatching(happened.At) : rule.Watch(happened.At);
            Assert.IsTrue(did);
        }

        public void React(RuleContext rule, in LifeChanged happened)
        {
            // Too late for the event that led to it.
            rule.Watch(rule.Owner);
            _told.Add($"{Parameters(rule).Name} itself");
        }

        public void ReactToWatched(RuleContext rule, EntityId watched, in LifeChanged happened) =>
            _told.Add($"{Parameters(rule).Name} saw");

        public void ReactToWatched(RuleContext rule, EntityId watched, in LifeChanged happened, AsSource role) =>
            _told.Add($"{Parameters(rule).Name} saw who did it");
    }

    private sealed record Seen : RuleParameters;

    private abstract class Seeing<TEvent>(List<string> told) : Rule<Seen>, IReactTo<TEvent>, IReactToWatched<TEvent>
        where TEvent : struct
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in TEvent happened) => _told.Add("seer itself");

        public void ReactToWatched(RuleContext rule, EntityId watched, in TEvent happened) => _told.Add("seer saw");
    }

    private sealed class Seer(List<string> told) : Seeing<LifeChanged>(told), IReactTo<Look>
    {
        public void React(RuleContext rule, in Look happened) => Assert.IsTrue(rule.Watch(happened.At));
    }

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly Looking _look = new();
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly EntityId _target;
    private readonly EntityId _first;
    private readonly EntityId _second;
    private World _world;

    public WatchTests()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("watcher", 1, new Watcher(_told));
        rules.AddRule("seer", 1, new Seer(_told));
        rules.AddOperation("look", _look);
        _life = rules.AddLife(new LifeValue());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _target = CreateActor("target");
        _first = CreateActor("first");
        _second = CreateActor("second");
        _world.StepPaused();
        _world.Request(_look, new Look(_second, _target));
        _world.Request(_look, new Look(_first, _target));
        _world.StepPaused();
    }

    private EntityId CreateActor(string name) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Rules = [new Named(name)] });

    private void AssertToldOfHarm(EntityId target, EntityId source, params string[] expected)
    {
        _told.Clear();
        _world.Request(_life.Harm, new Harm(target, 1) { Source = source });
        _world.StepPaused();
        Assert.AreSequenceEqual(expected, _told);
    }

    [TestMethod]
    public void WatchersAreToldLastInTheOrderInWhichTheyBegan()
    {
        AssertToldOfHarm(_target, default, "target itself", "second saw", "first saw");
        // Watching again keeps the place.
        _world.Request(_look, new Look(_second, _target));
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.StepPaused();
        _world.CopyTo(snapshot);
        using MemoryStream saved = new();
        using (Utf8JsonWriter writer = new(saved))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, saved.ToArray());
        AssertToldOfHarm(_target, default, "target itself", "second saw", "first saw", "target saw");

        _world.Request(_look, new Look(_second, _target, Stops: true));
        _world.Request(_look, new Look(_second, _target));
        AssertToldOfHarm(_target, default, "target itself", "first saw", "target saw", "second saw");
    }

    [TestMethod]
    public void ARuleHearsWhatItReactsToThroughAGenericBaseClass()
    {
        EntityId seer = _world.Create(new NewEntity { States = [_life.WithFull()], Rules = [new Seen()] });
        _world.StepPaused();
        _world.Request(_look, new Look(seer, _target));
        _world.StepPaused();
        AssertToldOfHarm(_target, default, "target itself", "second saw", "first saw", "seer saw");
        AssertToldOfHarm(seer, default, "seer itself");
    }

    [TestMethod]
    public void WatcherHearsWhatTheWatchedDidAndMissesWhatHappensInItsSleep()
    {
        _world.Leave(_first);
        _world.StepPaused();
        AssertToldOfHarm(_second, _target, "second itself", "second saw who did it");
        _world.Return(_first);
        _world.StepPaused();
        AssertToldOfHarm(_target, default, "target itself", "second saw", "first saw");
    }
}
