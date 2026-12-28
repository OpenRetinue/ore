// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.AI.Targets;

/// <summary>Somebody whom an actor may attack, with what its formulas read about them.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Threat">How much of a threat they are now.</param>
/// <param name="SecondsSinceThreat">The seconds since that last rose, or infinity if it never did.</param>
/// <param name="Distance">How far away the actor knows them to be, in metres.</param>
/// <param name="IsAttackedByLeader">Whether they are the target of whom the actor guards, or of their leader.</param>
/// <param name="IsSeen">Whether they were in sight of the actor at its last look.</param>
/// <param name="Leader">Whom the actor guards, or else their leader, or the default.</param>
internal readonly record struct KnownEnemy(EntityId Who, double Threat, double SecondsSinceThreat, float Distance, bool IsAttackedByLeader, bool IsSeen, EntityId Leader);
