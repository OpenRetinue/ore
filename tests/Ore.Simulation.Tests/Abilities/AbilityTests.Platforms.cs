// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    // The deck goes away and up from the one who stays, by 1 m and half a metre in a second.
    [TestMethod]
    [DataRow(true, "arrow", DisplayName = "A shot from the deck")]
    [DataRow(false, "arrow", DisplayName = "A shot at the deck")]
    [DataRow(true, "curse", DisplayName = "A cast from the deck")]
    [DataRow(false, "curse", DisplayName = "A cast at the deck")]
    public void WhoeverRidesReachesAndIsReachedWhereTheyAreAtThatMoment(bool isUserOnDeck, string ability)
    {
        Start(enemyAt: 4,
            """ "id": "arrow", "targets": "enemy", "range": { "most": 6 }, "windUp": 0.2, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }] """,
            """ "id": "curse", "targets": "enemy", "range": { "most": 6 }, "windUp": 0.2, "do": [{ "strike": { "harm": [{ "least": 10 }] } }] """);
        Vector3 away = isUserOnDeck ? new(-1, 0.5f, 0) : new(1, 0.5f, 0);
        Vector3 middle = new(isUserOnDeck ? 0 : 4, 1, 0);
        EntityId deck = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(3, 2.2f, 3)), middle) });
        Run(1);
        int step = 0;
        Ride(10);

        Assert.IsNull(Give());
        Ride(10);
        Assert.AreEqual(90, EnemyLife, string.Join(", ", _told));

        Ride(20);
        Assert.AreEqual(AbilityReasons.TooFar, Give()?.Kind);

        Refusal? Give() => _abilities.UseOrder.Give(_world, _user, new AbilityOrder(Find(ability), new(_enemy)) { InPlace = true }, out _);

        void Ride(int steps)
        {
            for (int end = step + steps; step < end;)
            {
                _world.MovePlatform(new(deck, middle + (away * (++step / 10f)), 0));
                Run(1);
            }
        }
    }

    // The deck crosses the line of fire 8 m away, and turns by 30 degrees in a second.
    [TestMethod]
    [DataRow("bow", "", false)]
    [DataRow("bow", ", \"leads\": true", true)]
    [DataRow("meteor", "", false)]
    [DataRow("meteor", ", \"leads\": true", true)]
    public void AShotThatLeadsMeetsWhoeverStandsOnAPlatformThatGoesOn(string ability, string members, bool isStruck)
    {
        Start(enemyAt: 8, Bow.Replace("HARM", "10", StringComparison.Ordinal).Replace("\"ball\"", $"\"ball\"{members}", StringComparison.Ordinal), MeteorWith(members));
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(9, 0, -6)))]);
        Vector3 middle = new(8, 1, -6);
        EntityId deck = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(3, 2.2f, 3)), middle) });
        Run(1);

        for (int step = 1; step <= 25; step++)
        {
            if (step == 5)
            {
                Assert.IsNull(Use(ability, isOnce: true));
            }
            _world.MovePlatform(new(deck, middle + (new Vector3(0, 0.05f, 0.4f) * step), step * MathF.PI / 60));
            Run(1);
        }

        Assert.AreEqual(isStruck ? 90 : 100, EnemyLife);
    }
}
