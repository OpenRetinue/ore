// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Movement;

/// <summary>What people do on a deck of 12 m by 12 m, which ends the same whether it stands at its stop or is on its way. Beside the stop is a wide floor of the world.</summary>
[TestClass]
public sealed class MovingGroundTests
{
    private const int TicksPerSecond = 20;
    private const float Half = 6;

    private static readonly NavigationMeshSettings Settings = new();
    private static readonly NavigationMesh Ground = NavigationMesh.BuildRegions(new Dictionary<string, NavigationGeometry> { ["ground"] = FloorWithAStop() }, Settings).Single();

    private readonly HashSet<EntityId> _movable = [];
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private DotRecastNavigator _navigator = null!;
    private World _world = null!;
    private EntityId _platform;
    private Vector3 _start;
    private float? _gallery;

    public MovingGroundTests() => SetUp(carriesJumpers: false);

    private void SetUp(bool carriesJumpers)
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddVolumes(new VolumeOptions());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 1,
                BlockedSeconds = 1,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            CarriesJumpers = carriesJumpers,
            BlockingOf = (_, body) => _movable.Contains(body) ? BodyBlocking.MayBeMoved : BodyBlocking.KeepsPlace,
        });
        rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddRule("opens", 1, new OpensRule());
        rules.AddRule("closes", 1, new ClosesRule());
        _schema = rules.Build(new ContentReader());
        _world = CreateWorld();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void ASceneOnADeckThatMovesAndTurnsEndsAsOnStillGround(bool isLoaded)
    {
        Vector3[] still = Play(moves: false, isLoaded: false);
        Vector3[] onTheWay = Play(moves: true, isLoaded);

        for (int who = 0; who < still.Length; who++)
        {
            Assert.AreEqual(0, GroundRunner.LengthAlongGround(still[who] - onTheWay[who]), 0.15f, $"{who}: {still[who]} and {onTheWay[who]}");
        }
    }

    // It turns by 144 degrees until it arrives, and stays turned.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void AttackersKeepTheirPlacesAroundATargetOnADeckThatTurns(bool isLoaded)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId target = CreateOn(0, 0);
        EntityId[] attackers = [CreateOn(-3, 0), CreateOn(0, 3), CreateOn(3, 0.5f)];
        foreach (EntityId attacker in attackers)
        {
            _world.Attach(attacker, new Approach(target, 1.6f, 3));
        }
        for (int step = 0; step < 40; step++)
        {
            _world.Step();
        }
        Vector3[] before = [.. attackers.Select(OffsetOf)];
        int walking = 0;

        for (int step = 1; step <= 200; step++)
        {
            if (step <= 160)
            {
                _world.MovePlatform(new(_platform, _start + new Vector3(0, 0.02f * MathF.Min(step, 160 - step), 0), step * MathF.PI / 200) { HasArrived = step == 160 });
            }
            _world.Step();
            if (isLoaded)
            {
                Load();
            }
            walking += attackers.Count(attacker => _world.View.TryGetWalk(attacker, out _));
            Assert.IsTrue(attackers.All(attacker => ActorOrders.TryGetApproach(_world.View, attacker, out CurrentApproach approach) && approach.IsInReach), $"{step}");
        }

        for (int who = 0; who < attackers.Length; who++)
        {
            Assert.AreEqual(0, Vector3.Distance(before[who], OffsetOf(attackers[who])), 0.05f, $"{who}: {before[who]} and {OffsetOf(attackers[who])}");
        }
        Assert.AreEqual(0, walking);
    }

    [TestMethod]
    public void AnAttackerBesideADeckThatTurnsKeepsTheirPlaceInTheWorld()
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId target = CreateOn(0.6f - Half, 0);
        EntityId rider = CreateOn(2.2f - Half, 0);
        EntityId beside = CreateOn(-1 - Half, 0);
        foreach (EntityId attacker in new[] { rider, beside })
        {
            _world.Attach(attacker, new Approach(target, 1.6f, 3));
        }
        for (int step = 0; step < 20; step++)
        {
            _world.Step();
        }
        float ofRider = DirectionOf(rider);
        float ofBeside = DirectionOf(beside);

        _world.MovePlatform(new(_platform, _start, 0.01f));
        _world.Step();

        Assert.AreEqual(0.01f, DirectionOf(rider) - ofRider, 1e-4f);
        Assert.AreEqual(ofBeside, DirectionOf(beside));

        float DirectionOf(EntityId attacker) =>
            ActorOrders.TryGetApproach(_world.View, attacker, out CurrentApproach approach) && approach.Place is { } place ? place.Direction : throw new AssertFailedException("They have no place.");
    }

    [TestMethod]
    public void NobodyWhoIsSteeredOrPushedMovesOnADeckWithoutGround()
    {
        Begin(new(-60, 0, 0), hasGround: false);
        EntityId pushed = CreateOn(5.2f, 0, isMovable: true);
        EntityId steered = CreateOn(4.6f, 0);
        EntityId[] overlap = [CreateOn(0, 0, isMovable: true), CreateOn(0.3f, 0, isMovable: true)];
        EntityId[] all = [pushed, steered, .. overlap];
        Move(1, isTurning: false);
        Vector3[] before = [.. all.Select(OffsetOf)];

        for (int step = 2; step < 80; step++)
        {
            Steer(steered, precedence: 1);
            Move(step, isTurning: false);
        }

        for (int who = 0; who < all.Length; who++)
        {
            Assert.AreEqual(0, Vector3.Distance(before[who], OffsetOf(all[who])), 1e-3f, $"{who}");
        }
    }

    // It comes back turned by half, so that whoever left at the landing arrives at the open edge. Four stand on the landing.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false, DisplayName = "Steered along the edge")]
    [DataRow(true, true, DisplayName = "Steered along the edge, loaded after each step")]
    public void NobodyIsStuckOrJumpsAtTheEdgeOfADeckThatLeavesAndArrives(bool isSteered, bool isLoaded)
    {
        const int Steps = 40;
        const int OnTheLanding = 4;
        Begin(Vector3.Zero, hasGround: true);
        EntityId[] all = [CreateOn(-6.5f, -5), CreateOn(-6.4f, -3), CreateOn(-6.2f, -1), CreateOn(-6.02f, 1), CreateOn(-5.98f, 3), CreateOn(-5.8f, 0.5f), CreateOn(-5.6f, -4), CreateOn(5.4f, -4), CreateOn(5.6f, -2), CreateOn(5.75f, 0), CreateOn(5.79f, 2)];
        _world.Step();
        Vector3[] began = [.. all.Select(OffsetOf)];

        for (int step = 1; step <= Steps + 10; step++)
        {
            Vector3[] before = [.. all.Select((body, index) => index < OnTheLanding ? _world.View.GetPlace(body).Position : OffsetOf(body))];
            foreach (EntityId body in isSteered && step < Steps ? all : [])
            {
                _world.Attach(body, new Steer(FacingOfDeck, 2));
            }
            if (step <= Steps)
            {
                float share = 1 - MathF.Abs(1 - (2f * step / Steps));
                _world.MovePlatform(new(_platform, _start + (new Vector3(6, 3, 0) * share), step * MathF.PI / Steps) { HasArrived = step == Steps });
            }
            _world.Step();
            if (isLoaded)
            {
                Load();
            }
            for (int who = 0; who < all.Length; who++)
            {
                Vector3 now = who < OnTheLanding ? _world.View.GetPlace(all[who]).Position : OffsetOf(all[who]);
                float most = isSteered || step >= Steps || who < OnTheLanding ? 0.15f : 1e-3f;
                Assert.IsLessThan(most, GroundRunner.LengthAlongGround(now - before[who]), $"{who} at {step}");
                Assert.IsTrue(!isSteered || step != Steps / 2 || who < OnTheLanding || now.Z - began[who].Z > 1.5f, $"{who} has come to {now}");
            }
        }

        foreach (EntityId body in all)
        {
            NavigationPlace place = _world.View.GetPlace(body);
            Assert.IsTrue(_navigator.CanStand(0, place, 0), $"{place}");
        }
    }

    [TestMethod]
    public void ThoseWhoOverlapAtTheEdgeOfADeckPart()
    {
        Begin(Vector3.Zero, hasGround: true);
        Move(1, isTurning: true);
        EntityId one = CreateOn(5.8f, 0, isMovable: true);
        EntityId other = CreateOn(5.8f, 0.3f, isMovable: true);

        for (int step = 2; step < 20; step++)
        {
            Move(step, isTurning: true);
        }

        Assert.IsGreaterThan(0.79f, Vector3.Distance(OffsetOf(one), OffsetOf(other)));
    }

    // The floor of the landing is 3 m below.
    [TestMethod]
    public void NobodyIsThrownThroughACrateAndTheDeckOntoTheFloor()
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId thrown = CreateOn(0, 0);
        _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(At(2, 0)), Rules = [new Closes()] });
        _world.Step();
        for (int step = 1; step <= 20; step++)
        {
            _world.MovePlatform(new(_platform, _start + new Vector3(-30 + (0.05f * step), 3, 0), 0));
            if (step == 2)
            {
                _world.Attach(thrown, new Fling(MathF.PI / 2, distance: 4, seconds: 0.3f) { FallsOverEdges = true });
            }
            _world.Step();
        }

        Assert.IsTrue(_world.View.TryGetPlatform(thrown, out _));
        Assert.AreEqual(-1, OffsetOf(thrown).Y, 0.1f);
        Assert.IsLessThan(1.5f, OffsetOf(thrown).X);
    }

    // They stand at the edge of the landing, nearer to it than the ground of a walker goes.
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void WhoeverIsThrownAsAPlatformLeavesGoesOntoTheGroundAfterwards(int thrownAt)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId thrown = CreateOn(-6.05f, 0);
        _world.Step();
        for (int step = 1; step <= 30; step++)
        {
            if (step == thrownAt)
            {
                _world.Attach(thrown, new Fling(0, distance: 1, seconds: 0.3f));
            }
            _world.MovePlatform(new(_platform, _start + (new Vector3(0, 0.15f, 0) * step), 0));
            _world.Step();
        }

        Assert.IsTrue(_navigator.CanStand(0, _world.View.GetPlace(thrown), 0), $"{_world.View.GetPlace(thrown)}");
    }

    [TestMethod]
    public void WhoeverGoesOntoTheGroundOfTheLandingDoesNotStandInAnother()
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId queues = CreateOn(-6.85f, 0);
        EntityId loses = CreateOn(-6.05f, 0);
        _world.Step();
        for (int step = 1; step <= 30; step++)
        {
            _world.MovePlatform(new(_platform, _start + (new Vector3(0, 0.15f, 0) * step), 0));
            _world.Step();
        }

        NavigationPlace place = _world.View.GetPlace(loses);
        Assert.IsTrue(_navigator.CanStand(0, place, 0), $"{place}");
        Assert.IsGreaterThan(0.79f, Vector3.Distance(place.Position, _world.View.GetPlace(queues).Position));
    }

    [TestMethod]
    [DataRow(0f, false)]
    [DataRow(0.05f, false)]
    [DataRow(-0.05f, false)]
    [DataRow(-0.05f, true, DisplayName = "Loaded after each step")]
    public void ALeapComesDownWhereItsLandingIsOnTheDeckByThen(float rise, bool isLoaded)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId rider = CreateOn(3, 0);
        EntityId comes = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(-7, 0, 0)) });
        _world.Step();
        for (int step = 1; step <= 14; step++)
        {
            if (step == 3)
            {
                _world.Attach(comes, new Jump(new NavigationPlace(At(-3, 0)), 0.4f, 1));
                _world.Attach(rider, new Jump(new NavigationPlace(At(3, 3)), 0.4f, 1));
            }
            _world.MovePlatform(new(_platform, _start + (new Vector3(0.05f, rise, 0) * step), 0));
            _world.Step();
            if (isLoaded)
            {
                Load();
            }
        }

        Assert.IsTrue(_world.View.TryGetPlatform(comes, out _));
        Assert.AreEqual(0, Vector3.Distance(new(-3, -1, 0), OffsetOf(comes)), 0.1f, $"{OffsetOf(comes)}");
        Assert.AreEqual(0, Vector3.Distance(new(3, -1, 3), OffsetOf(rider)), 0.1f, $"{OffsetOf(rider)}");
    }

    // The floor on which they were lifted is that of the world, so the deck passes below them and leaves them where they are.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WhoeverIsHeldWhileADeckComesInBelowThemAndGoesDownAgainComesDownOnTheFloor(bool isLoaded)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId held = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(-20, 0, 0)) });
        _world.Step();
        EntityId lift = _world.Attach(held, new Lift { Height = 1.2f });
        for (int step = 1; step <= 60; step++)
        {
            Vector3 at = step < 20 ? new(-20, 6 - (0.28f * step), 0) : new(-20, 0.68f - (0.1f * (step - 20)), 0);
            _world.MovePlatform(new(_platform, _start + at, 0));
            if (step == 40)
            {
                _world.End(lift);
            }
            _world.Step();
            if (isLoaded)
            {
                Load();
            }
        }

        Assert.AreEqual(0, Vector3.Distance(new(-20, 0, 0), _world.View.GetPlace(held).Position), 0.05f, $"{_world.View.GetPlace(held)}");
    }

    // The lift is higher than the volume of the platform.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false, DisplayName = "Held")]
    [DataRow(true, true, DisplayName = "Held, loaded after each step")]
    public void WhoeverIsInTheAirAsAPlatformLeavesComesDownOnItsDeck(bool isHeld, bool isLoaded)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId rider = CreateOn(2, 0);
        _world.Step();
        _world.Attach(rider, isHeld ? new Lift { Height = 3.5f, Seconds = 1 } : new Jump(new NavigationPlace(At(2, 0)), 0.8f, 3.5f));
        for (int step = -8; step <= 40; step++)
        {
            if (step > 0)
            {
                Move(step, isTurning: true);
            }
            else
            {
                _world.Step();
            }
            if (isLoaded)
            {
                Load();
            }
        }

        Assert.IsTrue(_world.View.TryGetPlatform(rider, out _));
        Assert.AreEqual(0, Vector3.Distance(new(2, -1, 0), OffsetOf(rider)), 0.06f, $"{OffsetOf(rider)}");
    }

    [TestMethod]
    [DataRow(0.15f, 0f)]
    [DataRow(0f, 0.15f, DisplayName = "The deck rises")]
    [DataRow(0f, -0.15f, DisplayName = "The deck sinks")]
    [DataRow(0.15f, 0f, 38, DisplayName = "The platform arrives during the fall")]
    public void WhoeverIsLetGoAboveADeckOnItsWayFallsAsAtItsStop(float aside, float rise, int arrivesAt = -1)
    {
        (int steps, Landed landed) = Fall(Vector3.Zero, arrivesAt: -1);
        (int stepsOnTheWay, Landed landedOnTheWay) = Fall(new(aside, rise, 0), arrivesAt);

        Assert.IsGreaterThan(8, steps);
        Assert.AreEqual(steps, stepsOnTheWay);
        Assert.AreEqual(landed.Height, landedOnTheWay.Height, 0.01f);
        Assert.AreEqual(landed.Speed, landedOnTheWay.Speed, 0.02f);

        (int Steps, Landed Landed) Fall(Vector3 way, int arrivesAt)
        {
            const int LetGoAt = 35;
            _world = CreateWorld();
            Begin(Vector3.Zero, hasGround: true);
            EntityId rider = CreateOn(2, 0);
            EntityId lift = _world.Attach(rider, new Lift { Height = 2 });
            List<Landed> landed = [];
            _world.Events.Listen<Landed>(told => landed.Add(told.Event));
            int step = 0;
            while (landed.Count == 0 && step < 100)
            {
                step++;
                if (step == LetGoAt)
                {
                    _world.End(lift);
                }
                if (way != Vector3.Zero && (arrivesAt < 0 || step <= arrivesAt))
                {
                    _world.MovePlatform(new(_platform, _start + (way * (arrivesAt < 0 ? step : arrivesAt - step)), 0) { HasArrived = step == arrivesAt });
                }
                _world.Step();
                _world.Events.Deliver();
            }
            Assert.AreEqual(0, Vector3.Distance(new(2, -1, 0), OffsetOf(rider)), 0.06f, $"{OffsetOf(rider)}");
            return (step - LetGoAt, landed.Single());
        }
    }

    [TestMethod]
    [DataRow(0.02f)]
    [DataRow(0f, DisplayName = "The floor is less than a step below the deck")]
    public void WhoeverFallsOntoADeckThatIsRemovedComesDownOnTheFloorBelow(float rise)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId rider = CreateOn(2, 0);
        EntityId lift = _world.Attach(rider, new Lift { Height = 2 });
        for (int step = 1; step <= 100; step++)
        {
            if (step <= 74)
            {
                _world.MovePlatform(new(_platform, _start + new Vector3(-0.3f * step, 0.6f + (rise * step), 0), 0));
            }
            if (step == 70)
            {
                _world.End(lift);
            }
            if (step == 75)
            {
                _world.Remove(_platform);
            }
            _world.Step();
        }

        NavigationPlace place = _world.View.GetPlace(rider);
        Assert.AreEqual(0, place.Position.Y, 0.05f, $"{place}");
        Assert.IsTrue(_navigator.CanStand(0, place, 0), $"{place}");
    }

    [TestMethod]
    [DataRow(0.6f)]
    [DataRow(3f)]
    public void WhoeverLandsAsThePlatformIsRemovedStandsOnTheFloor(float deckAt)
    {
        const int StepsInTheAir = 12;
        Begin(Vector3.Zero, hasGround: true);
        EntityId rider = CreateOn(2, 0);
        _world.MovePlatform(new(_platform, _start + new Vector3(-20, deckAt, 0), 0));
        _world.Step();
        _world.Attach(rider, new Jump(new NavigationPlace(At(2, 1)), StepsInTheAir / (float)TicksPerSecond, 1));
        for (int step = 1; step <= StepsInTheAir + 5; step++)
        {
            if (step == StepsInTheAir)
            {
                _world.Remove(_platform);
            }
            _world.Step();
        }

        Assert.AreEqual(0, _world.View.GetPlace(rider).Position.Y, 0.06f);
    }

    [TestMethod]
    public void ThePlatformThatIsRemovedBelowAJumperHadNotCarriedThem()
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId rider = CreateOn(2, 0);
        List<RideEnded> ended = [];
        _world.Events.Listen<RideEnded>(told => ended.Add(told.Event));
        Move(1, isTurning: true);
        _world.Attach(rider, new Jump(new NavigationPlace(At(2, 1)), 0.6f, 1));
        Move(2, isTurning: true);
        Move(3, isTurning: true);

        _world.Remove(_platform);
        _world.Step();
        _world.Events.Deliver();

        Assert.AreEqual(Vector3.Zero, Assert.ContainsSingle(ended).Velocity);
    }

    [TestMethod]
    [DataRow(8, 3f, 2f, 2f, DisplayName = "Removed during the rise")]
    [DataRow(60, 0.05f, 0.8f, 0.85f, DisplayName = "Removed while they are held low")]
    public void WhoeverIsHeldAboveADeckThatIsRemovedIsHeldAboveTheFloor(int removedAt, float deckAt, float height, float expected)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId rider = CreateOn(2, 0);
        _world.MovePlatform(new(_platform, _start + new Vector3(-20, deckAt, 0), 0));
        _world.Step();
        EntityId lift = _world.Attach(rider, new Lift { Height = height, RiseSeconds = 1 });
        for (int step = 1; step <= 100; step++)
        {
            if (step == removedAt)
            {
                _world.Remove(_platform);
            }
            _world.Step();
        }
        Assert.AreEqual(expected, _world.View.GetPlace(rider).Position.Y, 0.1f);
        Assert.AreEqual(0, _world.View.GetPlaceOnGround(rider).Position.Y, 0.06f);

        _world.End(lift);
        for (int step = 0; step < 40; step++)
        {
            _world.Step();
        }
        Assert.AreEqual(0, _world.View.GetPlace(rider).Position.Y, 0.06f);
    }

    [TestMethod]
    [DataRow(1.2f)]
    [DataRow(3.5f, DisplayName = "Above its volume")]
    public void WhoeverIsHeldWhileADeckComesInBelowThemComesDownOnTheDeck(float height)
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId held = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(-20, 0, 0)) });
        _world.Step();
        EntityId lift = _world.Attach(held, new Lift { Height = height });
        for (int step = 1; step <= 90; step++)
        {
            _world.MovePlatform(new(_platform, _start + new Vector3(-20 - (0.01f * step), 0.4f, 0), 0));
            if (step == 40)
            {
                _world.End(lift);
            }
            _world.Step();
        }

        Assert.IsTrue(_world.View.TryGetPlatform(held, out _));
        Assert.AreEqual(-1, OffsetOf(held).Y, 0.06f);
    }

    [TestMethod]
    public void WhoeverIsHeldJustBelowAGalleryComesDownOnTheirFloor()
    {
        _gallery = 2.8f;
        _world = CreateWorld();
        Begin(Vector3.Zero, hasGround: true);
        EntityId held = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 0.6f), Place = new NavigationPlace(new(-40, 0, 0)) });
        _world.Step();
        _world.Attach(held, new Lift { Height = 2, Seconds = 2 });
        for (int step = 0; step < 80; step++)
        {
            _world.Step();
        }

        Assert.AreEqual(0, _world.View.GetPlace(held).Position.Y, 0.06f);
    }

    [TestMethod]
    public void AJumpOnADeckThatCarriesJumpersGoesAsOnStillGround()
    {
        SetUp(carriesJumpers: true);
        Vector3[] still = Jump(moves: false);
        Vector3[] onTheWay = Jump(moves: true);

        for (int step = 0; step < still.Length; step++)
        {
            Assert.AreEqual(0, Vector3.Distance(still[step], onTheWay[step]), 0.06f, $"{step}: {still[step]} and {onTheWay[step]}");
        }

        Vector3[] Jump(bool moves)
        {
            _world = CreateWorld();
            Begin(Vector3.Zero, hasGround: true);
            EntityId rider = CreateOn(-2, 0);
            var course = new Vector3[20];
            for (int step = 0; step < course.Length; step++)
            {
                if (step == 2)
                {
                    _world.Attach(rider, new Jump(new NavigationPlace(At(2, 1)), 0.6f, 1));
                }
                if (moves)
                {
                    Move(step + 1, isTurning: true);
                }
                else
                {
                    _world.Step();
                }
                course[step] = OffsetOf(rider);
            }
            return course;
        }
    }

    // All directions are those of the deck. Gives where everybody is on it in the end.
    [TestMethod]
    public void ACreatureThatIsMadeAtTheEdgeOfADeckOnItsWayRides()
    {
        Begin(Vector3.Zero, hasGround: true);
        Move(1, isTurning: false);
        CylinderShape shape = new(0.4f, 1.8f);

        Assert.IsTrue(_world.View.TryFindRoom(shape, new NavigationPlace(At(-5.9f, 0)), within: 1, out NavigationPlace room));
        EntityId made = _world.Create(new NewEntity { States = [_life.WithFull()], Body = shape, Place = room });
        _world.Land();
        Vector3 offset = OffsetOf(made);
        for (int step = 2; step < 40; step++)
        {
            Move(step, isTurning: true);
        }

        Assert.IsTrue(_world.View.TryGetPlatform(made, out _));
        Assert.AreEqual(0, Vector3.Distance(offset, OffsetOf(made)), 0.01f);
    }

    [TestMethod]
    public void NoWayLeadsFromTheFloorOntoADeckThatIsJustAboveIt()
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId walker = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(-20, 0, 0)) });
        EntityId rider = CreateOn(-3, 0);
        EntityId walk = _world.Attach(walker, new Walk(new NavigationPlace(new(-9, 0, 0)), 3));
        _world.Step();
        _world.MovePlatform(new(_platform, _start + new Vector3(-6, 0.05f, 0), 0));
        _world.Step();

        Assert.IsFalse(_world.View.CanWalkTo(walker, new NavigationPlace(At(-3, 0)), within: 0));
        Assert.IsFalse(_world.View.CanWalkTo(walker, rider, within: 0));
        Assert.IsTrue(_world.View.CanWalkTo(walker, rider, within: 1));
        Assert.IsTrue(_world.View.CanWalkTo(rider, new NavigationPlace(At(3, 0)), within: 0));

        // Whoever was on the way to the floor below it goes on, also if they need another path.
        _navigator.SetObstacle(5, new(new(-15, 1, 0), new(1, 2, 6), 0));
        _world.Step();
        _world.Step();
        Assert.IsTrue(_world.View.Exists(walk));
    }

    [TestMethod]
    public void APlatformThatPassesOverTheGoalOfAWalkOnTheFloorChangesNothingOfIt()
    {
        CollectionAssert.AreEqual(Walk(new(0, 50, 0)), Walk(new(-16, 0, 0)));

        Vector3[] Walk(Vector3 platformAt)
        {
            _world = CreateWorld();
            Begin(Vector3.Zero, hasGround: true);
            EntityId walker = CreateOnFloor(-30, 0);
            CreateOnFloor(-27, 0.1f);
            _world.Attach(walker, new Walk(new NavigationPlace(new(-16, 0, 0)), 3));
            _world.MovePlatform(new(_platform, _start + platformAt, 0));
            var course = new Vector3[30];
            for (int step = 0; step < course.Length; step++)
            {
                // Something changes far away, so they look each time whether their way still holds, also the one around whoever stands there.
                _navigator.SetObstacle(5, new(new(-70, 1, step % 2), Vector3.One, 0));
                _world.Step();
                course[step] = _world.View.GetPlace(walker).Position;
            }
            return course;
        }

        EntityId CreateOnFloor(float x, float z) =>
            _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(x, 0, z)) });
    }

    [TestMethod]
    public void WhoeverReturnsToTheFloorDuringARideKeepsTheirPlace()
    {
        Begin(Vector3.Zero, hasGround: true);
        EntityId body = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(-20, 0, 0)) });
        _world.Leave(body);
        Move(1, isTurning: false);

        Assert.IsNull(_world.View.FindRoomToReturn(body, within: 2, out NavigationPlace? found));
        Assert.IsNull(found);
    }

    private Vector3[] Play(bool moves, bool isLoaded)
    {
        _world = CreateWorld();
        Begin(Vector3.Zero, hasGround: true);
        EntityId steered = CreateOn(-4, -4);
        EntityId[] overlap = [CreateOn(3, -3, isMovable: true), CreateOn(3.3f, -3.1f, isMovable: true)];
        EntityId walker = CreateOn(-4, 4);
        EntityId makesWay = CreateOn(0, 4.1f, isMovable: true);
        EntityId thrown = CreateOn(1, 0);
        EntityId hit = CreateOn(3.3f, 0);
        EntityId steer = default;
        for (int step = 1; step <= 80; step++)
        {
            if (step == 2)
            {
                _world.Attach(walker, new Walk(new NavigationPlace(At(4, 4)), 3) { Precedence = 1 });
                _world.Attach(thrown, new Fling(FacingOfDeck + (MathF.PI / 2), distance: 2, seconds: 0.2f));
            }
            if (step <= 40)
            {
                EntityId use = Steer(steered);
                steer = step == 1 ? use : steer;
            }
            else if (step == 41)
            {
                _world.End(steer);
            }
            if (moves)
            {
                Move(step, isTurning: true);
            }
            else
            {
                _world.Step();
            }
            if (isLoaded)
            {
                Load();
            }
        }
        return [.. new[] { steered, overlap[0], overlap[1], walker, makesWay, thrown, hit }.Select(OffsetOf)];
    }

    private float FacingOfDeck => _world.View.GetVolume(_platform).Shape.Facing;

    private EntityId Steer(EntityId body, int precedence = 0) => _world.Attach(body, new Steer(FacingOfDeck + (MathF.PI / 2), 2) { Precedence = precedence });

    private void Begin(Vector3 at, bool hasGround)
    {
        _start = at + Vector3.UnitY;
        _platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(2 * Half, 2.2f, 2 * Half)), _start), Rules = hasGround ? [new Opens()] : [] });
        _world.Step();
    }

    // At 3 m/s, and up only with a turn, by 18 degrees in a second.
    private void Move(int step, bool isTurning)
    {
        _world.MovePlatform(new(_platform, _start + (new Vector3(0.15f, isTurning ? 0.05f : 0, 0) * step), isTurning ? step * MathF.PI / 200 : 0));
        _world.Step();
    }

    private EntityId CreateOn(float x, float z, bool isMovable = false)
    {
        EntityId body = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(At(x, z)) });
        if (isMovable)
        {
            _movable.Add(body);
        }
        _world.Land();
        return body;
    }

    private Vector3 At(float x, float z) => PlatformFrame.Of(_world.View.GetVolume(_platform)).ToWorld(new(x, -1, z));

    private Vector3 OffsetOf(EntityId body) => _world.View.Keep(_world.View.GetPlace(body), _platform).Place.Position;

    private World CreateWorld() =>
        new(_schema, TicksPerSecond, seed: 1, navigator: MakeNavigator(), avoidance: new DotRecastAvoidance(1f / TicksPerSecond)) { ThrowsOnRuleError = true };

    private void Load()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: MakeNavigator(), avoidance: new DotRecastAvoidance(1f / TicksPerSecond));
        _world.ThrowsOnRuleError = true;
    }

    private DotRecastNavigator MakeNavigator()
    {
        _navigator = new(Settings);
        _navigator.Add(_gallery is { } height
            ? NavigationMesh.BuildRegions(new Dictionary<string, NavigationGeometry> { ["ground"] = FloorWithAStop(height) }, Settings).Single()
            : Ground);
        return _navigator;
    }

    private static NavigationGeometry FloorWithAStop(float? gallery = null) => new()
    {
        Vertices = gallery is { } height ? [.. Corners(-80, -Half, 20), .. Corners(-45, -35, 5).Select(corner => corner with { Y = height })] : Corners(-80, -Half, 20),
        Triangles = gallery is null ? [0, 1, 2, 0, 2, 3] : [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
        TriangleLayers = gallery is null ? [1, 1] : [1, 1, 1, 1],
        Stops = new Dictionary<ulong, NavigationStop> { [1] = new() { Name = "stop", Position = Vector3.Zero, Vertices = Corners(-Half, Half, Half), Triangles = [0, 1, 2, 0, 2, 3] } },
    };

    private static Vector3[] Corners(float from, float to, float halfWidth) => [new(from, 0, -halfWidth), new(from, 0, halfWidth), new(to, 0, halfWidth), new(to, 0, -halfWidth)];

    private sealed record Opens : RuleParameters, IPlatform
    {
        public bool Carries => true;
    }

    private sealed class OpensRule : Rule<Opens>, IOpenGround
    {
        public ulong? GetOpenGround(RuleAnswer rule) => rule.World.IsOnTheWay(rule.Owner) ? null : 1UL;
    }

    private sealed record Closes : RuleParameters;

    private sealed class ClosesRule : Rule<Closes>, IBlock
    {
        public Blocking GetBlocking(RuleAnswer rule) => Blocking.Ground;
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}
