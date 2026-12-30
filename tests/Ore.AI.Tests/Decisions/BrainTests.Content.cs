// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    public void WrongRuleIsAProblemWhenTheContentLoads()
    {
        WrongRecords.AssertEachIsAProblem("entities/a.json", Load,
        [
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:keep-near", "distance": -1, "speed": 2 }] """, "'distance'", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:attack-threat", "switchMargin": -0.5 }] """, "'switchMargin'", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:attack-threat", "only": "threat_share > 0.5" }] """, "'only' cannot read 'threat_share'", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:flee", "way": { "distance": 4, "leastDistance": 1, "safeDistance": 8 }, "speed": 0, "within": 5 }] """, "'speed'", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:flee", "way": { "distance": 4, "leastDistance": 1, "safeDistance": 8 }, "speed": 1, "within": 5, "only": "threat_share > 0.5" }] """, "'only' cannot read 'threat_share'", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:avoid-telegraphs" }] """, "'speed'", ".rules.r.choices[0].speed"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:follow-orders-only" }], "period": 0 """, "nobody decides", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:follow-orders-only" }], "newsDelay": { "freeMeters": -1 } """, "'newsDelay' are 0 or more", ".rules.r"),
            new(""" "rule": "ai:brain", "choices": [{ "choice": "ai:follow-orders-only" }], "newsDelay": { "secondsPerMeter": 0 } """, "delays nothing", ".rules.r"),
            new(""" "rule": "ai:sight", "range": 10, "period": -1 """, "nobody sees", ".rules.r"),
            new(""" "rule": "ai:calls-for-help", "range": 5, "share": 0 """, "nobody calls for help", ".rules.r"),
            new(""" "rule": "ai:shared-awareness", "share": -1, "range": 5 """, "nobody shares", ".rules.r"),
            new(""" "rule": "ore:formation", "places": [{ "right": 1, "behind": 1 }] """, "no group", ".rules.r"),
        ],
        static members => $$""" "rules": { "r": { {{members}} } } """);

        IReadOnlyList<ContentProblem> Load(string entities)
        {
            GameSetup setup = new(new MemoryContentFiles { ["entities/a.json"] = $"[\n{entities}]" });
            RuleSchemaBuilder rules = setup.Rules;
            Life life = rules.AddLife(new Full());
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
            rules.AddFormations(new FormationOptions());
            Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = (_, _, _) => true });
            setup.AddBrain(new BrainOptions
            {
                Life = life,
                Awareness = awareness,
                Orders = orders,
                IsHostile = (_, _, _) => true,
                MakeAttack = (_, _, target) => new Fight(target),
                GetTarget = order => order is Fight fight ? fight.Target : default,
                GetLeash = (_, _) => Leash,
                IgnoreSeconds = 3,
            });
            rules.AddRule("fight", 1, new FightRule(this), FightForms.Default.Boolean);
            setup.AddEntities(new EntityOptions());

            Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));
            return problems;
        }
    }
}
