// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Benchmarks.Scenes;

/// <summary>People who are harmed, killed, revived and set to a number of life, some of whom nothing can harm, while life and mana come back and
/// facts change, each of them being given something new every few seconds.</summary>
public sealed class Wounds : IScene
{
    private const int Round = 6;
    private const int ActionEverySteps = 20;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Life _life;
    private readonly Amount _mana;
    private readonly FactDefinition _mood;
    private readonly FactDefinition _alarm;
    private readonly List<EntityId> _people = [];
    private readonly Dictionary<EntityId, EntityId> _shields = [];
    private int _turn;

    private Wounds(World world, BepuSpatialIndexProvider indexes, Life life, Amount mana, FactDefinition mood, FactDefinition alarm)
    {
        World = world;
        _indexes = indexes;
        _life = life;
        _mana = mana;
        _mood = mood;
        _alarm = alarm;
    }

    public World World { get; }

    public IReadOnlyList<EntityId> People => _people;

    public static Wounds Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "mood", "type": "choice", "values": ["calm", "angry"], "of": "actor" }, { "id": "alarm", "type": "flag" }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        Life life = rules.AddLife(new StandardLife());
        rules.AddRegaining(life, new Regeneration());
        Amount mana = rules.AddAmount("mana", new StandardLife(), static who => new FullLife(who));
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the wounds has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        Wounds wounds = new(world, indexes, life, mana, setup.Facts["mood"], setup.Facts["alarm"]);
        for (int count = 0; count < people; count++)
        {
            wounds._people.Add(world.Create(new NewEntity
            {
                States = [life.WithFull(), mana.WithFull()],
                Body = new CylinderShape(0.4f, 1.8f),
                Place = new(new System.Numerics.Vector3(count % 20, 0, count / 20)),
            }));
        }
        return wounds;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        _turn++;
        if (_turn % ActionEverySteps != 0)
        {
            return;
        }
        int round = _turn / ActionEverySteps;
        for (int index = 0; index < _people.Count; index++)
        {
            EntityId who = _people[index];
            EntityId other = _people[(index + 1) % _people.Count];
            if (_shields.Remove(who, out EntityId shield))
            {
                World.End(shield);
            }
            if ((index + round) % 5 == 0)
            {
                _shields[who] = World.Attach(who, new Invulnerable());
            }
            switch ((index + round) % Round)
            {
                case 0:
                    World.Request(_life.Harm, new Harm(who, 30) { Source = other });
                    break;
                case 1:
                    World.Request(_life.Kill, new Kill(who, other));
                    break;
                case 2:
                    World.Request(_life.Revive, new Revive(who, 50, other));
                    break;
                case 3:
                    World.Request(_life.SetLife, new SetLife(who, 40) { Wakes = true });
                    break;
                case 4:
                    World.ChangeAmount(new ChangeAmount(who, _mana, -20));
                    break;
                default:
                    World.SetFact(new SetFact(_mood, round % 2, who));
                    World.SetFact(new SetFact(_alarm, round % 2));
                    break;
            }
        }
    }

    private sealed class Regeneration : Value<Regain>
    {
        protected override void Describe(in Regain question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in Regain question, WorldView world) => 5;
    }
}
