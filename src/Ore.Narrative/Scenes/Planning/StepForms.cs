// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes.Planning;

/// <summary>Checks the form of steps: which members go together, and what their numbers may be.</summary>
internal static class StepForms
{
    /// <summary>What is wrong with a step that has <see cref="SceneStep.NoReport"/> and a limit, or that never waits.</summary>
    public const string NeedsNoLimit = "'noReport' is for a step that waits without a limit, with 'noLimit' or since its command has none.";

    /// <summary>Finds what is wrong with the form of steps, and of those in them.</summary>
    /// <param name="steps">The steps.</param>
    /// <param name="place">Where they are written.</param>
    /// <param name="hasCamera">Whether the scene has a camera.</param>
    /// <param name="commands">The commands of the game.</param>
    /// <param name="faults">Gets what is wrong.</param>
    public static void Check(IReadOnlyList<SceneStep> steps, string place, bool hasCamera, GameCommands commands, List<DefinitionFault> faults)
    {
        for (int index = 0; index < steps.Count; index++)
        {
            Check(steps[index], $"{place}[{index}]", hasCamera, commands, faults);
        }
    }

    private static void Check(SceneStep step, string path, bool hasCamera, GameCommands commands, List<DefinitionFault> faults)
    {
        bool isLimited = step.UntilMoment is not null && (step.Command ?? (object?)step.Attach) is not null;
        object?[] kinds =
            [step.Command, step.Attach, step.Sets, step.Wait, step.Look, step.Fade, step.Light, step.Lamp, step.Audio, step.AudioLevel, step.Script, step.Gaze, step.ReachFor, step.Until, step.Signal, step is TimelineEntry ? null : step.Moment, isLimited ? null : step.UntilMoment, step.Release, step.CameraReturns, step.Hold, step.All, step.First, step.Steps, step.Repeat, step.Timeline, (object?)step.If ?? step.Then];
        if (kinds.Count(static kind => kind is not null) != 1)
        {
            faults.Add(new(path, "A step has one of 'command', 'attach', 'sets', 'wait', 'look', 'fade', 'light', 'lamp', 'audio', 'audioLevel', 'script', 'gaze', 'reachFor', 'until', 'signal', 'moment', 'untilMoment', 'release', 'cameraReturns', 'hold', 'all', 'first', 'steps', 'repeat', 'timeline' and 'if' or 'chance' with 'then', and 'untilMoment' goes with 'command' and 'attach' too."));
            return;
        }
        if (step.Command is null && step.Arguments.Count > 0)
        {
            faults.Add(new(path, $"A step has no '{step.Arguments.Keys.First()}'."));
        }
        if (step.Then is null ? step.If is not null || step.Else is not null : step.If is null == step.Chance is null)
        {
            faults.Add(new(path, "'then' needs either 'if' or 'chance', 'if' needs 'then', and 'else' goes with 'then'."));
        }
        if (step.Timeline is not null)
        {
            TimelineChecks.CheckPlayed(step, path, hasCamera, commands, faults);
        }
        else if (step.Cast is not null)
        {
            faults.Add(new(path, "'cast' goes with 'timeline'."));
        }
        if (step.While is not null && step.Repeat is null)
        {
            faults.Add(new(path, "'while' goes with 'repeat'."));
        }
        if (step.Chance is { IsConstant: true } chance && chance.Evaluate(null) is not (>= 0 and <= 1))
        {
            faults.Add(new(path, "'chance' is from 0 to 1."));
        }
        if (step.Look is null
            ? (step.FieldOfView ?? step.Roll ?? step.Focus ?? (object?)step.Flight) is not null || (step.From is not null && step.Command is null) || (step.Seconds is not null && step.Command is null && (step.Change ?? step.Aim ?? step.Lamp ?? step.Audio ?? step.AudioLevel ?? (object?)step.Script) is null)
            : step.Seconds is null && step.Flight is null && step is not TimelineEntry)
        {
            faults.Add(new(path, "'look' needs 'flight' or 'seconds', and only with it there is 'fieldOfView', 'roll', 'focus' and 'flight', 'from' only with it or a command, and 'seconds' only with these, 'fade', 'light', 'lamp', 'audio', 'audioLevel', 'script', 'gaze' or 'reachFor'."));
        }
        if (step is { Command: null, Seconds: not null } && step.OwnSeconds is not (>= 0 and < float.PositiveInfinity))
        {
            faults.Add(new(path + ".seconds", "In a step without a command, 'seconds' is a number of 0 or more."));
        }
        if (step.Flight is { } flight && !IsTime(flight.Seconds))
        {
            faults.Add(new(path, "'seconds' of a flight is above 0."));
        }
        if (step.Change is { } change && !(change.Seconds >= 0 && float.IsFinite(change.Seconds)))
        {
            faults.Add(new(path, "'seconds' of a 'fade' or 'light' is 0 or more."));
        }
        if (step.Fade is { To: not SceneChange.Picture } fade && !PictureColor.TryRead(fade.To, out _))
        {
            faults.Add(new(path + ".fade.to", $"It is '{SceneChange.Picture}' or a colour. {PictureColor.Expected}"));
        }
        if (step.Aim is { } aim && (aim.Who.Count == 0 || (aim.Seconds is { } lasts && !IsTime(lasts))))
        {
            faults.Add(new(path + (step.Gaze is null ? ".reachFor" : ".gaze"), "'who' names somebody, and 'seconds' is above 0."));
        }
        if (step.Gaze is { Chest: { } chest } gaze && (!(chest is >= 0 and <= 1) || gaze.At is null))
        {
            faults.Add(new(path + ".gaze", "'chest' is from 0 to 1, and goes with 'at'."));
        }
        if (step.ReachFor is { } reach && (!(reach.Distance >= 0 && float.IsFinite(reach.Distance)) || (reach.At is null && (reach.Distance > 0 || reach.TurnsPalm))))
        {
            faults.Add(new(path + ".reachFor", "'distance' is 0 or more, and it and 'turnsPalm' go with 'at'."));
        }
        faults.AddRange((step.Lamp?.FindFaults() ?? []).Select(fault => new DefinitionFault(path + ".lamp", fault)));
        faults.AddRange((step.Audio?.FindFaults() ?? []).Select(fault => new DefinitionFault(path + ".audio", fault)));
        faults.AddRange((step.AudioLevel?.FindFaults() ?? []).Select(fault => new DefinitionFault(path + ".audioLevel", fault)));
        faults.AddRange((step.Script?.FindFaults() ?? []).Select(fault => new DefinitionFault(path + ".script", fault)));
        if (step.CameraReturns is { } gives && (!hasCamera || !(gives.Seconds >= 0 && float.IsFinite(gives.Seconds)) || gives.Points.Any()))
        {
            faults.Add(new(path, "'cameraReturns' needs 'takesCamera' and 'seconds' of 0 or more, and has no 'through' or 'start'."));
        }
        foreach (string wrong in new[] { FindFaultOfZoom(step.Flight), FindFaultOfZoom(step.CameraReturns), FindFaultOfFocus(step.Focus), FindFaultOfFocus(step.Flight?.Start?.Focus) }.OfType<string>())
        {
            faults.Add(new(path, wrong));
        }
        if (step.Flight is { } way && (way.Start?.At is not null || way.Through.Any(static point => point.Focus is not null)))
        {
            faults.Add(new(path, "'at' is for the points of 'through', and 'focus' for 'start'. The focus goes from there to that of the step."));
        }
        float[] shares = [.. (step.Flight?.Through ?? []).Select(static point => point.At).OfType<float>()];
        if (!shares.All(static share => share is > 0 and < 1) || shares.Zip(shares.Skip(1)).Any(static pair => pair.First >= pair.Second))
        {
            faults.Add(new(path, "'at' is a share of the time of the flight, above 0 and below 1, and rises from point to point."));
        }
        if (step.Look is not null && step.Roll is not null && step.From is null)
        {
            faults.Add(new(path, "'roll' goes with 'from', and a shot has its own."));
        }
        if (new[] { step.Roll }.Concat((step.Flight?.Points ?? []).Select(static point => point.Roll)).Select(FindFaultOfRoll).OfType<string>().FirstOrDefault() is { } wrongRoll)
        {
            faults.Add(new(path, wrongRoll));
        }
        if (new[] { step.FieldOfView }.Concat((step.Flight?.Points ?? []).Select(static point => point.FieldOfView)).Select(FindFaultOfFieldOfView).OfType<string>().FirstOrDefault() is { } wrongField)
        {
            faults.Add(new(path, wrongField));
        }
        if ((step.All ?? step.First ?? step.Steps ?? step.Repeat ?? step.Then) is { Count: 0 })
        {
            faults.Add(new(path, "There are no steps in it."));
        }
        if ((step.Wait is { } wait && !IsTime(wait)) || (step.Within is { } within && !IsTime(within)))
        {
            faults.Add(new(path, "'wait' and 'within' are above 0."));
        }
        if ((step.Within is not null || step.NoLimit) && ((step.Within is not null && step.NoLimit) || (step.Command is null && step.Until is null && step.Signal is null && step.UntilMoment is null && step.Hold is null)))
        {
            faults.Add(new(path, "A command, 'until', 'signal', 'untilMoment' and 'hold' can have either 'within' or 'noLimit'."));
        }
        if (step.NoReport && !step.NoLimit && (step.Within is not null || (step.Command is null && !isLimited)))
        {
            faults.Add(new(path, NeedsNoLimit));
        }
        if (step.RetryAfter is { } retryAfter && (!IsTime(retryAfter) || step.Retries <= 0 || (step.Command is null && !isLimited)))
        {
            faults.Add(new(path, "Only a command, or 'attach' with 'untilMoment', has 'retryAfter', above 0, and then 'retries' is 1 or more."));
        }
        if (step.IfFails == SceneFailure.End && (step.Steps is not null || step.Repeat is not null || step.Then is not null || step.First is not null || step.Timeline is not null))
        {
            faults.Add(new(path, "'ifFails' does nothing here, since this step does not fail itself. Put it on a step inside."));
        }
        if (step.IfFails == SceneFailure.Put && commands.FindMovement(step.Command) is not { Kind: MovementKind.Walk })
        {
            faults.Add(new(path, "Only the command 'walk', or one like it, can have 'ifFails' set to 'put'."));
        }
        Check(step.All ?? [], path + ".all", hasCamera, commands, faults);
        Check(step.First ?? [], path + ".first", hasCamera, commands, faults);
        Check(step.Steps ?? [], path + ".steps", hasCamera, commands, faults);
        Check(step.Repeat ?? [], path + ".repeat", hasCamera, commands, faults);
        Check(step.Then ?? [], path + ".then", hasCamera, commands, faults);
        Check(step.Else ?? [], path + ".else", hasCamera, commands, faults);
    }

    /// <summary>Whether it is above 0.</summary>
    public static bool IsTime(float seconds) => seconds > 0 && float.IsFinite(seconds);

    public static string? FindFaultOfFieldOfView(float? degrees) => degrees is null or (>= 1 and <= 179) ? null : "'fieldOfView' is from 1 to 179 degrees.";

    public static string? FindFaultOfRoll(float? degrees) => degrees is null or (>= -180 and <= 180) ? null : "'roll' is from -180 to 180 degrees.";

    public static string? FindFaultOfFocus(SceneFocus? focus) =>
        focus is null ? null
        : focus.On is null == focus.Meters is null || (focus.Meters is { } meters && !IsTime(meters)) ? "'focus' has either 'on' or 'meters' above 0."
        : focus.Blur is >= 0 and <= 1 ? null : "'blur' of a 'focus' is from 0 to 1.";

    public static string? FindFaultOfZoom(SceneFlight? flight) =>
        flight?.Zoom is not { } zoom ? null
        : !(zoom.After >= 0 && IsTime(zoom.Seconds) && zoom.After + zoom.Seconds <= flight.Seconds + 1e-4f) ? "'zoom' has 'after' of 0 or more and 'seconds' above 0, and ends with the flight at the latest."
        : flight.Through.Any(static point => point.FieldOfView is not null) ? "With a 'zoom' the points of 'through' have no 'fieldOfView'." : null;
}
