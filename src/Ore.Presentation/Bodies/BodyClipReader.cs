// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Presentation.Bodies;

/// <summary>Finds which clip a body plays from the state alone, as its model shows it, for <c>clipOf</c> of <see cref="RagdollRules.AddRagdolls"/>. What only the
/// picture knows is left out: with which foot somebody walks, reactions such as to being struck, and what fades out.</summary>
/// <param name="reader">Reads what a body does. For the clips to take the same turns it is made as the one of the models.</param>
/// <param name="bodyOf">Gives the body that shows somebody, or null if there is none.</param>
public sealed class BodyClipReader(IBodyReader reader, Func<WorldView, EntityId, BodyDefinition?> bodyOf)
{
    // Slower than this a body is shown standing.
    private const float LeastSpeed = 0.1f;

    private readonly Dictionary<Known, StanceClips> _clips = [];
    private readonly List<EntityId> _rules = [];

    /// <summary>Finds the clip, or null if the body stands or has none. For somebody who has just died it is what they did until then.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Whose body.</param>
    /// <param name="lengths">How long the clips are. A clip that is not there counts as one that the body lacks. What is worked out from them is kept for as long as this reader, so they do not
    /// change, and are the same object each time.</param>
    public ClipMoment? Read(WorldView world, EntityId who, IClipLengths lengths)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(lengths);
        if (bodyOf(world, who) is not { } body)
        {
            return null;
        }
        BodyReading reading = reader.Read(world, who) with { Condition = BodyCondition.Up };
        StanceClips clips = FindClips(body, body.Stances[body.FindStance(reading.Held)], lengths);
        if (reading is { Pose: BodyPose.StandingForJump, JumpStand: { } stand })
        {
            if (clips is { JumpParts: { } parts, Jump: { } jump } && parts.FindPart(stand.Stage, jump.Seconds) is { } part)
            {
                return ShowPart(jump.Clip, part, stand.Share, stand.StageSeconds);
            }
            reading = reading.WithoutStand;
        }
        return reading.Pose switch
        {
            BodyPose.Thrown => Fly(world, who, clips, reading),
            BodyPose.Acting => Act(clips, reading.Action!.Value),
            BodyPose.Performing => Perform(clips, reading.Clip!.Value, lengths),
            _ => Go(world.GetVelocity(who).Length(), reading.WayAngle, clips) ?? clips.Stand,
        };
    }

    private StanceClips FindClips(BodyDefinition body, BodyStance stance, IClipLengths lengths)
    {
        Known known = new(body, stance, lengths);
        if (!_clips.TryGetValue(known, out StanceClips? clips))
        {
            _clips[known] = clips = new StanceClips(body, stance, lengths);
        }
        return clips;
    }

    private ClipMoment? Fly(WorldView world, EntityId who, StanceClips clips, in BodyReading reading)
    {
        if (reading.IsAloft && clips.Aloft is { } held)
        {
            return new ClipMoment(held.Clip, 0, 1, Repeats: true);
        }
        if ((reading.IsJump ? clips.Jump : clips.Thrown) is not { } flight)
        {
            return clips.Stand;
        }
        _rules.Clear();
        world.FindRules(who, _rules);
        float lasts = 0;
        foreach (EntityId rule in _rules)
        {
            lasts = world.GetParameters(rule) switch
            {
                Jump jump => jump.Seconds,
                Fling fling => fling.Seconds,
                _ => lasts,
            };
        }
        (float From, float To) part = (reading.IsJump ? clips.JumpParts?.FindPart(JumpStage.InTheAir, flight.Seconds) : null) ?? (0, flight.Seconds);
        return ShowPart(flight.Clip, part, reading.Flight!.Value, lasts);
    }

    private static ClipMoment ShowPart(string clip, (float From, float To) part, float share, float lasts) =>
        new(clip, float.Lerp(part.From, part.To, Math.Clamp(share, 0, 1)), lasts > 0 ? (part.To - part.From) / lasts : 0, Repeats: false);

    private static ClipMoment? Act(StanceClips clips, in BodyAction action)
    {
        ActionClips set = clips.OtherActions;
        for (int index = 0; index < (action.Kinds?.Count ?? 0); index++)
        {
            if (clips.Actions.TryGetValue(action.Kinds![index].Value, out ActionClips? found))
            {
                set = found;
                break;
            }
        }
        if (set.Mains.Length == 0)
        {
            return clips.Stand;
        }
        MainClip main = set.Mains[(action.Turn ?? 0) % set.Mains.Length];
        ActionPhases phases = new(action, main.Seconds, MathF.Min(main.Action.HitAt, main.Seconds), main.RecoverSeconds, set.Enter?.Seconds, set.Hold is not null);
        ActionMoment now = phases.At(action.Elapsed);
        string clip = now.Part switch
        {
            ActionPart.Enter => set.Enter!.Value.Clip,
            ActionPart.Hold => set.Hold!,
            ActionPart.Recover => main.Action.Recover!,
            _ => main.Action.Clip,
        };
        return new ClipMoment(clip, now.Seconds, now.Rate, Repeats: now.Part == ActionPart.Hold);
    }

    private static ClipMoment? Perform(StanceClips clips, in CurrentClip wanted, IClipLengths lengths)
    {
        string name = clips.Reactions.GetValueOrDefault(wanted.Name, wanted.Name);
        if (lengths.GetSeconds(name) is not { } length)
        {
            return clips.Stand;
        }
        float rate = length / wanted.Seconds;
        return new ClipMoment(name, wanted.Elapsed * rate, wanted.IsOver ? 0 : rate * wanted.Rate, Repeats: false);
    }

    private static ClipMoment? Go(float speed, float? wayAngle, StanceClips clips)
    {
        if (speed < LeastSpeed || clips.Gait is not { } gait)
        {
            return null;
        }
        GaitPace pace = gait.GetPace(speed);
        LongClip shown = clips.Going[pace.Share < 0.5f ? pace.Slower : pace.Faster];
        float cycles = pace.CyclesPerSecond;
        if (wayAngle is { } angle)
        {
            GaitWay way = clips.GaitWays!.Find(angle);
            shown = clips.Ways[(int)way.Side] ?? shown;
            cycles = clips.GaitWays.GetCyclesPerSecond(way, pace, speed);
        }
        return new ClipMoment(shown.Clip, 0, cycles * shown.Seconds, Repeats: true);
    }

    // By reference, since comparing the definitions by their values would go through all that they hold.
    private readonly record struct Known(BodyDefinition Body, BodyStance Stance, IClipLengths Lengths)
    {
        public bool Equals(Known other) => ReferenceEquals(Body, other.Body) && ReferenceEquals(Stance, other.Stance) && ReferenceEquals(Lengths, other.Lengths);

        public override int GetHashCode() =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(Body), RuntimeHelpers.GetHashCode(Stance), RuntimeHelpers.GetHashCode(Lengths));
    }
}
