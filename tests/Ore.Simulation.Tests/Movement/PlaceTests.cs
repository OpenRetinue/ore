// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json;
using CsCheck;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

[TestClass]
public sealed class PlaceTests
{
    private sealed record WitnessParameters : RuleParameters;

    private sealed class Witness(List<string> told) : Rule<WitnessParameters>, IReactTo<BodyPut>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in BodyPut happened)
        {
            List<EntityId> near = [];
            rule.World.FindNear(happened.Place.Position, 1.5f, near);
            _told.Add($"{happened.Place.Position.X} beside {near.Count - 1}");
            if (happened.Place.Position.X == 10)
            {
                rule.PutBodies([new(rule.Owner, At(20, 0))]);
                WorldView world = rule.World;
                EntityId body = rule.Owner;
                Assert.ThrowsExactly<QuestionException>(() => world.GetPlace(body));
                Assert.ThrowsExactly<QuestionException>(() => world.FindNear(default, 1, near));
            }
        }
    }

    private static readonly CylinderShape Person = new(0.4f, 1.8f);

    private readonly List<string> _told = [];
    private readonly RuleSchema _schema;
    private readonly LinkKind _heldBy;
    private readonly FlagKind _person;
    private World _world;

    public PlaceTests()
    {
        RuleSchemaBuilder rules = new();
        _heldBy = rules.States.AddLink("held-by", TargetRemoval.RemoveSource);
        _person = rules.States.AddFlag("person");
        rules.AddRule("witness", 1, new Witness(_told));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    // On whole numbers, so that several are equally far away.
    private readonly record struct Spot(int X, int Y, int Z, int Region)
    {
        public NavigationPlace Place => new(new Vector3(X, Y, Z), new NavigationRegion((ulong)Region));
    }

    // What one change does, as shares of a range, so that it does not depend on how many bodies are known.
    private sealed record Change(
        int Kind, double Pick, float Radius, float Height, bool NoPlace, bool Held, bool Removes, uint Mask, Spot[] Spots);

    private sealed record Moment(Change[] Changes, Spot Point, float Reach);

    private static readonly Gen<Spot> Spots =
        Gen.Select(Gen.Int[0, 7], Gen.Int[0, 2], Gen.Int[0, 7], Gen.Int[0, 2], static (x, y, z, region) => new Spot(x, y, z, region));

    private static readonly Gen<Change> Changes = Gen.Select(
        Gen.Int[0, 7], Gen.Double[0, 1], Gen.Float[0.01f, 1], Gen.Float[0, 2], Gen.Int[0, 4], Gen.Int[0, 2], Gen.Int[0, 2])
        .SelectMany(first => Gen.Select(Gen.UInt, Spots.Array[8], (mask, spots) => new Change(
            first.Item1, first.Item2, first.Item3, first.Item4, first.Item5 == 0, first.Item6 == 0, first.Item7 == 0, mask, spots)));

    private static readonly Gen<Moment> Moments = Gen.Select(
        Changes.Array[1, 4], Spots, Gen.Float[0, 4], static (changes, point, reach) => new Moment(changes, point, reach));

    [TestMethod]
    public void BodiesAreFoundWhereTheyStandWhateverHappens()
    {
        int totalFound = 0;
        Moments.List[1, 300].Sample(
            moments =>
            {
                _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
                List<EntityId> known = [];
                int near = 0;
                foreach ((int step, Moment moment) in moments.Index())
                {
                    foreach (Change change in moment.Changes)
                    {
                        EntityId some = known.Count > 0 ? known[Math.Min(known.Count - 1, (int)(change.Pick * known.Count))] : default;
                        switch (some == default ? 0 : change.Kind)
                        {
                            case 0 or 1:
                                known.Add(_world.Create(new NewEntity
                                {
                                    Body = new CylinderShape(change.Radius, change.Height),
                                    Place = change.NoPlace ? null : change.Spots[0].Place,
                                    States = _world.Exists(some) && change.Held ? [_heldBy.WithTarget(some)] : [],
                                }));
                                break;
                            case 2 or 3 or 4:
                                _world.PutBodies([.. known.Where((_, index) => ((change.Mask >> (index % 29)) & 7) == 0).Append(some).Distinct()
                                    .Select((body, index) => new BodyPlacement(body, change.Spots[index % change.Spots.Length].Place))]);
                                break;
                            case 5:
                                _world.Leave(some);
                                break;
                            case 6:
                                _world.Return(some);
                                break;
                            case 7 when change.Removes:
                                _world.Remove(some);
                                break;
                        }
                    }
                    _world.StepPaused();
                    if (step % 20 == 0)
                    {
                        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
                    }
                    Vector3 point = moment.Point.Place.Position;
                    List<EntityId> nearby = [default];
                    _world.View.FindNear(point, moment.Reach, nearby);
                    Assert.AreSequenceEqual(
                        known.Where(body => _world.Exists(body) && !_world.View.IsAway(body) && _world.View.TryGetPlace(body, out _))
                            .Select(body => (Body: body, Distance: DistanceTo(body, point)))
                            .Where(body => body.Distance <= moment.Reach)
                            .OrderBy(body => body.Distance).ThenBy(body => body.Body.Serial)
                            .Select(body => body.Body),
                        nearby);
                    List<(float Distance, EntityId Body)> unordered = [default];
                    _world.View.FindNear(point, moment.Reach, unordered);
                    Assert.AreSequenceEqual(nearby.Select(body => (DistanceTo(body, point), body)), unordered.OrderBy(one => one.Distance).ThenBy(one => one.Body.Serial));
                    near += nearby.Count;
                }
                Interlocked.Add(ref totalFound, near);
            },
            iter: 10,
            threads: 1,
            print: moments => $"{moments.Count} moments");

        Assert.IsGreaterThan(300, Volatile.Read(ref totalFound));
    }

    [TestMethod]
    public void OnlyThoseWithAStateAreFoundNearAndAnywhere()
    {
        EntityId chest = CreateAt(0, 0);
        EntityId[] people = [.. new[] { 2f, 1, 9 }.Select(x => _world.Create(new NewEntity { Body = Person, Place = At(x, 0), States = [_person.AsValue()] }))];
        _world.StepPaused();
        _world.Leave(people[2]);
        _world.StepPaused();
        List<EntityId> found = [chest];

        _world.View.FindNear(default, 100, _person, found);
        Assert.AreSequenceEqual([people[1], people[0]], found);
        _world.View.FindWith(_person, found);
        Assert.AreSequenceEqual(people, found);
    }

    [TestMethod]
    [DataRow(1, 1, 0.6f)]
    [DataRow(0, 2.8f, 1)]
    [DataRow(0, -0.5f, 0.5f)]
    [DataRow(0.2f, 0.9f, 0)]
    public void DistanceIsToTheSurfaceOfABodyAboveItsFeet(float x, float y, float distance)
    {
        EntityId body = CreateAt(0, 0);
        _world.StepPaused();
        List<EntityId> near = [];

        _world.View.FindNear(new Vector3(x, y, 0), distance + 0.001f, near);
        Assert.AreSequenceEqual([body], near);
        _world.View.FindNear(new Vector3(x, y, 0), Math.Max(0, distance - 0.001f), near);
        Assert.HasCount(distance == 0 ? 1 : 0, near);
    }

    [TestMethod]
    public void ASweepFindsWhoeverItTouchesTheNearestFirst()
    {
        // A quarter turn towards +Z with a reach of 2 m. The middle of the second is outside the angle, and their shoulder is not.
        SectorShape sweep = new(2, 1, 0, MathF.PI / 2);
        EntityId ahead = CreateAt(0, 2.3f);
        EntityId beside = CreateAt(0.8f, 0.5f);
        CreateAt(1.5f, 0);
        CreateAt(0, 2.5f);
        EntityId away = CreateAt(0, 1);
        _world.StepPaused();
        _world.Leave(away);
        _world.StepPaused();

        List<EntityId> found = [default];
        _world.View.FindTouching(sweep, new Vector3(0, 1, 0), found);
        Assert.AreSequenceEqual([beside, ahead], found);
        _world.View.FindTouching(sweep, new Vector3(0, 2.4f, 0), found);
        Assert.IsEmpty(found);
    }

    [TestMethod]
    public void BodiesArePutTogetherOrNotAtAll()
    {
        EntityId first = CreateAt(0, 0);
        EntityId second = CreateAt(5, 0);
        EntityId nothing = _world.Create(new NewEntity());
        _world.PutBodies([new(first, At(1, 0)), new(nothing, At(2, 0))]);
        _world.PutBodies([new(first, At(1, 0)), new(second, At(float.NaN, 0))]);
        _world.PutBodies([new(first, At(1, 0)), new(first, At(2, 0))]);
        _world.StepPaused();
        Assert.AreEqual(At(0, 0), _world.View.GetPlace(first));
        Assert.IsEmpty(_told);

        _world.PutBodies([new(first, At(10, 0)), new(second, At(11, 0))]);
        _world.StepPaused();

        Assert.AreSequenceEqual(["10 beside 1", "11 beside 1", "20 beside 0"], _told);
    }

    [TestMethod]
    [DataRow("[7,0,0]", "[1e39,0,0]")]
    [DataRow("[7,0,0]", "[\"NaN\",0,0]")]
    [DataRow("\"Radius\":0.4", "\"Radius\":1e39")]
    public void SaveWithAPlaceThatIsNotFiniteIsRefused(string saved, string broken)
    {
        CreateAt(7, 0);
        _world.StepPaused();
        string json = Save();
        Assert.Contains(saved, json);

        Assert.Throws<InvalidDataException>(() => World.Load(_schema, Encoding.UTF8.GetBytes(json.Replace(saved, broken))));
    }

    private static NavigationPlace At(float x, float z) => new(new Vector3(x, 0, z));

    private float DistanceTo(EntityId entity, Vector3 point)
    {
        Assert.IsTrue(_world.View.TryGetBody(entity, out CylinderShape body));
        Vector3 feet = _world.View.GetPlace(entity).Position;
        return BodyBounds.GetDistance(body, new NavigationPlace(feet), point);
    }

    private EntityId CreateAt(float x, float z) =>
        _world.Create(new NewEntity { Body = Person, Place = At(x, z), Rules = [new WitnessParameters()] });

    private string Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return Encoding.UTF8.GetString(json.ToArray());
    }
}
