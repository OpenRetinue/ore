// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Packs;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Packs;

[TestClass]
public sealed class PackRegionTests
{
    [TestMethod]
    public void APackIsLetGoWithItsRegionAndIsOneAgainWhenSomebodyComes()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 4] }] }]""",
            ["pieces/east.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [64, 6, 8] }]""",
            ["levels/west.json"] = """[{ "id": "one", "what": "stray", "at": [2, 0, 2] }, { "id": "other", "what": "stray", "at": [4, 0, 2] }]""",
            ["entities/all.json"] = """
                [{ "id": "pack", "isGroup": true },
                 { "id": "stray", "body": { "radius": 0.4, "height": 1 }, "rules": { "pack": { "rule": "ai:finds-pack", "what": "pack", "within": 8, "most": 3 } } }]
                """,
        });
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddGroups(new GroupOptions());
        RegionMap map = setup.AddPieces();
        EntityDefinitions entities = setup.AddEntities();
        setup.AddFindingPacks(entities, static (_, _, _) => false);
        Levels levels = setup.AddLevels(entities);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        World world = new(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        using WorldRegions regions = new(world, map, levels, new RegionOptions
        {
            Awake = ReachShape.Round(12),
            Regions = new(ReachShape.Round(10), ReachShape.Round(15), KeptSeconds: 2, RecheckDistance: 0.5f),
            Away = static (_, _) => new DepartureDelay(1),
        });

        Go(new(4, 0, 4));
        EntityId before = FindPack();
        Go(new(60, 0, 4));
        Assert.IsFalse(world.View.TryFind(new("one"), out _) || world.View.TryFind(new("other"), out _));
        Go(new(4, 0, 4));
        Assert.AreNotEqual(before, FindPack());

        EntityId FindPack()
        {
            Assert.IsTrue(world.View.TryFind(new("one"), out EntityId one) && world.View.TryFind(new("other"), out EntityId other)
                && world.View.TryGetGroup(one, out EntityId pack) && world.View.TryGetGroup(other, out EntityId same) && same == pack);
            Assert.IsTrue(world.View.TryGetGroup(one, out EntityId found));
            return found;
        }

        void Go(Vector3 to)
        {
            regions.SetSource("party", to);
            for (int step = 0; step < 50; step++)
            {
                foreach (string region in regions.WantedRegions.Where(region => !regions.IsLoaded(region)).ToList())
                {
                    regions.MarkLoaded(region);
                }
                while (regions.TryLetGo(static _ => false, out _))
                {
                }
                regions.Update();
                world.Step();
                world.Events.Deliver();
            }
        }
    }
}
