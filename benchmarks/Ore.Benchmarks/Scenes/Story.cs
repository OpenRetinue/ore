// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Dialogue;
using Ore.Dialogue.YarnSpinner.Compiler;
using Ore.Narrative.Quests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A story that goes on: quests that count what happens and facts that change, pairs of people whom levers set to walk to and fro and
/// speak in scenes again and again, and an elder who talks to the hero whenever the talk is over.</summary>
public sealed class Story : IScene
{
    private const int StepsBetweenLevers = 10;
    private const int StepsBetweenTalks = 600;
    private const int TalkStartsAt = 150;

    private const string Entities = """
        [
          { "id": "man", "body": { "radius": 0.3, "height": 1.8 } },
          { "id": "lever" }
        ]
        """;

    private const string Talk = """
        title: Elder
        seconds_per_line: 0.5
        ---
        Elder: Welcome, traveller. #line:welcome
        <<if $kills > 100>>
        Elder: You have been busy. #line:busy
        <<else>>
        Elder: There is work to do. #line:work
        <<endif>>
        <<if $met>>
        Elder: We have met. #line:met
        <<endif>>
        Elder: Farewell. #line:farewell
        ===
        """;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Conversations _talks;
    private readonly LevelScenes _scenes;
    private readonly TellOperation<Signal> _signals;
    private readonly FactDefinition _kills;
    private readonly FactDefinition _lit;
    private readonly EntityId _hero;
    private readonly EntityId _elder;
    private readonly DefinitionId[] _patrols;
    private readonly EntityId[] _levers;
    private int _steps;
    private int _count;

    private Story(
        World world,
        BepuSpatialIndexProvider indexes,
        Conversations talks,
        LevelScenes scenes,
        TellOperation<Signal> signals,
        FactNames names,
        EntityId hero,
        EntityId elder,
        int pairs)
    {
        (World, _indexes, _talks, _scenes, _signals, _hero, _elder) = (world, indexes, talks, scenes, signals, hero, elder);
        _kills = names["kills"];
        _lit = names["lit"];
        _patrols = [.. Enumerable.Range(0, pairs).Select(number => new DefinitionId("patrol_" + Number(number)))];
        _levers = [.. Enumerable.Range(0, pairs).Select(number => Find(world, "lever_" + Number(number)))];
    }

    public World World { get; }

    /// <summary>Makes the story for a number of people, who walk and speak in pairs.</summary>
    public static Story Create(int people, int seed = 1)
    {
        int pairs = Math.Max(1, people / 2);
        MemoryContentFiles files = new()
        {
            ["facts/all.json"] = """
                [
                  { "id": "told", "type": "flag" },
                  { "id": "lit", "type": "flag" },
                  { "id": "met", "type": "flag" },
                  { "id": "kills", "type": "number" },
                  { "id": "rounds", "type": "number" }
                ]
                """,
            ["entities/all.json"] = Entities,
            ["levels/story.json"] = Level(pairs),
            ["scenes/all.json"] = Scenes(pairs),
            ["triggers/all.json"] = Triggers(pairs),
            ["quests/all.json"] = Quests(pairs),
            ["talks/elder.yarn"] = Talk,
        };
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        Life life = rules.AddLife(new StandardLife());
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddOrderCommands(orders);
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        TellOperation<Said> say = new(static said => said.World);
        rules.AddOperation("say", say);
        setup.Commands.Add("say", [CommandParameter.Text("text")], say, static call => new Said(call.World.Entity, call.GetText("text")));
        QuestLog quests = setup.AddQuests();
        Conversations talks = setup.AddConversations(new ConversationOptions
        {
            Script = setup.AddYarnTalks("talks"),
            Orders = orders,
            FindNode = static (_, _, _) => "Elder",
        });
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions { GetStates = definition => definition.Body is null ? [] : [life.WithFull()] });
        Levels levels = setup.AddLevels(definitions);
        LevelTriggers triggers = setup.AddTriggers(new TriggerOptions { Levels = levels });
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = levels });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the story has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        EntityId group = world.Create(new NewEntity { IsGroup = true });
        EntityId hero = world.Create(new NewEntity
        {
            Body = new CylinderShape(0.3f, 1.8f),
            Place = new NavigationPlace(new Vector3(0, 0, 30)),
            States = [life.WithFull()],
            Rules = [new Member(group)],
        });
        levels.Create(world, "story");
        triggers.Begin(world);
        QuestLog.Begin(world);
        world.Land();
        EntityId elder = Find(world, "elder");
        Story story = new(world, indexes, talks, scenes, setup.Signals, setup.Facts, hero, elder, pairs);
        world.SetFact(new SetFact(setup.Facts["told"], 1));
        return story;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        _steps++;
        World.SetFact(new SetFact(_kills, ++_count));
        World.SetFact(new SetFact(_lit, _steps % 2));
        if (_steps % StepsBetweenLevers == 0)
        {
            for (int index = 0; index < _patrols.Length; index++)
            {
                if (!LevelScenes.IsOn(World.View, _patrols[index]))
                {
                    World.Request(_signals, new Signal(_levers[index], _hero));
                }
            }
        }
        if (_steps % StepsBetweenTalks == TalkStartsAt && !_talks.TryFind(World.View, _hero, out _))
        {
            World.Attach(_hero, new Conversation(_elder));
        }
    }

    private static EntityId Find(World world, string name) =>
        world.View.TryFind(new DefinitionId(name), out EntityId found) ? found : throw new InvalidOperationException($"The story has no '{name}'.");

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Level(int pairs)
    {
        StringBuilder text = new("[{ \"id\": \"elder\", \"what\": \"man\", \"at\": [0, 0, 28] }");
        for (int pair = 0; pair < pairs; pair++)
        {
            float z = -40 + (pair * 2.5f % 70);
            string id = Number(pair);
            string At(float x) => "[" + x.ToString(CultureInfo.InvariantCulture) + ", 0, " + z.ToString(CultureInfo.InvariantCulture) + "]";
            string box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";
            text.Append(",{ \"id\": \"captain_").Append(id).Append("\", \"what\": \"man\", \"at\": ").Append(At(-10)).Append(" }")
                .Append(",{ \"id\": \"guard_").Append(id).Append("\", \"what\": \"man\", \"at\": ").Append(At(10)).Append(" }")
                .Append(",{ \"id\": \"lever_").Append(id).Append("\", \"what\": \"lever\", \"at\": ").Append(At(0)).Append(" }")
                .Append(",{ \"id\": \"left_").Append(id).Append("\", ").Append(box).Append(", \"at\": ").Append(At(-6)).Append(" }")
                .Append(",{ \"id\": \"right_").Append(id).Append("\", ").Append(box).Append(", \"at\": ").Append(At(6)).Append(" }");
        }
        return text.Append(']').ToString();
    }

    private static string Scenes(int pairs) => "[" + string.Join(',', Enumerable.Range(0, pairs).Select(pair =>
    {
        string id = Number(pair);
        return $$"""
            { "id": "patrol_{{id}}", "roles": { "captain_{{id}}": {}, "guard_{{id}}": {} },
              "steps": [
                { "all": [
                  { "command": "walk", "who": "captain_{{id}}", "to": "left_{{id}}", "speed": 6 },
                  { "command": "walk", "who": "guard_{{id}}", "to": "right_{{id}}", "speed": 6 }
                ] },
                { "command": "say", "text": "here" },
                { "if": "lit", "then": [{ "command": "say", "text": "lit" }], "else": [{ "command": "say", "text": "dark" }] },
                { "all": [
                  { "command": "walk", "who": "captain_{{id}}", "to": "right_{{id}}", "speed": 6 },
                  { "command": "walk", "who": "guard_{{id}}", "to": "left_{{id}}", "speed": 6 }
                ] },
                { "sets": [{ "fact": "rounds", "add": 1 }] }
              ] }
            """;
    })) + "]";

    private static string Triggers(int pairs) => "[" + string.Join(',', Enumerable.Range(0, pairs).Select(pair =>
    {
        string id = Number(pair);
        return $$"""{ "id": "lever_{{id}}_plays", "on": [{ "signal": "lever_{{id}}" }], "do": [{ "command": "play", "scene": "patrol_{{id}}" }] }""";
    })) + "]";

    private static string Quests(int pairs) => "[" + string.Join(',', Enumerable.Range(0, pairs).Select(pair =>
    {
        string id = Number(pair);
        string tasks = string.Join(',', Enumerable.Range(1, 15).Select(step => $$"""{ "id": "t{{step}}", "when": "kills >= {{(5 * step) + pair}}" }"""));
        string after = string.Join(',', Enumerable.Range(1, 15).Select(step => $"\"t{step}\"").Append("\"rounds\""));
        return $$"""
            { "id": "hunt_{{id}}", "startsWhen": "told",
              "tasks": [{{tasks}}, { "id": "rounds", "count": "rounds", "to": 1000000000, "optional": true }],
              "outcomes": [{ "id": "done", "after": [{{after}}] }] }
            """;
    })) + "]";

    private readonly record struct Said(EntityId World, string Text);
}
