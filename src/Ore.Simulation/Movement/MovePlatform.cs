// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Moves a platform, such as a lift, a ferry or a cart, and turns it, and with it all that rides on it. A platform is a volume that nobody
/// carries, whose shape is the space on its deck. Ask for it in each step of the ride, before the bodies move, such as in
/// <see cref="Rules.StepPhase.RunningOrders"/>.
/// <para>The ride begins with the first of these requests and lasts until one says <see cref="HasArrived"/>. Whoever stands or lies in the volume as it begins
/// rides, also the dead and those who sleep, and so do items on the ground and volumes whose middle is in it and that are no wider. Whoever comes into it on the way rides from
/// then on, and whoever leaves it no longer does. Riders keep their place on the deck and their facing to it. Of what they do only
/// <see cref="Formations.KeepPlace"/> can end. On a deck with ground they walk to places there, are steered and make way as on any other ground, and a walk to elsewhere waits, see <see cref="Walk"/>. A throw takes them no farther than the ground of the deck goes. On a deck without ground they stay in their place.</para>
/// <para>Those who ride hear <see cref="RideBegan"/> and <see cref="RideEnded"/>. A rule that remembers places keeps them on the deck with these, as <see cref="KeptPlace"/>.</para></summary>
/// <param name="Platform">The volume.</param>
/// <param name="Position">Where the middle of its shape comes to be, in world coordinates.</param>
/// <param name="Facing">How its shape is turned there, as <see cref="Volumes.VolumeShape.Facing"/>. Something round has none.</param>
public readonly record struct MovePlatform(EntityId Platform, Vector3 Position, float Facing = 0)
{
    /// <summary>Whether the ride ends with this move. Riders then stand on the ground that is there.</summary>
    public bool HasArrived { get; init; }
}
