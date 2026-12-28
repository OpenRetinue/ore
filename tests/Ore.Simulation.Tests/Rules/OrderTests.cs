// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed partial class OrderTests
{
    private enum JobTimer
    {
        Fail,
        Done,
    }

    private sealed record Act(string Name) : RuleParameters
    {
        public float For { get; init; } = 1;

        // Whose arrival does not end it, separated by spaces.
        public string GoesOnFor { get; init; } = "";

        public bool TakesBody { get; init; }

        public EntityId? Target { get; init; }

        // Which condition it puts on its owner.
        public string? Holds { get; init; }

        public string? StoppedBy { get; init; }

        // What it attaches when it begins.
        public Job? Gives { get; init; }

        public Lasts Lasts { get; init; }
    }

    private sealed record Job(string Name) : RuleParameters
    {
        // What it does when it begins.
        public Act[] Acts { get; init; } = [];

        // Whether it does the first again when one has ended, and not just once.
        public bool Repeats { get; init; }

        // Whether it ends when one is finished.
        public bool IsForOne { get; init; }

        public float For { get; init; } = float.PositiveInfinity;

        public float FailsAfter { get; init; }

        public float DoneAfter { get; init; }

        public double? Place { get; init; }

        public bool Replaces { get; init; }

        // Which one alone it replaces.
        public string? Ousts { get; init; }

        // What it attaches to its owner when it begins.
        public Job[] Gives { get; init; } = [];

        public Lasts Lasts { get; init; }

        // What it attaches to its owner once it hears that one has ended.
        public Job? Follows { get; init; }

        public Job? Makes { get; init; }

        // What it asks for in place of the whole line when it fails, or when the body is free.
        public Job? Then { get; init; }

        // What it asks for once it has ended.
        public Job? Last { get; init; }

        // What it lets go of once it has ended.
        public string? LetsGoOf { get; init; }

        public bool IsOrder { get; init; }

        public bool IsFirm { get; init; }

        public bool IsRenewed { get; init; }

        public bool TakesBody { get; init; }

        public bool IsForTheDead { get; init; }

        public bool IsKept { get; init; }

        public string? Holds { get; init; }

        // Whom it holds in place of its owner.
        public EntityId? On { get; init; }

        // Whom it is given to in place of the owner of whatever gives it.
        public EntityId? To { get; init; }

        public bool Sleeps { get; init; }

        public string? StoppedBy { get; init; }

        // Whose orders it refuses for its owner, or "*" for all.
        public string? Refuses { get; init; }

        // What comes from which ability it refuses for its owner.
        public string? RefusesAbility { get; init; }

        public EntityId? Target { get; init; }
    }

    // How often it has begun or gone on.
    private readonly record struct Turns(int Count);

    [JsonSerializable(typeof(Turns))]
    private sealed partial class OrderForms : JsonSerializerContext;

    private sealed class JobRule(OrderTests test) : Rule<Job, Turns>, IReactTo<Attached>, IReactTo<FellAsleep>, IReactTo<Awoke>,
        IReactTo<Renewed>, IReactTo<Ended>, IReactTo<StartedRuleEnded>, IReactTo<StartedRuleDone>, IReactToTimer<JobTimer>, IReactToWatched<ClaimReleased>, IRefuse<Attach>
    {
        private readonly OrderTests _test = test;

        protected internal override float GetDuration(Job parameters) => parameters.For;

        protected internal override Lifetime? GetLifetime(Job parameters) => parameters.IsForTheDead || parameters.IsKept ? Lifetime.UntilRemoved : null;

        protected internal override SleepReasons GetStaysAwakeWhile(Job parameters) =>
            parameters.IsForTheDead ? SleepReasons.OwnerDead : SleepReasons.None;

        protected internal override bool SleepsWhileHeld(Job parameters) => parameters.Sleeps;

        protected internal override IEnumerable<Claim> GetClaims(Job parameters, EntityId owner) =>
            parameters.TakesBody ? [_test._body.On(owner)]
            : parameters.Holds is { } name ? [_test._holds[name].On(parameters.On ?? owner)]
            : [];

        protected internal override IEnumerable<ClaimKind> GetStoppedBy(Job parameters) =>
            parameters.StoppedBy is { } name ? [_test._holds[name]] : [];

        protected internal override Refusal? Check(Job parameters, EntityId owner, WorldView world) =>
            parameters.Target is { } target && !world.Exists(target) ? new Refusal("the target is gone") : null;

        protected internal override StackId? GetStack(Job parameters) =>
            parameters.IsOrder ? Orders : parameters.Place is null ? null : new StackId("stack");

        protected internal override double? GetStrength(Job parameters) => parameters.Place;

        protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Job> arriving) =>
            ((Job)present.Parameters).IsFirm ? StackAnswer.KeepPresent(new Refusal("cannot be interrupted"))
            : arriving.Parameters.IsRenewed ? StackAnswer.Renew(float.PositiveInfinity)
            : arriving.Parameters.Replaces || arriving.Parameters.Ousts == ((Job)present.Parameters).Name ? StackAnswer.Replace
            : StackAnswer.KeepBoth;

        public Refusal? Refuse(RuleAnswer rule, in Attach request, Role role) =>
            (Parameters(rule).Refuses is { } name && (name == "*" || name == ((Job)request.Parameters).Name))
            || (Parameters(rule).RefusesAbility is { } ability && ability == request.Ability.Value) ? new Refusal("forbidden") : null;

        public void React(RuleContext rule, in Attached happened)
        {
            Tell(rule, "began");
            SetState(rule, new Turns(1));
            foreach (Job job in Parameters(rule).Gives)
            {
                Placing placing = job.IsOrder ? Placing.AtEnd : default;
                rule.Attach(new Attach(job.To ?? rule.Owner, job) { Lasts = Parameters(rule).Lasts, Placing = placing }, out EntityId use);
                _test._names[use] = job.Name;
            }
            foreach (Act act in Parameters(rule).Acts)
            {
                Do(rule, act);
            }
            if (Parameters(rule).Makes is { } made)
            {
                _test._names[default] = made.Name;
                rule.Create(new NewEntity { Rules = [made] }, Lasts.ByItself);
            }
            if (Parameters(rule).FailsAfter > 0)
            {
                rule.StartTimer(JobTimer.Fail, Parameters(rule).FailsAfter);
            }
            if (Parameters(rule).DoneAfter > 0)
            {
                rule.StartTimer(JobTimer.Done, Parameters(rule).DoneAfter);
            }
        }

        public void React(RuleContext rule, in StartedRuleDone happened) => Tell(rule, $"heard: {_test.NameOf(happened.Rule)} done");

        public void React(RuleContext rule, in FellAsleep happened) => Tell(rule, $"asleep {happened.Reasons}");

        public void React(RuleContext rule, in Awoke happened)
        {
            Tell(rule, "awake");
            SetState(rule, new Turns(State(rule).Count + 1));
        }

        public void React(RuleContext rule, in Renewed happened) => Tell(rule, "renewed");

        public void React(RuleContext rule, in Ended happened)
        {
            Tell(rule, $"{happened.Reason}{Because(happened.Why)}");
            if (Parameters(rule).Last is { } last)
            {
                rule.Attach(rule.Owner, last, Lasts.ByItself);
            }
            List<EntityId> rules = [];
            rule.World.FindRules(rule.Owner, rules);
            string? letsGoOf = Parameters(rule).LetsGoOf;
            foreach (EntityId one in rules.Where(one => letsGoOf is not null && _test.NameOf(one) == letsGoOf))
            {
                rule.LetGo(one);
                rule.LetGo(one);
            }
        }

        public void React(RuleContext rule, in StartedRuleEnded happened)
        {
            _test._why = happened.Why;
            string unbegun = happened.HadBegun ? "" : " unbegun";
            Tell(rule, $"heard: {_test.NameOf(happened.Rule)}{unbegun} {happened.Reason}{Because(happened.Why)}");
            if (Parameters(rule).Follows is { } next)
            {
                rule.Attach(rule.Owner, next, Lasts.ByItself);
            }
            if (Parameters(rule).IsForOne && happened.Reason == EndReason.Finished)
            {
                rule.End();
            }
            else if (Parameters(rule).Repeats)
            {
                Do(rule, Parameters(rule).Acts[0]);
            }
        }

        // Somebody else may hold the body still.
        public void ReactToWatched(RuleContext rule, EntityId watched, in ClaimReleased happened)
        {
            rule.StopWatching(watched);
            if (Parameters(rule).Then is { } next)
            {
                rule.Attach(rule.Owner, next, Lasts.ByItself);
                return;
            }
            Do(rule, Parameters(rule).Acts[0]);
        }

        private void Do(RuleContext rule, Act act)
        {
            rule.Attach(new Attach(rule.Owner, act), out EntityId use).IfRefused(static (rule, refusal) =>
            {
                if (refusal.Claim is not null)
                {
                    rule.Watch(rule.Owner);
                }
            });
            _test._names[use] = act.Name;
        }

        public void ReactToTimer(RuleContext rule, JobTimer timer, int times)
        {
            if (timer == JobTimer.Done)
            {
                rule.TellDone();
                return;
            }
            if (Parameters(rule).Then is { } next)
            {
                rule.Attach(next.To ?? rule.Owner, next, Lasts.ByItself);
            }
            rule.Fail(new Refusal("no way"));
            rule.End();
        }

        private static string Because(Refusal? why)
        {
            if (why?.Reason is { } reason && reason.Contains("its owner", StringComparison.Ordinal))
            {
                Assert.Contains($"'{why.Condition}'", reason);
            }
            return why is null ? "" : $" since {why.Reason}";
        }

        private void Tell(RuleContext rule, string what) => _test._told.Add($"{rule.Tick} {Parameters(rule).Name} {what}");
    }

    private sealed class LifeValue : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class ActRule(OrderTests test) : Rule<Act>, IAction, IReactTo<Attached>, IReactTo<Ended>
    {
        private readonly OrderTests _test = test;

        protected internal override float GetDuration(Act parameters) => parameters.For;

        protected internal override StackId? GetStack(Act parameters) => new StackId("acts") { IsLine = true };

        protected internal override IEnumerable<Claim> GetClaims(Act parameters, EntityId owner) =>
            parameters.TakesBody ? [_test._body.On(owner)]
            : parameters.Holds is { } name ? [_test._holds[name].On(owner)]
            : [];

        protected internal override IEnumerable<ClaimKind> GetStoppedBy(Act parameters) =>
            parameters.StoppedBy is { } name ? [_test._holds[name]] : [];

        protected internal override Refusal? Check(Act parameters, EntityId owner, WorldView world) =>
            parameters.Target is { } target && !world.Exists(target) ? new Refusal("the target is gone") : null;

        public bool EndsFor(PresentRule action, in Attach order) =>
            !((Act)action.Parameters).GoesOnFor.Split(' ').Contains(((Job)order.Parameters).Name);

        public void React(RuleContext rule, in Attached happened)
        {
            Tell(rule, "began");
            if (Parameters(rule).Gives is { } job)
            {
                rule.Attach(job.To ?? rule.Owner, job, Parameters(rule).Lasts);
            }
        }

        public void React(RuleContext rule, in Ended happened) => Tell(rule, $"{happened.Reason}");

        private void Tell(RuleContext rule, string what) => _test._told.Add($"{rule.Tick} {Parameters(rule).Name} {what}");
    }

    private static readonly StackId Orders = new("orders") { IsLine = true };

    private readonly List<string> _told = [];

    // Why the last one ended that somebody has heard of.
    private Refusal? _why;

    // What somebody attached, since it cannot be read any more when that is told later.
    private readonly Dictionary<EntityId, string> _names = [];
    private readonly ConditionKind _body;
    private readonly Dictionary<string, ConditionKind> _holds = [];
    private readonly Life _life;
    private readonly RuleSchema _schema;
    private World _world;

    public OrderTests()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("job", 1, new JobRule(this), OrderForms.Default.Turns);
        rules.AddRule("act", 1, new ActRule(this));
        _body = rules.AddClaim("body", new ClaimOptions { IsExclusive = true });
        AddHold("stunned", new ClaimOptions { MayPass = static (in Attach order, WorldView _) => order.Parameters is Job { Name: "rise" } });
        AddHold("frozen", new ClaimOptions { Orders = OrdersWhileHeld.Ended, NewOrders = NewOrdersWhileHeld.TakenForLater });
        AddHold("in a scene", new ClaimOptions { Orders = OrdersWhileHeld.GoingOn });
        AddHold("rooted", new ClaimOptions { NewOrders = NewOrdersWhileHeld.Taken });
        _holds.Add("silenced", rules.AddClaim("silenced"));
        _life = rules.AddLife(new LifeValue());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1);

        void AddHold(string name, ClaimOptions options) =>
            _holds.Add(name, rules.AddClaim(name, options with { HoldsTarget = true }));
    }

    private EntityId Create()
    {
        EntityId entity = _world.Create(new NewEntity { States = [_life.WithFull()] });
        Pause();
        return entity;
    }

    private EntityId Attach(EntityId owner, Job job)
    {
        EntityId use = _world.Attach(owner, job);
        Pause();
        return use;
    }

    private EntityId Order(EntityId actor, Job job, Placing placing = Placing.Replace)
    {
        EntityId use = _world.Attach(new Attach(actor, job with { IsOrder = true }) { Placing = placing });
        Pause();
        return use;
    }

    private string LineOf(EntityId actor)
    {
        List<EntityId> line = [];
        _world.View.FindStack(actor, Orders, line);
        return string.Join(", ", line.Select(use => ((Job)_world.View.GetParameters(use)).Name));
    }

    // A rule of an entity that another one created is not in the list.
    private string NameOf(EntityId use) => _names.GetValueOrDefault(use, _names.GetValueOrDefault(default, "?"));

    private void Pause()
    {
        _world.StepPaused();
        Assert.IsEmpty(_world.Errors);
    }

    // Saves and loads between any two steps.
    private void Step(int ticks)
    {
        for (int tick = 0; tick < ticks; tick++)
        {
            SaveAndLoad();
            _world.Step();
            Assert.IsEmpty(_world.Errors);
        }
    }

    private void SaveAndLoad()
    {
        StateSnapshot save = _world.CreateSnapshot();
        _world.CopyTo(save);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            save.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    [TestMethod]
    public void ARuleIsKnownByTheNameItWasRegisteredWith()
    {
        EntityId job = Attach(Create(), new Job("boss"));

        Assert.AreEqual("job", _world.View.GetRuleName(job));
    }

    [TestMethod]
    public void WhoeverAttachedARuleIsToldHowItEnded()
    {
        Attach(Create(), new Job("boss")
        {
            Gives = [new Job("walk") { For = 0.2f }, new Job("swing") { FailsAfter = 0.3f }],
            Makes = new Job("arrow") { For = 0.4f },
        });
        _told.Clear();
        Step(5);
        AssertTold(
            "2 walk Finished", "2 boss heard: walk Finished",
            "3 swing Failed since no way", "3 boss heard: swing Failed since no way",
            "4 arrow Finished", "4 boss heard: arrow Finished");
    }

    [TestMethod]
    public void WhoeverHearsOfAnEndFindsFreeWhatEndedWithIt()
    {
        Job talk = new("talk") { For = 0.2f, Lasts = Lasts.WithRule, Gives = [new Job("held") { TakesBody = true }], Last = new Job("last") { For = 0.1f } };
        Attach(Create(), new Job("boss") { Gives = [talk], Follows = new Job("next") { TakesBody = true } });
        _told.Clear();
        Step(2);
        AssertTold("2 talk Finished", "2 boss heard: talk Finished", "2 last began", "2 held Cancelled", "2 next began");

        EntityId actor = Create();
        Job order = new("order") { IsOrder = true, Acts = [new Act("swing") { TakesBody = true }] };
        Attach(actor, new Job("boss") { Gives = [order], Follows = new Job("next") { TakesBody = true } });
        _told.Clear();
        List<EntityId> line = [];
        _world.View.FindStack(actor, Orders, line);
        _world.End(Assert.ContainsSingle(line));
        Pause();
        AssertTold("2 order Cancelled", "2 boss heard: order Cancelled", "2 swing Cancelled", "2 next began");
    }

    [TestMethod]
    public void EndOfARuleThatNeverHadItsTurnIsToldToWhoeverAttachedIt()
    {
        EntityId actor = Create();
        Attach(actor, new Job("boss") { Gives = [new Job("first") { Place = 2 }, new Job("second") { Place = 1 }] });
        _told.Clear();
        Step(1);
        Attach(actor, new Job("third") { Place = 3, Replaces = true });
        AssertTold(
            "1 first Replaced", "1 boss heard: first Replaced", "1 boss heard: second unbegun Replaced", "1 third began");
    }

    [TestMethod]
    public void WhoeverSleepsIsToldLaterAndWhoeverHasEndedIsNot()
    {
        EntityId actor = Create();
        Attach(actor, new Job("waits") { Place = 1, Gives = [new Job("walk") { For = 0.3f }] });
        Attach(actor, new Job("ends") { For = 0.1f, Lasts = Lasts.WithRule, Gives = [new Job("swing")] });
        EntityId present = Attach(actor, new Job("present") { Place = 2 });
        _told.Clear();
        Step(4);
        AssertTold("1 ends Finished", "1 swing Cancelled", "3 walk Finished");
        _world.End(present);
        Pause();
        AssertTold("4 present Cancelled", "4 waits heard: walk Finished", "4 waits awake");
    }

    [TestMethod]
    public void WhoeverHearsThatOneIsDoneHearsNoEndOfItAndDoesNotTakeItAlong()
    {
        EntityId actor = Create();
        Job pose = new("pose") { DoneAfter = 0.2f, For = 0.6f };
        Attach(actor, new Job("brief") { For = 0.4f, Lasts = Lasts.WithRule, Gives = [pose] });
        Attach(actor, new Job("waits") { Place = 1, Gives = [pose] });
        EntityId present = Attach(actor, new Job("present") { Place = 2 });
        _told.Clear();
        Step(4);
        AssertTold("2 brief heard: pose done", "4 brief Finished");
        _world.End(present);
        Pause();
        AssertTold("4 present Cancelled", "4 waits heard: pose done", "4 waits awake");
        Step(3);
        AssertTold("6 pose Finished", "6 pose Finished");
    }

    [TestMethod]
    public void WhatARuleLetsGoOfAsItEndsGoesOnAndOnlyWhoeverAttachedItCanLetGo()
    {
        EntityId actor = Create();
        Attach(actor, new Job("brief") { For = 0.2f, Lasts = Lasts.WithRule, LetsGoOf = "swing", Gives = [new Job("swing") { For = 0.6f }, new Job("walk")] });
        Attach(actor, new Job("other") { For = 0.1f, LetsGoOf = "walk" });
        EntityId order = Attach(actor, new Job("order") { IsOrder = true, LetsGoOf = "jab", Acts = [new Act("jab") { For = 0.4f }] });
        _told.Clear();
        _world.End(order);
        Pause();
        Step(2);
        AssertTold("0 order Cancelled", "1 other Finished", "2 brief Finished", "2 walk Cancelled");
        Step(4);
        AssertTold("4 jab Finished", "6 swing Finished");
    }

    [TestMethod]
    public void WhoeverSleepsOnlyWhileSomethingLandsIsToldAllTheSame()
    {
        EntityId actor = Create();
        EntityId boss = Attach(actor, new Job("boss") { Place = 2, Gives = [new Job("helper") { Place = 1 }] });
        List<EntityId> stack = [];
        _world.View.FindStack(actor, new StackId("stack"), stack);
        EntityId helper = stack.Single(use => use != boss);
        _told.Clear();
        // It ends at once with the one that it replaces.
        _world.Attach(new Attach(actor, new Job("brief") { Place = 3, Ousts = "helper" }) { BoundTo = [helper] });
        Pause();
        AssertTold("0 brief BondEnded", "0 boss heard: helper unbegun Replaced");
        Assert.IsTrue(_world.View.IsAwake(boss));
    }

    [TestMethod]
    public void OrderInFrontPutsThePresentOneAside()
    {
        EntityId actor = Create();
        EntityId attack = Order(actor, new Job("attack"));
        Order(actor, new Job("wait"), Placing.AtEnd);
        Step(1);
        Order(actor, new Job("walk") { For = 0.3f }, Placing.InFront);
        Assert.AreEqual("walk, attack, wait", LineOf(actor));
        Assert.IsTrue(_world.View.TryGetState(attack, out Turns turns));
        Assert.AreEqual(1, turns.Count);
        Step(4);
        Assert.AreEqual("attack, wait", LineOf(actor));
        _world.End(attack);
        Pause();
        AssertTold(
            "0 attack began", "1 walk began", "1 attack asleep NotStrongest",
            "4 walk Finished", "4 attack awake", "5 attack Cancelled", "5 wait began");
    }

    [TestMethod]
    public void OrderReplacesAllFromTheFirstToTheLast()
    {
        EntityId actor = Create();
        Order(actor, new Job("guard"));
        Order(actor, new Job("wait"), Placing.AtEnd);
        Order(actor, new Job("fight"), Placing.InFront);
        _told.Clear();
        Step(1);
        Order(actor, new Job("walk"));
        Assert.AreEqual("walk", LineOf(actor));
        AssertTold("1 fight Replaced", "1 guard Replaced", "1 walk began");
    }

    [TestMethod]
    public void PresentOrderIsAskedByWhatWouldInterruptIt()
    {
        EntityId actor = Create();
        Order(actor, new Job("drink") { IsFirm = true });
        Order(actor, new Job("wait"), Placing.AtEnd);
        Order(actor, new Job("walk"));
        Order(actor, new Job("walk"), Placing.InFront);
        Assert.AreEqual("drink, wait", LineOf(actor));
        Attach walk = new(actor, new Job("walk") { IsOrder = true });
        Assert.AreEqual("cannot be interrupted", _world.Check(walk)?.Reason);
        Assert.IsNull(_world.Check(walk with { Placing = Placing.AtEnd }));
    }

    [TestMethod]
    [DataRow(Placing.Replace, "walk")]
    [DataRow(Placing.InFront, "walk, wait")]
    public void RenewedOrderStaysInFront(Placing placing, string line)
    {
        EntityId actor = Create();
        Order(actor, new Job("walk"));
        Order(actor, new Job("wait"), Placing.AtEnd);
        Step(1);
        Order(actor, new Job("again") { IsRenewed = true }, placing);
        Step(1);
        Assert.AreEqual(line, LineOf(actor));
        AssertTold("0 walk began", "1 walk renewed");
    }

    [TestMethod]
    public void OrderThatEndsDoesNotStandInTheWayOfTheNext()
    {
        EntityId actor = Create();
        Order(actor, new Job("drink") { IsFirm = true, FailsAfter = 0.2f, Then = new Job("walk") { IsOrder = true } });
        Order(actor, new Job("wait"), Placing.AtEnd);
        _told.Clear();
        Step(3);
        Assert.AreEqual("walk", LineOf(actor));
        AssertTold("2 walk began", "2 drink Failed since no way");
    }

    [TestMethod]
    public void OrderIsCheckedAgainWhenItsTurnComes()
    {
        (EntityId actor, EntityId target) = (Create(), Create());
        Job fight = new("fight") { IsOrder = true, Target = target };
        Attach(actor, new Job("boss")
        {
            Gives = [new Job("walk") { IsOrder = true, For = 0.2f }, fight, new Job("jump") { IsOrder = true, TakesBody = true },
                new Job("cast") { IsOrder = true }, new Job("wait") { IsOrder = true, Refuses = "*" }],
        });
        Attach(actor, new Job("flung") { TakesBody = true, Refuses = "cast" });
        _world.Remove(target);
        Pause();
        _told.Clear();
        Step(2);
        Assert.AreEqual("the target is gone", _world.Check(new Attach(actor, fight))?.Reason);
        AssertTold(
            "2 walk Finished", "2 boss heard: walk Finished", "2 boss heard: fight unbegun Failed since the target is gone",
            "2 boss heard: jump unbegun Failed since the claim 'body' cannot be had any more",
            "2 boss heard: cast unbegun Failed since forbidden", "2 wait began");
    }

    [TestMethod]
    public void AnOrderIsCheckedForItsAbilityWhenItsTurnComes()
    {
        EntityId actor = Create();
        EntityId walk = Order(actor, new Job("walk"));
        _world.Attach(new Attach(actor, new Job("cast") { IsOrder = true }) { Placing = Placing.AtEnd, Ability = new("fire") });
        Attach(actor, new Job("silence") { RefusesAbility = "fire" });
        _told.Clear();

        _world.End(walk);
        Pause();

        Assert.AreEqual("", LineOf(actor));
        AssertTold("0 walk Cancelled");
    }

    [TestMethod]
    public void WhoeverSleptHearsTheSameKindOfReasonAsOneAwake()
    {
        (EntityId actor, EntityId other) = (Create(), Create());
        Attach(actor, new Job("boss") { Sleeps = true, Gives = [new Job("walk") { To = other }] });
        EntityId stun = Attach(actor, new Job("stun") { Holds = "stunned" });
        List<EntityId> walk = [];
        _world.View.FindRules(other, walk);
        _world.End(Assert.ContainsSingle(walk), EndReason.Failed, Refusal.Gone);
        Pause();
        Assert.IsNull(_why);

        _world.End(stun);
        Pause();

        Assert.AreEqual(Refusal.Gone.Kind, _why?.Kind);
    }

    [TestMethod]
    public void OnlyAnOrderForTheDeadIsTakenByTheDead()
    {
        EntityId actor = Create();
        Order(actor, new Job("patrol") { IsKept = true });
        _world.Request(_life.Kill, new Kill(actor));
        Pause();
        _told.Clear();
        Order(actor, new Job("walk") { IsKept = true }, Placing.AtEnd);
        Job rise = new("rise") { IsOrder = true, IsForTheDead = true, IsFirm = true };
        Order(actor, rise, Placing.AtEnd);
        AssertTold("0 rise began");
        Assert.AreEqual("patrol, rise", LineOf(actor));
        Assert.AreEqual("cannot be interrupted", _world.Check(new Attach(actor, rise))?.Reason);
    }

    [TestMethod]
    public void RuleIsReadWhileItSleepsToo()
    {
        EntityId actor = Create();
        EntityId boss = Attach(actor, new Job("boss") { Gives = [new Job("first") { IsOrder = true }, new Job("second") { IsOrder = true }] });
        List<EntityId> line = [];
        _world.View.FindStack(actor, Orders, line);
        Assert.HasCount(2, line);
        Assert.AreEqual(boss, _world.View.GetAttachedBy(line[1]));
        Assert.AreEqual(default, _world.View.GetAttachedBy(boss));
        Assert.IsFalse(_world.View.IsAwake(line[1]));
        List<EntityId> all = [];
        _world.View.FindRules(actor, all);
        Assert.AreSequenceEqual([boss, .. line], all);
        Assert.IsFalse(_world.View.TryGetState(line[1], out int _));
    }

    [TestMethod]
    public void OrdersOfSomethingNewFollowEachOther()
    {
        EntityId actor = _world.Create(new NewEntity { Rules = [new Job("first") { IsOrder = true }, new Job("second") { IsOrder = true }] });
        Pause();
        Assert.AreEqual("first, second", LineOf(actor));
        AssertTold("0 first began");
    }

    [TestMethod]
    public void PlaceOutsideALineIsAnErrorOfWhoeverAttaches() =>
        Assert.ThrowsExactly<ArgumentException>(
            () => _world.Attach(new Attach(_world.Entity, new Job("aura")) { Placing = Placing.InFront }));

    [TestMethod]
    public void ActionEndsWhenAnOrderArrives()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Acts = [new Act("swing") { TakesBody = true }, new Act("next")] });
        Step(3);
        Order(actor, new Job("flee") { TakesBody = true, Acts = [new Act("run")] });
        AssertTold(
            "0 attack began", "0 swing began", "3 attack Replaced", "3 swing Cancelled", "3 flee began", "3 run began");
    }

    [TestMethod]
    public void ActionThatGoesOnIsAskedAboutEachOrderThatFollows()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Acts = [new Act("swing") { GoesOnFor = "walk turn" }] });
        _told.Clear();
        Step(3);
        Order(actor, new Job("walk") { Acts = [new Act("step")] });
        Order(actor, new Job("turn"), Placing.InFront);
        AssertTold("3 attack Replaced", "3 walk began", "3 turn began", "3 walk asleep NotStrongest");
        Order(actor, new Job("flee") { Acts = [new Act("run")] });
        AssertTold("3 turn Replaced", "3 walk Replaced", "3 swing Cancelled", "3 flee began", "3 run began");
    }

    [TestMethod]
    public void OrderThatDoesNotTakeOverInterruptsNothing()
    {
        EntityId actor = Create();
        Order(actor, new Job("drink") { IsFirm = true, Acts = [new Act("sip")] });
        Order(actor, new Job("walk"));
        Order(actor, new Job("wait"), Placing.AtEnd);
        Assert.IsNotNull(_world.Check(new Attach(actor, new Job("walk") { IsOrder = true })));
        EntityId other = Create();
        Order(other, new Job("attack") { Acts = [new Act("swing")] });
        Order(other, new Job("again") { IsRenewed = true });
        Assert.IsNull(_world.Check(new Attach(other, new Job("walk") { IsOrder = true })));
        Attach(other, new Job("aura"));
        _told.Clear();
        Step(10);
        AssertTold("10 sip Finished", "10 drink heard: sip Finished", "10 swing Finished", "10 attack heard: swing Finished");
    }

    [TestMethod]
    public void OrderPutAsideHearsLaterThatItsActionIsDone()
    {
        EntityId actor = Create();
        Order(actor, new Job("strike") { IsForOne = true, Acts = [new Act("swing") { GoesOnFor = "walk" }] });
        Step(3);
        Order(actor, new Job("walk") { For = 2 }, Placing.InFront);
        Step(25);
        Assert.AreEqual("", LineOf(actor));
        AssertTold(
            "0 strike began", "0 swing began", "3 walk began", "3 strike asleep NotStrongest", "10 swing Finished",
            "23 walk Finished", "23 strike heard: swing Finished", "23 strike Finished");
    }

    [TestMethod]
    public void OrderPutAsideBeginsItsActionAnew()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Repeats = true, Acts = [new Act("swing")] });
        Step(3);
        Order(actor, new Job("walk") { For = 0.5f, Acts = [new Act("step") { For = 0.5f }] }, Placing.InFront);
        _told.Clear();
        Step(15);
        AssertTold(
            "8 walk Finished", "8 attack heard: swing Cancelled", "8 attack awake", "8 step Finished", "8 swing began",
            "18 swing Finished", "18 attack heard: swing Finished", "18 swing began");
    }

    [TestMethod]
    public void ActionEndsWithAnOrderThatIsCancelledAndNotWithOneThatIsDone()
    {
        EntityId actor = Create();
        EntityId stopped = Order(actor, new Job("stopped") { Acts = [new Act("first") { GoesOnFor = "next" }] });
        _world.End(stopped);
        Pause();
        AssertTold("0 stopped began", "0 first began", "0 stopped Cancelled", "0 first Cancelled");
        Order(actor, new Job("done") { For = 0.2f, Acts = [new Act("second") { For = 0.5f }] });
        Order(actor, new Job("next") { Acts = [new Act("third")] }, Placing.AtEnd);
        _told.Clear();
        Step(5);
        AssertTold("2 done Finished", "2 next began", "5 second Finished", "5 third began");
    }

    [TestMethod]
    public void ActionThatWaitedIsCheckedWhenItBegins()
    {
        (EntityId actor, EntityId target) = (Create(), Create());
        Order(actor, new Job("cast")
        {
            Acts = [new Act("first") { For = 0.3f }, new Act("second") { Target = target }, new Act("third")],
        });
        _world.Remove(target);
        Pause();
        _told.Clear();
        Step(3);
        AssertTold(
            "3 first Finished", "3 cast heard: first Finished", "3 cast heard: second unbegun Failed since the target is gone",
            "3 third began");
    }

    [TestMethod]
    public void OrderWaitsForTheBodyThatAnActionHolds()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Acts = [new Act("swing") { GoesOnFor = "walk", TakesBody = true }] });
        Step(3);
        Order(actor, new Job("walk") { Acts = [new Act("step") { TakesBody = true }] });
        _told.Clear();
        Step(10);
        AssertTold("10 swing Finished", "10 step began");
    }

    [TestMethod]
    public void ActionOfAnOrderThatHasLostItsTurnDoesNotBegin()
    {
        EntityId actor = Create();
        Act swing = new("swing") { TakesBody = true };
        Attach(actor, new Job("flung") { TakesBody = true, For = 0.2f });
        Attach(actor, new Job("boss") { Acts = [swing], Then = new Job("walk") { IsOrder = true } });
        Order(actor, new Job("attack") { Acts = [swing] });
        _told.Clear();
        Step(2);
        AssertTold("2 flung Finished", "2 attack Replaced", "2 walk began");
    }

    [TestMethod]
    public void ActionEndsWhenItsOwnerCanNoLongerAct()
    {
        EntityId actor = Create();
        _world.Attach(actor, new Act("swing") { GoesOnFor = "walk" });
        Pause();
        _world.Leave(actor);
        Pause();
        AssertTold("0 swing began", "0 swing OwnerLeft");
    }

    [TestMethod]
    public void HeldActorPausesItsOrderAndTakesNoOther()
    {
        EntityId actor = Create();
        Attach(actor, new Job("thinks") { Sleeps = true });
        Order(actor, new Job("attack") { Repeats = true, Acts = [new Act("swing") { GoesOnFor = "walk" }] });
        _told.Clear();
        Attach(actor, new Job("stun") { Holds = "stunned", For = 0.3f });
        AssertTold("0 stun began", "0 thinks asleep OwnerHeld", "0 attack asleep OwnerHeld", "0 swing Cancelled");
        Assert.AreEqual("'job' holds its owner with 'stunned'", _world.Check(new Attach(actor, new Job("walk") { IsOrder = true }))?.Reason);
        Assert.AreEqual("'job' holds its owner with 'stunned'", _world.Check(new Attach(actor, new Act("kick")))?.Reason);
        Assert.IsNull(_world.Check(new Attach(actor, new Job("poison"))));
        Step(3);
        // The order comes before what the actor was told first.
        AssertTold(
            "3 stun Finished", "3 attack heard: swing Cancelled", "3 attack awake", "3 thinks awake", "3 swing began");
    }

    [TestMethod]
    public void HoldEndsOrdersAndTakesOthersForLater()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Acts = [new Act("swing")] });
        Order(actor, new Job("wait"), Placing.AtEnd);
        _told.Clear();
        Attach(actor, new Job("frost") { Holds = "frozen", For = 0.3f });
        Attach(actor, new Job("chill") { Holds = "frozen", For = 0.1f });
        Order(actor, new Job("walk"));
        Order(actor, new Job("flee") { Acts = [new Act("run")] });
        Assert.AreEqual("flee", LineOf(actor));
        Step(3);
        AssertTold("0 frost began", "0 attack Cancelled", "0 swing Cancelled", "0 chill began", "1 chill Finished",
            "3 frost Finished", "3 flee began", "3 run began");
    }

    [TestMethod]
    public void SceneLetsOrdersGoOnUntilItGivesItsOwn()
    {
        EntityId actor = Create();
        Attach(actor, new Job("thinks") { Sleeps = true });
        Order(actor, new Job("attack") { Repeats = true, Acts = [new Act("swing") { For = 0.2f }] });
        _told.Clear();
        EntityId scene = Attach(_world.Entity, new Job("scene") { Holds = "in a scene", On = actor, Gives = [new Job("later") { To = actor }] });
        Assert.IsNotNull(_world.Check(new Attach(actor, new Job("walk") { IsOrder = true })));
        Step(2);
        AssertTold(
            "0 scene began", "0 thinks asleep OwnerHeld", "0 later began", "2 swing Finished", "2 attack heard: swing Finished",
            "2 swing began");
        _world.End(scene);
        Pause();
        _told.Clear();
        Job sit = new("sit") { IsOrder = true, To = actor, For = 0.1f, Acts = [new Act("bow") { For = 0.3f }] };
        Attach(_world.Entity, new Job("second") { Holds = "stunned", On = actor, Gives = [sit] });
        Step(4);
        AssertTold(
            "2 second began", "2 thinks asleep OwnerHeld", "2 attack asleep OwnerHeld", "2 swing Cancelled", "2 sit began", "2 bow began", "3 sit Finished",
            "3 second heard: sit Finished", "5 bow Finished");
        Assert.AreEqual("attack", LineOf(actor));
    }

    [TestMethod]
    public void WhatMayPassDoesSoWithAllThatItStarts()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Acts = [new Act("swing")] });
        Attach(actor, new Job("stun") { Holds = "stunned" });
        _told.Clear();
        Job crawl = new("crawl") { IsOrder = true, For = 0.3f, Acts = [new Act("creep") { For = 0.2f }] };
        Order(actor, new Job("rise") { For = 0.1f, Gives = [crawl] });
        Step(4);
        AssertTold(
            "0 attack Replaced", "0 rise began", "1 rise Finished", "1 crawl began", "1 creep began", "3 creep Finished",
            "3 crawl heard: creep Finished", "4 crawl Finished");
    }

    [TestMethod]
    public void WhatAnOrderAsksForAsItEndsIsAsFreeAsItWas()
    {
        EntityId actor = Create();
        Attach(actor, new Job("stun") { Holds = "stunned" });
        _told.Clear();
        Order(actor, new Job("rise") { For = 0.1f, Last = new Job("crawl") { IsOrder = true, Acts = [new Act("creep")] } });
        Step(2);
        AssertTold("0 rise began", "1 rise Finished", "1 crawl began", "1 creep began");
    }

    [TestMethod]
    public void WhatComesBackByWayOfSomebodyElseIsAsFreeAsWhatBeganIt()
    {
        (EntityId actor, EntityId friend) = (Create(), Create());
        Job dance = new("dance") { IsOrder = true, To = actor };
        Job ask = new("ask") { To = friend, Gives = [new Job("wait") { To = friend, FailsAfter = 0.2f, Then = dance }] };
        Order(actor, new Job("sing") { For = 0.1f, Gives = [ask] });
        Attach(_world.Entity, new Job("scene") { Holds = "in a scene", On = actor });
        _told.Clear();
        Step(2);
        AssertTold("1 sing Finished", "2 dance began", "2 wait Failed since no way", "2 ask heard: wait Failed since no way");
    }

    [TestMethod]
    public void HoldThatOnlyPausesLetsANewOrderAct()
    {
        EntityId actor = Create();
        Order(actor, new Job("attack") { Repeats = true, Acts = [new Act("swing")] });
        Attach(actor, new Job("roots") { Holds = "rooted", For = 0.5f });
        _told.Clear();
        Order(actor, new Job("shout") { For = 0.2f, Acts = [new Act("call") { For = 0.3f }] }, Placing.InFront);
        Step(5);
        AssertTold(
            "0 shout began", "0 call began", "2 shout Finished", "3 call Finished", "5 roots Finished",
            "5 attack heard: swing Cancelled", "5 attack awake", "5 swing began");
    }

    [TestMethod]
    public void OrderBelongsToItsSceneAlsoWhenWhatGaveItHasEnded()
    {
        EntityId actor = Create();
        Job obey = new("obey") { IsOrder = true, To = actor };
        Attach(_world.Entity, new Job("scene")
        {
            Lasts = Lasts.WithRule,
            Gives =
            [
                new Job("helper") { For = 0.1f, Gives = [obey] }, new Job("pause") { Place = 2, For = 0.2f },
                new Job("grip") { Place = 1, Holds = "stunned", On = actor },
            ],
        });
        _told.Clear();
        Step(3);
        AssertTold("1 helper Finished", "1 scene heard: helper Finished", "2 pause Finished", "2 scene heard: pause Finished", "2 grip began");
    }

    [TestMethod]
    public void WhatARuleCreatesDoesNotBelongToItsHold()
    {
        Job helper = new("helper") { Gives = [new Job("obey") { IsOrder = true, To = Create() }] };
        Attach(_world.Entity, new Job("maker") { Holds = "stunned", On = helper.Gives[0].To, Makes = helper });
        AssertTold("0 maker began", "0 helper began");
    }

    [TestMethod]
    public void ConditionStopsTheDeedsThatNameIt()
    {
        EntityId actor = Create();
        Act chant = new("chant") { StoppedBy = "silenced" };
        Job cast = new("cast") { IsOrder = true, StoppedBy = "silenced", Acts = [chant] };
        EntityId group = Attach(_world.Entity, new Job("group") { Gives = [cast with { To = actor }] });
        Order(actor, new Job("attack") { Repeats = true, Acts = [chant with { GoesOnFor = "cast" }, new Act("swing")] }, Placing.AtEnd);
        _told.Clear();
        Attach(actor, new Job("silence") { Holds = "silenced", For = 0.2f });
        AssertTold(
            "0 silence began", "0 cast Cancelled since its owner is 'silenced'", "0 group heard: cast Cancelled since its owner is 'silenced'",
            "0 chant Cancelled", "0 attack began", "0 swing began");
        Assert.AreEqual("its owner is 'silenced'", _world.Check(new Attach(actor, cast))?.Reason);
        Assert.AreEqual("its owner is 'silenced'", _world.Check(new Attach(actor, chant))?.Reason);
        Assert.AreEqual(_holds["silenced"], _world.Check(new Attach(actor, cast))?.Condition);
        Step(2);
        Assert.IsNull(_world.Check(new Attach(actor, cast)));
        Assert.IsTrue(_world.Exists(group));
    }

    [TestMethod]
    public void DeedThatSleepsIsStoppedOnlyIfTheConditionIsThereWhenItWakes()
    {
        EntityId actor = Create();
        Job cast = new("cast") { StoppedBy = "silenced" };
        Order(actor, cast);
        Order(actor, cast with { Name = "next" }, Placing.AtEnd);
        Attach(actor, new Job("stun") { Holds = "stunned", For = 0.2f });
        Attach(actor, new Job("silence") { Holds = "silenced", For = 0.1f });
        _told.Clear();
        Step(2);
        AssertTold("1 silence Finished", "2 stun Finished", "2 cast awake");
        Attach(actor, new Job("stun") { Holds = "stunned", For = 0.2f });
        Attach(actor, new Job("silence") { Holds = "silenced" });
        _told.Clear();
        Step(2);
        AssertTold("4 stun Finished", "4 cast Cancelled since its owner is 'silenced'");
        Assert.AreEqual("", LineOf(actor));
    }

    [TestMethod]
    public void WhoeverSleptIsToldWhichConditionStoppedWhatItStarted()
    {
        (EntityId giver, EntityId actor) = (Create(), Create());
        Job cast = new("cast") { To = actor, StoppedBy = "silenced" };
        Attach(giver, new Job("giver") { Sleeps = true, Gives = [cast] });
        Attach(giver, new Job("stun") { Holds = "stunned", For = 0.2f });
        Attach(actor, new Job("silence") { Holds = "silenced" });
        _told.Clear();
        Step(2);
        AssertTold("2 stun Finished", "2 giver heard: cast Cancelled since its owner is 'silenced'", "2 giver awake");
    }

    // A spell that keeps its caster from others does not stop itself, nor the one that takes its place.
    [TestMethod]
    public void ConditionThatADeedBringsAboutDoesNotStopIt()
    {
        EntityId actor = Create();
        Job cast = new("cast")
        {
            StoppedBy = "silenced",
            Acts = [new Act("chant") { StoppedBy = "silenced", Holds = "silenced" }],
        };
        Order(actor, cast);
        AssertTold("0 cast began", "0 chant began");
        Assert.AreEqual("its owner is 'silenced'", _world.Check(new Attach(actor, new Job("sing") { StoppedBy = "silenced" }))?.Reason);
        Order(actor, cast with { Name = "next" });
        AssertTold("0 cast Replaced", "0 chant Cancelled", "0 next began", "0 chant began");
    }

    [TestMethod]
    public void ConditionOfAWeakerOneDoesNotStopTheStrongerOfItsStack()
    {
        EntityId actor = Create();
        Attach(actor, new Job("weak") { Place = 1, Holds = "silenced" });
        Attach(actor, new Job("strong") { Place = 2, StoppedBy = "silenced" });
        AssertTold("0 weak began", "0 strong began", "0 weak asleep NotStrongest");
    }

    // The silence stops the strong one, without which the weak one stuns the owner, and that sets the silence aside.
    [TestMethod]
    public void OneWhoseConditionIsSetAsideOnceItIsStoppedEndsAllTheSame()
    {
        EntityId actor = Create();
        Attach(actor, new Job("strong") { Place = 2, StoppedBy = "silenced" });
        Attach(actor, new Job("weak") { Place = 1, Holds = "stunned" });
        _told.Clear();
        Attach(actor, new Job("silence") { Holds = "silenced", Sleeps = true });
        AssertTold(
            "0 silence began", "0 silence asleep OwnerHeld", "0 strong Cancelled since its owner is 'silenced'", "0 weak began");
    }

    // Who belongs to a hold. Each of these stopped a rule that looked right.
    [TestMethod]
    [DataRow("an action holds its own actor", true)]
    [DataRow("somebody stuns themselves", false)]
    [DataRow("one of a group stuns another", false)]
    [DataRow("one of a group holds another for as long as it acts", false)]
    [DataRow("a helper of a scene holds its actor", true)]
    [DataRow("a helper outlives its scene", false)]
    public void OrderGoesOnIfTheHoldIsAPartOfWhatGaveIt(string name, bool goesOn)
    {
        (EntityId actor, EntityId friend, EntityId group) = (Create(), Create(), Create());
        Job stun = new("stun") { Holds = "stunned", To = actor };
        Job obey = new("obey") { IsOrder = true, To = actor };
        Job OrderWith(Act act) => obey with { Acts = [act] };
        Job GroupWith(Lasts lasts) => new("group")
        {
            Lasts = lasts,
            Gives = [obey, new Job("cast") { IsOrder = true, To = friend, Acts = [new Act("spell") { Gives = stun, Lasts = lasts }] }],
        };
        Job SceneWith(Lasts lasts) => new("scene") { Lasts = lasts, Gives = [obey, stun with { To = null, On = actor }] };
        _world.Attach(group, name switch
        {
            "an action holds its own actor" => new Job("boss") { Gives = [OrderWith(new Act("jump") { Holds = "stunned" })] },
            "somebody stuns themselves" => new Job("boss") { Gives = [OrderWith(new Act("fire") { Gives = stun })] },
            "one of a group stuns another" => GroupWith(Lasts.ByItself),
            "one of a group holds another for as long as it acts" => GroupWith(Lasts.WhileAwake),
            "a helper of a scene holds its actor" => SceneWith(Lasts.WithRule),
            _ => SceneWith(Lasts.ByItself),
        });
        Pause();
        List<EntityId> line = [];
        _world.View.FindStack(actor, Orders, line);
        Assert.IsTrue(_world.View.Has(actor, _holds["stunned"]));
        Assert.AreEqual(goesOn, _world.View.IsAwake(line.Single()));
        SaveAndLoad();
        Pause();
        Assert.AreEqual(goesOn, _world.View.IsAwake(line.Single()));
    }

    // Compares a line with a plain list.
    [TestMethod]
    public void LineIsAsAList()
    {
        Random random = new(1);
        EntityId actor = Create();
        List<(EntityId Use, string Name, int Left, bool HasBegun)> line = [];
        List<string> begun = [];
        bool isAway = false;
        void BeginFirst()
        {
            if (line.Count > 0 && !isAway && !line[0].HasBegun)
            {
                begun.Add(line[0].Name);
                line[0] = line[0] with { HasBegun = true };
            }
        }

        for (int round = 0; round < 2000; round++)
        {
            switch (random.Next(8))
            {
                case 0 or 1 or 2 when line.Count < 8:
                    Placing placing = random.Next(6) == 0 ? Placing.Replace : random.Next(2) == 0 ? Placing.InFront : Placing.AtEnd;
                    int ticks = random.Next(1, 6);
                    Job job = new($"{round}") { For = ticks / 10f };
                    if (placing == Placing.Replace)
                    {
                        line.Clear();
                    }
                    line.Insert(placing == Placing.AtEnd ? line.Count : 0, (Order(actor, job, placing), job.Name, ticks, false));
                    break;
                case 3 when line.Count > 0:
                    int index = random.Next(line.Count);
                    _world.End(line[index].Use);
                    line.RemoveAt(index);
                    Pause();
                    break;
                case 4 when random.Next(3) == 0:
                    isAway = !isAway;
                    if (isAway)
                    {
                        _world.Leave(actor);
                    }
                    else
                    {
                        _world.Return(actor);
                    }
                    Pause();
                    break;
                default:
                    Step(1);
                    if (line.Count > 0 && !isAway)
                    {
                        line[0] = line[0] with { Left = line[0].Left - 1 };
                        if (line[0].Left == 0)
                        {
                            line.RemoveAt(0);
                        }
                    }
                    break;
            }
            BeginFirst();
            Assert.AreEqual(string.Join(", ", line.Select(order => order.Name)), LineOf(actor), $"Round {round}.");
            for (int index = 0; index < line.Count; index++)
            {
                Assert.AreEqual(index == 0 && !isAway, _world.View.IsAwake(line[index].Use), $"Round {round}.");
            }
        }
        Assert.AreSequenceEqual(begun, _told.Where(told => told.EndsWith(" began", StringComparison.Ordinal)).Select(told => told.Split(' ')[1]));
        Assert.IsGreaterThan(200, begun.Count);
    }
}
