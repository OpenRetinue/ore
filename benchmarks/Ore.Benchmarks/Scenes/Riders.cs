// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>Eight platforms beside a floor, each with ground of its own and an eighth of the people. Three go out and back, two rise and sink, one turns by a quarter, and two stay at their stop. They
/// leave one after the other, and again every few seconds. On three of them people stand, on three they walk about among crates, on one a leader walks with a formation, and on one two sides fight,
/// where <see cref="Replenish"/> puts somebody new in the place of each that fell. Crates, items and volumes ride along.</summary>
public sealed class Riders : IScene
{
    private const string Level = "quay";
    private const string Aside = "aside";
    private const string Home = "home";
    private const int Decks = 8;
    private const int HalfDeck = 6;
    private const int RideSteps = 100;
    private const int RoundSteps = 160;
    private const int StepsBetweenDepartures = 25;
    private const int WalkEverySteps = 60;
    private const int LeadEverySteps = 40;
    private const int InFormation = 8;

    // The box on each deck begins 10 cm below its floor.
    private const string DeckVolume = """{ "shape": { "kind": "box", "size": [12, 2.2, 12], "facing": 0 }, "offset": [0, 1, 0] }""";

    private const string Skills = """
        [{ "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.4, "repeats": true,
           "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 14 }] } }] }]
        """;

    private const string Entities = """
        [{ "id": "crate", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 }, "offset": [0, 0.5, 0] }, "rules": { "blocks": { "rule": "things:blocks", "sight": false } } },
         { "id": "lantern", "volume": { "shape": { "kind": "box", "size": [3, 2, 3], "facing": 0 }, "offset": [0, 1, 0] } },
         { "id": "nail", "isItem": true, "stack": 20 }]
        """;

    // The turntable stands off the floor, so that its corners pass beside it.
    private static readonly Deck[] Plan =
    [
        new("ferry", Crowd.Stands, new(56, 0, -36), new(76, 0, -36), HasCrates: true, HasItems: true),
        new("barge", Crowd.Walks, new(56, 0, -12), new(76, 0, -12), HasCrates: true),
        new("raft", Crowd.Follows, new(56, 0, 12), new(76, 0, 12), HasLanterns: true),
        new("lift", Crowd.Stands, new(-56, 0, -36), new(-56, 6, -36), HasItems: true, HasLanterns: true),
        new("hoist", Crowd.Fights, new(-56, 0, -12), new(-56, 6, -12)),
        new("turntable", Crowd.Walks, new(-60, 0, 12), new(-60, 0, 12), HasCrates: true, HasLanterns: true) { Turns = true },
        new("pontoon", Crowd.Walks, new(56, 0, 36), null, HasCrates: true),
        new("stage", Crowd.Stands, new(-56, 0, 36), null, HasCrates: true, HasItems: true, HasLanterns: true),
    ];

    // Where the crates of a deck stand on it.
    private static readonly (int X, int Z)[] CratesAt = [(0, 0), (0, 3), (0, -3)];

    private static readonly Vector2[] Corners = [new(2.5f, 2.5f), new(-2.5f, 2.5f), new(-2.5f, -2.5f), new(2.5f, -2.5f)];

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly BepuSolidGround _ground;
    private readonly Random _random;
    private readonly Life _life;
    private readonly Mechanisms _mechanisms;
    private readonly KnownAbilities _knows;
    private readonly FlagKind[] _sides;
    private readonly EntityId[] _decks = new EntityId[Decks];
    private readonly List<EntityId>[] _crowds = [.. Enumerable.Range(0, Decks).Select(static _ => new List<EntityId>())];
    private readonly List<EntityId> _fallen = [];
    private int _steps;

    private Riders(World world, BepuSpatialIndexProvider indexes, BepuSolidGround ground, Life life, Mechanisms mechanisms, KnownAbilities knows, FlagKind[] sides, int seed)
    {
        (World, _indexes, _ground, _life, _mechanisms, _knows, _sides, _random) = (world, indexes, ground, life, mechanisms, knows, sides, new Random(seed));
        world.Events.Listen<Died>(died => _fallen.Add(died.Event.Who));
        world.Events.Listen<Attacked>(attacked => Count("blow on the way", attacked.Event.Outcome.Context.Target));
    }

    private enum Crowd
    {
        Stands,
        Walks,
        Follows,
        Fights,
    }

    public World World { get; }

    /// <summary>How often each thing happened on a platform on its way for which the scene is made.</summary>
    public Dictionary<string, int> Outcomes { get; } = new() { ["walk on the way"] = 0, ["follower on the way"] = 0, ["blow on the way"] = 0, ["new on the way"] = 0 };

    public static Riders Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Skills, ["entities/all.json"] = Entities, [$"levels/{Level}.json"] = CreateLevel() });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind[] sides = [rules.States.AddFlag("red"), rules.States.AddFlag("blue")];
        Life life = rules.AddLife(new StandardLife());
        rules.AddMovement(SceneParts.Movement);
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        rules.AddRule(TurntableRule.Name, 1, new TurntableRule());
        Mechanisms mechanisms = setup.AddMechanisms();
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        rules.AddFormations(new FormationOptions());
        EntityDefinitions entities = setup.AddEntities();
        bool Hostile(WorldView world, EntityId one, EntityId other) =>
            world.Exists(one) && world.Exists(other) && ((world.Has(one, sides[0]) && world.Has(other, sides[1])) || (world.Has(one, sides[1]) && world.Has(other, sides[0])));
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            Alarms = static (_, _, _) => false,
        });
        setup.AddBrain(new BrainOptions { Life = life, Awareness = awareness, Orders = orders, IsHostile = Hostile, Abilities = abilities });
        Levels levels = setup.AddLevels(entities);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the riders has problems: " + string.Join(" ", problems));
        }
        Dictionary<ulong, NavigationStop> stops = new(levels.FindStops(Level));
        BepuSolidGround ground = new();
        ground.Add(1, [.. SceneParts.FloorGeometry.Vertices], [.. SceneParts.FloorGeometry.Triangles], default, Quaternion.Identity);
        foreach (Deck platform in Plan)
        {
            if (platform.Turns)
            {
                stops.Add(1, TurntableRule.CreateStop("along", platform.At, 0));
                stops.Add(2, TurntableRule.CreateStop("across", platform.At, MathF.PI / 2));
            }
            else
            {
                ground.Add(Levels.KeyOfDeck(new(platform.Name)), TurntableRule.Corners, [0, 1, 2, 0, 2, 3], platform.At, Quaternion.Identity);
            }
        }
        BepuSpatialIndexProvider indexes = new();
        World world = new(
            schema, SceneParts.TicksPerSecond, (ulong)seed,
            navigator: new DotRecastNavigator(NavigationMesh.Build(SceneParts.FloorGeometry with { Stops = stops, PreparedObstacles = FindCrates(levels) }, new NavigationMeshSettings())),
            avoidance: new DotRecastAvoidance(1f / SceneParts.TicksPerSecond),
            physics: new(new SolidObstacles(ground), indexes));
        KnownAbilities knows = new([new DefinitionReference<AbilityDefinition>(abilities.Find(new("blow"))!)]);
        Riders riders = new(world, indexes, ground, life, mechanisms, knows, sides, seed);
        levels.Create(world, Level);
        int turntable = Array.FindIndex(Plan, static deck => deck.Turns);
        riders._decks[turntable] = world.Create(new NewEntity { Volume = new(VolumeShape.Box(TurntableRule.Size), Plan[turntable].At + Vector3.UnitY), Rules = [new Turntable(turntable * StepsBetweenDepartures)] });
        world.Land();
        for (int deck = 0; deck < Decks; deck++)
        {
            if (deck != turntable && !world.View.TryFind(new DefinitionId(Plan[deck].Name), out riders._decks[deck]))
            {
                throw new InvalidOperationException($"The level has no {Plan[deck].Name}.");
            }
            riders.Fill(deck, people / Decks);
        }
        world.Land();
        return riders;
    }

    public void Dispose()
    {
        _indexes.Dispose();
        _ground.Dispose();
    }

    public void Replenish()
    {
        World.Events.Deliver();
        ReplaceFallen();
        _steps++;
        for (int deck = 0; deck < Decks; deck++)
        {
            Depart(deck);
            Direct(deck);
        }
    }

    // The turntable goes by a rule of its own, at the same pace.
    private void Depart(int deck)
    {
        int step = _steps - (deck * StepsBetweenDepartures);
        if (Plan[deck] is { To: not null, Turns: false } && step >= 0 && step % RoundSteps == 0)
        {
            World.Request(_mechanisms.Move, new MoveMechanism(_decks[deck], step / RoundSteps % 2 == 0 ? Aside : Home));
        }
    }

    private void Direct(int deck)
    {
        List<EntityId> crowd = _crowds[deck];
        if (Plan[deck].Crowd == Crowd.Follows)
        {
            if (_steps % LeadEverySteps == 0)
            {
                Send(crowd[0], deck, Corners[_steps / LeadEverySteps % Corners.Length], 2);
            }
            for (int index = 1; index < Math.Min(InFormation, crowd.Count); index++)
            {
                CountWalk("follower on the way", crowd[index]);
            }
        }
        else if (Plan[deck].Crowd == Crowd.Walks)
        {
            for (int index = 0; index < crowd.Count; index++)
            {
                CountWalk("walk on the way", crowd[index]);
                if ((_steps + (index * 7)) % WalkEverySteps == 0)
                {
                    // The crates stand in the middle, from one side to the other.
                    float x = 1.2f + (_random.NextSingle() * 4);
                    Send(crowd[index], deck, new(_random.Next(2) == 0 ? x : -x, (_random.NextSingle() - 0.5f) * 10), 3);
                }
            }
        }
    }

    private void Send(EntityId who, int deck, Vector2 to, float speed) => World.Attach(who, new MoveTo(new Walk(PlaceOn(deck, to), speed)));

    private void CountWalk(string what, EntityId who)
    {
        if (World.View.TryGetWalk(who, out CurrentWalk walk) && walk.WaitsFor == WalkWait.Nothing)
        {
            Count(what, who);
        }
    }

    private void Count(string what, EntityId who)
    {
        if (World.View.TryGetPlatform(who, out _))
        {
            Outcomes[what]++;
        }
    }

    private void Fill(int deck, int people)
    {
        Deck platform = Plan[deck];
        EntityId group = platform.Crowd == Crowd.Follows
            ? World.Create(new NewEntity { IsGroup = true, Rules = [new Formation([.. Enumerable.Range(0, InFormation - 1).Select(static place => new FormationPlace((place % 3 - 1) * 1.2f, 1.2f * (1 + (place / 3))))])] })
            : default;
        int inARow = (int)MathF.Ceiling(MathF.Sqrt(people));
        for (int index = 0; index < people; index++)
        {
            Vector2 at = (new Vector2(index % inARow, index / inARow) * (9.6f / Math.Max(1, inARow - 1))) - new Vector2(4.8f);
            if (platform.Crowd == Crowd.Fights)
            {
                AddFighter(deck, index % 2);
            }
            else if (platform.Crowd == Crowd.Follows && index < InFormation)
            {
                EntityId who = Add(deck, at, [], index == 0 ? [] : [new Brain([new KeepNear(1, 3)]) { ReactionSeconds = 0.2f }]);
                World.Attach(who, new Member(group));
                if (index == 0)
                {
                    World.SetLeader(new SetLeader(group, who));
                }
            }
            else
            {
                // Whoever does not follow stands at the rail.
                Add(deck, platform.Crowd == Crowd.Follows ? new(-5 + ((index - InFormation) * 10f / Math.Max(1, people - InFormation - 1)), 5.2f) : at, [], []);
            }
        }
    }

    private void ReplaceFallen()
    {
        for (int index = 0; index < _fallen.Count; index++)
        {
            EntityId who = _fallen[index];
            int side = World.View.Has(who, _sides[0]) ? 0 : 1;
            int deck = Array.FindIndex(_crowds, crowd => crowd.Contains(who));
            _crowds[deck].Remove(who);
            World.Remove(who);
            _fallen[index] = AddFighter(deck, side);
        }
        World.Land();
        foreach (EntityId who in _fallen)
        {
            Count("new on the way", who);
        }
        _fallen.Clear();
    }

    private EntityId AddFighter(int deck, int side)
    {
        Vector2 at = new((side == 0 ? -1 : 1) * (2 + (_random.NextSingle() * 3)), (_random.NextSingle() - 0.5f) * 10);
        return Add(deck, at, [_sides[side].AsValue()], [new Sight(15) { Near = 3 }, _knows, new Brain([new UseAbilities()]) { ReactionSeconds = 0.2f, ReactionSpreadSeconds = 0.2f }]);
    }

    private EntityId Add(int deck, Vector2 at, StateValue[] states, RuleParameters[] rules)
    {
        EntityId who = World.Create(new NewEntity { States = [_life.WithFull(), .. states], Body = new CylinderShape(0.4f, 1.8f), Place = PlaceOn(deck, at), Rules = rules });
        _crowds[deck].Add(who);
        return who;
    }

    // From the middle of the space on the deck, which is a metre above the floor.
    private NavigationPlace PlaceOn(int deck, Vector2 at) => World.View.TryGetKeptPlace(new KeptPlace(_decks[deck], new Vector3(at.X, -1, at.Y)), out NavigationPlace place)
        ? place
        : throw new InvalidOperationException($"The {Plan[deck].Name} is gone.");

    // The level knows only where they stand at first. At the other stop the ground would be built again each time, which would hide all else.
    private static Dictionary<ulong, NavigationObstacle> FindCrates(Levels levels)
    {
        Dictionary<ulong, NavigationObstacle> found = new(levels.FindObstacles(Level));
        // The turntable has the first two for its stops.
        ulong key = 2;
        foreach (Deck platform in Plan.Where(static platform => platform is { HasCrates: true, To: not null }))
        {
            foreach (NavigationObstacle crate in CratesOn(platform.Turns ? MathF.PI / 2 : 0))
            {
                found.Add(++key, crate with { Center = crate.Center + platform.To!.Value });
            }
        }
        return found;
    }

    private static IEnumerable<NavigationObstacle> CratesOn(float facing) =>
        CratesAt.Select(at => new NavigationObstacle(Vector3.Transform(new(at.X, 0.5f, at.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing)), Vector3.One, facing));

    private static string CreateLevel()
    {
        List<string> things = [];
        foreach (Deck platform in Plan)
        {
            if (!platform.Turns)
            {
                // One that stays has a second position all the same, since a platform needs one.
                Vector3 aside = platform.To ?? platform.At with { Y = 20 };
                things.Add($$"""
                    { "id": "{{platform.Name}}", "at": [{{platform.At.X}}, 0, {{platform.At.Z}}], "volume": {{DeckVolume}}, "rules": {
                      "mechanism": { "rule": "things:mechanism", "positions": ["{{Home}}", "{{Aside}}"], "seconds": {{RideSteps / SceneParts.TicksPerSecond}} },
                      "platform": { "rule": "things:platform", "stops": { "{{Aside}}": { "at": [{{aside.X}}, {{aside.Y}}, {{aside.Z}}], "joins": false } }, "easing": "inOut" } } }
                    """);
            }
            Place("crate", platform.HasCrates, CratesAt);
            Place("nail", platform.HasItems, (3, 0), (3, 3), (-3, 0), (-3, 3), (3, -3), (-3, -3));
            Place("lantern", platform.HasLanterns, (3, 3), (-3, -3));

            void Place(string what, bool isThere, params (int X, int Z)[] at)
            {
                for (int index = 0; isThere && index < at.Length; index++)
                {
                    things.Add($$"""{ "id": "{{platform.Name}}_{{what}}{{index}}", "what": "{{what}}", "at": [{{platform.At.X + at[index].X}}, 0, {{platform.At.Z + at[index].Z}}] }""");
                }
            }
        }
        return $"[{string.Join(',', things)}]";
    }

    /// <param name="Name">Its name in the level.</param>
    /// <param name="Crowd">What those on it do.</param>
    /// <param name="At">Where its floor is at first.</param>
    /// <param name="To">Where it goes, or null if it stays.</param>
    private sealed record Deck(string Name, Crowd Crowd, Vector3 At, Vector3? To, bool HasCrates = false, bool HasItems = false, bool HasLanterns = false)
    {
        public bool Turns { get; init; }
    }

    private sealed record Turntable(int FirstStep) : RuleParameters;

    private sealed class TurntableRule : Rule<Turntable>, IRunEachStep, IOpenGround
    {
        public const string Name = "riders:turntable";

        public static readonly Vector3 Size = new(2 * HalfDeck, 2.2f, 2 * HalfDeck);

        public static readonly Vector3[] Corners = [new(-HalfDeck, 0, -HalfDeck), new(-HalfDeck, 0, HalfDeck), new(HalfDeck, 0, HalfDeck), new(HalfDeck, 0, -HalfDeck)];

        public StepPhase Phase => StepPhase.RunningOrders;

        public static NavigationStop CreateStop(string name, Vector3 at, float yaw) =>
            new() { Name = name, Vertices = Corners, Triangles = [0, 1, 2, 0, 2, 3], Position = at, YawRadians = yaw, Joins = false, PreparedObstacles = [.. CratesOn(0)] };

        public void Run(RuleContext rule)
        {
            (long round, long step) = Math.DivRem(rule.World.Tick - Parameters(rule).FirstStep, RoundSteps);
            if (step is > 0 and <= RideSteps)
            {
                float share = step / (float)RideSteps;
                rule.MovePlatform(new(rule.Owner, rule.World.GetVolume(rule.Owner).Position, MathF.PI / 2 * (round % 2 == 0 ? share : 1 - share)) { HasArrived = step == RideSteps });
            }
        }

        public ulong? GetOpenGround(RuleAnswer rule) => rule.World.IsOnTheWay(rule.Owner) ? null : rule.World.GetVolume(rule.Owner).Shape.Facing < MathF.PI / 4 ? 1UL : 2UL;
    }
}
