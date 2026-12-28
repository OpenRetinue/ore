// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;

namespace Ore.Presentation.Bodies;

/// <summary>The clips that a body has for all that it does in one of its stances, with their lengths. A clip without a length counts as one that the body lacks.</summary>
internal sealed class StanceClips
{
    /// <param name="body">The body.</param>
    /// <param name="stance">One of its stances.</param>
    /// <param name="lengths">How long the clips are.</param>
    public StanceClips(BodyDefinition body, BodyStance stance, IClipLengths lengths)
    {
        Stand = lengths.GetSeconds(stance.Idle) is null ? null : new ClipMoment(stance.Idle, 0, 0, Repeats: true);
        Aloft = Find(body.FindClip(stance, static one => one.Aloft));
        string? thrown = body.FindClip(stance, static one => one.Thrown);
        Thrown = Find(thrown);
        JumpParts = body.FindClip(stance, static one => one.Jump);
        Jump = Find(JumpParts?.Clip ?? thrown);
        Reactions = body.Combine(stance, static one => one.Reactions);
        foreach ((string kind, ActionSet set) in body.FindActions(stance))
        {
            ActionClips clips = new(
                [.. set.Clips.Where(one => lengths.GetSeconds(one.Clip) is > 0).Select(one => new MainClip(one, lengths.GetSeconds(one.Clip)!.Value, Find(one.Recover)?.Seconds))],
                Find(set.Enter),
                Find(set.Hold)?.Clip);
            if (kind.Length == 0)
            {
                OtherActions = clips;
            }
            else if (clips.Mains.Length > 0)
            {
                Actions[kind] = clips;
            }
        }
        if (lengths.GetSeconds(stance.Walk.Clip) is > 0 && (stance.Run is null || lengths.GetSeconds(stance.Run.Clip) is > 0))
        {
            ClipSpeed[] going = stance switch
            {
                { Run: null } => [stance.Walk],
                { Run: { } run, Sprint: { } sprint } when lengths.GetSeconds(sprint.Clip) is > 0 => [stance.Walk, run, sprint],
                { Run: { } run } => [stance.Walk, run],
            };
            Going = [.. going.Select(one => new LongClip(one.Clip, lengths.GetSeconds(one.Clip)!.Value))];
            Ways = [null, Find(stance.WalkBack?.Clip), Find(stance.WalkLeft?.Clip), Find(stance.WalkRight?.Clip)];
            GaitWays = new GaitWays(ClipOf(stance.WalkBack, Ways[1]), ClipOf(stance.WalkLeft, Ways[2]), ClipOf(stance.WalkRight, Ways[3]));
            Gait = new Gait([.. going.Select((one, index) => new GaitClip(one.Speed, Going[index].Seconds))]);
        }

        static GaitClip? ClipOf(ClipSpeed? clip, LongClip? found) => found is { Seconds: > 0 and var seconds } ? new GaitClip(clip!.Speed, seconds) : null;

        LongClip? Find(string? clip) => clip is not null && lengths.GetSeconds(clip) is { } seconds ? new LongClip(clip, seconds) : null;
    }

    public ClipMoment? Stand { get; }

    public LongClip? Aloft { get; }

    public LongClip? Thrown { get; }

    /// <summary>The clip of a jump, which is that of being thrown for a body that names none.</summary>
    public LongClip? Jump { get; }

    /// <summary>Where in <see cref="Jump"/> the takeoff and the landing are, or null for a body that names none.</summary>
    public JumpClip? JumpParts { get; }

    /// <summary>The clips by the names that content asks for, where the two differ.</summary>
    public Dictionary<string, string> Reactions { get; }

    /// <summary>By the id or a mark of the ability, only those with a clip of the effect.</summary>
    public Dictionary<string, ActionClips> Actions { get; } = [];

    /// <summary>For any other ability. It can be without a clip.</summary>
    public ActionClips OtherActions { get; } = new([], null, null);

    /// <summary>The clips of the gait, from the slowest to the fastest.</summary>
    public LongClip[] Going { get; } = [];

    /// <summary>The clips of walking elsewhere than the body faces, by the <see cref="GaitSide"/>, none for forward.</summary>
    public LongClip?[] Ways { get; } = [];

    /// <summary>Chooses of <see cref="Ways"/>. It is there with the <see cref="Gait"/>.</summary>
    public GaitWays? GaitWays { get; }

    /// <summary>The gait, or null for a body that cannot be shown walking, or running if it names a clip for that.</summary>
    public Gait? Gait { get; }
}

/// <summary>A clip and its length.</summary>
internal readonly record struct LongClip(string Clip, float Seconds);

/// <summary>A clip of an effect, its length and that of the clip that follows it, if there is one.</summary>
internal readonly record struct MainClip(ActionClip Action, float Seconds, float? RecoverSeconds);

/// <summary>The clips of a kind of action: those of the effect, the one that raises the body, and the one that is repeated after that.</summary>
internal sealed record ActionClips(MainClip[] Mains, LongClip? Enter, string? Hold);
