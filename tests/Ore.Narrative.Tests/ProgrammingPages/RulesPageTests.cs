// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.ProgrammingPages;

/// <summary>The rule of docs/programming/rules.md.</summary>
[TestClass]
public sealed class RulesPageTests
{
    private readonly World _world;
    private readonly Life _life;
    private readonly EntityId _victim;
    private readonly GameAttributes _attributes;

    public RulesPageTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 40 }, { "id": "strength", "is": 10 }]""",
            ["entities/all.json"] = """[{ "id": "person", "body": { "radius": 0.4, "height": 1.8 } }]""",
        });
        GameAttributes attributes = setup.AddAttributes();
        Life life = setup.Rules.AddLife(attributes.AsValue<FullLife>("max_life", question => question.Of));
        setup.Rules.AddRule("my_game:bleeding", 1, new BleedingRule(life), MyGameForms.Default.BleedingState);
        setup.Rules.AddRule("my_game:enchantment", 1, new EnchantmentRule());
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = _ => [life.WithFull()] });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        (_life, _attributes) = (life, attributes);
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _victim = _world.Create(entities.Make(new DefinitionId("person")));
    }

    [TestMethod]
    public void ASecondWoundBleedsMoreAndHealingEndsBoth()
    {
        _world.Attach(_victim, new Bleeding(HarmPerSecond: 2, Seconds: 5));
        Run(seconds: 1.1f);
        Assert.AreEqual(38, _world.View.Get(_victim, _life));

        _world.Attach(_victim, new Bleeding(HarmPerSecond: 2, Seconds: 5));
        Run(seconds: 1);
        Assert.AreEqual(34, _world.View.Get(_victim, _life));

        _world.Request(_life.Heal, new Heal(_victim, 1));
        Run(seconds: 3);
        Assert.AreEqual(35, _world.View.Get(_victim, _life));
    }

    [TestMethod]
    public void BleedingWaitsWhileItsOwnerIsAwayAndEndsWithTheirDeath()
    {
        _world.Attach(_victim, new Bleeding(HarmPerSecond: 2, Seconds: 5));
        Run(seconds: 1.1f);
        _world.Leave(_victim);
        Run(seconds: 10);
        _world.Return(_victim);
        Run(seconds: 1);
        Assert.AreEqual(36, _world.View.Get(_victim, _life));

        _world.Request(_life.Kill, new Kill(_victim));
        Run(seconds: 1);
        Assert.IsNull(_world.View.FindParameters<Bleeding>(_victim));
    }

    [TestMethod]
    public void AnEnchantmentAddsToTheAttributeThatItNamesAlone()
    {
        _world.Attach(_victim, new Enchantment(new DefinitionReference<AttributeDefinition>(_attributes[new("strength")]), 3));
        Run(seconds: 0.1f);

        Assert.AreEqual((13, 40), (_attributes.Get(_world.View, _victim, _attributes[new("strength")]), _world.View.GetMaximum(_victim, _life)));
    }

    private void Run(float seconds)
    {
        for (int step = 0; step < seconds * _world.TicksPerSecond; step++)
        {
            _world.Step();
        }
    }
}
