// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Loot;

/// <summary>A chest as a rule: it can be opened, so that somebody picks from it, and it can burst, so that everything falls out.</summary>
[TestClass]
public sealed partial class ChestTests
{
    private sealed record Thing(DefinitionId Id) : IDefinition;

    // Which thing an item is.
    private readonly record struct Kind(string Of);

    private readonly record struct Open(EntityId Chest, EntityId By);

    // Only says that somebody opened it. What that means is up to the rules of whatever was opened.
    private sealed class OpenOperation : Operation<Open, Open>
    {
        protected internal override void Describe(in Open request, OperationScope scope)
        {
            scope.AddTarget(request.Chest);
            scope.SetSource(request.By);
        }

        protected internal override Open Resolve(in Open request, OperationRolls rolls) => request;

        protected internal override void Apply(in Open request, in Open outcome, OperationChanges changes)
        {
        }

        protected internal override void Tell(in Open request, in Open outcome, OperationEvents events) => events.Tell(outcome);
    }

    private sealed record Chest(DefinitionReference<LootTable<Thing>> Table) : RuleParameters;

    private readonly record struct ChestState(bool IsDrawn);

    private sealed class ChestRule(StateKind<Kind> kind, List<int> draws)
        : Rule<Chest, ChestState>, IReactTo<Open>, IReactTo<Died>, IFormulaScope
    {
        private const float ChestRadius = 0.5f;
        private const float Spacing = 0.4f;

        private readonly StateKind<Kind> _kind = kind;
        private readonly List<int> _draws = draws;

        public float ValueOf(int variable) => 0;

        public void React(RuleContext rule, in Open happened)
        {
            foreach (Thing thing in DrawOnce(rule))
            {
                rule.Create(CreateThing(thing, new NewItem(rule.Owner)), Lasts.ByItself);
            }
        }

        public void React(RuleContext rule, in Died happened)
        {
            List<EntityId> held = [];
            rule.World.FindHeld(rule.Owner, held);
            List<Thing> drawn = DrawOnce(rule);
            float turn = (float)rule.Random.NextDouble() * MathF.Tau;
            IReadOnlyList<NavigationPlace> places = LootScatter.FindPlaces(
                rule.World, happened.Source, rule.World.GetPlace(rule.Owner), held.Count + drawn.Count, ChestRadius, Spacing, turn);
            int index = 0;
            if (held.Count > 0)
            {
                EntityId chest = rule.Owner;
                List<ItemMove> moves = [];
                foreach (EntityId item in held)
                {
                    moves.Add(new ItemMove(item, chest, default) { Place = places[index++] });
                }
                rule.MoveItems(new MoveItems(moves));
            }
            foreach (Thing thing in drawn)
            {
                rule.Create(CreateThing(thing, new NewItem(places[index++])), Lasts.ByItself);
            }
        }

        // Once for each chest, whatever happens first, so that nobody gets more by opening it before they break it.
        private List<Thing> DrawOnce(RuleContext rule)
        {
            if (State(rule).IsDrawn)
            {
                return [];
            }
            SetState(rule, new(IsDrawn: true));
            _draws.Add(1);
            List<LootDrop<Thing>> drops = [];
            Parameters(rule).Table.Definition.Draw(this, rule.Random, drops);
            return [.. drops.SelectMany(drop => Enumerable.Repeat(drop.Item, drop.Amount))];
        }

        private NewEntity CreateThing(Thing thing, NewItem where) => new() { Item = where, States = [_kind.WithValue(new(thing.Id.Value))] };
    }

    private sealed class Ten : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }

    [JsonSerializable(typeof(ChestState))]
    [JsonSerializable(typeof(Kind))]
    private sealed partial class ChestForms : JsonSerializerContext;

    private readonly List<int> _draws = [];
    private readonly OpenOperation _open = new();
    private readonly StateKind<Kind> _kind;
    private readonly Life _life;
    private readonly RuleSchema _schema;
    private World _world;
    private EntityId _hero;
    private EntityId _chest;

    public ChestTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Ten());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        rules.AddItems(new ItemOptions());
        rules.AddOperation("open", _open);
        _kind = rules.States.AddState("kind", 1, ChestForms.Default.Kind);
        rules.AddRule("chest", 1, new ChestRule(_kind, _draws), ChestForms.Default.ChestState);
        _schema = rules.Build(new ContentReader());
        Start(null);
    }

    [MemberNotNull(nameof(_world))]
    private void Start(INavigator? navigator)
    {
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator) { ThrowsOnRuleError = true };
        _hero = CreateAt(-2);
        _chest = CreateAt(0, new Chest(new(CreateTable())));
    }

    [TestMethod]
    public void AnOpenedChestHoldsItsLootAndIsFilledOnce()
    {
        Request(new Open(_chest, _hero));
        Request(new Open(_chest, _hero));

        AssertNames(["coin", "coin", "coin", "sword"], KindsOf(FindHeld()));
        Assert.HasCount(1, _draws);
        Assert.IsEmpty(FindOnGround());
    }

    [TestMethod]
    public void ABurstChestDropsItsLootAroundIt()
    {
        Burst();

        List<EntityId> items = FindOnGround();
        AssertNames(["coin", "coin", "coin", "sword"], KindsOf(items));
        Assert.IsEmpty(FindHeld());
        AssertApart(items, 1.5f);
    }

    [TestMethod]
    [DataRow(Hole.None, false)]
    [DataRow(Hole.Closed, false)]
    [DataRow(Hole.ClosedAtADoor, false)]
    [DataRow(Hole.Missing, false)]
    [DataRow(Hole.Missing, true)]
    public void AChestAtAWallDropsItsLootWhereTheHeroCanGetTo(Hole hole, bool isTrap)
    {
        // A thin wall right behind the chest, around which the hero can walk.
        INavigator navigator = CreateLevel(hole == Hole.Missing, hasWall: hole != Hole.ClosedAtADoor);
        if (hole == Hole.ClosedAtADoor)
        {
            navigator.SetObstacle(2, new(new(0, 1.5f, 0.4f), new(12, 3, 0.1f), 0));
        }
        if (hole is Hole.Closed or Hole.ClosedAtADoor)
        {
            navigator.SetObstacle(1, new(new(0, 0.5f, 0), new(0.6f, 1, 0.6f), 0));
        }
        Start(navigator);
        if (hole != Hole.None)
        {
            _world.Step();
            Assert.IsTrue(_world.View.TryFindRoom(_hero, default, 2, out NavigationPlace room));
            Assert.IsLessThan(0.35f, room.Position.Z);
        }
        Burst(isTrap ? default : _hero);

        List<EntityId> items = FindOnGround();
        Assert.HasCount(4, items);
        foreach (Vector3 place in AssertApart(items, 3))
        {
            Assert.IsLessThan(0.35f, place.Z, $"{place}");
            Assert.IsTrue(navigator.CanStand(0, new(place), 0), $"{place}");
            Assert.IsTrue(navigator.CanReach(0, _world.View.GetPlace(_hero), new(place), 0), $"{place}");
        }
    }

    [TestMethod]
    public void OneThingAlwaysFallsBesideAChestInAHole()
    {
        DotRecastNavigator navigator = CreateLevel(isGroundMissing: true);
        Start(navigator);
        _world.Step();
        foreach (Vector3 target in (Vector3[])[new(0, 0, 2), new(0, 0, 0.1f), new(0, 0, -3), new(0.5f, 0, 0)])
        {
            Assert.IsTrue(_world.View.TryMoveAlong(_hero, default, target, out NavigationPlace found));
            Assert.IsTrue(found.Position.Z < 0.35f && found.Position.Length() > 0.5f, $"{target} to {found}");
        }
        Assert.IsFalse(_world.View.TryMoveAlong(_hero, new(new(50, 0, 0)), default, out _));

        // Boxes around the chest leave room in front of it that nobody can get to.
        navigator.SetObstacle(1, new(new(0, 0.5f, -1.6f), new(2.6f, 1, 0.1f), 0));
        navigator.SetObstacle(2, new(new(-1.25f, 0.5f, -0.7f), new(0.1f, 1, 2), 0));
        navigator.SetObstacle(3, new(new(1.25f, 0.5f, -0.7f), new(0.1f, 1, 2), 0));
        Assert.IsTrue(navigator.CanStand(0, new(new(0, 0, -0.95f)), 0));
        Assert.IsTrue(_world.View.TryMoveAlong(_hero, default, new(0, 0, -0.95f), out NavigationPlace outside));
        Assert.IsTrue(navigator.CanReach(0, _world.View.GetPlace(_hero), outside, 0), $"{outside}");
    }

    public enum Hole
    {
        None,
        Closed,
        ClosedAtADoor,
        Missing,
    }

    private List<Vector3> AssertApart(List<EntityId> items, float within)
    {
        List<Vector3> places = [.. items.Select(item => _world.View.TryGetGround(item, out NavigationPlace place) ? place.Position : default)];
        foreach (Vector3 place in places)
        {
            Assert.IsTrue(place.Length() > 0.5f && place.Length() < within, $"{place}");
            Assert.AreEqual(1, places.Count(other => Vector3.Distance(place, other) < 0.39f));
        }
        return places;
    }

    // A floor of 20 m by 20 m with a wall of 10 cm, and a block of the size of the chest if that has no ground.
    private static DotRecastNavigator CreateLevel(bool isGroundMissing, bool hasWall = true)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        List<uint> layers = [];
        AddQuad(1, new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10));
        if (hasWall)
        {
            AddBox(-6, 0.35f, 6, 0.45f, 3);
        }
        if (isGroundMissing)
        {
            AddBox(-0.3f, -0.3f, 0.3f, 0.3f, 1);
        }
        return new(NavigationMesh.Build(
            new NavigationGeometry { Vertices = vertices, Triangles = triangles, TriangleLayers = layers }, new NavigationMeshSettings()));

        void AddBox(float x, float z, float toX, float toZ, float height)
        {
            AddQuad(0, new(x, height, z), new(x, height, toZ), new(toX, height, toZ), new(toX, height, z));
            AddQuad(0, new(x, 0, z), new(x, height, z), new(toX, height, z), new(toX, 0, z));
            AddQuad(0, new(toX, 0, toZ), new(toX, height, toZ), new(x, height, toZ), new(x, 0, toZ));
            AddQuad(0, new(x, 0, toZ), new(x, height, toZ), new(x, height, z), new(x, 0, z));
            AddQuad(0, new(toX, 0, z), new(toX, height, z), new(toX, height, toZ), new(toX, 0, toZ));
        }

        void AddQuad(uint layer, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int first = vertices.Count;
            vertices.AddRange([a, b, c, d]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            layers.AddRange([layer, layer]);
        }
    }

    [TestMethod]
    public void AnOpenedChestThatBurstsDropsOnlyWhatIsLeft()
    {
        Request(new Open(_chest, _hero));
        EntityId sword = FindHeld().Single(item => _world.View.Get(item, _kind).Of == "sword");
        _world.MoveItems(new MoveItems([new ItemMove(sword, _chest, _hero)]));
        _world.Step();
        Burst();

        AssertNames(["coin", "coin", "coin"], KindsOf(FindOnGround()));
        Assert.HasCount(1, _draws);
    }

    private static void AssertNames(string[] expected, IEnumerable<string> names) => Assert.AreSequenceEqual(expected, names);

    private static LootTable<Thing> CreateTable()
    {
        FormulaVariables none = new();
        return new LootTable<Thing>(new("chest"),
        [
            new([new(new DefinitionReference<Thing>(new Thing(new("coin"))), amount: new(Formula.Parse("3", none)))]),
            new([new(new DefinitionReference<Thing>(new Thing(new("sword"))))]),
        ]);
    }

    private EntityId CreateAt(float x, params RuleParameters[] rules) => _world.Create(new NewEntity
    {
        Body = new CylinderShape(0.3f, 1.8f),
        Place = new NavigationPlace(new Vector3(x, 0, 0)),
        States = [_life.WithFull()],
        Rules = rules,
    });

    private void Request(Open open)
    {
        _world.Request(_open, open);
        _world.Step();
        _world.Step();
    }

    private void Burst(EntityId by = default)
    {
        _world.Request(_life.Kill, new Kill(_chest, by));
        _world.Step();
        _world.Step();
    }

    private List<EntityId> FindHeld()
    {
        List<EntityId> held = [];
        _world.View.FindHeld(_chest, held);
        return held;
    }

    private List<EntityId> FindOnGround()
    {
        List<EntityId> items = [];
        _world.View.FindItemsNear(Vector3.Zero, 10, items);
        return items;
    }

    private string[] KindsOf(List<EntityId> items) => [.. items.Select(item => _world.View.Get(item, _kind).Of).Order(StringComparer.Ordinal)];
}
