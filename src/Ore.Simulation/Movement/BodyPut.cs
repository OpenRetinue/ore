// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A body was put somewhere without walking there. The others that were put with it have their new places too.</summary>
public readonly record struct BodyPut(EntityId Body, NavigationPlace Place);
