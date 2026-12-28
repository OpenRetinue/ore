// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Stances;
using Ore.Simulation.State;

namespace Ore.Dialogue.Tests;

[TestClass]
public sealed partial class ConversationTests
{
    private const int TicksPerSecond = 20;

    private static readonly StackId Line = new("orders") { IsLine = true };
    private static readonly NavigationMesh Ground = CreateGround();

    private readonly TestScript _script = new();
    private readonly List<string> _told = [];
    private readonly List<string> _shown = [];
    private readonly List<string> _errors = [];
    private readonly Warnings _warnings = new();
    private readonly HashSet<EntityId> _fighting = [];
    private readonly Wall _wall = new();
    private readonly FactNames _names;
    private readonly Life _life;
    private readonly ConditionKind _stunned;
    private readonly ActorOrders _orders;
    private readonly Conversations _conversations;
    private readonly RuleSchema _schema;
    private World _world;
    private EntityId _thief;
    private bool _isSpell;
    private Func<WorldView, string> _findNode = static _ => "start";

    public ConversationTests()
    {
        GameSetup setup = new(new MemoryContentFiles());
        _names = setup.Facts;
        _names.Add(new(new("gold"), FactType.Number));
        _names.Add(new(new("met"), FactType.Flag));
        _names.Add(new(new("mood"), FactType.Number, of: FactOwner.Actor));
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Full());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        _orders = rules.AddOrders(new OrderOptions { Line = Line });
        rules.AddGroups(new GroupOptions());
        rules.AddFormations(new FormationOptions());
        _stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        setup.AddStances();
        GameCommands commands = setup.Commands;
        commands.Add("bow", [CommandParameter.Somebody("who")], call => new Attach(call["who"], new Bow()), waits: true);
        commands.Add("trade", [CommandParameter.Somebody("with")], call => new Attach(call["with"], new Trade()), waits: true);
        commands.Add("kill", [CommandParameter.Somebody("who"), CommandParameter.Number("times")], _life.Kill, call => new Kill(call["who"]));
        commands.Add("hurt", [CommandParameter.Somebody("who"), CommandParameter.Formula("amount", least: 0)], _life.Harm, call => new Harm(call["who"], call.GetNumber("amount")));
        commands.Add("revive", [CommandParameter.Several("who")], _life.Revive, call => new Revive(call["who"], 1));
        commands.Add("employ", [CommandParameter.Several("who")], call => new Attach(call["who"], new Work()), waits: false);
        _conversations = setup.AddConversations(new ConversationOptions
        {
            Script = _script,
            Orders = _orders,
            FindNode = (world, _, listener) => listener == _thief ? null : _findNode(world),
            IsAttack = (_, _) => _isSpell,
            Refuse = (_, _, listener) => _fighting.Contains(listener) ? new Refusal("they fight") : null,
            ReportsWaitAfter = 5,
            Roles = [new ConversationRole("thief", (_, _, _) => _thief) { IsHeld = true }],
        });
        rules.AddRule("work", 1, new WorkRule());
        rules.AddRule("trade", 1, new TradeRule());
        rules.AddRule("bow", 1, new BowRule());
        rules.AddRule("stun", 1, new StunRule(_stunned));
        rules.AddRule("poor", 1, new PoorRule());
        rules.AddRule("giver", 1, new GiverRule(_told));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        _schema = schema;
        _world = new World(
            _schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond), physics: new(_wall), logger: _warnings)
        {
            ThrowsOnRuleError = true,
        };
        _script.Nodes["start"] = teller =>
        {
            teller.Say("hello", "listener");
            teller.Say("bye");
        };
    }

    // Whoever gave the order hears the end and why, and the listener goes back to what they did.
    [TestMethod]
    [TestCategory("Slow")]
    [DataRow("finish", "Finished")]
    [DataRow("walk away", "Replaced")]
    [DataRow("close", "Cancelled")]
    [DataRow("listener dies", "Failed: gone")]
    [DataRow("listener is removed", "Failed: gone")]
    [DataRow("listener leaves", "Failed: gone")]
    [DataRow("speaker dies", "OwnerDied")]
    [DataRow("strike at listener", "Failed: somebody was attacked")]
    [DataRow("strike at friend", "Failed: somebody was attacked")]
    [DataRow("poison", "")]
    [DataRow("spell", "Failed: somebody was attacked")]
    public void EverybodyLearnsThatTheTalkIsOver(string how, string told)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId speaker = CreateAt(0, 0, new Member(group));
        EntityId listener = CreateAt(0, 2);
        EntityId friend = CreateAt(0, -6);
        EntityId enemy = CreateAt(0, -9);
        _world.Attach(listener, new Work());
        EntityId talk = Begin(speaker, listener);
        _world.Attach(friend, new Member(group));
        Run(0.1f);
        Assert.IsFalse(Works(listener));

        switch (how)
        {
            case "finish":
                GoOn(talk);
                GoOn(talk);
                break;
            case "walk away":
                _world.Attach(speaker, new Work());
                break;
            case "close":
                _world.End(talk);
                break;
            case "listener dies":
                _world.Request(_life.Kill, new Kill(listener));
                break;
            case "listener is removed":
                _world.Remove(listener);
                break;
            case "listener leaves":
                _world.Leave(listener);
                break;
            case "speaker dies":
                _world.Request(_life.Kill, new Kill(speaker));
                break;
            case "poison":
            case "spell":
                _isSpell = how == "spell";
                _world.Request(_life.Harm, new Harm(listener, 1) { Source = enemy });
                break;
            default:
                _world.Request(_life.Strike, new Strike(how.EndsWith("friend", StringComparison.Ordinal) ? friend : listener, enemy, new BlowNumbers([], HitChance: 0)));
                break;
        }
        Run(0.1f);

        AssertTold(told.Length > 0 ? [told] : []);
        if (_world.Exists(listener) && _life.CheckThatItCanAct(_world.View, listener) is null && !_world.View.IsAway(listener))
        {
            Assert.AreEqual(told.Length > 0, Works(listener));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SomebodyWithARoleWhoIsDeadOrAwayIsNotInTheTalk(bool isDead)
    {
        _thief = CreateAt(0, 9);
        if (isDead)
        {
            _world.Request(_life.Kill, new Kill(_thief));
        }
        else
        {
            _world.Leave(_thief);
        }
        Run(0.1f);
        EntityId talk = Begin(CreateAt(0, 0), CreateAt(0, 2));
        Assert.IsTrue(_conversations.TryGetView(_world.View, talk, out ConversationView? view));
        Assert.IsFalse(view!.Roles.ContainsKey("thief"));
    }

    [TestMethod]
    public void WhoeverCannotTalkIsRefusedAndTheOneWhoAskedIsTold()
    {
        EntityId speaker = CreateAt(0, 0);
        EntityId other = CreateAt(1, 0);
        EntityId listener = CreateAt(0, 2);
        _fighting.Add(listener);
        Order(speaker, new Conversation(listener));
        Run(0.1f);
        AssertTold("refused: they fight");

        _fighting.Clear();
        _world.Request(_life.Kill, new Kill(listener));
        Run(0.1f);
        Order(speaker, new Conversation(listener));
        Run(0.1f);
        Assert.StartsWith("Failed", Assert.ContainsSingle(_told));
        _told.Clear();

        listener = CreateAt(0, 2);
        Begin(speaker, listener);
        Order(other, new Conversation(listener));
        Run(0.1f);
        Assert.Contains("dialogue:talks", Assert.ContainsSingle(_told));

        _thief = CreateAt(2, 2);
        Assert.AreEqual("they have nothing to say", _world.Check(new Attach(other, new Conversation(_thief)))?.Reason);
    }

    [TestMethod]
    public void StunInTheMiddleOnlyDelaysTheTalk()
    {
        EntityId speaker = CreateAt(0, 0);
        EntityId talk = Begin(speaker, CreateAt(0, 2));
        GoOn pending = View(talk).GoOn();
        _world.Attach(speaker, new Stun(0.5f));
        Run(0.1f);
        Assert.IsNotNull(_world.Check(_conversations.GoOn, pending));
        Run(1);
        GoOn(talk);
        GoOn(talk);
        AssertTold("Finished");
    }

    [TestMethod]
    public void AnOrderOfAPlayerAnswersAlthoughAllOthersAreRefusedDuringATalk()
    {
        _script.Nodes["start"] = teller =>
        {
            teller.Say("hello", "listener");
            teller.Say($"answer {teller.Ask(("yes", true), ("no", true))}");
        };
        EntityId speaker = CreateAt(0, 0);
        EntityId talk = Begin(speaker, CreateAt(0, 2));
        using PlayerOrders orders = new(new PlayerOrdersOptions { CheckAny = static (_, _) => new Refusal("not in a talk") });
        orders.Begin(_world);
        GoOn first = View(talk).GoOn();

        Assert.IsNull(orders.Give(_conversations.GoOnOrder, speaker, first).Refusal);
        Assert.AreEqual("dialogue:not-now", orders.Give(_conversations.GoOnOrder, speaker, first).Refusal?.Kind.Value);
        Assert.IsNotNull(orders.Check(_conversations.GoOnOrder, speaker, View(talk).Answer(2)));
        OrderReply reply = orders.Give(_conversations.GoOnOrder, speaker, View(talk).Answer(1));

        Assert.IsNull(reply.Refusal);
        Assert.IsTrue(orders.TryFind(reply.Number, out OrderEntry entry));
        Assert.AreEqual((speaker, "start", 1.0), (entry.Note.Target, entry.Note.What.Value, entry.Note.Number));
        Assert.AreEqual("answer 1", ((LinePause)View(talk).Waits).Line.Text);
    }

    [TestMethod]
    public void OthersAreHeldByTheirRoleAndLinesGoOnByThemselves()
    {
        _script.Settings["start"] = new ConversationSettings { Turns = false, EndsWhenAttacked = false, SecondsPerLine = 1 };
        EntityId speaker = CreateAt(0, 0);
        EntityId listener = CreateAt(0, 2);
        _thief = CreateAt(5, 5);
        _world.Attach(_thief, new Work());
        Run(0.1f);
        Order(speaker, new Conversation(listener));
        Run(0.5f);
        Assert.IsFalse(Works(_thief));
        Assert.IsTrue(_world.View.Has(_thief, _conversations.Holds));
        _world.Request(_life.Strike, new Strike(listener, _thief, new BlowNumbers([])));
        Run(1);
        Assert.AreSequenceEqual(["hello", "bye"], _shown);
        Run(1);
        AssertTold("Finished");
        Assert.IsTrue(Works(_thief));
    }

    [TestMethod]
    public void TalkWhoseTextHasChangedIsEndedAfterALoad()
    {
        EntityId talk = Begin(CreateAt(0, 0), CreateAt(0, 2));
        Assert.IsEmpty(_conversations.EndChanged(_world));
        _script.Nodes["start"] = teller => teller.Say("something else");

        Assert.IsFalse(_conversations.TryGetView(_world.View, talk, out _));
        Assert.AreSequenceEqual(["start"], _conversations.EndChanged(_world));
        Run(0.1f);
        AssertTold("Failed: the text has changed");
    }

    private static NavigationPlace At(float x, float z, float y = 0) => new(new(x, y, z));

    // A field with a plinth, and an island.
    private static NavigationMesh CreateGround()
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        AddBox(-20, -20, 20, 20, 0);
        AddBox(-8.6f, -8.6f, -7.4f, -7.4f, 1.2f);
        AddBox(25, -5, 35, 5, 0);
        return NavigationMesh.Build(
            new NavigationGeometry { Vertices = [.. vertices], Triangles = [.. triangles], TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)] },
            new NavigationMeshSettings());

        void AddBox(float x, float z, float toX, float toZ, float height)
        {
            AddQuad(new(x, height, z), new(x, height, toZ), new(toX, height, toZ), new(toX, height, z));
            if (height > 0)
            {
                AddQuad(new(x, 0, z), new(x, height, z), new(toX, height, z), new(toX, 0, z));
                AddQuad(new(x, 0, toZ), new(toX, 0, toZ), new(toX, height, toZ), new(x, height, toZ));
                AddQuad(new(x, 0, z), new(x, 0, toZ), new(x, height, toZ), new(x, height, z));
                AddQuad(new(toX, 0, z), new(toX, height, z), new(toX, height, toZ), new(toX, 0, toZ));
            }
        }

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = vertices.Count;
            vertices.AddRange([a, b, c, d]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }

    private EntityId CreateAt(float x, float z, params RuleParameters[] rules) => CreateAt(x, z, 0, rules);

    private EntityId CreateAt(float x, float z, float y, params RuleParameters[] rules)
    {
        EntityId body = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = At(x, z, y),
            Rules = rules,
        });
        _world.Land();
        return body;
    }

    private EntityId Order(EntityId speaker, Conversation order)
    {
        _world.Attach(_world.Entity, new Giver(speaker, order));
        Run(0.05f);
        List<EntityId> found = [];
        _world.View.FindRules(speaker, found);
        return found.FirstOrDefault(rule => _world.View.GetParameters(rule) is Conversation);
    }

    private EntityId Begin(EntityId speaker, EntityId listener)
    {
        EntityId talk = Order(speaker, new Conversation(listener));
        Run(1.2f);
        Assert.IsTrue(_conversations.TryGetView(_world.View, talk, out _));
        return talk;
    }

    private ConversationView View(EntityId talk)
    {
        Assert.IsTrue(_conversations.TryGetView(_world.View, talk, out ConversationView? view));
        return view!;
    }

    private void GoOn(EntityId talk)
    {
        _world.Request(_conversations.GoOn, View(talk).GoOn());
        Run(0.05f);
    }

    private bool Works(EntityId who)
    {
        List<EntityId> found = [];
        _world.View.FindRules(who, found);
        return found.Any(rule => _world.View.GetParameters(rule) is Work && _world.View.IsAwake(rule));
    }

    private bool Gathers(EntityId who)
    {
        List<EntityId> found = [];
        _world.View.FindRules(who, found);
        return found.Any(rule => _world.View.GetParameters(rule) is Gather);
    }

    // Saves and loads the world after each step.
    private void Run(float seconds, bool isPaused = false)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            using IDisposable listening = _world.Events.Listen<PauseChanged>(told =>
                _shown.Add(_conversations.TryGetView(_world.View, told.Event.Talk, out ConversationView? view)
                    ? view!.Waits switch
                    {
                        LinePause line => line.Line.Text,
                        ChoicePause => "ask",
                        CommandPause command => "do " + command.Name,
                        _ => "end",
                    }
                    : "nothing"));
            if (isPaused)
            {
                _world.StepPaused();
            }
            else
            {
                _world.Step();
            }
            _world.Events.Deliver();
            _errors.AddRange(_world.Errors.Select(error => error.Exception.Message));
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            bool throws = _world.ThrowsOnRuleError;
            _world = World.Load(
                _schema, json.ToArray(), navigator: new DotRecastNavigator(Ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond), physics: new(_wall), logger: _warnings);
            _world.ThrowsOnRuleError = throws;
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private sealed class Warnings : ILogger<World>
    {
        public List<string> Found { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Found.Add(formatter(state, exception));
            }
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class Wall : ISolidGround
    {
        public (float X, float Z, float ToX, float ToZ)? Box { get; set; }

        public SolidFor Stops { get; set; } = SolidFor.Everything;

        public bool IsClear(Vector3 start, Vector3 target, SolidFor what) => (what & Stops) == SolidFor.None || IsClear(start, target);

        public bool IsClear(Vector3 start, Vector3 target)
        {
            if (Box is not { } box)
            {
                return true;
            }
            const int Samples = 1000;
            return !Enumerable.Range(0, Samples + 1).Select(sample => Vector3.Lerp(start, target, (float)sample / Samples))
                .Any(point => point.X >= box.X && point.X <= box.ToX && point.Z >= box.Z && point.Z <= box.ToZ);
        }

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit) => throw new NotSupportedException();
    }

    private sealed record Work : RuleParameters;

    private sealed class WorkRule : Rule<Work>
    {
        protected override StackId? GetStack(Work parameters) => Line;
    }

    private sealed record Trade : RuleParameters;

    private sealed class TradeRule : Rule<Trade>;

    private sealed record Bow : RuleParameters;

    // It is done at once and stays.
    private sealed class BowRule : Rule<Bow>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened) => rule.TellDone();
    }

    private sealed record Stun(float Seconds) : RuleParameters;

    private sealed class StunRule(ConditionKind stunned) : Rule<Stun>
    {
        private readonly ConditionKind _stunned = stunned;

        protected override float GetDuration(Stun parameters) => parameters.Seconds;

        protected override IEnumerable<Claim> GetClaims(Stun parameters, EntityId owner) => [_stunned.On(owner)];
    }

    private sealed record Poor : RuleParameters;

    private sealed class PoorRule : Rule<Poor>, IRefuse<SetFact>
    {
        public Refusal? Refuse(RuleAnswer rule, in SetFact request, Role role) => request.Value < 0 ? new Refusal("not enough gold") : null;
    }

    private sealed record Giver(EntityId Who, Conversation Order) : RuleParameters;

    private sealed class GiverRule(List<string> told) : Rule<Giver>, IReactTo<Attached>, IReactTo<StartedRuleEnded>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened) =>
            rule.Attach(new Attach(Parameters(rule).Who, Parameters(rule).Order), out _).IfRefused((rule, why) =>
            {
                _told.Add($"refused: {why.Reason}");
                rule.End();
            });

        public void React(RuleContext rule, in StartedRuleEnded happened)
        {
            _told.Add(happened.Why is { } why ? $"{happened.Reason}: {why.Reason}" : $"{happened.Reason}");
            rule.End();
        }
    }
}
