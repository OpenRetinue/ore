// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Lets a body walk to the nearest of some places, until <see cref="WalkEnded"/> tells how it went. It takes the place of the
/// walk before it. It stands still while its body is held, and ends when that goes down, dies or leaves.</summary>
/// <remarks>On a platform that is on the way it goes on if a way on the deck leads to one of its goals, and waits for the arrival if none does (<see cref="WalkWait.Ride"/>). As the ride begins, or the walk
/// on the way, it keeps only the nearest of them, in a straight line, which then goes along with the platform. It goes there with <see cref="Speed"/>, also after the arrival, and no
/// longer looks at <see cref="ArrivesAt"/>.</remarks>
public sealed record Walk : RuleParameters, IMover
{
    /// <param name="goal">Where to.</param>
    /// <param name="speed">In metres per second. Rules contribute to it on the way, see <see cref="MoveSpeed"/>.</param>
    /// <param name="range">How near is near enough, in metres.</param>
    /// <exception cref="ArgumentException">A number is not finite, the speed is not positive, or the range is negative.</exception>
    public Walk(NavigationPlace goal, float speed, float range = 0)
        : this(new WalkGoals(new ReadOnlySpan<NavigationPlace>(in goal)), speed, range, nameof(goal))
    {
    }

    /// <param name="goals">The places to choose from. The shortest walk wins.</param>
    /// <param name="speed">In metres per second. Rules contribute to it on the way, see <see cref="MoveSpeed"/>.</param>
    /// <param name="range">How near is near enough, in metres.</param>
    /// <exception cref="ArgumentException">There is no goal, a number is not finite, the speed is not positive, or the range is
    /// negative.</exception>
    [JsonConstructor]
    public Walk(IReadOnlyList<NavigationPlace> goals, float speed, float range = 0)
        : this(Copy(goals), speed, range, nameof(goals))
    {
    }

    internal Walk(ReadOnlySpan<NavigationPlace> goals, float speed, float range = 0)
        : this(new WalkGoals(goals), speed, range, nameof(goals))
    {
    }

    private Walk(WalkGoals goals, float speed, float range, string parameter)
    {
        Goals = goals;
        Speed = speed;
        Range = range;
        bool areFinite = goals.Count > 0;
        for (int index = 0; index < goals.Count; index++)
        {
            areFinite &= BodyBounds.IsFinite(goals[index].Position);
        }
        if (!areFinite)
        {
            throw new ArgumentException("A walk needs goals, all of them finite.", parameter);
        }
        if (!(speed > 0 && float.IsFinite(speed)) || !(range >= 0 && float.IsFinite(range)))
        {
            throw new ArgumentException($"Nobody walks {speed} metres per second to within {range} metres.");
        }
    }

    /// <summary>The places to choose from. The shortest walk wins.</summary>
    public IReadOnlyList<NavigationPlace> Goals { get; private init; }

    private static WalkGoals Copy(IReadOnlyList<NavigationPlace> goals)
    {
        ArgumentNullException.ThrowIfNull(goals);
        return new WalkGoals([.. goals]);
    }

    /// <summary>In metres per second, before what rules contribute. With <see cref="ArrivesAt"/> it is what the walker is used to, and one that has to set out faster is told in the log.</summary>
    public float Speed { get; }

    /// <summary>The step at whose end it is to be there, or null for whenever <see cref="Speed"/> takes it there. Its speed is then the rest of the way by the rest of the time, so whoever was
    /// held up catches up. Of what rules contribute to the speed, only that they cannot move at all counts.</summary>
    public long? ArrivesAt
    {
        get => (Goals as SpecialWalkGoals)?.ArrivesAt;
        init => Goals = value == ArrivesAt ? Goals : new SpecialWalkGoals((WalkGoals)Goals, value, MostSpeed, Faces);
    }

    /// <summary>How fast it may go at most to be there at <see cref="ArrivesAt"/>, in metres per second. With null it is twice the speed with which it sets out. Whoever would need more is late.</summary>
    public float? MostSpeed
    {
        get => (Goals as SpecialWalkGoals)?.MostSpeed;
        init => Goals = value == MostSpeed ? Goals : new SpecialWalkGoals((WalkGoals)Goals, ArrivesAt, value, Faces);
    }

    /// <summary>What the body faces on the way, so that it goes backward or sideways, or null for where it goes. Its <see cref="Face.Priority"/> and <see cref="Face.TurnsWalkers"/> do not count, and a
    /// <see cref="Face"/> on the body that turns walkers comes first. Whoever faces somebody who is removed or away turns to where they go.</summary>
    public Face? Faces
    {
        get => (Goals as SpecialWalkGoals)?.Faces;
        init => Goals = Equals(value, Faces) ? Goals : new SpecialWalkGoals((WalkGoals)Goals, ArrivesAt, MostSpeed, value);
    }

    // Whoever was held up for half of the time can still be there. More looks as if they were thrown there.
    internal const float CatchUp = 2;

    /// <summary>How near is near enough, in metres. Whoever finds somebody standing where they would come within it ends elsewhere within it,
    /// if there is room.</summary>
    public float Range { get; internal init; }

    /// <summary>Whether it goes through everybody, such as in a scene. Others still avoid it.</summary>
    public bool IgnoresOthers { get; init; }

    /// <summary>Who makes way where walkers meet, such as followers for their leader. One with a higher number neither avoids those
    /// who walk with a lower one nor is pushed by them, and they do both. Whoever stands and may be moved counts as 0, and so is pushed
    /// aside by a walker above that. Those who keep their place are always avoided. <see cref="MovementOptions.PrecedenceOf"/> can raise it. Where more ask for a path
    /// than a step has room for, a higher number also searches first among those with the same <see cref="MovementOptions.PathPriorityOf"/>, which
    /// is the one for whoever the player leads.</summary>
    public int Precedence { get; init; }

    /// <summary>Whether it goes to the nearest place that can be reached if no way leads to a goal. It ends there with
    /// <see cref="WalkResult.NoPath"/> all the same.</summary>
    public bool AllowsPartialPath { get; init; }

    /// <summary>How far around its goal it pushes aside those who stand and may be moved, in metres, in place of going around them. It is for whoever
    /// wants to stand where they are, such as in a ring around a target, and not to get past them.</summary>
    /// <exception cref="ArgumentException">It is negative or not finite.</exception>
    public float GoalPushRange
    {
        get;
        init => field = value >= 0 && float.IsFinite(value) ? value
            : throw new ArgumentException($"Nobody pushes others aside within {value} metres of a goal.");
    }

    /// <summary>Whether the other leads to the same places in the same way.</summary>
    public bool Equals(Walk? other) =>
        other is not null
        && ((WalkGoals)Goals).HasSame((WalkGoals)other.Goals)
        && Speed == other.Speed
        && ArrivesAt == other.ArrivesAt
        && MostSpeed == other.MostSpeed
        && Equals(Faces, other.Faces)
        && Range == other.Range
        && IgnoresOthers == other.IgnoresOthers
        && Precedence == other.Precedence
        && AllowsPartialPath == other.AllowsPartialPath
        && GoalPushRange == other.GoalPushRange
        && While == other.While;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Goals[0], Goals.Count, Speed, Range, IgnoresOthers, Precedence, AllowsPartialPath, GoalPushRange);
}
