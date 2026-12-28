// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Globalization;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks;

/// <summary>Content of the size of a large game, made up from a seed: people and items that inherit in up to five steps, loot tables that draw from others, many attributes, facts and roles, and
/// levels with triggers, scenes and people who differ from their definition.</summary>
internal static class LargeContent
{
    private const int People = 8000;
    private const int Items = 2000;
    private const int Attributes = 300;
    private const int AttributesOfOne = 6;
    private const int Facts = 400;
    private const int Roles = 20;
    private const int Tables = 1000;
    private const int Regions = 100;
    private const int ThingsOfOne = 100;
    private const int VolumesOfOne = 20;
    private const int TriggersOfOne = 100;
    private const int ScenesOfOne = 10;

    // The first of each step of the people who inherit. Whoever is of a step has a parent of the one before.
    private static readonly int[] Steps = [0, 10, 60, 300, 1200, 4000, People];

    /// <param name="faults">What is wrong with it, for a list of problems.</param>
    /// <param name="seed">What it is made up from.</param>
    public static MemoryContentFiles Make(MadeUpFaults faults = MadeUpFaults.None, int seed = 1)
    {
        Random random = new(seed);
        MemoryContentFiles files = new()
        {
            ["facts/all.json"] = List(Enumerable.Range(0, Facts).Select(static index => $$"""{ "id": "fact_{{index}}", "type": "number", "of": "actor" }""").Append("""{ "id": "told", "type": "number" }""")),
            ["attributes/all.json"] = List(Enumerable.Range(0, Attributes).Select(index => AttributeOf(index, random))),
            ["abilities/all.json"] = """[{ "id": "hit", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.4, "recovery": 0.5, "do": [{ "strike": {} }] }]""",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "main_hand": "hand", "off_hand": "hand", "head": "head", "body": "body" } }]""",
            ["entities/people.json"] = List(Enumerable.Range(0, People).Select(index => PersonOf(index, random, faults))),
            ["entities/items.json"] = List(Enumerable.Range(0, Items).Select(index => ItemOf(index, random, faults))),
            ["moods/all.json"] = """[{ "id": "anger", "raisedBy": [{ "on": "threat", "to": "threat" }], "stages": [{ "at": 30, "status": "angry" }] }]""",
            ["statuses/all.json"] = """[{ "id": "angry", "seconds": 6, "gives": { "target": { "rule": "ai:forced-target" } } }]""",
            ["loot/all.json"] = List(Enumerable.Range(0, Tables).Select(index => TableOf(index, random, faults))),
        };
        for (int region = 0; region < Regions; region++)
        {
            int number = region;
            files[$"pieces/r{region}.json"] = List(Enumerable.Range(0, 14).Select(piece => string.Create(
                CultureInfo.InvariantCulture, $$"""{ "id": "r{{number}}_{{piece}}", "min": [{{number * 20}}, -1, {{piece * 20}}], "max": [{{(number * 20) + 20}}, 6, {{(piece * 20) + 20}}] }""")));
            files[$"levels/r{region}.json"] = List(Enumerable.Range(0, ThingsOfOne).Select(thing => ThingOf(number, thing, random, faults)));
            files[$"triggers/r{region}.json"] = List(Enumerable.Range(0, TriggersOfOne).Select(trigger => TriggerOf(number, trigger, random)));
            files[$"scenes/r{region}.json"] = List(Enumerable.Range(0, ScenesOfOne).Select(scene => SceneOf(number, scene, random)));
        }
        return files;
    }

    /// <summary>Loads and checks it all, as a game does when it starts.</summary>
    public static RuleSchema Build(IContentFiles files) => Prepare(files).TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) ? schema
        : throw new InvalidOperationException($"The large content has {problems.Count} problems: " + string.Join('\n', problems.Take(10)));

    /// <summary>A game that would load it.</summary>
    public static GameSetup Prepare(IContentFiles files)
    {
        GameSetup setup = new(files);
        for (int role = 0; role < Roles; role++)
        {
            setup.Facts.AddRole($"role_{role}");
        }
        RuleSchemaBuilder rules = setup.Rules;
        Life life = null!;
        TellOperation<Said> say = new(static said => said.World);
        rules.AddOperation("say", say);
        setup.Commands.Add("say", [CommandParameter.Text("text")], say, static call => new Said(call.World.Entity, call.GetText("text")));
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddVolumes(new VolumeOptions());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings { LeastProgressMeters = 0.05f, WaitSeconds = 1, ForceSeconds = 1, StallSeconds = 4, BlockedSeconds = 10, ArrivalMeters = 0.05f, NearGoalMeters = 0.5f, NearGoalSeconds = 1 },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        rules.AddItems(new ItemOptions());
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        rules.AddFormations(new FormationOptions());
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        life = rules.AddLife(attributes.AsValue<FullLife>("attribute_0", static question => question.Of));
        setup.AddEquipment(entities);
        setup.AddHarmBonuses(life);
        setup.AddOrderCommands(orders);
        Levels levels = setup.AddLevels(entities, pieces: setup.AddPieces());
        setup.AddClocks();
        setup.AddTriggers(new TriggerOptions { Levels = levels });
        setup.AddScenes(new SceneOptions { Levels = levels });
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, one, other) => one != other },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = static (_, _, _) => true });
        Brains brains = setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = static (_, _, _) => true,
            Abilities = abilities,
            GetLeash = static (_, _) => 10,
            IgnoreSeconds = 2,
        });
        setup.AddMoods(brains, setup.AddStatuses());
        return setup;
    }

    private static string AttributeOf(int index, Random random) =>
        index == 0 ? """{ "id": "attribute_0", "is": 100, "least": 1 }"""
        : index % 3 == 0 ? $$"""{ "id": "attribute_{{index}}", "is": "attribute_{{random.Next(index)}} * 0.5 + {{random.Next(20)}}", "least": 0 }"""
        : $$"""{ "id": "attribute_{{index}}", "is": {{random.Next(50)}} }""";

    private static string PersonOf(int index, Random random, MadeUpFaults faults)
    {
        int step = Array.FindLastIndex(Steps, first => first <= index);
        string parent = step == 0 ? $"{Body(index)}, \"rules\": {RulesOf(random)}" : $"\"inherits\": \"person_{random.Next(Steps[step - 1], Steps[step])}\"";
        string more = step == 0 ? "" : random.Next(3) switch
        {
            0 => $$""", "rules": { "sight": { "range": {{random.Next(10, 30)}} } }""",
            1 => $$""", "rules": { "gift": { "rule": "attributes:change", "of": "attribute_{{random.Next(Attributes)}}", "add": {{random.Next(1, 9)}} } }""",
            _ => "",
        };
        string facts = string.Join(", ", Enumerable.Range(0, random.Next(4)).Select(place => $"\"fact_{(place * 4) + random.Next(4)}\": {random.Next(10)}"));
        string held = faults == MadeUpFaults.Check && index % 211 == 0 ? $"{{ \"item\": \"person_{random.Next(People)}\" }}"
            : index % 4 == 0 ? "" : index % 4 == 1 ? $$"""{ "table": "table_{{random.Next(Tables)}}" }""" : $$"""{ "item": "item_{{random.Next(Items)}}" }""";
        string drops = index % 5 < 2 ? "" : $", \"drops\": [{{ \"table\": \"table_{random.Next(Tables)}\" }}]";
        string wrong = faults == MadeUpFaults.Finish && step > 0 && index % 307 == 5 ? ", \"body\": null" : "";
        return $$"""
            { "id": "person_{{index}}", {{parent}}{{more}}, "attributes": { {{ValuesOf(random, AttributesOfOne)}} }, "facts": { {{facts}} },
              "weapon": { "harm": [{ "kind": "blunt", "least": "{{random.Next(1, 5)}} + attribute_1 * 0.1", "most": "{{random.Next(5, 9)}} + attribute_1 * 0.2" }] }, "holds": [{{held}}]{{drops}}{{wrong}} }
            """;
    }

    private static string Body(int kin) => $$"""
        "marks": ["people", "kin_{{kin}}"], "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human"
        """;

    private static string RulesOf(Random random) => $$"""
        {
            "sight": { "rule": "ai:sight", "range": {{random.Next(10, 30)}}, "angle": 2.4, "near": 4 },
            "anger": { "rule": "ai:mood", "mood": "anger" },
            "brain": { "rule": "ai:brain", "period": 0.5, "choices": [{ "choice": "ai:abilities", "within": 20 }, { "choice": "ai:keep-near", "distance": 6, "speed": 3 }] },
            "knows": { "rule": "abilities:known", "abilities": ["hit"] } }
        """;

    // Two of three are written as text, of which most are plain numbers. What a formula reads stands before it, so there is no circle.
    private static string ValuesOf(Random random, int count) =>
        string.Join(", ", Enumerable.Range(0, Attributes).OrderBy(_ => random.Next()).Take(count).Select(of => $"\"attribute_{of}\": " + (
            random.Next(3) == 0 ? $"{random.Next(200)}"
            : random.Next(5) > 0 || of < 2 ? $"\"{random.Next(200)}\""
            : $"\"{random.Next(20)} + attribute_{random.Next(of)} * 0.{random.Next(1, 10)}\"")));

    private static string ItemOf(int index, Random random, MadeUpFaults faults)
    {
        string slot = faults == MadeUpFaults.Finish && index % 40 == 0 ? "tail" : "hand";
        string reads = faults == MadeUpFaults.Finish && index % 44 == 1 ? $"\"target.fact_{random.Next(Facts)} + 1\"" : $"{random.Next(1, 9)}";
        string more = (index % 4) switch
        {
            0 => $$""", "takes": { "{{slot}}": 1 }, "weapon": { "harm": [{ "kind": "sharp", "least": "{{random.Next(1, 9)}} + attribute_1 * 0.1", "most": "{{random.Next(9, 20)}} + attribute_1 * 0.2" }] }""",
            1 => $$""", "takes": { "head": 1 }, "rules": { "change": { "rule": "attributes:change", "of": "attribute_{{random.Next(Attributes)}}", "add": {{reads}} } }""",
            _ => "",
        };
        return $$"""{ "id": "item_{{index}}", "isItem": true, "marks": ["goods_{{random.Next(30)}}"]{{more}} }""";
    }

    // A quarter of them each draws from the quarter before, so that some lead on in four steps.
    private static string TableOf(int index, Random random, MadeUpFaults faults)
    {
        int quarter = index * 4 / Tables;
        IEnumerable<string> entries = Enumerable.Range(0, random.Next(3, 6)).Select(entry =>
            quarter > 0 && entry < 2 ? $"{{ \"table\": \"table_{random.Next((quarter - 1) * Tables / 4, quarter * Tables / 4)}\", \"weight\": {random.Next(1, 5)} }}"
            : $"{{ \"item\": \"item_{random.Next(Items)}\", \"amount\": {{ \"least\": 1, \"most\": {random.Next(1, 4)} }} }}");
        string? wrong = faults != MadeUpFaults.Check ? null : (index % 97) switch
        {
            3 => $"{{ \"item\": \"person_{random.Next(People)}\" }}",
            4 => $"{{ \"table\": \"table_{index}\" }}",
            _ => null,
        };
        return $$"""{ "id": "table_{{index}}", "pools": [{ "chance": 0.5, "entries": [{{string.Join(", ", wrong is null ? entries : entries.Append(wrong))}}] }] }""";
    }

    private static string ThingOf(int region, int thing, Random random, MadeUpFaults faults)
    {
        string what = thing < VolumesOfOne ? """ "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } } """ : $"\"what\": \"person_{random.Next(People)}\"" + (thing % 2 == 0 ? $", \"rules\": {{ \"sight\": {{ \"range\": {random.Next(10, 30)} }} }}" : "");
        double z = faults == MadeUpFaults.Finish && thing == 50 ? 900 : 1 + (random.NextDouble() * 200);
        return string.Create(CultureInfo.InvariantCulture, $$"""{ "id": "t{{region}}_{{thing}}", {{what}}, "at": [{{(region * 20) + 1 + (random.NextDouble() * 18):F2}}, 0, {{z:F2}}] }""");
    }

    private static string TriggerOf(int region, int trigger, Random random) => $$"""
        { "id": "trigger_{{region}}_{{trigger}}", "on": [{ "entered": "t{{region}}_{{random.Next(VolumesOfOne)}}" }], "when": "told < {{random.Next(1, 100)}}", "times": 1,
          "do": [{ "command": "say", "text": "x" }, { "sets": [{ "fact": "told", "add": 1 }] }, { "command": "play", "scene": "scene_{{region}}_{{random.Next(ScenesOfOne)}}" }] }
        """;

    private static string SceneOf(int region, int scene, Random random)
    {
        string one = $"t{region}_{random.Next(VolumesOfOne, 60)}", other = $"t{region}_{random.Next(60, ThingsOfOne)}";
        string To() => $"t{region}_{random.Next(VolumesOfOne)}";
        return $$"""
            { "id": "scene_{{region}}_{{scene}}", "roles": { "{{one}}": {}, "{{other}}": {} },
              "steps": [
                { "all": [{ "command": "walk", "who": "{{one}}", "to": "{{To()}}", "speed": 3 }, { "command": "walk", "who": "{{other}}", "to": "{{To()}}", "speed": 3 }] },
                { "command": "say", "text": "here" },
                { "if": "told > {{random.Next(9)}}", "then": [{ "command": "say", "text": "yes" }], "else": [{ "command": "say", "text": "no" }] },
                { "command": "walk", "who": "{{one}}", "to": "{{To()}}", "speed": 3 },
                { "sets": [{ "fact": "told", "add": 1 }] }
              ] }
            """;
    }

    private static string List(IEnumerable<string> entries) => "[\n" + string.Join(",\n", entries) + "\n]";

    private readonly record struct Said(EntityId World, string Text);
}

/// <summary>Which faults a <see cref="LargeContent"/> has, by the stage in which they are found. Those of one stage hide those of the next.</summary>
internal enum MadeUpFaults
{
    None,
    Check,
    Finish,
}
