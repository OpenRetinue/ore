// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>The part an owner can have in an operation, besides being what it happened to. For
/// <see cref="IReactInRole{TEvent, TRole}"/>.</summary>
public interface IRole;

/// <summary>Whoever did it.</summary>
public readonly record struct AsSource : IRole;

/// <summary>What it was done with, such as a projectile.</summary>
public readonly record struct AsMeans : IRole;

/// <summary>Where it happened. The world is a place of every operation.</summary>
public readonly record struct AsPlace : IRole;

/// <summary>It happened to a member of the owner, which is a group. If it happened to several members, the group is told once for each.
/// </summary>
/// <param name="Who">The member.</param>
public readonly record struct AsMember(EntityId Who) : IRole;
