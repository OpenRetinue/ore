// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Dialogue.YarnSpinner.Compiler;
using Ore.Narrative.Quests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Dialogue.YarnSpinner.Tests;

/// <summary>Plays the talks in the folder Talks and the quest in the folder Quests, which show everything once.</summary>
[TestClass]
public sealed class ExampleTests
{
    private static readonly StackId Line = new("orders") { IsLine = true };

    private readonly GameSetup _setup;
    private readonly YarnScript _script;
    private readonly FactNames _names;
    private readonly Conversations _conversations;
    private readonly QuestLog _log;
    private readonly HashSet<string> _held = [];
    private readonly RuleSchema _schema;
    private World _world;
    private EntityId _hero;
    private EntityId _smith;
    private EntityId _thief;
    private float _day = 1;

    public ExampleTests()
    {
        MemoryContentFiles files = new()
        {
            ["items/all.json"] = """[{ "id": "rusty_key" }, { "id": "iron_sword" }]""",
            ["quests/smith.json"] = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quests", "smith.json")),
            ["facts/all.json"] = """
                [
                  { "id": "met_smith", "type": "flag" },
                  { "id": "mood", "type": "choice", "values": ["friendly", "wary"], "of": "actor" },
                  { "id": "ore", "type": "number" },
                  { "id": "promised_brann", "type": "flag" },
                  { "id": "gave_ore", "type": "flag" },
                  { "id": "gave_sword", "type": "flag" }
                ]
                """,
        };
        foreach (string path in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Talks"), "*.yarn"))
        {
            files["talks/" + Path.GetFileName(path)] = File.ReadAllText(path);
        }
        GameSetup setup = new(files);
        _names = setup.Facts;
        FactDefinition gold = _names.Add(new FactDefinition(new("gold"), FactType.Number));
        FactDefinition visits = _names.Add(new FactDefinition(new("shop_visits"), FactType.Number));
        _names.AddName(new GameName("price", FormulaType.Number, _ => 10));
        _names.AddName(new GameName("day", FormulaType.Number, _ => _day));
        _names.AddFunction(GameFunction.Of<Item>("holds", FormulaType.Flag, (_, item) => _held.Contains(item.Id.Value) ? 1 : 0));
        DefinitionCatalog<Item> items = setup.Content.AddDefinitions<Item>("items");
        setup.Content.AddVariant<QuestReward, Gold>("gold");
        _log = setup.AddQuests(new QuestOptions
        {
            GiveRewards = (rule, _, outcome) =>
                rule.SetFact(new SetFact(gold, outcome.Rewards.Cast<Gold>().Sum(gold => gold.Amount)) { Adds = true }),
        });

        RuleSchemaBuilder rules = setup.Rules;
        rules.AddLife(new Full());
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
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = Line });
        rules.AddGroups(new GroupOptions());
        GameCommands commands = setup.Commands;
        commands.Add("shop", [CommandParameter.Somebody("keeper")], call => new Attach(call["keeper"], new Shop()), waits: true);
        commands.Add(
            "buy",
            [CommandParameter.Somebody("who"), CommandParameter.Definition("item", items), CommandParameter.Number("price")],
            call => new Attach(call["who"], new Purchase(call.GetNumber("price"))),
            waits: true);
        _setup = setup;
        _script = setup.AddYarnTalks();
        _conversations = setup.AddConversations(new ConversationOptions
        {
            Script = _script,
            Orders = orders,
            FindNode = (_, _, listener) => listener == _smith ? "Smith" : "Guards",
            Roles = [new ConversationRole("thief", (_, _, _) => _thief)],
        });
        rules.AddRule("shop", 1, new ShopRule(visits));
        rules.AddRule("purchase", 1, new PurchaseRule(gold));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _hero = _world.Create(new NewEntity());
        _smith = _world.Create(new NewEntity());
        _world.SetFact(new SetFact(_names["gold"], 12));
        QuestLog.Begin(_world);
        _world.Step();
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void SmithIsMetShopsAndSells()
    {
        LoadWrittenTalks();
        _thief = _world.Create(new NewEntity());
        Talk("Smith", stopsWorld: true);
        Assert.AreEqual("listener: Good day. I am Brann, and this is my forge.", Show());
        Assert.AreEqual("thief: Nice locks you have here.", Next());
        Assert.AreEqual("listener: What can I do for you?", Next());
        Assert.AreEqual("shop | sword | key closed:no_trust | news | work | bye", Next());
        // The node Counter has no headers, and those of the first one go on.
        Assert.IsTrue(View()!.Settings.StopsWorld);
        Assert.AreEqual(1, _world.View.GetFact(_names["met_smith"]));
        Assert.AreEqual(1, _world.View.GetFact(_names["mood"], _smith));

        Assert.AreEqual("command shop", Next(0));
        List<EntityId> shops = [];
        _world.View.FindRules<Shop>(shops);
        _world.End(shops[0], EndReason.Finished);
        Assert.AreEqual("listener: 1 visit, and still no bargain.", Step());

        Next();
        Next();
        Assert.AreEqual("listener: Take good care of it.", Next(1));
        Assert.AreEqual(2, _world.View.GetFact(_names["gold"]));
        Assert.AreEqual("over", Next());
    }

    [TestMethod]
    public void SecondVisitIsAnotherAndADetourLeadsBack()
    {
        _held.Add("rusty_key");
        Talk("Smith", stopsWorld: true);
        Assert.AreEqual("listener: What can I do for you?", Next());
        Assert.AreEqual("shop | sword | key | news | work | bye", Next());
        Assert.AreEqual("speaker: It opens a door that nobody remembers.", Next(2));
        Assert.AreEqual("listener: Then nobody will mind.", Next());
        Assert.AreEqual("listener: What can I do for you?", Next());

        // What was shown least comes first, so both rumours are heard before one comes again.
        List<string> heard = [];
        for (int time = 0; time < 3; time++)
        {
            Next();
            heard.Add(Next(3));
            Next();
        }
        Assert.AreEqual(2, heard.Distinct().Count());
        Assert.AreEqual(1, heard.Count(text => text.Contains("wolf", StringComparison.Ordinal)));
        Next();
        Next(5);
        Assert.AreEqual("over", Next());

        Talk("Smith", stopsWorld: true);
        Assert.AreEqual("listener: You again.", Show());
    }

    [TestMethod]
    public void WorkForTheSmithHasTwoSolutionsAndOneWayToFail()
    {
        Talk("Smith", stopsWorld: true);
        Next();
        AskForWork();
        Next();
        Next(0);
        Assert.AreEqual(QuestState.Active, Work().State);
        Assert.AreEqual("listener: Well, what do you have for me?", AskForWork());
        Assert.AreEqual("ore closed:no_ore | sword closed:no_sword | nothing", Next());
        World promised = _world;
        Take(promised);

        _world.SetFact(new SetFact(_names["ore"], 4));
        Assert.AreEqual("listener: Well, what do you have for me?", AskForWorkAgain());
        Next();
        Next(0);
        Assert.AreEqual(("forged", 32, 1), End());
        Assert.AreEqual("listener: You have done enough. The forge is hot again.", AskForWorkAfter());

        Take(promised);
        _held.Add("iron_sword");
        AskForWorkAgain();
        Next();
        Next(1);
        Assert.AreEqual(("melted", 17, 0), End());

        Take(promised);
        _held.Clear();
        _day = 4;
        for (int step = 0; step < 5; step++)
        {
            Step();
        }
        Assert.AreEqual(("too_late", 12, 0), End());
        Assert.AreEqual("listener: You are too late. Somebody else has done it.", AskForWorkAgain());

        string AskForWork()
        {
            Next();
            return Next(4);
        }

        // From the choice of what to give, by the answer that nothing is there yet.
        string AskForWorkAgain()
        {
            Next(2);
            return AskForWork();
        }

        string AskForWorkAfter()
        {
            Next();
            return AskForWork();
        }

        QuestView Work() => _log.GetViews(_world.View).Single(view => view.Quest.Id.Value == "work_for_brann");

        (string? Outcome, float Gold, float Ore) End() =>
            (Work().Outcome?.Id, _world.View.GetFact(_names["gold"]), _world.View.GetFact(_names["ore"]));
    }

    [TestMethod]
    public void GuardsTalkByThemselves()
    {
        EntityId guard = _world.Create(new NewEntity());
        _world.Attach(_hero, new Conversation(guard));
        Assert.AreEqual("speaker: Quiet night.", Step());
        for (int step = 0; step < 20; step++)
        {
            Step();
        }
        Assert.AreEqual("listener: Do not say that.", Show());
    }

    // As a game does that ships its talks without the compiler.
    private void LoadWrittenTalks()
    {
        YarnCompilerOptions options = new() { Names = _setup.Facts, Commands = _setup.Commands, FindDefinition = _setup.Content.Find };
        using MemoryStream written = new();
        YarnCompiler.Compile(_setup.Files, "talks", options, [])!.Write(written);
        written.Position = 0;
        _script.Load(YarnTalks.Read(written));
    }

    private void Talk(string node, bool stopsWorld)
    {
        _world.Attach(_hero, new Conversation(_smith) { Node = node });
        for (int step = 0; step < 12; step++)
        {
            Step();
        }
        Assert.AreEqual(stopsWorld, View()!.Settings.StopsWorld);
    }

    private string Next(int? answer = null)
    {
        ConversationView view = View()!;
        _world.Request(_conversations.GoOn, answer is { } number ? view.Answer(number) : view.GoOn());
        return Step();
    }

    // Saves and loads the world after each step.
    private string Step()
    {
        _world.Step();
        Take(_world);
        return Show();
    }

    // Goes on with a copy of a world.
    private void Take(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (System.Text.Json.Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
        _world.ThrowsOnRuleError = true;
        QuestLog.Begin(_world);
    }

    private ConversationView? View() =>
        _conversations.TryFind(_world.View, _hero, out EntityId talk) && _conversations.TryGetView(_world.View, talk, out ConversationView? view)
            ? view
            : null;

    private string Show() => View()?.Waits switch
    {
        LinePause { Line: var line } => $"{line.Speaker}: {line.Text}",
        ChoicePause choice => string.Join(" | ", choice.Answers.Select(answer =>
            answer.Line.Id.Split('_')[^1] + (answer.IsOpen ? "" : " closed:" + answer.WhyClosed)).Select(name => name.Replace("buy", "sword", StringComparison.Ordinal))),
        CommandPause command => "command " + command.Name,
        _ => "over",
    };

    private sealed record Item(DefinitionId Id) : IDefinition;

    private sealed record Gold(float Amount) : QuestReward;

    private sealed record Shop : RuleParameters;

    private sealed class ShopRule(FactDefinition visits) : Rule<Shop>, IReactTo<Attached>
    {
        private readonly FactDefinition _visits = visits;

        public void React(RuleContext rule, in Attached happened) => rule.SetFact(new SetFact(_visits, rule.World.GetFact(_visits) + 1));
    }

    private sealed record Purchase(float Price) : RuleParameters;

    private sealed class PurchaseRule(FactDefinition gold) : Rule<Purchase>, IReactTo<Attached>
    {
        private readonly FactDefinition _gold = gold;

        public void React(RuleContext rule, in Attached happened) =>
            rule.SetFact(new SetFact(_gold, rule.World.GetFact(_gold) - Parameters(rule).Price)).Then((rule, _) => rule.End());
    }

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }
}
