// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Formations;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>How the engine's own state of the rules is saved.</summary>
[JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter)])]
[JsonSerializable(typeof(ApproachState))]
[JsonSerializable(typeof(BodyBlocking))]
[JsonSerializable(typeof(CylinderShape))]
[JsonSerializable(typeof(DefinitionId))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(FaceState))]
[JsonSerializable(typeof(FactEntry))]
[JsonSerializable(typeof(FormationState))]
[JsonSerializable(typeof(GridCell))]
[JsonSerializable(typeof(GatherState))]
[JsonSerializable(typeof(OrderedWalk))]
[JsonSerializable(typeof(Hitbox))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(LifeCondition))]
[JsonSerializable(typeof(Lifetime))]
[JsonSerializable(typeof(LostClaim))]
[JsonSerializable(typeof(MissedEnd))]
[JsonSerializable(typeof(NavigationObstacle))]
[JsonSerializable(typeof(NavigationPlace))]
[JsonSerializable(typeof(KeptPlace))]
[JsonSerializable(typeof(GroundSeen))]
[JsonSerializable(typeof(PlaceAround))]
[JsonSerializable(typeof(SharedSearchSeen))]
[JsonSerializable(typeof(PlaceOnDeck))]
[JsonSerializable(typeof(DeckOfPlatform))]
[JsonSerializable(typeof(PlatformStep))]
[JsonSerializable(typeof(ProjectileState))]
[JsonSerializable(typeof(RuleDuration))]
[JsonSerializable(typeof(RuleTimer))]
[JsonSerializable(typeof(SleepReasons))]
[JsonSerializable(typeof(SteerState))]
[JsonSerializable(typeof(StruckBody))]
[JsonSerializable(typeof(FlingState))]
[JsonSerializable(typeof(JumpState))]
[JsonSerializable(typeof(AloftState))]
[JsonSerializable(typeof(OverTimeState))]
[JsonSerializable(typeof(AbsorbsState))]
[JsonSerializable(typeof(TurnWait))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(Vector3))]
[JsonSerializable(typeof(VolumeState))]
[JsonSerializable(typeof(WalkState))]
[JsonSerializable(typeof(LocalPathProgress))]
[JsonSerializable(typeof(WeakId))]
[JsonSerializable(typeof(WorldState))]
internal sealed partial class RuleForms : JsonSerializerContext;
