// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Benchmarks.Scenes;

/// <summary>A scene that can be made at a size.</summary>
/// <param name="Name">What it shows.</param>
/// <param name="People">How many are in it unless asked for another number.</param>
/// <param name="Create">Makes it for a number of people and a seed.</param>
/// <param name="StepBudget">The most bytes that a steady step may allocate, as the mean of eight seeds: what it does allocate and about a tenth more. Lower it when a change lowers what the scene
/// allocates.</param>
/// <param name="MeasuredSteps">Over how many steps that is measured: as many as it takes until all that the scene is made for has happened.</param>
/// <param name="LargestStep">The most bytes that any one of those steps may allocate, so that nothing doubles at once that grows with the world.</param>
/// <param name="StepCalls">How often the parts of a steady step may run, all together, as the mean of the same seeds: what they do and about a tenth more. The count is the same on every machine,
/// so it tells of work that has grown without allocating. Lower it when a change lowers the count. A new mechanism may raise it, with the reason in the commit.</param>
/// <param name="LargestStepCalls">How often they may run in any one of those steps.</param>
public sealed record SceneKind(string Name, int People, Func<int, int, IScene> Create, long StepBudget, long StepCalls, long LargestStepCalls, int MeasuredSteps = 400, long LargestStep = 100_000)
{
    /// <summary>The rules that it is made for. Each has to be called in the measured steps of at least one seed.</summary>
    public IReadOnlyList<string> Rules { get; init; } = [];

    /// <summary>The operations that it is made for. Each has to land in the measured steps of at least one seed.</summary>
    public IReadOnlyList<string> Operations { get; init; } = [];
}

/// <summary>All scenes, to run each of them in a loop.</summary>
public static class SceneList
{
    public static IReadOnlyList<SceneKind> All { get; } =
    [
        new("Battle", 100, static (people, seed) => Battle.Create(people / 2, seed), StepBudget: 3460, StepCalls: 1660, LargestStepCalls: 3500),
        new("Camp", 30, static (people, seed) => Camp.Create(people, seed), StepBudget: 1430, StepCalls: 130, LargestStepCalls: 1170)
        {
            Rules = ["things:cycle", "things:end-cooldowns", "entities:hold-at-start", "entities:spawn", "abilities:change", "abilities:made", "abilities:lasts", "abilities:left"],
            Operations = ["things:cycle-comes", "things:turn-cycle", "ore:created", "abilities:may-react", "ore:change-volume", "ore:change-projectile", "ore:move-items", "ore:choose-set"],
        },
        new("Company", 40, static (people, seed) => Company.Create(people / 2, seed), StepBudget: 1240, StepCalls: 940, LargestStepCalls: 2990)
        {
            Rules = ["ai:guard", "ai:home", "ai:mood", "ai:forced-target", "ai:shared-awareness"],
            Operations = ["ai:change-mood", "ai:remember", "ore:set-leader"],
        },
        new("Wounds", 60, static (people, seed) => Wounds.Create(people, seed), StepBudget: 1, StepCalls: 82, LargestStepCalls: 1120)
        {
            Rules = ["ore:invulnerable"],
            Operations = ["ore:harm", "ore:kill", "ore:revive", "ore:set-life", "ore:change-amount", "ore:set-fact", "ore:regain"],
        },
        new("Movers", 60, static (people, seed) => Movers.Create(people, seed), StepBudget: 162, StepCalls: 120, LargestStepCalls: 760)
        {
            Rules = ["ore:steer", "ore:fling", "ore:jump", "ore:move-to", "movers:ferry"],
            Operations = ["ore:put-bodies", "ore:leave", "ore:return", "ore:move-platform"],
        },
        new("Riders", 120, static (people, seed) => Riders.Create(people, seed), StepBudget: 620, StepCalls: 645, LargestStepCalls: 1580)
        {
            Rules = ["things:platform", "things:ride", "riders:turntable", "ore:move-to", "ore:keep-place", "ore:formation", "ai:brain"],
            Operations = ["ore:move-platform", "things:move", "things:arrive", "ore:strike"],
        },
        new("Story", 24, static (people, seed) => Story.Create(people, seed), StepBudget: 740, StepCalls: 230, LargestStepCalls: 3100)
        {
            Rules = ["narrative:quests", "narrative:trigger", "narrative:scene-line", "narrative:play-scene", "dialogue:conversation", "ore:move-to"],
            Operations = ["triggers:signal", "narrative:step-done", "narrative:line-ended", "ore:set-fact"],
        },
        // In every tenth step all are given orders at once, and those who fell are made anew with what they wear.
        new("Arena", 60, static (people, seed) => Arena.Create(people, seed), StepBudget: 9350, StepCalls: 660, LargestStepCalls: 3200, LargestStep: 145_000),
        new("Regions", 40, static (people, seed) => Regions.Create(people, seed), StepBudget: 39, StepCalls: 68, LargestStepCalls: 280),
        new("Fires", 200, static (people, seed) => Fires.Create(people, seed), StepBudget: 1760, StepCalls: 550, LargestStepCalls: 4800)
        {
            Rules = ["things:affects"],
            Operations = ["ore:harm", "ore:heal"],
        },
        // The table of all entities doubles once in these steps, from 2048 places.
        new("Field", 200, static (people, seed) => Field.Create(people, seed), StepBudget: 1600, StepCalls: 400, LargestStepCalls: 1170, LargestStep: 150_000),
        new("Lair", Lair.People, static (_, seed) => Lair.Create(seed), StepBudget: 350, StepCalls: 120, LargestStepCalls: 1080, MeasuredSteps: 2000)
        {
            Rules = ["groups:belongs", "ai:finds-pack", "ai:dormant", "ai:faces-enemy", "ai:calls-for-help", "stances:chosen", "ore:formation", "entities:spawner", "entities:spawn-loss", "narrative:trigger"],
            Operations = ["ore:face-formation", "stances:set", "entities:tell-spawned", "narrative:fire-trigger", "ore:set-fact", "ore:leave", "ore:return"],
        },
        new("Skirmish", 60, static (people, seed) => Skirmish.Create(people, seed), StepBudget: 1420, StepCalls: 670, LargestStepCalls: 1470),
        // Twice through the three places of the party.
        new("Dungeon", 40, static (people, seed) => Dungeon.Create(people, seed), StepBudget: 490, StepCalls: 760, LargestStepCalls: 4070, MeasuredSteps: 1200)
        {
            Rules = ["things:mechanism", "ai:home", "ai:mood", "ai:forced-target", "ai:shared-awareness", "ore:approach"],
            Operations = ["things:move", "ore:put-bodies", "ai:change-mood"],
        },
        // One round, in which the door shuts once. If all looked at the whole of their paths in that step, it would make 670 calls.
        new("Maze", 100, static (people, seed) => Maze.Create(people, seed), StepBudget: 5000, StepCalls: 230, LargestStepCalls: 565, MeasuredSteps: 800)
        {
            Rules = ["things:mechanism", "attributes:change"],
            Operations = ["things:move", "ore:set-fact", "ore:strike"],
        },
        new("Errands", 20, static (people, seed) => Errands.Create(people, seed), StepBudget: 2980, StepCalls: 140, LargestStepCalls: 530)
        {
            Rules = ["items:pick-up", "items:hand-over", "things:use", "things:mechanism", "things:spills", "items:store", "items:draw-stock"],
            Operations = ["items:picked-up", "items:refuse-pick-up", "items:handed-over", "things:use", "things:arrive", "ore:move-items", "items:fill-stock", "items:remember-trade"],
        },
        new("Spells", 40, static (people, seed) => Spells.Create(people, seed), StepBudget: 4330, StepCalls: 910, LargestStepCalls: 2920)
        {
            Rules = ["abilities:delayed", "abilities:comes-later", "abilities:shot-reaction", "abilities:spreading-area"],
            Operations = ["abilities:pass-edge", "ore:deflect-projectile"],
        },
        // In some steps all 40 shoot at once.
        new("Volley", 80, static (people, seed) => Volley.Create(people / 2, seed), StepBudget: 3450, StepCalls: 1000, LargestStepCalls: 4200, LargestStep: 140_000),
        new("VolleyCover", 80, static (people, seed) => Volley.Create(people / 2, seed, VolleyAnswer.Cover), StepBudget: 3400, StepCalls: 800, LargestStepCalls: 5200, LargestStep: 140_000),
        new("VolleyGuards", 80, static (people, seed) => Volley.Create(people / 2, seed, VolleyAnswer.Guards), StepBudget: 3430, StepCalls: 940, LargestStepCalls: 3500, LargestStep: 140_000),
        new("Tumblers", 24, static (people, seed) => Tumblers.Create(people, seed), StepBudget: 34, StepCalls: 68, LargestStepCalls: 150),
    ];
}
