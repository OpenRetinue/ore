// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Orders;

namespace Ore.Presentation.Bodies;

/// <summary>Whether somebody is up, down or dead, as the life of the world says.</summary>
public enum BodyCondition
{
    /// <summary>It can act.</summary>
    Up,
    /// <summary>It cannot act, but lives.</summary>
    Down,
    /// <summary>Healing does nothing for it.</summary>
    Dead,
}

/// <summary>What somebody does with their body in an ability, and how far they have come.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="WindUp">Seconds until the effect.</param>
/// <param name="Lasts">Seconds for which it goes on after that.</param>
/// <param name="Recovery">Seconds from there to the end.</param>
/// <param name="Elapsed">Seconds since the wind-up began.</param>
/// <param name="Kinds">The swing if there is one, the id of the ability and its marks, or null if the reader does not tell.</param>
public readonly record struct BodyAction(DefinitionId Ability, float WindUp, float Lasts, float Recovery, float Elapsed, IReadOnlyList<DefinitionId>? Kinds = null)
{
    /// <summary>The <see cref="Simulation.Combat.WeaponSwing"/> that was drawn for it, or null. It stands before the ability in <see cref="Kinds"/>, so that a body can have clips for it.</summary>
    public DefinitionId? Swing { get; init; }

    /// <summary>Whether that swing has more blows after the one at the effect, so that its clip goes on through them.</summary>
    public bool HasLaterBlows { get; init; }

    /// <summary>How many actions it began before this one, by which a body uses several clips in turns, or null if the reader does not tell, and then each body counts for itself.</summary>
    public int? Turn { get; init; }
}

/// <summary>An item that a body holds and uses, with the marks of its kind.</summary>
public readonly record struct HeldThing(DefinitionId Item, IReadOnlyList<DefinitionId> Marks);

/// <summary>What the world says that a body does now. It is asked at any time, such as when the body appears, comes into view or is loaded,
/// and not told from events, so that it is right then too.</summary>
/// <param name="Condition">Whether it is up, down or dead.</param>
/// <param name="Action">What it does with an ability, or null.</param>
/// <param name="Held">What it holds and uses, or null if the reader does not tell. The list is the same one until it changes.</param>
/// <param name="Flight">How far it has come in a jump or a throw, from 0 to 1, or null if it is on the ground. It stays at 1 for somebody who lies limp after a throw and has no bones.</param>
public readonly record struct BodyReading(BodyCondition Condition, BodyAction? Action = null, float? Flight = null, IReadOnlyList<HeldThing>? Held = null)
{
    /// <summary>Whether its bones fall or lie as a ragdoll, as <see cref="Ore.Simulation.WorldView.IsRagdoll"/> says, so that the host
    /// stops its animation and blends into them.</summary>
    public bool IsRagdoll { get; init; }

    /// <summary>Whether its <see cref="Flight"/> is a jump of its own and not a throw.</summary>
    public bool IsJump { get; init; }

    /// <summary>How far it is in standing before the takeoff or after the landing of a jump, or null. A body whose <see cref="BodyStance.Jump"/> has no part for that is shown as <see cref="WithoutStand"/>.</summary>
    public JumpProgress? JumpStand { get; init; }

    /// <summary>The same without <see cref="JumpStand"/>.</summary>
    public BodyReading WithoutStand => this with { JumpStand = null };

    /// <summary>Whether something holds it in the air. Its <see cref="Flight"/> stays halfway then.</summary>
    public bool IsAloft { get; init; }

    /// <summary>The clip that content has it play, or null.</summary>
    public CurrentClip? Clip { get; init; }

    /// <summary>What it looks at while it does the rest, or null.</summary>
    public GazeTarget? Gaze { get; init; }

    /// <summary>To what its left hand reaches while it does the rest, or null.</summary>
    public ReachTarget? LeftReach { get; init; }

    /// <summary>The same for its right hand.</summary>
    public ReachTarget? RightReach { get; init; }

    /// <summary>The angle from its facing to where it goes, in radians from -π to π and to its left above 0, for somebody who walks but is turned to something else, or null. See
    /// <see cref="Ore.Simulation.WorldView.TryGetWayAngle"/>.</summary>
    public float? WayAngle { get; init; }

    /// <summary>What it is, of which exactly one holds.</summary>
    public BodyPose Pose =>
        Condition == BodyCondition.Dead ? BodyPose.Dead
        : Condition == BodyCondition.Down ? BodyPose.Down
        : Flight is not null ? BodyPose.Thrown
        : JumpStand is not null ? BodyPose.StandingForJump
        : Action is not null ? BodyPose.Acting
        : Clip is not null ? BodyPose.Performing
        : BodyPose.Moving;
}

/// <summary>What a body is shown as doing, of which exactly one holds.</summary>
public enum BodyPose
{
    /// <summary>Standing, walking or running.</summary>
    Moving,
    /// <summary>Doing something with an ability, as <see cref="BodyReading.Action"/> says.</summary>
    Acting,
    /// <summary>Playing a clip that content names, as <see cref="BodyReading.Clip"/> says.</summary>
    Performing,
    /// <summary>In the air of a jump or a throw, or held there.</summary>
    Thrown,
    /// <summary>Standing before or after a jump, as <see cref="BodyReading.JumpStand"/> says.</summary>
    StandingForJump,
    /// <summary>Lying, and alive.</summary>
    Down,
    /// <summary>Lying, and dead.</summary>
    Dead,
}

/// <summary>Tells a body what the world says that it does.</summary>
public interface IBodyReader
{
    /// <summary>What the world says that somebody does now.</summary>
    BodyReading Read(Ore.Simulation.WorldView world, Ore.Simulation.State.EntityId who);
}
