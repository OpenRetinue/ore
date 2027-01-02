// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes.Planning;

namespace Ore.Narrative.Scenes.Running;

/// <summary>Where a scene was when a save at a waypoint was taken, or when it was put aside, so that it goes on there. It names people and steps, and holds nobody of a world.</summary>
/// <param name="Plan">The <see cref="ScenePlan.Fingerprint"/> of the steps to which the numbers belong.</param>
/// <param name="Main">Where its steps are.</param>
internal sealed record ScenePlace(ulong Plan, SavedLine Main)
{
    /// <summary>As <see cref="RunState.Signals"/>.</summary>
    public string? Signals { get; init; }

    /// <summary>As <see cref="RunState.Moments"/>.</summary>
    public UInt128 Moments { get; init; }

    /// <summary>As <see cref="RunState.Free"/>.</summary>
    public UInt128 Free { get; init; }

    /// <summary>The roles for whom it waits also if they are free, one bit for each, since a step is about them.</summary>
    public UInt128 Wanted { get; init; }

    /// <summary>As <see cref="RunState.Places"/>.</summary>
    public string? Places { get; init; }

    /// <summary>As <see cref="RunState.IsCameraBack"/>.</summary>
    public bool IsCameraBack { get; init; }

    /// <summary>Whether a stronger scene had taken the camera from it.</summary>
    public bool IsCameraLost { get; init; }

    /// <summary>As <see cref="RunState.Failures"/>.</summary>
    public string? Failures { get; init; }

    /// <summary>Whoever took part.</summary>
    public IReadOnlyList<SavedMember> Cast { get; init; } = [];

    /// <summary>What steps had begun that lasts with the scene, in that order.</summary>
    public IReadOnlyList<SavedGift> Gifts { get; init; } = [];

    /// <summary>What it showed.</summary>
    public IReadOnlyList<SavedShownStep> Shown { get; init; } = [];

    /// <summary>Whether it goes on without the camera that it takes at its beginning.</summary>
    public bool IsWithoutCamera => IsCameraBack || IsCameraLost;

    public SavedMember? Find(string role)
    {
        for (int index = 0; index < Cast.Count; index++)
        {
            if (Cast[index].Role == role)
            {
                return Cast[index];
            }
        }
        return null;
    }

    public bool IsFree(ScenePlan plan, string role) => Has(Free, plan, role);

    /// <summary>Whether it does not go on without whoever had a role.</summary>
    public bool Needs(ScenePlan plan, string role) => !IsFree(plan, role) || Has(Wanted, plan, role);

    private static bool Has(UInt128 roles, ScenePlan plan, string role) => plan.NumberOfRole(role) is >= 0 and int number && (roles & UInt128.One << number) != 0;
}

/// <summary>A line of steps that had not ended.</summary>
/// <param name="Line">As <see cref="SceneLine.Line"/>.</param>
/// <param name="Index">As <see cref="LineState.Index"/>.</param>
internal sealed record SavedLine(string Line, int Index)
{
    /// <summary>How long ago the step began, or null if it had not.</summary>
    public double? Seconds { get; init; }

    /// <summary>As <see cref="LineState.Signals"/>.</summary>
    public string? Signals { get; init; }

    /// <summary>As <see cref="LineState.Heard"/>.</summary>
    public string? Heard { get; init; }

    /// <summary>As <see cref="LineState.HasFailed"/>.</summary>
    public bool HasFailed { get; init; }

    /// <summary>As <see cref="LineState.Next"/>.</summary>
    public int Next { get; init; }

    /// <summary>Those that the step had begun and that had not ended.</summary>
    public IReadOnlyList<SavedLine> Lines { get; init; } = [];
}

/// <summary>Somebody who took part.</summary>
/// <param name="Role">Their role, or null for somebody who was there since the scene takes control.</param>
/// <param name="Name">The name of somebody without a role, or whose role the game names, since that can be somebody else after the load. Null if they have none.</param>
internal sealed record SavedMember(string? Role, DefinitionId? Name)
{
    /// <summary>Where they stood, or null for somebody whom the scene did not hold.</summary>
    public Vector3? At { get; init; }

    public float Facing { get; init; }

    /// <summary>Where a prop was, as a scene writes it, or null if it was nowhere or whoever wears it had it.</summary>
    public string? To { get; init; }

    /// <summary>How large the prop was, as a share of its size.</summary>
    public float Scale { get; init; } = 1;
}

/// <summary>Something that lasts with the scene.</summary>
/// <param name="Step">The place of the step that began it.</param>
/// <param name="Who">For a command, those whom the step names and for whom it still lasted.</param>
internal sealed record SavedGift(string Step, IReadOnlyList<string> Who);

/// <summary>As <see cref="ShownStep"/>, with the seconds since then in place of ticks.</summary>
internal sealed record SavedShownStep(int Number, double Seconds, Vector3? At, Vector3? From, double SecondsSinceBegan);
