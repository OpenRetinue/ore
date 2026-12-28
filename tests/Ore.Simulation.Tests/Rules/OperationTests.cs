// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class OperationTests
{
    private readonly record struct Payment(EntityId From, EntityId To, int Amount);

    private readonly record struct Paid(EntityId From, int Amount);

    private enum Fault
    {
        None,
        ChangesWhatItDidNotDeclare,
        TellsNobody,
        FailsInCheck,
        FailsInResolve,
    }

    private sealed class Pay(StateKind<int> gold, FlagKind marked) : Operation<Payment, Paid>
    {
        private readonly StateKind<int> _gold = gold;
        private readonly FlagKind _marked = marked;

        protected internal override void Describe(in Payment request, OperationScope scope)
        {
            scope.AddTarget(request.From);
            scope.AddTarget(request.To);
            scope.SetSource(request.From);
            scope.AllowChange(request.From, _gold);
            scope.AllowChange(request.To, _gold);
        }

        protected internal override Refusal? Check(in Payment request, WorldView world)
        {
            ThrowIf(request, Fault.FailsInCheck);
            return world.Get(request.From, _gold) < request.Amount ? new Refusal("too poor") : null;
        }

        protected internal override Paid Resolve(in Payment request, OperationRolls rolls)
        {
            ThrowIf(request, Fault.FailsInResolve);
            return new Paid(request.From, request.Amount);
        }

        protected internal override void Apply(in Payment request, in Paid outcome, OperationChanges changes)
        {
            changes.Set(request.From, _gold, changes.World.Get(request.From, _gold) - outcome.Amount);
            changes.Set(request.To, _gold, changes.World.Get(request.To, _gold) + outcome.Amount);
            if (request.Amount == (int)Fault.ChangesWhatItDidNotDeclare)
            {
                changes.Set(request.To, _marked);
            }
        }

        protected internal override void Tell(in Payment request, in Paid outcome, OperationEvents events)
        {
            if (request.Amount != (int)Fault.TellsNobody)
            {
                events.Tell(outcome);
            }
        }

        private static void ThrowIf(in Payment request, Fault fault)
        {
            if (request.Amount == -(int)fault)
            {
                throw new FormatException();
            }
        }
    }

    private readonly record struct NumberChange(EntityId Who, int Old, int? New);

    // Puts the new number in the place of the old one, or removes the old one.
    private sealed class ChangeNumber(ListKind<int> numbers, bool declares) : Operation<NumberChange, bool>
    {
        private readonly ListKind<int> _numbers = numbers;
        private readonly bool _declares = declares;

        protected internal override void Describe(in NumberChange request, OperationScope scope)
        {
            scope.AddTarget(request.Who);
            if (_declares)
            {
                scope.AllowChange(request.Who, _numbers);
            }
        }

        protected internal override bool Resolve(in NumberChange request, OperationRolls rolls) => true;

        protected internal override void Apply(in NumberChange request, in bool outcome, OperationChanges changes)
        {
            bool hasChanged = request.New is { } number
                ? changes.ReplaceInList(request.Who, _numbers, request.Old, static (in int one, in int wanted) => one == wanted, number)
                : changes.RemoveFromList(request.Who, _numbers, request.Old, static (in int one, in int wanted) => one == wanted);
            Assert.AreEqual(request.Old == 2, hasChanged);
        }

        // Of a number that is not there nothing changes, so nothing has to be told.
        protected internal override void Tell(in NumberChange request, in bool outcome, OperationEvents events)
        {
            if (request.Old == 2)
            {
                events.Tell(request);
            }
        }
    }

    private sealed record ScriptParameters(
        string Name, [property: JsonIgnore] Action<RuleContext, string>? Act = null) : RuleParameters;

    // Writes down what it hears, and does what the test says.
    private sealed class Script(List<string> told) : Rule<ScriptParameters>,
        IReactTo<Attached>, IReactTo<Ended>, IReactTo<Paid>, IReactInRole<Paid, AsSource>, IReactInRole<Paid, AsPlace>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened) => Hear(rule, "attached");

        public void React(RuleContext rule, in Ended happened) => Hear(rule, "ended");

        public void React(RuleContext rule, in Paid happened) => Hear(rule, $"paid {happened.Amount}");

        public void ReactInRole(RuleContext rule, in Paid happened, AsSource role) => Hear(rule, "as source");

        public void ReactInRole(RuleContext rule, in Paid happened, AsPlace role) => Hear(rule, "as place");

        private void Hear(RuleContext rule, string what)
        {
            _told.Add($"{Parameters(rule).Name} {what}");
            Parameters(rule).Act?.Invoke(rule, what);
        }
    }

    private sealed record TollParameters(EntityId Bank) : RuleParameters;

    private sealed class Toll(Pay pay) : Rule<TollParameters>, IRunEachStep, IReactTo<Paid>
    {
        private readonly Pay _pay = pay;

        public StepPhase Phase => StepPhase.Decisions;

        public void Run(RuleContext rule) =>
            rule.Request(_pay, new Payment(Parameters(rule).Bank, rule.Owner, 4)).Then(static (_, _) => { });

        public void React(RuleContext rule, in Paid happened)
        {
            if (happened.Amount == 4)
            {
                rule.Request(_pay, new Payment(rule.Owner, Parameters(rule).Bank, 3));
            }
        }
    }

    private sealed class ListLogger : ILogger<World>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    private readonly List<string> _told = [];
    private readonly ListLogger _log = new();
    private readonly StateKind<int> _gold;
    private readonly LinkKind _holder;
    private readonly Pay _pay;
    private readonly World _world;

    public OperationTests()
    {
        RuleSchemaBuilder rules = new();
        _gold = rules.States.AddState("gold", 1, WildForms.Default.Int32);
        _holder = rules.States.AddLink("holder", TargetRemoval.RemoveSource);
        _pay = new Pay(_gold, rules.States.AddFlag("marked"));
        rules.AddOperation("pay", _pay);
        rules.AddRule("script", 1, new Script(_told));
        rules.AddRule("toll", 1, new Toll(_pay));
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1, _log);
    }

    private EntityId Actor(int gold, params RuleParameters[] rules) =>
        _world.Create(new NewEntity { States = [_gold.WithValue(gold)], Rules = rules });

    private void AssertTold(params string[] expected) => Assert.AreSequenceEqual(expected, _told);

    [TestMethod]
    public void EveryoneIsToldInTurnAndReactionsLandBeforeWhatWaited()
    {
        EntityId poor = Actor(0);
        EntityId rich = Actor(100, new ScriptParameters("rich"));
        _world.Attach(poor, new ScriptParameters("poor", (rule, what) =>
        {
            if (what == "paid 10")
            {
                rule.Request(_pay, new Payment(poor, rich, 3));
            }
        }));
        _world.Attach(_world.Entity, new ScriptParameters("world"));
        _world.StepPaused();
        _told.Clear();

        _world.Attach(rich, new ScriptParameters("payer", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.Request(_pay, new Payment(rich, poor, 10)).Then((r, paid) => _told.Add($"then {paid.Amount}"));
                rule.Request(_pay, new Payment(rich, poor, 20));
            }
        }));
        _world.StepPaused();

        AssertTold(
            "payer attached", "then 10", "rich paid 10", "payer paid 10", "poor paid 10", "rich as source",
            "payer as source", "world as place",
            "poor paid 3", "rich paid 3", "payer paid 3", "poor as source", "world as place",
            "rich paid 20", "payer paid 20", "poor paid 20", "rich as source", "payer as source", "world as place");

        // Who pays itself is told once as the one it happened to.
        _told.Clear();
        _world.Request(_pay, new Payment(poor, poor, 0));
        _world.StepPaused();
        AssertTold("poor paid 0", "poor as source", "world as place");
        Assert.AreEqual(73, _world.View.Get(rich, _gold));
        Assert.AreEqual(27, _world.View.Get(poor, _gold));
    }

    [TestMethod]
    public void RequestIsAnsweredAfterItsRuleHasEnded()
    {
        EntityId payee = Actor(0);
        EntityId payer = Actor(10);
        _world.Attach(payer, new ScriptParameters("last", (rule, what) =>
        {
            if (what == "attached")
            {
                EntityId owner = rule.Owner;
                rule.Remove(owner);
                rule.Request(_pay, new Payment(payee, payee, 0)).Then((r, _) => _told.Add($"then {r.Exists(r.Id)}"));
                rule.Request(_pay, new Payment(owner, payee, 5)).IfRefused((r, why) => _told.Add(why.Reason));
                rule.Request(_pay, new Payment(payee, owner, 5)).MayBeRefused();
            }
        }));
        _world.StepPaused();

        AssertTold("last attached", "last ended", "then False", "gone");
        Assert.IsEmpty(_log.Lines);
        _world.Request(_pay, new Payment(payee, payer, 5));
        _world.StepPaused();
        Assert.AreEqual("'pay', asked for by the game, was refused: gone", Assert.ContainsSingle(_log.Lines));
    }

    [TestMethod]
    public void HandlerGetsTheStateThatItsRequestKept()
    {
        EntityId payee = Actor(0);
        EntityId payer = Actor(10);
        List<string> heard = [];
        _world.Attach(payer, new ScriptParameters("kept", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.Request(_pay, new Payment(rule.Owner, payee, 3)).Then((heard, "first"), static (_, paid, state) => state.heard.Add($"{state.Item2} {paid.Amount}"));
                rule.Request(_pay, new Payment(rule.Owner, payee, 4)).Then((heard, "second"), static (_, paid, state) => state.heard.Add($"{state.Item2} {paid.Amount}"));
                rule.Request(_pay, new Payment(rule.Owner, payee, 50)).IfRefused((heard, "poor"), static (_, why, state) => state.heard.Add($"{state.Item2} {why.Reason}"));
            }
        }));
        _world.StepPaused();
        _world.Attach(payer, new ScriptParameters("again", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.Request(_pay, new Payment(rule.Owner, payee, 3)).Then((heard, "third"), static (_, paid, state) => state.heard.Add($"{state.Item2} {paid.Amount}"));
            }
        }));
        _world.StepPaused();

        Assert.AreEqual("first 3, second 4, poor too poor, third 3", string.Join(", ", heard));
    }

    [TestMethod]
    public void AnswerToAnEndedRuleCannotStartWhatItWouldHearFrom()
    {
        EntityId other = Actor(0);
        Actor(0, new ScriptParameters("last", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.Remove(rule.Owner);
                rule.Request(_pay, new Payment(other, other, 0)).Then((r, _) =>
                    r.Attach(other, new ScriptParameters("by itself"), Lasts.ByItself));
                rule.Request(_pay, new Payment(other, other, 0)).Then((r, _) =>
                    r.Attach(other, new ScriptParameters("bound"), Lasts.WithRule));
            }
        }));
        _world.StepPaused();

        AssertTold("last attached", "last ended", "by itself attached", "by itself paid 0", "by itself as source");
        Assert.Contains("has ended", Assert.ContainsSingle(_world.Errors).Exception.Message);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [DoNotParallelize]
    public void NothingIsKeptOfWhatHasGone()
    {
        EntityId bank = Actor(0);
        List<WeakReference> gone = [];
        Churn(bank, 1_000, gone);
        _world.StepPaused();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.AreEqual(2_000, gone.Count);
        Assert.AreEqual(0, gone.Count(reference => reference.IsAlive));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Churn(EntityId bank, int rounds, List<WeakReference> gone)
    {
        for (int round = 0; round < rounds; round++)
        {
            TollParameters toll = new(bank);
            ScriptParameters failing = new("failing", (rule, _) =>
            {
                rule.Request(_pay, new Payment(bank, bank, 0));
                throw new InvalidOperationException();
            });
            gone.Add(new WeakReference(toll));
            gone.Add(new WeakReference(failing));
            EntityId actor = Actor(0, toll, failing);
            _world.StepPaused();
            _world.Remove(actor);
            _world.StepPaused();
            _told.Clear();
            _log.Lines.Clear();
        }
    }

    [TestMethod]
    public void RuleThatAskedToEndHearsNothingMoreButItsAnswers()
    {
        EntityId payee = Actor(0);
        Actor(10, new ScriptParameters("once", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.End();
                rule.Request(_pay, new Payment(rule.Owner, payee, 5)).Then((r, _) => _told.Add($"then {r.Exists(r.Id)}"));
            }
        }));
        _world.StepPaused();

        AssertTold("once attached", "then True", "once ended");
    }

    [TestMethod]
    public void EndlessChainIsStoppedAndNothingElse()
    {
        EntityId doomed = Actor(0, new ScriptParameters("doomed"));
        ScriptParameters endless = null!;
        endless = new ScriptParameters("endless", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.Attach(rule.Owner, endless, Lasts.ByItself);
                rule.End();
            }
        });
        _world.StepPaused();
        _told.Clear();

        _world.Attach(_world.Entity, endless);
        _world.Request(_pay, new Payment(doomed, doomed, 0));
        _world.Remove(doomed);
        _world.StepPaused();

        Assert.HasCount(33, _told.Where(line => line == "endless attached"));
        Assert.HasCount(33, _told.Where(line => line == "endless ended"));
        Assert.AreSequenceEqual(["doomed paid 0", "doomed as source", "doomed ended"], _told[^3..]);
        Assert.AreEqual(
            "More than 32 requests led to each other, by the game, 'script'.",
            Assert.ContainsSingle(_world.Errors).Exception.Message);
        Assert.Contains("'script': More than 32 requests led to each other", Assert.ContainsSingle(_log.Lines));

        _told.Clear();
        Actor(0, new ScriptParameters("next"));
        _world.StepPaused();
        AssertTold("next attached");
    }

    [TestMethod]
    public void TooManyRequestsInOneStepAreStopped()
    {
        EntityId bank = Actor(100);
        Actor(0, new TollParameters(bank));
        _world.StepPaused();
        _world.MostRequestsPerStep = 3;
        for (int i = 0; i < 5; i++)
        {
            Actor(0, new ScriptParameters("one"));
        }
        _world.Step();

        AssertTold("one attached", "one attached", "one attached");
        Assert.HasCount(1, _world.Errors);
        Assert.AreEqual(100, _world.View.Get(bank, _gold));
        _world.Step();
        Assert.AreEqual(99, _world.View.Get(bank, _gold));
    }

    [TestMethod]
    public void StateThatWasAskedToChangeCannotBeReadInTheSameCall()
    {
        EntityId payee = Actor(0);
        Actor(10, new ScriptParameters("hasty", (rule, what) =>
        {
            if (what == "attached")
            {
                int before = rule.World.Get(rule.Owner, _gold);
                rule.Request(_pay, new Payment(rule.Owner, payee, 5)).Then((r, _) =>
                    _told.Add($"{before} {r.World.Get(r.Owner, _gold)}"));
            }
            else if (what == "paid 5")
            {
                rule.Request(_pay, new Payment(rule.Owner, payee, 1));
                rule.World.Get(rule.Owner, _gold);
            }
        }));
        _world.StepPaused();

        AssertTold("hasty attached", "10 5", "hasty paid 5", "hasty as source");
        Assert.Contains("'gold'", Assert.ContainsSingle(_world.Errors).Exception.Message);
        Assert.AreEqual(5, _world.View.Get(payee, _gold));
    }

    [TestMethod]
    [DataRow((int)Fault.ChangesWhatItDidNotDeclare, "has not declared it")]
    [DataRow((int)Fault.TellsNobody, "no event")]
    public void OperationThatBreaksItsWordStopsTheStep(int fault, string message)
    {
        _world.Request(_pay, new Payment(Actor(10), Actor(0), fault));

        Assert.Contains(message, Assert.ThrowsExactly<InvalidOperationException>(_world.StepPaused).Message);
        Assert.ThrowsExactly<InvalidOperationException>(_world.StepPaused);
    }

    [TestMethod]
    [DataRow(-(int)Fault.FailsInCheck)]
    [DataRow(-(int)Fault.FailsInResolve)]
    public void OperationThatFailsBeforeItChangesAnythingIsRefused(int fault)
    {
        EntityId payee = Actor(0);
        Actor(10, new ScriptParameters("payer", (rule, what) =>
        {
            if (what == "attached")
            {
                rule.Request(_pay, new Payment(rule.Owner, payee, fault)).IfRefused((_, why) => _told.Add(why.Reason));
                rule.Request(_pay, new Payment(rule.Owner, payee, 5));
            }
        }));
        _world.StepPaused();

        AssertTold("payer attached", "failed", "payer paid 5", "payer as source");
        Assert.AreEqual("pay", Assert.ContainsSingle(_world.Errors).Name);

        _world.ThrowsOnRuleError = true;
        _world.Request(_pay, new Payment(payee, payee, fault));
        Assert.ThrowsExactly<FormatException>(_world.StepPaused);
    }

    [TestMethod]
    public void GameCanAskWhetherAnOperationWouldBeRefused()
    {
        EntityId payer = Actor(10);
        EntityId payee = Actor(0);
        Assert.AreEqual(Refusal.Gone, _world.Check(_pay, new Payment(payer, payee, 5)));
        _world.StepPaused();

        Assert.IsNull(_world.Check(_pay, new Payment(payer, payee, 5)));
        Assert.AreEqual("too poor", _world.Check(_pay, new Payment(payer, payee, 50))?.Reason);
        Assert.AreEqual(10, _world.View.Get(payer, _gold));
    }

    [TestMethod]
    [DataRow(2, 9, "1 9 3 2")]
    [DataRow(2, null, "1 3 2")]
    [DataRow(7, 9, "1 2 3 2")]
    [DataRow(7, null, "1 2 3 2")]
    public void OneValueOfAListChangesInItsPlace(int old, int? now, string expected)
    {
        RuleSchemaBuilder rules = new();
        ListKind<int> numbers = rules.States.AddList("numbers", 1, WildForms.Default.Int32);
        ChangeNumber change = new(numbers, declares: true);
        ChangeNumber undeclared = new(numbers, declares: false);
        rules.AddOperation("change", change);
        rules.AddOperation("undeclared", undeclared);
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId who = world.Create(new NewEntity { States = [new ListKind<int>.Values(numbers, [1, 2, 3, 2])] });

        world.Request(change, new NumberChange(who, old, now));
        world.StepPaused();
        List<int> found = [];
        world.View.GetList(who, numbers, found);
        Assert.AreEqual(expected, string.Join(' ', found));

        world.Request(undeclared, new NumberChange(who, old, now));
        Assert.Contains("has not declared it", Assert.ThrowsExactly<InvalidOperationException>(world.StepPaused).Message);
    }

    [TestMethod]
    public void WhatIsHeldGoesWithItsHolder()
    {
        EntityId chest = _world.Create(new NewEntity { Rules = [new ScriptParameters("chest")] });
        EntityId bag = _world.Create(new NewEntity { States = [_holder.WithTarget(chest)], Rules = [new ScriptParameters("bag")] });
        EntityId coin = _world.Create(new NewEntity { States = [_holder.WithTarget(bag)], Rules = [new ScriptParameters("coin")] });
        _world.StepPaused();
        _told.Clear();

        _world.Remove(chest);
        EntityId late = _world.Create(new NewEntity { States = [_holder.WithTarget(bag)] });
        _world.StepPaused();

        AssertTold("chest ended", "bag ended", "coin ended");
        Assert.IsFalse(_world.Exists(bag) || _world.Exists(coin) || _world.Exists(late));
        _world.StepPaused();
        Assert.IsFalse(_world.Store.Exists(coin));
    }

    [TestMethod]
    [DoNotParallelize]
    public void SteadyOperationsAllocateNothing()
    {
        EntityId bank = Actor(int.MaxValue / 2);
        for (int i = 0; i < 100; i++)
        {
            Actor(0, new TollParameters(bank));
        }
        for (int step = 0; step < 50; step++)
        {
            _world.Step();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 50; step++)
        {
            _world.Step();
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual((int.MaxValue / 2) - 10_000, _world.View.Get(bank, _gold));
    }
}
